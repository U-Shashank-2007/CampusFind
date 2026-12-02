# CampusFind

CampusFind is a campus lost-and-found application built with **ASP.NET Core MVC (.NET 10)**, **EF Core 10**, **ASP.NET Core Identity**, **SQL Server**, and **Bootstrap**.

## Current features

- Student registration, login, logout, profile editing, and role-based authorization
- Lost/found item reports with search, filtering, photos, editing, and deletion
- Ownership-aware report management and administrator review of reports
- Written ownership claims for verified found items, with administrator approval or rejection
- Student collection confirmation and archive of completed recoveries (database records preserved)
- Admin-assisted lost/found match review, report verification, and return authorization
- Rule-based similarity matching for reports, including pending reports in the Admin Recovery Center (not AI inference or proof of ownership)
- Administrator dashboard, user directory, and claims review

## Setup

1. Install .NET SDK 10 and SQL Server Express. Open `CampusFind.slnx` in Visual Studio 2026.
2. Configure `ConnectionStrings:DefaultConnection` in local settings. The default connection uses Windows Integrated Authentication and local SQL Server Express.
3. Run `dotnet restore CampusFind/CampusFind.csproj`.
4. Apply the committed EF Core migrations using Package Manager Console's `Update-Database`, or `dotnet ef database update --project CampusFind/CampusFind.csproj` with dotnet-ef installed.
5. Start from Visual Studio. The application verifies the database and initializes the Student/Admin roles on startup.

Public registration creates Student users only. A development-only first-administrator setup option exists when no Admin account has been provisioned and a private setup code is configured; see DEPLOYMENT.md. Never expose unrestricted Admin self-registration.

## Claim workflow

- Student submits a Found report.
- Administrator changes it to Verified.
- Another signed-in user selects **Submit Ownership Claim** on the item detail page and writes ownership evidence.
- Administrator reviews the claim from **Manage Claims**. Approval marks the item Claimed and rejects competing pending claims.
- Student collects the item physically and uses **My Claims → Confirm Collection & Archive**. The Found report becomes Resolved and the claim becomes Collected. If the student explicitly selects a matching Lost report, it also becomes Resolved.
- Archived records disappear from active Browse Items / My Reports / Admin Reports / claim lists, but remain available in collection history and report archives.

At most one claim per student/item and one approved claim per item are enforced by SQL Server indexes. Report deletion is blocked when a claim history exists.

## Matching workflow

From **My Reports** select **Find Matches**. Student-facing suggestions focus on verified counterpart reports. **Admin → Potential Matches** also shows Pending/Verified pairs so staff can verify each report, inspect evidence and authorize recovery. The engine uses category, name, description, location and dates within 60 days. Heuristic scores shortlist reports; they are **not ownership verification**.

## Verification

A GitHub Actions workflow builds the application with .NET 10 and runs a small set of deterministic matching smoke checks:

```sh
dotnet run --project CampusFind.Tests/CampusFind.Tests.csproj
```

The CI workflow is not a SQL Server integration test; test database migrations and account/claim flows locally before deployment. See [PRESENTATION_CHECKLIST.md](PRESENTATION_CHECKLIST.md) for an end-to-end demo and test procedure.

## Production checklist

- Do not commit credentials, API keys, sensitive student records, or actual uploaded item photos.
- Uploaded item images currently reside in public `wwwroot/uploads/items`; use secure private storage for sensitive information and add malware scanning if deployed.
- Email confirmation, password reset, MFA, campus-only student validation, retention policy, and notification delivery are not implemented.
- Configure secure admin provisioning, monitoring, backups, authorization review, and SQL Server integration testing before campus-wide use.
