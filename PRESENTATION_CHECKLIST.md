# CampusFind — local presentation checklist (December 2026)

## Scope

Demonstration uses local Visual Studio / `https://localhost:7117` and the `CampusFindDB` database on SQL Server Express. GitHub Pages is a static showcase only. Do not depend on Render availability for this demonstration.

## Before presenting

1. In Visual Studio, switch to the `master` branch and `git pull origin master`.
2. Run `dotnet restore` and `dotnet build CampusFind.slnx`, or use Visual Studio **Build → Rebuild Solution**.
3. Select **CampusFind** as the startup project and verify local SQL Server Express is running.
4. In Package Manager Console set Default Project to **CampusFind** and run `Update-Database`. Restart the app afterward.
5. Use an **existing Admin account**. The admin role is not granted based on the account's name or email prefix; it must exist in `AspNetUserRoles`.
6. Prepare two different student accounts (one Lost reporter, one Found reporter) and a verified Admin login.
7. Use a test Lost report and a test Found report in the same category, with comparable item names, dates, and locations. Do not use students' real identifiers or sensitive ID images in the presentation.
8. Confirm the Latest GitHub Actions `Build and verify CampusFind` run succeeds. Manual browser/SQL verification is still required.

## Suggested five-minute demonstration

1. **Home → Register/Login:** demonstrate authenticated Student and Admin roles.
2. **Report an Item:** add a Lost item from student A and a Found item from student B.
3. **Admin → Manage All Reports:** verify both reports. Show search and status filters.
4. **Admin → Potential Matches:** review the suggested pair and comparison explanation. Similarity is a hint, not proof of ownership.
5. **Student A → Browse Items → Found Item → Submit Ownership Claim:** enter item-specific evidence and submit.
6. **Admin → Manage Claims:** review the student evidence, then Approve. The Found report moves to **Claimed**.
7. **Student A → My Claims:** the approved claim displays a **Confirm Collection & Archive** button. Only after physical handover: check the receipt box, optionally select a matching Lost report, and confirm.
8. **Browse Items:** recovered/Resolved reports no longer appear among active items. **My Reports → View Archive** and **My Claims → Collection History** preserve the records.
9. **Admin → Manage All Reports → View Archive:** demonstrate recovery history, then return to the Admin Dashboard.

An alternative admin-assisted path is **Admin → Potential Matches → Authorize Return** after reviewing identity and ownership evidence; the claimant still confirms physical collection.

## Troubleshooting

- **My Reports 404:** ensure the local source includes `ItemsController.MyReports` and that the application was rebuilt and restarted after pulling.
- **Admin Reports says Access Denied:** sign in with an account that actually has the `Admin` role. Full name "Administrator" does not grant privileges.
- **No match found:** check that Lost and Found report categories match, item dates are within 60 days and descriptions/names overlap. Admin matching includes Pending and Verified reports; public claim creation requires Verified Found reports.
- **Cannot submit claim:** the Found item must be Verified, not owned by the claimant, and the claimant must not have an existing claim for that item.
- **Cannot approve claim:** Found report must still be Verified; an existing Approved claim blocks competing approvals.
- **Collection action missing:** claim must be Approved (not Pending/Rejected); the student must own the claim.
- **SQL invalid object AspNetUsers:** check the active database is **CampusFindDB**, not SQL Server's `master`.
- **Error about migrations:** run `Update-Database` against the local CampusFind SQL Server database.

## Safety, correctness and known limitations

- **Do not physically erase recovery records** when a user confirms collection. The application archives them using `Collected` (claim) and `Resolved` (item) status to preserve an audit trail.
- A Lost report is archived alongside a Found item **only if explicitly chosen** during the student's collection confirmation and validated as a plausible matching report. Otherwise it stays active for review.
- The matching engine is **rule-based**, not a trained ML ownership verifier. Admin approval requires human verification.
- SQL Server and PostgreSQL are different databases. Local users and items are not automatically synchronized with Render.
- Files uploaded into `wwwroot/uploads/items` reside on the app server filesystem and are not durable cloud object storage. Avoid claiming cloud-persistent photo storage.
- The app's production setup still needs verified-email flows, dedicated PostgreSQL migrations, durable image storage, stronger end-to-end tests, and audit-event tables. The current changes harden the demonstration but do not certify production readiness.
- For real users, require campus staff to verify pickup face-to-face and follow campus privacy and retention policies.
