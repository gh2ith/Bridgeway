using System.Text.Json;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;

namespace Bridgeway.Web.Api;

/// <summary>
/// Phase 9 API: the student's profile and CV selection, the company profile, the college's training program, and each
/// person's own preferences and unseen-activity markers. CV term fingerprints are private to the student.
/// </summary>
public static class ProfileEndpoints
{
    public static void MapProfileApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        api.MapGet("/profile", (HttpContext http, ProfileService profiles, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.GetStudentProfileAsync(a, ct))));
        api.MapPut("/profile", (HttpContext http, ProfileService profiles, UpdateStudentProfileRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.UpdateStudentProfileAsync(a, body, ct))));
        api.MapPut("/profile/cv", (HttpContext http, ProfileService profiles, CvInput body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.SelectCvAsync(a, body, ct))))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(7 * 1024 * 1024))
            .RequireRateLimiting(RequestLimits.Upload).WithRequestTimeout(RequestLimits.Upload);
        api.MapDelete("/profile/cv", (HttpContext http, ProfileService profiles, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.ClearCvAsync(a, ct))));

        api.MapGet("/company/profile", (HttpContext http, ProfileService profiles, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.GetCompanyProfileAsync(a, ct))));
        api.MapPut("/company/profile", (HttpContext http, ProfileService profiles, UpdateCompanyProfileRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.UpdateCompanyProfileAsync(a, body, ct))));

        api.MapGet("/colleges/{collegeId:guid}/program", (Guid collegeId, HttpContext http, ProfileService profiles, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.GetCollegeProgramAsync(a, collegeId, ct))));
        api.MapPut("/colleges/{collegeId:guid}/program", (Guid collegeId, HttpContext http, ProfileService profiles, UpdateCollegeProgramRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.UpdateCollegeProgramAsync(a, collegeId, body, ct))));

        api.MapGet("/preferences", (HttpContext http, ProfileService profiles, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.GetPreferencesAsync(a, ct))));
        api.MapPut("/preferences", (HttpContext http, ProfileService profiles, JsonElement body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.SavePreferencesAsync(a, body, ct))));
        api.MapGet("/activity/seen", (HttpContext http, ProfileService profiles, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.GetSeenAsync(a, ct))));
        api.MapPut("/activity/seen", (HttpContext http, ProfileService profiles, SeenBody body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await profiles.MarkSeenAsync(a, body, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
