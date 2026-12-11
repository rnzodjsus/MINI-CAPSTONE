using System;
using System.Collections.Generic;
using System.Linq;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    // ==================== LOKOMOVE COURIER NETWORK ====================
    // A booking can request door-to-door pickup. Each pickup becomes a Deliveries row
    // that riders accept or decline from their own Lokomove workspace.
    public partial class DatabaseHelper
    {
        public const decimal LokomovePickupFee = 99.00m;
        public const decimal LokomoveReturnFee = 99.00m;
        public const string ShopMapQuery = "Pandi, Bulacan, Philippines";
        public const string ShopMapLabel = "AMR Tech Hub";
        public static readonly string[] ReturnPaymentMethods = { "COD", "E-Wallet", "Debit Card" };

        private const string DeliverySelect = @"SELECT d.DeliveryId, d.TicketId, d.TicketCode, d.CourierUserId,
                                                        cu.FullName, cu.Phone, cp.VehicleType, cp.PlateNumber,
                                                        d.Mode, d.PickupAddress, d.PickupContact, d.PickupNotes,
                                                        d.PreferredPickupDate, d.PreferredPickupTime, d.Status, d.Fee, d.DeclineReason,
                                                        d.CollectionMethod, d.CollectionAmount,
                                                        d.AssignedAt, d.AcceptedAt, d.PickedUpAt, d.DeliveredAt, d.CreatedAt, d.UpdatedAt,
                                                        t.CustomerName, t.CustomerContact, t.UserId, t.DeviceModel, t.ServiceCategory
                                                 FROM Deliveries d
                                                 JOIN RepairTickets t ON t.TicketId = d.TicketId
                                                 LEFT JOIN Users cu ON cu.UserId = d.CourierUserId
                                                 LEFT JOIN CourierProfiles cp ON cp.UserId = d.CourierUserId";

        private static Delivery MapDelivery(NpgsqlDataReader r) => new()
        {
            DeliveryId = r.GetInt32(0),
            TicketId = r.GetInt32(1),
            TicketCode = r.GetString(2),
            CourierUserId = r.IsDBNull(3) ? null : r.GetInt32(3),
            CourierName = r.IsDBNull(4) ? null : r.GetString(4),
            CourierPhone = r.IsDBNull(5) ? null : r.GetString(5),
            CourierVehicle = r.IsDBNull(6) ? null : r.GetString(6),
            CourierPlate = r.IsDBNull(7) ? null : r.GetString(7),
            Mode = r.GetString(8),
            PickupAddress = r.IsDBNull(9) ? null : r.GetString(9),
            PickupContact = r.IsDBNull(10) ? null : r.GetString(10),
            PickupNotes = r.IsDBNull(11) ? null : r.GetString(11),
            PreferredPickupDate = r.IsDBNull(12) ? null : r.GetString(12),
            PreferredPickupTime = r.IsDBNull(13) ? null : r.GetString(13),
            Status = r.GetString(14),
            Fee = r.GetDecimal(15),
            DeclineReason = r.IsDBNull(16) ? null : r.GetString(16),
            CollectionMethod = r.IsDBNull(17) ? null : r.GetString(17),
            CollectionAmount = r.GetDecimal(18),
            AssignedAt = r.IsDBNull(19) ? null : r.GetDateTime(19),
            AcceptedAt = r.IsDBNull(20) ? null : r.GetDateTime(20),
            PickedUpAt = r.IsDBNull(21) ? null : r.GetDateTime(21),
            DeliveredAt = r.IsDBNull(22) ? null : r.GetDateTime(22),
            CreatedAt = r.GetDateTime(23),
            UpdatedAt = r.GetDateTime(24),
            CustomerName = r.GetString(25),
            CustomerContact = r.GetString(26),
            CustomerUserId = r.IsDBNull(27) ? null : r.GetInt32(27),
            DeviceModel = r.GetString(28),
            ServiceCategory = r.GetString(29)
        };

        private static Delivery? ReadOneDelivery(NpgsqlConnection conn, string filterSql, Action<NpgsqlParameterCollection> bind, NpgsqlTransaction? transaction = null, bool forUpdate = false)
        {
            using NpgsqlCommand cmd = new(DeliverySelect + filterSql + (forUpdate ? " FOR UPDATE OF d" : ""), conn, transaction);
            bind(cmd.Parameters);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            return r.Read() ? MapDelivery(r) : null;
        }

        public Delivery? GetDeliveryByTicketCode(string ticketCode)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            return ReadOneDelivery(conn, " WHERE UPPER(d.TicketCode) = UPPER(@TicketCode) AND d.Mode = 'Pickup'", p => p.AddWithValue("@TicketCode", ticketCode.Trim()));
        }

        public Delivery? GetDeliveryForTicket(int ticketId, string mode = "Pickup")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            return ReadOneDelivery(conn, " WHERE d.TicketId = @TicketId AND d.Mode = @Mode",
                p => { p.AddWithValue("@TicketId", ticketId); p.AddWithValue("@Mode", mode); });
        }

        public Delivery? GetDeliveryById(int deliveryId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            return ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId));
        }

        public List<Delivery> GetDeliveries(int limit = 100)
        {
            List<Delivery> items = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(DeliverySelect + " ORDER BY d.UpdatedAt DESC, d.DeliveryId DESC LIMIT @Limit", conn);
            cmd.Parameters.AddWithValue("@Limit", Math.Clamp(limit, 1, 500));
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read()) items.Add(MapDelivery(r));
            return items;
        }

        public CourierProfile? GetCourierProfile(int userId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(@"SELECT u.UserId, u.FullName, u.Email, u.Phone, cp.VehicleType, cp.PlateNumber, cp.ServiceArea,
                                                   cp.IsAvailable, cp.CompletedRides, cp.Rating, u.IsActive,
                                                   (SELECT COUNT(1) FROM Deliveries d WHERE d.CourierUserId = u.UserId AND d.Status IN ('Assigned', 'Accepted', 'Picked Up'))
                                            FROM Users u
                                            JOIN CourierProfiles cp ON cp.UserId = u.UserId
                                            WHERE u.UserId = @UserId AND u.Role = 'Courier'", conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new CourierProfile
            {
                UserId = r.GetInt32(0),
                FullName = r.GetString(1),
                Email = r.GetString(2),
                Phone = r.IsDBNull(3) ? null : r.GetString(3),
                VehicleType = r.GetString(4),
                PlateNumber = r.IsDBNull(5) ? null : r.GetString(5),
                ServiceArea = r.GetString(6),
                IsAvailable = r.GetBoolean(7),
                CompletedRides = r.GetInt32(8),
                Rating = r.GetDecimal(9),
                IsActive = r.GetBoolean(10),
                ActiveJobs = Convert.ToInt32(r.GetInt64(11))
            };
        }

        public List<CourierProfile> GetCouriers()
        {
            List<CourierProfile> couriers = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(@"SELECT u.UserId, u.FullName, u.Email, u.Phone, cp.VehicleType, cp.PlateNumber, cp.ServiceArea,
                                                   cp.IsAvailable, cp.CompletedRides, cp.Rating, u.IsActive,
                                                   (SELECT COUNT(1) FROM Deliveries d WHERE d.CourierUserId = u.UserId AND d.Status IN ('Assigned', 'Accepted', 'Picked Up'))
                                            FROM Users u
                                            JOIN CourierProfiles cp ON cp.UserId = u.UserId
                                            WHERE u.Role = 'Courier'
                                            ORDER BY u.IsActive DESC, cp.IsAvailable DESC, u.FullName", conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                couriers.Add(new CourierProfile
                {
                    UserId = r.GetInt32(0),
                    FullName = r.GetString(1),
                    Email = r.GetString(2),
                    Phone = r.IsDBNull(3) ? null : r.GetString(3),
                    VehicleType = r.GetString(4),
                    PlateNumber = r.IsDBNull(5) ? null : r.GetString(5),
                    ServiceArea = r.GetString(6),
                    IsAvailable = r.GetBoolean(7),
                    CompletedRides = r.GetInt32(8),
                    Rating = r.GetDecimal(9),
                    IsActive = r.GetBoolean(10),
                    ActiveJobs = Convert.ToInt32(r.GetInt64(11))
                });
            }
            return couriers;
        }

        public void SetCourierAvailability(int userId, bool available)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            string? name;
            using (NpgsqlCommand nameCmd = new("SELECT FullName FROM Users WHERE UserId = @UserId", conn))
            {
                nameCmd.Parameters.AddWithValue("@UserId", userId);
                object? value = nameCmd.ExecuteScalar();
                name = value == null || value == DBNull.Value ? null : value.ToString();
            }
            using NpgsqlCommand cmd = new("UPDATE CourierProfiles SET IsAvailable = @Available WHERE UserId = @UserId", conn);
            cmd.Parameters.AddWithValue("@Available", available);
            cmd.Parameters.AddWithValue("@UserId", userId);
            if (cmd.ExecuteNonQuery() > 0)
                InsertAuditLog(conn, userId, name ?? "Lokomove rider", "Courier", "Availability Changed", "CourierProfile", userId.ToString(),
                    available ? "Lokomove rider went online." : "Lokomove rider went offline.");
        }

        public (bool Success, string Message, CourierProfile? Profile) CreateCourierAccount(
            string lastName, string firstName, string? middleName, string email, string phone,
            string? vehicleType, string? plateNumber, string? serviceArea, string password)
        {
            var result = RegisterUser(lastName, firstName, middleName, email, phone, serviceArea, "Lokomove Rider", password, "Courier");
            if (!result.Success || result.User == null)
                return (false, result.Message, null);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using (NpgsqlCommand cmd = new(@"INSERT INTO CourierProfiles (UserId, VehicleType, PlateNumber, ServiceArea)
                                             VALUES (@UserId, @VehicleType, @PlateNumber, @ServiceArea)
                                             ON CONFLICT (UserId) DO UPDATE SET
                                                 VehicleType = EXCLUDED.VehicleType,
                                                 PlateNumber = EXCLUDED.PlateNumber,
                                                 ServiceArea = EXCLUDED.ServiceArea", conn))
            {
                cmd.Parameters.AddWithValue("@UserId", result.User.UserId);
                cmd.Parameters.AddWithValue("@VehicleType", string.IsNullOrWhiteSpace(vehicleType) ? "Motorcycle" : vehicleType.Trim());
                cmd.Parameters.AddWithValue("@PlateNumber", string.IsNullOrWhiteSpace(plateNumber) ? DBNull.Value : plateNumber.Trim());
                cmd.Parameters.AddWithValue("@ServiceArea", string.IsNullOrWhiteSpace(serviceArea) ? "Pandi, Bulacan" : serviceArea.Trim());
                cmd.ExecuteNonQuery();
            }
            InsertAuditLog(conn, result.User.UserId, result.User.FullName, "Courier", "Courier Account Created", "CourierProfile",
                result.User.Email, $"Lokomove rider account provisioned for {result.User.FullName}.");
            return (true, $"Lokomove rider {result.User.FullName} is ready to sign in.", GetCourierProfile(result.User.UserId));
        }

        public Delivery? CreatePickupDelivery(RepairTicket ticket, string pickupAddress, string pickupContact,
            string? pickupNotes, string? pickupDate, string? pickupTime)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            using (NpgsqlCommand cmd = new(@"INSERT INTO Deliveries
                    (TicketId, TicketCode, Mode, PickupAddress, PickupContact, PickupNotes, PreferredPickupDate, PreferredPickupTime, Status, Fee, CollectionMethod, CollectionAmount)
                    VALUES (@TicketId, @TicketCode, 'Pickup', @Address, @Contact, @Notes, @Date, @Time, 'Pending Approval', @Fee, 'COD', @Fee)
                    ON CONFLICT (TicketId, Mode) DO NOTHING", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@TicketId", ticket.TicketId);
                cmd.Parameters.AddWithValue("@TicketCode", ticket.TicketCode);
                cmd.Parameters.AddWithValue("@Address", pickupAddress.Trim());
                cmd.Parameters.AddWithValue("@Contact", pickupContact.Trim());
                cmd.Parameters.AddWithValue("@Notes", string.IsNullOrWhiteSpace(pickupNotes) ? DBNull.Value : pickupNotes.Trim());
                cmd.Parameters.AddWithValue("@Date", string.IsNullOrWhiteSpace(pickupDate) ? DBNull.Value : pickupDate.Trim());
                cmd.Parameters.AddWithValue("@Time", string.IsNullOrWhiteSpace(pickupTime) ? DBNull.Value : pickupTime.Trim());
                cmd.Parameters.AddWithValue("@Fee", LokomovePickupFee);
                cmd.ExecuteNonQuery();
            }

            if (ticket.UserId.HasValue)
            {
                InsertNotification(conn, transaction, ticket.UserId.Value, "Lokomove pickup requested",
                    $"{ticket.TicketCode}: your pickup request for {ticket.DeviceModel} at {pickupAddress.Trim()} was submitted. AMR Tech Hub will review it first — pay the ₱{LokomovePickupFee:N2} pickup fee in cash (COD) to the rider at pickup. You will be notified once approved.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={ticket.TicketCode}");
            }
            NotifyRole(conn, transaction, "Admin", "Pickup request needs approval",
                $"{ticket.TicketCode} for {ticket.CustomerName} is waiting for admin approval in the Couriers tab.",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            InsertAuditLog(conn, ticket.UserId, ticket.CustomerName, ticket.UserId.HasValue ? "Customer" : "Guest",
                "Pickup Requested", "RepairTicket", ticket.TicketCode,
                $"Lokomove pickup requested for {ticket.TicketCode}: {pickupAddress.Trim()} (contact {pickupContact.Trim()}, fee ₱{LokomovePickupFee:N2}).", transaction);
            transaction.Commit();

            return GetDeliveryByTicketCode(ticket.TicketCode);
        }

        // ==================== RETURN DELIVERY (REPAIRED DEVICE BACK TO THE OWNER) ====================
        private static string NormalizeReturnMethod(string? method)
        {
            string m = (method ?? string.Empty).Trim().ToLowerInvariant();
            return m switch
            {
                "e-wallet" or "e wallet" or "ewallet" or "gcash" or "maya" => "E-Wallet",
                "debit" or "debit card" or "card" => "Debit Card",
                _ => "COD"
            };
        }

        private static bool IsReturnEligible(RepairTicket ticket) =>
            (ticket.Status is "Ready for Pickup" or "Completed")
            && !string.Equals(ticket.IntakeChannel, "Walk-in", StringComparison.OrdinalIgnoreCase);

        // Devices brought in by Lokomove go back the same way, offered first to the rider who collected them.
        public (Delivery? Delivery, bool Created) CreateLokomoveReturn(RepairTicket ticket)
        {
            var existing = GetDeliveryForTicket(ticket.TicketId, "Return");
            if (existing != null) return (existing, false);

            var pickup = GetDeliveryForTicket(ticket.TicketId, "Pickup");
            if (pickup == null || pickup.Status is not ("Delivered" or "Picked Up") || string.IsNullOrWhiteSpace(pickup.PickupAddress))
                return (null, false);

            string contact = string.IsNullOrWhiteSpace(pickup.PickupContact) ? ticket.CustomerContact : pickup.PickupContact;
            var result = CreateReturnDelivery(ticket, pickup.PickupAddress, contact, "COD", pickup.CourierUserId);
            return (result.Delivery, result.Delivery != null);
        }

        public (Delivery? Delivery, string Message) CreateReturnDelivery(RepairTicket ticket, string address, string contact, string? method, int? preferredCourierId = null)
        {
            if (!IsReturnEligible(ticket))
                return (null, "Return delivery is offered once an online booking is Ready for Pickup or Completed.");

            string cleanAddress = (address ?? string.Empty).Trim();
            if (cleanAddress.Length < 8)
                return (null, "Return Exception: enter the full delivery address (house/street/barangay, at least 8 characters).");
            if (cleanAddress.Length > 250) cleanAddress = cleanAddress[..250];

            string cleanContact = (contact ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanContact)) cleanContact = ticket.CustomerContact;
            if (cleanContact.Length > 150) cleanContact = cleanContact[..150];

            string cleanMethod = NormalizeReturnMethod(method);
            decimal collection = ticket.RemainingBalance + LokomoveReturnFee;

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            int inserted;
            using (NpgsqlCommand cmd = new(@"INSERT INTO Deliveries
                    (TicketId, TicketCode, Mode, PickupAddress, PickupContact, Status, Fee, CollectionMethod, CollectionAmount)
                    VALUES (@TicketId, @TicketCode, 'Return', @Address, @Contact, 'Awaiting Courier', @Fee, @Method, @Amount)
                    ON CONFLICT (TicketId, Mode) DO NOTHING", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@TicketId", ticket.TicketId);
                cmd.Parameters.AddWithValue("@TicketCode", ticket.TicketCode);
                cmd.Parameters.AddWithValue("@Address", cleanAddress);
                cmd.Parameters.AddWithValue("@Contact", cleanContact);
                cmd.Parameters.AddWithValue("@Fee", LokomoveReturnFee);
                cmd.Parameters.AddWithValue("@Method", cleanMethod);
                cmd.Parameters.AddWithValue("@Amount", collection);
                inserted = cmd.ExecuteNonQuery();
            }

            if (inserted == 0)
            {
                transaction.Commit();
                return (GetDeliveryForTicket(ticket.TicketId, "Return"), "A return rider is already booked for this ticket.");
            }

            string? preferredRider = null;
            if (preferredCourierId.HasValue)
            {
                using (NpgsqlCommand riderCmd = new(@"SELECT u.FullName FROM Users u JOIN CourierProfiles cp ON cp.UserId = u.UserId
                                                       WHERE u.UserId = @UserId AND u.Role = 'Courier' AND u.IsActive = TRUE AND cp.IsAvailable = TRUE", conn, transaction))
                {
                    riderCmd.Parameters.AddWithValue("@UserId", preferredCourierId.Value);
                    object? name = riderCmd.ExecuteScalar();
                    if (name != null && name != DBNull.Value) preferredRider = name.ToString();
                }
                if (preferredRider != null)
                {
                    using NpgsqlCommand assign = new(@"UPDATE Deliveries
                                                       SET CourierUserId = @CourierUserId, Status = 'Assigned', AssignedAt = (now() AT TIME ZONE 'Asia/Manila'),
                                                           UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                                       WHERE TicketId = @TicketId AND Mode = 'Return'", conn, transaction);
                    assign.Parameters.AddWithValue("@CourierUserId", preferredCourierId.Value);
                    assign.Parameters.AddWithValue("@TicketId", ticket.TicketId);
                    assign.ExecuteNonQuery();
                }
            }

            if (ticket.UserId.HasValue)
            {
                InsertNotification(conn, transaction, ticket.UserId.Value, "Lokomove return rider requested",
                    $"{ticket.TicketCode}: your repaired {ticket.DeviceModel} will be brought back to {cleanAddress}{(preferredRider != null ? $" by {preferredRider}, the rider who picked it up" : "")}. Pay ₱{collection:N2} on delivery via {cleanMethod} (includes ₱{LokomoveReturnFee:N2} rider fee).",
                    "Delivery", $"/Home/OrderDetails?ticketCode={ticket.TicketCode}");
            }
            if (preferredRider != null)
            {
                InsertNotification(conn, transaction, preferredCourierId!.Value, "Return the repaired device to the customer",
                    $"{ticket.TicketCode} • {ticket.DeviceModel} is ready at AMR Tech Hub. Pick it up and bring it back to {ticket.CustomerName} at {cleanAddress}. Collect ₱{collection:N2} via {cleanMethod}. Open Lokomove to accept or decline.",
                    "Delivery", "/Courier/Dashboard");
            }
            else
            {
                NotifyRole(conn, transaction, "Courier", "New Lokomove return job",
                    $"{ticket.TicketCode} • {ticket.DeviceModel} • pick up at AMR Tech Hub, deliver to {cleanAddress}. Collect ₱{collection:N2} via {cleanMethod}.",
                    "Delivery", "/Courier/Dashboard");
            }
            NotifyRole(conn, transaction, "Admin", "Return rider requested",
                $"{ticket.TicketCode} return delivery created for {ticket.CustomerName} ({cleanAddress}){(preferredRider != null ? $" and assigned to {preferredRider}" : "")}.",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            InsertAuditLog(conn, ticket.UserId, ticket.CustomerName, ticket.UserId.HasValue ? "Customer" : "Guest",
                "Return Requested", "RepairTicket", ticket.TicketCode,
                $"Lokomove return delivery created for {ticket.TicketCode}: shop → {cleanAddress}, collect ₱{collection:N2} via {cleanMethod}.", transaction);
            transaction.Commit();

            return (GetDeliveryForTicket(ticket.TicketId, "Return"), $"Return rider requested — ₱{collection:N2} to collect via {cleanMethod}.");
        }

        public (bool Success, string Message) SetReturnCollectionMethod(int deliveryId, string? method, int actorId, string actorName)
        {
            string cleanMethod = NormalizeReturnMethod(method);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null || !delivery.IsReturn)
                return (false, "That return delivery no longer exists.");
            if (delivery.Status is not ("Awaiting Courier" or "Assigned" or "Accepted"))
                return (false, "The payment method is locked once the rider has picked the device up.");

            decimal remaining;
            using (NpgsqlCommand cmd = new(@"SELECT EstimatedTotal, CashTendered, DigitalPaid FROM RepairTickets WHERE TicketId = @TicketId", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                using NpgsqlDataReader r = cmd.ExecuteReader();
                if (!r.Read()) return (false, "Repair ticket not found.");
                remaining = Math.Max(0m, r.GetDecimal(0) - r.GetDecimal(1) - r.GetDecimal(2));
            }
            decimal collection = remaining + delivery.Fee;

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET CollectionMethod = @Method, CollectionAmount = @Amount,
                                                 UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Method", cleanMethod);
                cmd.Parameters.AddWithValue("@Amount", collection);
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            if (delivery.CourierUserId.HasValue)
            {
                InsertNotification(conn, transaction, delivery.CourierUserId.Value, "Return payment method updated",
                    $"{delivery.TicketCode}: collect ₱{collection:N2} via {cleanMethod} on handover.",
                    "Delivery", "/Courier/Dashboard");
            }
            InsertAuditLog(conn, actorId, actorName, "Customer", "Return Payment Method Set", "RepairTicket", delivery.TicketCode,
                $"Return delivery {delivery.TicketCode} will collect ₱{collection:N2} via {cleanMethod}.", transaction);
            transaction.Commit();
            return (true, $"Return delivery will collect ₱{collection:N2} via {cleanMethod}.");
        }

        public bool AssignCourier(int deliveryId, int courierUserId, int actorId, string actorName)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null) return false;
            if (delivery.Status is not ("Awaiting Courier" or "Assigned")) return false;

            string courierName;
            using (NpgsqlCommand courierCmd = new(@"SELECT u.FullName FROM Users u JOIN CourierProfiles cp ON cp.UserId = u.UserId
                                                     WHERE u.UserId = @UserId AND u.Role = 'Courier' AND u.IsActive = TRUE", conn, transaction))
            {
                courierCmd.Parameters.AddWithValue("@UserId", courierUserId);
                object? name = courierCmd.ExecuteScalar();
                if (name == null || name == DBNull.Value) return false;
                courierName = name.ToString()!;
            }

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET CourierUserId = @CourierUserId, Status = 'Assigned', AssignedAt = (now() AT TIME ZONE 'Asia/Manila'),
                                                 DeclineReason = NULL, UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@CourierUserId", courierUserId);
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            InsertNotification(conn, transaction, courierUserId, delivery.IsReturn ? "New Lokomove return assigned" : "New Lokomove pickup assigned",
                $"{delivery.TicketCode} • {delivery.DeviceModel} • {delivery.PickupAddress}. Open Lokomove to accept or decline.",
                "Delivery", "/Courier/Dashboard");
            if (delivery.CustomerUserId.HasValue)
            {
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Lokomove rider assigned",
                    delivery.IsReturn
                        ? $"{delivery.TicketCode}: {courierName} was assigned to bring your repaired device back and will confirm shortly."
                        : $"{delivery.TicketCode}: {courierName} was assigned to your pickup and will confirm shortly.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            InsertAuditLog(conn, actorId, actorName, "Admin", "Courier Assigned", "RepairTicket", delivery.TicketCode,
                $"Assigned Lokomove rider {courierName} to {(delivery.IsReturn ? "return delivery" : "pickup")} {delivery.TicketCode}.", transaction);
            transaction.Commit();
            return true;
        }

        public bool BroadcastPickup(int deliveryId, int actorId, string actorName)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null || delivery.Status is not ("Awaiting Courier" or "Assigned")) return false;

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET CourierUserId = NULL, Status = 'Awaiting Courier', AssignedAt = NULL,
                                                 UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }
            NotifyRole(conn, transaction, "Courier", delivery.IsReturn ? "Open Lokomove return job" : "Open Lokomove pickup job",
                $"{delivery.TicketCode} • {delivery.DeviceModel} • {delivery.PickupAddress} — first rider to accept gets it.",
                "Delivery", "/Courier/Dashboard");
            InsertAuditLog(conn, actorId, actorName, "Admin", "Courier Job Broadcast", "RepairTicket", delivery.TicketCode,
                $"Broadcast {(delivery.IsReturn ? "return delivery" : "pickup")} {delivery.TicketCode} to all available Lokomove riders.", transaction);
            transaction.Commit();
            return true;
        }

        public (bool Success, string Message) ApprovePickup(int deliveryId, int actorId, string actorName)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null) return (false, "That pickup request no longer exists.");
            if (delivery.Status != "Pending Approval")
                return (false, "This pickup request was already handled.");

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET Status = 'Awaiting Courier', UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            if (delivery.CustomerUserId.HasValue)
            {
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Lokomove pickup approved",
                    $"{delivery.TicketCode}: AMR Tech Hub approved your pickup request. We are matching a Lokomove rider now — please prepare ₱{delivery.AmountToCollect:N2} cash (COD) for the rider at pickup.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Courier", "New Lokomove pickup job",
                $"{delivery.TicketCode} • {delivery.DeviceModel} • {delivery.PickupAddress} — open Lokomove to accept or decline.",
                "Delivery", "/Courier/Dashboard");
            InsertAuditLog(conn, actorId, actorName, "Admin", "Pickup Approved", "RepairTicket", delivery.TicketCode,
                $"Approved Lokomove pickup {delivery.TicketCode} for {delivery.CustomerName} ({delivery.PickupAddress}).", transaction);
            transaction.Commit();
            return (true, $"Pickup {delivery.TicketCode} approved. Riders were notified.");
        }

        public (bool Success, string Message) RejectPickup(int deliveryId, string? reason, int actorId, string actorName)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null) return (false, "That pickup request no longer exists.");
            if (delivery.Status != "Pending Approval")
                return (false, "This pickup request was already handled.");

            string cleanReason = (reason ?? string.Empty).Trim();
            if (cleanReason.Length > 200) cleanReason = cleanReason[..200];

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET Status = 'Cancelled', DeclineReason = @Reason, UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Reason", string.IsNullOrWhiteSpace(cleanReason) ? DBNull.Value : cleanReason);
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            if (delivery.CustomerUserId.HasValue)
            {
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Lokomove pickup declined",
                    $"{delivery.TicketCode}: your pickup request was declined{(string.IsNullOrWhiteSpace(cleanReason) ? "" : $" — {cleanReason}")}. Your booking stays valid; please bring the device to AMR Tech Hub on your scheduled date.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            InsertAuditLog(conn, actorId, actorName, "Admin", "Pickup Rejected", "RepairTicket", delivery.TicketCode,
                $"Declined Lokomove pickup {delivery.TicketCode} for {delivery.CustomerName}{(string.IsNullOrWhiteSpace(cleanReason) ? "" : $": {cleanReason}")}. Booking kept as walk-in.", transaction);
            transaction.Commit();
            return (true, $"Pickup {delivery.TicketCode} declined. The customer was told to walk in instead.");
        }

        public (bool Success, string Message) AcceptDelivery(int deliveryId, int courierUserId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null) return (false, "That pickup job no longer exists.");
            if (delivery.Status is not ("Awaiting Courier" or "Assigned"))
                return (false, "This pickup is already being handled by another rider.");
            if (delivery.CourierUserId.HasValue && delivery.CourierUserId != courierUserId)
                return (false, "This pickup was assigned to another rider.");

            var profile = GetCourierProfileForTransaction(conn, transaction, courierUserId);
            if (profile == null) return (false, "Courier profile not found.");

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET CourierUserId = @CourierUserId, Status = 'Accepted',
                                                 AssignedAt = COALESCE(AssignedAt, (now() AT TIME ZONE 'Asia/Manila')),
                                                 AcceptedAt = (now() AT TIME ZONE 'Asia/Manila'),
                                                 DeclineReason = NULL, UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@CourierUserId", courierUserId);
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            string route = $"{profile.VehicleType}{(string.IsNullOrWhiteSpace(profile.PlateNumber) ? "" : $" • {profile.PlateNumber}")}";
            string riderMessage = delivery.IsReturn
                ? $@"Hi {delivery.CustomerName}! This is {profile.FullName}, your Lokomove rider for return {delivery.TicketCode}.

