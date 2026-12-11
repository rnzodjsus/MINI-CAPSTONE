# AMR Tech Hub — ERD Explanation

This document explains the Entity Relationship Diagram in `ERD.md` / `ERD.svg`:
what each table is for, how the tables relate, why the design looks the way it
does, and how the main workflows move data through the database.

---

## 1. Overview

AMR Tech Hub is a repair-shop management system for phones, laptops, and desktop
computers, with an in-house courier network (Lokomove) and a stockroom. The
database runs on **PostgreSQL (hosted on Supabase)** and is created automatically
the first time the application starts.

The **15 tables** are organized into seven functional groups:

| Group | Tables |
|---|---|
| Identity & access | `Users`, `LoginHistory` |
| Service catalog | `DeviceCatalog`, `RepairServices` |
| Booking, payment & reviews | `RepairTickets`, `OrderReviews` |
| Customer engagement | `Notifications`, `ChatMessages`, `ChatAttachments` |
| Lokomove delivery network | `CourierProfiles`, `Deliveries` |
| Inventory management | `InventoryParts`, `InventoryMovements` |
| Resilience & accountability | `UserSavePoints`, `AuditLogs` |

`RepairTickets` is the central table — it is the transaction record that almost
everything else supports. `Users` is the identity hub that tickets, chat,
notifications, couriers, and audit rows all point back to.

---

## 2. Table-by-table explanation

### 2.1 Users

Stores one row per account for all four roles: **Customers**, **Staff**,
**Admins**, and **Couriers (Lokomove riders)**. A single table (with a `Role`
column) is used instead of separate tables because every role shares the same
identity fields (name, email, phone, password) and the system needs to search,
link, and audit users uniformly.

Key points:

- **Structured name.** `LastName`, `FirstName`, `MiddleName` are stored separately
  so validation can reject digits in names. `FullName` is a **generated column**
  (`FirstName [MiddleName] LastName`) — it is always computed by the database and
  can never drift out of sync with the parts.
- **Email** is `UNIQUE` and looked up case-insensitively, so `Alex@x.com` and
  `alex@x.com` cannot both register.
- **Phone** enforces 11 numeric digits (Philippine mobile format) in the application
  layer.
- **PasswordHash** stores a PBKDF2 hash (salt + iterations embedded). Legacy
  SHA-256 hashes are accepted once and upgraded on the next successful login.
- **`Role` is checked as `Customer | Staff | Admin | Courier`.** Admin is a
  superset of Staff (staff tools plus the Admin Console); a Courier account gets a
  matching `CourierProfiles` row and lands on the rider dashboard after sign-in.
- **`IsActive` implements soft delete.** Deleting an account never removes rows —
  it flips `IsActive`, records `DeletedAt`, `DeletedByStaffId`, `DeletedByStaffName`.
  This preserves the user's tickets, payments, chat, and history.

### 2.2 LoginHistory

One row per sign-in attempt — successful or failed — with the attempted email, the
role the account maps to, the outcome (`Success`, `Failed`, `Registered`,
`PasswordReset`), and the timestamp. This gives admins and staff an audit trail of
who tried to log in and when, even for emails that don't exist.

### 2.3 AuditLogs

A system-wide activity log. Every meaningful action (booking, walk-in intake,
service price change, payment, quote decision, account deletion, inventory
adjustment, courier assignment, delivery progress) writes a row with:

- **who** (`ActorUserId`, `ActorName`, `ActorRole`),
- **what** (`ActionType`, `TargetEntity`),
- **which record** (`TargetReference`, e.g. ticket `AMR-1042` or material document
  `MAT-000123`), and when.

The log deliberately keeps the actor's name and role **as text** so history stays
readable even if the account is later deleted or renamed.

### 2.4 DeviceCatalog

The list of supported devices a customer can book: brand + model per device type
(`Phone`, `Laptop`, `Computer`, enforced by a `CHECK`). Bookings can only reference
models in this catalog (validated in the service layer), which keeps reports and
technician workload consistent.

