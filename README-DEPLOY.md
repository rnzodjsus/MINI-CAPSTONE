# Deploying AMR Tech Hub to Supabase + Render

The app now runs on PostgreSQL (it previously used SQL Server). Supabase hosts the
database; Render runs the ASP.NET Core app in the Docker container defined by
`Dockerfile` at the repository root. The database schema and seed data are created
automatically the first time the app starts — nothing to run in SQL by hand.

## 1. Create the Supabase project

1. Open https://supabase.com/dashboard and sign in (the account already has an org).
2. **New project** -> name `amr-tech-hub`, region **Southeast Asia (Singapore)**,
   generate a database password and save it.
3. Wait until the project status is **Active/Healthy** (about 2 minutes).
4. Go to **Project Settings -> Database -> Connection string** and copy the
   **Session pooler** string (not "Direct connection" — Direct is IPv6-only).

The pooler string looks like:

```
postgresql://postgres.abcdefghijklm:[YOUR-PASSWORD]@aws-0-ap-southeast-1.pooler.supabase.com:5432/postgres
```

## 2. Put the code on GitHub

Render deploys from a Git repository. From the project root:

```bash
git init
git add Dockerfile .dockerignore render.yaml AMRTechHub AMRTechHub.sln
git commit -m "AMR Tech Hub on PostgreSQL for Render + Supabase"
```

Create an empty repository on GitHub (public or private, e.g. `amr-tech-hub`), then:

```bash
git remote add origin https://github.com/<your-username>/amr-tech-hub.git
git branch -M main
git push -u origin main
```

## 3. Deploy on Render

1. Sign in at https://dashboard.render.com with the same GitHub account.
2. **New -> Blueprint** (recommended, reads `render.yaml`) and pick the repository.
   Alternatively: **New -> Web Service** -> pick the repo -> Runtime **Docker**.
3. When Render asks for the `AMRTECHHUB_DB` value, paste the Supabase **Session
   pooler** connection string from step 1.4.
4. Click **Apply / Deploy**. The first Docker build takes a few minutes.
5. Open the service URL (e.g. `https://amr-tech-hub.onrender.com`). The first request
   creates the tables and seeds the catalog, demo users, and demo tickets.

Free-plan behavior: the service sleeps after ~15 minutes without traffic and takes
about a minute to wake on the next visit.

## 4. (Optional) Vercel launcher page

The `vercel-launcher/` folder holds a single branded page with one "Launch the app"
button. Once Render shows the service URL, update the `href` in
`vercel-launcher/index.html` to that URL, then publish:

```bash
cd vercel-launcher
npx vercel deploy --prod
```

Accept the defaults (scope, project name `amr-tech-hub`). Vercel prints the public
link, e.g. `https://amr-tech-hub.vercel.app`, which opens the app on any device.

## Social sign-in (Google / Apple)

The "Continue with Google / Apple" buttons on the login page run a real OAuth 2.0
authorization-code flow. Social sign-in always produces or uses a **Customer**
account: an existing Staff/Admin email is refused, and a new email is provisioned
as a Customer with a placeholder mobile number.

Both providers are off until credentials are supplied as environment variables.
Without them the buttons explain that social sign-in is not enabled yet.

### Google (free)

1. Open <https://console.cloud.google.com> and create (or pick) a project.
2. **APIs & Services -> OAuth consent screen**: choose *External*, fill the app name
   and support email, and add the scopes `email` and `profile`.
3. **APIs & Services -> Credentials -> Create credentials -> OAuth client ID**,
   application type **Web application**.
4. Under **Authorized redirect URIs** add exactly:
   - `https://YOUR-RENDER-URL/Home/SignInGoogleCallback` (e.g. `https://amr-tech-hub-zy3e.onrender.com/Home/SignInGoogleCallback`)
   - `http://localhost:5087/Home/SignInGoogleCallback` (only if you also run it locally)
5. Copy the **Client ID** and **Client secret**.
6. In Render: **Environment -> Add Environment Variable**
   - `Google__ClientId` = the client ID
   - `Google__ClientSecret` = the client secret
7. Save; Render redeploys and the Google button starts working.

### Apple (requires a paid Apple Developer account, 99 USD/year)

Apple only issues sign-in credentials to members of the Apple Developer Program.
Once you have one, create a **Services ID** under *Certificates, Identifiers &
Profiles -> Identifiers*, enable *Sign In with Apple*, register the domain and
Return URL `https://YOUR-RENDER-URL/Home/SignInAppleCallback`, and download a
`.p8` key. Then set in Render:

- `Apple__ClientId` = the Services ID (e.g. `com.yourteam.amrtechhub.web`)
- `Apple__TeamId` = your 10-character Team ID
- `Apple__KeyId` = the Key ID of the `.p8` key
- `Apple__PrivateKey` = the full contents of the `.p8` file (`\n` line breaks are fine)

Apple also requires the domain-association file Apple gives you to be reachable at
`https://YOUR-RENDER-URL/.well-known/apple-developer-domain-association.txt`; place it
in `AMRTechHub/wwwroot/.well-known/` and redeploy.

Optional: set `OAuth__RedirectBase` (e.g. `https://amr-tech-hub-zy3e.onrender.com`) if
the app ever runs behind a proxy that hides the public HTTPS scheme.

## Local development

Local runs now need PostgreSQL too. Create a database, then either edit
`AMRTechHub/appsettings.json` or set an environment variable before `dotnet run`:

```bash
AMRTECHHUB_DB="Host=localhost;Port=5432;Database=amrtechhub;Username=postgres;Password=postgres" dotnet run --project AMRTechHub
```

Tests use `AMRTECHHUB_TEST_DB` (defaults to a local `amrtechhub_tests` database).
To run them against a shared database without touching real data, add
`Search Path=amrtests` to the test connection string; the fixture creates and uses
that schema in isolation.
