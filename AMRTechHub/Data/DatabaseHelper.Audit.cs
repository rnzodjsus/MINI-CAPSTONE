using System;
using System.Collections.Generic;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        // ==================== AUDIT & ACTIVITY LOGGING ====================
        public void AddAuditLog(int? actorUserId, string actorName, string actorRole, string actionType, string targetEntity, string? targetReference, string details)
        {
            try
            {
                using NpgsqlConnection conn = new(_connectionString);
                conn.Open();
                InsertAuditLog(conn, actorUserId, actorName, actorRole, actionType, targetEntity, targetReference, details);
            }
            catch
            {
                // Keep primary workflow resilient if logging encounters transient issue
            }
        }

        private static void InsertAuditLog(NpgsqlConnection conn, int? actorUserId, string actorName, string actorRole, string actionType, string targetEntity, string? targetReference, string details, NpgsqlTransaction? transaction = null)
        {
            string sql = @"INSERT INTO AuditLogs (ActorUserId, ActorName, ActorRole, ActionType, TargetEntity, TargetReference, Details)
                           VALUES (@ActorUserId, @ActorName, @ActorRole, @ActionType, @TargetEntity, @TargetReference, @Details)";
            using NpgsqlCommand cmd = new(sql, conn, transaction);
            cmd.Parameters.AddWithValue("@ActorUserId", actorUserId.HasValue ? actorUserId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@ActorName", string.IsNullOrWhiteSpace(actorName) ? "System" : actorName.Trim());
            cmd.Parameters.AddWithValue("@ActorRole", string.IsNullOrWhiteSpace(actorRole) ? "System" : actorRole.Trim());
            cmd.Parameters.AddWithValue("@ActionType", actionType.Trim());
            cmd.Parameters.AddWithValue("@TargetEntity", targetEntity.Trim());
            cmd.Parameters.AddWithValue("@TargetReference", string.IsNullOrWhiteSpace(targetReference) ? DBNull.Value : targetReference.Trim());
            cmd.Parameters.AddWithValue("@Details", details.Length > 495 ? details[..495] : details);
            cmd.ExecuteNonQuery();
        }

        public List<AuditLogEntry> GetTicketAuditLogs(string ticketCode, int top = 60)
        {
            List<AuditLogEntry> logs = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = $@"SELECT AuditId, ActorUserId, ActorName, ActorRole, ActionType, TargetEntity, TargetReference, Details, CreatedAt
                            FROM AuditLogs
                            WHERE TargetEntity = 'RepairTicket' AND UPPER(TargetReference) = UPPER(@TicketCode)
                            ORDER BY CreatedAt ASC, AuditId ASC
                            LIMIT {Math.Clamp(top, 1, 200)}";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@TicketCode", ticketCode.Trim());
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

        public List<AuditLogEntry> GetAuditLogs(int top = 100)
        {
            List<AuditLogEntry> logs = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = $"SELECT AuditId, ActorUserId, ActorName, ActorRole, ActionType, TargetEntity, TargetReference, Details, CreatedAt FROM AuditLogs ORDER BY CreatedAt DESC, AuditId DESC LIMIT {top}";
            using NpgsqlCommand cmd = new(sql, conn);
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
