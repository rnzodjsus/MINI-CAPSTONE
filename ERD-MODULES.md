# AMR Tech Hub — ERD Broken Down per Module

The 15-table schema is grouped into **7 functional modules**. Each module owns its
tables; other modules can only reference them through clearly defined keys (solid
line = enforced foreign key, dotted line = logical reference).

| # | Module | Owned tables | Central responsibility |
|---|---|---|---|
| 1 | Account Management & Authentication | `Users`, `LoginHistory` | Who can use the system and how they sign in |
| 2 | Device & Service Catalog | `DeviceCatalog`, `RepairServices` | What can be repaired and at what price |
| 3 | Repair Booking, Payment & Reviews | `RepairTickets`, `OrderReviews` | The repair job lifecycle, money, and customer feedback |
| 4 | Communication | `Notifications`, `ChatMessages`, `ChatAttachments` | Alerts, messaging, and shared photos |
| 5 | Lokomove Delivery Network | `CourierProfiles`, `Deliveries` | Home pickup and return delivery by riders |
| 6 | Inventory Management | `InventoryParts`, `InventoryMovements` | Stock levels, reorder points, and the stock ledger |
| 7 | Audit, Activity & Continuity | `AuditLogs`, `UserSavePoints` | Accountability and resume-where-you-left-off |

---

## Module 1 — Account Management & Authentication

### Purpose
Stores every account — Customer, Staff, Admin, or Courier — and records every
sign-in attempt. This is the identity provider for the whole system: every other
module references `Users.UserId`.

### Entities

**`Users`** — one row per account.

| Field | Type | Key | Notes |
|---|---|---|---|
| UserId | int identity | **PK** | Referenced by every other module |
| LastName / FirstName / MiddleName | varchar | | Structured names; digits/symbols rejected by validation |
| FullName | text **generated** | | `FirstName [MiddleName] LastName`, computed by the DB |
| Email | varchar(150) | **UNIQUE** | Case-insensitive lookup |
| Phone | varchar(11) | | 11 numeric digits (PH mobile format) |
| Address, StaffPosition | varchar | | `StaffPosition` only meaningful for staff |
| PasswordHash | varchar | | PBKDF2; legacy SHA-256 upgraded on login |
| Role | varchar | **CHECK** | `Customer` \| `Staff` \| `Admin` \| `Courier` |
| IsActive | boolean | | Soft delete; `FALSE` = archived |
| LastLoginAt, CreatedAt | timestamp | | |
| DeletedAt, DeletedByStaffId, DeletedByStaffName | | | Who archived the account |
| LastRecoveredAt | timestamp | | Set when an account is restored |

**`LoginHistory`** — one row per attempt, successful or failed.

| Field | Type | Key | Notes |
|---|---|---|---|
| LogId | int identity | **PK** | |
| UserId | int, nullable | *logical → Users* | `NULL` for unknown emails |
| AttemptedEmail, RoleSelected | varchar | | What the user tried |
| LoginStatus | varchar | | `Success`, `Failed`, `Registered`, `PasswordReset` |
| LoginTime | timestamp | | |

### Relationships

```mermaid
erDiagram
    Users {
        int UserId PK
        varchar Email UK
        varchar Role "Customer | Staff | Admin | Courier"
        boolean IsActive
        timestamp LastLoginAt
        timestamp LastRecoveredAt
    }
    LoginHistory {
        int LogId PK
        int UserId "nullable, logical -> Users"
        varchar AttemptedEmail
        varchar LoginStatus
        timestamp LoginTime
    }

    Users |o..o{ LoginHistory : "attempts (no FK: failed logins have no user)"

    %% External references used by this module
    Users ||--o{ UserSavePoints : "owns save point (CASCADE)"
    Users ||--o{ Notifications : "receives (CASCADE)"
    Users ||--o| CourierProfiles : "rider profile (CASCADE)"
```

### Rules / behavior
- One email = one account (unique constraint), regardless of role.
- Admin is a superset of Staff (staff tools + Admin Console); Courier accounts own
  a `CourierProfiles` row and land on `/Courier/Dashboard` after sign-in.
- Deleting an account is a **soft delete**; all tickets, payments, chat, reviews,
  and audit history stay linked to the same `UserId`.
- Failed logins are recorded even when the email doesn't exist (why
  `LoginHistory.UserId` must be nullable).

