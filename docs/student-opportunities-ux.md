# Student opportunities: UX decision and verification

## Main job
When looking for a training placement, a student needs to find listed internships, compare their requirements, and decide which company to apply to. The first screen should expose those listings immediately.

Evidence: the user's report that the coach objected to scrolling all the way down to see opportunities, plus inspection of the running student page. Confidence is high about the reported obstruction; broader usability outcomes remain a hypothesis until students test the revision. No participant study or analytics analysis was performed. This was an AI-assisted heuristic review and implementation; the coach and students provide human validation.

## Findings and decisions

| Finding | Job impact | Severity | Change |
| --- | --- | --- | --- |
| Overview, interactive deck and selected-role dossier preceded the full catalog | Slows main job | 3 | Removed those blocks from the opportunities screen; show searchable listings directly after a short introduction |
| Explore did not name its contents | Slows main job | 2 | Use Opportunities in student navigation and its generated page heading |
| Details competed with the full list before a student selected a role | Slows main job | 2 | Open details on demand and retain list position, search, and focus when closing |

One destination owns discovery. Applications retains submitted applications; My training retains training. Existing #tab-opportunities URLs remain valid. The catalog still reads BridgewayCycle.published(), so existing publication, account, and college restriction rules remain in force.

Method: task-oriented walkthrough and heuristic review, using recognition over recall, hierarchy, proximity, and progressive disclosure. Descriptive labeling follows [NN/g: 3 Common IA Mistakes](https://www.nngroup.com/articles/3-ia-mistakes/).

## Implemented behavior

- Search role, company, skills and location. Filter by company and sort alphabetically or by earliest deadline.
- Show a result count and Clear filters only when a search/company filter is active.
- Separate no-match recovery from the no-listings state.
- Show role, company, location, training commitment, description, skills, deadline and a details affordance per card.
- Use one keyboard-operable title button with a full-card pointer target. Details use the existing dialog close/focus behavior and existing application form.
- Preserve search and sort while moving between workspace sections. Refresh listing data when workspace records change without clearing filters.
- Preserve application questions, CV selection validation, existing hiring rules, and active-training restrictions. No authentication, backend, or matching service was added.

## Verification

14 browser assertions passed: search, keyboard opening, focus/search restoration, no-match recovery, clearing filters, company filtering, deadline ordering, sort retention across navigation, four viewport visibility/overflow checks, theme switching, and opening the existing application form from details.

| Viewport | First listing top | First listing title bottom | Horizontal overflow |
| --- | ---: | ---: | --- |
| 1366 x 768 | 333 px | 438 px | None |
| 768 x 1024 | 398 px | 503 px | None |
| 390 x 844 | 459 px | 559 px | None |
| 320 x 667 | 483 px | 583 px | None |

These measurements confirm the first listing title is visible without scrolling at the tested sizes. Longer lists still scroll naturally. Browser checks opened an application form but did not submit an application or change business records.

19 existing checks passed from check-internship-journey.cjs, check-local-workspace.cjs, and check-portal-usability.cjs. JavaScript syntax validation passed. The only observed initial browser console error was a missing favicon.

Screenshots and the browser check script are in output/playwright/opportunities-* and output/playwright/check-opportunities.cjs.

## Final visual quality pass

Before: competing overview, deck, inline dossier and catalog; brochure-style introduction; vague Explore navigation. After: one catalog, descriptive heading, visible search, comparable listings and details on demand. The new catalog JavaScript static scan reports 0 P0, 0 P1 and 0 P2. Desktop and phone screenshots were inspected. This is not a claim that the entire existing portal has no visual issues. The skill's macOS-specific rendered scanner was not run on Windows; actual Playwright screenshots and layout measurements were used instead.

Five non-negotiables in the revised catalog: no decorative accent stripes; no added dash punctuation; 44px or larger title targets and 48px filter controls; no icon background tiles; no dots in chips. Interactive listing cards retain borders to communicate their clickable state. Existing brand fonts, sidebar, theme animation, and planned AI panel in details remain outside this focused restructuring.

Recommended human check: ask the coach or a student to open the student workspace, locate a React internship, inspect its requirements, then return to the list. Observe whether they identify Opportunities and the listings without guidance.
