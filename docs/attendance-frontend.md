# Attendance frontend

## Entry points

Attendance is available in the student, company, academic supervisor and college administrator sidebars. Company and student flows include check-in and check-out. Supervisor and college views are read-only and scoped by the existing workspace identity and academic assignments.

Two QR methods share one placement/date record:

- Individual: the student displays a code from their own account. The host company scans it. A code expires after 120 seconds and can be consumed once.
- Shared: the company displays a code for check-in or check-out. A student scans it from their own attendance page. Each eligible student can use the session once for the corresponding action. The company can close it early. Reissuing the same type/action replaces the old code.

The camera decodes frames locally with vendored jsQR. Image decoding and code entry provide fallbacks. The QR payload is an temporary session reference, not a URL or a signed credential. It cannot independently identify or verify a student on another device. Camera frames are not persisted. Camera use needs permission and a secure context (HTTPS or localhost).

## Current persistence and behavior

The [attendance service](../src/Bridgeway.Web/Services/Training/AttendanceService.cs) checks the signed-in user and placement and saves attendance records in SQL Server. A scan does not prove identity across devices or guarantee live synchronization.

Records contain placement, student, company, college, Amman date, check-in/out timestamps, status, event history and correction requests. Duplicate attendance is rejected across both QR methods. A token for a prior placement cannot record attendance for a later placement. Ended placements cannot scan or receive manual changes; existing records remain visible in scope.

No record means Not recorded. No future or missing day is automatically marked absent. Company manual entries require a reason and preserve history. Students can request a correction to their own existing records. A company correction marks open concerns as reviewed. Manual status changes never fabricate check-in/out timestamps. Original scan timestamps remain visible alongside the corrected status.

Attendance never changes planned/verified hours, tasks, weekly report status, completion gates or certificates. Weekly approval continues to verify the complete agreed allocation.

## Attendance API

The [endpoint definitions](../src/Bridgeway.Web/Api/AttendanceEndpoints.cs) require a signed-in account. The following paths use the `/api` prefix.

| Action | Method and path |
| --- | --- |
| Show an individual code as a student | `POST /attendance/my-code` |
| Issue a shared code as a company | `POST /attendance/codes` |
| List open codes | `GET /attendance/codes` |
| Close a shared session | `PUT /attendance/codes/{sessionId}/close` |
| Record a scan | `POST /attendance/scan` |
| Read placement history | `GET /placements/{placementId}/attendance` |
| Request a correction as a student | `POST /attendance/records/{recordId}/correction-request` |
| Record a correction as a company | `POST /attendance/corrections` |

## Manual check

Record a company status with a reason, then scan a valid code for that day. Confirm that the scan adds a time and retains the status and reason. Repeat the scan and check that no duplicate time appears. Compare verified hours before and after both scans. The total should stay the same.
