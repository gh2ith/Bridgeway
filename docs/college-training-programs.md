# College training programs

Each college has one shared program. College Admin opens Training requirements to set required hours, minimum weeks and an optional weekly hour limit. The legacy 120-hour/eight-week configuration remains the initial value until the college changes it.

Companies create a listing schedule in the Requirements step: enter weeks and total hours, distribute the total across weeks, and edit individual titles and allocations. Integer remainder hours are distributed across the first weeks. Supported bounds are 1 to 52 weeks and 1 to 168 hours per week.

Applications are blocked with specific reasons if planned hours or duration fall short or a weekly college limit is exceeded. Each submitted application snapshots its schedule and college requirements. Accepting an offer creates the placement from those snapshots. Later public listing or college policy edits do not rewrite that agreement.

Placement hour allocations remain fixed. Companies can edit objectives and tasks subject to existing report locks. Submitting a week reports its allocation, and supervisor approval verifies that allocation once. Revisions and pending reports add no verified hours. Completion still needs all scheduled reports, required hours, active tasks, both evaluations and college confirmation.

Existing agreements, completed certificates, archived plans and report history are retained. This uses the existing browser-local workspace persistence.

## Verification

- 53 automated tests passed across training allocation, college eligibility, snapshots, completion, charts, local persistence, task history and report locks.
- Browser: college requirements saved and restored; company schedule submitted and used for placement; 200 hours over 12 weeks allocated as eight 17-hour and four 16-hour weeks.
- Browser: a 10-week placement produced 10 student stations and 10 shared training controls for company, supervisor, college and platform views. A subsequent listing edit to 14 weeks left that placement at 10 weeks and 200 hours.
- Browser smoke checks across the role pages found no JavaScript errors. Student and company schedule editor had no horizontal page overflow at 390px.
- UI guidance: labeled fields, explicit save feedback, a week picker and scrollable week controls retain readable targets for longer schedules.
- Final static UI scan of the training model and student journal stylesheet: 0 P0, 0 P1, 0 P2. Screenshots were visually reviewed. The skill's macOS-only rendered scanner was not run on Windows. Existing brand surfaces and typography were retained; the scoped change introduces no accent stripes, dash copy, icon tiles or dots in chips, and retains padded controls. No before-change scan was recorded, so no numerical before/after improvement is claimed.
