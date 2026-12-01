using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Npgsql;
using AMRTechHub.Models;
using AMRTechHub.Security;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        public List<UserAccount> GetDeletedUsers()
        {
            List<UserAccount> users = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            const string sql = @"SELECT UserId, LastName, FirstName, MiddleName, FullName, Email, Phone, Address, StaffPosition, Role,
                                        LastLoginAt, CreatedAt, DeletedAt, DeletedByStaffName
                                 FROM Users WHERE IsActive = FALSE ORDER BY DeletedAt DESC";
            using NpgsqlCommand cmd = new(sql, conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                users.Add(new UserAccount
                {
                    UserId = r.GetInt32(0),
                    LastName = r.GetString(1),
                    FirstName = r.GetString(2),
                    MiddleName = r.IsDBNull(3) ? null : r.GetString(3),
                    FullName = r.GetString(4),
                    Email = r.GetString(5),
                    Phone = r.IsDBNull(6) ? null : r.GetString(6),
                    Address = r.IsDBNull(7) ? null : r.GetString(7),
                    StaffPosition = r.IsDBNull(8) ? null : r.GetString(8),
                    Role = r.GetString(9),
                    LastLoginAt = r.IsDBNull(10) ? null : r.GetDateTime(10),
                    CreatedAt = r.GetDateTime(11),
                    IsActive = false,
                    DeletedAt = r.IsDBNull(12) ? null : r.GetDateTime(12),
                    DeletedByStaffName = r.IsDBNull(13) ? null : r.GetString(13)
                });
            }
            return users;
        }

        public static bool IsValidName(string? name)
        {
            return !string.IsNullOrWhiteSpace(name) && Regex.IsMatch(name.Trim(), @"^[\p{L}\s]+$");
        }

        // ==================== AUTHENTICATION & LOGIN STORAGE ====================
        public (bool Success, string Message) ResetUserPassword(string email, string? role, string newPassword)
        {
            EnsureDatabaseInitialized();
            string? cleanRole = string.IsNullOrWhiteSpace(role) ? null : NormalizeRole(role);
            string hashed = PasswordHashing.Hash(newPassword);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            int? userId = null;
            string userName = email.Trim();
            string actualRole = cleanRole ?? "Unknown";
            string findSql = "SELECT UserId, FullName, Role FROM Users WHERE LOWER(Email) = LOWER(@Email) AND IsActive = TRUE"
                + (cleanRole != null ? " AND Role = @Role" : "");
            using (NpgsqlCommand findCmd = new(findSql, conn))
            {
                findCmd.Parameters.AddWithValue("@Email", email.Trim());
                if (cleanRole != null) findCmd.Parameters.AddWithValue("@Role", cleanRole);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                if (r.Read())
                {
                    userId = r.GetInt32(0);
                    userName = r.GetString(1);
                    actualRole = r.GetString(2);
                }
            }

            if (!userId.HasValue)
            {
                InsertAuditLog(conn, null, email.Trim(), actualRole, "Password Reset Failed", "Account", email.Trim(),
                    $"Password reset attempted for non-existent account ({email.Trim()}).");
                return (false, $"No active account found with email '{email.Trim()}'.");
            }

            using (NpgsqlCommand updCmd = new("UPDATE Users SET PasswordHash = @PasswordHash WHERE UserId = @UserId", conn))
            {
                updCmd.Parameters.AddWithValue("@PasswordHash", hashed);
                updCmd.Parameters.AddWithValue("@UserId", userId.Value);
                updCmd.ExecuteNonQuery();
            }

            RecordLoginEvent(conn, userId.Value, email.Trim(), actualRole, "PasswordReset");
            InsertAuditLog(conn, userId.Value, userName, actualRole, "Password Reset", "Account", email.Trim(),
                $"Account password updated for {userName} ({email.Trim()}).");
            return (true, $"Password updated successfully for {email.Trim()}! Sign in with your new password.");
        }

        private void RecordLoginEvent(NpgsqlConnection conn, int? userId, string email, string role, string status, NpgsqlTransaction? transaction = null)
        {
            string logSql = @"INSERT INTO LoginHistory (UserId, AttemptedEmail, RoleSelected, LoginStatus)
                              VALUES (@UserId, @Email, @Role, @Status)";
            using NpgsqlCommand logCmd = new(logSql, conn, transaction);
            logCmd.Parameters.AddWithValue("@UserId", userId.HasValue ? userId.Value : DBNull.Value);
            logCmd.Parameters.AddWithValue("@Email", email.Trim());
            logCmd.Parameters.AddWithValue("@Role", role);
            logCmd.Parameters.AddWithValue("@Status", status);
            logCmd.ExecuteNonQuery();
        }

        public UserAccount? AuthenticateUser(string email, string password, string? role = null)
        {
            EnsureDatabaseInitialized();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string query = @"SELECT u.UserId, u.LastName, u.FirstName, u.MiddleName, u.FullName, u.Email, u.Phone, u.Address, u.StaffPosition, u.Role,
                                    u.LastLoginAt, u.LastRecoveredAt, u.CreatedAt,
                                    (SELECT s.LastPath FROM UserSavePoints s WHERE s.UserId = u.UserId LIMIT 1),
                                    u.PasswordHash
                             FROM Users u
                             WHERE LOWER(u.Email) = LOWER(@Email)
                               AND u.IsActive = TRUE"
                             + (role != null ? " AND u.Role = @Role" : "");

            UserAccount? matched = null;
            string? storedHash = null;
            using (NpgsqlCommand cmd = new(query, conn))
            {
                cmd.Parameters.AddWithValue("@Email", email.Trim());
                if (role != null) cmd.Parameters.AddWithValue("@Role", role);

                using NpgsqlDataReader reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    matched = new UserAccount
                    {
                        UserId = reader.GetInt32(0),
                        LastName = reader.GetString(1),
                        FirstName = reader.GetString(2),
                        MiddleName = reader.IsDBNull(3) ? null : reader.GetString(3),
                        FullName = reader.GetString(4),
                        Email = reader.GetString(5),
                        Phone = reader.IsDBNull(6) ? null : reader.GetString(6),
                        Address = reader.IsDBNull(7) ? null : reader.GetString(7),
                        StaffPosition = reader.IsDBNull(8) ? null : reader.GetString(8),
                        Role = reader.GetString(9),
                        LastLoginAt = reader.IsDBNull(10) ? null : reader.GetDateTime(10),
                        LastRecoveredAt = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
                        CreatedAt = reader.GetDateTime(12),
                        ResumePath = reader.IsDBNull(13) ? null : reader.GetString(13),
                        IsActive = true
                    };
                    storedHash = reader.IsDBNull(14) ? null : reader.GetString(14);
                    if (matched.LastRecoveredAt.HasValue &&
                        (!matched.LastLoginAt.HasValue || matched.LastRecoveredAt.Value > matched.LastLoginAt.Value))
                    {
                        matched.ResumePath = reader.IsDBNull(13) ? null : reader.GetString(13);
                    }
                    else
                    {
                        matched.ResumePath = null;
                    }
                }
            }

            // Verify in C# so legacy unsalted SHA-256 hashes can still sign in and are
            // transparently upgraded to PBKDF2 after a successful attempt.
            if (matched != null)
            {
                if (!PasswordHashing.Verify(storedHash, password, out bool needsRehash))
                {
                    matched = null;
                }
                else if (needsRehash)
                {
                    using NpgsqlCommand rehashCmd = new("UPDATE Users SET PasswordHash = @PasswordHash WHERE UserId = @Id", conn);
                    rehashCmd.Parameters.AddWithValue("@PasswordHash", PasswordHashing.Hash(password));
                    rehashCmd.Parameters.AddWithValue("@Id", matched.UserId);
                    rehashCmd.ExecuteNonQuery();
                }
            }

            if (matched != null)
            {
                using NpgsqlCommand upd = new(@"UPDATE Users
                                             SET LastLoginAt = (now() AT TIME ZONE 'Asia/Manila'),
                                                 LastRecoveredAt = CASE WHEN @ClearRecovery THEN NULL ELSE LastRecoveredAt END
                                             WHERE UserId = @Id", conn);
                upd.Parameters.AddWithValue("@Id", matched.UserId);
                upd.Parameters.AddWithValue("@ClearRecovery", !string.IsNullOrEmpty(matched.ResumePath));
                upd.ExecuteNonQuery();
                RecordLoginEvent(conn, matched.UserId, email, matched.Role, "Success");
                InsertAuditLog(conn, matched.UserId, matched.FullName, matched.Role, "User Sign-In", "Session", matched.Email,
                    $"{matched.Role} signed in successfully ({matched.Email}).");
            }
            else
            {
                string failedRole = role ?? "Unknown";
                RecordLoginEvent(conn, null, email, failedRole, "Failed");
                InsertAuditLog(conn, null, email.Trim(), failedRole, "Failed Sign-In", "Session", email.Trim(),
                    $"Failed sign-in attempt for {email.Trim()}.");
            }

            return matched;
        }

        public (bool Success, string Message, UserAccount? User) RegisterUser(
            string lastName, string firstName, string? middleName, string email, string phone, string? address, string? staffPosition, string password, string role)
        {
            EnsureDatabaseInitialized();
            role = NormalizeRole(role);
            string portalPath = DefaultPortalPath(role);

            if (string.IsNullOrWhiteSpace(lastName) || string.IsNullOrWhiteSpace(firstName))
            {
                return (false, "Last Name and First Name are required.", null);
            }
            if (!IsValidName(lastName) || !IsValidName(firstName) || (!string.IsNullOrWhiteSpace(middleName) && !IsValidName(middleName)))
            {
                return (false, "Name Exception: First, Middle, and Last Name may contain letters and spaces only. Numbers and symbols are not allowed.", null);
            }

            string cleanPhone = (phone ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(cleanPhone) || !Regex.IsMatch(cleanPhone, @"^\d{11}$"))
            {
                return (false, "Invalid Phone Number: must be exactly 11 numeric digits only (e.g., 09171234567). Letters, spaces, and symbols are not allowed.", null);
            }

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string checkQuery = "SELECT COUNT(1) FROM Users WHERE LOWER(Email) = LOWER(@Email)";
            using (NpgsqlCommand checkCmd = new(checkQuery, conn))
            {
                checkCmd.Parameters.AddWithValue("@Email", email.Trim());
                int exists = Convert.ToInt32(checkCmd.ExecuteScalar());
                if (exists > 0)
                {
                    return (false, "An account with this email already exists. Try signing in instead, or contact AMR Tech Hub if you need help with this account.", null);
                }
            }

            string cleanLast = lastName.Trim();
            string cleanFirst = firstName.Trim();
            string? cleanMiddle = string.IsNullOrWhiteSpace(middleName) ? null : middleName.Trim();
            string formattedFull = string.IsNullOrEmpty(cleanMiddle)
                ? $"{cleanFirst} {cleanLast}"
                : $"{cleanFirst} {cleanMiddle} {cleanLast}";

            string hashed = PasswordHashing.Hash(password);
            string insertQuery = @"INSERT INTO Users (LastName, FirstName, MiddleName, Email, Phone, Address, StaffPosition, PasswordHash, Role)
                                   VALUES (@LastName, @FirstName, @MiddleName, @Email, @Phone, @Address, @StaffPosition, @PasswordHash, @Role)
                                   RETURNING UserId";

            using NpgsqlCommand cmd = new(insertQuery, conn);
            cmd.Parameters.AddWithValue("@LastName", cleanLast);
            cmd.Parameters.AddWithValue("@FirstName", cleanFirst);
            cmd.Parameters.AddWithValue("@MiddleName", (object?)cleanMiddle ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            cmd.Parameters.AddWithValue("@Phone", cleanPhone);
            cmd.Parameters.AddWithValue("@Address", string.IsNullOrWhiteSpace(address) ? DBNull.Value : address.Trim());
            cmd.Parameters.AddWithValue("@StaffPosition", role != "Customer" && !string.IsNullOrWhiteSpace(staffPosition) ? staffPosition.Trim() : DBNull.Value);
            cmd.Parameters.AddWithValue("@PasswordHash", hashed);
            cmd.Parameters.AddWithValue("@Role", role);

            int newId = Convert.ToInt32(cmd.ExecuteScalar());
            RecordLoginEvent(conn, newId, email, role, "Registered");
            InsertAuditLog(conn, newId, formattedFull, role, "Account Registered", "Account", email.Trim(),
                $"Created new {role} account: {cleanLast}, {cleanFirst} {cleanMiddle ?? ""} ({email.Trim()}, Phone: {cleanPhone}).");
            InsertNotification(conn, null, newId, "Welcome to AMR Tech Hub",
                $"Your {role} account is ready. Book a repair or open the workspace to get started.",
                "Account", portalPath);
            using (NpgsqlCommand saveCmd = new(@"INSERT INTO UserSavePoints (UserId, LastPath, LastAction)
                                             VALUES (@UserId, @Path, 'Account created')", conn))
            {
                saveCmd.Parameters.AddWithValue("@UserId", newId);
                saveCmd.Parameters.AddWithValue("@Path", portalPath);
                saveCmd.ExecuteNonQuery();
            }
            if (role == "Customer")
                NotifyRole(conn, null, "Staff", "New customer registered", $"{formattedFull} ({email.Trim()}) created a customer account.", "Account", "/Home/StaffInbox?tab=accounts");

            return (true, "You've created an account!", new UserAccount
            {
                UserId = newId,
                LastName = cleanLast,
                FirstName = cleanFirst,
                MiddleName = cleanMiddle,
                FullName = formattedFull,
                Email = email.Trim(),
                Phone = cleanPhone,
                Address = address?.Trim(),
                StaffPosition = role == "Staff" ? staffPosition?.Trim() : null,
                Role = role
            });
        }

        public (bool Success, string Message) DeleteUserAccount(int targetUserId, int currentStaffId, string staffName, string actorRole = "Staff")
        {
            EnsureDatabaseInitialized();
            if (targetUserId == currentStaffId)
                return (false, "You cannot delete the account you are currently signed in with.");

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string targetName = string.Empty;
            string targetEmail = string.Empty;
            string targetRole = string.Empty;
            using (NpgsqlCommand findCmd = new("SELECT FullName, Email, Role FROM Users WHERE UserId = @UserId AND IsActive = TRUE", conn))
            {
                findCmd.Parameters.AddWithValue("@UserId", targetUserId);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                if (!r.Read()) return (false, "Account not found or already archived.");
                targetName = r.GetString(0);
                targetEmail = r.GetString(1);
                targetRole = r.GetString(2);
            }

            if (targetRole == "Admin")
            {
                if (actorRole != "Admin")
                    return (false, "Only an Administrator can delete an Admin account.");
                using NpgsqlCommand countAdminCmd = new("SELECT COUNT(1) FROM Users WHERE Role = 'Admin' AND IsActive = TRUE", conn);
                if (Convert.ToInt32(countAdminCmd.ExecuteScalar()) <= 1)
                    return (false, "Cannot delete the last remaining Admin account in AMRTechHubDB.");
            }

            if (targetRole == "Staff")
            {
                using NpgsqlCommand countStaffCmd = new("SELECT COUNT(1) FROM Users WHERE Role = 'Staff' AND IsActive = TRUE", conn);
                if (Convert.ToInt32(countStaffCmd.ExecuteScalar()) <= 1)
                    return (false, "Cannot delete the last remaining Staff account in AMRTechHubDB.");
            }

            using NpgsqlTransaction transaction = conn.BeginTransaction();
            using (NpgsqlCommand archiveCmd = new(@"UPDATE Users
                                                 SET IsActive = FALSE, DeletedAt = (now() AT TIME ZONE 'Asia/Manila'), DeletedByStaffId = @StaffId, DeletedByStaffName = @StaffName
                                                 WHERE UserId = @UserId AND IsActive = TRUE", conn, transaction))
            {
                archiveCmd.Parameters.AddWithValue("@StaffId", currentStaffId);
                archiveCmd.Parameters.AddWithValue("@StaffName", staffName);
                archiveCmd.Parameters.AddWithValue("@UserId", targetUserId);
                if (archiveCmd.ExecuteNonQuery() == 0) throw new InvalidOperationException("Account could not be archived. It may already be deleted.");
            }

            InsertAuditLog(conn, currentStaffId, staffName, actorRole, "Account Deleted", "Account", targetEmail,
                $"Staff {staffName} deleted (archived for recovery) {targetRole} account '{targetName}' ({targetEmail}, UserId #{targetUserId}). Tickets, payments, chat, and save point were preserved.", transaction);
            NotifyRole(conn, transaction, "Staff", "Account deleted — recovery available",
                $"Staff {staffName} deleted {targetRole} account '{targetName}' ({targetEmail}). Restore it from Recover Accounts.",
                "Account Deleted", "/Home/RecoverAccounts");
            InsertNotification(conn, transaction, targetUserId, "Your account was deactivated",
                "Your account was archived by AMR Tech Hub staff. Contact AMR Tech Hub to have it restored. Your tickets, payments, chat, and recent activity are safe.",
                "Account Deleted", "/Home/Login");
            transaction.Commit();

            return (true, $"Account '{targetName}' ({targetEmail}) was deleted and safely archived. Use Recover Accounts to restore it with all tickets, payments, and activity intact.");
        }

        public (bool Success, string Message, UserAccount? User) RecoverDeletedAccount(string email, string phone, string lastName, string role)
        {
            string cleanRole = NormalizeRole(role);
            string cleanPhone = (phone ?? string.Empty).Trim();
            string cleanLastName = (lastName ?? string.Empty).Trim();
            if (!Regex.IsMatch(cleanPhone, @"^\d{11}$") || !IsValidName(cleanLastName))
                return (false, "Enter the registered 11-digit phone number and a last name containing letters and spaces only.", null);

            UserAccount? archived = GetDeletedUsers().FirstOrDefault(u =>
                string.Equals(u.Email, email.Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(u.Phone, cleanPhone, StringComparison.Ordinal) &&
                string.Equals(u.LastName, cleanLastName, StringComparison.OrdinalIgnoreCase) &&
                u.Role == cleanRole);
            if (archived == null)
                return (false, "No deleted account matches those details. Check the role, registered email, 11-digit phone number, and last name.", null);

            return RestoreArchivedAccount(archived, null, "Self-Service Recovery", "System");
        }

        public (bool Success, string Message) RecoverUserAccount(int targetUserId, int currentStaffId, string staffName, string actorRole = "Staff")
        {
            UserAccount? archived = GetDeletedUsers().FirstOrDefault(u => u.UserId == targetUserId);
            if (archived == null) return (false, "Account not found in the deleted accounts archive.");
            var result = RestoreArchivedAccount(archived, currentStaffId, staffName, actorRole);
            return (result.Success, result.Message);
        }

        private (bool Success, string Message, UserAccount? User) RestoreArchivedAccount(UserAccount archived, int? actorId, string actorName, string actorRole)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction transaction = conn.BeginTransaction();

            using (NpgsqlCommand restoreCmd = new(@"UPDATE Users
                                                 SET IsActive = TRUE, DeletedAt = NULL, DeletedByStaffId = NULL, DeletedByStaffName = NULL,
                                                     LastRecoveredAt = (now() AT TIME ZONE 'Asia/Manila')
                                                 WHERE UserId = @UserId AND IsActive = FALSE", conn, transaction))
            {
                restoreCmd.Parameters.AddWithValue("@UserId", archived.UserId);
                if (restoreCmd.ExecuteNonQuery() == 0)
                    return (false, "Account is no longer available for recovery.", null);
            }

            string? resumePath = null;
            using (NpgsqlCommand saveCmd = new("SELECT LastPath FROM UserSavePoints WHERE UserId = @UserId LIMIT 1", conn, transaction))
            {
                saveCmd.Parameters.AddWithValue("@UserId", archived.UserId);
                object? result = saveCmd.ExecuteScalar();
                if (result != null && result != DBNull.Value) resumePath = result.ToString();
            }

            RecordLoginEvent(conn, archived.UserId, archived.Email, archived.Role, "AccountRecovered", transaction);
            InsertAuditLog(conn, actorId ?? archived.UserId, actorName, actorRole, "Account Recovered", "Account", archived.Email,
                $"Recovered {archived.Role} account '{archived.FullName}' ({archived.Email}). Original UserId, tickets, payments, chat, and recent-activity save point were restored.", transaction);
            InsertNotification(conn, transaction, archived.UserId, "Account recovered successfully",
                string.IsNullOrEmpty(resumePath)
                    ? "Your account and saved records have been restored."
                    : "Your account and saved records have been restored. You have been returned to your last saved activity.",
                "Account", resumePath);
            if (archived.Role == "Customer")
                NotifyRole(conn, transaction, "Staff", "Deleted account recovered",
                    $"Customer '{archived.FullName}' ({archived.Email}) was restored with tickets, payments, chat, and activity intact.",
                    "Account", "/Home/StaffInbox?tab=accounts");

            transaction.Commit();
            archived.IsActive = true;
            archived.DeletedAt = null;
            archived.DeletedByStaffName = null;
            archived.LastRecoveredAt = DateTime.Now;
            archived.ResumePath = resumePath;
            return (true, $"Account '{archived.FullName}' recovered successfully. All saved records and the last activity save point were restored.", archived);
        }

        public List<UserAccount> GetAllUsers()
        {
            List<UserAccount> users = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = @"SELECT UserId, LastName, FirstName, MiddleName, FullName, Email, Phone, Address, StaffPosition, Role, LastLoginAt, CreatedAt
                           FROM Users WHERE IsActive = TRUE ORDER BY Role DESC, CreatedAt DESC";
            using NpgsqlCommand cmd = new(sql, conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                users.Add(new UserAccount
                {
                    UserId = r.GetInt32(0),
                    LastName = r.GetString(1),
                    FirstName = r.GetString(2),
                    MiddleName = r.IsDBNull(3) ? null : r.GetString(3),
                    FullName = r.GetString(4),
                    Email = r.GetString(5),
                    Phone = r.IsDBNull(6) ? null : r.GetString(6),
                    Address = r.IsDBNull(7) ? null : r.GetString(7),
                    StaffPosition = r.IsDBNull(8) ? null : r.GetString(8),
                    Role = r.GetString(9),
                    LastLoginAt = r.IsDBNull(10) ? null : r.GetDateTime(10),
                    CreatedAt = r.GetDateTime(11)
                });
            }
            return users;
        }

        public List<LoginLogEntry> GetRecentLoginHistory(int top = 25)
        {
            List<LoginLogEntry> logs = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = $"SELECT LogId, UserId, AttemptedEmail, RoleSelected, LoginStatus, LoginTime FROM LoginHistory ORDER BY LoginTime DESC LIMIT {top}";
            using NpgsqlCommand cmd = new(sql, conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                logs.Add(new LoginLogEntry
                {
                    LogId = r.GetInt32(0),
                    UserId = r.IsDBNull(1) ? null : r.GetInt32(1),
                    AttemptedEmail = r.GetString(2),
                    RoleSelected = r.GetString(3),
                    LoginStatus = r.GetString(4),
                    LoginTime = r.GetDateTime(5)
                });
            }
            return logs;
        }
    }
}
