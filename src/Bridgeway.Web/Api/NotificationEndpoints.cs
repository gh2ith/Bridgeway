using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Api;

public static class NotificationEndpoints
{
    public static void MapNotificationApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/notifications").RequireAuthorization(PortalPolicies.SignedIn)
            .AddEndpointFilter<AntiforgeryFilter>();
        api.MapGet("/", List);
        api.MapPut("/{id:guid}/read", MarkRead);
        api.MapPut("/read-all", MarkAll);
    }

    private static IQueryable<Notification> InboxFor(BridgewayDbContext db, Guid actor) =>
        db.Notifications.Where(n => n.RecipientId == actor && n.Channel == "InApp" && n.Status == "Delivered");

    private static async Task<IResult> List(HttpContext http, BridgewayDbContext db, CancellationToken ct)
    {
        if (ApiResults.Actor(http) is not { } actor) return ApiResults.NotSignedIn();
        http.Response.Headers.CacheControl = "private, no-store";
        var inbox = InboxFor(db, actor);
        var unread = await inbox.CountAsync(n => n.ReadAt == null, ct);
        var items = await inbox.OrderByDescending(n => n.ReadAt == null).ThenByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId).Take(30)
            .Select(n => new { id = n.NotificationId, tab = n.TemplateKey, n.Subject, n.Body,
                createdAt = DateTime.SpecifyKind(n.CreatedAt, DateTimeKind.Utc), unread = n.ReadAt == null })
            .ToListAsync(ct);
        return Results.Ok(new { unread, items });
    }

    private static async Task<IResult> MarkRead(Guid id, HttpContext http, BridgewayDbContext db, CancellationToken ct)
    {
        if (ApiResults.Actor(http) is not { } actor) return ApiResults.NotSignedIn();
        await InboxFor(db, actor).Where(n => n.NotificationId == id && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct);
        return Results.NoContent();
    }

    private static async Task<IResult> MarkAll(HttpContext http, BridgewayDbContext db, CancellationToken ct)
    {
        if (ApiResults.Actor(http) is not { } actor) return ApiResults.NotSignedIn();
        await InboxFor(db, actor).Where(n => n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTime.UtcNow), ct);
        return Results.NoContent();
    }
}
