using System;
using Npgsql;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        public (bool Success, string Message) AdminSetUserRole(int targetUserId, string newRole, int actorUserId, string actorName)
        {
            EnsureDatabaseInitialized();
            string cleanRole = NormalizeRole(newRole);

            if (targetUserId == actorUserId && cleanRole != "Admin")
                return (false, "You cannot remove your own Administrator access.");

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string fullName = string.Empty;
            string email = string.Empty;
            string currentRole = string.Empty;
            bool isActive = true;
            using (NpgsqlCommand findCmd = new("SELECT FullName, Email, Role, IsActive FROM Users WHERE UserId = @UserId", conn))
            {
                findCmd.Parameters.AddWithValue("@UserId", targetUserId);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                if (!r.Read()) return (false, "Account not found.");
                fullName = r.GetString(0);
                email = r.GetString(1);
                currentRole = r.GetString(2);
                isActive = r.GetBoolean(3);
            }

            if (!isActive)
                return (false, "That account is archived. Restore it before changing its role.");
            if (currentRole == cleanRole)
                return (true, $"{fullName} is already a {cleanRole}.");

            if (currentRole == "Admin" && cleanRole != "Admin")
            {
                using NpgsqlCommand countCmd = new("SELECT COUNT(1) FROM Users WHERE Role = 'Admin' AND IsActive = TRUE", conn);
                if (Convert.ToInt32(countCmd.ExecuteScalar()) <= 1)
                    return (false, "Cannot change the role of the last remaining Admin account.");
            }

            using (NpgsqlCommand updateCmd = new("UPDATE Users SET Role = @Role WHERE UserId = @UserId", conn))
            {
                updateCmd.Parameters.AddWithValue("@Role", cleanRole);
                updateCmd.Parameters.AddWithValue("@UserId", targetUserId);
                updateCmd.ExecuteNonQuery();
            }

            InsertAuditLog(conn, actorUserId, actorName, "Admin", "Role Changed", "Account", email,
                $"Changed {fullName} ({email}) from {currentRole} to {cleanRole}.");
            InsertNotification(conn, null, targetUserId, "Your account role was updated",
                $"An Administrator changed your role from {currentRole} to {cleanRole}. Sign in again to use the new workspace.",
                "Account", DefaultPortalPath(cleanRole));

            return (true, $"{fullName} is now a {cleanRole}.");
        }

        public (bool Success, string Message) AdminResetUserPassword(int targetUserId, string newPassword, int actorUserId, string actorName)
        {
            EnsureDatabaseInitialized();
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
                return (false, "The new password must be at least 6 characters long.");

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string fullName = string.Empty;
            string email = string.Empty;
            using (NpgsqlCommand findCmd = new("SELECT FullName, Email FROM Users WHERE UserId = @UserId AND IsActive = TRUE", conn))
            {
                findCmd.Parameters.AddWithValue("@UserId", targetUserId);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                if (!r.Read()) return (false, "Active account not found.");
                fullName = r.GetString(0);
                email = r.GetString(1);
            }

            using (NpgsqlCommand updateCmd = new("UPDATE Users SET PasswordHash = @PasswordHash WHERE UserId = @UserId", conn))
            {
                updateCmd.Parameters.AddWithValue("@PasswordHash", Security.PasswordHashing.Hash(newPassword));
                updateCmd.Parameters.AddWithValue("@UserId", targetUserId);
                updateCmd.ExecuteNonQuery();
            }

            InsertAuditLog(conn, actorUserId, actorName, "Admin", "Password Reset", "Account", email,
                $"Administrator reset the password for {fullName} ({email}).");
            InsertNotification(conn, null, targetUserId, "Your password was reset",
                "An Administrator reset your password. Sign in with the new password and change it after your next login.",
                "Account", null);

            return (true, $"Password reset for {fullName} ({email}). Share the new password with them securely.");
        }
    }
}