Your repaired {delivery.DeviceModel} is ready at AMR Tech Hub. I accepted the return delivery and I am on my way to:
{delivery.PickupAddress}

On handover, please prepare ₱{delivery.CollectionAmount:N2} ({delivery.CollectionMethod ?? "COD"}) — this covers the repair balance (if any) plus the ₱{delivery.Fee:N2} rider fee. Vehicle: {route}.

You can reply here anytime. See you soon!"
                : $@"Hi {delivery.CustomerName}! This is {profile.FullName}, your Lokomove rider for {delivery.TicketCode}.

I accepted your pickup for {delivery.DeviceModel}. I am on my way to:
{delivery.PickupAddress}

Please have the device ready and keep {delivery.PickupContact} reachable. Vehicle: {route}.
Payment: Cash on delivery — please prepare ₱{delivery.AmountToCollect:N2} cash for the pickup fee when I arrive.

You can reply here anytime. See you soon!";

            if (delivery.CustomerUserId.HasValue)
            {
                InsertCourierChat(conn, transaction, courierUserId, delivery.CustomerUserId.Value, riderMessage);
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value,
                    delivery.IsReturn ? "Lokomove rider is returning your device" : "Lokomove rider is on the way",
                    delivery.IsReturn
                        ? $"{profile.FullName} ({route}) accepted the return of {delivery.TicketCode} and is heading to {delivery.PickupAddress}."
                        : $"{profile.FullName} ({route}) accepted your pickup for {delivery.TicketCode} and is heading to {delivery.PickupAddress}.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Staff", delivery.IsReturn ? "Lokomove rider accepted a return" : "Lokomove rider accepted a pickup",
                delivery.IsReturn
                    ? $"{profile.FullName} accepted the return of {delivery.TicketCode} and is heading to {delivery.CustomerName}."
                    : $"{profile.FullName} accepted {delivery.TicketCode} and is collecting the device from {delivery.CustomerName}.",
                "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            NotifyRole(conn, transaction, "Admin", delivery.IsReturn ? "Lokomove rider accepted a return" : "Lokomove rider accepted a pickup",
                $"{profile.FullName} accepted {delivery.TicketCode} ({delivery.CustomerName}).",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            InsertAuditLog(conn, courierUserId, profile.FullName, "Courier", delivery.IsReturn ? "Return Accepted" : "Pickup Accepted", "RepairTicket", delivery.TicketCode,
                $"Lokomove rider {profile.FullName} accepted {(delivery.IsReturn ? "return delivery" : "pickup")} {delivery.TicketCode} ({delivery.PickupAddress}).", transaction);
            transaction.Commit();
            return (true, $"{(delivery.IsReturn ? "Return delivery" : "Pickup")} {delivery.TicketCode} accepted. {delivery.CustomerName} was notified by notification and chat.");
        }

        public (bool Success, string Message) DeclineDelivery(int deliveryId, int courierUserId, string? reason)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null) return (false, "That pickup job no longer exists.");
            if (delivery.CourierUserId.HasValue && delivery.CourierUserId != courierUserId)
                return (false, "This pickup belongs to another rider.");
            if (delivery.Status is not ("Awaiting Courier" or "Assigned" or "Accepted"))
                return (false, "This pickup can no longer be declined.");

            string cleanReason = (reason ?? string.Empty).Trim();
            if (cleanReason.Length > 200) cleanReason = cleanReason[..200];

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET CourierUserId = NULL, Status = 'Awaiting Courier', AssignedAt = NULL, AcceptedAt = NULL,
                                                 DeclineReason = @Reason, UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Reason", string.IsNullOrWhiteSpace(cleanReason) ? DBNull.Value : cleanReason);
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            string riderName = GetCourierName(conn, transaction, courierUserId) ?? "A Lokomove rider";
            NotifyRole(conn, transaction, "Admin", "Rider declined a pickup",
                $"{riderName} declined {delivery.TicketCode}{(string.IsNullOrWhiteSpace(cleanReason) ? "" : $" ({cleanReason})")}. Assign another rider.",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            NotifyRole(conn, transaction, "Staff", "Rider declined a pickup",
                $"{riderName} declined {delivery.TicketCode}; Lokomove is matching another rider.",
                "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            if (delivery.CustomerUserId.HasValue && delivery.Status == "Accepted")
            {
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Matching a new Lokomove rider",
                    $"{delivery.TicketCode}: your previous rider became unavailable. We are assigning another rider right away.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            InsertAuditLog(conn, courierUserId, riderName, "Courier", "Pickup Declined", "RepairTicket", delivery.TicketCode,
                $"{riderName} declined pickup {delivery.TicketCode}{(string.IsNullOrWhiteSpace(cleanReason) ? "" : $": {cleanReason}")}.", transaction);
            transaction.Commit();
            return (true, $"Pickup {delivery.TicketCode} returned to the queue.");
        }

        public (bool Success, string Message) MarkPickedUp(int deliveryId, int courierUserId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null || delivery.CourierUserId != courierUserId)
                return (false, "That pickup is not assigned to you.");
            if (delivery.Status != "Accepted")
                return (false, "Accept the pickup before marking it picked up.");

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET Status = 'Picked Up', PickedUpAt = (now() AT TIME ZONE 'Asia/Manila'),
                                                 UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }

            var profile = GetCourierProfileForTransaction(conn, transaction, courierUserId);
            string riderName = profile?.FullName ?? "Your Lokomove rider";
            using (NpgsqlCommand note = new(@"UPDATE RepairTickets
                                              SET TechnicianNotes = left(COALESCE(TechnicianNotes, '') || @Note, 500),
                                                  UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                              WHERE TicketId = @TicketId", conn, transaction))
            {
                note.Parameters.AddWithValue("@Note", delivery.IsReturn
                    ? $" [Lokomove] Rider {riderName} picked up the repaired device from AMR Tech Hub."
                    : $" [Lokomove] Rider {riderName} picked up the device from the customer.");
                note.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                note.ExecuteNonQuery();
            }

            if (delivery.CustomerUserId.HasValue)
            {
                InsertCourierChat(conn, transaction, courierUserId, delivery.CustomerUserId.Value, delivery.IsReturn
                    ? $"Hi {delivery.CustomerName}, I have your repaired {delivery.DeviceModel} with me now and I am heading to your address. Ticket {delivery.TicketCode}. Please prepare ₱{delivery.CollectionAmount:N2} ({delivery.CollectionMethod ?? "COD"}).\n\n— {riderName}, Lokomove"
                    : $"Hi {delivery.CustomerName}, I have your {delivery.DeviceModel} with me now and received the ₱{delivery.AmountToCollect:N2} pickup fee (COD). I am heading straight to AMR Tech Hub. Ticket {delivery.TicketCode}.\n\n— {riderName}, Lokomove");
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value,
                    delivery.IsReturn ? "Your repaired device is on the way" : "Device picked up by Lokomove",
                    delivery.IsReturn
                        ? $"{riderName} picked up your repaired {delivery.DeviceModel} for {delivery.TicketCode} and is bringing it to you."
                        : $"{riderName} picked up your {delivery.DeviceModel} for {delivery.TicketCode} and is on the way to AMR Tech Hub.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Staff", delivery.IsReturn ? "Lokomove return in transit" : "Lokomove device in transit",
                delivery.IsReturn
                    ? $"{riderName} picked up repaired {delivery.TicketCode} from the shop and is heading to {delivery.CustomerName}."
                    : $"{riderName} picked up {delivery.TicketCode} and is delivering it to the shop.",
                "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            InsertAuditLog(conn, courierUserId, riderName, "Courier", delivery.IsReturn ? "Return Picked Up" : "Device Picked Up", "RepairTicket", delivery.TicketCode,
                delivery.IsReturn
                    ? $"Lokomove rider {riderName} picked up repaired {delivery.TicketCode} from AMR Tech Hub for return to {delivery.PickupAddress}."
                    : $"Lokomove rider {riderName} picked up {delivery.TicketCode} from {delivery.PickupAddress}.", transaction);
            transaction.Commit();
            return (true, delivery.IsReturn
                ? $"Marked as picked up. Deliver {delivery.TicketCode} to {delivery.PickupAddress}."
                : $"Marked as picked up. Deliver {delivery.TicketCode} to AMR Tech Hub.");
        }

        public (bool Success, string Message) MarkDelivered(int deliveryId, int courierUserId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.DeliveryId = @Id", p => p.AddWithValue("@Id", deliveryId), transaction, forUpdate: true);
            if (delivery == null || delivery.CourierUserId != courierUserId)
                return (false, "That pickup is not assigned to you.");
            if (delivery.Status != "Picked Up")
                return (false, "Mark the device as picked up before completing the delivery.");

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET Status = 'Delivered', DeliveredAt = (now() AT TIME ZONE 'Asia/Manila'),
                                                 UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE DeliveryId = @Id", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Id", deliveryId);
                cmd.ExecuteNonQuery();
            }
            using (NpgsqlCommand rides = new(@"UPDATE CourierProfiles
                                               SET CompletedRides = CompletedRides + 1
                                               WHERE UserId = @UserId", conn, transaction))
            {
                rides.Parameters.AddWithValue("@UserId", courierUserId);
                rides.ExecuteNonQuery();
            }

            // Return trips can collect the repair balance + rider fee (COD / e-wallet / debit) on handover.
            if (delivery.IsReturn && !string.IsNullOrWhiteSpace(delivery.CollectionMethod) && delivery.CollectionAmount > delivery.Fee)
            {
                decimal estimated = 0m, cashPaid = 0m, digitalPaid = 0m;
                string payStatus = "Unpaid";
                using (NpgsqlCommand read = new("SELECT EstimatedTotal, CashTendered, DigitalPaid, PaymentStatus FROM RepairTickets WHERE TicketId = @TicketId FOR UPDATE", conn, transaction))
                {
                    read.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                    using NpgsqlDataReader r = read.ExecuteReader();
                    if (r.Read())
                    {
                        estimated = r.GetDecimal(0);
                        cashPaid = r.GetDecimal(1);
                        digitalPaid = r.GetDecimal(2);
                        payStatus = r.GetString(3);
                    }
                }

                decimal remainingBefore = Math.Max(0m, estimated - cashPaid - digitalPaid);
                decimal applied = Math.Min(delivery.CollectionAmount - delivery.Fee, remainingBefore);
                if (applied > 0 && payStatus != "Paid" && payStatus != "Paid in Advance")
                {
                    bool isCash = string.Equals(delivery.CollectionMethod, "COD", StringComparison.OrdinalIgnoreCase);
                    decimal remainingAfter = remainingBefore - applied;
                    string nextStatus = remainingAfter > 0 ? "Incomplete Payment" : "Pending Cash Verification";
                    string methodLabel = isCash ? "Cash" : delivery.CollectionMethod!;

                    using (NpgsqlCommand pay = new(@"UPDATE RepairTickets
                            SET CashTendered = CashTendered + @Cash,
                                DigitalPaid = DigitalPaid + @Digital,
                                PaymentMethod = @Method,
                                PaymentStatus = @Status,
                                PaymentReference = left(CASE WHEN COALESCE(PaymentReference, '') = '' THEN @Ref ELSE PaymentReference || ' | ' || @Ref END, 150),
                                TechnicianNotes = left(COALESCE(TechnicianNotes, '') || @Note, 500),
                                UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                            WHERE TicketId = @TicketId", conn, transaction))
                    {
                        pay.Parameters.AddWithValue("@Cash", isCash ? applied : 0m);
                        pay.Parameters.AddWithValue("@Digital", isCash ? 0m : applied);
                        pay.Parameters.AddWithValue("@Method", methodLabel);
                        pay.Parameters.AddWithValue("@Status", nextStatus);
                        pay.Parameters.AddWithValue("@Ref", $"Lokomove rider collected ₱{applied:N2} via {delivery.CollectionMethod}");
                        pay.Parameters.AddWithValue("@Note", $" [Lokomove rider collected ₱{applied:N2} via {delivery.CollectionMethod} on delivery — awaiting staff reconciliation.]");
                        pay.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                        pay.ExecuteNonQuery();
                    }
                    InsertAuditLog(conn, courierUserId, "Lokomove rider", "Courier", "Return Payment Collected", "RepairTicket", delivery.TicketCode,
                        $"Rider collected ₱{applied:N2} via {delivery.CollectionMethod} on return of {delivery.TicketCode} ({nextStatus}).", transaction);
                }
            }

            var profile = GetCourierProfileForTransaction(conn, transaction, courierUserId);
            string riderName = profile?.FullName ?? "Your Lokomove rider";
            using (NpgsqlCommand note = new(@"UPDATE RepairTickets
                                              SET TechnicianNotes = left(COALESCE(TechnicianNotes, '') || @Note, 500),
                                                  UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                              WHERE TicketId = @TicketId", conn, transaction))
            {
                note.Parameters.AddWithValue("@Note", delivery.IsReturn
                    ? $" [Lokomove] Repaired device returned to the customer by {riderName}."
                    : $" [Lokomove] Device delivered to the shop by {riderName}.");
                note.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                note.ExecuteNonQuery();
            }

            if (delivery.IsReturn)
            {
                using NpgsqlCommand complete = new(@"UPDATE RepairTickets
                                                     SET Status = 'Completed', UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                                     WHERE TicketId = @TicketId AND Status = 'Ready for Pickup'", conn, transaction);
                complete.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                if (complete.ExecuteNonQuery() > 0)
                    InsertAuditLog(conn, courierUserId, riderName, "Courier", "Ticket Updated", "RepairTicket", delivery.TicketCode,
                        $"Updated {delivery.TicketCode} status to 'Completed' after the Lokomove return handover.", transaction);
            }

            if (delivery.CustomerUserId.HasValue)
            {
                InsertCourierChat(conn, transaction, courierUserId, delivery.CustomerUserId.Value, delivery.IsReturn
                    ? $"Delivered! Your repaired {delivery.DeviceModel} is back with you (ticket {delivery.TicketCode}).{(delivery.CollectsPayment ? $" I collected ₱{delivery.CollectionAmount:N2} via {delivery.CollectionMethod} on handover — staff will reconcile it." : "")} Thank you for choosing Lokomove!\n\n— {riderName}"
                    : $"Delivered! Your {delivery.DeviceModel} is now safe at AMR Tech Hub (ticket {delivery.TicketCode}). The technicians will begin diagnostics. Thank you for choosing Lokomove!\n\n— {riderName}");
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value,
                    delivery.IsReturn ? "Repaired device delivered to you" : "Device delivered to AMR Tech Hub",
                    delivery.IsReturn
                        ? $"{riderName} handed your repaired {delivery.DeviceModel} back to you for {delivery.TicketCode}. Enjoy your device!"
                        : $"{riderName} handed your {delivery.DeviceModel} to the shop for {delivery.TicketCode}. Diagnostics will start next.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Staff", delivery.IsReturn ? "Repaired device returned" : "Device arrived via Lokomove",
                delivery.IsReturn
                    ? $"{riderName} returned {delivery.TicketCode} ({delivery.DeviceModel}) to {delivery.CustomerName}.{(delivery.CollectsPayment ? $" Collected ₱{delivery.CollectionAmount:N2} via {delivery.CollectionMethod} — verify settlement." : "")}"
                    : $"{riderName} delivered {delivery.TicketCode} ({delivery.DeviceModel}) to the shop. Ready for intake.",
                "Delivery", $"/Home/StaffInbox?search={delivery.TicketCode}");
            NotifyRole(conn, transaction, "Admin", "Lokomove delivery completed",
                $"{riderName} delivered {delivery.TicketCode} for {delivery.CustomerName}. Fee ₱{delivery.Fee:N2}.",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            InsertAuditLog(conn, courierUserId, riderName, "Courier", "Delivery Completed", "RepairTicket", delivery.TicketCode,
                delivery.IsReturn
                    ? $"Lokomove rider {riderName} returned {delivery.TicketCode} to {delivery.CustomerName} at {delivery.PickupAddress}."
                    : $"Lokomove rider {riderName} delivered {delivery.TicketCode} to AMR Tech Hub.", transaction);
            transaction.Commit();
            return (true, delivery.IsReturn
                ? $"Return complete. ₱{delivery.Fee:N2} added to your Lokomove earnings.{(delivery.CollectsPayment ? $" Collected ₱{delivery.CollectionAmount:N2} via {delivery.CollectionMethod} for the shop." : "")}"
                : $"Delivery complete. ₱{delivery.Fee:N2} added to your Lokomove earnings.");
        }

        public void CancelDeliveryForTicket(int ticketId, int? actorId, string actorName, string actorRole)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            List<int> courierIds = new();
            using (NpgsqlCommand find = new(@"SELECT DISTINCT CourierUserId FROM Deliveries
                                             WHERE TicketId = @TicketId AND CourierUserId IS NOT NULL
                                               AND Status IN ('Awaiting Courier', 'Assigned', 'Accepted', 'Picked Up')", conn))
            {
                find.Parameters.AddWithValue("@TicketId", ticketId);
                using NpgsqlDataReader r = find.ExecuteReader();
                while (r.Read()) courierIds.Add(r.GetInt32(0));
            }

            int cancelled;
            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET Status = 'Cancelled', UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE TicketId = @TicketId AND Status IN ('Awaiting Courier', 'Assigned', 'Accepted', 'Picked Up')", conn))
            {
                cmd.Parameters.AddWithValue("@TicketId", ticketId);
                cancelled = cmd.ExecuteNonQuery();
            }
            if (cancelled == 0) return;

            foreach (int courierId in courierIds)
            {
                using NpgsqlCommand notify = new("INSERT INTO Notifications (UserId, Title, Message, Category, LinkUrl) VALUES (@UserId, @Title, @Message, 'Delivery', '/Courier/Dashboard')", conn);
                notify.Parameters.AddWithValue("@UserId", courierId);
                notify.Parameters.AddWithValue("@Title", "Lokomove job cancelled");
                notify.Parameters.AddWithValue("@Message", "A job for this ticket was cancelled. Do not continue it.");
                notify.ExecuteNonQuery();
            }
            InsertAuditLog(conn, actorId, actorName, actorRole, "Lokomove Job Cancelled", "RepairTicket", $"Ticket #{ticketId}",
                $"Cancelled the active Lokomove pickup/return deliveries for ticket #{ticketId}.");
        }

        public List<Delivery> GetAvailablePickups()
        {
            List<Delivery> items = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(DeliverySelect + @" WHERE d.Status = 'Awaiting Courier'
                                                             ORDER BY d.CreatedAt ASC, d.DeliveryId ASC LIMIT 50", conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read()) items.Add(MapDelivery(r));
            return items;
        }

        public List<Delivery> GetCourierJobs(int courierUserId)
        {
            List<Delivery> items = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(DeliverySelect + @" WHERE d.CourierUserId = @CourierUserId
                                                              AND d.Status IN ('Assigned', 'Accepted', 'Picked Up')
                                                              ORDER BY d.UpdatedAt DESC, d.DeliveryId DESC", conn);
            cmd.Parameters.AddWithValue("@CourierUserId", courierUserId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read()) items.Add(MapDelivery(r));
            return items;
        }

        public List<Delivery> GetCourierHistory(int courierUserId, int limit = 20)
        {
            List<Delivery> items = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(DeliverySelect + @" WHERE d.CourierUserId = @CourierUserId
                                                              AND d.Status IN ('Delivered', 'Cancelled')
                                                              ORDER BY d.UpdatedAt DESC, d.DeliveryId DESC LIMIT @Limit", conn);
            cmd.Parameters.AddWithValue("@CourierUserId", courierUserId);
            cmd.Parameters.AddWithValue("@Limit", Math.Clamp(limit, 1, 100));
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read()) items.Add(MapDelivery(r));
            return items;
        }

        public (decimal TodayEarnings, int DeliveredToday, int DeliveredTotal) GetCourierEarnings(int courierUserId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(@"SELECT
                    COALESCE(SUM(CASE WHEN DeliveredAt::date = (now() AT TIME ZONE 'Asia/Manila')::date THEN Fee ELSE 0 END), 0),
                    COUNT(1) FILTER (WHERE DeliveredAt::date = (now() AT TIME ZONE 'Asia/Manila')::date),
                    COUNT(1)
                FROM Deliveries WHERE CourierUserId = @UserId AND Status = 'Delivered'", conn);
            cmd.Parameters.AddWithValue("@UserId", courierUserId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return (0m, 0, 0);
            return (r.GetDecimal(0), Convert.ToInt32(r.GetInt64(1)), Convert.ToInt32(r.GetInt64(2)));
        }

        private static CourierProfile? GetCourierProfileForTransaction(NpgsqlConnection conn, NpgsqlTransaction transaction, int userId)
        {
            using NpgsqlCommand cmd = new(@"SELECT u.UserId, u.FullName, u.Email, u.Phone, cp.VehicleType, cp.PlateNumber, cp.ServiceArea,
                                                   cp.IsAvailable, cp.CompletedRides, cp.Rating, u.IsActive, 0
                                            FROM Users u JOIN CourierProfiles cp ON cp.UserId = u.UserId
                                            WHERE u.UserId = @UserId AND u.Role = 'Courier'", conn, transaction);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new CourierProfile
            {
                UserId = r.GetInt32(0),
                FullName = r.GetString(1),
                Email = r.GetString(2),
                Phone = r.IsDBNull(3) ? null : r.GetString(3),
                VehicleType = r.GetString(4),
                PlateNumber = r.IsDBNull(5) ? null : r.GetString(5),
                ServiceArea = r.GetString(6),
                IsAvailable = r.GetBoolean(7),
                CompletedRides = r.GetInt32(8),
                Rating = r.GetDecimal(9),
                IsActive = r.GetBoolean(10)
            };
        }

        private static string? GetCourierName(NpgsqlConnection conn, NpgsqlTransaction transaction, int userId)
        {
            using NpgsqlCommand cmd = new("SELECT FullName FROM Users WHERE UserId = @UserId", conn, transaction);
            cmd.Parameters.AddWithValue("@UserId", userId);
            object? value = cmd.ExecuteScalar();
            return value == null || value == DBNull.Value ? null : value.ToString();
        }

        // Rider-authored chat message with an in-bell notification for the customer.
        private static void InsertCourierChat(NpgsqlConnection conn, NpgsqlTransaction transaction, int courierUserId, int customerUserId, string text)
        {
            string clean = (text ?? string.Empty).Trim();
            if (clean.Length == 0) return;
            if (clean.Length > 1000) clean = clean[..1000];

            using (NpgsqlCommand cmd = new(@"INSERT INTO ChatMessages (SenderUserId, RecipientUserId, MessageText)
                                            VALUES (@Sender, @Recipient, @Text)", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Sender", courierUserId);
                cmd.Parameters.AddWithValue("@Recipient", customerUserId);
                cmd.Parameters.AddWithValue("@Text", clean);
                cmd.ExecuteNonQuery();
            }
            string snippet = clean.Length > 160 ? clean[..157] + "..." : clean;
            snippet = snippet.Replace("\r", " ").Replace("\n", " ");
            InsertNotification(conn, transaction, customerUserId, "New message from your Lokomove rider", snippet,
                "Chat", $"/Home/Chat?userId={courierUserId}");
        }

        public int? SendCourierChatMessage(int courierUserId, int customerUserId, string messageText)
        {
            string clean = (messageText ?? string.Empty).Trim();
            if (clean.Length == 0) return null;

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            using (NpgsqlCommand check = new(@"SELECT COUNT(1) FROM Users WHERE UserId = @CustomerId AND IsActive = TRUE AND Role = 'Customer'", conn))
            {
                check.Parameters.AddWithValue("@CustomerId", customerUserId);
                if (Convert.ToInt32(check.ExecuteScalar()) == 0) return null;
            }

            using NpgsqlTransaction transaction = conn.BeginTransaction();
            InsertCourierChat(conn, transaction, courierUserId, customerUserId, clean);
            transaction.Commit();
            return courierUserId;
        }
    }
}
