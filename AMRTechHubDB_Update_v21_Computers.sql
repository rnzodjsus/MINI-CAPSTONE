-- =========================================================================
-- AMR TECH HUB - ADD DESKTOP COMPUTER CATEGORY (v21)
-- For an existing AMRTechHubDB. Safe to re-run: every step is idempotent.
-- The application also performs these changes automatically on startup.
-- =========================================================================

USE AMRTechHubDB;
GO

-- 1) Allow 'Computer' in the DeviceCatalog / RepairServices CHECK constraints.
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE parent_object_id = OBJECT_ID('dbo.DeviceCatalog') AND definition LIKE '%Computer%')
BEGIN
    DECLARE @deviceTypeCheck sysname;
    SELECT @deviceTypeCheck = name FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.DeviceCatalog') AND definition LIKE '%DeviceType%';
    IF @deviceTypeCheck IS NOT NULL
        EXEC('ALTER TABLE dbo.DeviceCatalog DROP CONSTRAINT [' + @deviceTypeCheck + ']');
    ALTER TABLE dbo.DeviceCatalog WITH CHECK ADD CONSTRAINT CK_DeviceCatalog_DeviceType
        CHECK (DeviceType IN ('Phone', 'Laptop', 'Computer'));
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE parent_object_id = OBJECT_ID('dbo.RepairServices') AND definition LIKE '%Computer%')
BEGIN
    DECLARE @serviceCategoryCheck sysname;
    SELECT @serviceCategoryCheck = name FROM sys.check_constraints
    WHERE parent_object_id = OBJECT_ID('dbo.RepairServices') AND definition LIKE '%DeviceCategory%';
    IF @serviceCategoryCheck IS NOT NULL
        EXEC('ALTER TABLE dbo.RepairServices DROP CONSTRAINT [' + @serviceCategoryCheck + ']');
    ALTER TABLE dbo.RepairServices WITH CHECK ADD CONSTRAINT CK_RepairServices_DeviceCategory
        CHECK (DeviceCategory IN ('Phone', 'Laptop', 'Computer'));
END
GO

-- 2) Seed supported desktop brands & models.
INSERT INTO dbo.DeviceCatalog (DeviceType, Brand, ModelName)
SELECT v.DeviceType, v.Brand, v.ModelName
FROM (VALUES
    ('Computer', 'Dell', 'OptiPlex 7020'), ('Computer', 'Dell', 'OptiPlex 7410 All-in-One'), ('Computer', 'Dell', 'XPS Desktop 8960'),
    ('Computer', 'Dell', 'Alienware Aurora R16'), ('Computer', 'Dell', 'Precision 3680 Tower'),
    ('Computer', 'HP', 'OMEN 35L Desktop'), ('Computer', 'HP', 'Victus 15L Desktop'), ('Computer', 'HP', 'Pavilion Desktop TP01'),
    ('Computer', 'HP', 'EliteDesk 800 G9'), ('Computer', 'HP', 'Z2 Tower G9'),
    ('Computer', 'Lenovo', 'ThinkCentre M90t'), ('Computer', 'Lenovo', 'Legion Tower 7i'), ('Computer', 'Lenovo', 'IdeaCentre 5'),
    ('Computer', 'Lenovo', 'ThinkStation P3 Tower'),
    ('Computer', 'Acer', 'Aspire TC-1780'), ('Computer', 'Acer', 'Predator Orion 7000'), ('Computer', 'Acer', 'Veriton X4690G'),
    ('Computer', 'ASUS', 'ROG Strix G16CH'), ('Computer', 'ASUS', 'ProArt Station PD5'), ('Computer', 'ASUS', 'ExpertCenter D700ME'),
    ('Computer', 'MSI', 'MAG Infinite S3'), ('Computer', 'MSI', 'MPG Velox'),
    ('Computer', 'Apple', 'iMac 24" (M4)'), ('Computer', 'Apple', 'Mac mini (M4)'), ('Computer', 'Apple', 'Mac Studio (M4 Max)'), ('Computer', 'Apple', 'Mac Pro (M4 Ultra)'),
    ('Computer', 'Custom Build', 'ATX Desktop PC'), ('Computer', 'Custom Build', 'Mini-ITX Desktop PC')
) v(DeviceType, Brand, ModelName)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.DeviceCatalog d
    WHERE d.DeviceType = v.DeviceType AND d.Brand = v.Brand AND d.ModelName = v.ModelName
);
GO

