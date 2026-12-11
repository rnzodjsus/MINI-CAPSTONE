# AMR Tech Hub — Entity Relationship Diagram

Database: PostgreSQL (Supabase) · 15 tables · created automatically on first app start.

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
        varchar    Role              "CHECK: Customer | Staff | Admin | Courier"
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
        int        UserId            "nullable -> Users (set on successful match)"
        varchar    AttemptedEmail
        varchar    RoleSelected
        varchar    LoginStatus       "Success | Failed | Registered | PasswordReset"
        timestamp  LoginTime
    }

    AuditLogs {
        int        AuditId           PK
        int        ActorUserId       "nullable, logical -> Users"
        varchar    ActorName
        varchar    ActorRole
        varchar    ActionType        "e.g. Repair Booked, Payment Verified"
        varchar    TargetEntity      "e.g. RepairTicket, Account, InventoryPart"
        varchar    TargetReference   "e.g. AMR-1042, MAT-000123"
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
        varchar    Status            "Booked | Diagnostics | In Repair | Ready for Pickup | Completed | Cancelled"
        decimal    EstimatedTotal    "base + approved add-on quotes"
        varchar    TechnicianNotes   "append-only timeline"
        varchar    QuoteDescription  "mid-repair add-on quote"
        decimal    QuoteAmount
        varchar    QuoteStatus       "None | Pending | Approved | Declined"
        varchar    PaymentPreference "Pay after repair | Advance – GCash | Advance – Bank Transfer | Advance – Cash at counter"
        varchar    IntakeChannel     "Booking | Walk-in"
        varchar    PaymentMethod     "Cash | E-Wallet | Debit Card | Bank Transfer (combinable)"
        varchar    PaymentStatus     "Unpaid | Incomplete Payment | Pending Cash Verification | Paid in Advance | Paid"
        varchar    PaymentReference
        decimal    CashTendered
        decimal    DigitalPaid
        timestamp  PaidAt
        varchar    PayToken          "payment-link token (customer tracking)"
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
        int        UserId            "recipient -> Users"
        varchar    Title
        varchar    Message
        varchar    Category          "Booking | Payment | Chat | Repair Update | Account | System"
        varchar    LinkUrl           "deep link"
        boolean    IsRead
        timestamp  CreatedAt
    }

    ChatMessages {
        int        MessageId         PK
        int        SenderUserId      "customer or staff -> Users"
        int        RecipientUserId   "the opposite role -> Users"
        varchar    MessageText
        timestamp  SentAt
        timestamp  ReadAt            "null = unread badge"
    }

    ChatAttachments {
        int        AttachmentId      PK
        int        MessageId         "-> ChatMessages (CASCADE)"
        varchar    FileName
        varchar    ContentType       "image/* up to 10 MB"
        int        SizeBytes
        bytea      Data              "stored inline"
        timestamp  CreatedAt
    }

    OrderReviews {
        int        ReviewId          PK
        int        TicketId          "FK, UNIQUE -> RepairTickets (CASCADE)"
        varchar    TicketCode
        int        UserId            "nullable, logical -> Users"
        varchar    CustomerName
        smallint   Rating            "1-5 stars"
        varchar    Comment
        timestamp  CreatedAt
    }

    CourierProfiles {
        int        UserId            PK "1:1 with Users (CASCADE)"
        varchar    VehicleType       "Motorcycle ..."
        varchar    PlateNumber
        varchar    ServiceArea       "e.g. Pandi, Bulacan"
        boolean    IsAvailable
        int        CompletedRides
        numeric    Rating
        timestamp  CreatedAt
    }

    Deliveries {
        int        DeliveryId        PK
        int        TicketId          "-> RepairTickets (CASCADE)"
        varchar    TicketCode
        int        CourierUserId     "nullable -> Users"
        varchar    Mode              "CHECK: Pickup | Walk-in | Return"
        varchar    PickupAddress
        varchar    PickupContact
        varchar    PickupNotes
        varchar    PreferredPickupDate
        varchar    PreferredPickupTime
        varchar    Status            "Pending Approval | Awaiting Courier | Assigned | Accepted | Picked Up | Delivered | Cancelled"
        decimal    Fee               "Lokomove rider fee, e.g. 99.00"
        varchar    CollectionMethod
        decimal    CollectionAmount
        varchar    DeclineReason
        timestamp  AssignedAt
        timestamp  AcceptedAt
        timestamp  PickedUpAt
        timestamp  DeliveredAt
        timestamp  CreatedAt
        timestamp  UpdatedAt
    }

    InventoryParts {
        int        PartId            PK
        varchar    PartName
        varchar    Category          "Display | Battery | Charging ..."
        varchar    DeviceType        "CHECK: Phone | Laptop | Computer | Universal"
        varchar    Brand
        varchar    CompatibleModels
        int        QuantityInStock   "CHECK >= 0"
        int        ReorderLevel      "CHECK >= 0"
        decimal    UnitCost
        varchar    Supplier
        varchar    StorageLocation
        varchar    Notes
        boolean    IsActive
        timestamp  CreatedAt
        timestamp  UpdatedAt
    }

    InventoryMovements {
        int        MovementId        PK
        int        PartId            "-> InventoryParts (CASCADE)"
        int        ChangeQty         "signed +/-"
        int        BalanceAfter
        varchar    Reason            "Restock | Used on repair | Damaged or lost | Correction | Initial stock"
        varchar    Notes
        varchar    ActorName
        timestamp  CreatedAt
    }

    %% Enforced foreign keys
    Users ||--o| UserSavePoints : "has save point (CASCADE)"
    Users ||--o{ Notifications : "receives (CASCADE)"
    Users ||--o{ ChatMessages : "sends"
    Users ||--o{ ChatMessages : "receives"
    Users ||--o| CourierProfiles : "rider profile (CASCADE)"
    Users |o--o{ Deliveries : "courier assigned (nullable)"
    RepairTickets ||--o{ Deliveries : "pickup / return legs (CASCADE)"
    RepairTickets ||--o| OrderReviews : "one review per ticket (CASCADE)"
    ChatMessages ||--o{ ChatAttachments : "attachments (CASCADE)"
    InventoryParts ||--o{ InventoryMovements : "stock movements (CASCADE)"

    %% Logical references (no FK constraint; kept by application rules)
    Users |o..o{ RepairTickets : "books (UserId nullable)"
    Users |o..o{ LoginHistory : "attempted by (UserId nullable)"
    Users |o..o{ AuditLogs : "performs (ActorUserId nullable)"
    Users |o..o{ OrderReviews : "writes (UserId nullable)"
    DeviceCatalog ||..o{ RepairTickets : "model snapshot by DeviceType + FullDisplayName"
    RepairServices ||..o{ RepairTickets : "service snapshot by ServiceName"
```

## Table groups

| Group | Tables |
|---|---|
| Identity & access | `Users`, `LoginHistory` |
| Service catalog | `DeviceCatalog`, `RepairServices` |
| Booking, payment & reviews | `RepairTickets`, `OrderReviews` |
| Communication | `Notifications`, `ChatMessages`, `ChatAttachments` |
| Lokomove delivery network | `CourierProfiles`, `Deliveries` |
| Inventory management | `InventoryParts`, `InventoryMovements` |
| Accountability & continuity | `AuditLogs`, `UserSavePoints` |

## Relationship notes

| Relationship | Cardinality | Enforcement |
|---|---|---|
| Users → UserSavePoints | 1 : 0..1 | FK, `ON DELETE CASCADE` |
| Users → Notifications | 1 : 0..* | FK, `ON DELETE CASCADE` |
| Users → ChatMessages (sender) | 1 : 0..* | FK, no cascade — conversation rows are kept |
| Users → ChatMessages (recipient) | 1 : 0..* | FK, no cascade — conversation rows are kept |
| ChatMessages → ChatAttachments | 1 : 0..* | FK, `ON DELETE CASCADE` — attachments die with their message |
| Users → CourierProfiles | 1 : 0..1 | FK, `ON DELETE CASCADE` — a rider profile needs a user |
| Users → Deliveries (courier) | 1 : 0..* | Nullable FK — unassigned deliveries have no courier yet |
| RepairTickets → Deliveries | 1 : 0..* | FK, `ON DELETE CASCADE`; unique `(TicketId, Mode)` allows one pickup and one return leg per ticket |
| RepairTickets → OrderReviews | 1 : 0..1 | FK with `UNIQUE (TicketId)`, `ON DELETE CASCADE` — at most one review per ticket |
| InventoryParts → InventoryMovements | 1 : 0..* | FK, `ON DELETE CASCADE` — the stock ledger follows the part |
| Users → RepairTickets | 1 : 0..* | Logical only — `UserId` is nullable so walk-in customers can book |
| Users → LoginHistory / AuditLogs / OrderReviews | 1 : 0..* | Logical only — rows survive account deletion for the audit and rating trail |
| DeviceCatalog → RepairTickets | 1 : 0..* | Denormalized snapshot: tickets keep the model text even if the catalog changes |
| RepairServices → RepairTickets | 1 : 0..* | Denormalized snapshot: price at booking time is preserved |

## Design decisions

- **Account deletion is a soft delete.** `Users.IsActive = FALSE` plus `DeletedAt/DeletedByStaffId` keeps tickets, payments, chat, and audit history intact; recovery is `IsActive = TRUE` and `LastRecoveredAt`.
- **Four roles in one table.** `Role` is checked as `Customer | Staff | Admin | Courier`; Admin is a superset of Staff, and Courier accounts own a `CourierProfiles` row.
- **Generated names.** `Users.FullName` and `DeviceCatalog.FullDisplayName` are generated columns, so the display name can never drift from the parts.
- **Role-scoped chat.** A message is valid only between one Customer and one Staff/Admin user (enforced in application logic in `SendChatMessage`).
- **Payment model.** Partial payments accumulate `CashTendered` + `DigitalPaid`; `PaymentStatus` moves `Unpaid → Incomplete Payment → Pending Cash Verification → Paid`, while advance payments settle as `Paid in Advance` and are verified by staff later.
- **Quotes.** Staff add-ons store `QuoteDescription/QuoteAmount`; customer approval adds the amount to `EstimatedTotal`.
- **Lokomove dual legs.** A ticket may have a home **Pickup** leg and a **Return** leg (`Deliveries.Mode`); a courier accepts/declines, and the rider fee is recorded on the delivery.
- **SAP-style inventory.** `InventoryParts` holds stock and reorder points; every change writes an `InventoryMovements` row (goods receipt 101, goods issue 201, scrap 551, count correction 701, initial stock 561).
- **Indexes.** Tickets by `UpdatedAt`, `Status`, `UserId`, `CustomerContact`; audit/log tables by time; notifications by `(UserId, IsRead, CreatedAt)`; chat by conversation and unread; deliveries by status/courier/ticket; inventory by device/category and low-stock; reviews by creation date.