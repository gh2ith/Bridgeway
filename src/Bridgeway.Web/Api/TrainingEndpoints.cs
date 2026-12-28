using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Mvc;
using Bridgeway.Web.Services.Training;

namespace Bridgeway.Web.Api;

/// <summary>
/// Phase 4 API: placements, weekly plans, tasks, submissions, reports and verification. Each service checks the acting
/// account's role and scope. The actor is always the signed-in account.
/// </summary>
public static class TrainingEndpoints
{
    // JSON encodes each file as base64, so allow room for five 1 MB files and the other fields.
    private const long MaxUploadRequestBytes = 8 * 1024 * 1024;

    public static void MapTrainingApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        // placements
        api.MapPost("/applications/{applicationId:guid}/activate", (Guid applicationId, HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.ActivateAsync(a, applicationId, ct))));
        api.MapPut("/placements/{placementId:guid}/end", (Guid placementId, HttpContext http, TrainingService training, EndPlacementRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.EndAsync(a, placementId, body, ct))));
        // ending early: student or company requests, the assigned supervisor notes, the college decides
        api.MapPost("/placements/{placementId:guid}/end-requests", (Guid placementId, HttpContext http, TrainingService training, RequestEndRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.RequestEndAsync(a, placementId, body, ct))));
        api.MapPut("/end-requests/{requestId:guid}/cancel", (Guid requestId, HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.CancelEndRequestAsync(a, requestId, ct))));
        api.MapPut("/end-requests/{requestId:guid}/note", (Guid requestId, HttpContext http, TrainingService training, EndRequestNoteRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.NoteEndRequestAsync(a, requestId, body, ct))));
        api.MapPut("/end-requests/{requestId:guid}/decision", (Guid requestId, HttpContext http, TrainingService training, DecideEndRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.DecideEndRequestAsync(a, requestId, body, ct))));
        api.MapGet("/placements", (HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.ListAsync(a, ct))));
        api.MapGet("/placements/{placementId:guid}", (Guid placementId, HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.GetAsync(a, placementId, ct))));

        // Platform oversight: a narrow, read-only projection for the selected student, not access to training details.
        api.MapGet("/colleges/{collegeId:guid}/students/{studentId:guid}/placement-history",
            (Guid collegeId, Guid studentId, HttpContext http, TrainingService training, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "private, no-store";
                return Act(http, async a => ApiResults.From(await training.ListStudentPlacementHistoryAsync(a, collegeId, studentId, ct)));
            }).RequireAuthorization(PortalPolicies.Platform);

        // company: plan, objectives, tasks
        api.MapPut("/weeks/{weekId:guid}/plan", (Guid weekId, HttpContext http, TrainingService training, UpdateWeekPlanRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.UpdateWeekPlanAsync(a, weekId, body, ct))));
        api.MapPut("/weeks/{weekId:guid}/objectives/{objectiveId:guid}", (Guid weekId, Guid objectiveId, HttpContext http, TrainingService training, SetObjectiveResultRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.SetObjectiveResultAsync(a, weekId, objectiveId, body, ct))));
        api.MapPost("/weeks/{weekId:guid}/tasks", (Guid weekId, HttpContext http, TrainingService training, SaveTaskRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.SaveTaskAsync(a, weekId, null, body, ct))))
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadRequestBytes))
            .RequireRateLimiting(RequestLimits.Upload).WithRequestTimeout(RequestLimits.Upload);
        api.MapPut("/weeks/{weekId:guid}/tasks/{taskId:guid}", (Guid weekId, Guid taskId, HttpContext http, TrainingService training, SaveTaskRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.SaveTaskAsync(a, weekId, taskId, body, ct))));
        api.MapDelete("/weeks/{weekId:guid}/tasks/{taskId:guid}", (Guid weekId, Guid taskId, HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.RemoveTaskAsync(a, weekId, taskId, ct))));
        api.MapPost("/weeks/{weekId:guid}/tasks/{taskId:guid}/files", (Guid weekId, Guid taskId, HttpContext http, TrainingService training, FileInput body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.AttachTaskFileAsync(a, weekId, taskId, body, ct))))
            .WithMetadata(new RequestSizeLimitAttribute(2 * 1024 * 1024))
            .RequireRateLimiting(RequestLimits.Upload).WithRequestTimeout(RequestLimits.Upload);
        api.MapDelete("/weeks/{weekId:guid}/files/{fileId:guid}", (Guid weekId, Guid fileId, HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.RemoveTaskFileAsync(a, weekId, fileId, ct))));

        api.MapGet("/training/files/{fileId:guid}", (Guid fileId, HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a =>
            {
                var download = await training.DownloadPdfAsync(a, fileId, ct);
                if (download.Value is not { } file) return ApiResults.From(download);
                http.Response.Headers.CacheControl = "private, no-store";
                http.Response.Headers.XContentTypeOptions = "nosniff";
                return Results.File(file.Content, file.MediaType, file.FileName);
            }));

        // student work and company review
        api.MapPost("/tasks/{taskId:guid}/submissions", (Guid taskId, HttpContext http, TrainingService training, SubmitTaskRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.SubmitTaskAsync(a, taskId, body, ct))))
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadRequestBytes))
            .RequireRateLimiting(RequestLimits.Upload).WithRequestTimeout(RequestLimits.Upload);
        api.MapPut("/submissions/{submissionId:guid}/review", (Guid submissionId, HttpContext http, TrainingService training, ReviewTaskRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.ReviewTaskAsync(a, submissionId, body, ct))));

        // weekly report and supervisor verification
        api.MapPost("/weeks/{weekId:guid}/report", (Guid weekId, HttpContext http, TrainingService training, SubmitReportRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.SubmitReportAsync(a, weekId, body, ct))))
            .RequireRateLimiting(RequestLimits.Report).WithRequestTimeout(RequestLimits.Report);
        api.MapPut("/reports/{reportId:guid}/review", (Guid reportId, HttpContext http, TrainingService training, ReviewReportRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.ReviewReportAsync(a, reportId, body, ct))));
        api.MapGet("/supervisor/report-visibility", (HttpContext http, TrainingService training, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.GetReportVisibilityAsync(a, ct))));
        api.MapPut("/supervisor/report-visibility", (HttpContext http, TrainingService training, VisibilityRequest body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await training.SetReportVisibilityAsync(a, body, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
