# AMR Tech Hub — ERD Broken Down per Module

The 9-table schema is grouped into **5 functional modules**. Each module owns its
tables; other modules can only reference them through clearly defined keys (solid
line = enforced foreign key, dotted line = logical reference).

| # | Module | Owned tables | Central responsibility |
|---|---|---|---|
| 1 | Account Management & Authentication | `Users`, `LoginHistory` | Who can use the system and how they sign in |
| 2 | Device & Service Catalog | `DeviceCatalog`, `RepairServices` | What can be repaired and at what price |
| 3 | Repair Booking & Payment | `RepairTickets` | The repair job lifecycle and money |
| 4 | Communication | `Notifications`, `ChatMessages` | Alerts and customer↔staff messaging |
| 5 | Audit, Activity & Recovery | `AuditLogs`, `UserSavePoints` | Accountability and session continuity |

---

## Module 1 — Account Management & Authentication

### Purpose
Stores every account (customer or staff) and records every sign-in attempt. This is
the identity provider for the whole system: every other module references
`Users.UserId`.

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
| Role | varchar | **CHECK** | `Customer` \| `Staff` |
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
| LoginStatus | varchar | | `Success`, `Failed`, `Registered`, `PasswordReset`, `AccountRecovered` |
| LoginTime | timestamp | | |

### Relationships

```mermaid
erDiagram
    Users {
        int UserId PK
        varchar Email UK
        varchar Role "Customer | Staff"
        boolean IsActive
        timestamp LastLoginAt
        timestamp DeletedAt
        timestamp LastRecoveredAt
    }
    LoginHistory {
        int LogId PK
        int UserId FK "nullable, logical"
        varchar AttemptedEmail
        varchar LoginStatus
        timestamp LoginTime
    }

    Users |o..o{ LoginHistory : "attempts (no FK: failed logins have no user)"

    %% External references used by this module
    Users ||--o{ UserSavePoints : "owns save point (CASCADE)"
    Users ||--o{ Notifications : "receives (CASCADE)"
```

### Rules / behavior
- One email = one account (unique constraint), regardless of role.
- Deleting an account is a **soft delete**; recovery restores the same `UserId`, so
  all tickets, payments, chat, and audit history stay linked.
- Failed logins are recorded even when the email doesn't exist (why `LoginHistory.UserId`
  must be nullable).

### Integration points
- Module 3 stores `RepairTickets.UserId → Users`.
- Module 4 uses `Notifications.UserId` and both chat endpoints → `Users`.
- Module 5 uses `AuditLogs.ActorUserId` and `UserSavePoints.UserId` → `Users`.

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
| ServiceName | varchar | | e.g. "Operating System Installation (Windows / macOS)" |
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
  service prices, and every change is written to `AuditLogs` (Module 5).
- `IsActive = FALSE` hides a service from new bookings but keeps it for old tickets.

### Integration points
- Module 3 copies the chosen device and service into a ticket (denormalized
  snapshot), so later catalog edits never alter historical tickets.

---

## Module 3 — Repair Booking & Payment

### Purpose
The heart of the system: one row per repair job, following it from booking through
repair, add-on quotes, (partial) payment, and cash verification.

### Entity

**`RepairTickets`** — the central transaction table.

| Field group | Fields | Notes |
|---|---|---|
| Identity | TicketId (**PK**), TicketCode (**UNIQUE**, `AMR-####`) | Public tracking code |
| Customer link | UserId (*logical → Users, nullable*), CustomerName, CustomerContact | Nullable so guests can book; contact is email or 11-digit phone |
| Device snapshot | DeviceType, DeviceModel | Copied from `DeviceCatalog` at booking time |
| Service snapshot | ServiceCategory, IssueDescription | Copied from `RepairServices`; issue is free text |
| Schedule | PreferredDate, PreferredTime | |
| Workflow | Status | `Booked` → `In Repair` → `Completed`, or `Cancelled` |
| Money | EstimatedTotal | Base price + approved quotes |
| Payment | PaymentMethod, PaymentStatus, PaymentReference, CashTendered, DigitalPaid, PaidAt | Supports split cash/e-wallet/debit payments |
| Add-on quote | QuoteDescription, QuoteAmount, QuoteStatus | `None` → `Pending` → `Approved` \| `Declined` |
| History | TechnicianNotes | Append-only bracketed timeline, capped at 500 chars |
| Timestamps | CreatedAt, UpdatedAt | `UpdatedAt` drives "recent activity" ordering and the staff queue |

### Relationships

