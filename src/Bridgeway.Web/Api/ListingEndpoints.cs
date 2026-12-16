using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Listings;

namespace Bridgeway.Web.Api;

/// <summary>
/// Phase 2 API: internship opportunities, platform moderation, college availability and student discovery.
/// Each service checks the acting account's role and scope. The actor is always the signed-in account.
/// </summary>
public static class ListingEndpoints
{
    public static void MapListingApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        // company
        api.MapPost("/listings", (HttpContext http, ListingService listings, ListingContent body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.CreateAsync(actor, body, ct))));
        api.MapGet("/listings", (HttpContext http, ListingService listings, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.ListForCompanyAsync(actor, ct))));
        api.MapGet("/listings/{id:guid}", (Guid id, HttpContext http, ListingService listings, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.GetAsync(actor, id, ct))));
        api.MapPut("/listings/{id:guid}", (Guid id, HttpContext http, ListingService listings, UpdateListingRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.UpdateAsync(actor, id, body, ct))));
        api.MapDelete("/listings/{id:guid}", (Guid id, HttpContext http, ListingService listings, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.DeleteAsync(actor, id, ct))));

        // Platform Admin
        api.MapGet("/moderation/listings", (HttpContext http, ListingService listings, string? status, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.ListForModerationAsync(actor, status, ct))));
        api.MapPut("/moderation/listings/{id:guid}", (Guid id, HttpContext http, ListingService listings, ModerationBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.ModerateAsync(actor, id, body, ct))));

        // colleges and students
        api.MapGet("/colleges/{collegeId:guid}/listings", (Guid collegeId, HttpContext http, ListingService listings, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.ListForCollegeAsync(actor, collegeId, ct))));
        api.MapPut("/colleges/{collegeId:guid}/listings/{listingId:guid}/availability", (Guid collegeId, Guid listingId, HttpContext http, ListingService listings, AvailabilityBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await listings.SetCollegeAvailabilityAsync(actor, collegeId, listingId, body.Paused, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
