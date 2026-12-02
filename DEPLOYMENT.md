# CampusFind deployment: .NET 10 + SQL Server

## Important: GitHub Pages cannot run this project

CampusFind uses a server-rendered ASP.NET Core MVC backend, ASP.NET Core Identity, EF Core, and SQL Server. GitHub Pages only serves static HTML/CSS/JS. For real accounts, uploads and database-backed claims use a .NET-capable hosting service (for example Azure App Service with Azure SQL, or a container host with a separately provisioned SQL Server).

## Container hosting

A multistage `Dockerfile` is included at the repository root, listening on port **8080**.

1. Provision a SQL Server instance reachable from your hosting platform; local Windows `localhost\\SQLEXPRESS` cannot be reached by a cloud container. Azure SQL is a common option.
2. Create an application database and apply all committed EF Core migrations **before starting the app**. CampusFind deliberately refuses startup while migrations are pending. Use `dotnet ef database update --project CampusFind/CampusFind.csproj` from a trusted machine connected to the target database, with SQL credentials supplied through a secure environment variable or secrets manager.
3. Set the hosting environment variable **`ConnectionStrings__DefaultConnection`** to your cloud database connection string. Never commit production credentials.
4. Deploy using the root `Dockerfile`, serving internal HTTP port **8080** behind the host's HTTPS termination. Configure the host's own TLS, DNS, and health checks.
5. Provision an Admin account using a protected operational procedure. Public registration assigns Student, not Admin.

## Files and persistence

Uploaded photographs are currently written to `wwwroot/uploads/items` inside the application. **Container filesystems are often ephemeral**, so those files may disappear during redeployment or container restart. Configure persistent volume storage with a suitable mount strategy or change the upload service to external object storage before accepting real users. Do not store confidential evidence in public static assets.

## Security and verification

The GitHub Actions pipeline verifies package restoration, compilation, and basic matching rules. It does **not** validate SQL Server connectivity, migrations on a live database, login/logout, multi-user claim approval, image persistence, or security against a public production deployment.

Required before public launch: enforce a real institutional registration policy, enable email verification and password recovery, add monitoring/backups, adopt protected uploads/storage, and perform a full end-to-end QA pass. Any link for a container-hosted app can be provided **only after a hosting service has actually deployed it successfully**.

## Render demonstration deployment with PostgreSQL

CampusFind now supports either SQL Server (default for Visual Studio) or PostgreSQL (for Render). The existing SQL Server migrations remain untouched.

1. In the Render dashboard open the PostgreSQL database **campusfind-db** and copy its **Internal Database URL**.
2. Open the **campusfind** web service → **Environment**. Add `DatabaseProvider` with value `Postgres` and `DATABASE_URL` with the private Internal Database URL. Never paste credentials into GitHub or chat.
3. Save the environment variables; Render will redeploy the latest commit. The app creates a new PostgreSQL demonstration schema on startup via `EnsureCreatedAsync`. **This is not a migration strategy for a long-lived database**; schema changes on an existing PostgreSQL database require dedicated Npgsql migrations.
4. Verify student registration, login, reporting, admin review, and claims after startup.

The Render free PostgreSQL tier has an expiration date and should be used only for demonstration. Uploaded images saved to the container filesystem are **ephemeral** and can be lost on redeployment. For sustainable production use, move photos to persistent object storage, implement PostgreSQL migrations, and upgrade to a durable database.


## Initial administrator account

New users always register with the Student role. To provision the **first** administrator in an otherwise admin-free database:

1. Create and sign in to the specific existing account that should receive administrator privileges.
2. In your trusted host's **private environment variables**, set `AdminBootstrap__Email` to that account's exact email address and `AdminBootstrap__RegistrationNumber` to that account's exact university registration number. The application requires both to match the same stored account.
3. Redeploy/restart once. In startup logs confirm `Initial administrator role successfully provisioned`. If the identifiers do not match, the role is **not** granted.
4. **Remove both bootstrap environment variables after success**, and redeploy/restart. Sign out and sign back in to refresh the authorization cookie.

This mechanism operates only while **no** user has the Admin role. It cannot be triggered through public account registration or profile editing. No administrator password or automatic privileged registration is in source control. It is intended for initial setup, **not** a general administrator-management interface. For production, additionally enforce verified institutional emails and a documented admin approval process.

## Local Visual Studio: create the first administrator from Register

This optional development-only workflow provides **Student** and **Administrator** choices on the regular Register page. The Administrator choice appears only while **no Admin account exists** in your current local database and you have set a sufficiently long private setup code. Admin is never a freely selectable public role on deployed environments.

From the solution directory, enable .NET user secrets (if not already enabled) and configure a **unique code of at least 24 characters**:

```powershell
dotnet user-secrets init --project CampusFind/CampusFind.csproj
dotnet user-secrets set "LocalAdminSignup:SetupCode" "REPLACE_WITH_YOUR_OWN_RANDOM_24_PLUS_CHARACTER_CODE" --project CampusFind/CampusFind.csproj
```

Replace the placeholder with a high-entropy code created privately on your machine; never check the code into appsettings.json, source code, GitHub, or screenshots. Start CampusFind using the **Development** environment and make sure SQL Server is running with the existing EF Core migrations applied.

Open `https://localhost:<your-port>/Account/Register`, select **Administrator**, provide the setup code and usual registration details, and submit. The server verifies the code and that no Admin exists before granting the role; normal Student registration remains available. Upon success, you'll be signed in and redirected to the Admin Dashboard.

Remove the code afterwards:

```powershell
dotnet user-secrets remove "LocalAdminSignup:SetupCode" --project CampusFind/CampusFind.csproj
```

The administrator role remains assigned in the local database. If you already have an administrator, the choice does not appear—use the existing administrator account; the one-time bootstrap cannot create additional admins. Production role assignment must use a restricted administrator-management workflow, not public registration.
