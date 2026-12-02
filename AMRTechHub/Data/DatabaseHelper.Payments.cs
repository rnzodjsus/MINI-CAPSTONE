using System;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        // Each ticket gets a random, unguessable token that backs its scan-to-pay QR link.
        public string GetOrCreatePayToken(string ticketCode)
        {
            if (string.IsNullOrWhiteSpace(ticketCode)) return string.Empty;

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string? existing = ReadPayToken(conn, ticketCode, out bool found);
            if (!found) return string.Empty;
            if (!string.IsNullOrWhiteSpace(existing)) return existing;

            string generated = Guid.NewGuid().ToString("N");
            using (NpgsqlCommand cmd = new(@"UPDATE RepairTickets SET PayToken = @Token
                                             WHERE UPPER(TicketCode) = UPPER(@TicketCode) AND PayToken IS NULL", conn))
            {
                cmd.Parameters.AddWithValue("@Token", generated);
                cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());
                cmd.ExecuteNonQuery();
            }

            // A concurrent page render may have stored its own token first; always return what the row holds.
            return ReadPayToken(conn, ticketCode, out _) ?? generated;
        }

        private static string? ReadPayToken(NpgsqlConnection conn, string ticketCode, out bool found)
        {
            using NpgsqlCommand cmd = new("SELECT PayToken FROM RepairTickets WHERE UPPER(TicketCode) = UPPER(@TicketCode)", conn);
            cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());
            object? result = cmd.ExecuteScalar();
            if (result == null)
            {
                found = false;
                return null;
            }
            found = true;
            return result == DBNull.Value ? null : (string)result;
        }

        // A GCash/bank reference may back only one ticket. Stored references look like
        // "... Ref #123456 ₱..." so the token is bounded by '#' before and a space/peso
        // after, which ignores prefix matches inside longer numbers.
        public string? FindTicketWithPaymentReference(string reference, string exceptTicketCode)
        {
            string clean = (reference ?? string.Empty).Trim();
            if (clean.Length == 0) return null;

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT TicketCode FROM RepairTickets
                                 WHERE UPPER(TicketCode) <> UPPER(@TicketCode)
                                   AND PaymentReference IS NOT NULL
                                   AND (PaymentReference ILIKE '%#' || @Reference || ' %'
                                        OR PaymentReference ILIKE '%#' || @Reference || '|%'
                                        OR PaymentReference ILIKE '%#' || @Reference)
                                 LIMIT 1";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@TicketCode", exceptTicketCode.Trim());
            cmd.Parameters.AddWithValue("@Reference", clean);
            object? result = cmd.ExecuteScalar();
            return result == null || result == DBNull.Value ? null : (string)result;
        }

        public RepairTicket? GetTicketByPayToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length != 32) return null;

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT TicketId, TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
                                        ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
                                        Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
                                        PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PaymentPreference, IntakeChannel,
                                        CreatedAt, UpdatedAt
                                 FROM RepairTickets WHERE PayToken = @Token";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@Token", token.Trim());
            using NpgsqlDataReader r = cmd.ExecuteReader();
            return r.Read() ? MapTicket(r) : null;
        }
    }
}
