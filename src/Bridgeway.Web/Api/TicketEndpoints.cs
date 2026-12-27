using System.Text;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Applications;

namespace Bridgeway.Web.Api;

/// <summary>
/// Phase 8 API: support tickets and their routing. Student tickets go to the assigned supervisor, supervisor tickets to the
/// college administrator, and company and college administrator tickets to Platform Admin. There is no endpoint that sets a
/// status directly: replies and an explicit, confirmed resolution drive it.
/// </summary>
public static class TicketEndpoints
{
    public static void MapTicketApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        api.MapPost("/tickets", (HttpContext http, TicketService tickets, OpenTicketRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await tickets.OpenAsync(a, body, ct))));
        api.MapGet("/tickets", (HttpContext http, TicketService tickets, string? box, string? status, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await tickets.ListAsync(a, box ?? "mine", status, ct))));
        api.MapGet("/tickets/export", (HttpContext http, TicketService tickets, string? status, CancellationToken ct) =>
            Act(http, async a =>
            {
                var result = await tickets.ExportAsync(a, status, ct);
                return result.Succeeded ? Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(result.Value!)).ToArray(), "text/csv; charset=utf-8", "bridgeway-tickets.csv") : ApiResults.From(result);
            }))
            .RequireRateLimiting(RequestLimits.Report).WithRequestTimeout(RequestLimits.Report);
        api.MapGet("/tickets/{ticketId:guid}", (Guid ticketId, HttpContext http, TicketService tickets, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await tickets.GetAsync(a, ticketId, ct))));
        api.MapPost("/tickets/{ticketId:guid}/replies", (Guid ticketId, HttpContext http, TicketService tickets, TicketReplyRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await tickets.ReplyAsync(a, ticketId, body, ct))));
        api.MapPut("/tickets/{ticketId:guid}/resolve", (Guid ticketId, HttpContext http, TicketService tickets, ResolveTicketRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await tickets.ResolveAsync(a, ticketId, body, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
