using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using AMRTechHub.Data;
using AMRTechHub.Infrastructure;
using AMRTechHub.Models;
using AMRTechHub.Services;

namespace AMRTechHub.Controllers
{
    public class HomeController : Controller
    {
        private readonly DatabaseHelper _db;
        private readonly LiveUpdatesService _live;
        private readonly OutboundMessenger _messenger;
        private readonly SocialAuthService _social;
        private readonly IConfiguration _config;

        public HomeController(DatabaseHelper db, LiveUpdatesService live, OutboundMessenger messenger,
            SocialAuthService social, IConfiguration config)
        {
            _db = db;
            _live = live;
            _messenger = messenger;
            _social = social;
            _config = config;
        }

        private static bool IsStaffOrAdmin(string? role) => role == "Staff" || role == "Admin";

        private static readonly string[] PaymentPreferences =
        {
            "Pay after repair", "Advance – GCash", "Advance – Bank Transfer", "Advance – Cash at counter"
        };

        private static string NormalizePaymentPreference(string? preference) =>
            PaymentPreferences.FirstOrDefault(p => string.Equals(p, preference?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? "Pay after repair";

        // Shared reference-number rules for every action that records a transfer:
        // GCash is numbers-only (6–20 digits), bank refs allow 6–20 letters/digits/dashes.
        private static string? ValidatePaymentReference(string paymentMethod, string? reference, out string cleanReference)
        {
            cleanReference = (reference ?? string.Empty).Trim();
            if (paymentMethod == "E-Wallet")
            {
                if (cleanReference.Length == 0)
                    return "Reference Exception: enter the e-wallet reference number.";
                if (!Regex.IsMatch(cleanReference, @"^[0-9]+$"))
                    return "Reference Exception: the e-wallet reference must contain numbers only (0–9). Letters, spaces, and symbols are not allowed.";
                if (cleanReference.Length < 6 || cleanReference.Length > 20)
                    return "Reference Exception: the e-wallet reference must be 6–20 digits.";
            }
            else if (paymentMethod == "Bank Transfer")
            {
                if (cleanReference.Length == 0)
                    return "Reference Exception: enter the bank transfer reference number.";
                if (!Regex.IsMatch(cleanReference, @"^[A-Za-z0-9-]{6,20}$"))
                    return "Reference Exception: the bank reference must be 6–20 letters, digits, or dashes.";
                if (cleanReference.All(c => c == '-'))
                    return "Reference Exception: the bank reference cannot be only dashes.";
            }
            return null;
        }

        private static string PhoneBrandScope(string? brand)
        {
            string b = (brand ?? string.Empty).ToLowerInvariant();
            if (b.Contains("samsung")) return "Samsung";
            if (b.Contains("apple")) return "Apple";
            return "Android";
        }

        private static bool IsServiceAvailableForDevice(RepairServiceItem service, DeviceCatalogItem device)
        {
            if (!string.Equals(service.DeviceCategory, device.DeviceType, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.Equals(device.DeviceType, "Phone", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(service.BrandScope, "All", StringComparison.OrdinalIgnoreCase))
                return true;
            return string.Equals(service.BrandScope, PhoneBrandScope(device.Brand), StringComparison.OrdinalIgnoreCase);
        }

        // Custom repair descriptions stay allowed; a catalog service from the wrong device scope is rejected.
        private string? ValidateServiceScope(string serviceCategory, DeviceCatalogItem device)
        {
            var service = _db.GetAllServices().FirstOrDefault(s =>
                string.Equals(s.ServiceName.Trim(), serviceCategory.Trim(), StringComparison.OrdinalIgnoreCase));
            if (service == null || IsServiceAvailableForDevice(service, device)) return null;
            return $"Service Exception: '{service.ServiceName}' is not available for {device.FullDisplayName}. Please choose a repair listed for {device.DeviceType.ToLowerInvariant()} devices.";
        }

        private static string BuildBookingChatMessage(RepairTicket ticket, Delivery? delivery = null)
        {
            string deviceLabel = ticket.DeviceType switch
            {
                "Phone" => "Mobile",
                "Computer" => "Desktop computer",
                _ => "Laptop"
            };
            string scheduleLine = string.Empty;
            if (!string.IsNullOrWhiteSpace(ticket.PreferredDate) || !string.IsNullOrWhiteSpace(ticket.PreferredTime))
            {
                string datePart = DateTime.TryParse(ticket.PreferredDate, out DateTime dropOff)
                    ? dropOff.ToString("MMM d, yyyy")
                    : (ticket.PreferredDate ?? string.Empty);
                string timePart = string.IsNullOrWhiteSpace(ticket.PreferredTime) ? string.Empty : $" • {ticket.PreferredTime}";
                scheduleLine = $"\nDrop-off date & time: {datePart}{timePart}";
            }

            string pickupLine = delivery == null
                ? string.Empty
                : $@"

Lokomove pickup: your request to collect the device at {delivery.PickupAddress} (contact {delivery.PickupContact}) is pending AMR Tech Hub approval. Once approved, a rider is matched and we will message you here — you can also reply to your rider in this chat. Payment: Cash on delivery (COD) — prepare ₱{delivery.AmountToCollect:N2} cash for the rider at pickup.";

            string estimateLine = ticket.EstimatedTotal > 0
                ? $"Estimated total: ₱{ticket.EstimatedTotal:N2}"
                : "Estimated total: quote after inspection";

            return $@"Hi {ticket.CustomerName}!

Thank you for booking with AMR Tech Hub — your repair request is confirmed.

Ticket: {ticket.TicketCode}
Device: {ticket.DeviceModel} ({deviceLabel})
Service: {ticket.ServiceCategory}{scheduleLine}
{estimateLine}
Payment option: {ticket.PaymentPreference}{pickupLine}

Follow the repair and view your order details here:
/Home/OrderDetails?ticketCode={ticket.TicketCode}

We will message you again once your device is ready for pickup.";
        }

        private static string BuildCompletedChatMessage(RepairTicket ticket, Delivery? returnDelivery = null)
        {
            string paymentLine = ticket.PaymentStatus switch
            {
                "Paid" => $"Payment: PAID in full (₱{ticket.TotalPaid:N2}). You can claim the device any time during store hours.",
                "Paid in Advance" => $"Payment: fully paid in advance (₱{ticket.TotalPaid:N2}) — staff will verify the settlement when you claim the device.",
                "Pending Cash Verification" => $"Payment: full amount received (₱{ticket.TotalPaid:N2}) — staff will verify it at the counter.",
                "Incomplete Payment" => $"Amount already paid: ₱{ticket.TotalPaid:N2}. Remaining balance: ₱{ticket.RemainingBalance:N2} — you can settle it online in Live Tracker.",
                _ => $"Amount due at the counter: ₱{ticket.RemainingBalance:N2} — you can also pay online in Live Tracker."
            };
            string returnLine = returnDelivery == null
                ? string.Empty
                : $@"

Lokomove return: a rider will collect your repaired device from AMR Tech Hub and bring it to {returnDelivery.PickupAddress}. Please prepare ₱{returnDelivery.CollectionAmount:N2} via {returnDelivery.CollectionMethod} on handover (₱{returnDelivery.Fee:N2} rider fee included). You can change the payment method in your order details.";
            return $@"Great news, {ticket.CustomerName}! Your repair is complete and your {ticket.DeviceModel} is ready for pickup at AMR Tech Hub.

Ticket: {ticket.TicketCode}
Service: {ticket.ServiceCategory}
Total repair bill: ₱{ticket.EstimatedTotal:N2}
{paymentLine}{returnLine}

Please bring your tracking code and a valid ID when claiming the device. View your order details here:
/Home/OrderDetails?ticketCode={ticket.TicketCode}";
        }

        private static string BuildPaymentCompletedChatMessage(RepairTicket ticket) =>
            $@"Payment received for {ticket.TicketCode} — thank you!

Device: {ticket.DeviceModel}
Total bill: ₱{ticket.EstimatedTotal:N2}
Total paid: ₱{ticket.TotalPaid:N2}
Status: {(ticket.PaymentStatus == "Paid in Advance" ? "fully paid in advance — staff will verify the settlement at pickup." : "PAID in full — your official receipt is recorded.")}

View your receipt here:
/Home/OrderDetails?ticketCode={ticket.TicketCode}";

        private async Task SendAutoChatAsync(int customerUserId, string text, int? senderId = null)
        {
            int? chatSender = _db.SendAutomatedChatMessage(customerUserId, text, senderId);
            if (chatSender.HasValue)
                await _live.NotifyChatMessageAsync(customerUserId, chatSender.Value);
        }

        private static string BuildReadyForPickupChatMessage(RepairTicket ticket, Delivery? returnDelivery = null) =>
            returnDelivery != null
                ? $@"Good news, {ticket.CustomerName}! Your {ticket.DeviceModel} is repaired and ready.

Ticket: {ticket.TicketCode}
Service: {ticket.ServiceCategory}
Total repair bill: ₱{ticket.EstimatedTotal:N2}

Since Lokomove picked it up, a Lokomove rider will bring it back to {returnDelivery.PickupAddress} — no need to visit the shop. Please prepare ₱{returnDelivery.CollectionAmount:N2} via {returnDelivery.CollectionMethod} on handover (₱{returnDelivery.Fee:N2} rider fee included). You can change the payment method and track the rider here:
/Home/OrderDetails?ticketCode={ticket.TicketCode}"
                : $@"Good news, {ticket.CustomerName}! Your {ticket.DeviceModel} is now ready for pickup at AMR Tech Hub.

Ticket: {ticket.TicketCode}
Service: {ticket.ServiceCategory}
Total repair bill: ₱{ticket.EstimatedTotal:N2}
Amount due at the counter: ₱{ticket.RemainingBalance:N2}

Please bring your tracking code and a valid ID when claiming the device. View your order details here:
/Home/OrderDetails?ticketCode={ticket.TicketCode}";

        private void SignInUser(UserAccount user)
        {
            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("UserName", user.FullName);
            HttpContext.Session.SetString("UserEmail", user.Email);
            HttpContext.Session.SetString("UserPhone", user.Phone ?? string.Empty);
            HttpContext.Session.SetString("UserRole", user.Role);
        }

        private IActionResult ResumeOrEnterPortal(UserAccount user)
        {
            string defaultPath = DatabaseHelper.DefaultPortalPath(user.Role);
            string? path = user.ResumePath;
            bool allowed = path != null && (path.StartsWith("/Home/") || path.StartsWith("/Courier/")) && !path.StartsWith("//");
            if (!string.IsNullOrEmpty(path) && allowed)
                return Redirect(path);
            return Redirect(defaultPath);
        }

        // ==================== LOGIN & REGISTRATION PORTAL ====================
        [HttpGet]
        public IActionResult Login()
        {
            string? role = HttpContext.Session.GetString("UserRole");
            if (!string.IsNullOrEmpty(role))
            {
                if (role == "Admin") return RedirectToAction("AdminConsole");
                if (role == "Staff") return RedirectToAction("StaffInbox");
                if (role == "Courier") return RedirectToAction("Dashboard", "Courier");
                return RedirectToAction("Index");
            }
            return View();
        }

        [HttpPost]
        [EnableRateLimiting("login")]
        public IActionResult Login(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                TempData["Error"] = "Please enter both email and password.";
                return View();
            }

            try
            {
                // The account's stored role decides the portal; there is no role picker.
                UserAccount? user = _db.AuthenticateUser(email, password);
                if (user == null)
                {
                    TempData["Error"] = "Invalid email or password.";
                    TempData["RegisteredEmail"] = email.Trim();
                    return View();
                }

                SignInUser(user);
                TempData["Success"] = $"Welcome back, {user.FullName} ({user.Role})!";

                return string.IsNullOrEmpty(user.ResumePath)
                    ? Redirect(DatabaseHelper.DefaultPortalPath(user.Role))
                    : ResumeOrEnterPortal(user);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Database connection error: " + ErrorText.Safe(ex);
                return View();
            }
        }

        [HttpPost]
        public IActionResult Register(string lastName, string firstName, string? middleName, string email, string phone, string? address, string? staffPosition, string password, string role, bool terms = false)
        {
            // Public signup always creates a Customer; Staff and Admin accounts are
            // provisioned from the Admin Console by an Administrator.
            const string cleanRole = "Customer";

            if (!terms)
            {
                TempData["Error"] = "Please agree to the Terms & Conditions and Privacy Policy to create an account.";
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            if (string.IsNullOrWhiteSpace(lastName) || string.IsNullOrWhiteSpace(firstName) ||
                string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                TempData["Error"] = "Last name, first name, email, and password are required to create an account.";
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            if (!DatabaseHelper.IsValidName(lastName) || !DatabaseHelper.IsValidName(firstName) ||
                (!string.IsNullOrWhiteSpace(middleName) && !DatabaseHelper.IsValidName(middleName)))
            {
                TempData["Error"] = DatabaseHelper.NameException;
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            if (!DatabaseHelper.IsValidEmail(email))
            {
                TempData["Error"] = DatabaseHelper.EmailExceptionFor(email);
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            if (!DatabaseHelper.TryNormalizePhone(phone, out string cleanPhone))
            {
                TempData["Error"] = DatabaseHelper.PhoneException;
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            string? passwordError = DatabaseHelper.ValidatePasswordStrength(password);
            if (passwordError != null)
            {
                TempData["Error"] = passwordError;
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            try
            {
                var result = _db.RegisterUser(lastName, firstName, middleName, email, cleanPhone, address, staffPosition, password, cleanRole);
                if (!result.Success || result.User == null)
                {
                    TempData["Error"] = result.Message;
                    TempData["ShowCreateAccount"] = "true";
                    TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                    return RedirectToAction("Login");
                }

                TempData["Success"] = "You've created an account! Sign in below to confirm your account and enter the repair portal.";
                TempData["RegisteredEmail"] = result.User.Email;

                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Registration error: " + ErrorText.Safe(ex);
                TempData["ShowCreateAccount"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }
        }

        [HttpPost]
        public IActionResult ForgotPassword(string email, string newPassword, string confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(newPassword) || string.IsNullOrWhiteSpace(confirmPassword))
            {
                TempData["Error"] = "Please enter your email, new password, and confirm your new password.";
                TempData["ShowForgotPassword"] = "true";
                TempData["RegisteredEmail"] = email?.Trim() ?? string.Empty;
                return RedirectToAction("Login");
            }

            string? passwordError = DatabaseHelper.ValidatePasswordStrength(newPassword);
            if (passwordError != null)
            {
                TempData["Error"] = passwordError;
                TempData["ShowForgotPassword"] = "true";
                TempData["RegisteredEmail"] = email.Trim();
                return RedirectToAction("Login");
            }

            if (newPassword != confirmPassword)
            {
                TempData["Error"] = "New password and re-typed password do not match.";
                TempData["ShowForgotPassword"] = "true";
                TempData["RegisteredEmail"] = email.Trim();
                return RedirectToAction("Login");
            }

            try
            {
                var result = _db.ResetUserPassword(email, null, newPassword);
                if (!result.Success)
                {
                    TempData["Error"] = result.Message;
                    TempData["ShowForgotPassword"] = "true";
                    TempData["RegisteredEmail"] = email.Trim();
                    return RedirectToAction("Login");
                }

                TempData["Success"] = result.Message;
                TempData["RegisteredEmail"] = email.Trim();
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to reset password: " + ErrorText.Safe(ex);
                TempData["ShowForgotPassword"] = "true";
                return RedirectToAction("Login");
            }
        }

        public IActionResult Logout()
        {
            int? uid = HttpContext.Session.GetInt32("UserId");
            string uname = HttpContext.Session.GetString("UserName") ?? "User";
            string urole = HttpContext.Session.GetString("UserRole") ?? "Guest";
            _db.AddAuditLog(uid, uname, urole, "User Sign-Out", "Session", null, $"{uname} ({urole}) signed out.");

            HttpContext.Session.Clear();
            TempData["Success"] = "You have been signed out.";
            return RedirectToAction("Login");
        }

        // ==================== GOOGLE / APPLE SIGN-IN (Customer only) ====================
        [HttpGet]
        public IActionResult SignInGoogle() => StartSocialSignIn("Google");

        [HttpGet]
        public Task<IActionResult> SignInGoogleCallback(string? code, string? state, string? error) =>
            HandleSocialCallbackAsync("Google", code, state, error, null);

        [HttpGet]
        public IActionResult SignInApple() => StartSocialSignIn("Apple");

        // Apple posts the authorization code back (response_mode=form_post) without an
        // anti-forgery token; the OAuth state cookie comparison below is the CSRF guard.
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public Task<IActionResult> SignInAppleCallback(string? code, string? state, string? user, string? error) =>
            HandleSocialCallbackAsync("Apple", code, state, error, user);

        private IActionResult StartSocialSignIn(string provider)
        {
            if (!_social.IsConfigured(provider))
            {
                TempData["Error"] = provider + " sign-in isn't enabled yet. An administrator must add the "
                    + provider + " OAuth credentials to the server configuration.";
                return RedirectToAction("Login");
            }

            string state = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Response.Cookies.Append("amr_oauth_state", state, OAuthStateCookieOptions());
            Response.Cookies.Append("amr_oauth_provider", provider, OAuthStateCookieOptions());

            return Redirect(_social.BuildAuthorizeUrl(provider, BuildSocialRedirectUri(provider), state));
        }

        // SameSite=None keeps the state cookie on Apple's cross-site form_post callback;
        // plain HTTP (local dev) falls back to Lax because Secure cookies are rejected there.
        private CookieOptions OAuthStateCookieOptions() => new()
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = Request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
            Path = "/Home",
            MaxAge = TimeSpan.FromMinutes(15)
        };

        private string BuildSocialRedirectUri(string provider)
        {
            string baseUrl = (_config["OAuth:RedirectBase"] ?? string.Empty).Trim().TrimEnd('/');
            if (baseUrl.Length == 0) baseUrl = Request.Scheme + "://" + Request.Host;
            return baseUrl + "/Home/SignIn" + provider + "Callback";
        }

        private async Task<IActionResult> HandleSocialCallbackAsync(
            string provider, string? code, string? state, string? error, string? appleUserNameJson)
        {
            string? savedState = Request.Cookies["amr_oauth_state"];
            string? savedProvider = Request.Cookies["amr_oauth_provider"];
            var clearOptions = new CookieOptions { Path = "/Home" };
            Response.Cookies.Delete("amr_oauth_state", clearOptions);
            Response.Cookies.Delete("amr_oauth_provider", clearOptions);

            if (!string.IsNullOrEmpty(error))
            {
                TempData["Error"] = provider + " sign-in was cancelled or declined. Please try again.";
                return RedirectToAction("Login");
            }
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(state) ||
                string.IsNullOrWhiteSpace(savedState) ||
                !string.Equals(savedProvider, provider, StringComparison.Ordinal) ||
                !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(savedState)))
            {
                TempData["Error"] = "The " + provider + " sign-in session expired or could not be verified. Please try again.";
                return RedirectToAction("Login");
            }

            var result = await _social.ExchangeCodeAsync(
                provider, code, BuildSocialRedirectUri(provider), appleUserNameJson, HttpContext.RequestAborted);
            if (!result.Success || result.Profile == null)
            {
                TempData["Error"] = result.Error ?? ("Unable to complete " + provider + " sign-in.");
                return RedirectToAction("Login");
            }

            try
            {
                var signIn = _db.SignInWithSocialProvider(
                    provider, result.Profile.Email, result.Profile.FirstName, result.Profile.LastName, result.Profile.EmailVerified);
                if (!signIn.Success || signIn.User == null)
                {
                    TempData["Error"] = signIn.Message;
                    TempData["RegisteredEmail"] = result.Profile.Email;
                    return RedirectToAction("Login");
                }

                SignInUser(signIn.User);
                TempData["Success"] = "Welcome, " + signIn.User.FullName + "! You're signed in with " + provider + " as a Customer.";
                return Redirect(DatabaseHelper.DefaultPortalPath("Customer"));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Sign-in error: " + ErrorText.Safe(ex);
                return RedirectToAction("Login");
            }
        }

        // ==================== NOTIFICATIONS & CHAT ====================
        [HttpGet]
        public IActionResult Notifications(int page = 1)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!userId.HasValue || (role != "Customer" && role != "Courier" && !IsStaffOrAdmin(role)))
                return RedirectToAction("Login");

            var paged = _db.GetNotificationsPage(userId.Value, page, 20);
            return View(new NotificationCenterViewModel
            {
                Notifications = paged.Items,
                TotalCount = paged.Total,
                Page = page,
                PageSize = 20,
                UnreadCount = _db.GetUnreadCounts(userId.Value).Notifications
            });
        }

        [HttpGet]
        public IActionResult OpenNotification(int id)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            if (!userId.HasValue) return RedirectToAction("Login");
            var notification = _db.GetNotifications(userId.Value).FirstOrDefault(n => n.NotificationId == id);
            if (notification == null) return RedirectToAction("Notifications");
            _db.MarkNotificationRead(userId.Value, id);
            string? link = notification.LinkUrl;
            if (!string.IsNullOrEmpty(link) && Url.IsLocalUrl(link) &&
                (link.StartsWith("/Home/") || (link.StartsWith("/Courier/") && HttpContext.Session.GetString("UserRole") == "Courier")))
                return Redirect(link);
            return RedirectToAction("Notifications");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult MarkAllNotificationsRead()
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            if (userId.HasValue)
            {
                _db.MarkAllNotificationsRead(userId.Value);
                TempData["Success"] = "All notifications marked as read.";
            }
            return RedirectToAction("Notifications");
        }

        [HttpGet]
        public IActionResult NavbarCounts()
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            if (!userId.HasValue) return Json(new { notifications = 0, chats = 0 });
            var counts = _db.GetUnreadCounts(userId.Value);
            return Json(new { notifications = counts.Notifications, chats = counts.Chats });
        }

        // Latest known rider GPS fix for a delivery, scoped to its customer (staff/admin
        // can inspect too, as can the assigned rider). Used when the map first loads;
        // later updates arrive over SignalR.
        [HttpGet]
        public IActionResult RiderLocation(int deliveryId)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!userId.HasValue) return NotFound();

            var delivery = _db.GetDeliveryById(deliveryId);
            if (delivery == null || delivery.Status is not ("Accepted" or "Picked Up"))
                return NotFound();

            bool allowed = IsStaffOrAdmin(role)
                || (role == "Customer" && delivery.CustomerUserId == userId.Value)
                || (role == "Courier" && delivery.CourierUserId == userId.Value);
            if (!allowed) return NotFound();

            var location = _live.GetRiderLocation(deliveryId);
            if (location == null) return Json(new { found = false });
            return Json(new { found = true, lat = location.Lat, lon = location.Lon, accuracy = location.Accuracy, at = location.At.ToString("o") });
        }