### Integration points
- Module 3 stores `RepairTickets.UserId → Users`.
- Module 4 uses `Notifications.UserId` and both chat endpoints → `Users`.
- Module 5 uses `CourierProfiles.UserId` and `Deliveries.CourierUserId` → `Users`.
- Module 7 uses `AuditLogs.ActorUserId` and `UserSavePoints.UserId` → `Users`.

---

## Module 2 — Device & Service Catalog

### Purpose
Defines the **menu** of the business: which device models can be booked and which
repair services exist, with base prices. The booking module validates every order
against these tables, so customers cannot book unsupported devices or free-form
services.

### Entities

**`DeviceCatalog`** — supported devices.

| Field | Type | Key | Notes |
|---|---|---|---|
| DeviceId | int identity | **PK** | |
| DeviceType | varchar(20) | **CHECK** | `Phone` \| `Laptop` \| `Computer` |
| Brand, ModelName | varchar | | e.g. `ASUS`, `ROG Zephyrus G14` |
| FullDisplayName | text **generated** | | `Brand + ' ' + ModelName`, the value shown everywhere |

**`RepairServices`** — priced services.

| Field | Type | Key | Notes |
|---|---|---|---|
| ServiceId | int identity | **PK** | |
| ServiceName | varchar | | e.g. "Laptop NVMe SSD Upgrade & OS Data Migration" |
| DeviceCategory | varchar | **CHECK** | `Phone` \| `Laptop` \| `Computer` |
| BrandScope | varchar | | `All`, `Apple`, `Samsung`, `Android`, … |
| Description | varchar | | What the customer gets |
| BasePrice | decimal(10,2) | | Starting price used at booking time |
| TurnaroundEstimate | varchar | | e.g. "Same-day (2 hrs)" |
| WarrantyDays | int | | e.g. 90 / 180 / 365 |
| IsActive | boolean | | Retire without deleting history |

### Relationships

```mermaid
erDiagram
    DeviceCatalog {
        int DeviceId PK
        varchar DeviceType "CHECK: Phone | Laptop | Computer"
        varchar Brand
        varchar ModelName
        text FullDisplayName "generated"
    }
    RepairServices {
        int ServiceId PK
        varchar ServiceName
        varchar DeviceCategory "CHECK: Phone | Laptop | Computer"
        varchar BrandScope
        decimal BasePrice
        int WarrantyDays
        boolean IsActive
    }

    %% No FK between these two: a service is offered per category,
    %% and a device is booked with a service chosen by category.
    DeviceCatalog ||..o{ RepairTickets : "referenced by snapshot (by name)"
    RepairServices ||..o{ RepairTickets : "referenced by snapshot (by name/price)"
```

### Rules / behavior
- Catalog tables are **read-only to customers**; staff can add models and change
  service prices, and every change is written to `AuditLogs` (Module 7).
- `IsActive = FALSE` hides a service from new bookings but keeps it for old tickets.
- Service scope is validated at booking and walk-in intake: phone services carry a
  brand scope (Samsung / Apple / Android), laptop and computer services carry their
  category.

### Integration points
- Module 3 copies the chosen device and service into a ticket (denormalized
  snapshot), so later catalog edits never alter historical tickets.

---

## Module 3 — Repair Booking, Payment & Reviews

### Purpose
The heart of the system: one row per repair job, following it from booking through
diagnostics, repair, add-on quotes, (partial or advance) payment, and payout — plus
the customer's post-service rating.

### Entities

**`RepairTickets`** — the central transaction table.

| Field group | Fields | Notes |
|---|---|---|
| Identity | TicketId (**PK**), TicketCode (**UNIQUE**, `AMR-####`) | Public tracking code |
| Customer link | UserId (*logical → Users, nullable*), CustomerName, CustomerContact | Nullable so guests can book; contact is email or 11-digit phone |
| Device snapshot | DeviceType, DeviceModel | Copied from `DeviceCatalog` at booking time |
| Service snapshot | ServiceCategory, IssueDescription | Copied from `RepairServices`; issue is free text |
| Schedule | PreferredDate, PreferredTime | |
| Intake | IntakeChannel, PaymentPreference | `Booking` \| `Walk-in`; pay after repair or an advance option |
| Workflow | Status | `Booked` → `Diagnostics` → `In Repair` → `Ready for Pickup` → `Completed`, or `Cancelled` |
| Money | EstimatedTotal | Base price + approved quotes |
| Payment | PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt, PayToken | Split cash / e-wallet / debit / bank payments; advance prepayments post `Paid in Advance` until verified |
| Add-on quote | QuoteDescription, QuoteAmount, QuoteStatus | `None` → `Pending` → `Approved` \| `Declined` |
| History | TechnicianNotes | Append-only bracketed timeline, capped at 500 chars |
| Timestamps | CreatedAt, UpdatedAt | `UpdatedAt` drives "recent activity" ordering and the staff queue |

