<div align="center">

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/graduation-project/media/bridge-builds-still.webp">
  <img src="docs/graduation-project/media/bridge-builds.webp" width="100%" alt="A paper form falls into the canyon between a college and a city. Then a blue bridge builds itself across the gap, and five people stand on it: student, company, academic supervisor, college and platform admin.">
</picture>

# Bridgeway

### Every internship hour, verified.

One shared record for the whole college internship, from the first listing to the final certificate.

![.NET 10](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![Razor Pages](https://img.shields.io/badge/Razor_Pages-1D4ED8?style=for-the-badge) ![EF Core 10](https://img.shields.io/badge/EF_Core_10-6366F1?style=for-the-badge) ![SQL Server](https://img.shields.io/badge/SQL_Server-B91C1C?style=for-the-badge) ![Clerk](https://img.shields.io/badge/Clerk_sign--in-0F172A?style=for-the-badge)

[**Read the documentation**](docs/graduation-project/Bridgeway-Project-Documentation.pdf) &nbsp;•&nbsp; [**Download the presentation**](https://github.com/gh2ith/Bridgeway/raw/main/docs/presentation/Bridgeway-Presentation.zip) &nbsp;•&nbsp; [**Run it**](#run-it)

</div>

---

## Why it exists

When students submit work by email, companies track hours in spreadsheets and supervisors sign paper forms, a missing report can go unnoticed until graduation.

Bridgeway keeps the evidence in one internship record. Students submit their work, companies report each week, and academic supervisors verify the hours. Everyone can see what still needs attention.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/graduation-project/media/journey-dark.svg">
  <img src="docs/graduation-project/media/journey-light.svg" width="100%" alt="The journey in eight steps across a bridge: create listing, approve, apply, accept, train weekly, verify hours, sign off, certificate.">
</picture>

## How an internship works

These scenes come from the [project presentation](#documentation-and-presentation).

<table>
<tr>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/graduation-project/media/1-company-decides-still.webp">
  <img src="docs/graduation-project/media/1-company-decides.webp" width="100%" alt="Seven pending applications stand in a row. The company picks one, it turns to Accepted, and the others fall.">
</picture>
<h3>1. The company offers a placement and the student decides</h3>
Students can apply to several internships. The host company can make an offer or reject an application. Students can decline an offer or accept it and close their other pending applications and offers.
</td>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/graduation-project/media/2-week-unlocks-still.webp">
  <img src="docs/graduation-project/media/2-week-unlocks.webp" width="100%" alt="The door to week 2 is locked. The company sends the week 1 report and the door opens.">
</picture>
<h3>2. Weeks open in order</h3>
The next week opens when the company submits the current report. A report cannot be sent while a task is still open.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/graduation-project/media/3-hours-verified-still.webp">
  <img src="docs/graduation-project/media/3-hours-verified.webp" width="100%" alt="A stamp lands on a 15-hour weekly report. The student's verified total moves from 30 to 45 hours.">
</picture>
<h3>3. Only verified hours count</h3>
Reported hours are a claim. They join the total once, when the assigned supervisor verifies the week. [QR attendance](docs/attendance-frontend.md) records presence separately and never changes verified hours. Students show a single-use code to the company or scan a shared code displayed by the company.
</td>
<td width="50%" valign="top">
<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/graduation-project/media/4-certificate-signed-still.webp">
  <img src="docs/graduation-project/media/4-certificate-signed.webp" width="100%" alt="The company, supervisor and college sign a certificate. The student gets a graduation cap and confetti falls.">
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

## Inside Bridgeway

Taken from the running application, with invented names and test data.

<table>
<tr>
<td width="50%" valign="top"><img src="docs/graduation-project/media/screen-student-training.webp" width="100%" alt="Student training page: 75 of 120 hours verified, with five weeks verified and week 6 in review."><br><sub><b>Student.</b> Verified hours and the weekly plan.</sub></td>
<td width="50%" valign="top"><img src="docs/graduation-project/media/screen-company-training.webp" width="100%" alt="Company weekly training page with the intern list, eight weeks, tasks and the weekly report."><br><sub><b>Company.</b> Tasks, objectives and the weekly report.</sub></td>
</tr>
<tr>
<td width="50%" valign="top"><img src="docs/graduation-project/media/screen-completion-review.webp" width="100%" alt="College completion review with 10 of 10 checklist items complete."><br><sub><b>College.</b> One checklist before completion.</sub></td>
<td width="50%" valign="top"><img src="docs/graduation-project/media/screen-certificate.webp" width="100%" alt="Blue and silver certificate for 120 verified training hours with three signatures."><br><sub><b>Certificate.</b> Verified hours, serial number, three signatures.</sub></td>
</tr>
</table>

## How it is built

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/graduation-project/media/architecture-dark.svg">
  <img src="docs/graduation-project/media/architecture-light.svg" width="100%" alt="The browser sends HTTP and JSON to one ASP.NET Core 10 application. Inside it, Razor Pages and the JSON API pass requests through access checks to the services, which hold all workflow rules. The services save to SQL Server through EF Core 10. Clerk handles sign-in.">
</picture>

- **The server owns the rules.** The page can block a button, but the service checks the role, the organization and the current step again.
- **Agreements are snapshots.** An application keeps the schedule and rules agreed at that moment. Later edits do not rewrite them.
- **Hours count once.** Related changes are saved together, and an old copy of a record cannot overwrite a newer one.
- **QR codes are short-lived.** They expire after two minutes, and only a hash of the code is stored.

The full diagrams (workflow, use cases, sequence and database) are in the [documentation](docs/graduation-project/Bridgeway-Project-Documentation.pdf).

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), SQL Server, and a free [Clerk](https://clerk.com/docs) development instance.

The repository includes the Razor interface, API and database migrations.

**1. Get the code**

```bash
git clone https://github.com/gh2ith/Bridgeway.git
cd Bridgeway
dotnet tool restore
```

**2. Add your private settings.** They stay on your computer, outside the repository. Development defaults to SQL Server LocalDB on Windows. Skip the connection string override below if you use LocalDB.

```bash
dotnet user-secrets set "ConnectionStrings:BridgewayApp" "Server=localhost;Database=Bridgeway;Trusted_Connection=True;TrustServerCertificate=True" --project src/Bridgeway.Web
dotnet user-secrets set "Clerk:Origin" "http://localhost:8081" --project src/Bridgeway.Web
dotnet user-secrets set "Clerk:Issuer" "<your Clerk Frontend API URL>" --project src/Bridgeway.Web
dotnet user-secrets set "Clerk:PublishableKey" "<your publishable key>" --project src/Bridgeway.Web
dotnet user-secrets set "Clerk:SecretKey" "<your secret key>" --project src/Bridgeway.Web
```

**3. Create the database and the first administrator, then start**

```bash
dotnet ef database update --project src/Bridgeway.Web
dotnet run --project tools/BootstrapPlatformAdmin
dotnet run --project src/Bridgeway.Web --launch-profile Bridgeway
```

Open [Bridgeway locally](http://localhost:8081). Administrators create all accounts.

## Placement decisions and follow-up

### Student offers

The host company can reject a pending application or make an offer. An offer leaves the student free to consider other listings. Declining affects only that offer. Accepting closes the other pending applications and outstanding offers. The college manages training after acceptance.

### CV matching

When a student adds a readable CV, the server stores a term index for matching. It compares CV terms and profile skills with requirements in the listings visible to that student. A local model can suggest skill aliases. The score measures overlap with requirements and cannot predict a hiring decision.

### In-app notifications

Open the inbox to see delivered updates for the signed-in account. Mark one item or all items as read. The unread count reflects that account alone. Workflow updates stay inside Bridgeway.

### College and platform analytics

College administrators can compare departments by active, completed and early-ended placements, verified hours, certificates and completion rate. They can export reports for review. Platform administrators can review activity and AI usage.

### Early Warning and optional AI advice

College administrators see active placements in their college. Supervisors see their current assignments. Each absence in the last 28 days, overdue task and late weekly report adds 10 points, up to 30 per category. A revision adds up to 10 more. Scores below 20 mean Monitor, 20 to 49 mean Needs attention and 50 or more mean High priority.

The checklist works without AI. On request, Groq receives counts and hour totals and can suggest one observation and two actions. Names, IDs, grades and notes stay out of the request. Staff decide how to follow up. The priority measures follow-up needs, not the likelihood of failure.

### Certificate verification

Scan the certificate QR code or open /verify and enter its serial number. Compare the public verification result with the certificate presented. Attendance QR codes serve a separate purpose.

### Request limits and recovery

The server applies separate request budgets to pages and APIs. After HTTP 429, wait for the Retry-After interval. After HTTP 504, check whether a change was saved before repeating it. Offline and maintenance pages explain service interruptions.

Configure optional Groq advice with `pwsh -File tools/set-groq-key.ps1`. See [request limits](docs/request-limits.md) for settings and recovery checks.

## Historical development test results

These results are from a development build tested on 25 December 2026 with temporary databases and test accounts. They do not describe a fresh run against `main`.

| Check | Passed | Failed | Note |
| --- | ---: | ---: | --- |
| Full internship journey, listing to certificate | 67 | 0 | Ran through the API, using a temporary copy of the script with the new signatures added |
| Course checkout | 28 | 0 | Simulated payment service |
| Account and workflow services | 420 | 2 | Stopped early at an outdated attendance check |
| JavaScript tests | 94 | 14 | The failing tests expect older versions of two scripts |

Live sign-in, speed and heavy use were not part of these runs. Section 5 of the documentation has the test cases and known issues.

## Where the project stands

| Status | Features |
| --- | --- |
| **On `main`** | Accounts, partnerships, listings, applications, offers, CV matching, notifications, analytics, Early Warning, interviews, weekly training, QR attendance, meetings, support tickets, evaluations, signatures, public certificate verification and request limits |
| **Optional** | Local model for help and CV aliases, Groq for follow-up suggestions |
| **Development build** | Course checkout with simulated payments |
| **Next** | Update two packages with security warnings, repair the outdated tests, deploy, add email delivery for workflow notifications |

## Documentation and presentation

| File | What it is |
| --- | --- |
| [Project documentation (PDF)](docs/graduation-project/Bridgeway-Project-Documentation.pdf) | Requirements, design, diagrams, testing and user guide. Opens in GitHub. |
| [Project documentation (Word)](docs/graduation-project/Bridgeway-Project-Documentation.docx) | The same document, editable |
| [Presentation (ZIP)](https://github.com/gh2ith/Bridgeway/raw/main/docs/presentation/Bridgeway-Presentation.zip) | Extract the ZIP and open `Bridgeway-Presentation.html` in a desktop browser. The original 13-scene deck runs offline. |
| [Workflow rules](AGENTS.md) | Who may do what, and when. Read this before you change any behavior. |
| [Application guide](src/Bridgeway.Web/README.md) | Routes, configuration and Clerk sign-in |
| [Project overview](MASTERPIECE.md) | Internship workflow and responsibilities for each role |

<details>
<summary><b>Presentation keys</b></summary>

| Key | Action |
| --- | --- |
| <kbd>→</kbd> or <kbd>Space</kbd> | Next |
| <kbd>←</kbd> | Back |
| <kbd>F</kbd> | Full screen |
| <kbd>N</kbd> | Speaker notes in a second window |
| <kbd>O</kbd> | All slides |
| <kbd>M</kbd> | Sound on or off |

You can also click the objects on the slides. They move.

</details>

---

<div align="center">

Designed and built by **Ghaith Amora** as a graduation project at Orange Coding Academy, Irbid.

</div>
