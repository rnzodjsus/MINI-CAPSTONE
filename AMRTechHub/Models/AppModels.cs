using System;
using System.Collections.Generic;

namespace AMRTechHub.Models
{
    public class UserAccount
    {
        public int UserId { get; set; }
        public string LastName { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string? MiddleName { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? Address { get; set; }
        public string? StaffPosition { get; set; }
        public string Role { get; set; } = "Customer";
        public bool IsActive { get; set; } = true;
        public DateTime? LastLoginAt { get; set; }
        public DateTime? DeletedAt { get; set; }
        public string? DeletedByStaffName { get; set; }
        public DateTime? LastRecoveredAt { get; set; }
        public string? ResumePath { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class LoginLogEntry
    {
        public int LogId { get; set; }
        public int? UserId { get; set; }
        public string AttemptedEmail { get; set; } = string.Empty;
        public string RoleSelected { get; set; } = string.Empty;
        public string LoginStatus { get; set; } = string.Empty;
        public DateTime LoginTime { get; set; }
    }

    public class AuditLogEntry
    {
        public int AuditId { get; set; }
        public int? ActorUserId { get; set; }
        public string ActorName { get; set; } = string.Empty;
        public string ActorRole { get; set; } = string.Empty;
        public string ActionType { get; set; } = string.Empty;
        public string TargetEntity { get; set; } = string.Empty;
        public string? TargetReference { get; set; }
        public string Details { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class DeviceCatalogItem
    {
        public int DeviceId { get; set; }
        public string DeviceType { get; set; } = "Phone";
        public string Brand { get; set; } = string.Empty;
        public string ModelName { get; set; } = string.Empty;
        public string FullDisplayName { get; set; } = string.Empty;
    }

    public class RepairServiceItem
    {
        public int ServiceId { get; set; }
        public string ServiceName { get; set; } = string.Empty;
        public string DeviceCategory { get; set; } = "Phone";
        public string BrandScope { get; set; } = "All";
        public string Description { get; set; } = string.Empty;
        public decimal BasePrice { get; set; }
        public string TurnaroundEstimate { get; set; } = string.Empty;
        public int WarrantyDays { get; set; } = 90;
        public bool IsActive { get; set; } = true;
    }

    public class RepairTicket
    {
        public int TicketId { get; set; }
        public string TicketCode { get; set; } = string.Empty;
        public int? UserId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerContact { get; set; } = string.Empty;
        public string DeviceType { get; set; } = "Phone";
        public string DeviceModel { get; set; } = string.Empty;
        public string ServiceCategory { get; set; } = string.Empty;
        public string IssueDescription { get; set; } = string.Empty;
        public string? PreferredDate { get; set; }
        public string? PreferredTime { get; set; }
        public string Status { get; set; } = "Booked";
        public decimal EstimatedTotal { get; set; }
        public string? TechnicianNotes { get; set; }
        public string? QuoteDescription { get; set; }
        public decimal QuoteAmount { get; set; }
        public string QuoteStatus { get; set; } = "None";
        public string PaymentPreference { get; set; } = "Pay after repair";
        public string? PaymentMethod { get; set; }
        public string PaymentStatus { get; set; } = "Unpaid";
        public string? PaymentReference { get; set; }
        public decimal CashTendered { get; set; }
        public decimal DigitalPaid { get; set; }
        public DateTime? PaidAt { get; set; }
        public string IntakeChannel { get; set; } = "Booking";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public decimal TotalPaid => Math.Min(EstimatedTotal, CashTendered + DigitalPaid);
        public decimal RemainingBalance => Math.Max(0m, EstimatedTotal - CashTendered - DigitalPaid);
        public bool IsWalkIn => string.Equals(IntakeChannel, "Walk-in", StringComparison.OrdinalIgnoreCase);
        public string? CancellationReason
        {
            get
            {
                if (string.IsNullOrWhiteSpace(TechnicianNotes)) return null;
                const string prefix = "[Cancel reason: ";
                int start = TechnicianNotes.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                if (start >= 0)
                {
                    start += prefix.Length;
                    int end = TechnicianNotes.IndexOf(']', start);
                    if (end > start) return TechnicianNotes[start..end].Trim();
                }
                return TechnicianNotes.Contains("[Cancelled]", StringComparison.OrdinalIgnoreCase) ? "No reason provided" : null;
            }
        }
    }

    public class OrderReview
    {
        public int ReviewId { get; set; }
        public int TicketId { get; set; }
        public string TicketCode { get; set; } = string.Empty;
        public int? UserId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int Rating { get; set; }
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class AppNotification
    {
        public int NotificationId { get; set; }
        public int UserId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Category { get; set; } = "System";
        public string? LinkUrl { get; set; }
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class UserSavePoint
    {
        public int UserId { get; set; }
        public string LastPath { get; set; } = string.Empty;
        public string? LastTicketCode { get; set; }
        public string LastAction { get; set; } = "Portal";
        public DateTime UpdatedAt { get; set; }
    }

    public class ChatMessage
    {
        public int MessageId { get; set; }
        public int SenderUserId { get; set; }
        public int RecipientUserId { get; set; }
        public string SenderName { get; set; } = string.Empty;
        public string SenderRole { get; set; } = string.Empty;
        public string SenderRoleChip => ChatRole.Chip(SenderRole);
        public string MessageText { get; set; } = string.Empty;
        public DateTime SentAt { get; set; }
        public DateTime? ReadAt { get; set; }
        public int? AttachmentId { get; set; }
        public string? AttachmentName { get; set; }
        public string? AttachmentType { get; set; }
        public int? AttachmentSize { get; set; }
        public bool HasImageAttachment => AttachmentId.HasValue && AttachmentType != null && AttachmentType.StartsWith("image/");
    }

    public class ChatParticipant
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string RoleLabel => ChatRole.Label(Role);
        public string RoleChip => ChatRole.Chip(Role);
        public string LastMessage { get; set; } = "No messages yet";
        public DateTime LastMessageAt { get; set; }
        public int UnreadCount { get; set; }
    }

    public class ChatViewModel
    {
        public int CurrentUserId { get; set; }
        public string CurrentUserRole { get; set; } = "Customer";
        public string CurrentUserName { get; set; } = string.Empty;
        public int SelectedUserId { get; set; }
        public string SelectedUserName { get; set; } = string.Empty;
        public string SelectedUserEmail { get; set; } = string.Empty;
        public string SelectedUserRole { get; set; } = string.Empty;
        public string SelectedUserRoleLabel => ChatRole.Label(SelectedUserRole);
        public List<ChatParticipant> Participants { get; set; } = new();
        public List<ChatMessage> Messages { get; set; } = new();
    }

    public static class ChatRole
    {
        public static string Label(string? role) => role switch
        {
            "Courier" => "Lokomove rider",
            "Staff" => "Shop staff",
            "Admin" => "Shop admin",
            "Customer" => "Customer",
            _ => "User"
        };

        public static string Chip(string? role) => role switch
        {
            "Courier" => "Rider",
            "Staff" => "Staff",
            "Admin" => "Admin",
            "Customer" => "Customer",
            _ => "User"
        };

        // Bootstrap 5.3 styled chip for role badges in chat bubbles and lists.
        public static string ChipClass(string? role) => role switch
        {
            "Courier" => "bg-warning-subtle text-warning-emphasis border border-warning-subtle",
            "Staff" => "bg-primary-subtle text-primary-emphasis border border-primary-subtle",
            "Admin" => "bg-danger-subtle text-danger-emphasis border border-danger-subtle",
            _ => "bg-secondary-subtle text-secondary-emphasis border border-secondary-subtle"
        };
    }

    public class QrPayViewModel
    {
        public string Token { get; set; } = string.Empty;
        public RepairTicket? Ticket { get; set; }
        public decimal? PaidAmount { get; set; }
        public string? PaymentReference { get; set; }
        public string? Error { get; set; }
        public bool IsSettled => Ticket == null || Ticket.PaymentStatus == "Paid" || Ticket.RemainingBalance <= 0;
    }

    public class NotificationCenterViewModel
    {
        public List<AppNotification> Notifications { get; set; } = new();
        public int UnreadCount { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public int TotalCount { get; set; }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    }

    public class HomeDashboardViewModel
    {
        public List<RepairServiceItem> Services { get; set; } = new();
        public List<DeviceCatalogItem> Devices { get; set; } = new();
        public List<RepairTicket> RecentTickets { get; set; } = new();
        public string CurrentUserName { get; set; } = "Guest";
        public string CurrentUserEmail { get; set; } = string.Empty;
        public string CurrentUserPhone { get; set; } = string.Empty;
        public string CurrentUserRole { get; set; } = "Guest";
    }

    public class LiveTrackerViewModel
    {
        public List<RepairTicket> Tickets { get; set; } = new();
        public RepairTicket? SelectedTicket { get; set; }
        public Delivery? Delivery { get; set; }
        public Delivery? ReturnDelivery { get; set; }
        public string CurrentUserName { get; set; } = "Guest";
        public string CurrentUserRole { get; set; } = "Guest";
    }

    public class OrderDetailsViewModel
    {
        public RepairTicket Ticket { get; set; } = new();
        public List<AuditLogEntry> Timeline { get; set; } = new();
        public Dictionary<string, DateTime?> StageTimes { get; set; } = new();
        public RepairServiceItem? Service { get; set; }
        public OrderReview? Review { get; set; }
        public Delivery? Delivery { get; set; }
        public Delivery? ReturnDelivery { get; set; }
        public bool IsStaffViewer { get; set; }
        public bool IsOwner { get; set; }
    }

    public class StaffInboxViewModel
    {
        public List<RepairTicket> Tickets { get; set; } = new();
        public List<RepairTicket> AllTickets { get; set; } = new();
        public List<RepairTicket> CompletedTickets { get; set; } = new();
        public List<RepairTicket> CancelledTickets { get; set; } = new();
        public List<RepairServiceItem> Services { get; set; } = new();
        public List<DeviceCatalogItem> Devices { get; set; } = new();
        public int TotalTickets { get; set; }
        public int ActiveRepairs { get; set; }
        public int PendingQuotes { get; set; }
        public decimal ProjectedRevenue { get; set; }
        public decimal PendingUnpaidAmount { get; set; }
        public string SearchQuery { get; set; } = string.Empty;
        public string StatusFilter { get; set; } = "All";
        public string ChannelFilter { get; set; } = "All";
        public string DeviceTypeFilter { get; set; } = "All";
        public int CurrentStaffId { get; set; }
        public string StaffName { get; set; } = "Staff";
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public int FilteredTotal { get; set; }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling(FilteredTotal / (double)PageSize));
    }

    public class InventoryPart
    {
        public int PartId { get; set; }
        public string PartName { get; set; } = string.Empty;
        public string Category { get; set; } = "Other";
        public string DeviceType { get; set; } = "Universal";
        public string Brand { get; set; } = "Universal";
        public string? CompatibleModels { get; set; }
        public int QuantityInStock { get; set; }
        public int ReorderLevel { get; set; } = 3;
        public decimal UnitCost { get; set; }
        public string? Supplier { get; set; }
        public string? StorageLocation { get; set; }
        public string? Notes { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public decimal StockValue => QuantityInStock * UnitCost;
        public bool IsOutOfStock => QuantityInStock <= 0;
        public bool IsLowStock => QuantityInStock > 0 && QuantityInStock <= ReorderLevel;
        public string StockState => IsOutOfStock ? "Out of stock" : IsLowStock ? "Low stock" : "In stock";
        public int SuggestedReorder => Math.Max(ReorderLevel - QuantityInStock, 0);
    }

    public class InventoryMovement
    {
        public int MovementId { get; set; }
        public int PartId { get; set; }
        public string PartName { get; set; } = string.Empty;
        public int ChangeQty { get; set; }
        public int BalanceAfter { get; set; }
        public string Reason { get; set; } = "Adjustment";
        public string? Notes { get; set; }
        public string ActorName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public string DocumentNo => $"MAT-{MovementId:D6}";
        public string MovementType => Reason switch
        {
            "Restock" => "101",
            "Used on repair" => "201",
            "Damaged or lost" => "551",
            "Correction" => "701",
            "Initial stock" => "561",
            _ => "999"
        };
        public string MovementTypeLabel => MovementType switch
        {
            "101" => "Goods receipt",
            "201" => "Goods issue",
            "551" => "Scrap",
            "701" => "Count correction",
            "561" => "Initial stock",
            _ => "Manual adjustment"
        };
    }

    public class Delivery
    {
        public int DeliveryId { get; set; }
        public int TicketId { get; set; }
        public string TicketCode { get; set; } = string.Empty;
        public int? CourierUserId { get; set; }
        public string? CourierName { get; set; }
        public string? CourierPhone { get; set; }
        public string? CourierVehicle { get; set; }
        public string? CourierPlate { get; set; }
        public string Mode { get; set; } = "Pickup";
        public string? PickupAddress { get; set; }
        public string? PickupContact { get; set; }
        public string? PickupNotes { get; set; }
        public string? PreferredPickupDate { get; set; }
        public string? PreferredPickupTime { get; set; }
        public string Status { get; set; } = "Awaiting Courier";
        public decimal Fee { get; set; }
        public string? CollectionMethod { get; set; }
        public decimal CollectionAmount { get; set; }
        public string? DeclineReason { get; set; }
        public DateTime? AssignedAt { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public DateTime? PickedUpAt { get; set; }
        public DateTime? DeliveredAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerContact { get; set; } = string.Empty;
        public int? CustomerUserId { get; set; }
        public string DeviceModel { get; set; } = string.Empty;
        public string ServiceCategory { get; set; } = string.Empty;
        public bool IsPickup => string.Equals(Mode, "Pickup", StringComparison.OrdinalIgnoreCase);
        public bool IsReturn => string.Equals(Mode, "Return", StringComparison.OrdinalIgnoreCase);
        public bool IsActive => Status is "Pending Approval" or "Awaiting Courier" or "Assigned" or "Accepted" or "Picked Up";
        public bool IsUnassigned => Status == "Awaiting Courier";
        public bool IsPendingApproval => Status == "Pending Approval";
        public string ModeLabel => IsReturn ? "Return delivery" : "Home pickup";
        public decimal RepairAmountCollected => Math.Max(0m, CollectionAmount - Fee);
        public bool CollectsPayment => CollectionAmount > 0;
        // Older pickup rows predate stored COD details; the rider still collects the fee in cash.
        public decimal AmountToCollect => CollectionAmount > 0 ? CollectionAmount : (IsReturn ? 0m : Fee);
        public string PayMethod => string.IsNullOrWhiteSpace(CollectionMethod) ? "COD" : CollectionMethod;
        public bool IsCashOnDelivery => string.Equals(PayMethod, "COD", StringComparison.OrdinalIgnoreCase);
        public string RiderCollectLabel => IsCashOnDelivery
            ? $"Collect ₱{AmountToCollect:N2} cash (COD) {(IsReturn ? "on delivery" : "at pickup")}"
            : $"Collect ₱{AmountToCollect:N2} via {PayMethod} on delivery";
        public string CollectionLabel => string.IsNullOrWhiteSpace(CollectionMethod)
            ? "Payment method not chosen"
            : $"{CollectionMethod} — collect ₱{CollectionAmount:N2}";
        public string StatusLabel => IsReturn ? Status switch
        {
            "Awaiting Courier" => "Waiting for a return rider",
            "Assigned" => "Rider assigned — awaiting response",
            "Accepted" => "Rider heading to the shop",
            "Picked Up" => "Device with the rider — on the way to you",
            "Delivered" => "Delivered back to the customer",
            "Cancelled" => "Return delivery cancelled",
            _ => Status
        } : Status switch
        {
            "Pending Approval" => "Waiting for admin approval",
            "Awaiting Courier" => "Waiting for a rider",
            "Assigned" => "Rider assigned — awaiting response",
            "Accepted" => "Rider on the way to you",
            "Picked Up" => "Device picked up — on the way to the shop",
            "Delivered" => "Delivered to AMR Tech Hub",
            "Cancelled" => "Pickup cancelled",
            _ => Status
        };
        public int ProgressStep => Status switch
        {
            "Pending Approval" => 0,
            "Awaiting Courier" => 0,
            "Assigned" => 1,
            "Accepted" => 2,
            "Picked Up" => 3,
            "Delivered" => 4,
            _ => 0
        };
    }

    public class CourierProfile
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string VehicleType { get; set; } = "Motorcycle";
        public string? PlateNumber { get; set; }
        public string ServiceArea { get; set; } = "Pandi, Bulacan";
        public bool IsAvailable { get; set; } = true;
        public int CompletedRides { get; set; }
        public decimal Rating { get; set; } = 5.0m;
        public bool IsActive { get; set; } = true;
        public int ActiveJobs { get; set; }
    }

    public class CourierDashboardViewModel
    {
        public CourierProfile Profile { get; set; } = new();
        public List<Delivery> Available { get; set; } = new();
        public List<Delivery> ActiveJobs { get; set; } = new();
        public List<Delivery> History { get; set; } = new();
        public decimal TodayEarnings { get; set; }
        public int DeliveredToday { get; set; }
        public int DeliveredTotal { get; set; }
    }

    public class AdminConsoleViewModel
    {
        public List<UserAccount> ActiveUsers { get; set; } = new();
        public List<RepairTicket> Tickets { get; set; } = new();
        public List<RepairTicket> AllTickets { get; set; } = new();
        public List<LoginLogEntry> RecentLogins { get; set; } = new();
        public List<AuditLogEntry> AuditLogs { get; set; } = new();
        public string SearchQuery { get; set; } = string.Empty;
        public string InitialTab { get; set; } = "overview";
        public int CurrentAdminId { get; set; }
        public string CurrentAdminName { get; set; } = "Administrator";
        public int CustomerCount { get; set; }
        public int StaffCount { get; set; }
        public int AdminCount { get; set; }
        public int TotalTickets { get; set; }
        public int ActiveRepairs { get; set; }
        public int PendingQuotes { get; set; }
        public decimal ProjectedRevenue { get; set; }
        public decimal PendingUnpaidAmount { get; set; }
        public List<InventoryPart> InventoryParts { get; set; } = new();
        public List<InventoryMovement> InventoryMovements { get; set; } = new();
        public List<string> InventoryCategories { get; set; } = new();
        public string InventorySearch { get; set; } = string.Empty;
        public string InventoryCategory { get; set; } = "All";
        public string InventoryDevice { get; set; } = "All";
        public bool InventoryLowStockOnly { get; set; }
        public int InventoryTotalParts { get; set; }
        public int InventoryTotalUnits { get; set; }
        public int InventoryLowStockCount { get; set; }
        public int InventoryOutOfStockCount { get; set; }
        public decimal InventoryStockValue { get; set; }
        public List<string> InventorySupplierOptions { get; set; } = new();
        public List<string> InventoryLocationOptions { get; set; } = new();
        public int CourierCount { get; set; }
        public int CouriersAvailable { get; set; }
        public int PendingApprovals { get; set; }
        public int PickupsAwaiting { get; set; }
        public int ActiveDeliveries { get; set; }
        public int DeliveredToday { get; set; }
        public decimal DeliveryFees { get; set; }
        public List<CourierProfile> Couriers { get; set; } = new();
        public List<Delivery> Deliveries { get; set; } = new();
    }
}
