# Academic supervisor Zoom requests

Students and academic supervisors have a Zoom meetings sidebar entry. A supervisor can also request a meeting from an assigned student's details dialog. These meetings are separate from company interviews, attendance, weekly reports and completion decisions. No records are fabricated or seeded.

The student page additionally aggregates company interviews from that student's applications. Academic and company records share the page, search, upcoming/history filtering and a student-only type filter. They retain separate underlying records and permissions. Interview confirm/reschedule controls use the original application handlers, so changes are reflected in Applications and the company interview desk. The academic supervisor's own view remains restricted to academic meetings. Accepted/rejected/withdrawn applications retain interview history without response/join controls. Existing interview links and formats are kept, including Jitsi, phone and on-site interviews; the page name does not silently convert providers or create a Zoom room.

The supervisor creates a room in Zoom and pastes its HTTPS zoom.us meeting link into the request, with a student, title, Amman date/time, duration and optional agenda. The browser does not create a Zoom room or send an invitation, email or notification. Confirmed meetings expose the supplied Zoom link in a separate tab with noopener/noreferrer. No external Zoom request is made before the user activates that link.

Students can confirm or request another time with an explanation and optional proposed time. The supervisor can revise the request; revisions clear confirmation and retain prior details and the student's availability in history. Cancellation requires a reason and closes the record. Confirmed meetings may be explicitly marked completed after their scheduled end. Time passing never infers that a meeting occurred. Closed meetings retain read-only history.

Only the currently assigned academic supervisor can create/manage requests for their college's students, including before placement. A student can respond only to their own current requests. Original participants retain old records after supervisor reassignment as read-only history; the new supervisor does not inherit the old supervisor's meeting links. Companies and college administrators do not receive these private meeting records through the view model.

Incoming changes use small sidebar activity dots. Opening the workspace clears that viewer's indicator; a later response or revision can show it again. There are no numeric navigation counts. Search, upcoming/history filters, conflict feedback, required-field validation and mobile layouts are included.

## Local adapter and backend connection

`supervisor-meetings-model.js` holds the pure meeting rules and `supervisor-meetings.js` renders the workflow. Records are stored at `BridgewayCycle.state.supervisorMeetings`, using the existing browser-local persistence and cross-tab freshness checks. Model mutations roll back if persistence fails. This does not provide authentication, server authorization, cross-device synchronization or Zoom availability checks. Conflict detection covers overlapping active Bridgeway academic requests only.

The future backend should provide scoped request listing, creation, revision, student response, cancellation and completion endpoints. Derive actor, student ownership, college and current academic assignment from authenticated server records. Validate Zoom URLs, timestamps and overlap again server-side. Use version checks for concurrent edits and preserve an immutable audit history. If network methods replace the current synchronous local store, add pending/disabled states and await mutations before refreshing the cached view. Zoom API room creation, if added later, belongs on the server and must not expose account secrets to the frontend.

## Validation

`node --test tools/check-supervisor-meetings.cjs` covers role/assignment scope, pre-placement requests, URL validation, future timestamps, overlap detection, response/revision history, cancellation, explicit completion, reassignment, persistence rollback, sidebar sources and unchanged training/application/attendance state.

`playwright-cli -s=<isolated-session> run-code --filename tools/supervisor-meetings-browser-qa.cjs` exercises request, incoming activity, confirmation, time change, reconfirmation, Zoom link preservation, cancellation, history, student privacy and mobile overflow. It resets meeting fixtures only in its isolated browser workspace. No actual Zoom call is opened or verified by these checks.

`tools/student-meeting-hub-browser-qa.cjs` additionally exercises a student with both request types, source filters, original application response updates, company-side persistence, closed interview history and separation from the supervisor workspace. The combined automated regression set passes 76 tests. The hub UI script and stylesheet static scan reports 0 P0, 0 P1, 0 P2; desktop/mobile screenshots were reviewed.

The UI/UX guidance informed labeled forms, focused validation feedback and clear response states. Final raw static UI scan: 0 P0, 0 P1, 1 P2. The C6 finding is a false positive: the scanner reads JavaScript's logical negation in the Zoom URL guard as an exclamation mark in visible copy. No such punctuation is rendered. Laptop/mobile screenshots were reviewed; existing brand tokens are retained, with no added accent stripes, icon tiles, chip dots or dash copy, and 44px padded action targets. No numerical before/after scan improvement is claimed. The macOS-specific rendered scan was not run on Windows.
