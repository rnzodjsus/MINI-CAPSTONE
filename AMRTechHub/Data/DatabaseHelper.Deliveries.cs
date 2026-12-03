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

        private const string DeliverySelect = @"SELECT d.DeliveryId, d.TicketId, d.TicketCode, d.CourierUserId,
                                                        cu.FullName, cu.Phone, cp.VehicleType, cp.PlateNumber,
                                                        d.Mode, d.PickupAddress, d.PickupContact, d.PickupNotes,
                                                        d.PreferredPickupDate, d.PreferredPickupTime, d.Status, d.Fee, d.DeclineReason,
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
            AssignedAt = r.IsDBNull(17) ? null : r.GetDateTime(17),
            AcceptedAt = r.IsDBNull(18) ? null : r.GetDateTime(18),
            PickedUpAt = r.IsDBNull(19) ? null : r.GetDateTime(19),
            DeliveredAt = r.IsDBNull(20) ? null : r.GetDateTime(20),
            CreatedAt = r.GetDateTime(21),
            UpdatedAt = r.GetDateTime(22),
            CustomerName = r.GetString(23),
            CustomerContact = r.GetString(24),
            CustomerUserId = r.IsDBNull(25) ? null : r.GetInt32(25),
            DeviceModel = r.GetString(26),
            ServiceCategory = r.GetString(27)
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
            return ReadOneDelivery(conn, " WHERE UPPER(d.TicketCode) = UPPER(@TicketCode)", p => p.AddWithValue("@TicketCode", ticketCode.Trim()));
        }

        public Delivery? GetDeliveryForTicket(int ticketId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            return ReadOneDelivery(conn, " WHERE d.TicketId = @TicketId", p => p.AddWithValue("@TicketId", ticketId));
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
                    (TicketId, TicketCode, Mode, PickupAddress, PickupContact, PickupNotes, PreferredPickupDate, PreferredPickupTime, Status, Fee)
                    VALUES (@TicketId, @TicketCode, 'Pickup', @Address, @Contact, @Notes, @Date, @Time, 'Pending Approval', @Fee)
                    ON CONFLICT (TicketId) DO NOTHING", conn, transaction))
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
                    $"{ticket.TicketCode}: your pickup request for {ticket.DeviceModel} at {pickupAddress.Trim()} was submitted. AMR Tech Hub will review it first — pickup fee ₱{LokomovePickupFee:N2} (paid to the rider). You will be notified once approved.",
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

            InsertNotification(conn, transaction, courierUserId, "New Lokomove pickup assigned",
                $"{delivery.TicketCode} • {delivery.DeviceModel} • {delivery.PickupAddress}. Open Lokomove to accept or decline.",
                "Delivery", "/Courier/Dashboard");
            if (delivery.CustomerUserId.HasValue)
            {
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Lokomove rider assigned",
                    $"{delivery.TicketCode}: {courierName} was assigned to your pickup and will confirm shortly.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            InsertAuditLog(conn, actorId, actorName, "Admin", "Courier Assigned", "RepairTicket", delivery.TicketCode,
                $"Assigned Lokomove rider {courierName} to pickup {delivery.TicketCode}.", transaction);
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
            NotifyRole(conn, transaction, "Courier", "Open Lokomove pickup job",
                $"{delivery.TicketCode} • {delivery.DeviceModel} • {delivery.PickupAddress} — first rider to accept gets it.",
                "Delivery", "/Courier/Dashboard");
            InsertAuditLog(conn, actorId, actorName, "Admin", "Courier Job Broadcast", "RepairTicket", delivery.TicketCode,
                $"Broadcast pickup {delivery.TicketCode} to all available Lokomove riders.", transaction);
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
                    $"{delivery.TicketCode}: AMR Tech Hub approved your pickup request. We are matching a Lokomove rider now — pickup fee ₱{delivery.Fee:N2} is paid to the rider.",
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
            string riderMessage = $@"Hi {delivery.CustomerName}! This is {profile.FullName}, your Lokomove rider for {delivery.TicketCode}.

I accepted your pickup for {delivery.DeviceModel}. I am on my way to:
{delivery.PickupAddress}

Please have the device ready and keep {delivery.PickupContact} reachable. Vehicle: {route}. Pickup fee: ₱{delivery.Fee:N2} (paid to me).

You can reply here anytime. See you soon!";

            if (delivery.CustomerUserId.HasValue)
            {
                InsertCourierChat(conn, transaction, courierUserId, delivery.CustomerUserId.Value, riderMessage);
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Lokomove rider is on the way",
                    $"{profile.FullName} ({route}) accepted your pickup for {delivery.TicketCode} and is heading to {delivery.PickupAddress}.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Staff", "Lokomove rider accepted a pickup",
                $"{profile.FullName} accepted {delivery.TicketCode} and is collecting the device from {delivery.CustomerName}.",
                "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            NotifyRole(conn, transaction, "Admin", "Lokomove rider accepted a pickup",
                $"{profile.FullName} accepted {delivery.TicketCode} ({delivery.CustomerName}).",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            InsertAuditLog(conn, courierUserId, profile.FullName, "Courier", "Pickup Accepted", "RepairTicket", delivery.TicketCode,
                $"Lokomove rider {profile.FullName} accepted pickup {delivery.TicketCode} ({delivery.PickupAddress}).", transaction);
            transaction.Commit();
            return (true, $"Pickup {delivery.TicketCode} accepted. {delivery.CustomerName} was notified by notification and chat.");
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
                note.Parameters.AddWithValue("@Note", $" [Lokomove] Rider {riderName} picked up the device from the customer.");
                note.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                note.ExecuteNonQuery();
            }

            if (delivery.CustomerUserId.HasValue)
            {
                InsertCourierChat(conn, transaction, courierUserId, delivery.CustomerUserId.Value,
                    $"Hi {delivery.CustomerName}, I have your {delivery.DeviceModel} with me now. I am heading straight to AMR Tech Hub. Ticket {delivery.TicketCode}.\n\n— {riderName}, Lokomove");
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Device picked up by Lokomove",
                    $"{riderName} picked up your {delivery.DeviceModel} for {delivery.TicketCode} and is on the way to AMR Tech Hub.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Staff", "Lokomove device in transit",
                $"{riderName} picked up {delivery.TicketCode} and is delivering it to the shop.",
                "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            InsertAuditLog(conn, courierUserId, riderName, "Courier", "Device Picked Up", "RepairTicket", delivery.TicketCode,
                $"Lokomove rider {riderName} picked up {delivery.TicketCode} from {delivery.PickupAddress}.", transaction);
            transaction.Commit();
            return (true, $"Marked as picked up. Deliver {delivery.TicketCode} to AMR Tech Hub.");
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

            var profile = GetCourierProfileForTransaction(conn, transaction, courierUserId);
            string riderName = profile?.FullName ?? "Your Lokomove rider";
            using (NpgsqlCommand note = new(@"UPDATE RepairTickets
                                              SET TechnicianNotes = left(COALESCE(TechnicianNotes, '') || @Note, 500),
                                                  UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                              WHERE TicketId = @TicketId", conn, transaction))
            {
                note.Parameters.AddWithValue("@Note", $" [Lokomove] Device delivered to the shop by {riderName}.");
                note.Parameters.AddWithValue("@TicketId", delivery.TicketId);
                note.ExecuteNonQuery();
            }

            if (delivery.CustomerUserId.HasValue)
            {
                InsertCourierChat(conn, transaction, courierUserId, delivery.CustomerUserId.Value,
                    $"Delivered! Your {delivery.DeviceModel} is now safe at AMR Tech Hub (ticket {delivery.TicketCode}). The technicians will begin diagnostics. Thank you for choosing Lokomove!\n\n— {riderName}");
                InsertNotification(conn, transaction, delivery.CustomerUserId.Value, "Device delivered to AMR Tech Hub",
                    $"{riderName} handed your {delivery.DeviceModel} to the shop for {delivery.TicketCode}. Diagnostics will start next.",
                    "Delivery", $"/Home/OrderDetails?ticketCode={delivery.TicketCode}");
            }
            NotifyRole(conn, transaction, "Staff", "Device arrived via Lokomove",
                $"{riderName} delivered {delivery.TicketCode} ({delivery.DeviceModel}) to the shop. Ready for intake.",
                "Delivery", $"/Home/StaffInbox?search={delivery.TicketCode}");
            NotifyRole(conn, transaction, "Admin", "Lokomove delivery completed",
                $"{riderName} delivered {delivery.TicketCode} for {delivery.CustomerName}. Fee ₱{delivery.Fee:N2}.",
                "Delivery", "/Home/AdminConsole?tab=couriers");
            InsertAuditLog(conn, courierUserId, riderName, "Courier", "Delivery Completed", "RepairTicket", delivery.TicketCode,
                $"Lokomove rider {riderName} delivered {delivery.TicketCode} to AMR Tech Hub.", transaction);
            transaction.Commit();
            return (true, $"Delivery complete. ₱{delivery.Fee:N2} added to your Lokomove earnings.");
        }

        public void CancelDeliveryForTicket(int ticketId, int? actorId, string actorName, string actorRole)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            Delivery? delivery = ReadOneDelivery(conn, " WHERE d.TicketId = @TicketId", p => p.AddWithValue("@TicketId", ticketId));
            if (delivery == null || !delivery.IsActive) return;

            using (NpgsqlCommand cmd = new(@"UPDATE Deliveries
                                             SET Status = 'Cancelled', UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                             WHERE TicketId = @TicketId AND Status IN ('Awaiting Courier', 'Assigned', 'Accepted', 'Picked Up')", conn))
            {
                cmd.Parameters.AddWithValue("@TicketId", ticketId);
                cmd.ExecuteNonQuery();
            }
            if (delivery.CourierUserId.HasValue)
            {
                using NpgsqlCommand notify = new("INSERT INTO Notifications (UserId, Title, Message, Category, LinkUrl) VALUES (@UserId, @Title, @Message, 'Delivery', '/Courier/Dashboard')", conn);
                notify.Parameters.AddWithValue("@UserId", delivery.CourierUserId.Value);
                notify.Parameters.AddWithValue("@Title", "Pickup cancelled");
                notify.Parameters.AddWithValue("@Message", $"{delivery.TicketCode} was cancelled. Do not collect the device.");
                notify.ExecuteNonQuery();
            }
            InsertAuditLog(conn, actorId, actorName, actorRole, "Pickup Cancelled", "RepairTicket", delivery.TicketCode,
                $"Lokomove pickup cancelled for {delivery.TicketCode}.");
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
