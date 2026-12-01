using System;
using System.Collections.Generic;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        public List<ChatParticipant> GetChatParticipants(int currentUserId, string currentRole)
        {
            List<ChatParticipant> participants = new();
            string otherRole = currentRole == "Staff" ? "Customer" : "Staff";
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT u.UserId, u.FullName, u.Email,
                                        COALESCE((SELECT cm.MessageText FROM ChatMessages cm
                                                WHERE (cm.SenderUserId = u.UserId AND cm.RecipientUserId = @CurrentUserId)
                                                   OR (cm.SenderUserId = @CurrentUserId AND cm.RecipientUserId = u.UserId)
                                                ORDER BY cm.SentAt DESC, cm.MessageId DESC LIMIT 1), 'No messages yet'),
                                        COALESCE((SELECT MAX(cm.SentAt) FROM ChatMessages cm
                                                WHERE (cm.SenderUserId = u.UserId AND cm.RecipientUserId = @CurrentUserId)
                                                   OR (cm.SenderUserId = @CurrentUserId AND cm.RecipientUserId = u.UserId)), u.CreatedAt),
                                        (SELECT COUNT(1) FROM ChatMessages cm
                                         WHERE cm.SenderUserId = u.UserId AND cm.RecipientUserId = @CurrentUserId AND cm.ReadAt IS NULL)
                                 FROM Users u
                                 WHERE u.Role = @OtherRole AND u.IsActive = TRUE
                                 ORDER BY 6 DESC, 5 DESC, 2";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@CurrentUserId", currentUserId);
            cmd.Parameters.AddWithValue("@OtherRole", otherRole);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                participants.Add(new ChatParticipant
                {
                    UserId = r.GetInt32(0),
                    FullName = r.GetString(1),
                    Email = r.GetString(2),
                    LastMessage = r.GetString(3),
                    LastMessageAt = r.GetDateTime(4),
                    UnreadCount = Convert.ToInt32(r.GetInt64(5))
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
            const string sql = @"SELECT cm.MessageId, cm.SenderUserId, cm.RecipientUserId, u.FullName, cm.MessageText, cm.SentAt, cm.ReadAt
                                 FROM ChatMessages cm
                                 JOIN Users u ON u.UserId = cm.SenderUserId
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
                    ReadAt = r.IsDBNull(6) ? null : r.GetDateTime(6)
                });
            }
            return messages;
        }

        public int SendChatMessage(int senderUserId, int recipientUserId, string messageText)
        {
            string cleanMessage = (messageText ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanMessage) || cleanMessage.Length > 1000)
                throw new ArgumentException("Message must contain 1 to 1000 characters.");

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

            if (string.IsNullOrEmpty(senderRole) || string.IsNullOrEmpty(recipientRole) || senderRole == recipientRole)
                throw new InvalidOperationException("Chat is available only between an active customer and an active staff member.");

            int messageId;
            using (NpgsqlCommand cmd = new(@"INSERT INTO ChatMessages (SenderUserId, RecipientUserId, MessageText)
                                         VALUES (@SenderUserId, @RecipientUserId, @MessageText)
                                         RETURNING MessageId", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@SenderUserId", senderUserId);
                cmd.Parameters.AddWithValue("@RecipientUserId", recipientUserId);
                cmd.Parameters.AddWithValue("@MessageText", cleanMessage);
                messageId = Convert.ToInt32(cmd.ExecuteScalar());
            }

            InsertNotification(conn, transaction, recipientUserId, "New chat message",
                $"You have a new message from {senderName}.", "Chat", $"/Home/Chat?userId={senderUserId}");
            transaction.Commit();
            return messageId;
        }
    }
}