**`OrderReviews`** — one optional review per completed ticket.

| Field | Type | Key | Notes |
|---|---|---|---|
| ReviewId | int identity | **PK** | |
| TicketId | int | **FK + UNIQUE → RepairTickets, CASCADE** | At most one review per ticket |
| TicketCode | varchar | | Denormalized for display/reporting |
| UserId | int, nullable | *logical → Users* | Guests may review without an account |
| CustomerName | varchar | | Display snapshot |
| Rating | smallint | | 1–5 stars |
| Comment | varchar(500) | | Optional |
| CreatedAt | timestamp | | |

### Relationships

```mermaid
erDiagram
    RepairTickets {
        int TicketId PK
        varchar TicketCode UK "AMR-####"
        int UserId "nullable -> Users"
        varchar Status "Booked | Diagnostics | In Repair | Ready for Pickup | Completed | Cancelled"
        varchar PaymentPreference "Pay after repair | Advance – GCash / Bank / Cash"
        decimal EstimatedTotal
        varchar QuoteStatus "None | Pending | Approved | Declined"
        varchar PaymentStatus "Unpaid | Incomplete | Pending Verification | Paid in Advance | Paid"
        decimal CashTendered
        decimal DigitalPaid
        varchar PayToken
        timestamp UpdatedAt
    }
    OrderReviews {
        int ReviewId PK
        int TicketId "FK, UNIQUE -> RepairTickets (CASCADE)"
        smallint Rating
        varchar Comment
        timestamp CreatedAt
    }

    %% External (owning) modules shown as references
    Users |o..o{ RepairTickets : "books (nullable UserId)"
    Users |o..o{ OrderReviews : "writes (nullable UserId)"
    DeviceCatalog ||..o{ RepairTickets : "device snapshot"
    RepairServices ||..o{ RepairTickets : "service snapshot + price at booking"
    RepairTickets ||--o| OrderReviews : "receives one review"
```

### State machines
- **Status:** `Booked` → `Diagnostics` → `In Repair` → `Ready for Pickup` →
  `Completed`; any pre-completion state → `Cancelled`.
- **PaymentStatus:** `Unpaid` → `Incomplete Payment` (partial) →
  `Pending Cash Verification` (full cash pending staff check) → `Paid` (e-wallet
  full, or staff confirms cash). Advance prepayments sit at `Paid in Advance`
  until staff verify the reference.
- **QuoteStatus:** `None` → `Pending` → `Approved` (adds `QuoteAmount` to
  `EstimatedTotal`) or `Declined`.

### Rules / behavior
- Payment is only accepted when `Status = Completed` (advance payments are the
  exception); partial payments accumulate in `CashTendered` + `DigitalPaid`; only
  staff can confirm cash.
- All transitions append a note to `TechnicianNotes`, write `AuditLogs`, and notify
  the customer and staff (Module 4).
- A ticket can be reviewed once; deleting the ticket cascades the review.

### Integration points
- Depends on Module 1 (`UserId`), Module 2 (catalog validation + price),
  Module 5 (pickup/return legs), Module 7 (audit).

---

## Module 4 — Communication

### Purpose
Keeps customers and staff informed without email/SMS infrastructure: an in-app
notification bell, direct messaging with image attachments, and the unread badges
in the navbar.

### Entities

**`Notifications`**

| Field | Type | Key | Notes |
|---|---|---|---|
| NotificationId | int identity | **PK** | |
| UserId | int | **FK → Users, CASCADE** | Recipient |
| Title, Message | varchar | | What happened |
| Category | varchar | | `Booking`, `Payment`, `Chat`, `Repair Update`, `Account`, `System` |
| LinkUrl | varchar | | Deep link into the app |
| IsRead | boolean | | `FALSE` drives the bell badge |
| CreatedAt | timestamp | | |

**`ChatMessages`**

| Field | Type | Key | Notes |
|---|---|---|---|
| MessageId | int identity | **PK** | |
| SenderUserId | int | **FK → Users** | Customer or staff/admin |
| RecipientUserId | int | **FK → Users** | The opposite role |
| MessageText | varchar(1000) | | |
| SentAt | timestamp | | |
| ReadAt | timestamp, nullable | | `NULL` = unread badge |