-- 3) Seed desktop parts-repair and software-update services.
INSERT INTO dbo.RepairServices (ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays, IsActive)
SELECT v.ServiceName, v.DeviceCategory, v.BrandScope, v.Description, v.BasePrice, v.TurnaroundEstimate, v.WarrantyDays, 1
FROM (VALUES
    ('Desktop Motherboard Diagnostic & Repair', 'Computer', 'All', 'Board-level diagnostics, capacitor and VRM repair, and POST verification for desktop PCs.', 3500.00, '2-3 business days', 60),
    ('CPU / Processor Replacement & Socket Repair', 'Computer', 'All', 'Processor replacement, bent-pin socket repair, and thermal paste renewal with burn-in testing.', 2800.00, '1 business day', 90),
    ('RAM / Memory Module Upgrade & Replacement', 'Computer', 'All', 'Memory module replacement or capacity upgrade with full stability and speed testing.', 1200.00, '1-2 hrs', 180),
    ('Graphics Card (GPU) Replacement & Repair', 'Computer', 'All', 'GPU replacement, fan and thermal pad service, and driver validation with stress testing.', 4500.00, '1 business day', 90),
    ('Power Supply Unit (PSU) Replacement', 'Computer', 'All', 'Certified PSU replacement with voltage, load, and protection-circuit testing.', 2200.00, 'Same-day (2 hrs)', 180),
    ('SSD / HDD Installation & Data Transfer', 'Computer', 'All', 'Drive installation or upgrade with bit-for-bit data cloning and health check.', 1800.00, '2-3 hrs', 180),
    ('Desktop Cooling & Fan Cleaning Service', 'Computer', 'All', 'Full dust cleanup, fan lubrication, heatsink cleaning, and temperature benchmarking.', 1000.00, 'Same-day (2 hrs)', 90),
    ('CMOS Battery & BIOS Reset / Configuration', 'Computer', 'All', 'CMOS battery replacement, BIOS reset, boot order setup, and clock verification.', 900.00, '1-2 hrs', 180),
    ('Case Ports & Front Panel Cable Repair', 'Computer', 'All', 'USB, audio, and power-button front panel cable repair or replacement.', 1600.00, '1 business day', 90),
    ('Operating System Installation (Windows / macOS)', 'Computer', 'All', 'Clean Windows 11 or macOS install with activation check, updates, and essential apps.', 1200.00, '2-3 hrs', 30),
    ('Driver Installation & System Updates', 'Computer', 'All', 'Chipset, GPU, audio, and network driver updates plus full Windows update pass.', 800.00, '1-2 hrs', 30),
    ('Virus & Malware Removal / System Cleanup', 'Computer', 'All', 'Full malware scan and removal, junk cleanup, and startup optimization.', 1000.00, '2-3 hrs', 30),
    ('Data Backup & Recovery Service', 'Computer', 'All', 'Full drive backup or file recovery from failing storage with verified copies.', 2000.00, '1-2 business days', 30),
    ('Wi-Fi / Network Card Repair & Setup', 'Computer', 'All', 'Wi-Fi adapter or LAN port repair with driver setup and connection testing.', 1300.00, '1-2 hrs', 90)
) v(ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.RepairServices r
    WHERE r.ServiceName = v.ServiceName AND r.BrandScope = v.BrandScope
);
GO

SELECT 'Computer devices: ' + CAST(COUNT(*) AS NVARCHAR(10)) AS Result FROM dbo.DeviceCatalog WHERE DeviceType = 'Computer';
SELECT 'Computer services: ' + CAST(COUNT(*) AS NVARCHAR(10)) AS Result FROM dbo.RepairServices WHERE DeviceCategory = 'Computer';
GO
