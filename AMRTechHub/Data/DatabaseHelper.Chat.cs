using System;
using System.Collections.Generic;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public sealed class ChatSendResult
    {
        public int MessageId { get; set; }
        public int? AttachmentId { get; set; }
    }

    public sealed class ChatAttachmentFile
    {
        public string FileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = "application/octet-stream";
        public byte[] Data { get; set; } = Array.Empty<byte>();
    }

    public partial class DatabaseHelper
    {
        public const int MaxChatAttachmentBytes = 10 * 1024 * 1024;

        private static readonly string[] AllowedChatImageTypes =
            { "image/jpeg", "image/png", "image/gif", "image/webp" };

        public static bool IsAllowedChatImageType(string? contentType) =>
            contentType != null && Array.IndexOf(AllowedChatImageTypes, contentType.ToLowerInvariant()) >= 0;

        // Customers chat with the support side (Staff + Admin) and only with a
        // courier after that courier has accepted one of the customer's delivery
        // orders. Couriers chat only with customers whose delivery they accepted;
        // support chats with customers.
        public List<ChatParticipant> GetChatParticipants(int currentUserId, string? currentRole)
        {
            bool isCustomer = (currentRole ?? string.Empty) == "Customer";
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT u.UserId, u.FullName, u.Email, u.Role,
                                        COALESCE((SELECT COALESCE(NULLIF(cm.MessageText, ''), 'Photo') FROM ChatMessages cm
                                                WHERE (cm.SenderUserId = u.UserId AND cm.RecipientUserId = @CurrentUserId)
                                                   OR (cm.SenderUserId = @CurrentUserId AND cm.RecipientUserId = u.UserId)
                                                ORDER BY cm.SentAt DESC, cm.MessageId DESC LIMIT 1), 'No messages yet'),
                                        COALESCE((SELECT MAX(cm.SentAt) FROM ChatMessages cm
                                                WHERE (cm.SenderUserId = u.UserId AND cm.RecipientUserId = @CurrentUserId)
                                                   OR (cm.SenderUserId = @CurrentUserId AND cm.RecipientUserId = u.UserId)), u.CreatedAt),
                                        (SELECT COUNT(1) FROM ChatMessages cm
                                         WHERE cm.SenderUserId = u.UserId AND cm.RecipientUserId = @CurrentUserId AND cm.ReadAt IS NULL)
                                 FROM Users u
                                 WHERE u.IsActive = TRUE
                                   AND u.UserId <> @CurrentUserId
                                   AND ((@IsCustomer = TRUE AND (
                                            u.Role IN ('Staff', 'Admin')
                                            OR (u.Role = 'Courier' AND EXISTS (
                                                SELECT 1
                                                FROM Deliveries d
                                                JOIN RepairTickets t ON t.TicketId = d.TicketId
                                                WHERE d.CourierUserId = u.UserId
                                                  AND d.AcceptedAt IS NOT NULL
                                                  AND t.UserId = @CurrentUserId))))
                                     OR (@IsCustomer = FALSE AND @CurrentRole = 'Courier' AND u.Role = 'Customer' AND EXISTS (
                                            SELECT 1
                                            FROM Deliveries d
                                            JOIN RepairTickets t ON t.TicketId = d.TicketId
                                            WHERE d.CourierUserId = @CurrentUserId
                                              AND d.AcceptedAt IS NOT NULL
                                              AND t.UserId = u.UserId))
                                     OR (@IsCustomer = FALSE AND @CurrentRole <> 'Courier' AND u.Role = 'Customer'))
                                 ORDER BY 7 DESC, 6 DESC, 2";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@CurrentUserId", currentUserId);
            cmd.Parameters.AddWithValue("@IsCustomer", isCustomer);
            cmd.Parameters.AddWithValue("@CurrentRole", currentRole ?? string.Empty);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            List<ChatParticipant> participants = new();
            while (r.Read())
            {
                participants.Add(new ChatParticipant
                {
                    UserId = r.GetInt32(0),
                    FullName = r.GetString(1),
                    Email = r.GetString(2),
                    Role = r.GetString(3),
                    LastMessage = r.GetString(4),
                    LastMessageAt = r.GetDateTime(5),
                    UnreadCount = Convert.ToInt32(r.GetInt64(6))
                });
            }
            return participants;
        }

        public List<ChatMessage> GetChatMessages(int currentUserId, int otherUserId, int afterId = 0)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using (NpgsqlCommand readCmd = new("UPDATE ChatMessages SET ReadAt = (now() AT TIME ZONE 'Asia/Manila') WHERE RecipientUserId = @CurrentUserId AND SenderUserId = @OtherUserId AND ReadAt IS NULL", conn))
            {
                readCmd.Parameters.AddWithValue("@CurrentUserId", currentUserId);
                readCmd.Parameters.AddWithValue("@OtherUserId", otherUserId);
                readCmd.ExecuteNonQuery();
            }

            List<ChatMessage> messages = new();
            const string sql = @"SELECT cm.MessageId, cm.SenderUserId, cm.RecipientUserId, u.FullName, cm.MessageText, cm.SentAt, cm.ReadAt,
                                        a.AttachmentId, a.FileName, a.ContentType, a.SizeBytes, u.Role
                                 FROM ChatMessages cm
                                 JOIN Users u ON u.UserId = cm.SenderUserId
                                 LEFT JOIN ChatAttachments a ON a.MessageId = cm.MessageId
                                 WHERE ((cm.SenderUserId = @CurrentUserId AND cm.RecipientUserId = @OtherUserId)
                                    OR (cm.SenderUserId = @OtherUserId AND cm.RecipientUserId = @CurrentUserId))
                                   AND cm.MessageId > @AfterId
                                 ORDER BY cm.SentAt, cm.MessageId";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@CurrentUserId", currentUserId);
            cmd.Parameters.AddWithValue("@OtherUserId", otherUserId);
            cmd.Parameters.AddWithValue("@AfterId", afterId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                messages.Add(new ChatMessage
                {
                    MessageId = r.GetInt32(0),
                    SenderUserId = r.GetInt32(1),
                    RecipientUserId = r.GetInt32(2),
                    SenderName = r.GetString(3),
                    MessageText = r.GetString(4),
                    SentAt = r.GetDateTime(5),
                    ReadAt = r.IsDBNull(6) ? null : r.GetDateTime(6),
                    AttachmentId = r.IsDBNull(7) ? null : r.GetInt32(7),
                    AttachmentName = r.IsDBNull(8) ? null : r.GetString(8),
                    AttachmentType = r.IsDBNull(9) ? null : r.GetString(9),
                    AttachmentSize = r.IsDBNull(10) ? null : Convert.ToInt32(r.GetInt32(10)),
                    SenderRole = r.GetString(11)
                });
            }
            return messages;
        }

        public ChatSendResult SendChatMessage(int senderUserId, int recipientUserId, string messageText,
            byte[]? attachmentData = null, string? attachmentName = null, string? attachmentType = null)
        {
            string cleanMessage = (messageText ?? string.Empty).Trim();
            bool hasAttachment = attachmentData != null && attachmentData.Length > 0;

            if (cleanMessage.Length > 1000)
                throw new ArgumentException("Message must contain at most 1000 characters.");
            if (!hasAttachment && cleanMessage.Length == 0)
                throw new ArgumentException("Write a message or attach a photo.");
            if (hasAttachment)
            {
                if (!IsAllowedChatImageType(attachmentType))
                    throw new ArgumentException("Only JPG, PNG, GIF, or WEBP images can be attached.");
                if (attachmentData!.Length > MaxChatAttachmentBytes)
                    throw new ArgumentException("Photos must be 10 MB or smaller.");
                attachmentName = string.IsNullOrWhiteSpace(attachmentName) ? "photo" : attachmentName!.Trim();
                if (attachmentName.Length > 200)
                    attachmentName = attachmentName.Substring(attachmentName.Length - 200);
            }

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            string senderRole = string.Empty;
            string senderName = string.Empty;
            string recipientRole = string.Empty;
            using (NpgsqlCommand cmd = new("SELECT Role, FullName FROM Users WHERE UserId = @UserId AND IsActive = TRUE", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@UserId", recipientUserId);
                using NpgsqlDataReader r = cmd.ExecuteReader();
                if (r.Read())
                {
                    recipientRole = r.GetString(0);
                }
            }
            using (NpgsqlCommand cmd = new("SELECT Role, FullName FROM Users WHERE UserId = @UserId AND IsActive = TRUE", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@UserId", senderUserId);
                using NpgsqlDataReader r = cmd.ExecuteReader();
                if (r.Read())
                {
                    senderRole = r.GetString(0);
                    senderName = r.GetString(1);
                }
            }

            bool senderIsSupport = senderRole == "Staff" || senderRole == "Admin";
            bool recipientIsSupport = recipientRole == "Staff" || recipientRole == "Admin";
            bool supportToCustomer =
                (senderIsSupport && recipientRole == "Customer") ||
                (senderRole == "Customer" && recipientIsSupport);

            // Customers and the courier handling their delivery can chat directly,
            // like a Lalamove rider/customer thread.
            bool courierCustomer =
                (senderRole == "Courier" && recipientRole == "Customer") ||
                (senderRole == "Customer" && recipientRole == "Courier");
            bool linkedDelivery = false;
            if (courierCustomer)
            {
                int courierId = senderRole == "Courier" ? senderUserId : recipientUserId;
                int customerId = senderRole == "Courier" ? recipientUserId : senderUserId;
                using NpgsqlCommand link = new(@"SELECT 1
                                                FROM Deliveries d
                                                JOIN RepairTickets t ON t.TicketId = d.TicketId
                                                WHERE d.CourierUserId = @CourierId
                                                  AND d.AcceptedAt IS NOT NULL
                                                  AND t.UserId = @CustomerId
                                                LIMIT 1", conn, transaction);
                link.Parameters.AddWithValue("@CourierId", courierId);
                link.Parameters.AddWithValue("@CustomerId", customerId);
                linkedDelivery = link.ExecuteScalar() != null;
            }

            if (string.IsNullOrEmpty(senderRole) || string.IsNullOrEmpty(recipientRole) || (!supportToCustomer && !linkedDelivery))
                throw new InvalidOperationException("Chat is available between customers and the support team, and with the Lokomove rider handling your delivery.");

            ChatSendResult result = new();
            using (NpgsqlCommand cmd = new(@"INSERT INTO ChatMessages (SenderUserId, RecipientUserId, MessageText)
                                         VALUES (@SenderUserId, @RecipientUserId, @MessageText)
                                         RETURNING MessageId", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@SenderUserId", senderUserId);
                cmd.Parameters.AddWithValue("@RecipientUserId", recipientUserId);
                cmd.Parameters.AddWithValue("@MessageText", cleanMessage);
                result.MessageId = Convert.ToInt32(cmd.ExecuteScalar());
            }

            if (hasAttachment)
            {
                using NpgsqlCommand cmd = new(@"INSERT INTO ChatAttachments (MessageId, FileName, ContentType, SizeBytes, Data)
                                             VALUES (@MessageId, @FileName, @ContentType, @SizeBytes, @Data)
                                             RETURNING AttachmentId", conn, transaction);
                cmd.Parameters.AddWithValue("@MessageId", result.MessageId);
                cmd.Parameters.AddWithValue("@FileName", attachmentName!);
                cmd.Parameters.AddWithValue("@ContentType", attachmentType!.ToLowerInvariant());
                cmd.Parameters.AddWithValue("@SizeBytes", attachmentData!.Length);
                cmd.Parameters.AddWithValue("@Data", attachmentData);
                result.AttachmentId = Convert.ToInt32(cmd.ExecuteScalar());
            }

            InsertNotification(conn, transaction, recipientUserId, "New chat message",
                hasAttachment && cleanMessage.Length == 0
                    ? $"You have a new photo from {senderName}."
                    : $"You have a new message from {senderName}.",
                "Chat", $"/Home/Chat?userId={senderUserId}");
            transaction.Commit();
            return result;
        }

        public ChatAttachmentFile? GetChatAttachment(int attachmentId, int userId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT a.FileName, a.ContentType, a.Data
                                 FROM ChatAttachments a
                                 JOIN ChatMessages cm ON cm.MessageId = a.MessageId
                                 WHERE a.AttachmentId = @AttachmentId
                                   AND (cm.SenderUserId = @UserId OR cm.RecipientUserId = @UserId)";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@AttachmentId", attachmentId);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new ChatAttachmentFile
            {
                FileName = r.GetString(0),
                ContentType = r.GetString(1),
                Data = (byte[])r[2]
            };
        }

        // ==================== AUTOMATED SUPPORT MESSAGES ====================
        // Resolves the support-side sender for automated messages: the preferred staff member
        // when provided (e.g. the staffer who updated the ticket), otherwise the primary Admin,
        // falling back to the first active Staff account.
        public int? GetSupportSenderUserId(int? preferredUserId = null)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            if (preferredUserId.HasValue)
            {
                using NpgsqlCommand preferred = new("SELECT UserId FROM Users WHERE UserId = @UserId AND IsActive = TRUE AND Role IN ('Staff', 'Admin')", conn);
                preferred.Parameters.AddWithValue("@UserId", preferredUserId.Value);
                object? hit = preferred.ExecuteScalar();
                if (hit != null && hit != DBNull.Value) return Convert.ToInt32(hit);
            }

            using NpgsqlCommand cmd = new(@"SELECT UserId FROM Users
                                           WHERE IsActive = TRUE AND Role IN ('Staff', 'Admin')
                                           ORDER BY CASE Role WHEN 'Admin' THEN 0 ELSE 1 END, UserId
                                           LIMIT 1", conn);
            object? result = cmd.ExecuteScalar();
            return result != null && result != DBNull.Value ? Convert.ToInt32(result) : null;
        }

        // Writes a support-to-customer chat message on behalf of the support team and notifies
        // the customer. Returns the sender UserId, or null when the message could not be sent
        // (no active customer, no support account, or empty text).
        public int? SendAutomatedChatMessage(int customerUserId, string messageText, int? preferredSenderId = null)
        {
            string clean = (messageText ?? string.Empty).Trim();
            if (clean.Length == 0) return null;
            if (clean.Length > 1000) clean = clean[..1000];

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            using (NpgsqlCommand checkCmd = new("SELECT COUNT(1) FROM Users WHERE UserId = @UserId AND IsActive = TRUE AND Role = 'Customer'", conn))
            {
                checkCmd.Parameters.AddWithValue("@UserId", customerUserId);
                if (Convert.ToInt32(checkCmd.ExecuteScalar()) == 0) return null;
            }

            int? senderId = GetSupportSenderUserId(preferredSenderId);
            if (!senderId.HasValue) return null;

            using NpgsqlTransaction transaction = conn.BeginTransaction();
            using (NpgsqlCommand cmd = new(@"INSERT INTO ChatMessages (SenderUserId, RecipientUserId, MessageText)
                                            VALUES (@SenderUserId, @RecipientUserId, @MessageText)", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@SenderUserId", senderId.Value);
                cmd.Parameters.AddWithValue("@RecipientUserId", customerUserId);
                cmd.Parameters.AddWithValue("@MessageText", clean);
                cmd.ExecuteNonQuery();
            }

            string snippet = clean.Length > 160 ? clean[..157] + "..." : clean;
            snippet = snippet.Replace("\r", " ").Replace("\n", " ");
            InsertNotification(conn, transaction, customerUserId, "New message from AMR Tech Hub", snippet,
                "Chat", $"/Home/Chat?userId={senderId.Value}");
            transaction.Commit();
            return senderId.Value;
        }
    }
}
