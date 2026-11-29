using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using CampusFind.Data;
using CampusFind.Models;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// 1. REGISTER SERVICES
// ==========================================

builder.Services.AddControllersWithViews();

// ==========================================
// 2. DATABASE CONNECTION
// ==========================================

var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "DefaultConnection was not found.");

var databaseProvider = builder.Configuration["DatabaseProvider"] ?? "SqlServer";

// Render provides a PostgreSQL URI in the database dashboard.
// Accept that URI via the DATABASE_URL environment variable without
// exposing credentials in appsettings.json or repository history.
if (databaseProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
{
    var postgresUrl = builder.Configuration["DATABASE_URL"];
    if (!string.IsNullOrWhiteSpace(postgresUrl))
    {
        var uri = new Uri(postgresUrl);
        if (uri.Scheme != "postgresql" && uri.Scheme != "postgres")
            throw new InvalidOperationException("DATABASE_URL must be a PostgreSQL URL.");
        var login = uri.UserInfo.Split(':', 2);
        if (login.Length != 2 || string.IsNullOrWhiteSpace(uri.Host))
            throw new InvalidOperationException("Invalid PostgreSQL DATABASE_URL.");

        var pg = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(login[0]),
            Password = Uri.UnescapeDataString(login[1]),
            SslMode = Npgsql.SslMode.Prefer,
            Timeout = 15
        };
        connectionString = pg.ConnectionString;
    }
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (databaseProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
        options.UseNpgsql(connectionString);
    else if (databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        options.UseSqlServer(connectionString);
    else
        throw new InvalidOperationException("Unsupported DatabaseProvider.");
});

// ==========================================
// 3. ASP.NET CORE IDENTITY
// ==========================================

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    // Password configuration

    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;

    // User configuration

    options.User.RequireUniqueEmail = true;

    // Account lockout configuration

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;

    options.Lockout.DefaultLockoutTimeSpan =
        TimeSpan.FromMinutes(15);

    // Email verification
    // Temporarily disabled for development

    options.SignIn.RequireConfirmedEmail = false;
    options.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// ==========================================
// 4. AUTHENTICATION COOKIE CONFIGURATION
// ==========================================

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "CampusFind.Auth";

    options.Cookie.HttpOnly = true;

    options.Cookie.SecurePolicy =
        CookieSecurePolicy.Always;

    options.Cookie.SameSite = SameSiteMode.Lax;

    options.LoginPath = "/Account/Login";

    options.AccessDeniedPath = "/Account/AccessDenied";

    options.ExpireTimeSpan = TimeSpan.FromMinutes(60);

    options.SlidingExpiration = true;
});

// ==========================================
// 5. AUTHORIZATION SERVICES
// ==========================================

builder.Services.AddAuthorization();

// ==========================================
// 6. BUILD APPLICATION
// ==========================================

var app = builder.Build();

// ==========================================
// 7. CONFIGURE HTTP REQUEST PIPELINE
// ==========================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();

app.UseAuthorization();

app.MapStaticAssets();

// ==========================================
// 8. CONFIGURE DEFAULT ROUTING
// ==========================================

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}"
)
.WithStaticAssets();

// ==========================================
// 9. INITIALIZE DATABASE AND APPLICATION ROLES
// ==========================================

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var logger = services
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("CampusFind.Initialization");

    try
    {
        var context = services
            .GetRequiredService<ApplicationDbContext>();

        var roleManager = services
            .GetRequiredService<RoleManager<IdentityRole>>();

        logger.LogInformation(
            "Starting CampusFind initialization.");

        // Verify database connection

        if (!await context.Database.CanConnectAsync())
        {
            throw new InvalidOperationException(
                "Unable to connect to the CampusFind database.");
        }

        var connection = context.Database.GetDbConnection();

        logger.LogInformation(
            "Database connection successful.");

        logger.LogInformation(
            "Database server: {Server}", connection.DataSource);

        logger.LogInformation(
            "Database: {Database}", connection.Database);

        // The existing migrations target SQL Server. On a fresh Render PostgreSQL
        // demonstration database, initialize the provider-specific schema directly.
        // For long-term production deployments, use dedicated PostgreSQL migrations.
        if (context.Database.IsNpgsql())
        {
            await context.Database.EnsureCreatedAsync();
        }
        else
        {
            var pendingMigrations = await context.Database.GetPendingMigrationsAsync();
            if (pendingMigrations.Any())
                throw new InvalidOperationException(
                    "Pending SQL Server migrations. Run Update-Database first.");
        }

        // Initialize application roles

        string[] roles = { "Student", "Admin" };

        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(
                    new IdentityRole(role));

                if (!result.Succeeded)
                {
                    var errors = string.Join(", ",
                        result.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Unable to create role {role}: {errors}");
                }

                logger.LogInformation(
                    "Role created successfully: {Role}", role);
            }
            else
            {
                logger.LogInformation(
                    "Role already exists: {Role}", role);
            }
        }

        // Verify stored roles

        var availableRoles = await roleManager.Roles
            .Select(role => role.Name)
            .ToListAsync();

        logger.LogInformation(
            "Available roles: {Roles}",
            string.Join(", ", availableRoles));

        // One-time initial administrator provisioning.
        // Only the Render operator can set these private environment variables.
        // Requiring BOTH the existing account email and its registration number
        // prevents a display-name change or public registration from granting roles.
        // Never place an administrator password or bootstrap account in source code.
        var bootstrapEmail = builder.Configuration["AdminBootstrap:Email"]?.Trim();
        var bootstrapRegNumber =
            builder.Configuration["AdminBootstrap:RegistrationNumber"]?.Trim();

        if (!string.IsNullOrWhiteSpace(bootstrapEmail) &&
            !string.IsNullOrWhiteSpace(bootstrapRegNumber))
        {
            var adminRole = await roleManager.FindByNameAsync("Admin")
                ?? throw new InvalidOperationException("Admin role has not been created.");

            // Provision the first administrator only. Subsequent role changes
            // must be performed by an authorized administrator.
            var hasAdmin = await context.UserRoles
                .AnyAsync(ur => ur.RoleId == adminRole.Id);

            if (!hasAdmin)
            {
                var userManager = services
                    .GetRequiredService<UserManager<ApplicationUser>>();

                var designatedUser =
                    await userManager.FindByEmailAsync(bootstrapEmail);

                if (designatedUser == null ||
                    !string.Equals(
                        designatedUser.RegistrationNumber,
                        bootstrapRegNumber,
                        StringComparison.OrdinalIgnoreCase))
                {
                    logger.LogWarning(
                        "Admin bootstrap skipped: designated existing account not found or identifiers do not match.");
                }
                else if (!await userManager.IsInRoleAsync(designatedUser, "Admin"))
                {
                    var grant = await userManager.AddToRoleAsync(
                        designatedUser, "Admin");

                    if (!grant.Succeeded)
                    {
                        var errors = string.Join("; ",
                            grant.Errors.Select(e => e.Description));
                        throw new InvalidOperationException(
                            "Unable to provision initial administrator: " + errors);
                    }

                    logger.LogWarning(
                        "Initial administrator role successfully provisioned. Remove AdminBootstrap environment variables after confirming access.");
                }
            }
        }

        logger.LogInformation(
            "CampusFind initialization completed successfully.");
    }
    catch (Exception exception)
    {
        logger.LogCritical(
            exception,
            "CampusFind initialization failed.");

        throw;
    }
}

// ==========================================
// 10. RUN APPLICATION
// ==========================================

app.Run();