```mermaid
erDiagram
    RepairTickets {
        int TicketId PK
        varchar TicketCode UK "AMR-####"
        int UserId FK "nullable -> Users"
        varchar DeviceType
        varchar DeviceModel "snapshot"
        varchar ServiceCategory "snapshot"
        varchar Status "Booked | In Repair | Completed | Cancelled"
        decimal EstimatedTotal
        decimal QuoteAmount
        varchar QuoteStatus "None | Pending | Approved | Declined"
        decimal CashTendered
        decimal DigitalPaid
        varchar PaymentStatus "Unpaid | Incomplete | Pending Cash Verification | Paid"
        timestamp PaidAt
        timestamp UpdatedAt
    }

    %% External (owning) modules shown as references
    Users |o..o{ RepairTickets : "books (nullable UserId)"
    DeviceCatalog ||..o{ RepairTickets : "device snapshot"
    RepairServices ||..o{ RepairTickets : "service snapshot + price at booking"
    RepairTickets ||--o{ Notifications : "status/payment events (application)"
```

### State machines
- **Status:** `Booked` → `In Repair` → `Completed`; `Booked`/`In Repair` → `Cancelled`.
- **PaymentStatus:** `Unpaid` → `Incomplete Payment` (partial) → `Pending Cash Verification`
  (full cash pending staff check) → `Paid` (e-wallet full, or staff confirms cash).
- **QuoteStatus:** `None` → `Pending` → `Approved` (adds `QuoteAmount` to
  `EstimatedTotal`) or `Declined`.

### Rules / behavior
- Payment is only accepted when `Status = Completed`; partial payments are allowed
  and accumulate in `CashTendered` + `DigitalPaid`; only staff can confirm cash.
- All transitions append a note to `TechnicianNotes`, write `AuditLogs`, and notify
  the customer and staff (Module 4).

### Integration points
- Depends on Module 1 (`UserId`), Module 2 (catalog validation + price), Module 5
  (audit).

---

## Module 4 — Communication

### Purpose
Keeps customers and staff informed without email/SMS infrastructure: an in-app
notification bell, direct messaging, and the unread badges in the navbar.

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
| SenderUserId | int | **FK → Users** | Customer or staff |
| RecipientUserId | int | **FK → Users** | The opposite role |
| MessageText | varchar(1000) | | |
| SentAt | timestamp | | |
| ReadAt | timestamp, nullable | | `NULL` = unread badge |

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

    Users ||--o{ Notifications : "receives"
    Users ||--o{ ChatMessages : "sends"
    Users ||--o{ ChatMessages : "receives"
```

### Rules / behavior
- A chat is valid only between one customer and one staff member (role check in
  `SendChatMessage`); both must be active.
- Opening a thread stamps `ReadAt` on all incoming messages; unread counts are
  simple aggregates.
- Sending a message creates a `Chat` notification for the recipient; SignalR pushes
  it live, with polling as fallback.

### Integration points
- Notifications are produced by every module: registration (M1), booking changes
  (M3), payments (M3), account deletion/recovery (M1/M5).

---

## Module 5 — Audit, Activity & Recovery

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
| ActionType | varchar | | e.g. `Repair Booked`, `Payment Verified`, `Service Updated` |
| TargetEntity | varchar | | e.g. `RepairTicket`, `RepairServices`, `Account` |
| TargetReference | varchar | | e.g. `AMR-1042`, service name |
| Details | varchar(500) | | Human-readable summary |
| CreatedAt | timestamp | | |

**`UserSavePoints`**

| Field | Type | Key | Notes |
|---|---|---|---|
| UserId | int | **PK + FK → Users, CASCADE** | One row per user (1:1) |
| LastPath | varchar(500) | | Validated internal app path |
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
- After login or account recovery, the app redirects to `LastPath`.

### Integration points
- Reads from all modules; no other module writes to `AuditLogs` directly except
  through the shared helper.

---

## Cross-module reference map

```mermaid
erDiagram
    Users ||--o{ UserSavePoints : "1:0..1 CASCADE"
    Users ||--o{ Notifications : "1:* CASCADE"
    Users ||--o{ ChatMessages : "1:* sender"
    Users ||--o{ ChatMessages : "1:* recipient"
    Users |o..o{ RepairTickets : "logical, nullable"
    Users |o..o{ LoginHistory : "logical"
    Users |o..o{ AuditLogs : "logical"
    DeviceCatalog ||..o{ RepairTickets : "logical snapshot"
    RepairServices ||..o{ RepairTickets : "logical snapshot"
```

| Dependency | From → To | Meaning |
|---|---|---|
| Booking needs identity | Module 3 → Module 1 | `UserId` links the ticket to a signed-in customer |
| Booking validates catalog | Module 3 → Module 2 | Device must exist; price comes from the service |
| Every event notifies | Modules 1/3/5 → Module 4 | Notifications reference users and deep links |
| Everything is audited | Modules 1–4 → Module 5 | Actions are recorded, save points updated |
