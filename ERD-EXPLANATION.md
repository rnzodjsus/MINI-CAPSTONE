# AMR Tech Hub — ERD Explanation

This document explains the Entity Relationship Diagram in `ERD.md` / `ERD.svg`:
what each table is for, how the tables relate, why the design looks the way it
does, and how the main workflows move data through the database.

---

## 1. Overview

AMR Tech Hub is a repair-shop management system for phones, laptops, and desktop
computers. The database runs on **PostgreSQL (hosted on Supabase)** and is created
automatically the first time the application starts.

The **9 tables** are organized into five functional groups:

| Group | Tables |
|---|---|
| Identity & access | `Users`, `LoginHistory` |
| Service catalog | `DeviceCatalog`, `RepairServices` |
| Booking & payment | `RepairTickets` |
| Customer engagement | `Notifications`, `ChatMessages` |
| Resilience & accountability | `UserSavePoints`, `AuditLogs` |

`RepairTickets` is the central table — it is the transaction record that almost
everything else supports.

---

## 2. Table-by-table explanation

### 2.1 Users

Stores one row per account, for both **Customers** and **Staff**. A single table
(with a `Role` column) is used instead of two separate tables because both roles
share the same identity fields (name, email, phone, password) and the system needs
to search, link, and audit users uniformly.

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
- **`IsActive` implements soft delete.** Deleting an account never removes rows —
  it flips `IsActive`, records `DeletedAt`, `DeletedByStaffId`, `DeletedByStaffName`,
  and recovery sets `LastRecoveredAt`. This preserves the customer's tickets,
  payments, chat, and history.

### 2.2 LoginHistory

One row per sign-in attempt — successful or failed — with the attempted email, the
role tab the user chose, the outcome (`Success`, `Failed`, `Registered`,
`PasswordReset`, `AccountRecovered`), and the timestamp. This gives the staff an
audit trail of who tried to log in and when, even for emails that don't exist.

### 2.3 AuditLogs

A system-wide activity log. Every meaningful action (booking, service price change,
payment, quote decision, account deletion/recovery, device model added) writes a row
with:

- **who** (`ActorUserId`, `ActorName`, `ActorRole`),
- **what** (`ActionType`, `TargetEntity`),
- **which record** (`TargetReference`, e.g. ticket `AMR-1042`),
- **why / details**, and when.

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
Original Battery Replacement", "Operating System Installation (Windows / macOS)",
"Virus & Malware Removal / System Cleanup"). Each row carries the base price,
turnaround estimate, and warranty days.

`IsActive` lets staff retire a service without deleting history; deleted services
are removed only through the explicit delete action, which is audited.

### 2.6 RepairTickets (central transaction table)

One row per repair booking. It records:

- **Identity:** `TicketCode` (`AMR-####`, unique), optional `UserId` (guest/walk-in
  bookings are allowed, so this is nullable), customer name and contact snapshot.
- **Device & service snapshot:** `DeviceType`, `DeviceModel`, `ServiceCategory`,
  `IssueDescription`, preferred date/time.
- **Workflow:** `Status` (`Booked → In Repair → Completed`, or `Cancelled`).
- **Money:** `EstimatedTotal`, partial payment fields `CashTendered` and
  `DigitalPaid`, `PaymentMethod` (e.g. "Cash + E-Wallet"), `PaymentStatus`
  (`Unpaid → Incomplete Payment → Pending Cash Verification → Paid`),
  `PaymentReference`, `PaidAt`.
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

### 2.7 UserSavePoints

One row per user (1:1). Stores the last visited page (`LastPath`), the ticket being
viewed (`LastTicketCode`), and the last action. After sign-in — or after recovering
a deleted account — the app redirects the user straight back to where they left off.

### 2.8 Notifications

The in-app notification bell. Each row is addressed to one user and carries a
category (`Booking`, `Payment`, `Chat`, `Repair Update`, `Account`…), a message, an
optional deep link (`LinkUrl`), and `IsRead`. The unread count shown in the navbar
is a simple aggregate over this table.

### 2.9 ChatMessages

Customer↔staff direct messaging. Each row has a `SenderUserId` and
`RecipientUserId` (both reference `Users`). A conversation is simply the set of
messages between two specific users. `ReadAt` being `NULL` is what produces the
unread badge; opening the thread stamps `ReadAt` for all incoming messages.
Business rule (enforced in code): a chat may only exist between one customer and
one staff member.

---

## 3. Relationships

### 3.1 Enforced foreign keys

| Parent | Child | Cardinality | Behavior |
|---|---|---|---|
| `Users` | `UserSavePoints` | 1 : 0..1 | `ON DELETE CASCADE` — the save point cannot exist without its user |
| `Users` | `Notifications` | 1 : 0..* | `ON DELETE CASCADE` — notifications belong to exactly one user |
| `Users` | `ChatMessages` (as sender) | 1 : 0..* | FK — proves every message has a real author |
| `Users` | `ChatMessages` (as recipient) | 1 : 0..* | FK — proves every message has a real recipient |