        [HttpGet]
        public IActionResult Chat(int? userId)
        {
            int? currentUserId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!currentUserId.HasValue || (role != "Customer" && role != "Courier" && !IsStaffOrAdmin(role)))
            {
                TempData["Error"] = "Sign in to a Customer, Staff, Admin, or Courier account to use chat.";
                return RedirectToAction("Login");
            }

            var participants = _db.GetChatParticipants(currentUserId.Value, role);
            var selected = userId.HasValue ? participants.FirstOrDefault(p => p.UserId == userId.Value) : participants.FirstOrDefault();
            if (userId.HasValue && selected == null)
                TempData["Error"] = "That chat participant is not available.";

            var vm = new ChatViewModel
            {
                CurrentUserId = currentUserId.Value,
                CurrentUserRole = role,
                CurrentUserName = HttpContext.Session.GetString("UserName") ?? "User",
                SelectedUserId = selected?.UserId ?? 0,
                SelectedUserName = selected?.FullName ?? "Select a conversation",
                SelectedUserEmail = selected?.Email ?? string.Empty,
                SelectedUserRole = selected?.Role ?? string.Empty,
                Participants = participants,
                Messages = selected == null ? new() : _db.GetChatMessages(currentUserId.Value, selected.UserId)
            };
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SendMessage(int recipientUserId, string messageText)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!userId.HasValue || (role != "Customer" && role != "Courier" && !IsStaffOrAdmin(role)))
                return RedirectToAction("Login");
            try
            {
                _db.SendChatMessage(userId.Value, recipientUserId, messageText);
                TempData["Success"] = "Message sent.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Message not sent: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Chat", new { userId = recipientUserId });
        }

        [HttpGet]
        public IActionResult ChatList()
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!userId.HasValue || (role != "Customer" && role != "Courier" && !IsStaffOrAdmin(role)))
                return Unauthorized();

            var participants = _db.GetChatParticipants(userId.Value, role);
            return Json(participants.Select(p => new
            {
                userId = p.UserId,
                fullName = p.FullName,
                email = p.Email,
                role = p.Role,
                roleLabel = p.RoleLabel,
                roleChip = p.RoleChip,
                roleChipClass = ChatRole.ChipClass(p.Role),
                lastMessage = p.LastMessage,
                lastMessageAt = p.LastMessageAt.ToString("MMM dd, hh:mm tt"),
                unreadCount = p.UnreadCount
            }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendMessageAjax(int recipientUserId, string? messageText, IFormFile? attachment)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!userId.HasValue || (role != "Customer" && role != "Courier" && !IsStaffOrAdmin(role)))
                return Unauthorized();

            byte[]? attachmentData = null;
            string? attachmentName = null;
            string? attachmentType = null;

            if (attachment != null && attachment.Length > 0)
            {
                if (attachment.Length > DatabaseHelper.MaxChatAttachmentBytes)
                    return BadRequest(new { success = false, message = "Photos must be 10 MB or smaller." });
                string contentType = (attachment.ContentType ?? string.Empty).ToLowerInvariant();
                if (!DatabaseHelper.IsAllowedChatImageType(contentType))
                    return BadRequest(new { success = false, message = "Only JPG, PNG, GIF, or WEBP images can be attached." });
                using var buffer = new MemoryStream();
                await attachment.CopyToAsync(buffer);
                attachmentData = buffer.ToArray();
                attachmentName = System.IO.Path.GetFileName(attachment.FileName);
                attachmentType = contentType;
            }

            try
            {
                var sent = _db.SendChatMessage(userId.Value, recipientUserId, messageText ?? string.Empty,
                    attachmentData, attachmentName, attachmentType);
                await _live.NotifyChatMessageAsync(recipientUserId, userId.Value);
                return Json(new
                {
                    success = true,
                    messageId = sent.MessageId,
                    attachmentId = sent.AttachmentId,
                    attachmentName,
                    attachmentType,
                    senderName = HttpContext.Session.GetString("UserName") ?? "You",
                    messageText = (messageText ?? string.Empty).Trim(),
                    sentAt = DateTime.Now.ToString("MMM dd, yyyy hh:mm tt")
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, message = ErrorText.Safe(ex) });
            }
        }

        [HttpGet]
        public IActionResult ChatAttachment(int id)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            if (!userId.HasValue) return Unauthorized();

            var file = _db.GetChatAttachment(id, userId.Value);
            if (file == null) return NotFound();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(file.Data, file.ContentType);
        }

        [HttpGet]
        public IActionResult ChatUpdates(int userId, int afterId = 0)
        {
            int? currentUserId = HttpContext.Session.GetInt32("UserId");
            string? role = HttpContext.Session.GetString("UserRole");
            if (!currentUserId.HasValue || (role != "Customer" && role != "Courier" && !IsStaffOrAdmin(role)))
                return Unauthorized();
            if (!_db.GetChatParticipants(currentUserId.Value, role).Any(p => p.UserId == userId))
                return BadRequest("Invalid chat participant.");

            var messages = _db.GetChatMessages(currentUserId.Value, userId, afterId);
            return Json(messages.Select(m => new
            {
                messageId = m.MessageId,
                senderUserId = m.SenderUserId,
                senderName = m.SenderName,
                senderRole = m.SenderRole,
                senderRoleChip = m.SenderRoleChip,
                senderRoleChipClass = ChatRole.ChipClass(m.SenderRole),
                messageText = m.MessageText,
                sentAt = m.SentAt.ToString("MMM dd, yyyy hh:mm tt"),
                isMine = m.SenderUserId == currentUserId.Value,
                attachmentId = m.AttachmentId,
                attachmentName = m.AttachmentName,
                attachmentType = m.AttachmentType
            }));
        }

        // ==================== CUSTOMER STOREFRONT & BOOKING ====================
        [HttpGet]
        public IActionResult Index()
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            if (role == "Admin")
            {
                return RedirectToAction("AdminConsole");
            }
            if (role == "Staff")
            {
                return RedirectToAction("StaffInbox");
            }

            int? userId = HttpContext.Session.GetInt32("UserId");
            string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;

            var model = new HomeDashboardViewModel
            {
                Services = _db.GetAllServices(activeOnly: true),
                Devices = _db.GetAllDevices(),
                RecentTickets = (userId.HasValue || !string.IsNullOrEmpty(userEmail))
                    ? _db.GetTickets(userId: userId, customerEmail: userEmail).Take(4).ToList()
                    : new(),
                CurrentUserName = HttpContext.Session.GetString("UserName") ?? "Guest Customer",
                CurrentUserEmail = userEmail,
                CurrentUserPhone = HttpContext.Session.GetString("UserPhone") ?? string.Empty,
                CurrentUserRole = role
            };

            return View(model);
        }

        [HttpPost]
        public async Task<IActionResult> BookRepair(string customerName, string customerContact, string deviceType, string deviceModel, string serviceCategory, string issueDescription, string? preferredDate, string? preferredTime, string? paymentPreference,
            string? fulfillment, string? pickupAddress, string? pickupContact, string? pickupNotes)
        {
            bool wantsPickup = string.Equals(fulfillment, "LokomovePickup", StringComparison.OrdinalIgnoreCase);
            string cleanPickupAddress = (pickupAddress ?? string.Empty).Trim();
            string cleanPickupContact = (pickupContact ?? string.Empty).Trim();

            if (wantsPickup)
            {
                if (cleanPickupAddress.Length < 8)
                {
                    TempData["Error"] = "Pickup Exception: enter the complete house address (street, barangay, city) where the Lokomove rider should collect the device.";
                    return RedirectToAction("Index");
                }
                if (!DatabaseHelper.TryNormalizePhone(cleanPickupContact, out cleanPickupContact))
                {
                    TempData["Error"] = "Pickup Exception: enter a valid PH mobile number (09XXXXXXXXX or +63 9XXXXXXXXX).";
                    return RedirectToAction("Index");
                }
            }

            if (!DatabaseHelper.IsValidName(customerName))
            {
                TempData["Error"] = DatabaseHelper.NameException;
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(customerContact) ||
                string.IsNullOrWhiteSpace(deviceModel) || string.IsNullOrWhiteSpace(serviceCategory) ||
                string.IsNullOrWhiteSpace(issueDescription))
            {
                TempData["Error"] = "Please complete all required booking fields.";
                return RedirectToAction("Index");
            }

            string cleanContact = customerContact.Trim();
            if (cleanContact.Contains('@'))
            {
                if (!DatabaseHelper.IsValidEmail(cleanContact))
                {
                    TempData["Error"] = DatabaseHelper.EmailExceptionFor(cleanContact);
                    return RedirectToAction("Index");
                }
            }
            else if (!DatabaseHelper.TryNormalizePhone(cleanContact, out cleanContact))
            {
                TempData["Error"] = DatabaseHelper.PhoneException;
                return RedirectToAction("Index");
            }

            var catalogDevice = _db.FindCatalogDevice(deviceType, deviceModel);
            if (catalogDevice == null)
            {
                TempData["Error"] = $"Device Exception: '{deviceModel.Trim()}' is not in our available {deviceType} database catalog. Please select a valid Brand & Model from the dropdown suggestions.";
                return RedirectToAction("Index");
            }

            string? serviceScopeError = ValidateServiceScope(serviceCategory, catalogDevice);
            if (serviceScopeError != null)
            {
                TempData["Error"] = serviceScopeError;
                return RedirectToAction("Index");
            }

            try
            {
                string preference = NormalizePaymentPreference(paymentPreference);
                if (!string.IsNullOrWhiteSpace(preferredDate) && !string.IsNullOrWhiteSpace(preferredTime)
                    && _db.CountScheduledRepairs(preferredDate, preferredTime) >= DatabaseHelper.MaxRepairsPerSlot)
                {
                    TempData["Error"] = $"Schedule Exception: {preferredDate} • {preferredTime} already has {DatabaseHelper.MaxRepairsPerSlot} repairs booked. Please choose another date or time slot.";
                    return RedirectToAction("Index");
                }
                int? userId = HttpContext.Session.GetInt32("UserId");
                string ticketCode = _db.CreateRepairTicket(
                    userId, customerName, cleanContact, catalogDevice.DeviceType, catalogDevice.FullDisplayName,
                    serviceCategory, issueDescription, preferredDate, preferredTime, preference
                );

                _messenger.SendToContact(cleanContact, $"Repair booked: {ticketCode}",
                    wantsPickup
                        ? $"Hi {customerName.Trim()}, your {catalogDevice.FullDisplayName} is scheduled for '{serviceCategory}'. Your Lokomove pickup request for {cleanPickupAddress} is pending AMR Tech Hub approval — we'll notify you once it's approved and a rider is assigned. Tracking code: {ticketCode}."
                        : $"Hi {customerName.Trim()}, your {catalogDevice.FullDisplayName} is scheduled for '{serviceCategory}'. Tracking code: {ticketCode}. Track progress in the AMR Live Tracker.");
                await _live.NotifyStaffAsync($"New booking {ticketCode} from {customerName.Trim()}", ticketCode);

                var createdTicket = _db.GetTicketByCode(ticketCode);
                Delivery? pickup = null;
                if (wantsPickup && createdTicket != null)
                {
                    pickup = _db.CreatePickupDelivery(createdTicket, cleanPickupAddress, cleanPickupContact, pickupNotes, preferredDate, preferredTime);
                    await _live.NotifyRoleAsync("Admin", $"Lokomove pickup {ticketCode} needs approval before riders see it.");
                }

                // Automated thank-you chat with the order summary for registered customers.
                string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
                int? chatRecipient = userId.HasValue && role == "Customer"
                    ? userId
                    : _db.GetAllUsers().FirstOrDefault(u => u.Role == "Customer" &&
                        (string.Equals(u.Email, cleanContact, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(u.Phone, cleanContact, StringComparison.OrdinalIgnoreCase)))?.UserId;
                if (createdTicket != null && chatRecipient.HasValue)
                {
                    int? chatSender = _db.SendAutomatedChatMessage(chatRecipient.Value, BuildBookingChatMessage(createdTicket, pickup));
                    if (chatSender.HasValue)
                        await _live.NotifyChatMessageAsync(chatRecipient.Value, chatSender.Value);
                }

                TempData["Success"] = wantsPickup
                    ? $"Repair booked! Your live tracking code is {ticketCode}. Your Lokomove pickup request is pending AMR Tech Hub approval — we'll notify you once it's approved."
                    : $"Repair booked! Your live tracking code is {ticketCode}.";
                return RedirectToAction("LiveTracker", new { ticketCode });
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Booking failed: " + ErrorText.Safe(ex);
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public async Task<IActionResult> WalkInRepair(string customerName, string customerContact, string deviceType, string deviceModel, string serviceCategory, string issueDescription, string? preferredDate, string? preferredTime, string? paymentPreference, decimal? advanceAmount, string? advanceReference)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            if (!DatabaseHelper.IsValidName(customerName))
            {
                TempData["Error"] = DatabaseHelper.NameException;
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }

            if (string.IsNullOrWhiteSpace(customerContact) || string.IsNullOrWhiteSpace(deviceModel) ||
                string.IsNullOrWhiteSpace(serviceCategory) || string.IsNullOrWhiteSpace(issueDescription))
            {
                TempData["Error"] = "Please complete all required walk-in intake fields.";
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }

            string cleanContact = customerContact.Trim();
            if (cleanContact.Contains('@'))
            {
                if (!DatabaseHelper.IsValidEmail(cleanContact))
                {
                    TempData["Error"] = DatabaseHelper.EmailExceptionFor(cleanContact);
                    return RedirectToAction("StaffInbox", new { tab = "walkin" });
                }
            }
            else if (!DatabaseHelper.TryNormalizePhone(cleanContact, out cleanContact))
            {
                TempData["Error"] = DatabaseHelper.PhoneException;
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }

            var catalogDevice = _db.FindCatalogDevice(deviceType, deviceModel);
            if (catalogDevice == null)
            {
                TempData["Error"] = $"Device Exception: '{deviceModel.Trim()}' is not in our available {deviceType} database catalog. Please select a valid Brand & Model.";
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }

            string? serviceScopeError = ValidateServiceScope(serviceCategory, catalogDevice);
            if (serviceScopeError != null)
            {
                TempData["Error"] = serviceScopeError;
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }

            try
            {
                string contact = cleanContact;
                string preference = NormalizePaymentPreference(paymentPreference);
                var linkedCustomer = _db.GetAllUsers().FirstOrDefault(u =>
                    u.Role == "Customer" &&
                    (string.Equals(u.Email, contact, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(u.Phone, contact, StringComparison.OrdinalIgnoreCase)));

                string dropOffDate = string.IsNullOrWhiteSpace(preferredDate)
                    ? DateTime.Now.ToString("yyyy-MM-dd")
                    : preferredDate.Trim();
                string? dropOffTime = string.IsNullOrWhiteSpace(preferredTime) ? null : preferredTime.Trim();
                if (dropOffTime != null
                    && _db.CountScheduledRepairs(dropOffDate, dropOffTime) >= DatabaseHelper.MaxRepairsPerSlot)
                {
                    TempData["Error"] = $"Schedule Exception: {dropOffDate} • {dropOffTime} already has {DatabaseHelper.MaxRepairsPerSlot} repairs booked. Please choose another date or time slot.";
                    return RedirectToAction("StaffInbox", new { tab = "walkin" });
                }
                string ticketCode = _db.CreateRepairTicket(
                    linkedCustomer?.UserId, customerName, contact, catalogDevice.DeviceType, catalogDevice.FullDisplayName,
                    serviceCategory, issueDescription, dropOffDate, dropOffTime, preference, intakeChannel: "Walk-in");

                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                int? staffId = HttpContext.Session.GetInt32("UserId");
                string paymentNote = string.Empty;

                // A walk-in customer may insist on paying first; record the advance right away.
                if (advanceAmount.HasValue && advanceAmount.Value > 0)
                {
                    string digitalMethod = preference.Contains("GCash", StringComparison.OrdinalIgnoreCase)
                        ? "E-Wallet"
                        : preference.Contains("Bank", StringComparison.OrdinalIgnoreCase) ? "Bank Transfer" : string.Empty;
                    string reference = string.Empty;
                    string? referenceError = digitalMethod.Length == 0
                        ? "select an Advance – GCash or Advance – Bank Transfer option."
                        : ValidatePaymentReference(digitalMethod, advanceReference, out reference);
                    if (referenceError != null)
                    {
                        paymentNote = " Advance payment not recorded: " + referenceError;
                    }
                    else if (_db.FindTicketWithPaymentReference(reference, ticketCode) is string duplicateTicket)
                    {
                        paymentNote = $" Advance payment not recorded: Reference Exception: this reference number is already recorded on ticket {duplicateTicket}.";
                    }
                    else
                    {
                        try
                        {
                            string label = digitalMethod == "E-Wallet" ? $"GCash Ref #{reference}" : $"Bank Transfer Ref #{reference}";
                            _db.SubmitTicketPayment(ticketCode, digitalMethod, label, 0m, advanceAmount.Value, staffId, staffName, allowBeforeCompletion: true);
                            paymentNote = $" Advance payment of ₱{advanceAmount.Value:N2} via {digitalMethod} recorded.";
                        }
                        catch (Exception payEx)
                        {
                            paymentNote = " Advance payment not recorded: " + payEx.Message;
                        }
                    }
                }
                var created = _db.GetTicketByCode(ticketCode);
                if (created != null)
                {
                    string receivedWhen = string.IsNullOrWhiteSpace(dropOffTime) ? dropOffDate : $"{dropOffDate} {dropOffTime}";
                    _db.UpdateTicketByStaff(created.TicketId, "Booked",
                        $"Walk-in intake at the counter — device received {receivedWhen} by {staffName}. Payment option: {preference}.",
                        null, 0, staffId, staffName);

                    if (linkedCustomer != null)
                    {
                        await SendAutoChatAsync(linkedCustomer.UserId, BuildBookingChatMessage(created));
                        if (created.PaymentStatus == "Paid in Advance")
                            await SendAutoChatAsync(linkedCustomer.UserId, BuildPaymentCompletedChatMessage(created), staffId);
                    }
                }

                TempData["Success"] = (linkedCustomer != null
                    ? $"Walk-in ticket {ticketCode} created for {customerName.Trim()} and linked to {linkedCustomer.FullName}'s portal account."
                    : $"Walk-in ticket {ticketCode} created for {customerName.Trim()}. Give the code to the customer for live tracking.") + paymentNote;
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Walk-in intake failed: " + ErrorText.Safe(ex);
                return RedirectToAction("StaffInbox", new { tab = "walkin" });
            }
        }

        // ==================== LIVE TRACKER & MID-REPAIR QUOTE APPROVAL ====================
        [HttpGet]
        public IActionResult LiveTracker(string? ticketCode)
        {
            int? userId = HttpContext.Session.GetInt32("UserId");
            string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";

            var tickets = IsStaffOrAdmin(role)
                ? _db.GetTickets()
                : (userId.HasValue || !string.IsNullOrEmpty(userEmail))
                    ? _db.GetTickets(userId: userId, customerEmail: userEmail)
                    : new();

            RepairTicket? selected = null;
            if (!string.IsNullOrWhiteSpace(ticketCode))
            {
                selected = IsStaffOrAdmin(role)
                    ? _db.GetTicketByCode(ticketCode)
                    : tickets.FirstOrDefault(t => string.Equals(t.TicketCode, ticketCode.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            else if (tickets.Count > 0)
            {
                selected = tickets.First();
            }

            var vm = new LiveTrackerViewModel
            {
                Tickets = tickets,
                SelectedTicket = selected,
                Delivery = selected == null ? null : _db.GetDeliveryForTicket(selected.TicketId, "Pickup"),
                ReturnDelivery = selected == null ? null : _db.GetDeliveryForTicket(selected.TicketId, "Return"),
                CurrentUserName = HttpContext.Session.GetString("UserName") ?? "Guest Customer",
                CurrentUserRole = role
            };

            return View(vm);
        }

        // Printable service job order for a single repair ticket.
        [HttpGet]
        public IActionResult JobOrder(string ticketCode)
        {
            if (string.IsNullOrWhiteSpace(ticketCode))
                return RedirectToAction("LiveTracker");

            var ticket = _db.GetTicketByCode(ticketCode);
            if (ticket == null)
            {
                TempData["Error"] = "Repair ticket not found.";
                return RedirectToAction("LiveTracker");
            }

            ViewData["IssuedBy"] = HttpContext.Session.GetString("UserName") ?? "AMR Tech Hub";
            ViewData["IssuedRole"] = HttpContext.Session.GetString("UserRole") ?? "Guest";
            return View(ticket);
        }

        // Shopee-style order details page for a single repair ticket.
        [HttpGet]
        public IActionResult OrderDetails(string ticketCode)
        {
            if (string.IsNullOrWhiteSpace(ticketCode))
                return RedirectToAction("LiveTracker");

            string code = ticketCode.Trim();
            int? userId = HttpContext.Session.GetInt32("UserId");
            string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";

            var ticket = _db.GetTicketByCode(code);
            if (ticket == null)
            {
                TempData["Error"] = $"Order '{code}' was not found.";
                return RedirectToAction("LiveTracker");
            }

            bool isStaff = IsStaffOrAdmin(role);
            bool isOwner = role == "Customer" && userId.HasValue &&
                (ticket.UserId == userId || (!string.IsNullOrEmpty(userEmail) &&
                    string.Equals(ticket.CustomerContact, userEmail, StringComparison.OrdinalIgnoreCase)));

            if (role == "Customer" && !isOwner)
            {
                TempData["Error"] = "Permission denied: this order belongs to another customer account.";
                return RedirectToAction("LiveTracker");
            }

            if (role == "Courier")
            {
                var pickupLeg = _db.GetDeliveryForTicket(ticket.TicketId, "Pickup");
                var returnLeg = _db.GetDeliveryForTicket(ticket.TicketId, "Return");
                if (pickupLeg?.CourierUserId != userId && returnLeg?.CourierUserId != userId)
                {
                    TempData["Error"] = "Permission denied: this delivery is not assigned to you.";
                    return RedirectToAction("Dashboard", "Courier");
                }
            }

            var timeline = _db.GetTicketAuditLogs(ticket.TicketCode);
            DateTime? FirstStamp(string stage) => timeline
                .FirstOrDefault(l => l.Details.Contains($"'{stage}'", StringComparison.Ordinal))?.CreatedAt;

            var stageTimes = new Dictionary<string, DateTime?>
            {
                ["Booked"] = ticket.CreatedAt,
                ["Diagnostics"] = FirstStamp("Diagnostics"),
                ["In Repair"] = FirstStamp("In Repair"),
                ["Ready for Pickup"] = FirstStamp("Ready for Pickup"),
                ["Completed"] = FirstStamp("Completed")
            };

            var vm = new OrderDetailsViewModel
            {
                Ticket = ticket,
                Timeline = timeline,
                StageTimes = stageTimes,
                Service = _db.GetAllServices(activeOnly: false)
                    .FirstOrDefault(s => string.Equals(s.ServiceName, ticket.ServiceCategory, StringComparison.OrdinalIgnoreCase)),
                Review = _db.GetOrderReview(ticket.TicketCode),
                Delivery = _db.GetDeliveryForTicket(ticket.TicketId, "Pickup"),
                ReturnDelivery = _db.GetDeliveryForTicket(ticket.TicketId, "Return"),
                IsStaffViewer = isStaff,
                IsOwner = isOwner
            };
            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> RespondQuote(string ticketCode, string decision)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            if (IsStaffOrAdmin(role))
            {
                TempData["Error"] = "Permission denied: Staff can only send add-on quote requests. Only the customer can approve or decline additional repair costs.";
                return RedirectToAction("LiveTracker", new { ticketCode });
            }

            if (string.IsNullOrWhiteSpace(ticketCode) || (decision != "Approved" && decision != "Declined"))
            {
                TempData["Error"] = "Invalid quote response.";
                return RedirectToAction("LiveTracker");
            }

            try
            {
                var ticket = _db.GetTicketByCode(ticketCode);
                if (ticket == null)
                {
                    TempData["Error"] = "Repair ticket not found.";
                    return RedirectToAction("LiveTracker");
                }

                int? sessionUserId = HttpContext.Session.GetInt32("UserId");
                string sessionEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;
                string sessionName = HttpContext.Session.GetString("UserName") ?? ticket.CustomerName;

                if (role == "Customer" && ticket.UserId.HasValue && sessionUserId.HasValue &&
                    ticket.UserId.Value != sessionUserId.Value &&
                    !string.Equals(ticket.CustomerContact, sessionEmail, StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "Permission denied: Only the customer who owns this repair ticket can approve or decline additional costs.";
                    return RedirectToAction("LiveTracker", new { ticketCode });
                }

                _db.RespondToMidRepairQuote(ticketCode, decision, sessionUserId, sessionName);
                await _live.NotifyStaffAsync($"{sessionName} {decision.ToLowerInvariant()} the add-on quote for {ticketCode}", ticketCode);
                TempData["Success"] = decision == "Approved"
                    ? $"Add-on quote approved for {ticketCode}! Total updated in SQL Server."
                    : $"Add-on quote declined for {ticketCode}. Technician notified.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to update quote response: " + ErrorText.Safe(ex);
            }

            return RedirectToAction("LiveTracker", new { ticketCode });
        }

        [HttpPost]
        public IActionResult CancelTicket(int ticketId, string ticketCode, string? cancelReason, string? returnTo)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            int? actorId = HttpContext.Session.GetInt32("UserId");
            string actorName = HttpContext.Session.GetString("UserName") ?? "Customer";
            string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;

            IActionResult GoBack(string code) => string.Equals(returnTo, "tracker", StringComparison.OrdinalIgnoreCase)
                ? RedirectToAction("LiveTracker", new { ticketCode = code })
                : RedirectToAction("OrderDetails", new { ticketCode = code });

            try
            {
                var ticket = _db.GetTicketByCode(ticketCode);
                if (ticket == null)
                {
                    TempData["Error"] = "Repair ticket not found.";
                    return RedirectToAction("LiveTracker");
                }

                bool isStaff = IsStaffOrAdmin(role);
                bool isOwner = (role == "Customer" && actorId.HasValue && ticket.UserId == actorId) ||
                               (role == "Customer" && !string.IsNullOrEmpty(userEmail) &&
                                string.Equals(ticket.CustomerContact, userEmail, StringComparison.OrdinalIgnoreCase));
                if (!isStaff && !isOwner)
                {
                    TempData["Error"] = "Permission denied: you can only cancel your own booking.";
                    return GoBack(ticket.TicketCode);
                }
                if (ticket.Status != "Booked")
                {
                    TempData["Error"] = $"Ticket {ticket.TicketCode} can no longer be cancelled because diagnostics have already started. Please contact the shop instead.";
                    return GoBack(ticket.TicketCode);
                }

                _db.CancelOrDeleteTicket(ticket.TicketId, permanentDelete: false, actorId, actorName, isStaff ? role : "Customer", cancelReason);
                _db.CancelDeliveryForTicket(ticket.TicketId, actorId, actorName, isStaff ? role : "Customer");
                TempData["Success"] = $"Ticket {ticket.TicketCode} has been cancelled.";
                return GoBack(ticket.TicketCode);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to cancel booking: " + ErrorText.Safe(ex);
                return GoBack(ticketCode);
            }
        }

        [HttpPost]
        public IActionResult SubmitReview(string ticketCode, int rating, string? comment)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            if (IsStaffOrAdmin(role))
            {
                TempData["Error"] = "Only the customer who owns this repair can leave a review.";
                return RedirectToAction("OrderDetails", new { ticketCode });
            }

            int? userId = HttpContext.Session.GetInt32("UserId");
            string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;
            string userName = HttpContext.Session.GetString("UserName") ?? "Customer";

            try
            {
                var ticket = _db.GetTicketByCode(ticketCode);
                if (ticket == null)
                {
                    TempData["Error"] = "Repair ticket not found.";
                    return RedirectToAction("LiveTracker");
                }

                bool isOwner = (role == "Customer" && userId.HasValue && ticket.UserId == userId) ||
                               (role == "Customer" && !string.IsNullOrEmpty(userEmail) &&
                                string.Equals(ticket.CustomerContact, userEmail, StringComparison.OrdinalIgnoreCase));
                if (!isOwner)
                {
                    TempData["Error"] = "Permission denied: you can only review your own order.";
                    return RedirectToAction("OrderDetails", new { ticketCode });
                }
                if (ticket.Status != "Completed")
                {
                    TempData["Error"] = "You can rate this repair once it has been completed and released.";
                    return RedirectToAction("OrderDetails", new { ticketCode });
                }

                _db.SubmitOrderReview(ticket.TicketId, ticket.TicketCode, userId, userName, rating, comment);
                TempData["Success"] = $"Thank you! Your {rating}-star review for {ticket.TicketCode} was saved.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to save review: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("OrderDetails", new { ticketCode });
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public async Task<IActionResult> RecordPayment(int ticketId, string paymentMethod, decimal amount, string? paymentReference, string returnTo = "staff")
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            if (!IsStaffOrAdmin(role))
            {
                TempData["Error"] = "Only staff or an administrator can record payments.";
                return RedirectToAction("Login");
            }

            var ticket = _db.GetTicketById(ticketId);
            string? redirectCode = ticket?.TicketCode;

            try
            {
                if (ticket == null) throw new InvalidOperationException("Repair ticket not found.");
                if (ticket.Status == "Cancelled") throw new InvalidOperationException("This booking was cancelled; payment can no longer be recorded.");
                if (ticket.PaymentStatus == "Paid") throw new InvalidOperationException("This ticket is already fully paid.");
                if (ticket.PaymentStatus == "Paid in Advance") throw new InvalidOperationException("This ticket is already fully paid in advance.");
                if (ticket.RemainingBalance <= 0) throw new InvalidOperationException("This ticket has no remaining balance to collect.");

                string method = (paymentMethod ?? string.Empty).Trim();
                if (method != "Cash" && method != "E-Wallet" && method != "Bank Transfer" && method != "Debit Card")
                    throw new InvalidOperationException("Choose Cash, GCash/Maya, Bank transfer, or Debit card.");
                if (amount <= 0)
                    throw new InvalidOperationException("Enter the amount received (greater than ₱0.00).");

                decimal cash = 0m, digital = 0m;
                string reference = "Counter";
                if (method == "Cash")
                {
                    cash = amount;
                }
                else
                {
                    if (amount > ticket.RemainingBalance)
                        throw new InvalidOperationException($"The amount cannot exceed the remaining balance of ₱{ticket.RemainingBalance:N2}.");
                    digital = amount;
                    string rawReference = (paymentReference ?? string.Empty).Trim();

                    if (method == "E-Wallet" || method == "Bank Transfer")
                    {
                        string? referenceError = ValidatePaymentReference(method, rawReference, out string cleanReference);
                        if (referenceError != null) throw new InvalidOperationException(referenceError);
                        string? duplicateTicket = _db.FindTicketWithPaymentReference(cleanReference, ticket.TicketCode);
                        if (duplicateTicket != null)
                            throw new InvalidOperationException($"Reference Exception: this reference number is already recorded on ticket {duplicateTicket}.");
                        reference = cleanReference;
                    }
                    else
                    {
                        if (!Regex.IsMatch(rawReference, @"^[A-Za-z0-9\- ]{4,20}$"))
                            throw new InvalidOperationException("Debit card reference: enter 4–20 letters, numbers, spaces, or dashes from the terminal slip.");
                        reference = rawReference;
                    }
                }

                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";

                _db.SubmitTicketPayment(ticket.TicketCode, method, reference, cash, digital, staffId, staffName,
                    allowBeforeCompletion: true, actorRole: role);

                _messenger.SendToContact(ticket.CustomerContact, $"Payment recorded for {ticket.TicketCode}",
                    $"{staffName} recorded ₱{amount:N2} via {method} for {ticket.TicketCode}.");
                if (ticket.UserId.HasValue)
                    await _live.NotifyUserAsync(ticket.UserId.Value, $"Payment recorded for {ticket.TicketCode}");

                TempData["Success"] = $"Recorded ₱{amount:N2} via {method} for {ticket.TicketCode}.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Payment recording error: " + ErrorText.Safe(ex);
            }

            return returnTo == "admin"
                ? RedirectToAction("AdminConsole", new { tab = "reports" })
                : RedirectToAction("StaffInbox", new { search = redirectCode });
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public async Task<IActionResult> ConfirmCashPayment(int ticketId)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                _db.ConfirmCashPaymentByStaff(ticketId, staffId, staffName);
                var ticket = _db.GetTicketById(ticketId);
                if (ticket != null)
                {
                    _messenger.SendToContact(ticket.CustomerContact, $"Payment verified: {ticket.TicketCode}",
                        $"Staff verified your full ₱{ticket.EstimatedTotal:N2} settlement for {ticket.TicketCode}. Your receipt is now marked Paid.");
                    if (ticket.UserId.HasValue)
                    {
                        await _live.NotifyUserAsync(ticket.UserId.Value, $"Payment verified for {ticket.TicketCode}");
                        await SendAutoChatAsync(ticket.UserId.Value, BuildPaymentCompletedChatMessage(ticket));
                    }
                }
                TempData["Success"] = "Full settlement verified and marked as Paid! Cash and digital totals were preserved.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Payment verification failed: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("StaffInbox");
        }

        // Walk-in customers often leave the device and go home; staff trigger this when it is done.
        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public async Task<IActionResult> NotifyWalkInPickup(int ticketId)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                var ticket = _db.GetTicketById(ticketId);
                if (ticket == null)
                {
                    TempData["Error"] = "Ticket not found.";
                    return RedirectToAction("StaffInbox");
                }
                if (!ticket.IsWalkIn)
                {
                    TempData["Error"] = "This pickup notice is for walk-in customers only. Online bookings receive automatic chat updates.";
                    return RedirectToAction("StaffInbox");
                }
                if (ticket.Status != "Ready for Pickup" && ticket.Status != "Completed")
                {
                    TempData["Error"] = $"Ticket {ticket.TicketCode} is '{ticket.Status}'. Mark it Ready for Pickup or Completed before notifying the customer.";
                    return RedirectToAction("StaffInbox");
                }

                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                _messenger.SendToContact(ticket.CustomerContact, $"Ready for pickup: {ticket.TicketCode}",
                    $"Your {ticket.DeviceModel} is finished and ready for pickup at AMR Tech Hub. Ticket {ticket.TicketCode}; amount due ₱{ticket.RemainingBalance:N2}.");
                if (ticket.UserId.HasValue)
                    await SendAutoChatAsync(ticket.UserId.Value, BuildReadyForPickupChatMessage(ticket), staffId);

                string stampedNote = $"{ticket.TechnicianNotes} [Walk-in pickup notice sent to {ticket.CustomerContact} by {staffName} on {DateTime.Now:MMM dd, yyyy hh:mm tt}.]".Trim();
                _db.UpdateTicketByStaff(ticketId, ticket.Status, stampedNote, null, 0m, staffId, staffName);
                await _live.NotifyStaffAsync($"Pickup notice sent for walk-in {ticket.TicketCode}", ticket.TicketCode);

                TempData["Success"] = ticket.UserId.HasValue
                    ? $"Pickup notice sent to {ticket.CustomerName} in chat and queued to {ticket.CustomerContact}."
                    : $"Pickup notice queued to {ticket.CustomerContact} via {(ticket.CustomerContact.Contains('@') ? "email" : "SMS")}. The customer has no linked account, so give them a call too.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Pickup notice failed: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("StaffInbox");
        }

        // ==================== STAFF WORKSPACE, ACCOUNTS & CATALOG CRUD ====================
        [HttpGet]
        [RequireRole("Staff", "Admin")]
        public IActionResult StaffInbox(string? search, string? statusFilter, string? channel, string? deviceType, string? tab, int page = 1)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            if (!IsStaffOrAdmin(role))
            {
                TempData["Error"] = "Staff workspace requires a Staff or Admin account sign-in.";
                return RedirectToAction("Login");
            }

            try
            {
                const int pageSize = 20;
                string channelFilter = channel == "Walk-in" || channel == "Booking" ? channel : "All";
                string deviceFilter = deviceType == "Phone" || deviceType == "Laptop" || deviceType == "Computer" ? deviceType : "All";
                ViewData["InitialStaffTab"] = tab ?? "tickets";
                var allTickets = _db.GetTickets();
                var paged = _db.GetTicketsPage(search, statusFilter, page, pageSize, channelFilter, deviceFilter);

                int totalPages = Math.Max(1, (int)Math.Ceiling(paged.Total / (double)pageSize));
                int currentPage = Math.Clamp(page, 1, totalPages);
                if (currentPage != page)
                    paged = _db.GetTicketsPage(search, statusFilter, currentPage, pageSize, channelFilter, deviceFilter);

                var vm = new StaffInboxViewModel
                {
                    Tickets = paged.Items,
                    AllTickets = allTickets,
                    CompletedTickets = allTickets.Where(t => t.Status == "Completed").OrderByDescending(t => t.UpdatedAt).ToList(),
                    CancelledTickets = allTickets.Where(t => t.Status == "Cancelled").OrderByDescending(t => t.UpdatedAt).ToList(),
                    Page = currentPage,
                    PageSize = pageSize,
                    FilteredTotal = paged.Total,
                    Services = _db.GetAllServices(activeOnly: false),
                    Devices = _db.GetAllDevices(),
                    TotalTickets = allTickets.Count,
                    ActiveRepairs = allTickets.Count(t => t.Status != "Completed" && t.Status != "Cancelled"),
                    PendingQuotes = allTickets.Count(t => t.QuoteStatus == "Pending"),
                    ProjectedRevenue = allTickets.Where(t => t.Status != "Cancelled" && t.PaymentStatus == "Paid").Sum(t => t.EstimatedTotal),
                    PendingUnpaidAmount = allTickets.Where(t => t.Status != "Cancelled" && t.PaymentStatus != "Paid").Sum(t => t.RemainingBalance),
                    SearchQuery = search ?? string.Empty,
                    StatusFilter = string.IsNullOrWhiteSpace(statusFilter) ? "All" : statusFilter,
                    ChannelFilter = channelFilter,
                    DeviceTypeFilter = deviceFilter,
                    CurrentStaffId = HttpContext.Session.GetInt32("UserId") ?? 0,
                    StaffName = HttpContext.Session.GetString("UserName") ?? "AMR Staff"
                };

                return View(vm);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error loading Staff Workspace: " + ErrorText.Safe(ex);
                return View(new StaffInboxViewModel());
            }
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult DeleteUserAccount(int userId)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
            {
                TempData["Error"] = "Registered account management is restricted to administrators.";
                return RedirectToAction("Login");
            }

            try
            {
                int currentStaffId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string staffName = HttpContext.Session.GetString("UserName") ?? "AMR Staff";
                var result = _db.DeleteUserAccount(userId, currentStaffId, staffName, "Admin");
                if (result.Success)
                {
                    TempData["Success"] = result.Message;
                }
                else
                {
                    TempData["Error"] = result.Message;
                }
                return RedirectToAction("AdminConsole", new { tab = "users" });
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error deleting account: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "users" });
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public async Task<IActionResult> UpdateTicket(int ticketId, string status, string technicianNotes, string? quoteDescription, decimal quoteAmount, string? cancelReason)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                string cleanCancelReason = (cancelReason ?? string.Empty).Trim();
                if (cleanCancelReason.Length > 200) cleanCancelReason = cleanCancelReason[..200];
                if (string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase) && cleanCancelReason.Length == 0)
                {
                    TempData["Error"] = "Cancellation Exception: add a short reason before marking a ticket as Cancelled.";
                    return RedirectToAction("StaffInbox");
                }

                if (!string.IsNullOrWhiteSpace(quoteDescription) && quoteAmount <= 0)
                {
                    TempData["Error"] = "Add-on cost must be greater than ₱0.00 when entering a mid-repair quote.";
                    return RedirectToAction("StaffInbox");
                }

                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                var priorTicket = _db.GetTicketById(ticketId);
                bool sentQuote = _db.UpdateTicketByStaff(ticketId, status, technicianNotes, quoteDescription, quoteAmount, staffId, staffName, cleanCancelReason);
                bool cancelledByBench = string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase);
                if (cancelledByBench)
                    _db.CancelDeliveryForTicket(ticketId, staffId, staffName, "Staff");
                var updatedTicket = _db.GetTicketById(ticketId);
                if (updatedTicket != null)
                {
                    string subject = sentQuote ? $"Add-on quote for {updatedTicket.TicketCode}" : $"Repair update: {updatedTicket.TicketCode}";
                    string body = sentQuote
                        ? $"{updatedTicket.TicketCode} has a new add-on quote: {quoteDescription?.Trim()} (+₱{quoteAmount:N2}). Approve or decline it in Live Tracker."
                        : cancelledByBench
                            ? $"{updatedTicket.TicketCode} was cancelled. Reason: {cleanCancelReason}"
                            : $"{updatedTicket.TicketCode} was updated to '{status}'. {technicianNotes}".Trim();
                    _messenger.SendToContact(updatedTicket.CustomerContact, subject, body);
                    if (updatedTicket.UserId.HasValue)
                        await _live.NotifyUserAsync(updatedTicket.UserId.Value, subject);

                    // Automated pickup notice with order details the moment the bench marks it Ready for Pickup.
                    bool becameReady = string.Equals(status, "Ready for Pickup", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(priorTicket?.Status, "Ready for Pickup", StringComparison.OrdinalIgnoreCase);
                    bool becameCompleted = string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(priorTicket?.Status, "Completed", StringComparison.OrdinalIgnoreCase);

                    Delivery? returnLeg = null;
                    bool returnCreated = false;
                    if ((becameReady || becameCompleted) && !updatedTicket.IsWalkIn)
                    {
                        (returnLeg, returnCreated) = _db.CreateLokomoveReturn(updatedTicket);
                        if (returnLeg?.Status is "Delivered" or "Cancelled") returnLeg = null;
                    }
                    if (returnCreated && returnLeg != null)
                    {
                        if (returnLeg.CourierUserId.HasValue)
                            await _live.NotifyUserAsync(returnLeg.CourierUserId.Value,
                                $"{updatedTicket.TicketCode} is ready — return it to {updatedTicket.CustomerName}. Open Lokomove to accept.");
                        else
                            await _live.NotifyCouriersAsync($"New Lokomove return job: {updatedTicket.TicketCode} is ready at AMR Tech Hub.");
                    }

                    if (becameReady && updatedTicket.UserId.HasValue)
                        await SendAutoChatAsync(updatedTicket.UserId.Value, BuildReadyForPickupChatMessage(updatedTicket, returnLeg), staffId);
                    if (becameCompleted && updatedTicket.UserId.HasValue)
                        await SendAutoChatAsync(updatedTicket.UserId.Value, BuildCompletedChatMessage(updatedTicket, returnLeg), staffId);

                    string returnNote = returnCreated && returnLeg != null
                        ? returnLeg.CourierUserId.HasValue
                            ? $" Lokomove return assigned to {returnLeg.CourierName ?? "the pickup rider"} — they were notified to bring it back (collect ₱{returnLeg.CollectionAmount:N2} via {returnLeg.CollectionMethod})."
                            : $" Lokomove return job sent to all riders (collect ₱{returnLeg.CollectionAmount:N2} via {returnLeg.CollectionMethod})."
                        : string.Empty;
                    TempData["Success"] = sentQuote
                        ? $"Ticket updated to '{status}' and mid-repair quote request sent to customer!"
                        : cancelledByBench
                            ? $"Ticket cancelled. Reason: {cleanCancelReason}"
                            : $"Ticket updated to '{status}'.{returnNote}";
                }
                else
                {
                    TempData["Success"] = sentQuote
                        ? $"Ticket updated to '{status}' and mid-repair quote request sent to customer!"
                        : $"Ticket updated to '{status}'.";
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error updating ticket: " + ErrorText.Safe(ex);
            }

            return RedirectToAction("StaffInbox");
        }

        [HttpPost]
        public IActionResult BookReturnDelivery(string ticketCode, string deliveryAddress, string? deliveryContact, string? paymentMethod)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            var ticket = _db.GetTicketByCode(ticketCode?.Trim() ?? string.Empty);
            if (ticket == null)
            {
                TempData["Error"] = "Repair ticket not found.";
                return RedirectToAction("LiveTracker");
            }

            if (!IsStaffOrAdmin(role))
            {
                int? userId = HttpContext.Session.GetInt32("UserId");
                string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;
                bool isOwner = role == "Customer" && userId.HasValue &&
                    (ticket.UserId == userId || (!string.IsNullOrEmpty(userEmail) &&
                        string.Equals(ticket.CustomerContact, userEmail, StringComparison.OrdinalIgnoreCase)));
                if (!isOwner)
                {
                    TempData["Error"] = "Permission denied: this order belongs to another customer account.";
                    return RedirectToAction("LiveTracker");
                }
            }

            if (!string.IsNullOrWhiteSpace(deliveryContact) &&
                !DatabaseHelper.TryNormalizeContact(deliveryContact, out _, out _))
            {
                TempData["Error"] = DatabaseHelper.ContactException;
                return RedirectToAction("OrderDetails", new { ticketCode = ticket.TicketCode });
            }

            try
            {
                string contact = string.IsNullOrWhiteSpace(deliveryContact) ? ticket.CustomerContact : deliveryContact.Trim();
                var result = _db.CreateReturnDelivery(ticket, deliveryAddress ?? string.Empty, contact, paymentMethod);
                TempData[result.Delivery != null ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Return delivery error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("OrderDetails", new { ticketCode = ticket.TicketCode });
        }

        [HttpPost]
        public IActionResult SetReturnPayment(int deliveryId, string ticketCode, string paymentMethod)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            var ticket = _db.GetTicketByCode(ticketCode?.Trim() ?? string.Empty);
            if (ticket == null)
            {
                TempData["Error"] = "Repair ticket not found.";
                return RedirectToAction("LiveTracker");
            }

            if (!IsStaffOrAdmin(role))
            {
                int? userId = HttpContext.Session.GetInt32("UserId");
                string userEmail = HttpContext.Session.GetString("UserEmail") ?? string.Empty;
                bool isOwner = role == "Customer" && userId.HasValue &&
                    (ticket.UserId == userId || (!string.IsNullOrEmpty(userEmail) &&
                        string.Equals(ticket.CustomerContact, userEmail, StringComparison.OrdinalIgnoreCase)));
                if (!isOwner)
                {
                    TempData["Error"] = "Permission denied: this order belongs to another customer account.";
                    return RedirectToAction("LiveTracker");
                }
            }

            try
            {
                int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string actorName = HttpContext.Session.GetString("UserName") ?? "Customer";
                var result = _db.SetReturnCollectionMethod(deliveryId, paymentMethod, actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Return delivery error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("OrderDetails", new { ticketCode = ticket.TicketCode });
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public IActionResult AddDeviceModel(string deviceType, string brand, string modelName)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(modelName))
                {
                    TempData["Error"] = "Brand and Model Name are required.";
                    return RedirectToAction("StaffInbox");
                }
                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                _db.AddDeviceModel(deviceType, brand, modelName, staffId, staffName);
                TempData["Success"] = $"Added '{brand} {modelName}' ({deviceType}) to DeviceCatalog!";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error adding device model: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("StaffInbox");
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public IActionResult AddService(string serviceName, string deviceCategory, string brandScope, string description, decimal basePrice, string turnaroundEstimate, int warrantyDays)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                if (string.IsNullOrWhiteSpace(serviceName) || basePrice <= 0)
                {
                    TempData["Error"] = "Service Name and a valid Base Price (> ₱0.00) are required.";
                    return RedirectToAction("StaffInbox");
                }
                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                _db.AddService(serviceName, deviceCategory, brandScope, description, basePrice, turnaroundEstimate, warrantyDays, staffId, staffName);
                TempData["Success"] = $"New service '{serviceName}' added to catalog.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error adding service: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("StaffInbox");
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public IActionResult UpdateService(int serviceId, decimal basePrice, string turnaroundEstimate, bool isActive)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                if (basePrice <= 0)
                {
                    TempData["Error"] = "Base price must be greater than ₱0.00.";
                    return RedirectToAction("StaffInbox");
                }
                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                _db.UpdateServicePrice(serviceId, basePrice, turnaroundEstimate, isActive, staffId, staffName);
                TempData["Success"] = "Service catalog item updated.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error updating service: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("StaffInbox");
        }

        [HttpPost]
        [RequireRole("Staff", "Admin")]
        public IActionResult DeleteService(int serviceId)
        {
            if (!IsStaffOrAdmin(HttpContext.Session.GetString("UserRole")))
                return RedirectToAction("Login");

            try
            {
                int? staffId = HttpContext.Session.GetInt32("UserId");
                string staffName = HttpContext.Session.GetString("UserName") ?? "Staff";
                _db.DeleteService(serviceId, staffId, staffName);
                TempData["Success"] = "Service removed from catalog.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error deleting service: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("StaffInbox");
        }

        // ==================== ADMIN CONSOLE ====================
        [HttpGet]
        [RequireRole("Admin")]
        public IActionResult AdminConsole(string? tab, string? search, string? invSearch, string? invCategory, string? invDevice, bool invLowStock = false)
        {
            string role = HttpContext.Session.GetString("UserRole") ?? "Guest";
            if (role != "Admin")
            {
                TempData["Error"] = "The Admin Console requires an Administrator sign-in.";
                return RedirectToAction("Login");
            }

            if (string.Equals(tab, "couriers", StringComparison.OrdinalIgnoreCase))
                return RedirectToAction("Couriers");

            try
            {
                var allTickets = _db.GetTickets();
                var users = _db.GetAllUsers();

                string inventorySearch = (invSearch ?? string.Empty).Trim();
                string inventoryCategory = Array.IndexOf(DatabaseHelper.InventoryCategories, invCategory) >= 0 ? invCategory! : "All";
                string inventoryDevice = Array.IndexOf(new[] { "Phone", "Laptop", "Computer", "Universal" }, invDevice) >= 0 ? invDevice! : "All";

                var allParts = new List<Models.InventoryPart>();
                var movements = new List<Models.InventoryMovement>();
                try
                {
                    allParts = _db.GetInventoryParts();
                    movements = _db.GetInventoryMovements(10);
                }
                catch
                {
                    // Inventory schema may not exist yet on a brand-new database; keep the console usable.
                }

                var couriers = new List<Models.CourierProfile>();
                var deliveries = new List<Models.Delivery>();
                try
                {
                    couriers = _db.GetCouriers();
                    deliveries = _db.GetDeliveries(200);
                }
                catch
                {
                    // Lokomove tables are created on startup; keep the console usable during a cold migration.
                }

                var filteredParts = allParts.Where(p =>
                {
                    if (inventoryCategory != "All" && p.Category != inventoryCategory) return false;
                    if (inventoryDevice != "All" && p.DeviceType != inventoryDevice && p.DeviceType != "Universal") return false;
                    if (invLowStock && !p.IsLowStock && !p.IsOutOfStock) return false;
                    if (inventorySearch.Length > 0)
                    {
                        string haystack = $"{p.PartName} {p.Brand} {p.CompatibleModels} {p.Supplier} {p.StorageLocation} {p.Category}".ToLowerInvariant();
                        if (!haystack.Contains(inventorySearch.ToLowerInvariant())) return false;
                    }
                    return true;
                }).ToList();

                var vm = new AdminConsoleViewModel
                {
                    ActiveUsers = users,
                    AllTickets = allTickets,
                    Tickets = allTickets.Take(150).ToList(),
                    RecentLogins = _db.GetRecentLoginHistory(40),
                    AuditLogs = _db.GetAuditLogs(100),
                    SearchQuery = search ?? string.Empty,
                    CurrentAdminId = HttpContext.Session.GetInt32("UserId") ?? 0,
                    CurrentAdminName = HttpContext.Session.GetString("UserName") ?? "Administrator",
                    InitialTab = string.IsNullOrWhiteSpace(tab) ? "overview" : tab,
                    CustomerCount = users.Count(u => u.Role == "Customer"),
                    StaffCount = users.Count(u => u.Role == "Staff"),
                    AdminCount = users.Count(u => u.Role == "Admin"),
                    TotalTickets = allTickets.Count,
                    ActiveRepairs = allTickets.Count(t => t.Status != "Completed" && t.Status != "Cancelled"),
                    PendingQuotes = allTickets.Count(t => t.QuoteStatus == "Pending"),
                    ProjectedRevenue = allTickets.Where(t => t.Status != "Cancelled" && t.PaymentStatus == "Paid").Sum(t => t.EstimatedTotal),
                    PendingUnpaidAmount = allTickets.Where(t => t.Status != "Cancelled" && t.PaymentStatus != "Paid").Sum(t => t.RemainingBalance),
                    InventoryParts = filteredParts,
                    InventoryMovements = movements,
                    InventoryCategories = DatabaseHelper.InventoryCategories.ToList(),
                    InventorySearch = inventorySearch,
                    InventoryCategory = inventoryCategory,
                    InventoryDevice = inventoryDevice,
                    InventoryLowStockOnly = invLowStock,
                    InventoryTotalParts = allParts.Count,
                    InventoryTotalUnits = allParts.Sum(p => p.QuantityInStock),
                    InventoryLowStockCount = allParts.Count(p => p.IsLowStock),
                    InventoryOutOfStockCount = allParts.Count(p => p.IsOutOfStock),
                    InventoryStockValue = allParts.Sum(p => p.StockValue),
                    InventorySupplierOptions = allParts.Select(p => p.Supplier).Where(s => !string.IsNullOrWhiteSpace(s))
                        .Select(s => s!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList(),
                    InventoryLocationOptions = allParts.Select(p => p.StorageLocation).Where(s => !string.IsNullOrWhiteSpace(s))
                        .Select(s => s!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList(),
                    Couriers = couriers,
                    Deliveries = deliveries,
                    CourierCount = couriers.Count(c => c.IsActive),
                    CouriersAvailable = couriers.Count(c => c.IsActive && c.IsAvailable),
                    PendingApprovals = deliveries.Count(d => d.Status == "Pending Approval"),
                    PickupsAwaiting = deliveries.Count(d => d.Status == "Awaiting Courier"),
                    ActiveDeliveries = deliveries.Count(d => d.IsActive),
                    DeliveredToday = deliveries.Count(d => d.Status == "Delivered" && d.DeliveredAt?.Date == DateTime.Now.Date),
                    DeliveryFees = deliveries.Where(d => d.Status == "Delivered").Sum(d => d.Fee)
                };
                return View(vm);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error loading Admin Console: " + ErrorText.Safe(ex);
                return View(new AdminConsoleViewModel());
            }
        }

        [HttpGet]
        [RequireRole("Admin")]
        public IActionResult Couriers()
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
            {
                TempData["Error"] = "The Couriers desk requires an Administrator sign-in.";
                return RedirectToAction("Login");
            }

            try
            {
                var couriers = new List<Models.CourierProfile>();
                var deliveries = new List<Models.Delivery>();
                try
                {
                    couriers = _db.GetCouriers();
                    deliveries = _db.GetDeliveries(200);
                }
                catch
                {
                    // Lokomove tables are created on startup; keep the page usable during a cold migration.
                }

                var vm = new AdminConsoleViewModel
                {
                    Couriers = couriers,
                    Deliveries = deliveries,
                    CourierCount = couriers.Count(c => c.IsActive),
                    CouriersAvailable = couriers.Count(c => c.IsActive && c.IsAvailable),
                    PendingApprovals = deliveries.Count(d => d.Status == "Pending Approval"),
                    PickupsAwaiting = deliveries.Count(d => d.Status == "Awaiting Courier"),
                    ActiveDeliveries = deliveries.Count(d => d.IsActive),
                    DeliveredToday = deliveries.Count(d => d.Status == "Delivered" && d.DeliveredAt?.Date == DateTime.Now.Date),
                    DeliveryFees = deliveries.Where(d => d.Status == "Delivered").Sum(d => d.Fee)
                };
                return View(vm);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error loading the Couriers desk: " + ErrorText.Safe(ex);
                return View(new AdminConsoleViewModel());
            }
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminSaveInventoryPart(int partId, string? partName, string? category, string? deviceType,
            string? brand, string? compatibleModels, int reorderLevel, decimal unitCost, int initialQuantity,
            string? supplier, string? storageLocation, string? notes)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            try
            {
                int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
                var result = partId > 0
                    ? _db.UpdateInventoryPart(partId, partName ?? string.Empty, category ?? "Other", deviceType ?? "Universal",
                        brand ?? "Universal", compatibleModels, reorderLevel, unitCost, supplier, storageLocation, notes, actorId, actorName)
                    : _db.AddInventoryPart(partName ?? string.Empty, category ?? "Other", deviceType ?? "Universal",
                        brand ?? "Universal", compatibleModels, Math.Max(0, initialQuantity), reorderLevel, unitCost,
                        supplier, storageLocation, notes, actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to save inventory part: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "inventory" });
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminAdjustInventoryStock(int partId, int direction, int quantity, string? reason, string? notes)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            try
            {
                int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
                int delta = (direction < 0 ? -1 : 1) * Math.Clamp(quantity, 1, 100000);
                var result = _db.AdjustInventoryStock(partId, delta, reason ?? "Correction", notes, actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to update stock: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "inventory" });
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminDeleteInventoryPart(int partId)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            try
            {
                int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
                var result = _db.DeleteInventoryPart(partId, actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to remove part: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "inventory" });
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminSetRole(int userId, string newRole)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            try
            {
                int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
                var result = _db.AdminSetUserRole(userId, newRole, actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to update role: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "users" });
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminResetPassword(int userId, string newPassword)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            try
            {
                int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
                string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
                var result = _db.AdminResetUserPassword(userId, newPassword, actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to reset password: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "users" });
        }

        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminCreateTeamAccount(string lastName, string firstName, string? middleName, string email, string phone, string? staffPosition, string password, string role)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            string cleanRole = role == "Admin" ? "Admin" : "Staff";

            if (string.IsNullOrWhiteSpace(lastName) || string.IsNullOrWhiteSpace(firstName) ||
                string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                TempData["Error"] = "Last name, first name, email, and password are required.";
                return RedirectToAction("AdminConsole", new { tab = "team" });
            }
            if (!DatabaseHelper.IsValidName(lastName) || !DatabaseHelper.IsValidName(firstName) ||
                (!string.IsNullOrWhiteSpace(middleName) && !DatabaseHelper.IsValidName(middleName)))
            {
                TempData["Error"] = DatabaseHelper.NameException;
                return RedirectToAction("AdminConsole", new { tab = "team" });
            }

            if (!DatabaseHelper.IsValidEmail(email))
            {
                TempData["Error"] = DatabaseHelper.EmailExceptionFor(email);
                return RedirectToAction("AdminConsole", new { tab = "team" });
            }
            if (!DatabaseHelper.TryNormalizePhone(phone, out string cleanPhone))
            {
                TempData["Error"] = DatabaseHelper.PhoneException;
                return RedirectToAction("AdminConsole", new { tab = "team" });
            }
            string? passwordError = DatabaseHelper.ValidatePasswordStrength(password);
            if (passwordError != null)
            {
                TempData["Error"] = passwordError;
                return RedirectToAction("AdminConsole", new { tab = "team" });
            }

            try
            {
                var result = _db.RegisterUser(lastName, firstName, middleName, email, cleanPhone, "AMR Main Branch", staffPosition, password, cleanRole);
                TempData[result.Success ? "Success" : "Error"] = result.Success
                    ? $"{cleanRole} account created for {email.Trim()}."
                    : result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to create account: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("AdminConsole", new { tab = "team" });
        }

        // ==================== SCAN-TO-PAY QR (E-WALLET) ====================
        // Renders the custom AMR payment QR for a ticket. The QR points at the
        // public confirmation page; the token protects the link from guessing.
        [HttpPost]
        [RequireRole("Admin")]
        public IActionResult AdminCreateCourier(string lastName, string firstName, string? middleName, string email, string phone,
            string? vehicleType, string? plateNumber, string? serviceArea, string password)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            string cleanFirst = (firstName ?? string.Empty).Trim();
            string cleanLast = (lastName ?? string.Empty).Trim();
            string cleanEmail = (email ?? string.Empty).Trim();
            if (!DatabaseHelper.IsValidName(cleanLast) || !DatabaseHelper.IsValidName(cleanFirst))
            {
                TempData["Error"] = "Courier Exception: " + DatabaseHelper.NameRule;
                return RedirectToAction("Couriers");
            }
            if (!DatabaseHelper.TryNormalizePhone(phone, out string cleanPhone))
            {
                TempData["Error"] = "Courier Exception: " + DatabaseHelper.PhoneException;
                return RedirectToAction("Couriers");
            }
            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            {
                TempData["Error"] = "Courier Exception: the password must be at least 8 characters long.";
                return RedirectToAction("Couriers");
            }
            if (!DatabaseHelper.IsValidEmail(cleanEmail))
            {
                TempData["Error"] = "Courier Exception: " + DatabaseHelper.EmailExceptionFor(cleanEmail);
                return RedirectToAction("Couriers");
            }
            if (_db.GetAllUsers().Any(u => string.Equals(u.Email, cleanEmail, StringComparison.OrdinalIgnoreCase)))
            {
                TempData["Error"] = $"Courier Exception: {cleanEmail} is already registered. Use a different email for this rider.";
                return RedirectToAction("Couriers");
            }

            try
            {
                var result = _db.CreateCourierAccount(cleanLast, cleanFirst, middleName, cleanEmail, cleanPhone, vehicleType, plateNumber, serviceArea, password);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to create the Lokomove rider: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Couriers");
        }

        [HttpPost]
        [RequireRole("Admin")]
        public async Task<IActionResult> AdminAssignCourier(int deliveryId, int courierUserId)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";

            var rider = _db.GetCourierProfile(courierUserId);
            if (rider == null || !rider.IsActive)
            {
                TempData["Error"] = "Courier Exception: that rider account is inactive or no longer exists. Pick another rider.";
                return RedirectToAction("Couriers");
            }
            if (!rider.IsAvailable)
            {
                TempData["Error"] = $"Courier Exception: {rider.FullName} is currently offline. Assign an online rider or broadcast the pickup instead.";
                return RedirectToAction("Couriers");
            }

            try
            {
                bool ok = _db.AssignCourier(deliveryId, courierUserId, actorId, actorName);
                if (ok)
                {
                    TempData["Success"] = "Pickup assigned. The Lokomove rider was notified and can accept or decline.";
                    await _live.NotifyUserAsync(courierUserId, "New Lokomove pickup assigned to you — open Lokomove to accept or decline.");
                    await _live.NotifyCouriersAsync("A pickup was assigned. Check your Lokomove dashboard.");
                }
                else
                {
                    TempData["Error"] = "Unable to assign that pickup. It may already be accepted or the rider is unavailable.";
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to assign the pickup: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Couriers");
        }

        [HttpPost]
        [RequireRole("Admin")]
        public async Task<IActionResult> AdminBroadcastPickup(int deliveryId)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
            try
            {
                bool ok = _db.BroadcastPickup(deliveryId, actorId, actorName);
                if (ok)
                {
                    TempData["Success"] = "Pickup broadcast to all available Lokomove riders.";
                    await _live.NotifyCouriersAsync("A pickup is open to all riders — first to accept gets it.");
                }
                else
                {
                    TempData["Error"] = "This pickup can no longer be broadcast. It may already be accepted.";
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Unable to broadcast the pickup: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Couriers");
        }

        [HttpPost]
        [RequireRole("Admin")]
        public async Task<IActionResult> AdminApprovePickup(int deliveryId)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
            try
            {
                var result = _db.ApprovePickup(deliveryId, actorId, actorName);
                if (result.Success)
                {
                    TempData["Success"] = result.Message;
                    await _live.NotifyCouriersAsync("A Lokomove pickup was approved — open Lokomove to accept it.");
                }
                else
                {
                    TempData["Error"] = result.Message;
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Couriers");
        }

        [HttpPost]
        [RequireRole("Admin")]
        public async Task<IActionResult> AdminRejectPickup(int deliveryId, string? reason)
        {
            if (HttpContext.Session.GetString("UserRole") != "Admin")
                return RedirectToAction("Login");

            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 4)
            {
                TempData["Error"] = "Pickup Exception: please give the customer a short reason (at least 4 characters) for declining the pickup.";
                return RedirectToAction("Couriers");
            }

            int actorId = HttpContext.Session.GetInt32("UserId") ?? 0;
            string actorName = HttpContext.Session.GetString("UserName") ?? "Administrator";
            try
            {
                var result = _db.RejectPickup(deliveryId, reason.Trim(), actorId, actorName);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Couriers");
        }

        [HttpGet]
        public IActionResult PaymentQr(string ticketCode)
        {
            if (HttpContext.Session.GetInt32("UserId") == null || string.IsNullOrWhiteSpace(ticketCode))
                return NotFound();

            var ticket = _db.GetTicketByCode(ticketCode);
            if (ticket == null || ticket.Status == "Cancelled")
                return NotFound();

            string token = _db.GetOrCreatePayToken(ticket.TicketCode);
            if (string.IsNullOrEmpty(token))
                return NotFound();

            string payUrl = Url.Action("ScanPay", "Home", new { token }, Request.Scheme)!;
            using QRCodeGenerator generator = new();
            using QRCodeData data = generator.CreateQrCode(payUrl, QRCodeGenerator.ECCLevel.Q);
            byte[] png = new PngByteQRCode(data).GetGraphic(8);

            Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            return File(png, "image/png");
        }

        [HttpGet]
        public IActionResult ScanPay(string? token)
        {
            var ticket = string.IsNullOrWhiteSpace(token) ? null : _db.GetTicketByPayToken(token);
            var vm = new QrPayViewModel
            {
                Token = token ?? string.Empty,
                Ticket = ticket,
                Error = TempData["QrError"] as string,
                PaidAmount = TempData["QrPaidAmount"] is decimal paid ? paid : null,
                PaymentReference = TempData["QrPaidRef"] as string
            };
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ScanPayConfirm(string token, string? amount)
        {
            var ticket = string.IsNullOrWhiteSpace(token) ? null : _db.GetTicketByPayToken(token);
            if (ticket == null)
            {
                TempData["QrError"] = "This payment link is invalid or has expired. Ask the front desk for a fresh QR code.";
                return RedirectToAction("ScanPay", new { token });
            }
            if (ticket.Status == "Cancelled")
            {
                TempData["QrError"] = "This repair booking was cancelled, so it can no longer accept payments.";
                return RedirectToAction("ScanPay", new { token });
            }
            if (ticket.PaymentStatus == "Paid" || ticket.PaymentStatus == "Paid in Advance" || ticket.RemainingBalance <= 0)
            {
                TempData["QrError"] = "This repair order is already fully paid. No further payment is needed.";
                return RedirectToAction("ScanPay", new { token });
            }

            string raw = (amount ?? string.Empty).Trim();
            if (!Regex.IsMatch(raw, @"^\d{1,7}(\.\d{1,2})?$"))
            {
                TempData["QrError"] = "Amount Exception: numbers only are accepted (up to two decimal places), for example 1000 or 1250.50.";
                return RedirectToAction("ScanPay", new { token });
            }
            decimal value = decimal.Parse(raw, CultureInfo.InvariantCulture);
            if (value <= 0)
            {
                TempData["QrError"] = "Enter an amount greater than ₱0.00.";
                return RedirectToAction("ScanPay", new { token });
            }
            if (value > ticket.RemainingBalance)
            {
                TempData["QrError"] = $"The amount exceeds the remaining balance of ₱{ticket.RemainingBalance:N2}.";
                return RedirectToAction("ScanPay", new { token });
            }

            try
            {
                string reference = "GCash QR • Ref #" + GenerateNumericCode(12);
                _db.SubmitTicketPayment(ticket.TicketCode, "E-Wallet", reference, 0m, value, null,
                    "QR Scan-to-Pay", allowBeforeCompletion: ticket.Status != "Completed");
                _messenger.SendToContact(ticket.CustomerContact, $"Payment received for {ticket.TicketCode}",
                    $"₱{value:N2} was received via the AMR scan-to-pay QR for {ticket.TicketCode}. The receipt reference is {reference}.");
                await _live.NotifyStaffAsync($"QR e-wallet payment ₱{value:N2} received for {ticket.TicketCode}", ticket.TicketCode);
                TempData["QrPaidAmount"] = value;
                TempData["QrPaidRef"] = reference;
                if (ticket.UserId.HasValue)
                {
                    var paidTicket = _db.GetTicketByCode(ticket.TicketCode);
                    if (paidTicket != null && (paidTicket.PaymentStatus == "Paid" || paidTicket.PaymentStatus == "Paid in Advance"))
                        await SendAutoChatAsync(ticket.UserId.Value, BuildPaymentCompletedChatMessage(paidTicket));
                }
            }
            catch (Exception ex)
            {
                TempData["QrError"] = "Payment could not be completed: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("ScanPay", new { token });
        }


        private static string GenerateNumericCode(int length)
        {
            Span<char> chars = stackalloc char[length];
            for (int i = 0; i < length; i++) chars[i] = (char)('0' + Random.Shared.Next(0, 10));
            return new string(chars);
        }

        // ==================== PUBLIC PAGES ====================
        [HttpGet]
        public IActionResult Terms() => View();

        [HttpGet]
        public IActionResult Privacy() => View();

        [HttpGet]
        public IActionResult Error() => View();
    }
}
