-- =========================================================================
-- AMR TECH HUB - FULL-STACK MINI CAPSTONE DATABASE SCRIPT (SQL SERVER v19)
-- Includes notifications, recoverable account archives, recent-activity save points,
-- staff/customer chat, and a shared cash + digital payment ledger.
-- WARNING: This is a fresh-install script and recreates AMRTechHubDB.
-- For an existing database, run AMRTechHubDB_Update_v19.sql instead.
-- =========================================================================

USE master;
GO

IF EXISTS (SELECT name FROM sys.databases WHERE name = N'AMRTechHubDB')
BEGIN
    ALTER DATABASE AMRTechHubDB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE AMRTechHubDB;
END
GO

CREATE DATABASE AMRTechHubDB;
GO

USE AMRTechHubDB;
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- 1. USERS TABLE (Customer & Staff Login + Structured Name & 11-digit Phone)
CREATE TABLE Users (
    UserId INT IDENTITY(1,1) PRIMARY KEY,
    LastName NVARCHAR(60) NOT NULL,
    FirstName NVARCHAR(60) NOT NULL,
    MiddleName NVARCHAR(60) NULL,
    FullName AS (LTRIM(RTRIM(FirstName + CASE WHEN ISNULL(LTRIM(RTRIM(MiddleName)), '') <> '' THEN ' ' + LTRIM(RTRIM(MiddleName)) ELSE '' END + ' ' + LastName))) PERSISTED,
    Email NVARCHAR(150) NOT NULL UNIQUE,
    Phone NVARCHAR(11) NOT NULL,
    Address NVARCHAR(250) NULL,
    StaffPosition NVARCHAR(80) NULL,
    PasswordHash NVARCHAR(256) NOT NULL,
    Role NVARCHAR(20) NOT NULL CHECK (Role IN ('Customer', 'Staff')),
    IsActive BIT NOT NULL DEFAULT 1,
    LastLoginAt DATETIME NULL,
    DeletedAt DATETIME NULL,
    DeletedByStaffId INT NULL,
    DeletedByStaffName NVARCHAR(120) NULL,
    LastRecoveredAt DATETIME NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    CONSTRAINT CK_Users_Phone_11Digits CHECK (LEN(Phone) = 11 AND Phone NOT LIKE '%[^0-9]%')
);
GO

