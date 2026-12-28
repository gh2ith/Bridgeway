# Request limits

Edit `RequestLimits` in `src/Bridgeway.Web/appsettings.json` and restart the application. Environment variables such as `RequestLimits__TimeoutSeconds__Import` override individual settings.

| Operation | Requests per minute | Timeout in seconds |
| --- | ---: | ---: |
| General API | 120 | 30 |
| Dynamic pages | 120 | 30 |
| Local sign-in submissions per IP | 5 | 30 |
| Certificate verification per IP | 30 | 30 |
| Chat | 8 | 60 |
| CV uploads, task files and task submissions combined | 10 | 60 |
| Weekly report submissions, ticket exports and college analytics combined | 10 | 90 |
| Bulk student import | General API budget | 120 |

The app uses fixed one-minute windows per signed-in account, falling back to the connection IP for anonymous requests. API and page budgets are separate. Endpoint limits also consume the corresponding global budget, except local sign-in posts which have their own IP budget. Clerk handles its hosted sign-in flow separately. Static assets and error re-execution are excluded.

A 429 includes a `Retry-After` header in seconds. Timeouts signal cancellation through `RequestAborted`. Pass the cancellation token through to downstream work. A 504 does not guarantee a write was rolled back. Check the result before retrying a write.

Counters reset on restart and are local to one process. Configure trusted proxy forwarding before relying on client IPs behind a proxy. Coordinate budgets across replicas if deploying multiple instances.

Run `dotnet build src/Bridgeway.Web -c Release` followed by `node --test tools/check-request-limits.cjs` from the repository root. The check starts an isolated loopback server and a slow chat stub with short test limits.
