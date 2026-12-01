# How to run AMR Tech Hub

**Live link (works on any device): <https://amr-tech-hub-zy3e.onrender.com>**

The free server sleeps after ~15 minutes idle, so the first visit after a break can take 30–60 seconds to wake.

You can also run it on this PC. You need two things: **this folder** and **one free Postgres database** (Supabase).
The app creates every table, index, and the demo data by itself on first start — there is no SQL script to import.

---

## 1. Create the free database (once, ~2 minutes)

1. Go to <https://supabase.com> → sign in → **New project**.
   - Name: `amr-tech-hub`
   - Region: **Southeast Asia (Singapore)**
   - Database password: choose one and write it down (needed in step 2).
2. Wait until the dashboard says the project is ready.
3. Open **Project Settings (gear) → Database → Connection string** and pick the **Session pooler** tab.
   Copy the whole string. It looks like:
   ```
   postgresql://postgres.abcdefgh:PASSWORD@aws-0-ap-southeast-1.pooler.supabase.com:5432/postgres
   ```

> Use **Session pooler**, not "Direct connection" — direct is IPv6-only and will not connect from most PCs.

## 2. Point the app at that database

Open [AMRTechHub/appsettings.json](file:///C:/Users/cabuh/Documents/Qoder/2026-11-30/deb1f5b4/AMRTechHub/appsettings.json) and replace the `DefaultConnection` value
with the string you copied. If it still shows `[YOUR-PASSWORD]`, put your password there.

Paste the `postgresql://...` form exactly as Supabase gives it — the app converts it automatically.
If your password contains `@ # % /` and you use the `Host=...` form instead, percent-encode those characters (`@` → `%40`).

Alternatively, skip editing the file and set a system environment variable `AMRTECHHUB_DB` to the same string (it overrides the file).

## 3. Run it

**Visual Studio (recommended — already installed on this PC)**

1. Double-click `AMRTechHub.sln`.
2. Press **F5** (or the green Start button).
3. The browser opens at `https://localhost:53129`.

**Command line** (if you prefer)

```bash
cd AMRTechHub
dotnet run
```
→ `http://localhost:53130`

On first start you will see the console log the database being created and seeded. Refresh the page if the first request arrives before it finishes.

## 4. Log in

There is one sign-in form for everyone — the account's role decides which workspace opens.

- **Admin (manage everything):** `admin@amrtechhub.com` / `AmrTech123!`
  Opens the **Admin Console**: user and role management, password resets, deactivate accounts,
  Staff/Admin account creation, sign-in history, audit log, and the printable summary report.
- **Staff:** `renzo@amrtechhub.com` or `staff@amrtechhub.com` / `AmrTech123!`
  Opens the Staff Workspace (tickets, catalog, accounts). Admins can open it too.
- **Customer:** `alex.rivera@example.com` or `maria.santos@example.com` / `AmrTech123!`,
  or use **Create an account** at the bottom of the sign-in page — public signup creates Customer accounts only.

If a seeded account rejects the password, open **Supabase → SQL Editor** and run
[`SQL-set-demo-passwords.sql`](file:///C:/Users/cabuh/Documents/Qoder/2026-11-30/deb1f5b4/SQL-set-demo-passwords.sql) once.
It resets all five seeded accounts to `AmrTech123!`
(the app upgrades the hash to PBKDF2 on the first successful login).

> Staff and Admin accounts are never created from the public sign-up form. An Administrator
> creates them under **Admin Console → Team Accounts**, which keeps privileged access controlled.

## Open it from your phone (same Wi-Fi)

1. In `AMRTechHub/Properties/launchSettings.json` change `applicationUrl` to
   `https://0.0.0.0:53129;http://0.0.0.0:53130` and run again.
2. Allow the app through the Windows Firewall prompt.
3. On the phone, open `http://<your-PC-IPv4>:53130` (find the IP with `ipconfig`).

For a public link that works on any network, deploy it once — see [README-DEPLOY.md](file:///C:/Users/cabuh/Documents/Qoder/2026-11-30/deb1f5b4/README-DEPLOY.md).

---

## Troubleshooting

| Symptom | Cause / fix |
|---|---|
| Console: `Database initialization note: ...` | The connection string is wrong. Check host, password, and that you used the **Session pooler** string. The app still starts, but login will fail. |
| Login says invalid password for a demo account | Run `SQL-set-demo-passwords.sql` in the Supabase SQL Editor (only needed once). |
| Signed in but landed in the wrong workspace | The portal follows the account's stored role: Admin → Admin Console, Staff → Staff Workspace, Customer → repair portal. Check which account was used. |
| `dotnet` not recognised | Use Visual Studio instead of the command line. |
| Supabase project "paused" | Free projects pause after ~1 week idle — open the dashboard and click **Restore**. |
| Page loads but styling is missing | Bootstrap comes from a CDN; check the internet connection. |
