using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        // ==================== REPAIR TICKETS & TRACKING ====================
        public decimal GetServicePriceByName(string serviceName)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string query = "SELECT BasePrice FROM RepairServices WHERE LOWER(ServiceName) = LOWER(@ServiceName) LIMIT 1";
            using NpgsqlCommand cmd = new(query, conn);
            cmd.Parameters.AddWithValue("@ServiceName", serviceName.Trim());
            object? result = cmd.ExecuteScalar();
            // Custom / free-typed services have no listing price until the technician quotes after inspection.
            return result != null && result != DBNull.Value ? Convert.ToDecimal(result) : 0m;
        }

        public string CreateRepairTicket(int? userId, string customerName, string customerContact, string deviceType, string deviceModel, string serviceCategory, string issueDescription, string? preferredDate, string? preferredTime, string? paymentPreference = null, string intakeChannel = "Booking")
        {
            if (!IsValidName(customerName))
                throw new ArgumentException("Name Exception: names may contain letters, numbers, spaces, and common marks ( . ' - ) — at least one letter is required.");

            // Strict validation: only existing brand & model in DeviceCatalog are allowed
            var catalogDevice = FindCatalogDevice(deviceType, deviceModel);
            if (catalogDevice == null)
            {
                throw new InvalidOperationException($"Unsupported Device Brand/Model: '{deviceModel.Trim()}' is not available in our {deviceType} database catalog. Please select an existing Brand & Model from the list.");
            }

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            // Serialize bookings per date+time slot so two simultaneous requests can't both
            // pass the capacity check for the last open slot (check-then-act race).
            if (!string.IsNullOrWhiteSpace(preferredDate) && !string.IsNullOrWhiteSpace(preferredTime))
            {
                using NpgsqlCommand slotLock = new("SELECT pg_advisory_xact_lock(hashtext(@Slot))", conn, transaction);
                slotLock.Parameters.AddWithValue("@Slot", $"slot:{preferredDate.Trim()}|{preferredTime.Trim()}");
                slotLock.ExecuteNonQuery();

                using NpgsqlCommand countCmd = new(@"SELECT COUNT(1) FROM RepairTickets
                                                    WHERE PreferredDate = @Date AND COALESCE(PreferredTime, '') = @Time
                                                      AND Status <> 'Cancelled'", conn, transaction);
                countCmd.Parameters.AddWithValue("@Date", preferredDate.Trim());
                countCmd.Parameters.AddWithValue("@Time", preferredTime.Trim());
                if (Convert.ToInt32(countCmd.ExecuteScalar()) >= MaxRepairsPerSlot)
                    throw new InvalidOperationException($"Schedule Exception: {preferredDate} • {preferredTime} already has {MaxRepairsPerSlot} repairs booked. Please choose another date or time slot.");
            }

            decimal basePrice = GetServicePriceByName(serviceCategory);

            string preference = string.IsNullOrWhiteSpace(paymentPreference) ? "Pay after repair" : paymentPreference.Trim();
            if (preference.Length > 40) preference = preference[..40];

            string channel = string.Equals(intakeChannel, "Walk-in", StringComparison.OrdinalIgnoreCase) ? "Walk-in" : "Booking";

            string query = @"INSERT INTO RepairTickets (
                                TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                Status, EstimatedTotal, TechnicianNotes, QuoteStatus, PaymentPreference, IntakeChannel
                             ) VALUES (
                                @TicketCode, @UserId, @CustomerName, @CustomerContact, @DeviceType, @DeviceModel,
                                @ServiceCategory, @IssueDescription, @PreferredDate, @PreferredTime,
                                'Booked', @EstimatedTotal, 'Ticket received in queue. Diagnostic check scheduled.', 'None', @PaymentPreference, @IntakeChannel
                             ) ON CONFLICT (TicketCode) DO NOTHING";

            // Random 4-digit suffixes collide as the table grows; retry a few times and let
            // ON CONFLICT ignore a taken code instead of failing the customer's booking.
            string ticketCode = string.Empty;
            int inserted = 0;
            for (int attempt = 1; attempt <= 8 && inserted == 0; attempt++)
            {
                ticketCode = $"AMR-{Random.Shared.Next(1050, 9999)}";
                using NpgsqlCommand cmd = new(query, conn, transaction);
                cmd.Parameters.AddWithValue("@TicketCode", ticketCode);
                cmd.Parameters.AddWithValue("@UserId", userId.HasValue ? userId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@CustomerName", customerName.Trim());
                cmd.Parameters.AddWithValue("@CustomerContact", customerContact.Trim());
                cmd.Parameters.AddWithValue("@DeviceType", catalogDevice.DeviceType);
                cmd.Parameters.AddWithValue("@DeviceModel", catalogDevice.FullDisplayName);
                cmd.Parameters.AddWithValue("@ServiceCategory", serviceCategory.Trim());
                cmd.Parameters.AddWithValue("@IssueDescription", issueDescription.Trim());
                cmd.Parameters.AddWithValue("@PreferredDate", string.IsNullOrWhiteSpace(preferredDate) ? DBNull.Value : preferredDate);
                cmd.Parameters.AddWithValue("@PreferredTime", string.IsNullOrWhiteSpace(preferredTime) ? DBNull.Value : preferredTime);
                cmd.Parameters.AddWithValue("@EstimatedTotal", basePrice);
                cmd.Parameters.AddWithValue("@PaymentPreference", preference);
                cmd.Parameters.AddWithValue("@IntakeChannel", channel);
                inserted = cmd.ExecuteNonQuery();
            }
            if (inserted == 0)
                throw new InvalidOperationException("We couldn't allocate a ticket code right now. Please try booking again.");
            transaction.Commit();

            InsertAuditLog(conn, userId, customerName.Trim(), userId.HasValue ? "Customer" : "Guest", "Repair Booked", "RepairTicket", ticketCode,
                $"Booked {catalogDevice.FullDisplayName} ({catalogDevice.DeviceType}) for '{serviceCategory.Trim()}' via {channel} (Est. ₱{basePrice:N2}; {preference}).");
            if (userId.HasValue)
                InsertNotification(conn, null, userId.Value, "Repair booking confirmed",
                    $"{ticketCode} for {catalogDevice.FullDisplayName} has been booked. Track diagnostics and repair progress in Live Tracker.",
                    "Booking", $"/Home/LiveTracker?ticketCode={ticketCode}");
            if (channel == "Booking")
                NotifyRole(conn, null, "Staff", "New repair booking",
                    $"{customerName.Trim()} booked {ticketCode} for {catalogDevice.FullDisplayName} — {serviceCategory.Trim()}.",
                    "Booking", $"/Home/StaffInbox?search={ticketCode}");

            return ticketCode;
        }

        public List<RepairTicket> GetTickets(string? search = null, string? statusFilter = null, int? userId = null, string? customerEmail = null, string? channel = null)
        {
            List<RepairTicket> tickets = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            StringBuilder sql = new(@"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                             ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                             Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                             PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                             CreatedAt, UpdatedAt
                                      FROM RepairTickets WHERE 1=1 ");

            using NpgsqlCommand cmd = new();
            cmd.Connection = conn;

            if (userId.HasValue || !string.IsNullOrWhiteSpace(customerEmail))
            {
                sql.Append(" AND (UserId = @UserId OR LOWER(CustomerContact) = LOWER(@CustomerEmail)) ");
                cmd.Parameters.AddWithValue("@UserId", userId ?? -1);
                cmd.Parameters.AddWithValue("@CustomerEmail", customerEmail ?? string.Empty);
            }

            if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter != "All")
            {
                sql.Append(" AND Status = @StatusFilter ");
                cmd.Parameters.AddWithValue("@StatusFilter", statusFilter);
            }

            if (!string.IsNullOrWhiteSpace(channel) && channel != "All")
            {
                sql.Append(" AND IntakeChannel = @Channel ");
                cmd.Parameters.AddWithValue("@Channel", channel);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                sql.Append(" AND (TicketCode ILIKE @Search OR CustomerName ILIKE @Search OR DeviceModel ILIKE @Search OR ServiceCategory ILIKE @Search) ");
                cmd.Parameters.AddWithValue("@Search", $"%{search.Trim()}%");
            }

            sql.Append(" ORDER BY UpdatedAt DESC, TicketId DESC");
            cmd.CommandText = sql.ToString();

            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                tickets.Add(MapTicket(r));
            }
            return tickets;
        }

        public (List<RepairTicket> Items, int Total) GetTicketsPage(string? search = null, string? statusFilter = null, int page = 1, int pageSize = 20, string? channel = null, string? deviceType = null)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 5, 100);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            StringBuilder filter = new(" WHERE 1=1 ");
            List<(string Name, object Value)> parameters = new();

            if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter != "All")
            {
                filter.Append(" AND Status = @StatusFilter ");
                parameters.Add(("@StatusFilter", statusFilter));
            }

            if (!string.IsNullOrWhiteSpace(channel) && channel != "All")
            {
                filter.Append(" AND IntakeChannel = @Channel ");
                parameters.Add(("@Channel", channel));
            }

            if (!string.IsNullOrWhiteSpace(deviceType) && deviceType != "All")
            {
                filter.Append(" AND DeviceType = @DeviceType ");
                parameters.Add(("@DeviceType", deviceType));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                filter.Append(" AND (TicketCode ILIKE @Search OR CustomerName ILIKE @Search OR DeviceModel ILIKE @Search OR ServiceCategory ILIKE @Search) ");
                parameters.Add(("@Search", $"%{search.Trim()}%"));
            }

            using (NpgsqlCommand countCmd = new("SELECT COUNT(1) FROM RepairTickets" + filter, conn))
            {
                foreach (var p in parameters) countCmd.Parameters.AddWithValue(p.Name, p.Value);
                int total = Convert.ToInt32(countCmd.ExecuteScalar());
                if (total == 0) return (new List<RepairTicket>(), 0);

                using NpgsqlCommand cmd = new(@"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                                   ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                                   Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                                   PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                                   CreatedAt, UpdatedAt
                                            FROM RepairTickets" + filter + @"
                                            ORDER BY UpdatedAt DESC, TicketId DESC
                                            LIMIT @PageSize OFFSET @Offset", conn);
                foreach (var p in parameters) cmd.Parameters.AddWithValue(p.Name, p.Value);
                cmd.Parameters.AddWithValue("@Offset", (page - 1) * pageSize);
                cmd.Parameters.AddWithValue("@PageSize", pageSize);

                List<RepairTicket> items = new();
                using NpgsqlDataReader r = cmd.ExecuteReader();
                while (r.Read()) items.Add(MapTicket(r));
                return (items, total);
            }
        }

        public RepairTicket? GetTicketByCode(string ticketCode)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = @"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                  ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                  Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                  PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                  CreatedAt, UpdatedAt
                           FROM RepairTickets WHERE UPPER(TicketCode) = UPPER(@TicketCode)";

            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());

            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (r.Read())
            {
                return MapTicket(r);
            }
            return null;
        }

        public RepairTicket? GetTicketById(int ticketId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            const string sql = @"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                        ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                        Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                        PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                        CreatedAt, UpdatedAt
                                 FROM RepairTickets WHERE TicketId = @TicketId";

            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@TicketId", ticketId);

            using NpgsqlDataReader r = cmd.ExecuteReader();
            return r.Read() ? MapTicket(r) : null;
        }

        private static RepairTicket MapTicket(NpgsqlDataReader r)
        {
            return new RepairTicket
            {
                TicketId = r.GetInt32(0),
                TicketCode = r.GetString(1),
                UserId = r.IsDBNull(2) ? null : r.GetInt32(2),
                CustomerName = r.GetString(3),
                CustomerContact = r.GetString(4),
                DeviceType = r.GetString(5),
                DeviceModel = r.GetString(6),
                ServiceCategory = r.GetString(7),
                IssueDescription = r.GetString(8),
                PreferredDate = r.IsDBNull(9) ? null : r.GetString(9),
                PreferredTime = r.IsDBNull(10) ? null : r.GetString(10),
                Status = r.GetString(11),
                EstimatedTotal = r.GetDecimal(12),
                TechnicianNotes = r.IsDBNull(13) ? null : r.GetString(13),
                QuoteDescription = r.IsDBNull(14) ? null : r.GetString(14),
                QuoteAmount = r.GetDecimal(15),
                QuoteStatus = r.GetString(16),
                PaymentMethod = r.IsDBNull(17) ? null : r.GetString(17),
                PaymentStatus = r.IsDBNull(18) ? "Unpaid" : r.GetString(18),
                PaymentReference = r.IsDBNull(19) ? null : r.GetString(19),
                CashTendered = r.IsDBNull(20) ? 0m : r.GetDecimal(20),
                DigitalPaid = r.IsDBNull(21) ? 0m : r.GetDecimal(21),
                PaidAt = r.IsDBNull(22) ? null : r.GetDateTime(22),
                PaymentPreference = r.IsDBNull(23) ? "Pay after repair" : r.GetString(23),
                IntakeChannel = r.IsDBNull(24) ? "Booking" : r.GetString(24),
                CreatedAt = r.GetDateTime(25),
                UpdatedAt = r.GetDateTime(26)
            };
        }

        private static string CombinePaymentMethods(string? existing, string current)
        {
            List<string> methods = new();
            foreach (string method in new[] { "Cash", "E-Wallet", "Bank Transfer", "Debit Card" })
            {
                if (method == current || (existing?.Contains(method, StringComparison.OrdinalIgnoreCase) ?? false))
                    methods.Add(method);
            }
            return string.Join(" + ", methods);
        }

        public void SubmitTicketPayment(string ticketCode, string paymentMethod, string paymentReference, decimal cashAmount = 0m,
            decimal digitalAmount = 0m, int? actorUserId = null, string actorName = "Customer", bool allowBeforeCompletion = false,
            string actorRole = "Customer")
        {
            string method = paymentMethod.Trim();
            if (method != "Cash" && method != "E-Wallet" && method != "Bank Transfer" && method != "Debit Card")
                throw new ArgumentException("Unsupported payment method. Choose Cash, E-Wallet, Bank Transfer, or Debit Card.");

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();
            const string selectSql = @"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                               ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                               Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                               PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                               CreatedAt, UpdatedAt
                                        FROM RepairTickets WHERE UPPER(TicketCode) = UPPER(@TicketCode) FOR UPDATE";
            RepairTicket? ticket;
            using (NpgsqlCommand selectCmd = new(selectSql, conn, transaction))
            {
                selectCmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());
                using NpgsqlDataReader r = selectCmd.ExecuteReader();
                ticket = r.Read() ? MapTicket(r) : null;
            }

            if (ticket == null) throw new InvalidOperationException("Repair ticket not found.");
            if (ticket.Status == "Cancelled")
                throw new InvalidOperationException("This booking was cancelled; payment can no longer be recorded.");
            if (ticket.Status != "Completed" && !allowBeforeCompletion)
                throw new InvalidOperationException("Payment is only allowed once the repair is marked Completed.");
            if (ticket.PaymentStatus == "Paid")
                throw new InvalidOperationException("This ticket is already fully paid.");
            if (ticket.PaymentStatus == "Paid in Advance")
                throw new InvalidOperationException("This ticket was already fully paid in advance. Staff will verify the settlement at pickup.");
            if (ticket.RemainingBalance <= 0)
                throw new InvalidOperationException("This ticket is fully covered and is awaiting staff verification.");

            decimal recordedCash = ticket.CashTendered;
            decimal recordedDigital = ticket.DigitalPaid;
            decimal amountSubmitted;
            string status;
            string noteAppend;
            string reference;

            if (method == "Cash")
            {
                if (cashAmount <= 0)
                    throw new ArgumentException("Please enter a valid cash amount greater than ₱0.00.");
                amountSubmitted = cashAmount;
                decimal appliedCash = Math.Min(cashAmount, ticket.RemainingBalance);
                decimal change = Math.Max(0m, cashAmount - appliedCash);
                recordedCash += appliedCash;
                decimal remainingAfter = Math.Max(0m, ticket.EstimatedTotal - recordedCash - recordedDigital);
                // Counter cash entered by staff is final; customer-declared cash still needs staff verification.
                status = remainingAfter > 0
                    ? "Incomplete Payment"
                    : (actorRole == "Customer" ? "Pending Cash Verification" : "Paid");
                reference = $"Cash ₱{appliedCash:N2}";
                noteAppend = remainingAfter > 0
                    ? $" [Cash payment ₱{appliedCash:N2} recorded. Total paid ₱{recordedCash + recordedDigital:N2}; remaining ₱{remainingAfter:N2}.]"
                    : actorRole == "Customer"
                        ? $" [Cash settlement ₱{appliedCash:N2} recorded{(change > 0 ? $"; change ₱{change:N2}" : "")}. Full balance covered; awaiting staff verification.]"
                        : $" [Cash settlement ₱{appliedCash:N2} verified by staff at the counter{(change > 0 ? $"; change ₱{change:N2}" : "")}.]";
            }
            else
            {
                if (digitalAmount <= 0)
                    throw new ArgumentException($"Enter a valid {method} amount greater than ₱0.00.");
                if (digitalAmount > ticket.RemainingBalance)
                    throw new ArgumentException($"The {method} amount cannot exceed the remaining balance of ₱{ticket.RemainingBalance:N2}.");
                amountSubmitted = digitalAmount;
                recordedDigital += digitalAmount;
                decimal remainingAfter = Math.Max(0m, ticket.EstimatedTotal - recordedCash - recordedDigital);
                bool repairCompleted = ticket.Status == "Completed";
                status = remainingAfter > 0
                    ? "Incomplete Payment"
                    : (repairCompleted ? "Paid" : "Paid in Advance");
                reference = $"{method} {paymentReference.Trim()} ₱{digitalAmount:N2}";
                noteAppend = remainingAfter > 0
                    ? $" [{method} payment ₱{digitalAmount:N2} recorded. Total paid ₱{recordedCash + recordedDigital:N2}; remaining settlement ₱{remainingAfter:N2}.]"
                    : repairCompleted
                        ? $" [{method} settlement ₱{digitalAmount:N2} recorded. Full balance paid; cash paid ₱{recordedCash:N2}, digital paid ₱{recordedDigital:N2}.]"
                        : $" [{method} advance payment ₱{digitalAmount:N2} recorded. Full balance covered in advance while the repair is still in progress; staff verification happens at pickup.]";
            }

            string combinedMethods = CombinePaymentMethods(ticket.PaymentMethod, method);
            string combinedReference = string.IsNullOrWhiteSpace(ticket.PaymentReference) || ticket.PaymentReference == "N/A"
                ? reference
                : ticket.PaymentReference + " | " + reference;
            if (combinedReference.Length > 150) combinedReference = combinedReference[..147] + "...";

            string sql = @"UPDATE RepairTickets
                           SET PaymentMethod = @PaymentMethod,
                               PaymentStatus = @PaymentStatus,
                               PaymentReference = @PaymentReference,
                               CashTendered = @CashTendered,
                               DigitalPaid = @DigitalPaid,
                               PaidAt = CASE WHEN @PaymentStatus = 'Paid' OR @PaymentStatus = 'Paid in Advance'
                                             THEN (now() AT TIME ZONE 'Asia/Manila') ELSE PaidAt END,
                               TechnicianNotes = left(COALESCE(TechnicianNotes, '') || @NoteAppend, 500),
                               UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                           WHERE TicketId = @TicketId AND Status <> 'Cancelled' AND (Status = 'Completed' OR @AllowAdvance = TRUE)";

            using (NpgsqlCommand cmd = new(sql, conn, transaction))
            {
                cmd.Parameters.AddWithValue("@TicketId", ticket.TicketId);
                cmd.Parameters.AddWithValue("@PaymentMethod", combinedMethods);
                cmd.Parameters.AddWithValue("@PaymentStatus", status);
                cmd.Parameters.AddWithValue("@PaymentReference", combinedReference);
                cmd.Parameters.AddWithValue("@CashTendered", recordedCash);
                cmd.Parameters.AddWithValue("@DigitalPaid", recordedDigital);
                cmd.Parameters.AddWithValue("@NoteAppend", noteAppend);
                cmd.Parameters.AddWithValue("@AllowAdvance", allowBeforeCompletion);
                if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Payment could not be recorded. Refresh the ticket and try again.");
            }

            decimal totalPaid = recordedCash + recordedDigital;
            decimal remaining = Math.Max(0m, ticket.EstimatedTotal - totalPaid);
            InsertAuditLog(conn, actorUserId, actorName, actorRole, "Payment Recorded", "RepairTicket", ticket.TicketCode,
                $"{(actorRole == "Customer" ? "Submitted" : "Recorded")} ₱{amountSubmitted:N2} via {method} for {ticket.TicketCode} ({status}). Total paid ₱{totalPaid:N2}; remaining ₱{remaining:N2}.", transaction);

            if (actorRole == "Customer")
            {
                if (ticket.UserId.HasValue)
                {
                    InsertNotification(conn, transaction, ticket.UserId.Value,
                        remaining > 0
                            ? "Part-payment saved"
                            : status == "Paid" ? "Payment completed"
                            : status == "Paid in Advance" ? "Paid in advance — awaiting pickup"
                            : "Payment awaiting verification",
                        $"{ticket.TicketCode}: ₱{amountSubmitted:N2} via {method} saved. Total paid ₱{totalPaid:N2}; remaining ₱{remaining:N2}.",
                        "Payment", $"/Home/LiveTracker?ticketCode={ticket.TicketCode}");
                }
                NotifyRole(conn, transaction, "Staff", remaining > 0 ? "Part-payment recorded" : "Customer payment recorded",
                    $"{ticket.TicketCode}: {ticket.CustomerName} paid ₱{amountSubmitted:N2} via {method}. Total paid ₱{totalPaid:N2}; remaining ₱{remaining:N2} ({status}).",
                    "Payment", $"/Home/StaffInbox?search={ticket.TicketCode}");
            }
            else if (ticket.UserId.HasValue)
            {
                InsertNotification(conn, transaction, ticket.UserId.Value,
                    remaining > 0 ? "Part-payment recorded by staff"
                        : status == "Paid" ? "Payment recorded — settled"
                        : "Advance payment recorded by staff",
                    $"{ticket.TicketCode}: {actorName} recorded ₱{amountSubmitted:N2} via {method}. Total paid ₱{totalPaid:N2}; remaining ₱{remaining:N2}.",
                    "Payment", $"/Home/LiveTracker?ticketCode={ticket.TicketCode}");
            }
            transaction.Commit();
        }

        public void ConfirmCashPaymentByStaff(int ticketId, int? staffId = null, string staffName = "Staff")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();
            const string selectSql = @"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                               ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                               Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                               PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                               CreatedAt, UpdatedAt
                                        FROM RepairTickets WHERE TicketId = @TicketId FOR UPDATE";
            RepairTicket? ticket;
            using (NpgsqlCommand findCmd = new(selectSql, conn, transaction))
            {
                findCmd.Parameters.AddWithValue("@TicketId", ticketId);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                ticket = r.Read() ? MapTicket(r) : null;
            }
            if (ticket == null || ticket.Status != "Completed")
                throw new InvalidOperationException("Unable to verify payment. Ensure the ticket exists and is Completed.");
            if (ticket.PaymentStatus != "Pending Cash Verification" && ticket.PaymentStatus != "Paid in Advance")
                throw new InvalidOperationException("Only a fully covered payment awaiting verification can be confirmed. An incomplete balance cannot be marked Paid.");
            if (ticket.RemainingBalance > 0)
                throw new InvalidOperationException("An incomplete balance cannot be marked Paid. Record the remaining amount first.");

            using NpgsqlCommand cmd = new(@"UPDATE RepairTickets
                                         SET PaymentStatus = 'Paid', PaidAt = COALESCE(PaidAt, (now() AT TIME ZONE 'Asia/Manila')), UpdatedAt = (now() AT TIME ZONE 'Asia/Manila'),
                                             TechnicianNotes = left(COALESCE(TechnicianNotes, '') || ' [Staff verified the full settlement.]', 500)
                                         WHERE TicketId = @TicketId AND (PaymentStatus = 'Pending Cash Verification' OR PaymentStatus = 'Paid in Advance')", conn, transaction);
            cmd.Parameters.AddWithValue("@TicketId", ticketId);
            if (cmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Payment verification status changed. Refresh and try again.");

            InsertAuditLog(conn, staffId, staffName, "Staff", "Payment Verified", "RepairTicket", ticket.TicketCode,
                $"Verified full settlement of ₱{ticket.EstimatedTotal:N2} for {ticket.TicketCode} (Cash ₱{ticket.CashTendered:N2}; Digital ₱{ticket.DigitalPaid:N2}).", transaction);
            if (ticket.UserId.HasValue)
                InsertNotification(conn, transaction, ticket.UserId.Value, "Payment verified",
                    $"Staff verified the full ₱{ticket.EstimatedTotal:N2} settlement for {ticket.TicketCode}. Your receipt is now marked Paid.",
                    "Payment", $"/Home/LiveTracker?ticketCode={ticket.TicketCode}");
            transaction.Commit();
        }

        public bool UpdateTicketByStaff(int ticketId, string status, string technicianNotes, string? quoteDescription, decimal quoteAmount, int? staffId = null, string staffName = "Staff", string? cancelReason = null)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string ticketCode = $"Ticket #{ticketId}";
            string existingDesc = string.Empty;
            decimal existingAmt = 0m;
            string existingQuoteStatus = "None";
            int? customerId = null;

            using (NpgsqlCommand checkCmd = new("SELECT TicketCode, COALESCE(QuoteDescription, ''), COALESCE(QuoteAmount, 0), COALESCE(QuoteStatus, 'None'), UserId FROM RepairTickets WHERE TicketId = @TicketId", conn))
            {
                checkCmd.Parameters.AddWithValue("@TicketId", ticketId);
                using NpgsqlDataReader r = checkCmd.ExecuteReader();
                if (r.Read())
                {
                    ticketCode = r.GetString(0);
                    existingDesc = r.GetString(1);
                    existingAmt = r.GetDecimal(2);
                    existingQuoteStatus = r.GetString(3);
                    if (!r.IsDBNull(4)) customerId = r.GetInt32(4);
                }
            }

            string cleanDesc = quoteDescription?.Trim() ?? string.Empty;
            bool hasValidQuoteInput = !string.IsNullOrWhiteSpace(cleanDesc) && quoteAmount > 0;
            bool isNewOrChangedQuote = hasValidQuoteInput &&
                (existingQuoteStatus == "None" || !string.Equals(existingDesc, cleanDesc, StringComparison.Ordinal) || existingAmt != quoteAmount);

            bool isCancel = string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase);
            string cleanNotes = string.IsNullOrWhiteSpace(technicianNotes) ? string.Empty : technicianNotes.Trim();
            string cleanReason = (cancelReason ?? string.Empty).Trim();
            if (cleanReason.Length > 200) cleanReason = cleanReason[..200];
            if (isCancel)
            {
                string marker = cleanReason.Length > 0 ? $" [Cancel reason: {cleanReason}]" : " [Cancelled]";
                int room = Math.Max(0, 500 - marker.Length);
                string baseNotes = cleanNotes.Length > room ? cleanNotes[..room].TrimEnd() : cleanNotes;
                cleanNotes = (baseNotes + marker).Trim();
            }

            string query;
            using NpgsqlCommand cmd = new();
            cmd.Connection = conn;

            if (isNewOrChangedQuote)
            {
                query = @"UPDATE RepairTickets
                          SET Status = @Status,
                              TechnicianNotes = @TechnicianNotes,
                              QuoteDescription = @QuoteDescription,
                              QuoteAmount = @QuoteAmount,
                              QuoteStatus = 'Pending',
                              UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                          WHERE TicketId = @TicketId";
                cmd.Parameters.AddWithValue("@QuoteDescription", cleanDesc);
                cmd.Parameters.AddWithValue("@QuoteAmount", quoteAmount);
            }
            else
            {
                query = @"UPDATE RepairTickets
                          SET Status = @Status,
                              TechnicianNotes = @TechnicianNotes,
                              UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                          WHERE TicketId = @TicketId";
            }

            cmd.CommandText = query;
            cmd.Parameters.AddWithValue("@TicketId", ticketId);
            cmd.Parameters.AddWithValue("@Status", status);
            cmd.Parameters.AddWithValue("@TechnicianNotes", string.IsNullOrEmpty(cleanNotes) ? DBNull.Value : cleanNotes);
            cmd.ExecuteNonQuery();

            string detailMsg;
            if (isNewOrChangedQuote)
                detailMsg = $"Updated {ticketCode} status to '{status}' and sent add-on quote '{cleanDesc}' (+₱{quoteAmount:N2}).";
            else if (isCancel)
                detailMsg = cleanReason.Length > 0
                    ? $"Cancelled {ticketCode} from the bench. Reason: {cleanReason}"
                    : $"Cancelled {ticketCode} from the bench.";
            else
                detailMsg = $"Updated {ticketCode} bench status to '{status}'.";
            InsertAuditLog(conn, staffId, staffName, "Staff", "Ticket Updated", "RepairTicket", ticketCode, detailMsg);
            if (customerId.HasValue)
            {
                string title = isNewOrChangedQuote ? "New add-on quote needs your approval"
                    : isCancel ? "Repair cancelled"
                    : $"Repair status: {status}";
                string message = isNewOrChangedQuote
                    ? $"{ticketCode} has a new add-on quote: {cleanDesc} (+₱{quoteAmount:N2}). Open Live Tracker to approve or decline it."
                    : isCancel
                        ? $"{ticketCode} was cancelled by {staffName}." + (cleanReason.Length > 0 ? $" Reason: {cleanReason}" : string.Empty)
                        : $"{ticketCode} was updated to '{status}' by {staffName}. Open Live Tracker for the latest technician notes.";
                InsertNotification(conn, null, customerId.Value, title, message, "Repair Update", $"/Home/LiveTracker?ticketCode={ticketCode}");
            }

            return isNewOrChangedQuote;
        }

        public void RespondToMidRepairQuote(string ticketCode, string decision, int? customerId = null, string customerName = "Customer")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string query = decision == "Approved"
                ? @"UPDATE RepairTickets
                    SET QuoteStatus = 'Approved',
                        EstimatedTotal = EstimatedTotal + QuoteAmount,
                        PaymentStatus = CASE WHEN PaymentStatus IN ('Paid', 'Paid in Advance')
                                             AND (CashTendered + DigitalPaid) < (EstimatedTotal + QuoteAmount)
                                             THEN 'Incomplete Payment' ELSE PaymentStatus END,
                        TechnicianNotes = left(COALESCE(TechnicianNotes, '') || ' [Customer APPROVED add-on quote.]', 500),
                        UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                    WHERE TicketCode = @TicketCode AND QuoteStatus = 'Pending'"
                : @"UPDATE RepairTickets
                    SET QuoteStatus = 'Declined',
                        TechnicianNotes = left(COALESCE(TechnicianNotes, '') || ' [Customer DECLINED add-on quote; proceeding with base repair only.]', 500),
                        UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                    WHERE TicketCode = @TicketCode AND QuoteStatus = 'Pending'";

            using NpgsqlCommand cmd = new(query, conn);
            cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());
            cmd.ExecuteNonQuery();

            InsertAuditLog(conn, customerId, customerName, "Customer", $"Add-On Quote {decision}", "RepairTicket", ticketCode.Trim(),
                $"Customer {decision.ToLowerInvariant()} mid-repair add-on quote on ticket {ticketCode.Trim()}.");
            NotifyRole(conn, null, "Staff", $"Add-on quote {decision.ToLowerInvariant()}",
                $"{customerName} {decision.ToLowerInvariant()} the add-on quote for {ticketCode.Trim()}.",
                "Repair Update", $"/Home/StaffInbox?search={ticketCode.Trim()}");
        }

        public void CancelOrDeleteTicket(int ticketId, bool permanentDelete = false, int? actorId = null, string actorName = "User", string actorRole = "Customer", string? reason = null)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string code = $"Ticket #{ticketId}";
            using (NpgsqlCommand findCmd = new("SELECT TicketCode FROM RepairTickets WHERE TicketId = @TicketId", conn))
            {
                findCmd.Parameters.AddWithValue("@TicketId", ticketId);
                object? res = findCmd.ExecuteScalar();
                if (res != null && res != DBNull.Value) code = res.ToString()!;
            }

            string cleanReason = (reason ?? string.Empty).Trim();
            if (cleanReason.Length > 200) cleanReason = cleanReason[..200];
            string marker = string.IsNullOrEmpty(cleanReason) ? "[Cancelled]" : $"[Cancel reason: {cleanReason}]";

            string query = permanentDelete
                ? "DELETE FROM RepairTickets WHERE TicketId = @TicketId"
                : @"UPDATE RepairTickets
                    SET Status = 'Cancelled',
                        TechnicianNotes = left(COALESCE(TechnicianNotes, '') || @Marker, 500),
                        UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                    WHERE TicketId = @TicketId";

            using NpgsqlCommand cmd = new(query, conn);
            cmd.Parameters.AddWithValue("@TicketId", ticketId);
            if (!permanentDelete) cmd.Parameters.AddWithValue("@Marker", " " + marker);
            cmd.ExecuteNonQuery();

            string cancelDetail = string.IsNullOrEmpty(cleanReason)
                ? $"Cancelled repair booking {code}."
                : $"Cancelled repair booking {code}. Reason: {cleanReason}";

            InsertAuditLog(conn, actorId, actorName, actorRole,
                permanentDelete ? "Ticket Deleted" : "Ticket Cancelled",
                "RepairTicket", code,
                permanentDelete ? $"Permanently deleted repair ticket {code}." : cancelDetail);

            if (!permanentDelete)
            {
                string notification = string.IsNullOrEmpty(cleanReason)
                    ? $"{actorName} ({actorRole}) cancelled booking {code}."
                    : $"{actorName} ({actorRole}) cancelled booking {code}. Reason: {cleanReason}";
                NotifyRole(conn, null, "Staff", "Booking cancelled", notification, "Repair Update", $"/Home/StaffInbox?search={code}");
                NotifyRole(conn, null, "Admin", "Booking cancelled", notification, "Repair Update", $"/Home/AdminConsole");
            }
        }

        public const int MaxRepairsPerSlot = 3;

        // Capacity guard for booking: how many non-cancelled repairs already sit in this date + time slot.
        public int CountScheduledRepairs(string preferredDate, string preferredTime)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new(@"SELECT COUNT(1) FROM RepairTickets
                                            WHERE PreferredDate = @Date AND COALESCE(PreferredTime, '') = @Time
                                              AND Status <> 'Cancelled'", conn);
            cmd.Parameters.AddWithValue("@Date", preferredDate.Trim());
            cmd.Parameters.AddWithValue("@Time", (preferredTime ?? string.Empty).Trim());
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }
}
