using Microsoft.AspNetCore.SignalR;
using AMRTechHub.Hubs;

namespace AMRTechHub.Services
{
    // Thin wrapper so controllers can push live events without worrying about
    // SignalR failures breaking the primary request.
    public class LiveUpdatesService
    {
        private readonly IHubContext<LiveUpdatesHub> _hub;
        private readonly ILogger<LiveUpdatesService> _logger;

        public LiveUpdatesService(IHubContext<LiveUpdatesHub> hub, ILogger<LiveUpdatesService> logger)
        {
            _hub = hub;
            _logger = logger;
        }

        public Task NotifyChatMessageAsync(int recipientUserId, int senderUserId) =>
            SafeSendAsync($"user-{recipientUserId}", "chatMessage", new { senderUserId });

        public Task NotifyUserAsync(int userId, string message) =>
            SafeSendAsync($"user-{userId}", "activity", new { message });

        public Task NotifyStaffAsync(string message, string? ticketCode = null) =>
            SafeSendAsync("role-Staff", "activity", new { message, ticketCode });

        public Task NotifyRoleAsync(string role, string message) =>
            SafeSendAsync($"role-{role}", "activity", new { message });

        public Task NotifyCouriersAsync(string message) =>
            SafeSendAsync("role-Courier", "activity", new { message });

        private async Task SafeSendAsync(string group, string eventName, object payload)
        {
            try
            {
                await _hub.Clients.Group(group).SendAsync(eventName, payload);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Live update push failed for group {Group}.", group);
            }
        }
    }
}
