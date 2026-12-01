using System;
using System.Collections.Generic;
using System.Linq;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        // ==================== NOTIFICATIONS, SAVE POINTS & CHAT ====================
        private static void InsertNotification(NpgsqlConnection conn, NpgsqlTransaction? transaction, int userId, string title, string message, string category, string? linkUrl)
        {
            const string sql = @"INSERT INTO Notifications (UserId, Title, Message, Category, LinkUrl)
                                 VALUES (@UserId, @Title, @Message, @Category, @LinkUrl)";
            using NpgsqlCommand cmd = new(sql, conn, transaction);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.Parameters.AddWithValue("@Title", title[..Math.Min(title.Length, 150)]);
            cmd.Parameters.AddWithValue("@Message", message[..Math.Min(message.Length, 500)]);
            cmd.Parameters.AddWithValue("@Category", category[..Math.Min(category.Length, 40)]);
            cmd.Parameters.AddWithValue("@LinkUrl", string.IsNullOrWhiteSpace(linkUrl) ? DBNull.Value : linkUrl[..Math.Min(linkUrl.Length, 300)]);
            cmd.ExecuteNonQuery();
        }

        public void AddNotification(int userId, string title, string message, string category = "System", string? linkUrl = null)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            InsertNotification(conn, null, userId, title, message, category, linkUrl);
        }

        private static void NotifyRole(NpgsqlConnection conn, NpgsqlTransaction? transaction, string role, string title, string message, string category, string? linkUrl)
        {
            List<int> userIds = new();
            using (NpgsqlCommand cmd = new("SELECT UserId FROM Users WHERE Role = @Role AND IsActive = TRUE", conn, transaction))
            {
                cmd.Parameters.AddWithValue("@Role", role);
                using NpgsqlDataReader reader = cmd.ExecuteReader();
                while (reader.Read()) userIds.Add(reader.GetInt32(0));
            }
            foreach (int userId in userIds)
                InsertNotification(conn, transaction, userId, title, message, category, linkUrl);
        }

        public List<AppNotification> GetNotifications(int userId, int top = 50)
        {
            List<AppNotification> notifications = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            string sql = $@"SELECT NotificationId, UserId, Title, Message, Category, LinkUrl, IsRead, CreatedAt
                             FROM Notifications WHERE UserId = @UserId ORDER BY CreatedAt DESC, NotificationId DESC LIMIT {top}";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                notifications.Add(new AppNotification
                {
                    NotificationId = r.GetInt32(0),
                    UserId = r.GetInt32(1),
                    Title = r.GetString(2),
                    Message = r.GetString(3),
                    Category = r.GetString(4),
                    LinkUrl = r.IsDBNull(5) ? null : r.GetString(5),
                    IsRead = r.GetBoolean(6),
                    CreatedAt = r.GetDateTime(7)
                });
            }
            return notifications;
        }

        public (List<AppNotification> Items, int Total) GetNotificationsPage(int userId, int page = 1, int pageSize = 20)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 5, 100);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            int total;
            using (NpgsqlCommand countCmd = new("SELECT COUNT(1) FROM Notifications WHERE UserId = @UserId", conn))
            {
                countCmd.Parameters.AddWithValue("@UserId", userId);
                total = Convert.ToInt32(countCmd.ExecuteScalar());
            }
            if (total == 0) return (new List<AppNotification>(), 0);

            List<AppNotification> notifications = new();
            const string sql = @"SELECT NotificationId, UserId, Title, Message, Category, LinkUrl, IsRead, CreatedAt
                                 FROM Notifications WHERE UserId = @UserId
                                 ORDER BY CreatedAt DESC, NotificationId DESC
                                 LIMIT @PageSize OFFSET @Offset";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.Parameters.AddWithValue("@Offset", (page - 1) * pageSize);
            cmd.Parameters.AddWithValue("@PageSize", pageSize);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                notifications.Add(new AppNotification
                {
                    NotificationId = r.GetInt32(0),
                    UserId = r.GetInt32(1),
                    Title = r.GetString(2),
                    Message = r.GetString(3),
                    Category = r.GetString(4),
                    LinkUrl = r.IsDBNull(5) ? null : r.GetString(5),
                    IsRead = r.GetBoolean(6),
                    CreatedAt = r.GetDateTime(7)
                });
            }
            return (notifications, total);
        }

        public bool IsUserActive(int userId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new("SELECT IsActive FROM Users WHERE UserId = @UserId", conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            object? result = cmd.ExecuteScalar();
            return result != null && result != DBNull.Value && Convert.ToBoolean(result);
        }

        public (int Notifications, int Chats) GetUnreadCounts(int userId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT
                (SELECT COUNT(1) FROM Notifications WHERE UserId = @UserId AND IsRead = FALSE),
                (SELECT COUNT(1) FROM ChatMessages cm
                 JOIN Users sender ON sender.UserId = cm.SenderUserId
                 WHERE cm.RecipientUserId = @UserId AND cm.ReadAt IS NULL AND sender.IsActive = TRUE)";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            return r.Read() ? ((int)r.GetInt64(0), (int)r.GetInt64(1)) : (0, 0);
        }

        public void MarkNotificationRead(int userId, int notificationId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new("UPDATE Notifications SET IsRead = TRUE WHERE NotificationId = @NotificationId AND UserId = @UserId", conn);
            cmd.Parameters.AddWithValue("@NotificationId", notificationId);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.ExecuteNonQuery();
        }

        public void MarkAllNotificationsRead(int userId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new("UPDATE Notifications SET IsRead = TRUE WHERE UserId = @UserId AND IsRead = FALSE", conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.ExecuteNonQuery();
        }

        public UserSavePoint? GetUserSavePoint(int userId)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlCommand cmd = new("SELECT UserId, LastPath, LastTicketCode, LastAction, UpdatedAt FROM UserSavePoints WHERE UserId = @UserId", conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new UserSavePoint
            {
                UserId = r.GetInt32(0),
                LastPath = r.GetString(1),
                LastTicketCode = r.IsDBNull(2) ? null : r.GetString(2),
                LastAction = r.GetString(3),
                UpdatedAt = r.GetDateTime(4)
            };
        }

        public void SaveUserSavePoint(int userId, string path, string? ticketCode, string action)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/') || path.StartsWith("//")) return;
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            string cleanPath = path[..Math.Min(path.Length, 500)];
            using NpgsqlCommand cmd = new(@"INSERT INTO UserSavePoints (UserId, LastPath, LastTicketCode, LastAction, UpdatedAt)
                                         VALUES (@UserId, @Path, @TicketCode, @Action, (now() AT TIME ZONE 'Asia/Manila'))
                                         ON CONFLICT (UserId) DO UPDATE SET
                                             LastPath = EXCLUDED.LastPath,
                                             LastTicketCode = EXCLUDED.LastTicketCode,
                                             LastAction = EXCLUDED.LastAction,
                                             UpdatedAt = EXCLUDED.UpdatedAt", conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            cmd.Parameters.AddWithValue("@Path", cleanPath);
            cmd.Parameters.AddWithValue("@TicketCode", string.IsNullOrWhiteSpace(ticketCode) ? DBNull.Value : ticketCode.Trim());
            cmd.Parameters.AddWithValue("@Action", action[..Math.Min(action.Length, 80)]);
            cmd.ExecuteNonQuery();
        }

        public List<AuditLogEntry> GetUserActivity(int userId, int top = 30)
        {
            List<AuditLogEntry> logs = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            string sql = $@"SELECT AuditId, ActorUserId, ActorName, ActorRole, ActionType, TargetEntity, TargetReference, Details, CreatedAt
                             FROM AuditLogs WHERE ActorUserId = @UserId ORDER BY CreatedAt DESC, AuditId DESC LIMIT {top}";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@UserId", userId);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                logs.Add(new AuditLogEntry
                {
                    AuditId = r.GetInt32(0),
                    ActorUserId = r.IsDBNull(1) ? null : r.GetInt32(1),
                    ActorName = r.GetString(2),
                    ActorRole = r.GetString(3),
                    ActionType = r.GetString(4),
                    TargetEntity = r.GetString(5),
                    TargetReference = r.IsDBNull(6) ? null : r.GetString(6),
                    Details = r.GetString(7),
                    CreatedAt = r.GetDateTime(8)
                });
            }
            return logs;
        }
    }
}
