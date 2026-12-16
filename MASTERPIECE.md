# Bridgeway | Masterpiece Project

Bridgeway is a college internship management platform that follows a student from finding an opportunity through completing training and receiving a certificate. It gives students, host companies, academic supervisors, college administrators, and platform administrators a shared workflow with clearly defined responsibilities.

## Problem

Internship applications, weekly reports, attendance records, and final evaluations can end up scattered across email, spreadsheets, and paper forms. Students need to see what is due and what has been verified. Companies need a place to manage applicants and document training. Colleges need a record of how each placement met its academic requirements.

## Who uses Bridgeway

| Role | Main responsibilities |
| --- | --- |
| Student | Discover internships, apply, respond to meeting requests, submit weekly tasks, and track training progress. |
| Host company | Publish opportunities, interview applicants, make hiring decisions, manage tasks and attendance, and submit reports and a final evaluation. |
| Academic supervisor | Meet with assigned students, review company reports, verify weekly hours or request revisions, and submit a separate academic assessment. |
| College administrator | Manage college accounts and supervisor assignments, set training requirements, administer placements, and confirm completion. |
| Platform administrator | Manage organization administrator accounts, moderate internship listings, oversee partnerships and placement histories, and handle escalated support. |

## Internship workflow

1. **Publish an opportunity.** A company defines the internship, its application questions, and its weekly hour allocations. A platform administrator reviews the listing before publication.
2. **Apply and make a hiring decision.** The schedule must meet the student's college requirements for minimum weeks, required total hours, and any weekly hour limit. An eligible application starts as pending. The host company may request an interview and decides whether to accept or reject the application.
3. **Activate the placement.** After company acceptance, the college administers placement activation. Application and placement records keep snapshots of the applicable college requirements and the agreed schedule.
4. **Complete and verify weekly work.** The company sets tasks and reviews student submissions. After every active task for the week is completed, the company submits the report for the full agreed weekly allocation. This unlocks the next week. The assigned supervisor verifies the reported allocation once or requests a revision. Only verified reports count toward training hours.
5. **Confirm completion.** The college reviews the company evaluation, the separate academic assessment, and the completion checklist. Certification requires all agreed weekly reports to be verified, required hours to be met, and all active tasks to be completed.

Students can review their attendance and request corrections. Attendance uses two-minute QR codes and is independent of verified training hours. The student meeting hub shows academic Zoom meetings and company interviews, preserving each organizer and meeting format.

## Technology and current scope

The working application uses **ASP.NET Core 10 Razor Pages**, C#, HTML, CSS, and JavaScript. The active application lives in [src/Bridgeway.Web](src/Bridgeway.Web/README.md). The original static pages remain available as a reference.

Workflow records and supported task PDF attachments are stored locally in the browser for the current origin. The [SQL Server schema](database/README.md) documents the planned data layer. Connecting that schema to the application, implementing server-side authentication and authorization, and enabling cross-device workflows remain future integration work. The application stores only CV filename and size metadata. AI-based CV matching remains planned.

## Run locally

Install the .NET 10 SDK and run these commands from the repository root.

```powershell
dotnet build Bridgeway.sln
dotnet run --project src/Bridgeway.Web --launch-profile Bridgeway
```

Open [Bridgeway locally](http://127.0.0.1:8080). Keep the same address when returning to existing browser-local records. See the [repository README](README.md) for setup details and [workflow rules](AGENTS.md) for the current business requirements.
