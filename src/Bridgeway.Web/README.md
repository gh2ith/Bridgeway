# Bridgeway ASP.NET Core application

Open `Bridgeway.sln` at the repository root in Visual Studio 2026 with the ASP.NET and web development workload and .NET 10 SDK. Set `Bridgeway.Web` as the startup project, select the **Bridgeway** profile, and press F5 or Ctrl+F5.

From the repository root:

```powershell
dotnet build Bridgeway.sln
dotnet run --project src/Bridgeway.Web --launch-profile Bridgeway
dotnet publish src/Bridgeway.Web -c Release -o output/publish/Bridgeway.Web
```

The default development address is `http://localhost:8081`. Use the configured origin for Clerk sign-in. The optional HTTPS profile requires trusting the ASP.NET Core development certificate.

## Editing

This is the working Razor Pages frontend. Each screen has a compiled `.cshtml` view and a C# PageModel under `Pages`. `_Layout.cshtml` supplies the document shell and ordered resource sections. Sidebar partials retain each screen's existing markup and JavaScript hooks. `BridgewayPageModel` supplies titles, page identifiers and presentation role context. The role query parameter is not an authorization mechanism.

Shared CSS, JavaScript and vendor libraries live under `wwwroot/shared`; page-specific CSS and JavaScript live under `wwwroot/page-assets`; media lives under `wwwroot/assets`. Stylesheet and script ordering is deliberately preserved. JavaScript uses canonical Razor URLs and the HTML `data-page` identifier rather than the old file-based URL assumptions.

| Workspace | Route |
| --- | --- |
| Home | `/` |
| Sign in | `/Account/Login` |
| Account settings | `/Account/Settings?role=student` |
| Student | `/Student/Dashboard` |
| Student profile | `/Student/Profile` |
| Company | `/Company/Dashboard` |
| Internship listings | `/Company/Listings` |
| Post/edit internship | `/Company/PostInternship` |
| Company profile | `/Company/Profile` |
| College | `/College/Dashboard` |
| Academic supervisor | `/Supervisor/Dashboard` |
| Platform administrator | `/Platform/Dashboard` |
| Database reference | `/Reference/Database` |

Company Applications and College RegisterStudent routes redirect into the existing dashboard workspaces. Previous `/pages/.../*.html`, `/index.html`, and database-reference URLs redirect to Razor routes, retaining query parameters and browser fragments. Attendance, meetings, reports, support and other dashboard sections retain their existing hash routes.

## Persistence and backend scope

The signed-in Razor portals use Clerk and the SQL Server application database. Apply the EF Core migrations to the configured database before running a new build:

```powershell
dotnet ef database update --project src/Bridgeway.Web
```

Company task attachments and student submission PDFs are stored in SQL Server. Each PDF is limited to 1 MB, and each student submission can include up to five PDFs. Placements control who can download an attachment. Older metadata-only entries retain their filenames and need the original files to be attached again in an editable week or new submission version.

Courses, checkout and AI matching retain their existing unconnected behavior. Implement their backend services separately using the established database and workflow requirements. Read the repository's `AGENTS.md` before changing any behavior.

The database reference exposes only its diagrams and four allowlisted schema/setup documents. Before external deployment, decide whether to expose the database reference.

## Clerk authentication

The default `Bridgeway` profile uses Clerk at `http://localhost:8081/Account/Login`. On the provisioned workstation, .NET user-secrets contain the development instance settings and a connection to the `Bridgeway` database (renamed from `Bridgeway_Validation_Clerk` on 6 December 2026). The five role email aliases are `platform`, `college`, `company`, `supervisor` and `student`, each followed by `+clerk_test@example.com`. Use the generated test password and enter Clerk’s development verification code `424242` if prompted. Test passwords are stored in `%USERPROFILE%/.codex/local-accounts/bridgeway-clerk-pilot.accounts.dpapi`, encrypted for the current Windows user.

On the sign-in page, “Forgot password?” sends a one-time Clerk password reset code to the account email. Enter that code in Bridgeway and choose a new password. Clerk signs out other sessions after the reset. Enable email under **User & authentication** in the Clerk Dashboard.

Bridgeway manages roles and organization boundaries in SQL Server. Clerk handles authentication, password updates, and session revocation. Administrators continue to create, import, update and deactivate accounts in Bridgeway. Each Clerk login is linked to its Bridgeway record through `ExternalAuthSubject`. The `Bridgeway Legacy` profile is available for rollback on the original development database.

Set these values using .NET user-secrets for development or environment variables on the server for production.

| Environment variable | Purpose |
| --- | --- |
| `Clerk__Issuer` | HTTPS Frontend API URL for the Clerk instance. |
| `Clerk__Origin` | Exact application origin, including the scheme and port. Production requires HTTPS. |
| `Clerk__PublishableKey` | Publishable key for the same Clerk instance. |
| `Clerk__SecretKey` | Server-only key for the same Clerk instance. |
| `ConnectionStrings__BridgewayApp` | Application SQL Server connection string. |

Use a Clerk instance with restricted signup, administratively managed email addresses, and password authentication. Match the instance to the environment using test keys in development and live keys in production. Apply EF Core migrations before starting the app. Run `dotnet run --project tools/BootstrapPlatformAdmin` for a database with no Platform Admin. For production, pass `-- --production` and supply the production environment variables to the command.

## Migration verification

`tools/migrate-razor.py` records the initial import process. Do not rerun it over later Razor edits without reviewing the diff. `migration-manifest.json` lists the source-to-Razor mapping and compatibility redirects. The original root `pages`, `shared`, and `assets` folders remain the preserved static reference; edit this project for continued ASP.NET development.

Run `tools/check-razor-migration.cjs` from the repository root for route/resource checks. Run the existing model tests with this project's `wwwroot` as the working directory to test the migrated scripts. `tools/razor-browser-qa.cjs` checks all screens, role settings, deep links, storage reloads, student navigation and mobile layouts using an isolated Playwright browser and the app on port 5080.

Initial verification on 3 November 2026: solution build and Release publish passed with no warnings or errors; 74 existing model tests passed against the migrated JavaScript; six migration checks passed against development and published output. Browser checks covered all 15 page routes, five settings roles, seven mobile views, legacy query/hash redirects, single active student navigation, and reload persistence. The existing QR attendance, academic meeting lifecycle and combined student meeting hub browser checks also passed against the Razor application, including QR image decoding, correction history, confirmation, rescheduling, cancellation, original application updates and role scoping.
