# AMR Tech Hub — Entity Relationship Diagram

Database: PostgreSQL (Supabase) · 9 tables · created automatically on first app start.

```mermaid
erDiagram
    Users {
        int        UserId            PK "identity"
        varchar    LastName          "required, letters/spaces"
        varchar    FirstName         "required, letters/spaces"
        varchar    MiddleName        "optional"
        text       FullName          "GENERATED ALWAYS AS STORED"
        varchar    Email             UK "unique, case-insensitive lookup"
        varchar    Phone             "11 numeric digits"
        varchar    Address
        varchar    StaffPosition     "staff only"
        varchar    PasswordHash      "PBKDF2 (legacy SHA-256 upgraded on login)"
        varchar    Role              "CHECK: Customer | Staff"
        boolean    IsActive          "soft delete flag"
        timestamp  LastLoginAt
        timestamp  DeletedAt
        int        DeletedByStaffId  "audit of who archived"
        varchar    DeletedByStaffName
        timestamp  LastRecoveredAt
        timestamp  CreatedAt
    }

    LoginHistory {
        int        LogId             PK
        int        UserId            "set on successful match"
        varchar    AttemptedEmail
        varchar    RoleSelected
        varchar    LoginStatus       "Success | Failed | Registered | PasswordReset | AccountRecovered"
        timestamp  LoginTime
    }

    AuditLogs {
        int        AuditId           PK
        int        ActorUserId       "who performed the action"
        varchar    ActorName
        varchar    ActorRole
        varchar    ActionType        "e.g. Repair Booked, Payment Verified"
        varchar    TargetEntity      "e.g. RepairTicket, Account"
        varchar    TargetReference   "e.g. AMR-1042"
        varchar    Details
        timestamp  CreatedAt
    }

    DeviceCatalog {
        int        DeviceId          PK
        varchar    DeviceType        "CHECK: Phone | Laptop | Computer"
        varchar    Brand
        varchar    ModelName
        text       FullDisplayName   "GENERATED = Brand || ' ' || ModelName"
    }

    RepairServices {
        int        ServiceId         PK
        varchar    ServiceName
        varchar    DeviceCategory    "CHECK: Phone | Laptop | Computer"
        varchar    BrandScope        "All | Apple | Samsung | Android ..."
        varchar    Description
        decimal    BasePrice
        varchar    TurnaroundEstimate
        int        WarrantyDays
        boolean    IsActive
    }

    RepairTickets {
        int        TicketId          PK
        varchar    TicketCode        UK "AMR-####"
        int        UserId            "nullable (walk-in guests allowed)"
        varchar    CustomerName
        varchar    CustomerContact   "email or 11-digit phone"
        varchar    DeviceType
        varchar    DeviceModel       "snapshot from DeviceCatalog"
        varchar    ServiceCategory   "snapshot from RepairServices"
        varchar    IssueDescription
        varchar    PreferredDate
        varchar    PreferredTime
        varchar    Status            "Booked | In Repair | Completed | Cancelled"
        decimal    EstimatedTotal    "base + approved add-on quotes"
        varchar    TechnicianNotes   "append-only timeline"
        varchar    QuoteDescription  "mid-repair add-on quote"
        decimal    QuoteAmount
        varchar    QuoteStatus       "None | Pending | Approved | Declined"
        varchar    PaymentMethod     "Cash | E-Wallet | Debit Card (combinable)"
        varchar    PaymentStatus     "Unpaid | Incomplete Payment | Pending Cash Verification | Paid"
        varchar    PaymentReference
        decimal    CashTendered
        decimal    DigitalPaid
        timestamp  PaidAt
        timestamp  CreatedAt
        timestamp  UpdatedAt
    }

    UserSavePoints {
        int        UserId            PK "1:1 with Users"
        varchar    LastPath          "resume-where-you-left-off URL"
        varchar    LastTicketCode
        varchar    LastAction
        timestamp  UpdatedAt
    }

    Notifications {
        int        NotificationId    PK
        int        UserId            "recipient"
        varchar    Title
        varchar    Message
        varchar    Category          "Booking | Payment | Chat | Account ..."
        varchar    LinkUrl           "deep link"
        boolean    IsRead
        timestamp  CreatedAt
    }

    ChatMessages {
        int        MessageId         PK
        int        SenderUserId      "customer or staff"
        int        RecipientUserId   "the opposite role"
        varchar    MessageText
        timestamp  SentAt
        timestamp  ReadAt            "null = unread badge"
    }

    %% Enforced foreign keys
    Users ||--o| UserSavePoints : "resumes with (1:0..1, CASCADE)"
    Users ||--o{ Notifications : "receives (CASCADE)"
    Users ||--o{ ChatMessages : "sends"
    Users ||--o{ ChatMessages : "receives"

    %% Logical references (no FK constraint; kept by application rules)
    Users |o..o{ RepairTickets : "books (UserId nullable)"
    Users |o..o{ LoginHistory : "attempted by (UserId nullable)"
    Users |o..o{ AuditLogs : "performs (ActorUserId nullable)"
    DeviceCatalog ||..o{ RepairTickets : "model snapshot by DeviceType + FullDisplayName"
    RepairServices ||..o{ RepairTickets : "service snapshot by ServiceName"
```

## Relationship notes

| Relationship | Cardinality | Enforcement |
|---|---|---|
| Users → UserSavePoints | 1 : 0..1 | FK, `ON DELETE CASCADE` |
| Users → Notifications | 1 : 0..* | FK, `ON DELETE CASCADE` |
| Users → ChatMessages (sender) | 1 : 0..* | FK |
| Users → ChatMessages (recipient) | 1 : 0..* | FK |
| Users → RepairTickets | 1 : 0..* | Logical only — `UserId` is nullable so walk-in customers can book |
| Users → LoginHistory / AuditLogs | 1 : 0..* | Logical only — rows survive account deletion for the audit trail |
| DeviceCatalog → RepairTickets | 1 : 0..* | Denormalized snapshot: tickets keep the model text even if the catalog changes |
| RepairServices → RepairTickets | 1 : 0..* | Denormalized snapshot: price at booking time is preserved |

## Design decisions

- **Account deletion is a soft delete.** `Users.IsActive = FALSE` plus `DeletedAt/DeletedByStaffId` keeps tickets, payments, chat, and audit history intact; recovery is `IsActive = TRUE` and `LastRecoveredAt`.
- **Generated names.** `Users.FullName` and `DeviceCatalog.FullDisplayName` are generated columns, so the display name can never drift from the parts.
- **Role-scoped chat.** A message is valid only between one `Customer` and one `Staff` user (enforced in application logic in `SendChatMessage`).
- **Payment model.** Partial payments accumulate `CashTendered` + `DigitalPaid`; `PaymentStatus` moves `Unpaid → Incomplete Payment → Pending Cash Verification → Paid`.
- **Quotes.** Staff add-ons store `QuoteDescription/QuoteAmount`; customer approval adds the amount to `EstimatedTotal`.
- **Indexes.** Tickets by `UpdatedAt`, `Status`, `UserId`, `CustomerContact`; audit/log tables by time; notifications by `(UserId, IsRead, CreatedAt)`; chat by conversation and unread.
