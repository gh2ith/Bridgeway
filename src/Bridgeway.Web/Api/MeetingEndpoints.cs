using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Applications;

namespace Bridgeway.Web.Api;

/// <summary>
/// Phase 7 API: academic meetings and the student's combined meetings page. No Zoom rooms are created and no invitations
/// are sent: the supervisor pastes a real link. Meetings never change application decisions, attendance, reports or hours.
/// </summary>
public static class MeetingEndpoints
{
    public static void MapMeetingApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        api.MapPost("/supervisor/meetings", (HttpContext http, MeetingService meetings, RequestAcademicMeetingRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.RequestAsync(a, body, ct))));
        api.MapPut("/supervisor/meetings/{meetingId:guid}", (Guid meetingId, HttpContext http, MeetingService meetings, ReviseAcademicMeetingRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.ReviseAsync(a, meetingId, body, ct))));
        api.MapPut("/supervisor/meetings/{meetingId:guid}/cancel", (Guid meetingId, HttpContext http, MeetingService meetings, InterviewVersionBody body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.CancelAsync(a, meetingId, body, ct))));
        api.MapPut("/supervisor/meetings/{meetingId:guid}/complete", (Guid meetingId, HttpContext http, MeetingService meetings, InterviewVersionBody body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.CompleteAsync(a, meetingId, body, ct))));
        api.MapGet("/supervisor/meetings", (HttpContext http, MeetingService meetings, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.ListForSupervisorAsync(a, ct))));

        api.MapGet("/meetings/mine", (HttpContext http, MeetingService meetings, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.ListForStudentAsync(a, ct))));
        api.MapPut("/meetings/{meetingId:guid}/response", (Guid meetingId, HttpContext http, MeetingService meetings, InterviewResponseBody body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await meetings.RespondAsync(a, meetingId, body, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
