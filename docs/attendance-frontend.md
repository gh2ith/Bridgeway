# Attendance frontend

## Entry points

Attendance is available in the student, company, academic supervisor and college administrator sidebars. Company and student flows include check-in and check-out. Supervisor and college views are read-only and scoped by the existing workspace identity and academic assignments.

Two QR methods share one placement/date record:

- Individual: the company selects eligible interns and issues one code per student. The student displays their code; the issuing company scans it. A code expires after 120 seconds and can be consumed once.
- Shared: the company displays a code for check-in or check-out. A student scans it from their own attendance page. Each eligible student can use the session once for the corresponding action. The company can close it early. Reissuing the same type/action replaces the old code.

The camera decodes frames locally with vendored jsQR. Image decoding and code entry provide fallbacks. The QR payload is an opaque local session reference, not a URL or a signed credential. It cannot independently identify or verify a student on another device. Camera frames are not persisted. Camera use needs permission and a secure context (HTTPS or localhost).

## Current persistence and behavior

`shared/js/attendance-model.js` provides a pure local store; `shared/js/attendance.js` handles rendering and scanning. Persistence is under `BridgewayCycle.state.attendance` in the existing localStorage workspace. Test workspaces are separate from the user's in-app browser.

Records contain placement, student, company, college, Amman date, check-in/out timestamps, status, event history and correction requests. Duplicate attendance is rejected across both QR methods. A token for a prior placement cannot record attendance for a later placement. Ended placements cannot scan or receive manual changes; existing records remain visible in scope.

No record means Not recorded. No future or missing day is automatically marked absent. Company manual entries require a reason and preserve history. Students can request a correction to their own existing records. A company correction marks open concerns as reviewed. Manual status changes never fabricate check-in/out timestamps. Original scan timestamps remain visible alongside the corrected status.

Attendance never changes planned/verified hours, tasks, weekly report status, completion gates or certificates. Weekly approval continues to verify the complete agreed allocation.

Local role checks, clock checks and tokens are interaction logic, not security. Existing cross-tab freshness/reload behavior applies; this is not cross-device synchronization. The interface includes a short local-storage explanation so a phone scan cannot be mistaken for a connected service.

## Backend integration contract

Replace `BridgewayAttendance.createStore` at the construction site in attendance.js with a service-backed adapter/controller. The view should use a cached scoped roster, session and record snapshot, load it asynchronously, and await mutations with pending/disabled UI before refreshing that snapshot. The current local mutation API is synchronous; introducing network calls requires those pending states, not returning unhandled promises from the local methods.

Suggested endpoints, to be implemented with the future backend/API and SQL Server:

| Operation | Contract |
|---|---|
| GET /attendance | Return authorized roster and records, filtered by date/student/status |
| POST /attendance/sessions | Company issues `{kind, action, studentIds}`; server returns opaque tokens and server expiry |
| GET /attendance/my-qr | Student retrieves only their issued individual code |
| POST /attendance/scans | Submit token; derive actor/student from the authenticated session, not a client-supplied ID |
| POST /attendance/sessions/:id/close | Issuing company closes its session |
| POST /attendance/records/corrections | Host company records dated status/reason and retains history |
| POST /attendance/records/:id/concerns | Student flags an error on their own record |

The server must enforce identity, current placement, company ownership, academic assignment/college scope, authoritative timestamps and expiry. Atomic scan writes must consume individual tokens and enforce uniqueness for placement/date/action across both methods. Do not expose signing keys in the frontend. Keep QR references and sensitive identity data out of routine logs. Error responses should distinguish expired, consumed, closed/replaced, wrong placement, unauthenticated and unavailable service states. Production camera pages must use HTTPS.

## Verification

- `node --test tools/check-attendance.cjs`: local issuance, both QR methods, scope, expiry/replacement/closure, duplicate prevention, placement changes, correction history, invalid/future dates, rollback and unchanged weekly records.
- Browser QA: `playwright-cli -s=<isolated-session> run-code --filename tools/attendance-browser-qa.cjs`. This test resets attendance only in its isolated Playwright workspace. Do not run it in the user's normal browser profile.
- Browser coverage includes decoding rendered QR images, shared check-in, individual check-out, duplicate rejection, reload persistence, correction request/company correction, supervisor/college scoping, responsive layouts and camera cleanup/error UI. Physical phone scanning and backend synchronization remain unverified until service integration.

## UI quality pass

The targeted UI/UX guidance informed labeled controls, immediate feedback, grouped QR methods, mobile history cards and explicit recovery options. Static Anti-AI-Slop scan of attendance.js, attendance-model.js and attendance.css: 0 P0, 0 P1, 0 P2. The screenshots were reviewed at laptop and mobile sizes. New code adds no accent stripes, dash punctuation, icons in tinted tiles or dots in chips, and keeps padded 44px action targets. Existing brand tokens and sidebar styling were retained. No before-change scan was recorded; the macOS-specific rendered scanner was not run on Windows. Physical camera verification remains a backend/device integration check.
