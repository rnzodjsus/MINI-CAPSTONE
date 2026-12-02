using System;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        // ==================== ORDER REVIEWS (POST-REPAIR RATING) ====================
        public OrderReview? GetOrderReview(string ticketCode)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            const string sql = @"SELECT ReviewId, TicketId, TicketCode, UserId, CustomerName, Rating, Comment, CreatedAt
                                 FROM OrderReviews WHERE UPPER(TicketCode) = UPPER(@TicketCode)";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());

            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new OrderReview
            {
                ReviewId = r.GetInt32(0),
                TicketId = r.GetInt32(1),
                TicketCode = r.GetString(2),
                UserId = r.IsDBNull(3) ? null : r.GetInt32(3),
                CustomerName = r.GetString(4),
                Rating = r.GetInt16(5),
                Comment = r.IsDBNull(6) ? null : r.GetString(6),
                CreatedAt = r.GetDateTime(7)
            };
        }

        public void SubmitOrderReview(int ticketId, string ticketCode, int? userId, string customerName, int rating, string? comment)
        {
            if (rating < 1 || rating > 5)
                throw new ArgumentException("Please choose a star rating from 1 to 5.");

            string cleanComment = (comment ?? string.Empty).Trim();
            if (cleanComment.Length > 500) cleanComment = cleanComment[..500];

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            const string sql = @"INSERT INTO OrderReviews (TicketId, TicketCode, UserId, CustomerName, Rating, Comment)
                                 VALUES (@TicketId, @TicketCode, @UserId, @CustomerName, @Rating, @Comment)
                                 ON CONFLICT (TicketId) DO NOTHING";
            using (NpgsqlCommand cmd = new(sql, conn))
            {
                cmd.Parameters.AddWithValue("@TicketId", ticketId);
                cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());
                cmd.Parameters.AddWithValue("@UserId", userId.HasValue ? userId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@CustomerName", customerName.Trim());
                cmd.Parameters.AddWithValue("@Rating", (short)rating);
                cmd.Parameters.AddWithValue("@Comment", string.IsNullOrWhiteSpace(cleanComment) ? DBNull.Value : cleanComment);
                if (cmd.ExecuteNonQuery() == 0)
                    throw new InvalidOperationException("This repair order has already been reviewed.");
            }

            InsertAuditLog(conn, userId, customerName.Trim(), userId.HasValue ? "Customer" : "Guest", "Order Reviewed", "RepairTicket", ticketCode,
                $"Rated {ticketCode} {rating}/5 stars" + (string.IsNullOrWhiteSpace(cleanComment) ? "." : $": {cleanComment}"));

            if (rating <= 2)
                NotifyRole(conn, null, "Staff", "Low repair rating received",
                    $"{customerName.Trim()} rated {ticketCode} {rating}/5. Please follow up with the customer.",
                    "Review", $"/Home/OrderDetails?ticketCode={ticketCode}");
        }

        public double GetAverageRating()
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new("SELECT COALESCE(AVG(Rating), 0) FROM OrderReviews", conn);
            return Convert.ToDouble(cmd.ExecuteScalar());
        }
    }
}