**`ChatAttachments`**

| Field | Type | Key | Notes |
|---|---|---|---|
| AttachmentId | int identity | **PK** | |
| MessageId | int | **FK → ChatMessages, CASCADE** | Parent message |
| FileName, ContentType | varchar | | JPG/PNG/GIF/WEBP only |
| SizeBytes | int | | ≤ 10 MB |
| Data | bytea | | Stored inline, served only to thread participants |
| CreatedAt | timestamp | | |

### Relationships

```mermaid
erDiagram
    Notifications {
        int NotificationId PK
        int UserId FK "recipient, CASCADE"
        varchar Category
        varchar LinkUrl
        boolean IsRead
        timestamp CreatedAt
    }
    ChatMessages {
        int MessageId PK
        int SenderUserId FK
        int RecipientUserId FK
        varchar MessageText
        timestamp SentAt
        timestamp ReadAt "null = unread"
    }
    ChatAttachments {
        int AttachmentId PK
        int MessageId FK "CASCADE"
        varchar FileName
        int SizeBytes
        bytea Data
        timestamp CreatedAt
    }

    Users ||--o{ Notifications : "receives"
    Users ||--o{ ChatMessages : "sends"
    Users ||--o{ ChatMessages : "receives"
    ChatMessages ||--o{ ChatAttachments : "attaches"
```

### Rules / behavior
- A chat is valid only between one customer and one staff/admin member (role check
  in `SendChatMessage`); both must be active.
- Opening a thread stamps `ReadAt` on all incoming messages; unread counts are
  simple aggregates.
- Sending a message creates a `Chat` notification for the recipient; SignalR pushes
  it live, with polling as fallback.
- Chat attachments are returned only after the caller is confirmed as a thread
  participant; deleting a message removes its attachments.

### Integration points
- Notifications are produced by every module: registration (M1), booking changes
  and payments (M3), courier assignment and progress (M5), inventory alerts (M6),
  account deletion (M1/M7).

---

## Module 5 — Lokomove Delivery Network

### Purpose
Lets customers choose a home pickup instead of walking in, and delivers the
repaired device back. Riders have their own accounts, accept/decline jobs, and
collect the door fee.

### Entities

**`CourierProfiles`** — one row per rider (1:1 with `Users`).

| Field | Type | Key | Notes |
|---|---|---|---|
| UserId | int | **PK + FK → Users, CASCADE** | Rider identity |
| VehicleType | varchar | | `Motorcycle` (default), … |
| PlateNumber | varchar | | e.g. `LOKO-101` |
| ServiceArea | varchar | | e.g. `Pandi, Bulacan` |
| IsAvailable | boolean | | Rider's online switch |
| CompletedRides | int | | Lifetime counter |
| Rating | numeric(2,1) | | Default 5.0 |
| CreatedAt | timestamp | | |

**`Deliveries`** — one row per delivery leg of a ticket.

| Field group | Fields | Notes |
|---|---|---|
| Identity | DeliveryId (**PK**), TicketId (**FK → RepairTickets, CASCADE**), TicketCode | Ticket may have a Pickup leg and a Return leg |
| Courier | CourierUserId (*nullable FK → Users*) | `NULL` until a rider is assigned/accepted |
| Mode | Mode | **CHECK** `Pickup` \| `Walk-in` \| `Return` |
| Pickup details | PickupAddress, PickupContact, PickupNotes, PreferredPickupDate, PreferredPickupTime | Customer-provided |
| Workflow | Status | `Pending Approval` → `Awaiting Courier` → `Assigned` → `Accepted` → `Picked Up` → `Delivered`, or `Cancelled` |
| Money | Fee, CollectionMethod, CollectionAmount | Standard Lokomove fee ₱99; door collection tracking |
| Lifecycle | AssignedAt, AcceptedAt, PickedUpAt, DeliveredAt, DeclineReason | Timestamped stamps for the tracker |
| Timestamps | CreatedAt, UpdatedAt | |

A **unique index on `(TicketId, Mode)`** guarantees at most one pickup and one
return row per ticket.

### Relationships