`FullDisplayName` is a **generated column** (`Brand + ' ' + ModelName`), the value
shown in all dropdowns and tickets.

### 2.5 RepairServices

The service price list, scoped by device category and brand (e.g. "Samsung Galaxy
Original Battery Replacement", "Android OLED / IPS Screen Assembly Replacement",
"Laptop NVMe SSD Upgrade & OS Data Migration"). Each row carries the base price,
turnaround estimate, and warranty days.

`IsActive` lets staff retire a service without deleting history; deleted services
are removed only through the explicit delete action, which is audited.

### 2.6 RepairTickets (central transaction table)

One row per repair booking. It records:

- **Identity:** `TicketCode` (`AMR-####`, unique), optional `UserId` (guest/walk-in
  bookings are allowed, so this is nullable), customer name and contact snapshot.
- **Device & service snapshot:** `DeviceType`, `DeviceModel`, `ServiceCategory`,
  `IssueDescription`, preferred date/time.
- **Intake:** `IntakeChannel` (`Booking` or `Walk-in`) and `PaymentPreference`
  (`Pay after repair` or one of the advance options — `Advance – GCash`,
  `Advance – Bank Transfer`, `Advance – Cash at counter`).
- **Workflow:** `Status` (`Booked → Diagnostics → In Repair → Ready for Pickup →
  Completed`, or `Cancelled`).
- **Money:** `EstimatedTotal`, partial payment fields `CashTendered` and
  `DigitalPaid`, `PaymentMethod` (`Cash`, `E-Wallet`, `Debit Card`,
  `Bank Transfer`, combinable as `Cash + E-Wallet`), `PaymentStatus`
  (`Unpaid → Incomplete Payment → Pending Cash Verification → Paid`, plus
  `Paid in Advance` for prepayments awaiting staff verification),
  `PaymentReference`, `PaidAt`.
- **`PayToken`:** a short token added at runtime so a payment link can be shared
  for the ticket without exposing the numeric id.
- **Add-on quotes:** `QuoteDescription`, `QuoteAmount`, `QuoteStatus`
  (`None → Pending → Approved / Declined`). Approval adds the quote amount to
  `EstimatedTotal`.
- **`TechnicianNotes`:** an append-only progress timeline; every event appends a
  bracketed note instead of overwriting history.
- **`CreatedAt` / `UpdatedAt`** drive ordering and the "recent activity" lists.

The device and service text is a **snapshot**, not a live reference. If a model is
renamed in `DeviceCatalog` or a service price changes later, old tickets keep the
values that were true at booking time — this is intentional for receipts and
warranty disputes.

### 2.7 OrderReviews

One row per reviewed repair. `TicketId` is **UNIQUE**, so each ticket can be rated
only once; the FK cascades on ticket deletion. The row stores `TicketCode`,
optional `UserId` (guest walk-ins may review without an account), the customer's
display name, a 1–5 `Rating`, an optional `Comment`, and the timestamp. Reviews
feed the public service-reputation view and the admin summary report.

### 2.8 Notifications

The in-app notification bell. Each row is addressed to one user and carries a
category (`Booking`, `Payment`, `Chat`, `Repair Update`, `Account`, `System`…), a
message, an optional deep link (`LinkUrl`), and `IsRead`. The unread count shown in
the navbar is a simple aggregate over this table.

### 2.9 ChatMessages

Customer↔staff direct messaging. Each row has a `SenderUserId` and
`RecipientUserId` (both reference `Users`). A conversation is simply the set of
messages between two specific users. `ReadAt` being `NULL` is what produces the
unread badge; opening the thread stamps `ReadAt` for all incoming messages.
Business rule (enforced in code): a chat may only exist between one customer and
one staff/admin member. Messages are kept even if the senders' accounts are later
deleted, which is why those FKs do not cascade.

### 2.10 ChatAttachments