-- 2. LOGIN HISTORY TABLE
CREATE TABLE LoginHistory (
    LogId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NULL FOREIGN KEY REFERENCES Users(UserId) ON DELETE SET NULL,
    AttemptedEmail NVARCHAR(150) NOT NULL,
    RoleSelected NVARCHAR(20) NOT NULL,
    LoginStatus NVARCHAR(30) NOT NULL,
    LoginTime DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- 3. AUDIT & ACTIVITY LOG TABLE (Tracks Sign-Ups, Logins, Bookings, Updates, Deletions, Payments)
CREATE TABLE AuditLogs (
    AuditId INT IDENTITY(1,1) PRIMARY KEY,
    ActorUserId INT NULL,
    ActorName NVARCHAR(120) NOT NULL,
    ActorRole NVARCHAR(30) NOT NULL,
    ActionType NVARCHAR(60) NOT NULL,
    TargetEntity NVARCHAR(60) NOT NULL,
    TargetReference NVARCHAR(150) NULL,
    Details NVARCHAR(500) NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- 4. RECENT-ACTIVITY SAVE POINTS
CREATE TABLE UserSavePoints (
    UserId INT PRIMARY KEY FOREIGN KEY REFERENCES Users(UserId) ON DELETE CASCADE,
    LastPath NVARCHAR(500) NOT NULL,
    LastTicketCode NVARCHAR(20) NULL,
    LastAction NVARCHAR(80) NOT NULL DEFAULT 'Portal',
    UpdatedAt DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- 5. PERSISTENT CUSTOMER & STAFF NOTIFICATIONS
CREATE TABLE Notifications (
    NotificationId INT IDENTITY(1,1) PRIMARY KEY,
    UserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId) ON DELETE CASCADE,
    Title NVARCHAR(150) NOT NULL,
    Message NVARCHAR(500) NOT NULL,
    Category NVARCHAR(40) NOT NULL DEFAULT 'System',
    LinkUrl NVARCHAR(300) NULL,
    IsRead BIT NOT NULL DEFAULT 0,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
);
CREATE INDEX IX_Notifications_User_Read ON Notifications(UserId, IsRead, CreatedAt DESC);
GO

-- 6. STAFF & CUSTOMER CHAT
CREATE TABLE ChatMessages (
    MessageId INT IDENTITY(1,1) PRIMARY KEY,
    SenderUserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    RecipientUserId INT NOT NULL FOREIGN KEY REFERENCES Users(UserId),
    MessageText NVARCHAR(1000) NOT NULL,
    SentAt DATETIME NOT NULL DEFAULT GETDATE(),
    ReadAt DATETIME NULL
);
CREATE INDEX IX_ChatMessages_Conversation ON ChatMessages(SenderUserId, RecipientUserId, SentAt);
CREATE INDEX IX_ChatMessages_Unread ON ChatMessages(RecipientUserId, ReadAt);
GO

-- 7. DEVICE CATALOG TABLE (Only brands & models here can be selected/booked by customers)
CREATE TABLE DeviceCatalog (
    DeviceId INT IDENTITY(1,1) PRIMARY KEY,
    DeviceType NVARCHAR(20) NOT NULL CHECK (DeviceType IN ('Phone', 'Laptop', 'Computer')),
    Brand NVARCHAR(50) NOT NULL,
    ModelName NVARCHAR(120) NOT NULL,
    FullDisplayName AS (Brand + ' ' + ModelName) PERSISTED
);
GO

-- 5. REPAIR SERVICES CATALOG TABLE
CREATE TABLE RepairServices (
    ServiceId INT IDENTITY(1,1) PRIMARY KEY,
    ServiceName NVARCHAR(120) NOT NULL,
    DeviceCategory NVARCHAR(30) NOT NULL CHECK (DeviceCategory IN ('Phone', 'Laptop', 'Computer')),
    BrandScope NVARCHAR(40) NOT NULL DEFAULT 'All',
    Description NVARCHAR(300) NOT NULL,
    BasePrice DECIMAL(10,2) NOT NULL,
    TurnaroundEstimate NVARCHAR(60) NOT NULL,
    WarrantyDays INT NOT NULL DEFAULT 90,
    IsActive BIT NOT NULL DEFAULT 1
);
GO

-- 6. REPAIR TICKETS TABLE
CREATE TABLE RepairTickets (
    TicketId INT IDENTITY(1,1) PRIMARY KEY,
    TicketCode NVARCHAR(20) NOT NULL UNIQUE,
    UserId INT NULL FOREIGN KEY REFERENCES Users(UserId) ON DELETE SET NULL,
    CustomerName NVARCHAR(120) NOT NULL,
    CustomerContact NVARCHAR(150) NOT NULL,
    DeviceType NVARCHAR(30) NOT NULL,
    DeviceModel NVARCHAR(120) NOT NULL,
    ServiceCategory NVARCHAR(120) NOT NULL,
    IssueDescription NVARCHAR(500) NOT NULL,
    PreferredDate NVARCHAR(50) NULL,
    PreferredTime NVARCHAR(50) NULL,
    Status NVARCHAR(40) NOT NULL DEFAULT 'Booked',
    EstimatedTotal DECIMAL(10,2) NOT NULL DEFAULT 0.00,
    TechnicianNotes NVARCHAR(500) NULL,
    QuoteDescription NVARCHAR(250) NULL,
    QuoteAmount DECIMAL(10,2) NOT NULL DEFAULT 0.00,
    QuoteStatus NVARCHAR(30) NOT NULL DEFAULT 'None',
    PaymentMethod NVARCHAR(40) NULL,
    PaymentStatus NVARCHAR(40) NOT NULL DEFAULT 'Unpaid',
    PaymentReference NVARCHAR(150) NULL,
    CashTendered DECIMAL(10,2) NOT NULL DEFAULT 0.00,
    DigitalPaid DECIMAL(10,2) NOT NULL DEFAULT 0.00,
    PaidAt DATETIME NULL,
    CreatedAt DATETIME NOT NULL DEFAULT GETDATE(),
    UpdatedAt DATETIME NOT NULL DEFAULT GETDATE()
);
GO

-- =========================================================================
-- SEED DATA: CUSTOMER & STAFF ACCOUNTS (11-digit numeric phone numbers)
-- =========================================================================
INSERT INTO Users (LastName, FirstName, MiddleName, Email, Phone, Address, StaffPosition, PasswordHash, Role) VALUES
('Rivera', 'Alex', 'Mendoza', 'alex.rivera@example.com', '09175550101', 'Pandi, Bulacan', NULL, '489cd5dbc708c7e541de4d7cd91ce6d0f1613573b7fc5b40d3942ccb9555cf35', 'Customer'),
('Santos', 'Maria', 'Cruz', 'maria.santos@example.com', '09185550102', 'Balagtas, Bulacan', NULL, '489cd5dbc708c7e541de4d7cd91ce6d0f1613573b7fc5b40d3942ccb9555cf35', 'Customer'),
('De Jesus', 'Isidro Renzo', 'Diongson', 'renzo@amrtechhub.com', '09175550199', 'AMR Main Branch', 'Senior Diagnostics Engineer', '8380b5f277100c3b6f7b0b15111c6c6137f1f007891a2e7113b722352c4014d0', 'Staff'),
('Technician', 'AMR', 'Lead', 'staff@amrtechhub.com', '09175550200', 'AMR Main Branch', 'Lead Repair Technician', '8380b5f277100c3b6f7b0b15111c6c6137f1f007891a2e7113b722352c4014d0', 'Staff');
GO

INSERT INTO UserSavePoints (UserId, LastPath, LastTicketCode, LastAction, UpdatedAt)
SELECT UserId,
       CASE WHEN Role = 'Staff' THEN '/Home/StaffInbox' ELSE '/Home/Index' END,
       NULL, 'Account created', CreatedAt
FROM Users;

INSERT INTO Notifications (UserId, Title, Message, Category, LinkUrl)
SELECT UserId, 'Welcome to AMR Tech Hub',
       CASE WHEN Role = 'Staff' THEN 'Your staff workspace is ready for repair tickets and customer messages.'
            ELSE 'Your customer portal is ready. Book a repair and track its progress.' END,
       'Account', CASE WHEN Role = 'Staff' THEN '/Home/StaffInbox' ELSE '/Home/Index' END
FROM Users;
GO

-- =========================================================================
-- SEED DATA: CELLPHONE & LAPTOP DEVICE CATALOG
-- =========================================================================
INSERT INTO DeviceCatalog (DeviceType, Brand, ModelName) VALUES
-- APPLE iPHONES
('Phone', 'Apple', 'iPhone 18 Pro Max'), ('Phone', 'Apple', 'iPhone 18 Pro'), ('Phone', 'Apple', 'iPhone Duo (Foldable)'),
('Phone', 'Apple', 'iPhone 17 Pro Max'), ('Phone', 'Apple', 'iPhone 17 Pro'), ('Phone', 'Apple', 'iPhone 17'), ('Phone', 'Apple', 'iPhone 17e'),
('Phone', 'Apple', 'iPhone 16 Pro Max'), ('Phone', 'Apple', 'iPhone 16 Pro'), ('Phone', 'Apple', 'iPhone 16 Plus'), ('Phone', 'Apple', 'iPhone 16'),
('Phone', 'Apple', 'iPhone 15 Pro Max'), ('Phone', 'Apple', 'iPhone 15 Pro'), ('Phone', 'Apple', 'iPhone 15 Plus'), ('Phone', 'Apple', 'iPhone 15'),
('Phone', 'Apple', 'iPhone 14 Pro Max'), ('Phone', 'Apple', 'iPhone 14 Pro'), ('Phone', 'Apple', 'iPhone 14 Plus'), ('Phone', 'Apple', 'iPhone 14'),
('Phone', 'Apple', 'iPhone 13 Pro Max'), ('Phone', 'Apple', 'iPhone 13 Pro'), ('Phone', 'Apple', 'iPhone 13'), ('Phone', 'Apple', 'iPhone 13 mini'),
('Phone', 'Apple', 'iPhone 12 Pro Max'), ('Phone', 'Apple', 'iPhone 12 Pro'), ('Phone', 'Apple', 'iPhone 12'), ('Phone', 'Apple', 'iPhone 11'),
('Phone', 'Apple', 'iPhone SE (3rd Gen)'),
-- SAMSUNG GALAXY
('Phone', 'Samsung', 'Galaxy S26 Ultra'), ('Phone', 'Samsung', 'Galaxy S26+'), ('Phone', 'Samsung', 'Galaxy S26'), ('Phone', 'Samsung', 'Galaxy S26 FE'),
('Phone', 'Samsung', 'Galaxy S25 Ultra'), ('Phone', 'Samsung', 'Galaxy S25+'), ('Phone', 'Samsung', 'Galaxy S25'),
('Phone', 'Samsung', 'Galaxy S24 Ultra'), ('Phone', 'Samsung', 'Galaxy S24+'), ('Phone', 'Samsung', 'Galaxy S24'), ('Phone', 'Samsung', 'Galaxy S24 FE'),
('Phone', 'Samsung', 'Galaxy S23 Ultra'), ('Phone', 'Samsung', 'Galaxy S22 Ultra'),
('Phone', 'Samsung', 'Galaxy Z Fold 8'), ('Phone', 'Samsung', 'Galaxy Z Flip 8'), ('Phone', 'Samsung', 'Galaxy Z Fold 6'), ('Phone', 'Samsung', 'Galaxy Z Flip 6'),
('Phone', 'Samsung', 'Galaxy A55 5G'), ('Phone', 'Samsung', 'Galaxy A35 5G'), ('Phone', 'Samsung', 'Galaxy A17 5G'), ('Phone', 'Samsung', 'Galaxy A15 5G'),
-- XIAOMI / REDMI / POCO
('Phone', 'Xiaomi', '17 Ultra'), ('Phone', 'Xiaomi', '17 Pro Max'), ('Phone', 'Xiaomi', '14 Ultra'), ('Phone', 'Xiaomi', '14T Pro'),
('Phone', 'Redmi', 'Note 13 Pro+ 5G'), ('Phone', 'Redmi', 'Note 13 Pro'), ('Phone', 'Redmi', 'Note 12 Pro'), ('Phone', 'Redmi', '13C'),
('Phone', 'POCO', 'X8s'), ('Phone', 'POCO', 'F6 Pro'), ('Phone', 'POCO', 'X6 Pro 5G'), ('Phone', 'POCO', 'M6 Pro'),
-- OPPO / REALME / VIVO / ONEPLUS / GOOGLE / HUAWEI / INFINIX / TECNO / HONOR / NOTHING
('Phone', 'OPPO', 'Find X9 Ultra'), ('Phone', 'OPPO', 'Find X8 Ultra'), ('Phone', 'OPPO', 'Reno12 Pro 5G'), ('Phone', 'OPPO', 'A7 Pro 5G'),
('Phone', 'realme', 'GT 6'), ('Phone', 'realme', '12 Pro+ 5G'), ('Phone', 'realme', 'C67'),
('Phone', 'vivo', 'X500'), ('Phone', 'vivo', 'X300 Pro'), ('Phone', 'vivo', 'V30 Pro 5G'), ('Phone', 'vivo', 'Y28'),
('Phone', 'Google', 'Pixel 11 Pro XL'), ('Phone', 'Google', 'Pixel 11 Pro'), ('Phone', 'Google', 'Pixel 11'), ('Phone', 'Google', 'Pixel 10a'), ('Phone', 'Google', 'Pixel 9 Pro XL'),
('Phone', 'OnePlus', '12'), ('Phone', 'OnePlus', '12R'), ('Phone', 'OnePlus', 'Nord 4'),
('Phone', 'Huawei', 'Pura 80 Ultra'), ('Phone', 'Huawei', 'Pura 70 Ultra'), ('Phone', 'Huawei', 'Nova 12s'),
('Phone', 'HONOR', 'Magic8 Pro'), ('Phone', 'HONOR', 'Play20A'),
('Phone', 'Nothing', 'Phone (4a) Pro'), ('Phone', 'Nothing', 'Phone (3)'),
('Phone', 'Infinix', 'GT 20 Pro'), ('Phone', 'Infinix', 'Note 40 Pro+ 5G'),
('Phone', 'TECNO', 'Camon 30 Pro 5G'), ('Phone', 'TECNO', 'POVA 6 Pro 5G'),
('Phone', 'ASUS', 'ROG Phone 8 Pro'), ('Phone', 'ASUS', 'Zenfone 11 Ultra'),

-- APPLE MACBOOKS
('Laptop', 'Apple', 'MacBook Air 13" (M5)'), ('Laptop', 'Apple', 'MacBook Air 15" (M5)'),
('Laptop', 'Apple', 'MacBook Air 13" (M3)'), ('Laptop', 'Apple', 'MacBook Air 13" (M2)'), ('Laptop', 'Apple', 'MacBook Air 13" (M1)'),
('Laptop', 'Apple', 'MacBook Pro 14" (M5)'), ('Laptop', 'Apple', 'MacBook Pro 16" (M5 Max)'),
('Laptop', 'Apple', 'MacBook Pro 14" (M4 / M4 Pro)'), ('Laptop', 'Apple', 'MacBook Pro 16" (M3 Pro / M3 Max)'),
('Laptop', 'Apple', 'MacBook Neo'),
-- ASUS LAPTOPS
('Laptop', 'ASUS', 'Zenbook A14'), ('Laptop', 'ASUS', 'Zenbook A16'), ('Laptop', 'ASUS', 'Zenbook 14 OLED'), ('Laptop', 'ASUS', 'Zenbook Duo'),
('Laptop', 'ASUS', 'ROG Zephyrus G14'), ('Laptop', 'ASUS', 'ROG Zephyrus G16'), ('Laptop', 'ASUS', 'ROG Strix G16'), ('Laptop', 'ASUS', 'ROG Strix SCAR 18'),
('Laptop', 'ASUS', 'TUF Gaming A15'), ('Laptop', 'ASUS', 'TUF Gaming F15'),
('Laptop', 'ASUS', 'Vivobook 15'), ('Laptop', 'ASUS', 'Vivobook S 14 OLED'), ('Laptop', 'ASUS', 'ProArt PZ14'), ('Laptop', 'ASUS', 'ExpertBook Ultra'),
-- LENOVO LAPTOPS
('Laptop', 'Lenovo', 'Legion Pro 5i'), ('Laptop', 'Lenovo', 'Legion Slim 5'), ('Laptop', 'Lenovo', 'Legion 7i'),
('Laptop', 'Lenovo', 'LOQ 15IRX9'), ('Laptop', 'Lenovo', 'IdeaPad Slim 5'), ('Laptop', 'Lenovo', 'IdeaPad Gaming 3'),
('Laptop', 'Lenovo', 'ThinkPad X1 Carbon Gen 14'), ('Laptop', 'Lenovo', 'ThinkPad T14 Gen 5'), ('Laptop', 'Lenovo', 'Yoga Slim 7i Ultra'), ('Laptop', 'Lenovo', 'Yoga 7i 2-in-1'),
-- ACER LAPTOPS
('Laptop', 'Acer', 'Predator Helios Neo 16'), ('Laptop', 'Acer', 'Predator Helios 18'),
('Laptop', 'Acer', 'Nitro V 15'), ('Laptop', 'Acer', 'Nitro 5'),
('Laptop', 'Acer', 'Swift Edge 14 AI'), ('Laptop', 'Acer', 'Swift 16 AI'), ('Laptop', 'Acer', 'Aspire 5'), ('Laptop', 'Acer', 'Aspire Go 16'),
-- HP LAPTOPS
('Laptop', 'HP', 'OmniBook Ultra 14'), ('Laptop', 'HP', 'OmniBook 5 14'), ('Laptop', 'HP', 'OmniBook 3 16'),
('Laptop', 'HP', 'Victus 15'), ('Laptop', 'HP', 'Victus 16'), ('Laptop', 'HP', 'OMEN 16'),
('Laptop', 'HP', 'Pavilion 15'), ('Laptop', 'HP', 'Envy x360 14'), ('Laptop', 'HP', 'Spectre x360 14'), ('Laptop', 'HP', 'EliteBook 840 G10'),
-- DELL & ALIENWARE LAPTOPS
('Laptop', 'Dell', 'XPS 13 (2026)'), ('Laptop', 'Dell', 'XPS 14 (2026)'), ('Laptop', 'Dell', 'XPS 15 (9530)'), ('Laptop', 'Dell', 'XPS 16'),
('Laptop', 'Dell', 'Dell 14S'), ('Laptop', 'Dell', 'Dell 16S'), ('Laptop', 'Dell', 'Inspiron 15 3530'), ('Laptop', 'Dell', 'Latitude 5440'), ('Laptop', 'Dell', 'G15 Gaming Laptop'),
('Laptop', 'Alienware', 'm16 R2'), ('Laptop', 'Alienware', 'x16 R2'),
-- MSI / RAZER / MICROSOFT / HUAWEI / GIGABYTE / LG
('Laptop', 'MSI', 'Katana 15 HX'), ('Laptop', 'MSI', 'Cyborg 15'), ('Laptop', 'MSI', 'Stealth 16 AI Studio'), ('Laptop', 'MSI', 'Raider 16 Max HX'), ('Laptop', 'MSI', 'Prestige 14 Flip AI+'),
('Laptop', 'Razer', 'Blade 14'), ('Laptop', 'Razer', 'Blade 15'), ('Laptop', 'Razer', 'Blade 16'),
('Laptop', 'Microsoft', 'Surface Laptop 7 (Copilot+ PC)'), ('Laptop', 'Microsoft', 'Surface Pro 11'), ('Laptop', 'Microsoft', 'Surface Laptop 5'),
('Laptop', 'Huawei', 'MateBook D 14'), ('Laptop', 'Huawei', 'MateBook X Pro'),
('Laptop', 'LG', 'gram Pro 17'), ('Laptop', 'LG', 'gram Pro 2-in-1 16'),
('Laptop', 'Gigabyte', 'G5 KF'), ('Laptop', 'Gigabyte', 'AORUS 15'),
-- DESKTOP COMPUTERS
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
('Computer', 'Custom Build', 'ATX Desktop PC'), ('Computer', 'Custom Build', 'Mini-ITX Desktop PC');
GO

-- =========================================================================
-- SEED DATA: BRAND- & DEVICE-SPECIFIC REPAIR SERVICES CATALOG
-- =========================================================================
INSERT INTO RepairServices (ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays, IsActive) VALUES
-- SAMSUNG PHONE SERVICES
('Samsung Super AMOLED / PLS Display Replacement', 'Phone', 'Samsung', 'Genuine-grade Samsung Galaxy display assembly replacement with touch & fingerprint calibration.', 4500.00, 'Same-day (2 hrs)', 90, 1),
('Samsung Galaxy Original Battery Replacement', 'Phone', 'Samsung', 'Zero-cycle Samsung Li-Ion battery swap with fast-charging health verification.', 1850.00, 'Under 1 hr', 180, 1),
('Samsung USB-C Charging Board & Flex Repair', 'Phone', 'Samsung', 'Samsung Super Fast Charging USB-C sub-board replacement and moisture sensor reset.', 1450.00, '1-2 hrs', 90, 1),
('Samsung Galaxy Back Glass & Camera Lens Repair', 'Phone', 'Samsung', 'OEM Samsung rear glass panel replacement with factory adhesive reseal.', 2200.00, '2 hrs', 90, 1),
('Samsung Ultrasonic Water & Board Recovery', 'Phone', 'Samsung', 'Board-level ultrasonic cleaning and corrosion removal for Samsung Galaxy devices.', 3500.00, '24-48 hrs', 60, 1),

-- APPLE iPHONE SERVICES
('iPhone Super Retina OLED / LCD Screen Replacement', 'Phone', 'Apple', 'OEM-spec iPhone display replacement with TrueTone programming and Face ID alignment.', 5200.00, 'Same-day (2 hrs)', 90, 1),
('iPhone High-Capacity Battery Swap', 'Phone', 'Apple', 'Zero-cycle iPhone battery installation with fresh waterproof gasket seal.', 2100.00, 'Under 1 hr', 180, 1),
('iPhone Lightning / USB-C Port Assembly Repair', 'Phone', 'Apple', 'Complete iPhone charging port & microphone flex replacement.', 1650.00, '1-2 hrs', 90, 1),
('iPhone Back Glass & Sapphire Camera Lens Repair', 'Phone', 'Apple', 'Precision laser back-glass restoration and iPhone camera lens replacement.', 2600.00, '2-3 hrs', 90, 1),
('iPhone Liquid Damage Logic Board Recovery', 'Phone', 'Apple', 'Ultrasonic logic board cleaning and micro-soldering rescue for iPhones.', 3900.00, '24-48 hrs', 60, 1),

-- OTHER ANDROID PHONE SERVICES
('Android OLED / IPS Screen Assembly Replacement', 'Phone', 'Android', 'OEM-grade display panel replacement for Xiaomi, OPPO, vivo, realme, POCO, Google Pixel & HONOR.', 3600.00, 'Same-day (2 hrs)', 90, 1),
('Android Fast-Charge Battery Replacement', 'Phone', 'Android', 'High-density replacement battery installation for Android smartphones.', 1550.00, 'Under 1 hr', 180, 1),
('Android USB-C Charging Port & Sub-Board Repair', 'Phone', 'Android', 'Charging port replacement and fast-charge IC diagnostic for Android phones.', 1250.00, '1-2 hrs', 90, 1),
('Android Back Cover & Camera Glass Replacement', 'Phone', 'Android', 'Rear housing cover and rear camera lens restoration.', 1450.00, '1-2 hrs', 90, 1),

-- LAPTOP SERVICES
('Laptop IPS / OLED Display & Hinge Assembly Repair', 'Laptop', 'All', 'Full laptop LCD/OLED panel replacement and reinforced chassis hinge alignment.', 7800.00, '1-2 business days', 90, 1),
('Laptop Battery & Thermal Repasting Service', 'Laptop', 'All', 'OEM laptop battery replacement plus dual-fan dust cleaning and Thermal Grizzly repaste.', 2800.00, 'Same-day (3 hrs)', 180, 1),
('Laptop Keyboard & Trackpad Module Replacement', 'Laptop', 'All', 'Backlit top-case keyboard assembly and precision trackpad calibration.', 4200.00, '1 business day', 90, 1),
('Laptop NVMe SSD Upgrade & OS Data Migration', 'Laptop', 'All', 'High-speed NVMe SSD upgrade with bit-for-bit Windows/macOS cloning.', 3200.00, '2-3 hrs', 365, 1),
('Laptop Motherboard & DC Power Jack Micro-Soldering', 'Laptop', 'All', 'Charging IC, MOSFET, and USB-C/DC-in power port board-level repair.', 5500.00, '2-3 business days', 90, 1),

-- DESKTOP COMPUTER PARTS & SOFTWARE SERVICES
('Desktop Motherboard Diagnostic & Repair', 'Computer', 'All', 'Board-level diagnostics, capacitor and VRM repair, and POST verification for desktop PCs.', 3500.00, '2-3 business days', 60, 1),
('CPU / Processor Replacement & Socket Repair', 'Computer', 'All', 'Processor replacement, bent-pin socket repair, and thermal paste renewal with burn-in testing.', 2800.00, '1 business day', 90, 1),
('RAM / Memory Module Upgrade & Replacement', 'Computer', 'All', 'Memory module replacement or capacity upgrade with full stability and speed testing.', 1200.00, '1-2 hrs', 180, 1),
('Graphics Card (GPU) Replacement & Repair', 'Computer', 'All', 'GPU replacement, fan and thermal pad service, and driver validation with stress testing.', 4500.00, '1 business day', 90, 1),
('Power Supply Unit (PSU) Replacement', 'Computer', 'All', 'Certified PSU replacement with voltage, load, and protection-circuit testing.', 2200.00, 'Same-day (2 hrs)', 180, 1),
('SSD / HDD Installation & Data Transfer', 'Computer', 'All', 'Drive installation or upgrade with bit-for-bit data cloning and health check.', 1800.00, '2-3 hrs', 180, 1),
('Desktop Cooling & Fan Cleaning Service', 'Computer', 'All', 'Full dust cleanup, fan lubrication, heatsink cleaning, and temperature benchmarking.', 1000.00, 'Same-day (2 hrs)', 90, 1),
('CMOS Battery & BIOS Reset / Configuration', 'Computer', 'All', 'CMOS battery replacement, BIOS reset, boot order setup, and clock verification.', 900.00, '1-2 hrs', 180, 1),
('Case Ports & Front Panel Cable Repair', 'Computer', 'All', 'USB, audio, and power-button front panel cable repair or replacement.', 1600.00, '1 business day', 90, 1),
('Operating System Installation (Windows / macOS)', 'Computer', 'All', 'Clean Windows 11 or macOS install with activation check, updates, and essential apps.', 1200.00, '2-3 hrs', 30, 1),
('Driver Installation & System Updates', 'Computer', 'All', 'Chipset, GPU, audio, and network driver updates plus full Windows update pass.', 800.00, '1-2 hrs', 30, 1),
('Virus & Malware Removal / System Cleanup', 'Computer', 'All', 'Full malware scan and removal, junk cleanup, and startup optimization.', 1000.00, '2-3 hrs', 30, 1),
('Data Backup & Recovery Service', 'Computer', 'All', 'Full drive backup or file recovery from failing storage with verified copies.', 2000.00, '1-2 business days', 30, 1),
('Wi-Fi / Network Card Repair & Setup', 'Computer', 'All', 'Wi-Fi adapter or LAN port repair with driver setup and connection testing.', 1300.00, '1-2 hrs', 90, 1);
GO

-- =========================================================================
-- SEED DATA: SAMPLE REPAIR TICKETS & INITIAL AUDIT LOG
-- =========================================================================
INSERT INTO RepairTickets (
    TicketCode, UserId, CustomerName, CustomerContact, DeviceType, DeviceModel,
    ServiceCategory, IssueDescription, PreferredDate, PreferredTime,
    Status, EstimatedTotal, TechnicianNotes, QuoteDescription, QuoteAmount, QuoteStatus,
    PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt
) VALUES
(
    'AMR-1042', 1, 'Alex Mendoza Rivera', 'alex.rivera@example.com', 'Phone', 'Apple iPhone 14 Pro',
    'iPhone Super Retina OLED / LCD Screen Replacement', 'Cracked front glass after drop; OLED still displays but touch flickers on right edge.',
    '2026-11-30', '10:00 AM', 'Completed', 5200.00,
    'OLED screen replacement finished, TrueTone calibrated, and waterproof seal tested. Ready for customer payment.',
    NULL, 0.00, 'None',
    NULL, 'Unpaid', NULL, 0.00, 0.00, NULL
),
(
    'AMR-1043', 1, 'Alex Mendoza Rivera', 'alex.rivera@example.com', 'Laptop', 'ASUS ROG Zephyrus G14',
    'Laptop Battery & Thermal Repasting Service', 'Laptop thermal throttles during gaming and battery drains within 45 minutes.',
    '2026-12-01', '02:00 PM', 'In Repair', 2800.00,
    'Dual-fan dust cleaning done; noticed dried VRM thermal pads.',
    'High-Conductivity VRM Thermal Putty Upgrade', 450.00, 'Pending',
    NULL, 'Unpaid', NULL, 0.00, 0.00, NULL
),
(
    'AMR-1044', 2, 'Maria Cruz Santos', 'maria.santos@example.com', 'Laptop', 'Apple MacBook Air 13" (M2)',
    'Laptop IPS / OLED Display & Hinge Assembly Repair', 'Display backlight flickers when lid opens past 90 degrees.',
    '2026-11-29', '11:30 AM', 'Completed', 7800.00,
    'Replaced display flex assembly and calibrated TrueTone sensor.',
    NULL, 0.00, 'None',
    'E-Wallet', 'Paid', 'GCash Ref #901847261523', 0.00, 7800.00, GETDATE()
);
GO

INSERT INTO AuditLogs (ActorUserId, ActorName, ActorRole, ActionType, TargetEntity, TargetReference, Details) VALUES
(3, 'Isidro Renzo Diongson De Jesus', 'Staff', 'System Initialized', 'Database', 'AMRTechHubDB', 'Initialized AMRTechHubDB with structured user names, 11-digit phone validation, device catalog, and audit logging.');
GO
