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
