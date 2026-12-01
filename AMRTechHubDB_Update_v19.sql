SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- AMR Tech Hub v19 non-destructive update.
-- Run against an existing AMRTechHubDB. Accounts, tickets, payments, chat, and activity are preserved.

USE AMRTechHubDB;
GO

IF COL_LENGTH('dbo.Users', 'IsActive') IS NULL
    ALTER TABLE dbo.Users ADD IsActive BIT NOT NULL DEFAULT 1;
IF COL_LENGTH('dbo.Users', 'DeletedAt') IS NULL
    ALTER TABLE dbo.Users ADD DeletedAt DATETIME NULL;
IF COL_LENGTH('dbo.Users', 'DeletedByStaffId') IS NULL
    ALTER TABLE dbo.Users ADD DeletedByStaffId INT NULL;
IF COL_LENGTH('dbo.Users', 'DeletedByStaffName') IS NULL
    ALTER TABLE dbo.Users ADD DeletedByStaffName NVARCHAR(120) NULL;
IF COL_LENGTH('dbo.Users', 'LastRecoveredAt') IS NULL
    ALTER TABLE dbo.Users ADD LastRecoveredAt DATETIME NULL;
GO

IF COL_LENGTH('dbo.RepairTickets', 'CashTendered') IS NULL
    ALTER TABLE dbo.RepairTickets ADD CashTendered DECIMAL(10,2) NOT NULL DEFAULT 0.00;

IF COL_LENGTH('dbo.RepairTickets', 'DigitalPaid') IS NULL
    ALTER TABLE dbo.RepairTickets ADD DigitalPaid DECIMAL(10,2) NOT NULL DEFAULT 0.00;
GO

IF EXISTS (SELECT 1 FROM dbo.RepairTickets
           WHERE PaymentStatus = 'Paid' AND PaymentMethod = 'E-Wallet'
             AND DigitalPaid = 0)
BEGIN
    UPDATE dbo.RepairTickets
    SET DigitalPaid = EstimatedTotal,
        CashTendered = 0
    WHERE PaymentStatus = 'Paid' AND PaymentMethod = 'E-Wallet'
      AND DigitalPaid = 0;
END;

IF EXISTS (SELECT 1 FROM dbo.RepairTickets
           WHERE PaymentStatus = 'Paid' AND PaymentMethod LIKE '%+%'
             AND DigitalPaid = 0 AND CashTendered = EstimatedTotal
             AND (PaymentMethod LIKE '%E-Wallet%' OR PaymentMethod LIKE '%Debit Card%')
             AND NOT (PaymentMethod LIKE '%Cash%' AND PaymentMethod LIKE '%E-Wallet%')
             AND NOT (PaymentMethod LIKE '%Cash%' AND PaymentMethod LIKE '%Debit Card%'))
BEGIN
    UPDATE dbo.RepairTickets
    SET DigitalPaid = EstimatedTotal,
        CashTendered = 0
    WHERE PaymentStatus = 'Paid' AND PaymentMethod LIKE '%+%'
      AND DigitalPaid = 0 AND CashTendered = EstimatedTotal
      AND (PaymentMethod LIKE '%E-Wallet%' OR PaymentMethod LIKE '%Debit Card%')
      AND NOT (PaymentMethod LIKE '%Cash%' AND PaymentMethod LIKE '%E-Wallet%')
      AND NOT (PaymentMethod LIKE '%Cash%' AND PaymentMethod LIKE '%Debit Card%');
END;

UPDATE dbo.RepairTickets
SET PaymentStatus = 'Incomplete Payment'
WHERE PaymentStatus = 'Incomplete Cash Payment';
GO

IF OBJECT_ID('dbo.UserSavePoints', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserSavePoints (
        UserId INT PRIMARY KEY FOREIGN KEY REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        LastPath NVARCHAR(500) NOT NULL,
        LastTicketCode NVARCHAR(20) NULL,
        LastAction NVARCHAR(80) NOT NULL DEFAULT 'Portal',
        UpdatedAt DATETIME NOT NULL DEFAULT GETDATE()
    );
END;

IF OBJECT_ID('dbo.Notifications', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Notifications (
        NotificationId INT IDENTITY(1,1) PRIMARY KEY,
        UserId INT NOT NULL FOREIGN KEY REFERENCES dbo.Users(UserId) ON DELETE CASCADE,
        Title NVARCHAR(150) NOT NULL,
        Message NVARCHAR(500) NOT NULL,
        Category NVARCHAR(40) NOT NULL DEFAULT 'System',
        LinkUrl NVARCHAR(300) NULL,
        IsRead BIT NOT NULL DEFAULT 0,
        CreatedAt DATETIME NOT NULL DEFAULT GETDATE()
    );

    CREATE INDEX IX_Notifications_User_Read ON dbo.Notifications(UserId, IsRead, CreatedAt DESC);
END;

IF OBJECT_ID('dbo.ChatMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChatMessages (
        MessageId INT IDENTITY(1,1) PRIMARY KEY,
        SenderUserId INT NOT NULL FOREIGN KEY REFERENCES dbo.Users(UserId),
        RecipientUserId INT NOT NULL FOREIGN KEY REFERENCES dbo.Users(UserId),
        MessageText NVARCHAR(1000) NOT NULL,
        SentAt DATETIME NOT NULL DEFAULT GETDATE(),
        ReadAt DATETIME NULL
    );

    CREATE INDEX IX_ChatMessages_Conversation ON dbo.ChatMessages(SenderUserId, RecipientUserId, SentAt);
    CREATE INDEX IX_ChatMessages_Unread ON dbo.ChatMessages(RecipientUserId, ReadAt);
END;
GO

INSERT INTO dbo.UserSavePoints (UserId, LastPath, LastTicketCode, LastAction, UpdatedAt)
SELECT u.UserId,
       CASE WHEN u.Role = 'Staff' THEN '/Home/StaffInbox' ELSE '/Home/Index' END,
       NULL, 'Account created', u.CreatedAt
FROM dbo.Users u
WHERE NOT EXISTS (SELECT 1 FROM dbo.UserSavePoints s WHERE s.UserId = u.UserId);
GO

INSERT INTO dbo.Notifications (UserId, Title, Message, Category, LinkUrl, IsRead, CreatedAt)
SELECT u.UserId,
       'Welcome to AMR Tech Hub v19',
       'You can now receive repair, payment, account, and staff updates here. Open Chat to contact AMR staff.',
       'System', '/Home/Index', 0, u.CreatedAt
FROM dbo.Users u
WHERE NOT EXISTS (SELECT 1 FROM dbo.Notifications n WHERE n.UserId = u.UserId);
GO
