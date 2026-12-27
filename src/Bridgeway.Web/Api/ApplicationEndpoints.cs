using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Applications;

namespace Bridgeway.Web.Api;

/// <summary>
/// Phase 3 API: applications and the company's decision. Applying creates a pending application only. Each service
/// checks the acting account's role and scope. The actor is always the signed-in account.
/// </summary>
public static class ApplicationEndpoints
{
    public static void MapApplicationApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        // student
        api.MapPost("/applications", (HttpContext http, ApplicationService applications, ApplyRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.ApplyAsync(actor, body, ct))));
        api.MapGet("/applications/mine", (HttpContext http, ApplicationService applications, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.ListForStudentAsync(actor, ct))));
        api.MapPut("/applications/{id:guid}/offer", (Guid id, HttpContext http, ApplicationService applications, OfferResponse body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.RespondToOfferAsync(actor, id, body, ct))));
        api.MapPut("/applications/{id:guid}/withdraw", (Guid id, HttpContext http, ApplicationService applications, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.WithdrawAsync(actor, id, ct))));
        api.MapGet("/applications/{id:guid}", (Guid id, HttpContext http, ApplicationService applications, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.GetAsync(actor, id, ct))));

        // company
        api.MapGet("/company/applications", (HttpContext http, ApplicationService applications, string? status, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.ListForCompanyAsync(actor, status, ct))));
        api.MapGet("/college/applications", (HttpContext http, ApplicationService applications, string? status, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.ListForCollegeAsync(actor, status, ct))));
        api.MapPut("/company/applications/{id:guid}/decision", (Guid id, HttpContext http, ApplicationService applications, DecideRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await applications.DecideAsync(actor, id, body, ct))));

        // interviews belong to an application and never change the hiring decision
        api.MapPost("/company/applications/{applicationId:guid}/interview", (Guid applicationId, HttpContext http, InterviewService interviews, InterviewDetails body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.RequestAsync(actor, applicationId, body, ct))));
        api.MapPut("/company/interviews/{meetingId:guid}", (Guid meetingId, HttpContext http, InterviewService interviews, ReviseInterviewRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.ReviseAsync(actor, meetingId, body, ct))));
        api.MapPut("/company/interviews/{meetingId:guid}/cancel", (Guid meetingId, HttpContext http, InterviewService interviews, InterviewVersionBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.CancelAsync(actor, meetingId, body, ct))));
        api.MapPut("/company/interviews/{meetingId:guid}/complete", (Guid meetingId, HttpContext http, InterviewService interviews, InterviewVersionBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.CompleteAsync(actor, meetingId, body, ct))));
        api.MapGet("/company/interviews", (HttpContext http, InterviewService interviews, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.ListForCompanyAsync(actor, ct))));
        api.MapGet("/interviews/mine", (HttpContext http, InterviewService interviews, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.ListForStudentAsync(actor, ct))));
        api.MapPut("/interviews/{meetingId:guid}/response", (Guid meetingId, HttpContext http, InterviewService interviews, InterviewResponseBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await interviews.RespondAsync(actor, meetingId, body, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
