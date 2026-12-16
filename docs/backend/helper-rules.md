# Rules for the helper developer (Codex)

You write browser-side code for Bridgeway (ASP.NET Core Razor Pages in `src/Bridgeway.Web`). The lead developer writes and tests the backend. Read `AGENTS.md` first: it is the authority on workflow rules, and where anything disagrees with it, `AGENTS.md` wins.

## How the browser talks to the server
- `window.BridgewayApi` (`wwwroot/shared/js/api.js`, do not edit): `get(url)`, `post(url, body)`, `put(url, body)`, `patch(url, body)`, `request(method, url, body)`. It sends the antiforgery token on writes, returns parsed JSON, and throws an `Error` with `.code`, `.message`, `.details`, `.status` on failure. A 401 sends the person to sign-in.
- `window.BridgewayApi.user()` returns `{ role, organizationId, name }` for the signed-in person. Roles: `Student`, `Supervisor`, `CompanyAdmin`, `CollegeAdmin`, `PlatformAdmin`. `organizationId` is the college (students, supervisors, college admins) or company id.
- Errors are `{ code, message }` with `code` one of `invalid`, `forbidden`, `notFound`, `duplicate`, `conflict`. Show `error.message` where the screen already shows validation errors. `conflict` (409) means someone else changed the record: tell the person, reload, keep their draft.
- JSON is camelCase. Dates are `YYYY-MM-DD`, times are ISO 8601 UTC. Every editable record returns a `rowVersion` that an edit must send back.
- Ids are GUIDs. The old browser fixtures use ids like `college-1`; screens that now use the server must not depend on them.

## Patterns already established (copy them)
Look at how `wwwroot/shared/js/managed-account-editor.js`, `student-import.js`, `wwwroot/page-assets/admin-dashboard/admin-dashboard.js` and the company listing scripts use the API: disable the submit control while a request runs and restore it afterwards, keep everything the person typed when a request fails, clear password fields as soon as a request finishes, reload the list after every successful change, show an empty state, use the existing confirm helper before anything destructive, and keep the existing look, ids, classes, `data-*` hooks and script order.

## Never
- Do not edit any `.cs` file, `_Layout.cshtml`, `api.js`, `session.js`, `migration-manifest.json`, or anything under `database/`, `docs/`, `tools/`.
- Do not run `dotnet`, `sqlcmd` or `ef`. Do not start the app. Do not touch any database. The lead builds, runs and browser-tests everything.
- No commits. No passwords, tokens or secrets in any file, and never log them.
- Do not delete or migrate browser-stored data (localStorage) and do not write server-owned records to it any more.
- Do not claim anything that did not happen: no email, notification, invitation, upload, signature or cross-device synchronisation unless it really happened. Files are recorded as details only (name, type, size); say "attached" not "uploaded".
- Do not add preview, beta, demo or sample branding or labels. Sidebar indicators are small dots, never numbers.
- Do not edit files outside the set named in your brief. Other helper tasks may run at the same time on other files. If you need a change elsewhere, describe it in your report.
- Every JS file you change must pass `node --check <file>`. Keep UTF-8 without BOM and keep existing non-ASCII characters such as `·` and `–`.

## Report (at most 15 lines)
Files changed; for each control in the task whether it now uses the API; anything you could not do; any API change you need. The lead will browser-test every control.