Images shared in chat are stored as rows here: the parent `MessageId` (FK with
`ON DELETE CASCADE`), original `FileName`, `ContentType`, `SizeBytes`, and the
binary `Data` (bytea). Uploads are limited to JPG/PNG/GIF/WEBP up to 10 MB. The
attachment endpoint checks that the requester is a participant in the thread before
serving bytes, and deleting a message deletes its attachments automatically.

### 2.11 UserSavePoints

One row per user (1:1). Stores the last visited page (`LastPath`), the ticket being
viewed (`LastTicketCode`), and the last action. After sign-in the app redirects the
user straight back to where they left off.

### 2.12 InventoryParts

The physical stockroom: one row per repairable part with `Category`, `DeviceType`
(`Phone`, `Laptop`, `Computer`, or `Universal`), `Brand`, `CompatibleModels`,
`QuantityInStock`, `ReorderLevel`, `UnitCost`, `Supplier`, `StorageLocation`, and
notes. Two `CHECK`s keep the numbers sane (`QuantityInStock >= 0`,
`ReorderLevel >= 0`). The model derives:

- **SuggestedReorder** = `max(ReorderLevel − QuantityInStock, 0)`, shown as the
  reorder suggestion on the admin inventory cards, and
- **Stock valuation** = `QuantityInStock × UnitCost`.

`IsActive` retires a part from the pick lists without deleting its ledger history.

### 2.13 InventoryMovements

The stock ledger (SAP-style material documents). Every change to a part's quantity
writes a row with signed `ChangeQty`, the resulting `BalanceAfter`, the `Reason`,
optional `Notes`, the actor's name, and a timestamp. The reason maps to standard
movement types in the UI:

| Reason | Movement type | Meaning |
|---|---|---|
| `Initial stock` | 561 | opening balance when a part is created |
| `Restock` | 101 | goods receipt |
| `Used on repair` | 201 | goods issue |
| `Damaged or lost` | 551 | scrap |
| `Correction` | 701 | physical count correction |
| `Adjustment` | 999 | manual adjustment fallback |

The admin ledger renders `MAT-000001`-style document numbers derived from
`MovementId`. Adjustments run inside a transaction with `SELECT ... FOR UPDATE` on
the part row, so concurrent changes cannot produce a negative balance. The FK
cascades: deleting a part removes its movement history.

### 2.14 CourierProfiles

One row per Lokomove rider (1:1 with `Users`, primary key `UserId`). Stores the
`VehicleType`, `PlateNumber`, `ServiceArea` (default `Pandi, Bulacan`),
`IsAvailable` (rider-controlled online switch), `CompletedRides`, and `Rating`.
The profile cannot exist without its user account and cascades on user deletion.

### 2.15 Deliveries

The courier jobs. A ticket can have **two legs** — a home **Pickup** leg and a
**Return** leg — and `UNIQUE (TicketId, Mode)` enforces at most one of each; a
manual `Walk-in` row records that the customer brought the device in. Each row
carries the ticket reference, the assigned `CourierUserId` (nullable until a rider
accepts), pickup address/contact/notes, preferred date/time, the rider `Fee`
(standard Lokomove fee ₱99), `CollectionMethod`/`CollectionAmount` for cash
collection at the door, `DeclineReason`, and lifecycle timestamps.

`Status` follows:
`Pending Approval → Awaiting Courier → Assigned → Accepted → Picked Up →
Delivered`, or `Cancelled` at any point. The FK to `RepairTickets` cascades.

---

## 3. Relationships

### 3.1 Enforced foreign keys