```mermaid
erDiagram
    CourierProfiles {
        int UserId PK "1:1 with Users (CASCADE)"
        varchar VehicleType
        varchar PlateNumber
        varchar ServiceArea
        boolean IsAvailable
        int CompletedRides
        numeric Rating
    }
    Deliveries {
        int DeliveryId PK
        int TicketId FK "CASCADE"
        int CourierUserId "nullable -> Users"
        varchar Mode "Pickup | Walk-in | Return"
        varchar Status "Pending Approval ... Delivered | Cancelled"
        decimal Fee "e.g. 99.00"
        decimal CollectionAmount
        timestamp DeliveredAt
    }

    Users ||--o| CourierProfiles : "rider profile"
    Users |o--o{ Deliveries : "courier assigned (nullable)"
    RepairTickets ||--o{ Deliveries : "pickup / return legs"
```

### Rules / behavior
- Booking with Lokomove creates a `Pickup` delivery (`₱99` fee) in
  `Pending Approval`; admin approval moves it to `Awaiting Courier`, where riders
  can accept or decline (declines are recorded with a reason).
- Each status change stamps its timestamp and posts chat + notifications to the
  customer; the rider and customer share a thread automatically.
- A ticket may also create a `Return` leg when the repaired device is delivered
  back; walk-ins have no delivery leg.

### Integration points
- Depends on Module 1 (courier accounts), Module 3 (`TicketId`), Module 4
  (notifications/chat), Module 7 (audit).

---

## Module 6 — Inventory Management

### Purpose
Tracks the repair shop's spare parts with SAP-style material documents: what is in
stock, what to reorder, what each part is worth, and every movement in or out.

### Entities

**`InventoryParts`** — the stockroom master data.

| Field | Type | Key | Notes |
|---|---|---|---|
| PartId | int identity | **PK** | |
| PartName | varchar | | e.g. "iPhone OLED Screen Assembly" |
| Category | varchar | | Display, Battery, Charging, Storage, Cooling, Tools, … |
| DeviceType | varchar | **CHECK** | `Phone` \| `Laptop` \| `Computer` \| `Universal` |
| Brand, CompatibleModels | varchar | | e.g. `Apple`, `iPhone 14 / 15 series` |
| QuantityInStock | int | **CHECK ≥ 0** | Current balance |
| ReorderLevel | int | **CHECK ≥ 0** | Low-stock threshold |
| UnitCost | decimal(10,2) | | Used for stock valuation (qty × cost) |
| Supplier, StorageLocation, Notes | varchar | | Procurement and shelf info |
| IsActive | boolean | | Retire without losing history |
| CreatedAt, UpdatedAt | timestamp | | |

**`InventoryMovements`** — the stock ledger.

| Field | Type | Key | Notes |
|---|---|---|---|
| MovementId | int identity | **PK** | Rendered as document `MAT-000001` |
| PartId | int | **FK → InventoryParts, CASCADE** | The part moved |
| ChangeQty | int | | Signed: `+` in, `−` out |
| BalanceAfter | int | | Quantity after the movement |
| Reason | varchar | | Maps to movement type (see below) |
| Notes, ActorName | varchar | | Why and who |
| CreatedAt | timestamp | | |

**Movement types (SAP mapping):** `Initial stock` = 561, `Restock` = 101,
`Used on repair` = 201, `Damaged or lost` = 551, `Correction` = 701,
`Adjustment` = 999.

### Relationships

```mermaid
erDiagram
    InventoryParts {
        int PartId PK
        varchar PartName
        varchar Category
        varchar DeviceType "CHECK: Phone | Laptop | Computer | Universal"
        int QuantityInStock "CHECK >= 0"
        int ReorderLevel
        decimal UnitCost
        boolean IsActive
    }
    InventoryMovements {
        int MovementId PK
        int PartId FK "CASCADE"
        int ChangeQty
        int BalanceAfter
        varchar Reason
        varchar ActorName
        timestamp CreatedAt
    }

    InventoryParts ||--o{ InventoryMovements : "stock movements"
```

### Rules / behavior
- Creating a part writes its opening `Initial stock` (561) movement in the same
  transaction.
- Adjustments lock the part row (`SELECT ... FOR UPDATE`) before changing quantity,
  and the ledger records `BalanceAfter`; negative balances are rejected.
- The admin UI derives the **reorder suggestion** (`ReorderLevel − QuantityInStock`,
  floored at 0) and the **stock valuation** (`QuantityInStock × UnitCost`) without
  storing them.
- Deleting a part cascades its movements because the ledger has no meaning without
  the part.

### Integration points
- Reads parts for repair consumables; every change writes `AuditLogs` (Module 7).
- There is no hard FK between a movement and a ticket — "Used on repair" is a
  reason with an optional note, so historical stock and repair records stay
  independent.

