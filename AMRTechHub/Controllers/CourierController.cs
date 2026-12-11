using System;
using Microsoft.AspNetCore.Mvc;
using AMRTechHub.Data;
using AMRTechHub.Infrastructure;
using AMRTechHub.Models;
using AMRTechHub.Services;

namespace AMRTechHub.Controllers
{
    // Lokomove rider workspace: riders accept or decline pickup jobs, collect the device
    // from the customer, and deliver it to the AMR Tech Hub counter.
    [RequireRole("Courier")]
    public class CourierController : Controller
    {
        private readonly DatabaseHelper _db;
        private readonly LiveUpdatesService _live;

        public CourierController(DatabaseHelper db, LiveUpdatesService live)
        {
            _db = db;
            _live = live;
        }

        private bool TryGetCourier(out int courierId)
        {
            courierId = HttpContext.Session.GetInt32("UserId") ?? 0;
            return HttpContext.Session.GetString("UserRole") == "Courier" && courierId > 0;
        }

        [HttpGet]
        public IActionResult Dashboard()
        {
            if (!TryGetCourier(out int courierId))
            {
                TempData["Error"] = "Sign in with a Lokomove rider account to open the courier workspace.";
                return RedirectToAction("Login", "Home");
            }

            try
            {
                var profile = _db.GetCourierProfile(courierId);
                if (profile == null)
                {
                    TempData["Error"] = "Courier profile not found. Ask an administrator to check your Lokomove account.";
                    return RedirectToAction("Login", "Home");
                }

                var earnings = _db.GetCourierEarnings(courierId);
                var vm = new CourierDashboardViewModel
                {
                    Profile = profile,
                    Available = _db.GetAvailablePickups(),
                    ActiveJobs = _db.GetCourierJobs(courierId),
                    History = _db.GetCourierHistory(courierId),
                    TodayEarnings = earnings.TodayEarnings,
                    DeliveredToday = earnings.DeliveredToday,
                    DeliveredTotal = earnings.DeliveredTotal
                };
                return View(vm);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
                return View(new CourierDashboardViewModel { Profile = new CourierProfile { UserId = courierId, FullName = HttpContext.Session.GetString("UserName") ?? "Rider" } });
            }
        }

