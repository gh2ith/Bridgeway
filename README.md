<div align="center">

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/readme/bridge-builds-still.webp">
  <img src="docs/readme/bridge-builds.webp" width="100%" alt="A paper form falls into the canyon between a college and a city. Then a blue bridge builds itself across the gap, and five people stand on it: student, company, academic supervisor, college and platform admin.">
</picture>

# Bridgeway

### Every internship hour, verified.

One shared record for the whole college internship, from the first listing to the final certificate.

![.NET 10](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![Razor Pages](https://img.shields.io/badge/Razor_Pages-1D4ED8?style=for-the-badge) ![EF Core 10](https://img.shields.io/badge/EF_Core_10-6366F1?style=for-the-badge) ![SQL Server](https://img.shields.io/badge/SQL_Server-B91C1C?style=for-the-badge) ![Clerk](https://img.shields.io/badge/Clerk_sign--in-0F172A?style=for-the-badge)

[**Project overview**](MASTERPIECE.md) &nbsp;•&nbsp; [**Download the presentation**](https://github.com/gh2ith/Bridgeway/raw/main/docs/presentation/Bridgeway-Presentation.zip) &nbsp;•&nbsp; [**Run it**](#run-it)

</div>

---

## Why it exists

A college must know that a student really completed the training. But the student, the company and the supervisor each hold a different piece of the proof, often in emails, spreadsheets and paper forms. Problems show up at the end, when they are hard to fix.

Bridgeway keeps one record per internship. The company reports each week, the supervisor verifies its hours once, and the server checks the role and the current step before it saves anything.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/journey-dark.svg">
  <img src="docs/readme/journey-light.svg" width="100%" alt="The journey in eight steps across a bridge: create listing, approve, apply, accept, train weekly, verify hours, sign off, certificate.">
</picture>

## How an internship works

The [original presentation](#presentation) walks through the internship process. Here are four decisions that shape it.

<table>
<tr>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/readme/1-company-decides-still.webp">
  <img src="docs/readme/1-company-decides.webp" width="100%" alt="Seven pending applications stand in a row. The company picks one, it turns to Accepted, and the others fall.">
</picture>
<h3>1. The company decides</h3>
Students can apply to several internships. Only the host company accepts or rejects, and one yes closes the student's other pending applications.
</td>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/readme/2-week-unlocks-still.webp">
  <img src="docs/readme/2-week-unlocks.webp" width="100%" alt="The door to week 2 is locked. The company sends the week 1 report and the door opens.">
</picture>
<h3>2. Weeks open in order</h3>
The next week opens when the company submits the current report. A report cannot be sent while a task is still open.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/readme/3-hours-verified-still.webp">
  <img src="docs/readme/3-hours-verified.webp" width="100%" alt="A stamp lands on a 15-hour weekly report. The student's verified total moves from 30 to 45 hours.">
</picture>
<h3>3. Only verified hours count</h3>
Reported hours are a claim. They join the total once, when the assigned supervisor verifies the week. QR attendance is a separate record and never adds hours.
</td>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/readme/4-certificate-signed-still.webp">
  <img src="docs/readme/4-certificate-signed.webp" width="100%" alt="The company, supervisor and college sign a certificate. The student gets a graduation cap and confetti falls.">
</picture>
<h3>4. Three parties close it</h3>
The company evaluates, the supervisor assesses, and the college confirms from a checklist. Then the certificate is issued.
</td>
</tr>
</table>

## Five roles, five workspaces

| Role | What they do in Bridgeway |
| --- | --- |
| **Student** | Applies, submits weekly work, follows verified hours, receives the certificate |
| **Company** | Publishes listings, chooses interns, plans and reports each week, evaluates |
| **Academic supervisor** | Verifies weekly reports or asks for a revision, holds meetings, assesses |
| **College administrator** | Sets the training program, manages accounts, confirms completion |
| **Platform administrator** | Approves listings, links colleges with companies, handles support |

Each college sets its own required hours and minimum weeks. The 8 weeks and 120 hours in the pictures are one example.

## Inside the application

These screenshots use sample records. Layouts may vary by version.

<table>
<tr>
<td width="50%" valign="top"><img src="docs/readme/screen-student-training.webp" width="100%" alt="Student training page: 75 of 120 hours verified, with five weeks verified and week 6 in review."><br><sub><b>Student.</b> Verified hours and the weekly plan.</sub></td>
<td width="50%" valign="top"><img src="docs/readme/screen-company-training.webp" width="100%" alt="Company weekly training page with the intern list, eight weeks, tasks and the weekly report."><br><sub><b>Company.</b> Tasks, objectives and the weekly report.</sub></td>
</tr>
<tr>
<td width="50%" valign="top"><img src="docs/readme/screen-completion-review.webp" width="100%" alt="College completion review with 10 of 10 checklist items complete."><br><sub><b>College.</b> One checklist before completion.</sub></td>
<td width="50%" valign="top"><img src="docs/readme/screen-certificate.webp" width="100%" alt="Blue and silver certificate for 120 verified training hours with three signatures."><br><sub><b>Certificate.</b> Verified hours, serial number, three signatures.</sub></td>
</tr>
</table>

## How it is built

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/readme/architecture-dark.svg">
  <img src="docs/readme/architecture-light.svg" width="100%" alt="The browser sends HTTP and JSON to one ASP.NET Core 10 application. Inside it, Razor Pages and the JSON API pass requests through access checks to the services, which hold all workflow rules. The services save to SQL Server through EF Core 10. Clerk handles sign-in.">
</picture>

- **The server owns the rules.** The page can block a button, but the service checks the role, the organization and the current step again.
- **Agreements are snapshots.** An application keeps the schedule and rules agreed at that moment. Later edits do not rewrite them.
- **Hours count once.** Related changes are saved together, and an old copy of a record cannot overwrite a newer one.
- **QR codes are short-lived.** They expire after two minutes, and only a hash of the code is stored.

## Run it

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and SQL Server. Set up a Clerk development instance and configure it for `http://localhost:8081`.

Clone the repository and restore its local EF Core tool.

```powershell
git clone https://github.com/gh2ith/Bridgeway.git
cd Bridgeway
dotnet tool restore
```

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

## Feature availability

The application on `main` includes the five workspaces, weekly training, attendance, support, assessments and certificates. Bridgeway Help requires a separate local llama.cpp server and model. CV matching and live course payments are not available in this version.

## Presentation

[**Download the original presentation (ZIP)**](https://github.com/gh2ith/Bridgeway/raw/main/docs/presentation/Bridgeway-Presentation.zip) · [View the HTML source](docs/presentation/Bridgeway-Presentation.html)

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

## Project resources

| Resource | Contents |
| --- | --- |
| [Project overview](MASTERPIECE.md) | Problem, roles and internship workflow |
| [Application guide](src/Bridgeway.Web/README.md) | Routes, authentication and initial setup |
| [Workflow rules](AGENTS.md) | Permissions and review responsibilities |
| [Database](database/) | Schema and supporting material |
| [Verification tools](tools/) | API and workflow checks |

---

Designed and built by **Ghaith Amora** as a graduation project at Orange Coding Academy, Irbid.
