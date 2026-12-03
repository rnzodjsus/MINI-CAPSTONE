using System;
using Microsoft.Extensions.Configuration;

namespace AMRTechHub.Data
{
    // Core state and construction for DatabaseHelper. Feature areas live in partial files:
    // Schema (create/migrate), Auth (accounts & sign-in), Tickets, Catalog, Chat,
    // Notifications (bell, save points, unread counts) and Audit (activity log).
    public partial class DatabaseHelper
    {
        private readonly string _connectionString;

        public DatabaseHelper(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
        }

        public static string NormalizeRole(string? role) => role switch
        {
            "Admin" => "Admin",
            "Staff" => "Staff",
            "Courier" => "Courier",
            _ => "Customer"
        };

        public static string DefaultPortalPath(string role) => role switch
        {
            "Admin" => "/Home/AdminConsole",
            "Staff" => "/Home/StaffInbox",
            "Courier" => "/Courier/Dashboard",
            _ => "/Home/Index"
        };
    }
}