        [HttpPost]
        public IActionResult ToggleAvailability()
        {
            if (!TryGetCourier(out int courierId))
                return RedirectToAction("Login", "Home");

            try
            {
                var profile = _db.GetCourierProfile(courierId);
                if (profile == null) return RedirectToAction("Dashboard");

                bool next = !profile.IsAvailable;
                _db.SetCourierAvailability(courierId, next);
                TempData["Success"] = next
                    ? "You are online. New Lokomove pickup jobs will appear here."
                    : "You are offline. You will not receive new pickup jobs until you go online again.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        public async Task<IActionResult> Accept(int deliveryId)
        {
            if (!TryGetCourier(out int courierId))
                return RedirectToAction("Login", "Home");

            try
            {
                var before = _db.GetDeliveryById(deliveryId);
                var result = _db.AcceptDelivery(deliveryId, courierId);
                if (result.Success)
                {
                    TempData["Success"] = result.Message;
                    if (before?.CustomerUserId is int customerId)
                    {
                        await _live.NotifyUserAsync(customerId, before.IsReturn
                            ? "Your Lokomove return rider accepted the job and is heading to the shop."
                            : "Your Lokomove rider accepted the pickup and is on the way.");
                        await _live.NotifyChatMessageAsync(customerId, courierId);
                    }
                    await _live.NotifyStaffAsync($"Lokomove rider accepted {(before?.IsReturn == true ? "return" : "pickup")} {before?.TicketCode}.");
                    await _live.NotifyRoleAsync("Admin", $"Lokomove rider accepted {(before?.IsReturn == true ? "return" : "pickup")} {before?.TicketCode}.");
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
            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        public async Task<IActionResult> Decline(int deliveryId, string? reason)
        {
            if (!TryGetCourier(out int courierId))
                return RedirectToAction("Login", "Home");

            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 4)
            {
                TempData["Error"] = "Decline Exception: please tell AMR Tech Hub why you can't take this pickup (e.g., too far, vehicle issue).";
                return RedirectToAction("Dashboard");
            }

            try
            {
                var before = _db.GetDeliveryById(deliveryId);
                var result = _db.DeclineDelivery(deliveryId, courierId, reason.Trim());
                TempData[result.Success ? "Success" : "Error"] = result.Message;
                if (result.Success)
                {
                    await _live.NotifyRoleAsync("Admin", $"A Lokomove rider declined pickup {before?.TicketCode}. Reason: {reason.Trim()}. Assign another rider.");
                    await _live.NotifyStaffAsync($"A Lokomove rider declined pickup {before?.TicketCode}; matching another rider.");
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        public async Task<IActionResult> PickedUp(int deliveryId)
        {
            if (!TryGetCourier(out int courierId))
                return RedirectToAction("Login", "Home");

            try
            {
                var before = _db.GetDeliveryById(deliveryId);
                var result = _db.MarkPickedUp(deliveryId, courierId);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
                if (result.Success)
                {
                    if (before?.CustomerUserId is int customerId)
                    {
                        await _live.NotifyUserAsync(customerId, before.IsReturn
                            ? "Your repaired device was collected from the shop and is on the way to you."
                            : "Your device was picked up and is on the way to AMR Tech Hub.");
                        await _live.NotifyChatMessageAsync(customerId, courierId);
                    }
                    await _live.NotifyStaffAsync($"Lokomove {(before?.IsReturn == true ? "return" : "pickup")} {before?.TicketCode} is in transit.");
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Dashboard");
        }

        [HttpPost]
        public async Task<IActionResult> Delivered(int deliveryId)
        {
            if (!TryGetCourier(out int courierId))
                return RedirectToAction("Login", "Home");

            try
            {
                var before = _db.GetDeliveryById(deliveryId);
                var result = _db.MarkDelivered(deliveryId, courierId);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
                if (result.Success)
                {
                    if (before?.CustomerUserId is int customerId)
                    {
                        await _live.NotifyUserAsync(customerId, before.IsReturn
                            ? "Your repaired device was delivered to you. Thank you for choosing Lokomove!"
                            : "Your device was delivered to AMR Tech Hub. Diagnostics will start next.");
                        await _live.NotifyChatMessageAsync(customerId, courierId);
                    }
                    await _live.NotifyStaffAsync(before?.IsReturn == true
                        ? $"Repaired device {before?.TicketCode} was returned to the customer via Lokomove."
                        : $"Device for {before?.TicketCode} arrived via Lokomove.");
                    await _live.NotifyRoleAsync("Admin", $"Lokomove delivery {before?.TicketCode} completed.");
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Dashboard");
        }

        // The rider's phone streams its GPS fix here while a job is active. The fix is
        // relayed to that customer's live map only, and is never stored in the database.
        [HttpPost]
        public async Task<IActionResult> ShareLocation(int deliveryId, double lat, double lon, double accuracy = 0)
        {
            if (!TryGetCourier(out int courierId))
                return Unauthorized(new { ok = false });

            if (double.IsNaN(lat) || double.IsNaN(lon) || lat < -90 || lat > 90 || lon < -180 || lon > 180)
                return BadRequest(new { ok = false });
            if (double.IsNaN(accuracy) || accuracy < 0) accuracy = 0;

            var delivery = _db.GetDeliveryById(deliveryId);
            if (delivery == null || delivery.CourierUserId != courierId ||
                delivery.Status is not ("Accepted" or "Picked Up"))
                return StatusCode(StatusCodes.Status403Forbidden, new { ok = false });

            if (delivery.CustomerUserId is int customerId)
                await _live.NotifyRiderLocationAsync(customerId, deliveryId, Math.Round(lat, 5), Math.Round(lon, 5), Math.Round(accuracy, 1));

            return Ok(new { ok = true });
        }

        [HttpPost]
        public async Task<IActionResult> MessageCustomer(int deliveryId, string? message)
        {
            if (!TryGetCourier(out int courierId))
                return RedirectToAction("Login", "Home");

            var delivery = _db.GetDeliveryById(deliveryId);
            if (delivery?.CustomerUserId == null)
            {
                TempData["Error"] = "This customer has no portal account to message.";
                return RedirectToAction("Dashboard");
            }
            if (string.IsNullOrWhiteSpace(message))
            {
                TempData["Error"] = "Type a message before sending.";
                return RedirectToAction("Dashboard");
            }

            try
            {
                _db.SendCourierChatMessage(courierId, delivery.CustomerUserId.Value, message);
                await _live.NotifyChatMessageAsync(delivery.CustomerUserId.Value, courierId);
                TempData["Success"] = $"Message sent to {delivery.CustomerName}.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Lokomove error: " + ErrorText.Safe(ex);
            }
            return RedirectToAction("Dashboard");
        }
    }
}