| Parent | Child | Cardinality | Behavior |
|---|---|---|---|
| `Users` | `UserSavePoints` | 1 : 0..1 | `ON DELETE CASCADE` — the save point cannot exist without its user |
| `Users` | `Notifications` | 1 : 0..* | `ON DELETE CASCADE` — notifications belong to exactly one user |
| `Users` | `ChatMessages` (as sender) | 1 : 0..* | FK, no cascade — conversation history is kept |
| `Users` | `ChatMessages` (as recipient) | 1 : 0..* | FK, no cascade — conversation history is kept |
| `ChatMessages` | `ChatAttachments` | 1 : 0..* | `ON DELETE CASCADE` — attachments die with their message |
| `Users` | `CourierProfiles` | 1 : 0..1 | `ON DELETE CASCADE` — a rider profile needs a user account |
| `Users` | `Deliveries` (courier) | 1 : 0..* | Nullable FK — an unassigned delivery has no courier yet |
| `RepairTickets` | `Deliveries` | 1 : 0..* | `ON DELETE CASCADE`; `UNIQUE (TicketId, Mode)` allows one pickup and one return leg |
| `RepairTickets` | `OrderReviews` | 1 : 0..1 | FK + `UNIQUE (TicketId)`, `ON DELETE CASCADE` — at most one review per ticket |
| `InventoryParts` | `InventoryMovements` | 1 : 0..* | `ON DELETE CASCADE` — the stock ledger follows the part |

### 3.2 Logical references (no FK constraint)

| Reference | Why it is logical, not enforced |
|---|---|
| `RepairTickets.UserId → Users.UserId` | Nullable, because guests can book without an account. The app fills it when the booker is signed in. |
| `LoginHistory.UserId → Users.UserId` | Failed logins (unknown emails) have no user to point to; the row must still be recorded. |
| `AuditLogs.ActorUserId → Users.UserId` | Must survive account deletion; constraints would break the audit trail. |
| `OrderReviews.UserId → Users.UserId` | Optional — walk-in guests may leave a review without an account. |
| `RepairTickets.DeviceType + DeviceModel → DeviceCatalog` | Denormalized snapshot by display name, so old tickets stay accurate. |
| `RepairTickets.ServiceCategory → RepairServices` | Same reason: the price charged is stored on the ticket, not re-read from the catalog. |

Dotted lines in the diagram represent these logical relationships; solid lines are
real database constraints.

---

## 4. Design decisions and integrity rules

1. **Normalization.** User identity, catalog data, ticket history, inventory, and
   courier jobs are kept in separate tables (3NF), so each fact lives in exactly
   one place. The deliberate exceptions are the device/service snapshots on
   `RepairTickets` (denormalization for historical accuracy) and the generated
   name columns (derived data computed by the database, not duplicated by the app).

2. **Generated columns.** `Users.FullName` and `DeviceCatalog.FullDisplayName` are
   `GENERATED ALWAYS AS ... STORED`: the database itself guarantees they match
   their source columns.

3. **CHECK constraints** guard enumerated values at the database level:
   - `Users.Role IN ('Customer','Staff','Admin','Courier')`
   - `DeviceCatalog.DeviceType` and `RepairServices.DeviceCategory` ∈
     `('Phone','Laptop','Computer')`
   - `InventoryParts.DeviceType` ∈ `('Phone','Laptop','Computer','Universal')`
   - `InventoryParts.QuantityInStock >= 0` and `ReorderLevel >= 0`
   - `Deliveries.Mode` ∈ `('Pickup','Walk-in','Return')`
   - `Deliveries.Status` ∈ `('Pending Approval','Awaiting Courier','Assigned',
     'Accepted','Picked Up','Delivered','Cancelled')`

4. **Unique constraints** prevent duplicates: one account per email, one ticket
   per `TicketCode`, one review per ticket, and one delivery per
   `(TicketId, Mode)` so a ticket has at most one pickup and one return leg.

5. **Soft delete over hard delete for accounts.** Accounts are archived, not
   removed, so repairs in progress and payment records are never orphaned. Only an
   explicit "permanent delete" action on a ticket removes a row, and even that is
   audited. Deleting a part intentionally cascades its movement ledger because the
   ledger has no meaning without the part.

6. **Append-only history.** Technician notes, stock movements, and payment
   references accumulate as bracketed entries (`[Cash settlement ₱X recorded…]`,
   `MAT-000123`), so each record reads like a timeline rather than a
   last-write-wins field.