---

## Module 7 — Audit, Activity & Continuity

### Purpose
Answers "who did what, when" and "where was I". This module makes the system
defensible in reviews/demos and lets users resume exactly where they left off.

### Entities

**`AuditLogs`**

| Field | Type | Key | Notes |
|---|---|---|---|
| AuditId | int identity | **PK** | |
| ActorUserId | int, nullable | *logical → Users* | Survives deleted accounts |
| ActorName, ActorRole | varchar | | Actor identity as text (readable forever) |
| ActionType | varchar | | e.g. `Repair Booked`, `Payment Verified`, `Stock Adjusted` |
| TargetEntity | varchar | | e.g. `RepairTicket`, `InventoryPart`, `Account` |
| TargetReference | varchar | | e.g. `AMR-1042`, `MAT-000123`, service name |
| Details | varchar(500) | | Human-readable summary |
| CreatedAt | timestamp | | |

**`UserSavePoints`**

| Field | Type | Key | Notes |
|---|---|---|---|
| UserId | int | **PK + FK → Users, CASCADE** | One row per user (1:1) |
| LastPath | varchar(500) | | Validated internal app path (role-aware default) |
| LastTicketCode | varchar | | Ticket the user was viewing |
| LastAction | varchar | | Last action name |
| UpdatedAt | timestamp | | |

### Relationships

```mermaid
erDiagram
    AuditLogs {
        int AuditId PK
        int ActorUserId "nullable, logical"
        varchar ActorName
        varchar ActorRole
        varchar ActionType
        varchar TargetEntity
        varchar TargetReference
        varchar Details
        timestamp CreatedAt
    }
    UserSavePoints {
        int UserId PK
        varchar LastPath
        varchar LastTicketCode
        varchar LastAction
        timestamp UpdatedAt
    }

    Users |o..o{ AuditLogs : "performs (no FK: must outlive deletion)"
    Users ||--o| UserSavePoints : "has exactly one save point (CASCADE)"
```

### Rules / behavior
- Every write path in every module appends an audit row (the audit insert is
  best-effort: a logging failure never blocks the user's action).
- Save points are updated only for signed-in users on `GET` page views (excluding
  login/logout/JSON endpoints), and the path must start with `/` and not `//`.
- After login, the app redirects to `LastPath` — `/Home/AdminConsole` for Admin,
  `/Home/StaffInbox` for Staff, `/Home/Index` for customers; couriers are routed to
  their dashboard.

### Integration points
- Reads from all modules; no other module writes to `AuditLogs` directly except
  through the shared helper.

---

## Cross-module reference map

```mermaid
erDiagram
    Users ||--o| UserSavePoints : "1:0..1 CASCADE"
    Users ||--o{ Notifications : "1:* CASCADE"
    Users ||--o{ ChatMessages : "1:* sender"
    Users ||--o{ ChatMessages : "1:* recipient"
    Users ||--o| CourierProfiles : "1:0..1 CASCADE"
    Users |o--o{ Deliveries : "courier (nullable)"
    RepairTickets ||--o{ Deliveries : "1:* CASCADE"
    RepairTickets ||--o| OrderReviews : "1:0..1 CASCADE"
    ChatMessages ||--o{ ChatAttachments : "1:* CASCADE"
    InventoryParts ||--o{ InventoryMovements : "1:* CASCADE"
    Users |o..o{ RepairTickets : "logical, nullable"
    Users |o..o{ LoginHistory : "logical"
    Users |o..o{ AuditLogs : "logical"
    Users |o..o{ OrderReviews : "logical, nullable"
    DeviceCatalog ||..o{ RepairTickets : "logical snapshot"
    RepairServices ||..o{ RepairTickets : "logical snapshot"
```

| Dependency | From → To | Meaning |
|---|---|---|
| Booking needs identity | Module 3 → Module 1 | `UserId` links the ticket to a signed-in customer |
| Booking validates catalog | Module 3 → Module 2 | Device must exist; price comes from the service |
| Pickup needs a ticket and a rider | Module 5 → Modules 3, 1 | `Deliveries.TicketId` and `CourierUserId` |
| Stock belongs to the stockroom | Module 6 internal | Parts and their ledger stay inside Module 6 |
| Every event notifies | Modules 1/3/5/6 → Module 4 | Notifications reference users and deep links |
| Everything is audited | Modules 1–6 → Module 7 | Actions are recorded, save points updated |