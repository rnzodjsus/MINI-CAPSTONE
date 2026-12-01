using System;
using System.Collections.Generic;
using Npgsql;
using AMRTechHub.Models;

namespace AMRTechHub.Data
{
    public partial class DatabaseHelper
    {
        // ==================== DEVICE CATALOG (STRICT DATABASE LOOKUP) ====================
        public List<DeviceCatalogItem> GetAllDevices()
        {
            List<DeviceCatalogItem> list = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = "SELECT DeviceId, DeviceType, Brand, ModelName, FullDisplayName FROM DeviceCatalog ORDER BY DeviceType, Brand, ModelName";
            using NpgsqlCommand cmd = new(sql, conn);
            using NpgsqlDataReader r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new DeviceCatalogItem
                {
                    DeviceId = r.GetInt32(0),
                    DeviceType = r.GetString(1),
                    Brand = r.GetString(2),
                    ModelName = r.GetString(3),
                    FullDisplayName = r.GetString(4)
                });
            }
            return list;
        }

        public DeviceCatalogItem? FindCatalogDevice(string deviceType, string fullModelInput)
        {
            if (string.IsNullOrWhiteSpace(fullModelInput)) return null;
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string sql = @"SELECT DeviceId, DeviceType, Brand, ModelName, FullDisplayName
                           FROM DeviceCatalog
                           WHERE DeviceType = @Type AND LOWER(LTRIM(RTRIM(FullDisplayName))) = LOWER(@Full)
                           LIMIT 1";
            using NpgsqlCommand cmd = new(sql, conn);
            cmd.Parameters.AddWithValue("@Type", deviceType.Trim());
            cmd.Parameters.AddWithValue("@Full", fullModelInput.Trim());
            using NpgsqlDataReader r = cmd.ExecuteReader();
            if (r.Read())
            {
                return new DeviceCatalogItem
                {
                    DeviceId = r.GetInt32(0),
                    DeviceType = r.GetString(1),
                    Brand = r.GetString(2),
                    ModelName = r.GetString(3),
                    FullDisplayName = r.GetString(4)
                };
            }
            return null;
        }

        public void AddDeviceModel(string deviceType, string brand, string modelName, int? staffId = null, string staffName = "Staff")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string cleanType = deviceType == "Laptop" ? "Laptop" : deviceType == "Computer" ? "Computer" : "Phone";
            string cleanBrand = brand.Trim();
            string cleanModel = modelName.Trim();

            string chkSql = "SELECT COUNT(1) FROM DeviceCatalog WHERE DeviceType = @Type AND LOWER(Brand) = LOWER(@Brand) AND LOWER(ModelName) = LOWER(@Model)";
            using (NpgsqlCommand chk = new(chkSql, conn))
            {
                chk.Parameters.AddWithValue("@Type", cleanType);
                chk.Parameters.AddWithValue("@Brand", cleanBrand);
                chk.Parameters.AddWithValue("@Model", cleanModel);
                if (Convert.ToInt32(chk.ExecuteScalar()) > 0)
                {
                    throw new InvalidOperationException($"'{cleanBrand} {cleanModel}' already exists in DeviceCatalog.");
                }
            }

            string insSql = "INSERT INTO DeviceCatalog (DeviceType, Brand, ModelName) VALUES (@Type, @Brand, @Model)";
            using NpgsqlCommand ins = new(insSql, conn);
            ins.Parameters.AddWithValue("@Type", cleanType);
            ins.Parameters.AddWithValue("@Brand", cleanBrand);
            ins.Parameters.AddWithValue("@Model", cleanModel);
            ins.ExecuteNonQuery();

            InsertAuditLog(conn, staffId, staffName, "Staff", "Device Model Added", "DeviceCatalog", $"{cleanBrand} {cleanModel}",
                $"Added supported {cleanType} model '{cleanBrand} {cleanModel}' to DeviceCatalog.");
        }

        // ==================== REPAIR SERVICES CATALOG CRUD ====================
        public List<RepairServiceItem> GetAllServices(bool activeOnly = true)
        {
            List<RepairServiceItem> list = new();
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string query = activeOnly
                ? "SELECT ServiceId, ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays, IsActive FROM RepairServices WHERE IsActive = TRUE ORDER BY DeviceCategory, BrandScope, BasePrice"
                : "SELECT ServiceId, ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays, IsActive FROM RepairServices ORDER BY DeviceCategory, BrandScope, BasePrice";

            using NpgsqlCommand cmd = new(query, conn);
            using NpgsqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new RepairServiceItem
                {
                    ServiceId = reader.GetInt32(0),
                    ServiceName = reader.GetString(1),
                    DeviceCategory = reader.GetString(2),
                    BrandScope = reader.GetString(3),
                    Description = reader.GetString(4),
                    BasePrice = reader.GetDecimal(5),
                    TurnaroundEstimate = reader.GetString(6),
                    WarrantyDays = reader.GetInt32(7),
                    IsActive = reader.GetBoolean(8)
                });
            }
            return list;
        }

        public void AddService(string serviceName, string deviceCategory, string brandScope, string description, decimal basePrice, string turnaround, int warrantyDays, int? staffId = null, string staffName = "Staff")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string query = @"INSERT INTO RepairServices (ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays, IsActive)
                             VALUES (@ServiceName, @DeviceCategory, @BrandScope, @Description, @BasePrice, @TurnaroundEstimate, @WarrantyDays, 1)";

            using NpgsqlCommand cmd = new(query, conn);
            cmd.Parameters.AddWithValue("@ServiceName", serviceName.Trim());
            cmd.Parameters.AddWithValue("@DeviceCategory", deviceCategory.Trim());
            cmd.Parameters.AddWithValue("@BrandScope", string.IsNullOrWhiteSpace(brandScope) ? "All" : brandScope.Trim());
            cmd.Parameters.AddWithValue("@Description", description.Trim());
            cmd.Parameters.AddWithValue("@BasePrice", basePrice);
            cmd.Parameters.AddWithValue("@TurnaroundEstimate", turnaround.Trim());
            cmd.Parameters.AddWithValue("@WarrantyDays", warrantyDays);
            cmd.ExecuteNonQuery();

            InsertAuditLog(conn, staffId, staffName, "Staff", "Service Added", "RepairServices", serviceName.Trim(),
                $"Added repair service '{serviceName.Trim()}' ({deviceCategory}/{brandScope}) at ₱{basePrice:N2}.");
        }

        public void UpdateServicePrice(int serviceId, decimal basePrice, string turnaround, bool isActive, int? staffId = null, string staffName = "Staff")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string svcName = $"Service #{serviceId}";
            using (NpgsqlCommand findCmd = new("SELECT ServiceName FROM RepairServices WHERE ServiceId = @Id", conn))
            {
                findCmd.Parameters.AddWithValue("@Id", serviceId);
                object? res = findCmd.ExecuteScalar();
                if (res != null && res != DBNull.Value) svcName = res.ToString()!;
            }

            string query = @"UPDATE RepairServices 
                             SET BasePrice = @BasePrice, TurnaroundEstimate = @TurnaroundEstimate, IsActive = @IsActive
                             WHERE ServiceId = @ServiceId";

            using NpgsqlCommand cmd = new(query, conn);
            cmd.Parameters.AddWithValue("@ServiceId", serviceId);
            cmd.Parameters.AddWithValue("@BasePrice", basePrice);
            cmd.Parameters.AddWithValue("@TurnaroundEstimate", turnaround.Trim());
            cmd.Parameters.AddWithValue("@IsActive", isActive);
            cmd.ExecuteNonQuery();

            InsertAuditLog(conn, staffId, staffName, "Staff", "Service Updated", "RepairServices", svcName,
                $"Updated '{svcName}' base price to ₱{basePrice:N2} ({turnaround.Trim()}).");
        }

        public void DeleteService(int serviceId, int? staffId = null, string staffName = "Staff")
        {
            using NpgsqlConnection conn = new(_connectionString);
            conn.Open();

            string svcName = $"Service #{serviceId}";
            using (NpgsqlCommand findCmd = new("SELECT ServiceName FROM RepairServices WHERE ServiceId = @Id", conn))
            {
                findCmd.Parameters.AddWithValue("@Id", serviceId);
                object? res = findCmd.ExecuteScalar();
                if (res != null && res != DBNull.Value) svcName = res.ToString()!;
            }

            string query = "DELETE FROM RepairServices WHERE ServiceId = @ServiceId";
            using NpgsqlCommand cmd = new(query, conn);
            cmd.Parameters.AddWithValue("@ServiceId", serviceId);
            cmd.ExecuteNonQuery();

            InsertAuditLog(conn, staffId, staffName, "Staff", "Service Deleted", "RepairServices", svcName,
                $"Deleted repair service '{svcName}' from catalog.");
        }
    }
}
