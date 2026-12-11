using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using AMRTechHub.Hubs;

namespace AMRTechHub.Services
{
    // Thin wrapper so controllers can push live events without worrying about
    // SignalR failures breaking the primary request.
    public class LiveUpdatesService
    {
        public sealed record RiderLocation(double Lat, double Lon, double Accuracy, DateTime At);

        private readonly IHubContext<LiveUpdatesHub> _hub;
        private readonly ILogger<LiveUpdatesService> _logger;
        // Latest rider GPS fix per delivery, kept in memory only (never written to the DB).
        private readonly ConcurrentDictionary<int, RiderLocation> _riderLocations = new();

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

        public RiderLocation? GetRiderLocation(int deliveryId) =>
            _riderLocations.TryGetValue(deliveryId, out var location) ? location : null;

        public Task NotifyRiderLocationAsync(int customerUserId, int deliveryId, double lat, double lon, double accuracy)
        {
            var location = new RiderLocation(lat, lon, accuracy, DateTime.Now);
            _riderLocations[deliveryId] = location;
            return SafeSendAsync($"user-{customerUserId}", "riderLocation", new
            {
                deliveryId,
                lat,
                lon,
                accuracy,
                at = location.At.ToString("o")
            });
        }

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
