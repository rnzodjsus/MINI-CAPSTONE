using AMRTechHub.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;

namespace AMRTechHub.Infrastructure;

public class UserActivityFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> ExcludedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Login", "Logout", "Register", "ForgotPassword", "RecoverAccount", "RecoverAccounts", "RecoverUserAccount",
        "Notifications", "OpenNotification", "MarkNotificationRead", "MarkAllNotificationsRead",
        "ChatUpdates", "SendMessage", "SendMessageAjax", "NavbarCounts", "Error"
    };

    private readonly DatabaseHelper _db;

    public UserActivityFilter(DatabaseHelper db)
    {
        _db = db;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        int? userId = context.HttpContext.Session.GetInt32("UserId");
        int activeUserId = userId.GetValueOrDefault();
        string? role = context.HttpContext.Session.GetString("UserRole");
        bool signedIn = userId.HasValue && (role == "Customer" || role == "Staff" || role == "Admin");
        var services = context.HttpContext.RequestServices;

        if (signedIn)
        {
            try
            {
                if (!_db.IsUserActive(activeUserId))
                {
                    context.HttpContext.Session.Clear();
                    services.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(context.HttpContext)["Error"] =
                        "This account was deleted by staff. Use Recover deleted account to restore it with all saved records intact.";
                    context.Result = new RedirectToActionResult("RecoverAccount", "Home", null);
                    return;
                }

                var counts = _db.GetUnreadCounts(activeUserId);
                context.HttpContext.Items["UnreadNotifications"] = counts.Notifications;
                context.HttpContext.Items["UnreadChats"] = counts.Chats;
            }
            catch
            {
                context.HttpContext.Items["UnreadNotifications"] = 0;
                context.HttpContext.Items["UnreadChats"] = 0;
            }
        }

        await next();

        string? action = context.RouteData.Values["action"]?.ToString();
        if (!signedIn || !HttpMethods.IsGet(context.HttpContext.Request.Method) ||
            string.IsNullOrEmpty(action) || ExcludedActions.Contains(action) || context.Result is UnauthorizedResult)
            return;

        try
        {
            var request = context.HttpContext.Request;
            string path = (request.Path.Value ?? "/Home/Index") + (request.QueryString.Value ?? string.Empty);
            string? ticketCode = request.Query["ticketCode"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(ticketCode)) ticketCode = request.Query["code"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(ticketCode)) ticketCode = request.Query["search"].FirstOrDefault();
            _db.SaveUserSavePoint(activeUserId, path, ticketCode, action);
        }
        catch
        {
            // A save-point failure must not block the user's primary action.
        }
    }
}