### 3.2 Logical references (no FK constraint)

| Reference | Why it is logical, not enforced |
|---|---|
| `RepairTickets.UserId → Users.UserId` | Nullable, because guests can book without an account. The app fills it when the booker is signed in. |
| `LoginHistory.UserId → Users.UserId` | Failed logins (unknown emails) have no user to point to; the row must still be recorded. |
| `AuditLogs.ActorUserId → Users.UserId` | Must survive account deletion; constraints would break the audit trail. |
| `RepairTickets.DeviceType + DeviceModel → DeviceCatalog` | Denormalized snapshot by display name, so old tickets stay accurate. |
| `RepairTickets.ServiceCategory → RepairServices` | Same reason: the price charged is stored on the ticket, not re-read from the catalog. |

Dotted lines in the diagram represent these logical relationships; solid lines are
real database constraints.

---

## 4. Design decisions and integrity rules

1. **Normalization.** User identity, catalog data, and ticket history are kept in
   separate tables (3NF), so each fact lives in exactly one place. The two
   deliberate exceptions are the device/service snapshots on `RepairTickets`
   (denormalization for historical accuracy) and the generated name columns
   (derived data computed by the database, not duplicated by the app).

2. **Generated columns.** `Users.FullName` and `DeviceCatalog.FullDisplayName` are
   `GENERATED ALWAYS AS ... STORED`: the database itself guarantees they match
   their source columns.

3. **CHECK constraints** guard enumerated values at the database level:
   - `Users.Role IN ('Customer','Staff')`
   - `DeviceCatalog.DeviceType` and `RepairServices.DeviceCategory` ∈
     `('Phone','Laptop','Computer')`

4. **Unique constraints** prevent duplicates: one account per email, one ticket
   per `TicketCode`.

5. **Soft delete over hard delete.** Accounts are archived, not removed, so repairs
   in progress and payment records are never orphaned. Only an explicit "permanent
   delete" action on a ticket removes a row, and even that is audited.

6. **Append-only history.** Technician notes and payment references accumulate with
   bracketed entries (`[Cash settlement ₱X recorded…]`), so the ticket reads like a
   timeline rather than a last-write-wins field.

7. **Indexes** are created on the access paths the UI actually uses: tickets by
   `UpdatedAt`, `Status`, `UserId`, `CustomerContact`; audit/login history by time;
   notifications by `(UserId, IsRead, CreatedAt)`; chat by conversation and unread
   state. This keeps the dashboard, search, and notification badge fast as data
   grows.

---

## 5. How the main workflows move data

| Workflow | Tables touched |
|---|---|
| **Register** | `Users` (insert), `LoginHistory` (`Registered`), `AuditLogs`, `UserSavePoints` (initial path), `Notifications` (welcome + staff alert) |
| **Sign in** | `Users` (password check, rehash if legacy, `LastLoginAt`), `LoginHistory`, `AuditLogs`, reads `UserSavePoints` for redirect |
| **Book a repair** | validates against `DeviceCatalog` + `RepairServices` (price), inserts `RepairTickets`, writes `AuditLogs`, notifies the customer and all active staff |
| **Staff update / add-on quote** | updates `RepairTickets` status/notes; a new quote sets `QuoteAmount/QuoteStatus='Pending'`; customer gets a notification |
| **Customer approves/declines quote** | `RepairTickets.QuoteStatus`, adds `QuoteAmount` to `EstimatedTotal` on approval, appends note, notifies staff, writes `AuditLogs` |
| **Payment (partial allowed)** | `RepairTickets.PaymentMethod`, `CashTendered`/`DigitalPaid`, `PaymentStatus`; staff verifies cash → `Paid` + `PaidAt`; every step is audited and notifies both sides |
| **Chat** | inserts `ChatMessages`, recipient unread count derived from `ReadAt`; a `Notifications` row points to the thread |
| **Delete / recover account** | `Users.IsActive` + deletion audit fields → archive; recovery restores flags, returns the user to `UserSavePoints.LastPath`, logs to `LoginHistory` and `AuditLogs` |

---

## 6. Summary for the defense

- The ERD is **ticket-centric**: `RepairTickets` connects the customer (`Users`),
  the bookable devices (`DeviceCatalog`), and the priced services
  (`RepairServices`), and it stores the historical snapshot needed for receipts.
- **Identity is soft-deletable** so business records survive staff deletions, with
  recovery and full audit trails (`AuditLogs`, `LoginHistory`).
- **Money and approvals are transparent**: partial payments, cash verification,
  and add-on quote approval are all modeled as explicit fields with clear state
  transitions.
- **Engagement features** (`Notifications`, `ChatMessages`) are separate tables, so
  they never bloat the business records, and unread badges are cheap aggregates.
- The schema is **normalized except where history requires snapshots**, which is
  the correct trade-off for a repair-shop system where old invoices must never
  change.