7. **Indexes** are created on the access paths the UI actually uses: tickets by
   `UpdatedAt`, `Status`, `UserId`, `CustomerContact`; audit/login history by
   time; notifications by `(UserId, IsRead, CreatedAt)`; chat by conversation and
   unread state; deliveries by status, courier, and ticket; inventory by
   `(DeviceType, Category)`, low stock, and movement time; reviews by creation
   date. This keeps the dashboard, search, and notification badge fast as data
   grows.

---

## 5. How the main workflows move data

| Workflow | Tables touched |
|---|---|
| **Register** | `Users` (insert), `LoginHistory` (`Registered`), `AuditLogs`, `UserSavePoints` (initial path), `Notifications` (welcome + staff alert) |
| **Sign in** | `Users` (password check, rehash if legacy, `LastLoginAt`), `LoginHistory`, `AuditLogs`, reads `UserSavePoints` for redirect |
| **Book a repair** | validates against `DeviceCatalog` + `RepairServices` (price), inserts `RepairTickets`; a Lokomove home pickup also inserts a `Deliveries` row (`Mode = Pickup`, fee ₱99, `Pending Approval` → `Awaiting Courier`); writes `AuditLogs`, notifies the customer and all active staff |
| **Walk-in intake (staff)** | inserts `RepairTickets` with `IntakeChannel = Walk-in` (no delivery leg); links a registered customer by email/phone; writes `AuditLogs` |
| **Staff update / add-on quote** | updates `RepairTickets` status/notes (including `Diagnostics` and `Ready for Pickup`); a new quote sets `QuoteAmount/QuoteStatus = 'Pending'`; customer gets a notification |
| **Customer approves/declines quote** | `RepairTickets.QuoteStatus`, adds `QuoteAmount` to `EstimatedTotal` on approval, appends note, notifies staff, writes `AuditLogs` |
| **Payment (partial allowed)** | `RepairTickets.PaymentMethod`, `CashTendered`/`DigitalPaid`, `PaymentStatus`; advance payments post `Paid in Advance` until staff verifies; cash verification flips to `Paid` + `PaidAt`; every step is audited and notifies both sides |
| **Order review** | inserts `OrderReviews` (one per `TicketId`), writes `AuditLogs`, refreshes the rating summary |
| **Lokomove delivery** | inserts/updates `Deliveries` through `Pending Approval → Awaiting Courier → Assigned → Accepted → Picked Up → Delivered`; assignment and progress automatically post `ChatMessages` + `Notifications`; the rider fee and door collection live on the delivery row |
| **Inventory change** | updates `InventoryParts` and inserts `InventoryMovements` (movement-type reason + `BalanceAfter`) inside one transaction; creating a part writes its `Initial stock` (561) movement; writes `AuditLogs` |
| **Chat** | inserts `ChatMessages` (+ optional `ChatAttachments`), recipient unread count derived from `ReadAt`; a `Notifications` row points to the thread |
| **Delete account** | `Users.IsActive` + deletion audit fields → archive; tickets, payments, chat, reviews, and audit rows are preserved |

---

## 6. Summary for the defense

- The ERD is **ticket- and user-centric**: `RepairTickets` connects the customer
  (`Users`), the bookable devices (`DeviceCatalog`), and the priced services
  (`RepairServices`), and it stores the historical snapshot needed for receipts.
  `Users` anchors identity for every module.
- **Identity is soft-deletable** so business records survive staff deletions, with
  full audit trails (`AuditLogs`, `LoginHistory`).
- **Money and approvals are transparent**: partial payments, advance payments,
  cash verification, and add-on quote approval are all modeled as explicit fields
  with clear state transitions.
- **Operational extensions are separate modules**: Lokomove jobs live in
  `Deliveries`/`CourierProfiles` and stock lives in
  `InventoryParts`/`InventoryMovements`, so they never bloat the ticket record and
  can be reported independently.
- **Engagement features** (`Notifications`, `ChatMessages`, `ChatAttachments`,
  `OrderReviews`) are separate tables with their own lifecycles, so unread badges
  and ratings stay cheap to compute.
- The schema is **normalized except where history requires snapshots**, which is
  the correct trade-off for a repair-shop system where old invoices must never
  change.