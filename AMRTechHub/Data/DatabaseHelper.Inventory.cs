using System;
using System.Collections.Generic;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        public static readonly string[] InventoryCategories =
        {
            "Display", "Battery", "Charging", "Keyboard", "Storage", "Memory",
            "Cooling", "Camera", "Housing", "Power", "Tools", "Consumables", "Accessories", "Other"
        };

        public static readonly string[] InventoryDeviceTypes = { "Phone", "Laptop", "Computer", "Universal" };

        public static readonly string[] InventoryReasons = { "Restock", "Used on repair", "Damaged or lost", "Correction" };

        private static string NormalizeInventoryCategory(string? category) =>
            Array.IndexOf(InventoryCategories, category?.Trim()) >= 0 ? category!.Trim() : "Other";

        private static string NormalizeInventoryDevice(string? deviceType) =>
            Array.IndexOf(InventoryDeviceTypes, deviceType?.Trim()) >= 0 ? deviceType!.Trim() : "Universal";

        private static string NormalizeInventoryReason(string? reason) =>
            Array.IndexOf(InventoryReasons, reason?.Trim()) >= 0 ? reason!.Trim() : "Correction";

        private static string? ValidateInventoryPart(string? partName, int reorderLevel, decimal unitCost, int quantity)
        {
            if (string.IsNullOrWhiteSpace(partName)) return "Part name is required.";
            if (partName.Trim().Length > 120) return "Part name must be 120 characters or fewer.";
            if (reorderLevel < 0 || reorderLevel > 100000) return "Reorder level must be between 0 and 100,000.";
            if (unitCost < 0 || unitCost > 10000000m) return "Unit cost must be between ₱0 and ₱10,000,000.";
            if (quantity < 0 || quantity > 100000) return "Quantity must be between 0 and 100,000.";
            return null;
        }

        private static string CleanOrEmpty(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            string clean = value.Trim();
            return clean.Length > maxLength ? clean[..maxLength] : clean;
        }

        public List<InventoryPart> GetInventoryParts()
        {
            List<InventoryPart> list = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = @"SELECT PartId, PartName, Category, DeviceType, Brand, CompatibleModels,
                                  QuantityInStock, ReorderLevel, UnitCost, Supplier, StorageLocation, Notes,
                                  IsActive, CreatedAt, UpdatedAt
                           FROM InventoryParts
                           WHERE IsActive = TRUE
                           ORDER BY DeviceType, Category, PartName";
            using NpgsqlCommand cmd = new(sql, conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new InventoryPart
                {
                    PartId = r.GetInt32(0),
                    PartName = r.GetString(1),
                    Category = r.GetString(2),
                    DeviceType = r.GetString(3),
                    Brand = r.GetString(4),
                    CompatibleModels = r.IsDBNull(5) ? null : r.GetString(5),
                    QuantityInStock = r.GetInt32(6),
                    ReorderLevel = r.GetInt32(7),
                    UnitCost = r.GetDecimal(8),
                    Supplier = r.IsDBNull(9) ? null : r.GetString(9),
                    StorageLocation = r.IsDBNull(10) ? null : r.GetString(10),
                    Notes = r.IsDBNull(11) ? null : r.GetString(11),
                    IsActive = r.GetBoolean(12),
                    CreatedAt = r.GetDateTime(13),
                    UpdatedAt = r.GetDateTime(14)
                });
            }
            return list;
        }

        public List<InventoryMovement> GetInventoryMovements(int top = 12)
        {
            List<InventoryMovement> list = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = $@"SELECT m.MovementId, m.PartId, p.PartName, m.ChangeQty, m.BalanceAfter,
                                   m.Reason, m.Notes, m.ActorName, m.CreatedAt
                            FROM InventoryMovements m
                            JOIN InventoryParts p ON p.PartId = m.PartId
                            ORDER BY m.CreatedAt DESC, m.MovementId DESC
                            LIMIT {Math.Clamp(top, 1, 100)}";
            using NpgsqlCommand cmd = new(sql, conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new InventoryMovement
                {
                    MovementId = r.GetInt32(0),
                    PartId = r.GetInt32(1),
                    PartName = r.GetString(2),
                    ChangeQty = r.GetInt32(3),
                    BalanceAfter = r.GetInt32(4),
                    Reason = r.GetString(5),
                    Notes = r.IsDBNull(6) ? null : r.GetString(6),
                    ActorName = r.GetString(7),
                    CreatedAt = r.GetDateTime(8)
                });
            }
            return list;
        }

        public (bool Success, string Message) AddInventoryPart(string partName, string category, string deviceType, string brand,
            string? compatibleModels, int initialQuantity, int reorderLevel, decimal unitCost,
            string? supplier, string? storageLocation, string? notes, int? actorUserId, string actorName)
        {
            string? validation = ValidateInventoryPart(partName, reorderLevel, unitCost, initialQuantity);
            if (validation != null) return (false, validation);

            string cleanName = partName.Trim();
            string cleanCategory = NormalizeInventoryCategory(category);
            string cleanDevice = NormalizeInventoryDevice(deviceType);
            string cleanBrand = string.IsNullOrWhiteSpace(brand) ? "Universal" : brand.Trim();
            if (cleanBrand.Length > 60) cleanBrand = cleanBrand[..60];

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction tx = conn.BeginTransaction();

            int partId;
            string insertSql = @"INSERT INTO InventoryParts
                    (PartName, Category, DeviceType, Brand, CompatibleModels, QuantityInStock, ReorderLevel,
                     UnitCost, Supplier, StorageLocation, Notes)
                VALUES (@PartName, @Category, @DeviceType, @Brand, @CompatibleModels, @QuantityInStock, @ReorderLevel,
                        @UnitCost, @Supplier, @StorageLocation, @Notes)
                RETURNING PartId";
            using (NpgsqlCommand cmd = new(insertSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@PartName", cleanName);
                cmd.Parameters.AddWithValue("@Category", cleanCategory);
                cmd.Parameters.AddWithValue("@DeviceType", cleanDevice);
                cmd.Parameters.AddWithValue("@Brand", cleanBrand);
                cmd.Parameters.AddWithValue("@CompatibleModels", CleanOrEmpty(compatibleModels, 200));
                cmd.Parameters.AddWithValue("@QuantityInStock", initialQuantity);
                cmd.Parameters.AddWithValue("@ReorderLevel", reorderLevel);
                cmd.Parameters.AddWithValue("@UnitCost", unitCost);
                cmd.Parameters.AddWithValue("@Supplier", CleanOrEmpty(supplier, 100));
                cmd.Parameters.AddWithValue("@StorageLocation", CleanOrEmpty(storageLocation, 60));
                cmd.Parameters.AddWithValue("@Notes", CleanOrEmpty(notes, 300));
                partId = Convert.ToInt32(cmd.ExecuteScalar());
            }

            if (initialQuantity > 0)
                InsertInventoryMovement(conn, tx, partId, initialQuantity, initialQuantity, "Initial stock", null, actorName);

            InsertAuditLog(conn, actorUserId, actorName, "Admin", "Inventory Added", "InventoryPart", cleanName,
                $"Added '{cleanName}' ({cleanDevice} / {cleanCategory}) with {initialQuantity} unit(s) at ₱{unitCost:N2} each.", tx);

            tx.Commit();
            return (true, $"Added {cleanName} to inventory.");
        }

        public (bool Success, string Message) UpdateInventoryPart(int partId, string partName, string category, string deviceType,
            string brand, string? compatibleModels, int reorderLevel, decimal unitCost,
            string? supplier, string? storageLocation, string? notes, int? actorUserId, string actorName)
        {
            string? validation = ValidateInventoryPart(partName, reorderLevel, unitCost, 0);
            if (validation != null) return (false, validation);

            string cleanName = partName.Trim();
            string cleanCategory = NormalizeInventoryCategory(category);
            string cleanDevice = NormalizeInventoryDevice(deviceType);
            string cleanBrand = string.IsNullOrWhiteSpace(brand) ? "Universal" : brand.Trim();
            if (cleanBrand.Length > 60) cleanBrand = cleanBrand[..60];

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string? oldName = null;
            using (NpgsqlCommand findCmd = new("SELECT PartName FROM InventoryParts WHERE PartId = @PartId AND IsActive = TRUE", conn))
            {
                findCmd.Parameters.AddWithValue("@PartId", partId);
                object? res = findCmd.ExecuteScalar();
                if (res == null || res == DBNull.Value) return (false, "Part not found.");
                oldName = res.ToString();
            }

            string updateSql = @"UPDATE InventoryParts
                                 SET PartName = @PartName, Category = @Category, DeviceType = @DeviceType, Brand = @Brand,
                                     CompatibleModels = @CompatibleModels, ReorderLevel = @ReorderLevel, UnitCost = @UnitCost,
                                     Supplier = @Supplier, StorageLocation = @StorageLocation, Notes = @Notes,
                                     UpdatedAt = (now() AT TIME ZONE 'Asia/Manila')
                                 WHERE PartId = @PartId AND IsActive = TRUE";
            using (NpgsqlCommand cmd = new(updateSql, conn))
            {
                cmd.Parameters.AddWithValue("@PartId", partId);
                cmd.Parameters.AddWithValue("@PartName", cleanName);
                cmd.Parameters.AddWithValue("@Category", cleanCategory);
                cmd.Parameters.AddWithValue("@DeviceType", cleanDevice);
                cmd.Parameters.AddWithValue("@Brand", cleanBrand);
                cmd.Parameters.AddWithValue("@CompatibleModels", CleanOrEmpty(compatibleModels, 200));
                cmd.Parameters.AddWithValue("@ReorderLevel", reorderLevel);
                cmd.Parameters.AddWithValue("@UnitCost", unitCost);
                cmd.Parameters.AddWithValue("@Supplier", CleanOrEmpty(supplier, 100));
                cmd.Parameters.AddWithValue("@StorageLocation", CleanOrEmpty(storageLocation, 60));
                cmd.Parameters.AddWithValue("@Notes", CleanOrEmpty(notes, 300));
                cmd.ExecuteNonQuery();
            }

            InsertAuditLog(conn, actorUserId, actorName, "Admin", "Inventory Updated", "InventoryPart", cleanName,
                $"Updated inventory part '{oldName}' ({cleanDevice} / {cleanCategory}), reorder at {reorderLevel}, ₱{unitCost:N2} each.");

            return (true, $"Updated {cleanName}.");
        }

        public (bool Success, string Message) AdjustInventoryStock(int partId, int delta, string reason, string? notes,
            int? actorUserId, string actorName)
        {
            if (delta == 0) return (false, "Enter a quantity to adjust.");
            if (Math.Abs(delta) > 100000) return (false, "Stock adjustment must be 100,000 units or fewer.");
            string cleanReason = NormalizeInventoryReason(reason);

            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();
            using NpgsqlTransaction tx = conn.BeginTransaction();

            string partName;
            int currentQty;
            using (NpgsqlCommand findCmd = new(
                "SELECT PartName, QuantityInStock FROM InventoryParts WHERE PartId = @PartId AND IsActive = TRUE FOR UPDATE", conn, tx))
            {
                findCmd.Parameters.AddWithValue("@PartId", partId);
                using NpgsqlDataReader r = findCmd.ExecuteReader();
                if (!r.Read()) return (false, "Part not found.");
                partName = r.GetString(0);
                currentQty = r.GetInt32(1);
            }

            int newQty = currentQty + delta;
            if (newQty < 0)
                return (false, $"Only {currentQty} unit(s) of {partName} in stock. Reduce the quantity or restock first.");

            using (NpgsqlCommand updateCmd = new(
                "UPDATE InventoryParts SET QuantityInStock = @Qty, UpdatedAt = (now() AT TIME ZONE 'Asia/Manila') WHERE PartId = @PartId", conn, tx))
            {
                updateCmd.Parameters.AddWithValue("@Qty", newQty);
                updateCmd.Parameters.AddWithValue("@PartId", partId);
                updateCmd.ExecuteNonQuery();
            }

            InsertInventoryMovement(conn, tx, partId, delta, newQty, cleanReason, CleanOrEmpty(notes, 200), actorName);
            InsertAuditLog(conn, actorUserId, actorName, "Admin", "Inventory Adjusted", "InventoryPart", partName,
                $"{(delta > 0 ? "Stock in" : "Stock out")} {Math.Abs(delta)} unit(s) of '{partName}' ({cleanReason}). Balance: {newQty}.", tx);

            tx.Commit();
            return (true, $"{partName}: {(delta > 0 ? "+" : "-")}{Math.Abs(delta)} unit(s). New balance {newQty}.");
        }

        public (bool Success, string Message) DeleteInventoryPart(int partId, int? actorUserId, string actorName)
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string? partName = null;
            using (NpgsqlCommand findCmd = new("SELECT PartName FROM InventoryParts WHERE PartId = @PartId", conn))
            {
                findCmd.Parameters.AddWithValue("@PartId", partId);
                object? res = findCmd.ExecuteScalar();
                if (res == null || res == DBNull.Value) return (false, "Part not found.");
                partName = res.ToString();
            }

            using (NpgsqlCommand cmd = new("DELETE FROM InventoryParts WHERE PartId = @PartId", conn))
            {
                cmd.Parameters.AddWithValue("@PartId", partId);
                cmd.ExecuteNonQuery();
            }

            InsertAuditLog(conn, actorUserId, actorName, "Admin", "Inventory Deleted", "InventoryPart", partName,
                $"Removed inventory part '{partName}' from stock records.");

            return (true, $"{partName} removed from inventory.");
        }

        private static void InsertInventoryMovement(NpgsqlConnection conn, NpgsqlTransaction tx, int partId,
            int changeQty, int balanceAfter, string reason, string? notes, string actorName)
        {
            using NpgsqlCommand cmd = new(
                @"INSERT INTO InventoryMovements (PartId, ChangeQty, BalanceAfter, Reason, Notes, ActorName)
                  VALUES (@PartId, @ChangeQty, @BalanceAfter, @Reason, @Notes, @ActorName)", conn, tx);
            cmd.Parameters.AddWithValue("@PartId", partId);
            cmd.Parameters.AddWithValue("@ChangeQty", changeQty);
            cmd.Parameters.AddWithValue("@BalanceAfter", balanceAfter);
            cmd.Parameters.AddWithValue("@Reason", reason);
            cmd.Parameters.AddWithValue("@Notes", string.IsNullOrWhiteSpace(notes) ? DBNull.Value : notes.Trim());
            cmd.Parameters.AddWithValue("@ActorName", string.IsNullOrWhiteSpace(actorName) ? "System" : actorName.Trim());
            cmd.ExecuteNonQuery();
        }
    }
}
