# Backend API contract — Phase 1: accounts

Status: draft for review. The lead developer owns this contract; the Codex helper builds the frontend side against it.
Rules come from `AGENTS.md`. Where this file and `AGENTS.md` disagree, `AGENTS.md` wins.

## Conventions for every endpoint in the backend

- **Where:** minimal-API route groups under `/api/...`, each group requiring a role policy from `PortalPolicies`.
- **Who is acting:** always the signed-in account, read from the session's user-id claim. A request body never carries an actor id.
- **Antiforgery:** every `POST`, `PUT`, `PATCH` and `DELETE` must send the page's token in the `RequestVerificationToken` header. The token is in `<meta name="request-verification-token">` on every signed-in page. A request without it gets `400`.
- **Scope:** the role policy is the first check. The service then checks scope again (for example a college administrator may act only on their own college).
- **Bodies and replies:** JSON, camelCase. Dates are ISO 8601.
- **Errors:** `{ "code": "...", "message": "..." }` where `message` is the wording the screen already shows. Status mapping:

| `code` | Status | Meaning |
| --- | --- | --- |
| `invalid` | 400 | An entry is missing or not valid; the message names the field |
| `forbidden` | 403 | Wrong role, wrong college, suspended actor |
| `notFound` | 404 | The record does not exist or is outside the actor's scope |
| `duplicate` | 409 | Email, reference ID or student ID already used |
| `conflict` | 409 | The record changed since it was read (stale `rowVersion`) |

- **Editing:** every record that can be edited returns a `rowVersion` (base64). An edit sends it back; a stale value returns `conflict` and changes nothing.
- **History:** every successful change writes one `core.History` entry in the same transaction.
- **Browser storage:** the frontend adapter keeps entered work when a call fails, and never deletes browser-stored records.

## Phase 1 endpoints

### Organizations (Platform Admin only)

| Method and path | Purpose |
| --- | --- |
| `POST /api/colleges` | Create a college and its first administrator (uses `AccountService.CreateCollegeAsync`) |
| `POST /api/companies` | Create a company and its first administrator |
| `GET /api/colleges`, `GET /api/companies` | List organizations with their administrator and status |
| `PATCH /api/organizations/{id}` | Edit organization details (name, city, address, phone, website). Not the program |
| `PUT /api/organizations/{id}/status` | `{ "status": "Active" \| "Inactive" }` |

### People in a college (that college's administrator; Platform Admin may read)

| Method and path | Purpose |
| --- | --- |
| `POST /api/colleges/{collegeId}/students` | Create a student, optionally with a supervisor |
| `POST /api/colleges/{collegeId}/supervisors` | Create a supervisor (staff ID is generated) |
| `POST /api/colleges/{collegeId}/students/import` | Up to 500 students. **All or none:** one bad row creates nothing and the reply lists every row's problem |
| `GET /api/colleges/{collegeId}/students`, `.../supervisors` | Directory with status, supervisor and `rowVersion` |
| `PATCH /api/accounts/{userId}` | Edit identity, contact, academic or organization details. Status and office details can be edited here; creation never asks for them |
| `PUT /api/accounts/{userId}/status` | `{ "status": "Active" \| "Suspended" }`. Suspending also ends the person's open sessions |
| `PUT /api/students/{studentId}/supervisor` | `{ "supervisorId": "..." \| null }`. Closes the current assignment and opens the new one. Academic only: it never touches applications or training |

Creation requests take the same fields as `AccountService` (`CreateStudentRequest`, `CreateSupervisorRequest`, `CreateOrganizationRequest`), including the temporary password. The reply is `CreatedAccount` (ids and the generated staff number) and never includes a password.

### Partnerships

| Method and path | Who | Purpose |
| --- | --- | --- |
| `GET /api/partnerships` | Platform Admin: all. College or company administrator: their own | List with status |
| `POST /api/partnerships/{id}/pause` | Platform Admin: any. College administrator: their college's. Company administrator: their company's | Pause. Existing training and history stay |
| `POST /api/partnerships/{id}/resume` | Platform Admin or the linked college administrator only | Resume. Fails with `invalid` unless **both** organizations are Active |

## Out of scope for Phase 1

Listings, applications, placements, tickets, attendance, meetings, profiles, and every planned feature (courses, payments, AI matching, notifications).

## Frontend adapter rules (for the Codex helper)

- Replace only the localStorage reads and writes of the account editor (`managed-account-editor.js`), student import (`student-import.js`) and the partnership controls. Keep every element id, class, `data-*` hook and script order.
- Show the server's `message` in the same place the screen already shows validation errors.
- Never store or log a password. The temporary-password fields are cleared as soon as a request finishes, successful or not.
- Disable the submit button while a request is running and restore it afterwards.
- Nothing may claim a save, upload, email or notification that did not happen.

## Definition of done for Phase 1

1. Service tests pass for each rule above (scope, duplicates, suspend ends sessions, import is all-or-none, partnership pause and resume rules).
2. API checks pass for status codes, antiforgery, scope and `rowVersion` conflicts.
3. Every account and partnership control is exercised in a browser, for each role that can see it, and recorded in the progress file.
