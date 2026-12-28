using System.Diagnostics;
using System.Security.Claims;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Api;

internal sealed class ActivityRecorder(RequestDelegate next, IServiceScopeFactory scopes, ILogger<ActivityRecorder> logger)
{
    internal static readonly object TokenCount = new();

    public async Task InvokeAsync(HttpContext context)
    {
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var method = context.Request.Method;
        if (route is null || !route.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
            || method is not ("POST" or "PUT" or "PATCH" or "DELETE"))
        {
            await next(context);
            return;
        }

        var chat = route.Equals("/api/chat", StringComparison.OrdinalIgnoreCase);
        var start = Stopwatch.GetTimestamp();
        var status = 500;
        try
        {
            await next(context);
            status = context.Response.StatusCode;
        }
        finally
        {
            try
            {
                if (chat)
                    await CountAsync((long)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                        status is >= 200 and < 300 ? 0 : 1, context.Items[TokenCount] as long?, context.RequestAborted);
                else if (status >= 400 && Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor))
                {
                    // Only the server-defined template and a validated record key. Never copy form or query values.
                    var key = context.Request.RouteValues.Values.LastOrDefault(v => Guid.TryParse(v?.ToString(), out _));
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<BridgewayDbContext>();
                    db.FailedChanges.Add(new FailedChange {
                        CreatedAt = DateTime.UtcNow, ActorId = actor, Operation = $"{method} {route}",
                        RecordId = Guid.TryParse(key?.ToString(), out var id) ? id : null, Status = status
                    });
                    await db.SaveChangesAsync(context.RequestAborted);
                }
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                // A canceled request must not wait on telemetry or mask the original failure.
            }
            catch (Exception)
            {
                logger.LogWarning("Activity recording failed. Check database availability and migrations.");
            }
        }
    }

    private async Task CountAsync(long duration, int failed, long? tokens, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BridgewayDbContext>();
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        var metered = tokens.HasValue ? 1 : 0;
        var count = tokens ?? 0;
        // Lock the date key through insertion so concurrent first requests cannot lose increments.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE core.AiDailyUsage WITH (UPDLOCK, HOLDLOCK)
            SET Requests = Requests + 1, Failures = Failures + {failed}, DurationMs = DurationMs + {duration},
                Tokens = Tokens + {count}, MeteredRequests = MeteredRequests + {metered}
            WHERE [Day] = {day};
            IF @@ROWCOUNT = 0
                INSERT core.AiDailyUsage ([Day], Requests, Failures, DurationMs, Tokens, MeteredRequests)
                VALUES ({day}, 1, {failed}, {duration}, {count}, {metered});
            """, ct);
        await transaction.CommitAsync(ct);
    }
}
