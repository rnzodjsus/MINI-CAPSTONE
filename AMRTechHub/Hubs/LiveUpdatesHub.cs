using Microsoft.AspNetCore.SignalR;

namespace AMRTechHub.Hubs
{
    // Lightweight push channel: connections join a per-user group and a per-role group
    // so chat recipients, customers, and staff can receive live updates without polling.
    public class LiveUpdatesHub : Hub
    {
        public override async Task OnConnectedAsync()
        {
            var httpContext = Context.GetHttpContext();
            int? userId = httpContext?.Session.GetInt32("UserId");
            string? role = httpContext?.Session.GetString("UserRole");

            if (userId.HasValue)
                await Groups.AddToGroupAsync(Context.ConnectionId, $"user-{userId.Value}");
            if (role == "Staff" || role == "Customer" || role == "Courier" || role == "Admin")
                await Groups.AddToGroupAsync(Context.ConnectionId, $"role-{role}");

            await base.OnConnectedAsync();
        }
    }
}
