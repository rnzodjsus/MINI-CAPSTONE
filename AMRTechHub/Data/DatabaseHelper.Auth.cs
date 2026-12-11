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
        // Names are letters and single spaces only, in Title Case: every word
        // starts with an uppercase letter followed by lowercase letters. Digits,
        // dots, and marks are rejected so stored names stay readable and uniform.
        public static bool IsValidName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string value = name.Trim();
            return value.Length <= 80 && Regex.IsMatch(value, @"^(?:\p{Lu}\p{Ll}+)(?:\s\p{Lu}\p{Ll}+)*$");
        }

        public const string NameRule = "use letters only — each word starts with a capital letter and the rest is lowercase (e.g., Juan Dela Cruz). Numbers, dots, and marks are not allowed.";
        public const string NameException = "Name Exception: " + NameRule;

        // Contact rules shared by every signup, intake, and booking form so phone
        // and email input is rejected consistently and PH numbers are stored in
        // the 11-digit local form (09XXXXXXXXX) that Users.Phone expects.
        public const string PhoneException = "Phone Exception: enter a valid PH mobile number (09XXXXXXXXX, +63 9XXXXXXXXX, or 9XXXXXXXXX).";
        public const string EmailException = "Email Exception: enter a valid email address (e.g., you@example.com). Gmail dots (juan.dela@gmail.com) and +tags (juan+amr@gmail.com) are accepted.";
        public const string ContactException = "Contact Exception: enter a valid email address or PH mobile number (09XXXXXXXXX or +63 9XXXXXXXXX).";

        // Common Gmail misspellings that pass a generic email regex but almost
        // always mean the sender typed the domain wrong.
        private static readonly string[] GmailTypoDomains =
        {
            "gmial.com", "gmal.com", "gmai.com", "gmaill.com", "gnail.com",
            "gmail.con", "gmail.co", "gmail.cm", "gmail.om", "gmailcom"
        };

        private static bool IsGmailTypoDomain(string value)
        {
            int at = value.LastIndexOf('@');
            if (at < 0 || at == value.Length - 1) return false;
            string domain = value[(at + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
            return Array.IndexOf(GmailTypoDomains, domain) >= 0;
        }

        public static string EmailExceptionFor(string? email)
        {
            string value = (email ?? string.Empty).Trim();
            if (IsGmailTypoDomain(value))
            {
                string domain = value[(value.LastIndexOf('@') + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
                return $"Email Exception: '{domain}' looks like a misspelled Gmail address. Use @gmail.com — Gmail dots and +tags are accepted.";
            }
            return EmailException;
        }

        private static readonly Regex EmailPattern = new(
            @"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?)+$",
            RegexOptions.Compiled);

        public static bool IsValidEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            string value = email.Trim();
            return value.Length <= 150 && EmailPattern.IsMatch(value) && !IsGmailTypoDomain(value);
        }

        // Accepts 09XXXXXXXXX, 9XXXXXXXXX, +63 9XXXXXXXXX, 63 9XXXXXXXXX, and
        // +63 09XXXXXXXXX (separators allowed) and returns the 11-digit local form.
        public static bool TryNormalizePhone(string? phone, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(phone)) return false;
            string raw = phone.Trim();
            if (raw.Length > 24) return false;
            string digits = new(raw.Where(char.IsDigit).ToArray());
            if (digits.StartsWith("0063")) digits = digits[2..];
            if (digits.StartsWith("63") && digits.Length == 12) digits = digits[2..];
            else if (digits.StartsWith("630") && digits.Length == 13) digits = digits[2..];
            if (digits.Length == 10 && digits[0] == '9') digits = "0" + digits;
            if (digits.Length == 11 && digits.StartsWith("09"))
            {
                normalized = digits;
                return true;
            }
            return false;
        }

        // Ticket contact fields accept either an email address or a PH mobile number.
        public static bool TryNormalizeContact(string? contact, out string normalized, out bool isEmail)
        {
            normalized = string.Empty;
            isEmail = false;
            if (string.IsNullOrWhiteSpace(contact)) return false;
            string value = contact.Trim();
            if (value.Contains('@'))
            {
                if (!IsValidEmail(value)) return false;
                normalized = value;
                isEmail = true;
                return true;
            }
            return TryNormalizePhone(value, out normalized);
        }

        // One shared password policy so every action that sets a password
        // (signup, forgot-password, admin reset, team provisioning) reports
        // the same Password Exception instead of silently accepting weak input.
        public static string? ValidatePasswordStrength(string? password)
        {
            if (string.IsNullOrWhiteSpace(password))
                return "Password Exception: enter a password.";
            if (password.Any(char.IsWhiteSpace))
                return "Password Exception: spaces are not allowed in the password.";
            if (password.Length < 8)
                return "Password Exception: the password must be at least 8 characters long.";
            if (password.Length > 72)
                return "Password Exception: the password must be 72 characters or fewer.";
            if (!password.Any(char.IsUpper))
                return "Password Exception: include at least one uppercase letter (A–Z).";
            if (!password.Any(char.IsLower))
                return "Password Exception: include at least one lowercase letter (a–z).";
            if (!password.Any(char.IsDigit))
                return "Password Exception: include at least one number (0–9).";
            if (!password.Any(c => !char.IsLetterOrDigit(c)))
                return "Password Exception: include at least one symbol (e.g., ! @ # $).";
            return null;
        }

        // ==================== AUTHENTICATION & LOGIN STORAGE ====================
        public (bool Success, string Message) ResetUserPassword(string email, string? role, string newPassword)
        {
            EnsureDatabaseInitialized();
            string? passwordError = ValidatePasswordStrength(newPassword);
            if (passwordError != null) return (false, passwordError);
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

        // Google/Apple sign-in is Customer-only: an existing Staff or Admin email is
        // refused, and unknown emails are provisioned as a Customer automatically.
        public (bool Success, string Message, UserAccount? User) SignInWithSocialProvider(
            string provider, string email, string? firstName, string? lastName, bool? emailVerified)
        {
            EnsureDatabaseInitialized();
            string cleanEmail = (email ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanEmail))
                return (false, $"Your {provider} account did not share an email address.", null);
            if (emailVerified == false)
                return (false, $"Your {provider} email address is not verified yet.", null);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string findSql = @"SELECT u.UserId, u.LastName, u.FirstName, u.MiddleName, u.FullName, u.Email, u.Phone,
                                      u.Address, u.StaffPosition, u.Role, u.LastLoginAt, u.LastRecoveredAt, u.CreatedAt, u.IsActive
                               FROM Users u
                               WHERE LOWER(u.Email) = LOWER(@Email)";
            UserAccount? existing = null;
            bool isActive = true;
            using (NpgsqlCommand findCmd = new(findSql, conn))
            {
                findCmd.Parameters.AddWithValue("@Email", cleanEmail);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                if (r.Read())
                {
                    existing = new UserAccount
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
                        LastRecoveredAt = r.IsDBNull(11) ? null : r.GetDateTime(11),
                        CreatedAt = r.GetDateTime(12)
                    };
                    isActive = r.GetBoolean(13);
                }
            }

            if (existing != null)
            {
                if (!isActive)
                    return (false, "This email belongs to a deactivated account. Please contact AMR Tech Hub staff for help.", null);
                if (!string.Equals(existing.Role, "Customer", StringComparison.OrdinalIgnoreCase))
                    return (false, $"{provider} sign-in is for customers only. This email belongs to a {existing.Role} account, so please sign in with your email and password.", null);

                using (NpgsqlCommand upd = new("UPDATE Users SET LastLoginAt = (now() AT TIME ZONE 'Asia/Manila') WHERE UserId = @Id", conn))
                {
                    upd.Parameters.AddWithValue("@Id", existing.UserId);
                    upd.ExecuteNonQuery();
                }
                RecordLoginEvent(conn, existing.UserId, cleanEmail, existing.Role, "Social-" + provider);
                InsertAuditLog(conn, existing.UserId, existing.FullName, existing.Role, "User Sign-In", "Session", cleanEmail,
                    $"Customer signed in with {provider} ({cleanEmail}).");
                existing.IsActive = true;
                existing.ResumePath = null;
                return (true, "Signed in.", existing);
            }

            string cleanFirst = SanitizeSocialName(firstName, "Customer");
            string cleanLast = SanitizeSocialName(lastName, provider is "Apple" ? "Apple" : "Google");
            string fullName = $"{cleanFirst} {cleanLast}";
            const string placeholderPhone = "00000000000";
            string hashed = PasswordHashing.Hash("Ext-" + Guid.NewGuid().ToString("N") + "!Aa1");
            int newId;

            string insertQuery = @"INSERT INTO Users (LastName, FirstName, MiddleName, Email, Phone, Address, StaffPosition, PasswordHash, Role)
                                   VALUES (@LastName, @FirstName, NULL, @Email, @Phone, NULL, NULL, @PasswordHash, 'Customer')
                                   RETURNING UserId";
            try
            {
                using NpgsqlCommand cmd = new(insertQuery, conn);
                cmd.Parameters.AddWithValue("@LastName", cleanLast);
                cmd.Parameters.AddWithValue("@FirstName", cleanFirst);
                cmd.Parameters.AddWithValue("@Email", cleanEmail);
                cmd.Parameters.AddWithValue("@Phone", placeholderPhone);
                cmd.Parameters.AddWithValue("@PasswordHash", hashed);
                newId = Convert.ToInt32(cmd.ExecuteScalar());
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                return (false, "An account with this email already exists. Please try signing in again.", null);
            }

            RecordLoginEvent(conn, newId, cleanEmail, "Customer", "Social-Registered");
            InsertAuditLog(conn, newId, fullName, "Customer", "Account Registered", "Account", cleanEmail,
                $"Customer account created automatically via {provider} sign-in ({cleanEmail}).");
            string portalPath = DefaultPortalPath("Customer");
            InsertNotification(conn, null, newId, "Welcome to AMR Tech Hub",
                $"Your customer account was created with {provider}. Add your mobile number in your profile so staff can reach you about repairs.",
                "Account", portalPath);
            using (NpgsqlCommand saveCmd = new(@"INSERT INTO UserSavePoints (UserId, LastPath, LastAction)
                                             VALUES (@UserId, @Path, 'Account created')", conn))
            {
                saveCmd.Parameters.AddWithValue("@UserId", newId);
                saveCmd.Parameters.AddWithValue("@Path", portalPath);
                saveCmd.ExecuteNonQuery();
            }
            NotifyRole(conn, null, "Staff", "New customer registered",
                $"{fullName} ({cleanEmail}) created a customer account via {provider} sign-in.", "Account", "/Home/StaffInbox?tab=accounts");

            return (true, "Account created.", new UserAccount
            {
                UserId = newId,
                LastName = cleanLast,
                FirstName = cleanFirst,
                FullName = fullName,
                Email = cleanEmail,
                Phone = placeholderPhone,
                Role = "Customer",
                IsActive = true
            });
        }

        private static string SanitizeSocialName(string? value, string fallback)
        {
            string name = (value ?? string.Empty).Trim();
            if (name.Length == 0) name = fallback;
            return name.Length > 60 ? name[..60] : name;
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
                return (false, NameException, null);
            }

            string cleanEmail = (email ?? string.Empty).Trim();
            if (!IsValidEmail(cleanEmail))
            {
                return (false, EmailExceptionFor(cleanEmail), null);
            }

            if (!TryNormalizePhone(phone, out string cleanPhone))
            {
                return (false, PhoneException, null);
            }

            string? passwordError = ValidatePasswordStrength(password);
            if (passwordError != null) return (false, passwordError, null);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string checkQuery = "SELECT COUNT(1) FROM Users WHERE LOWER(Email) = LOWER(@Email)";
            using (NpgsqlCommand checkCmd = new(checkQuery, conn))
            {
                checkCmd.Parameters.AddWithValue("@Email", cleanEmail);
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
            cmd.Parameters.AddWithValue("@Email", cleanEmail);
            cmd.Parameters.AddWithValue("@Phone", cleanPhone);
            cmd.Parameters.AddWithValue("@Address", string.IsNullOrWhiteSpace(address) ? DBNull.Value : address.Trim());
            cmd.Parameters.AddWithValue("@StaffPosition", role != "Customer" && !string.IsNullOrWhiteSpace(staffPosition) ? staffPosition.Trim() : DBNull.Value);
            cmd.Parameters.AddWithValue("@PasswordHash", hashed);
            cmd.Parameters.AddWithValue("@Role", role);

            int newId = Convert.ToInt32(cmd.ExecuteScalar());
            RecordLoginEvent(conn, newId, cleanEmail, role, "Registered");
            InsertAuditLog(conn, newId, formattedFull, role, "Account Registered", "Account", cleanEmail,
                $"Created new {role} account: {cleanLast}, {cleanFirst} {cleanMiddle ?? ""} ({cleanEmail}, Phone: {cleanPhone}).");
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
                NotifyRole(conn, null, "Staff", "New customer registered", $"{formattedFull} ({cleanEmail}) created a customer account.", "Account", "/Home/StaffInbox?tab=accounts");

            return (true, "You've created an account!", new UserAccount
            {
                UserId = newId,
                LastName = cleanLast,
                FirstName = cleanFirst,
                MiddleName = cleanMiddle,
                FullName = formattedFull,
                Email = cleanEmail,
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
                $"Staff {staffName} deactivated {targetRole} account '{targetName}' ({targetEmail}, UserId #{targetUserId}). Tickets, payments, chat, and save point were preserved.", transaction);
            NotifyRole(conn, transaction, "Staff", "Account deactivated",
                $"Staff {staffName} deactivated {targetRole} account '{targetName}' ({targetEmail}).",
                "Account Deleted", "/Home/StaffInbox?tab=accounts");
            InsertNotification(conn, transaction, targetUserId, "Your account was deactivated",
                "Your account was deactivated by AMR Tech Hub staff. Contact AMR Tech Hub if you believe this was a mistake. Your tickets, payments, chat, and recent activity are safe.",
                "Account Deleted", "/Home/Login");
            transaction.Commit();

            return (true, $"Account '{targetName}' ({targetEmail}) was deactivated. Their tickets, payments, and activity remain on record.");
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
