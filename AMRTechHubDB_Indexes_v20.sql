/* AMR Tech Hub - performance indexes (idempotent, safe to re-run).
   The application also applies these automatically at startup through
   DatabaseHelper.EnsureDatabaseInitialized(); this script is for manual use. */
USE AMRTechHubDB;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RepairTickets_UpdatedAt' AND object_id = OBJECT_ID('dbo.RepairTickets'))
    CREATE INDEX IX_RepairTickets_UpdatedAt ON dbo.RepairTickets(UpdatedAt DESC, TicketId DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RepairTickets_Status' AND object_id = OBJECT_ID('dbo.RepairTickets'))
    CREATE INDEX IX_RepairTickets_Status ON dbo.RepairTickets(Status, UpdatedAt DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RepairTickets_User' AND object_id = OBJECT_ID('dbo.RepairTickets'))
    CREATE INDEX IX_RepairTickets_User ON dbo.RepairTickets(UserId, UpdatedAt DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RepairTickets_Contact' AND object_id = OBJECT_ID('dbo.RepairTickets'))
    CREATE INDEX IX_RepairTickets_Contact ON dbo.RepairTickets(CustomerContact);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_CreatedAt' AND object_id = OBJECT_ID('dbo.AuditLogs'))
    CREATE INDEX IX_AuditLogs_CreatedAt ON dbo.AuditLogs(CreatedAt DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_Actor' AND object_id = OBJECT_ID('dbo.AuditLogs'))
    CREATE INDEX IX_AuditLogs_Actor ON dbo.AuditLogs(ActorUserId, CreatedAt DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_LoginHistory_LoginTime' AND object_id = OBJECT_ID('dbo.LoginHistory'))
    CREATE INDEX IX_LoginHistory_LoginTime ON dbo.LoginHistory(LoginTime DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Notifications_User_Read' AND object_id = OBJECT_ID('dbo.Notifications'))
    CREATE INDEX IX_Notifications_User_Read ON dbo.Notifications(UserId, IsRead, CreatedAt DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ChatMessages_Conversation' AND object_id = OBJECT_ID('dbo.ChatMessages'))
    CREATE INDEX IX_ChatMessages_Conversation ON dbo.ChatMessages(SenderUserId, RecipientUserId, SentAt);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ChatMessages_Unread' AND object_id = OBJECT_ID('dbo.ChatMessages'))
    CREATE INDEX IX_ChatMessages_Unread ON dbo.ChatMessages(RecipientUserId, ReadAt);
GO
