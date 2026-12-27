# Bridgeway

Bridgeway manages college internships from application through training and certification. It provides workspaces for students, host companies, academic supervisors, college administrators, and platform administrators.

[**Download the presentation (ZIP)**](https://github.com/gh2ith/Bridgeway/raw/main/docs/presentation/Bridgeway-Presentation.zip) · [Presentation controls](#presentation) · [Run locally](#run-locally)

## What it covers

- Companies publish internship listings for platform approval, review applications, and schedule interviews.
- Students apply, submit weekly task evidence, and track training progress and attendance.
- Companies submit weekly training reports and final evaluations. Academic supervisors verify reported hours and submit a separate academic assessment.
- College administrators manage training requirements, supervisor assignments, placements, and certificate issuance.
- The platform includes QR attendance, academic meetings, and routed support tickets.

## Presentation

The original 13-scene presentation follows an internship from application to certification. Extract the ZIP and open `Bridgeway-Presentation.html` in a desktop browser. It runs offline without the application or database.

| Key | Action |
| --- | --- |
| Right arrow or Space | Advance one step |
| Left arrow | Go back one step |
| O / Esc | Open or close the scene overview |
| F | Toggle full screen |
| N | Show or hide speaker notes |
| M | Toggle sound |
| B | Blank or restore the screen |

## Technology

- **.NET 10 and ASP.NET Core** for the application and its C# APIs
- **Razor Pages** for the interface, with browser JavaScript for interactions
- **Entity Framework Core and SQL Server** for workflow data and migrations
- **Clerk** for sign-in, with role and organization access enforced by Bridgeway

## Run locally

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), SQL Server, and the [EF Core CLI](https://learn.microsoft.com/ef/core/cli/dotnet). Set up a Clerk development instance and configure it for `http://localhost:8081`.

Set the following values in .NET user-secrets for the `src/Bridgeway.Web` project. Keep credentials out of source control.

| Configuration key | Value |
| --- | --- |
| `ConnectionStrings:BridgewayApp` | Connection string for your SQL Server database |
| `Clerk:Issuer` | Clerk Frontend API URL for your development instance |
| `Clerk:Origin` | `http://localhost:8081` |
| `Clerk:PublishableKey` | Clerk development publishable key |
| `Clerk:SecretKey` | Clerk development secret key |

Use `dotnet user-secrets set "<key>" "<value>" --project src/Bridgeway.Web` for each setting. Then run these commands from the repository root:

```powershell
dotnet build Bridgeway.sln
dotnet ef database update --project src/Bridgeway.Web
dotnet run --project src/Bridgeway.Web --launch-profile Bridgeway
```

Open [http://localhost:8081/](http://localhost:8081/). On a fresh database, follow the [application setup guide](src/Bridgeway.Web/README.md) to bootstrap the first platform administrator. Accounts are provisioned by administrators.

## Project layout

| Path | Contents |
| --- | --- |
| `src/Bridgeway.Web/Pages` | Razor pages and page models |
| `src/Bridgeway.Web/Api` and `Services` | API endpoints and workflow rules |
| `src/Bridgeway.Web/Data` | EF Core models and migrations |
| `src/Bridgeway.Web/wwwroot` | Styles, browser scripts, and assets |
| `tools` | Bootstrap, seed, and verification tools |
| `database` | SQL schema and reference material |

The browser-only prototype is available in the repository history. The current application lives in `src/Bridgeway.Web`.

## AI features

The optional help chat uses a separately configured local llama.cpp model server. Model files are supplied separately. CV-to-internship matching is planned.
