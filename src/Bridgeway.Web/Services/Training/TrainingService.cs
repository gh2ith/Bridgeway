using System.Security.Cryptography;
using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Training;

/// <summary>
/// Training from placement activation to verified hours. The agreed weeks and their hours are copied from the application
/// and never change. Weeks open in sequence: week 1 is open, and each later week opens once the company has submitted the
/// previous week's report, whatever the supervisor decided. A submitted or verified week is read-only. The company writes
/// plans, tasks and reports; the student submits work; the assigned academic supervisor verifies a report, which credits the
/// week's full agreed hours exactly once. Attendance and task completion never credit hours. Every method takes the acting
/// account's id from the signed-in session and checks scope itself.
/// </summary>
public sealed partial class TrainingService(BridgewayDbContext db)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This record was changed by someone else. Reload and try again.";
    private const int MaxPdfBytes = 1_048_576;
    private const int MaxTaskFiles = 5;

    // What a company may attach to a task. Programs, web pages, SVG and macro-enabled Office files are left out on purpose.
    private static readonly Dictionary<string, (string MediaType, byte[] Signature)> TaskFileTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = ("application/pdf", "%PDF-"u8.ToArray()),
        [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", [0x50, 0x4B, 0x03, 0x04]),
        [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [0x50, 0x4B, 0x03, 0x04]),
        [".pptx"] = ("application/vnd.openxmlformats-officedocument.presentationml.presentation", [0x50, 0x4B, 0x03, 0x04]),
        [".zip"] = ("application/zip", [0x50, 0x4B, 0x03, 0x04]),
        [".png"] = ("image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        [".jpg"] = ("image/jpeg", [0xFF, 0xD8, 0xFF]),
        [".jpeg"] = ("image/jpeg", [0xFF, 0xD8, 0xFF]),
        [".txt"] = ("text/plain", []),
        [".csv"] = ("text/csv", [])
    };
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    // =====================================================================================
    // Placement
    // =====================================================================================

    /// <summary>
    /// Starts training for an offer the student accepted. The student or their college administrator activates it;
    /// this is administration, not a second hiring decision. The agreed schedule and college requirements are copied from the
    /// application and stay fixed for the placement.
    /// </summary>
    public async Task<Outcome<PlacementView>> ActivateAsync(Guid actorId, Guid applicationId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var application = await db.Applications.FirstOrDefaultAsync(a => a.ApplicationId == applicationId, ct);
        if (actor is null || application is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Application not found.");
        var studentUser = await db.Students.AsNoTracking().Where(s => s.StudentId == application.StudentId).Select(s => s.UserId).FirstAsync(ct);
        var allowed = (actor.Role == "CollegeAdmin" && actor.OrganizationId == application.CollegeId) || (actor.Role == "Student" && actor.UserId == studentUser);
        if (!allowed) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Application not found.");

        if (application.Status != "Accepted") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Training starts only after the student accepts the offer.");
        var partnership = await db.Partnerships.AsNoTracking().Where(p => p.CollegeId == application.CollegeId && p.CompanyId == application.CompanyId).Select(p => p.Status).FirstOrDefaultAsync(ct);
        if (partnership != "Active")
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, partnership is null
                ? "The college and the company are not linked, so a new placement cannot start."
                : "This partnership is paused, so a new placement cannot start.");
        if (await db.Organizations.CountAsync(o => (o.OrganizationId == application.CollegeId || o.OrganizationId == application.CompanyId) && o.Status == "Active", ct) != 2)
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Both organization accounts must be active for a new placement.");
        if (await db.Placements.AnyAsync(p => p.StudentId == application.StudentId && p.Status == "Active", ct))
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This student already has an active placement.");

        var schedule = JsonSerializer.Deserialize<List<ScheduleItem>>(application.ScheduleJson, Json) ?? [];
        var placement = new Placement
        {
            PlacementId = Guid.NewGuid(), ApplicationId = applicationId, StudentId = application.StudentId, CollegeId = application.CollegeId, CompanyId = application.CompanyId,
            RoleTitle = application.ListingTitle, RequiredHours = application.RequiredHours, MinimumWeeks = application.MinimumWeeks, MaximumWeeklyHours = application.MaximumWeeklyHours,
            StartDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, AmmanZone())), Status = "Active", ActivatedBy = actorId
        };
        db.Placements.Add(placement);
        await db.SaveChangesAsync(ct);
        db.PlacementWeeks.AddRange(schedule.OrderBy(w => w.WeekNumber).Select(w => new PlacementWeek
        {
            WeekId = Guid.NewGuid(), PlacementId = placement.PlacementId, WeekNumber = w.WeekNumber, AgreedTitle = w.Title, AllocatedHours = w.AllocatedHours,
            WorkTitle = w.Title, Status = "Draft", PlanRevision = 1, ObjectivesJson = "[]"
        }));
        application.Status = "Placed";
        db.Histories.Add(Entry(actorId, "Placement", placement.PlacementId, "Activated", null, new { applicationId, weeks = schedule.Count }));
        await db.NotifyStudent(placement.StudentId, "tab-progress", "Training activated", placement.RoleTitle, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(actorId, placement.PlacementId, ct);
    }

    /// <summary>
    /// The college administrator ends a placement early as a withdrawal, termination or transfer. Its weeks, reports and verified
    /// hours stay on record. A request waiting for a decision is closed as approved.
    /// </summary>
    public async Task<Outcome<PlacementView>> EndAsync(Guid actorId, Guid placementId, EndPlacementRequest request, CancellationToken ct = default)
    {
        var placement = await db.Placements.FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (await ActorAsync(actorId, ct) is not { Role: "CollegeAdmin" } actor || placement is null || actor.OrganizationId != placement.CollegeId)
            return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Placement not found.");
        var reason = AccountService.CleanOrNull(request.Reason);
        if (reason is null || reason.Length > 1500) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Give a reason of up to 1500 characters.");
        var type = ParseEndType(request.EndType);
        if (type is null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Choose withdrawal, termination or transfer.");
        if (placement.Status != "Active") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Only an active placement can be ended.");
        EndPlacement(placement, type, reason);
        await CloseOpenEndRequestAsync(actorId, placementId, "Approved", reason, ct);
        db.Histories.Add(Entry(actorId, "Placement", placementId, "Ended", reason, new { endType = type }));
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<PlacementView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, placementId, ct);
    }

    // =====================================================================================
    // Plan, objectives and tasks (company)
    // =====================================================================================

    /// <summary>Rewrites a week's title and checklist. Future weeks can be planned ahead; a submitted or verified week cannot. Allocated hours never change.</summary>
    public async Task<Outcome<PlacementView>> UpdateWeekPlanAsync(Guid actorId, Guid weekId, UpdateWeekPlanRequest request, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        var week = ctx.Week!;
        if (!PlanEditable(week)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This week is submitted or verified, so its plan is read-only.");
        var title = AccountService.Clean(request.Title);
        var objectives = (request.Objectives ?? []).Select(o => (o.ObjectiveId, Text: AccountService.Clean(o.Text))).ToList();
        var problem = AccountService.Text(title, "Week title", 160)
            ?? (objectives.Count is < 1 or > 20 ? "Add from 1 to 20 checklist objectives." : null)
            ?? (objectives.Any(o => o.Text.Length is 0 or > 500) ? "Each objective needs 1 to 500 characters." : null)
            ?? (objectives.Select(o => o.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() != objectives.Count ? "Objective wording must be distinct within a week." : null);
        if (problem is not null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, problem);

        var existing = JsonSerializer.Deserialize<List<StoredObjective>>(week.ObjectivesJson, Json) ?? [];
        var known = existing.ToDictionary(o => o.ObjectiveId);
        if (objectives.Any(o => o.ObjectiveId is { } id && !known.ContainsKey(id))) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "An objective belongs to another week or was removed.");

        var next = objectives.Select((o, i) =>
        {
            var id = o.ObjectiveId ?? Guid.NewGuid();
            // A reworded objective starts again: its earlier result and evidence no longer apply.
            var kept = known.TryGetValue(id, out var old) && string.Equals(old.Text, o.Text, StringComparison.Ordinal) ? old : null;
            return new StoredObjective(id, i + 1, o.Text, kept?.IsComplete ?? false, kept?.Evidence);
        }).ToList();
        db.Histories.Add(Entry(actorId, "Week", weekId, "Plan updated", null, new { revision = week.PlanRevision + 1, previousTitle = week.WorkTitle, previousObjectives = existing.Select(o => o.Text) }));
        week.WorkTitle = title; week.ObjectivesJson = JsonSerializer.Serialize(next); week.PlanRevision += 1;
        return await SaveThenAsync(actorId, week.PlacementId, ct);
    }

    /// <summary>The company records an objective's result. The week must be open (the previous report submitted) and not submitted or verified.</summary>
    public async Task<Outcome<PlacementView>> SetObjectiveResultAsync(Guid actorId, Guid weekId, Guid objectiveId, SetObjectiveResultRequest request, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        var week = ctx.Week!;
        if (!WorkEditable(week, ctx.Weeks!, ctx.ReportedWeekIds!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, LockedMessage(week, ctx.Weeks!, ctx.ReportedWeekIds!));
        var evidence = AccountService.CleanOrNull(request.Evidence);
        if (evidence is { Length: > 500 }) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Evidence must be 500 characters or fewer.");
        var list = JsonSerializer.Deserialize<List<StoredObjective>>(week.ObjectivesJson, Json) ?? [];
        var index = list.FindIndex(o => o.ObjectiveId == objectiveId);
        if (index < 0) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Objective not found.");
        list[index] = list[index] with { IsComplete = request.IsComplete, Evidence = evidence };
        week.ObjectivesJson = JsonSerializer.Serialize(list);
        db.Entry(week).Property(w => w.ObjectivesJson).IsModified = true;
        return await SaveThenAsync(actorId, week.PlacementId, ct);
    }

    /// <summary>Creates a task (no <paramref name="taskId"/>) with at least one file, or rewrites its instructions. A due date is always required. Instructions stay editable under the report locks.</summary>
    public async Task<Outcome<PlacementView>> SaveTaskAsync(Guid actorId, Guid weekId, Guid? taskId, SaveTaskRequest request, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        var week = ctx.Week!;
        if (!PlanEditable(week)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This week is submitted or verified, so its tasks are read-only.");
        var title = AccountService.Clean(request.Title);
        var instructions = AccountService.CleanOrNull(request.Instructions);
        var problem = AccountService.Text(title, "Task title", 120) ?? (instructions is { Length: > 2000 } ? "Instructions must be 2000 characters or fewer." : null)
            ?? (request.DueDate is null ? "Choose a due date." : null);
        if (problem is not null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, problem);

        if (taskId is null)
        {
            var files = request.Files ?? [];
            if (files.Count == 0) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Attach at least one file.");
            if (files.Count > MaxTaskFiles) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, $"Attach up to {MaxTaskFiles} files.");
            foreach (var f in files) if (ValidateTaskFile(f) is { } invalid) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, invalid);
            var task = new WorkTask { TaskId = Guid.NewGuid(), WeekId = weekId, Title = title, Instructions = instructions, DueDate = request.DueDate, CreatedBy = actorId };
            db.WorkTasks.Add(task);
            db.FileAssets.AddRange(files.Select(f => StoreFile(actorId, f, task.TaskId, null)));
            db.Histories.Add(Entry(actorId, "Task", task.TaskId, "Created", null, new { weekId }));
        }
        else
        {
            var task = await db.WorkTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.WeekId == weekId && t.RemovedAt == null, ct);
            if (task is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Task not found in this week.");
            db.Histories.Add(Entry(actorId, "Task", task.TaskId, "Edited", null, new { revision = task.Revision + 1, previousTitle = task.Title, previousInstructions = task.Instructions, previousDue = task.DueDate }));
            task.Title = title; task.Instructions = instructions; task.DueDate = request.DueDate; task.Revision += 1; task.UpdatedAt = DateTime.UtcNow;
        }
        return await SaveThenAsync(actorId, week.PlacementId, ct);
    }

    /// <summary>Removes a task from the week. It stays on record with its submissions.</summary>
    public async Task<Outcome<PlacementView>> RemoveTaskAsync(Guid actorId, Guid weekId, Guid taskId, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        if (!PlanEditable(ctx.Week!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This week is submitted or verified, so its tasks are read-only.");
        var task = await db.WorkTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.WeekId == weekId && t.RemovedAt == null, ct);
        if (task is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Task not found in this week.");
        task.RemovedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, "Task", taskId, "Removed", null, new { weekId }));
        return await SaveThenAsync(actorId, ctx.Week!.PlacementId, ct);
    }

    /// <summary>Stores a file the company attached to a task.</summary>
    public async Task<Outcome<PlacementView>> AttachTaskFileAsync(Guid actorId, Guid weekId, Guid taskId, FileInput file, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        if (!PlanEditable(ctx.Week!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This week is submitted or verified, so its tasks are read-only.");
        if (!await db.WorkTasks.AnyAsync(t => t.TaskId == taskId && t.WeekId == weekId && t.RemovedAt == null, ct)) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Task not found in this week.");
        var problem = ValidateTaskFile(file);
        if (problem is not null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, problem);
        db.FileAssets.Add(StoreFile(actorId, file, taskId, null));
        return await SaveThenAsync(actorId, ctx.Week!.PlacementId, ct);
    }

    public async Task<Outcome<PlacementView>> RemoveTaskFileAsync(Guid actorId, Guid weekId, Guid fileId, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        if (!PlanEditable(ctx.Week!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This week is submitted or verified, so its tasks are read-only.");
        var file = await (from f in db.FileAssets join t in db.WorkTasks on f.TaskId equals t.TaskId where f.FileId == fileId && t.WeekId == weekId && f.RemovedAt == null select f).FirstOrDefaultAsync(ct);
        if (file is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "File not found.");
        if (!await db.FileAssets.AnyAsync(f => f.TaskId == file.TaskId && f.FileId != fileId && f.RemovedAt == null, ct))
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "A task needs at least one file. Attach the replacement first.");
        file.RemovedAt = DateTime.UtcNow;
        return await SaveThenAsync(actorId, ctx.Week!.PlacementId, ct);
    }

    // =====================================================================================
    // Student work and company review
    // =====================================================================================

    /// <summary>
    /// The student submits their work, and a new version only after the company requests changes on the latest one.
    /// Earlier versions, links and files stay on record.
    /// </summary>
    public async Task<Outcome<PlacementView>> SubmitTaskAsync(Guid actorId, Guid taskId, SubmitTaskRequest request, CancellationToken ct = default)
    {
        var task = await db.WorkTasks.FirstOrDefaultAsync(t => t.TaskId == taskId && t.RemovedAt == null, ct);
        if (task is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Task not found.");
        var ctx = await WeekAsync(actorId, task.WeekId, "Student", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        var week = ctx.Week!;
        if (!WorkEditable(week, ctx.Weeks!, ctx.ReportedWeekIds!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, LockedMessage(week, ctx.Weeks!, ctx.ReportedWeekIds!));

        var description = AccountService.CleanOrNull(request.Description);
        var url = AccountService.CleanOrNull(request.WorkUrl);
        var files = request.Files ?? [];
        if (description is null && url is null && files.Count == 0) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Describe your work, add a link or attach a PDF.");
        if (description is { Length: > 3000 }) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "The description must be 3000 characters or fewer.");
        if (url is not null && (url.Length > 2048 || !(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "The link must start with http:// or https://.");
        if (files.Count > 5) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Attach up to 5 PDFs.");
        foreach (var f in files) if (ValidatePdf(f) is { } pdf) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, pdf);

        var latest = await db.TaskSubmissions.Where(s => s.TaskId == taskId)
            .OrderByDescending(s => s.VersionNumber)
            .Select(s => new { s.VersionNumber, s.Outcome }).FirstOrDefaultAsync(ct);
        if (latest is not null && latest.Outcome != "Changes requested")
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, latest.Outcome == "Completed"
                ? "This task is complete. No further submissions are allowed."
                : "Your work is awaiting company review. You can resubmit only if the company requests changes.");

        var version = (latest?.VersionNumber ?? 0) + 1;
        var submission = new TaskSubmission { SubmissionId = Guid.NewGuid(), TaskId = taskId, VersionNumber = version, TaskRevision = task.Revision, Description = description, WorkUrl = url, SubmittedBy = actorId };
        db.TaskSubmissions.Add(submission);
        db.FileAssets.AddRange(files.Select(file => StoreFile(actorId, file, null, submission.SubmissionId)));
        db.Histories.Add(Entry(actorId, "Task", taskId, "Work submitted", null, new { version, files = files.Count }));
        try { return await SaveThenAsync(actorId, week.PlacementId, ct); }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            db.ChangeTracker.Clear();
            return Outcome<PlacementView>.Fail(AccountFailure.Conflict, Changed);
        }
    }

    /// <summary>The company reviews the latest version. Only Completed lets the week be reported; Changes requested needs feedback.</summary>
    public async Task<Outcome<PlacementView>> ReviewTaskAsync(Guid actorId, Guid submissionId, ReviewTaskRequest request, CancellationToken ct = default)
    {
        var submission = await db.TaskSubmissions.FirstOrDefaultAsync(s => s.SubmissionId == submissionId, ct);
        var task = submission is null ? null : await db.WorkTasks.FirstOrDefaultAsync(t => t.TaskId == submission.TaskId && t.RemovedAt == null, ct);
        if (submission is null || task is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Submission not found.");
        var ctx = await WeekAsync(actorId, task.WeekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        var week = ctx.Week!;
        if (!WorkEditable(week, ctx.Weeks!, ctx.ReportedWeekIds!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, LockedMessage(week, ctx.Weeks!, ctx.ReportedWeekIds!));
        if (request.Outcome is not ("Completed" or "Changes requested")) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Outcome must be Completed or Changes requested.");
        var feedback = AccountService.CleanOrNull(request.Feedback);
        if (feedback is { Length: > 3000 }) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Feedback must be 3000 characters or fewer.");
        if (request.Outcome == "Changes requested" && feedback is null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Say what needs to change.");
        if (await db.TaskSubmissions.AnyAsync(s => s.TaskId == submission.TaskId && s.VersionNumber > submission.VersionNumber, ct)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Only the latest submission can be reviewed.");
        if (submission.Outcome is not null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This submission has already been reviewed.");

        submission.Outcome = request.Outcome; submission.Feedback = feedback; submission.ReviewedBy = actorId; submission.ReviewedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, "Task", submission.TaskId, "Reviewed", feedback, new { version = submission.VersionNumber, outcome = request.Outcome }));
        return await SaveThenAsync(actorId, week.PlacementId, ct);
    }

    // =====================================================================================
    // Weekly report and verification
    // =====================================================================================

    /// <summary>
    /// The company ends the week with its report. It reports the full agreed allocation and needs feedback and a latest
    /// review of Completed on every active task. It unlocks the next week, whatever the supervisor later decides.
    /// </summary>
    public async Task<Outcome<PlacementView>> SubmitReportAsync(Guid actorId, Guid weekId, SubmitReportRequest request, CancellationToken ct = default)
    {
        var ctx = await WeekAsync(actorId, weekId, "CompanyAdmin", ct);
        if (ctx.Denied is not null) return ctx.Denied;
        var week = ctx.Week!;
        if (!WorkEditable(week, ctx.Weeks!, ctx.ReportedWeekIds!)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, LockedMessage(week, ctx.Weeks!, ctx.ReportedWeekIds!));
        var feedback = AccountService.Clean(request.Feedback);
        var problem = AccountService.Text(feedback, "Weekly feedback", 3000);
        if (problem is not null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, problem);
        if (await HasIncompleteTasksAsync(weekId, ct)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Every active task needs a latest company review of Completed before the week can be reported.");

        var number = (await db.WeeklyReports.Where(r => r.WeekId == weekId).MaxAsync(r => (int?)r.SubmissionNumber, ct) ?? 0) + 1;
        var report = new WeeklyReport
        {
            ReportId = Guid.NewGuid(), WeekId = weekId, SubmissionNumber = number, PlanRevision = week.PlanRevision, ReportedHours = week.AllocatedHours,
            CompanyFeedback = feedback, SubmittedBy = actorId, ObjectivesJson = week.ObjectivesJson
        };
        db.WeeklyReports.Add(report);
        week.Status = "Submitted";
        db.Histories.Add(Entry(actorId, "Report", report.ReportId, "Submitted", null, new { weekId, number, hours = week.AllocatedHours }));
        var traineeId = await db.Placements.Where(p => p.PlacementId == week.PlacementId).Select(p => p.StudentId).SingleAsync(ct);
        await db.NotifySupervisor(traineeId, "tab-reports", "Weekly report awaiting review", $"Week {week.WeekNumber} is ready for verification.", ct);
        return await SaveThenAsync(actorId, week.PlacementId, ct);
    }

    /// <summary>
    /// The assigned academic supervisor verifies the latest report (crediting the week's full allocation once) or asks for a
    /// revision. Verification again needs every task completed. The supervisor gives no rating and never scores objectives.
    /// </summary>
    public async Task<Outcome<PlacementView>> ReviewReportAsync(Guid actorId, Guid reportId, ReviewReportRequest request, CancellationToken ct = default)
    {
        var report = await db.WeeklyReports.FirstOrDefaultAsync(r => r.ReportId == reportId, ct);
        var week = report is null ? null : await db.PlacementWeeks.FirstOrDefaultAsync(w => w.WeekId == report.WeekId, ct);
        if (report is null || week is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Report not found.");
        var supervisor = await AssignedSupervisorAsync(actorId, week.PlacementId, ct);
        if (supervisor is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Report not found.");
        var placement = await db.Placements.AsNoTracking().FirstAsync(p => p.PlacementId == week.PlacementId, ct);
        if (placement.Status != "Active") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This placement is no longer active.");

        var latest = await db.WeeklyReports.Where(r => r.WeekId == week.WeekId).MaxAsync(r => r.SubmissionNumber, ct);
        if (week.Status != "Submitted" || report.Decision is not null || report.SubmissionNumber != latest || report.ReportedHours != week.AllocatedHours)
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This report is not awaiting your review.");
        if (request.Decision is not ("Verified" or "Revision requested")) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Choose Verified or Revision requested.");
        var notes = AccountService.CleanOrNull(request.Notes);
        if (notes is { Length: > 3000 }) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Notes must be 3000 characters or fewer.");
        if (request.Decision == "Revision requested" && notes is null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Say what needs to be revised.");
        if (request.Decision == "Verified" && await HasIncompleteTasksAsync(week.WeekId, ct)) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Tasks that are not completed block verification.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // The report's decision is saved first: the week's verified credit points at it.
            report.Decision = request.Decision; report.SupervisorId = supervisor.SupervisorId; report.Notes = notes; report.ReviewedAt = DateTime.UtcNow;
            db.Histories.Add(Entry(actorId, "Report", reportId, request.Decision, notes, new { weekId = week.WeekId }));
            await db.NotifyAdmins("CompanyAdmin", placement.CompanyId, "tab-weekly-reports", $"Week {week.WeekNumber} · {request.Decision}", placement.RoleTitle, ct);
            if (request.Decision == "Verified")
                await db.NotifyStudent(placement.StudentId, "tab-progress", "Weekly hours verified", $"Week {week.WeekNumber} · {placement.RoleTitle}", ct);
            await db.SaveChangesAsync(ct);
            if (request.Decision == "Verified")
            {
                week.Status = "Verified"; week.VerifiedReportId = reportId; week.VerifiedHours = week.AllocatedHours; week.VerifiedAt = DateTime.UtcNow;
            }
            else week.Status = "Revision";
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            db.ChangeTracker.Clear();
            return Outcome<PlacementView>.Fail(AccountFailure.Conflict, "This week has already been verified.");
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<PlacementView>.Fail(AccountFailure.Conflict, Changed); }
        return await GetAsync(actorId, week.PlacementId, ct);
    }

    /// <summary>
    /// One setting per supervisor that applies to all their assigned students and all weeks, including future ones. When it is
    /// on, students no longer see weekly statuses, objective results, company feedback or review notes. The plan, tasks and
    /// verified totals stay visible, and verification itself is unchanged.
    /// </summary>
    public async Task<Outcome<bool>> SetReportVisibilityAsync(Guid actorId, VisibilityRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return Outcome<bool>.Fail(AccountFailure.Forbidden, "Only an academic supervisor changes their report policy.");
        var supervisor = await db.Supervisors.FirstAsync(s => s.UserId == actorId, ct);
        supervisor.IsRestricted = request.Restricted; supervisor.VisibilityUpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, "Account", actorId, request.Restricted ? "Report visibility restricted" : "Report visibility restored", null, new { }));
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    public async Task<Outcome<VisibilityRequest>> GetReportVisibilityAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return Outcome<VisibilityRequest>.Fail(AccountFailure.Forbidden, "Only an academic supervisor has a report policy.");
        var restricted = await db.Supervisors.AsNoTracking().Where(s => s.UserId == actorId).Select(s => s.IsRestricted).FirstAsync(ct);
        return Outcome<VisibilityRequest>.Ok(new VisibilityRequest(restricted));
    }

    // =====================================================================================
    // Reading
    // =====================================================================================

    public async Task<Outcome<IReadOnlyList<PlacementSummary>>> ListAsync(Guid actorId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null) return Outcome<IReadOnlyList<PlacementSummary>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var placements = await (from p in ScopedPlacements(actor).AsNoTracking()
                                join a in db.Applications on p.ApplicationId equals a.ApplicationId
                                join c in db.Organizations on p.CompanyId equals c.OrganizationId
                                orderby p.CreatedAt descending
                                select new { p, a.ProfileName, CompanyName = c.Name }).ToListAsync(ct);
        var ids = placements.Select(x => x.p.PlacementId).ToList();
        var weeks = await db.PlacementWeeks.AsNoTracking().Where(w => ids.Contains(w.PlacementId)).Select(w => new { w.PlacementId, w.Status, w.VerifiedHours }).ToListAsync(ct);
        var openRequests = (await db.PlacementEndRequests.AsNoTracking().Where(r => ids.Contains(r.PlacementId) && r.Status == "Open").Select(r => r.PlacementId).ToListAsync(ct)).ToHashSet();
        return Outcome<IReadOnlyList<PlacementSummary>>.Ok(placements.Select(x =>
        {
            var mine = weeks.Where(w => w.PlacementId == x.p.PlacementId).ToList();
            return new PlacementSummary(x.p.PlacementId, x.p.StudentId, x.ProfileName, x.CompanyName, x.p.RoleTitle, x.p.Status, x.p.StartDate, x.p.RequiredHours,
                mine.Sum(w => w.VerifiedHours ?? 0), mine.Count(w => w.Status == "Verified"), mine.Count, openRequests.Contains(x.p.PlacementId));
        }).ToList());
    }

    /// <summary>
    /// Platform oversight for one student in the selected college. Do not use the general training-detail endpoint:
    /// the register needs only placement outcomes and verified-hour totals, not reports, task work or evaluations.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<PlacementHistoryItem>>> ListStudentPlacementHistoryAsync(
        Guid actorId, Guid collegeId, Guid studentId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "PlatformAdmin" })
            return Outcome<IReadOnlyList<PlacementHistoryItem>>.Fail(AccountFailure.Forbidden, NotAllowed);
        if (!await db.Students.AnyAsync(s => s.StudentId == studentId && s.CollegeId == collegeId, ct))
            return Outcome<IReadOnlyList<PlacementHistoryItem>>.Fail(AccountFailure.NotFound, "Student not found in this college.");

        var history = await (from placement in db.Placements.AsNoTracking()
                             join company in db.Organizations on placement.CompanyId equals company.OrganizationId
                             where placement.StudentId == studentId && placement.CollegeId == collegeId
                             orderby placement.Status == "Active" descending, placement.StartDate descending, placement.CreatedAt descending, placement.PlacementId
                             select new PlacementHistoryItem(
                                 company.Name, placement.RoleTitle, placement.Status, placement.StartDate, placement.EndDate, placement.EndType,
                                 placement.RequiredHours,
                                 db.PlacementWeeks.Where(w => w.PlacementId == placement.PlacementId && w.Status == "Verified").Sum(w => w.VerifiedHours) ?? 0))
            .ToListAsync(ct);
        return Outcome<IReadOnlyList<PlacementHistoryItem>>.Ok(history);
    }

    private IQueryable<Placement> ScopedPlacements(UserAccount actor) => actor.Role switch
    {
        "Student" => from p in db.Placements join s in db.Students on p.StudentId equals s.StudentId where s.UserId == actor.UserId select p,
        "CompanyAdmin" => db.Placements.Where(p => p.CompanyId == actor.OrganizationId),
        "CollegeAdmin" => db.Placements.Where(p => p.CollegeId == actor.OrganizationId),
        "Supervisor" => from p in db.Placements
                        join a in db.AcademicAssignments on p.StudentId equals a.StudentId
                        join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                        where a.EndedAt == null && sv.UserId == actor.UserId select p,
        _ => db.Placements.Where(_ => false)
    };

    public async Task<Outcome<PdfDownload>> DownloadPdfAsync(Guid actorId, Guid fileId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null) return Outcome<PdfDownload>.Fail(AccountFailure.NotFound, "File unavailable.");

        var files = db.FileAssets.AsNoTracking().Where(f => f.FileId == fileId && f.RemovedAt == null
            && f.StorageState == "Available" && f.Content != null);
        var taskFiles = files.Where(f => f.Purpose == "TaskAttachment").Select(f => new { f.TaskId, f.FileName, f.Content, f.MediaType });
        var submissionFiles = from file in files
                              join submission in db.TaskSubmissions on file.SubmissionId equals submission.SubmissionId
                              where file.Purpose == "Submission"
                              select new { TaskId = (Guid?)submission.TaskId, file.FileName, file.Content, file.MediaType };
        var download = await (from file in taskFiles.Concat(submissionFiles)
                              join task in db.WorkTasks on file.TaskId equals task.TaskId
                              join week in db.PlacementWeeks on task.WeekId equals week.WeekId
                              where task.RemovedAt == null && ScopedPlacements(actor).Any(p => p.PlacementId == week.PlacementId)
                              select new PdfDownload(file.FileName, file.Content!, file.MediaType)).FirstOrDefaultAsync(ct);
        return download is null
            ? Outcome<PdfDownload>.Fail(AccountFailure.NotFound, "File unavailable.")
            : Outcome<PdfDownload>.Ok(download);
    }

    public async Task<Outcome<PlacementView>> GetAsync(Guid actorId, Guid placementId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is null || placement is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Placement not found.");
        var student = await db.Students.AsNoTracking().FirstAsync(s => s.StudentId == placement.StudentId, ct);
        var supervisorLink = await (from a in db.AcademicAssignments join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId join u in db.UserAccounts on sv.UserId equals u.UserId
                                    where a.StudentId == placement.StudentId && a.EndedAt == null select new { sv.UserId, sv.IsRestricted, u.FullName }).FirstOrDefaultAsync(ct);
        var allowed = actor.Role switch
        {
            "Student" => student.UserId == actorId,
            "CompanyAdmin" => actor.OrganizationId == placement.CompanyId,
            "CollegeAdmin" => actor.OrganizationId == placement.CollegeId,
            "Supervisor" => supervisorLink?.UserId == actorId,
            _ => false
        };
        if (!allowed) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Placement not found.");

        var hide = actor.Role == "Student" && supervisorLink?.IsRestricted == true;
        var weeks = await db.PlacementWeeks.AsNoTracking().Where(w => w.PlacementId == placementId).OrderBy(w => w.WeekNumber).ToListAsync(ct);
        var weekIds = weeks.Select(w => w.WeekId).ToList();
        var reports = await db.WeeklyReports.AsNoTracking().Where(r => weekIds.Contains(r.WeekId)).OrderBy(r => r.SubmissionNumber).ToListAsync(ct);
        var tasks = await db.WorkTasks.AsNoTracking().Where(t => weekIds.Contains(t.WeekId) && t.RemovedAt == null).OrderBy(t => t.CreatedAt).ToListAsync(ct);
        var taskIds = tasks.Select(t => t.TaskId).ToList();
        var submissions = await db.TaskSubmissions.AsNoTracking().Where(s => taskIds.Contains(s.TaskId)).OrderBy(s => s.VersionNumber).ToListAsync(ct);
        var subIds = submissions.Select(s => s.SubmissionId).ToList();
        var files = await db.FileAssets.AsNoTracking().Where(f => f.RemovedAt == null && ((f.TaskId != null && taskIds.Contains(f.TaskId.Value)) || (f.SubmissionId != null && subIds.Contains(f.SubmissionId.Value)))).Select(f => new { f.TaskId, f.SubmissionId, View = new FileView(f.FileId, f.FileName, f.ByteSize, f.StorageState) }).ToListAsync(ct);
        var reported = reports.Select(r => r.WeekId).ToHashSet();
        var names = await (from a in db.Applications join c in db.Organizations on a.CompanyId equals c.OrganizationId join k in db.Organizations on a.CollegeId equals k.OrganizationId
                           where a.ApplicationId == placement.ApplicationId select new { a.ProfileName, Company = c.Name, College = k.Name }).FirstAsync(ct);

        var endRequests = await EndRequestViewsAsync(actor, placement, actor.Role == "Supervisor" && supervisorLink?.UserId == actorId, ct);

        var weekViews = weeks.Select(w =>
        {
            var objectives = (JsonSerializer.Deserialize<List<StoredObjective>>(w.ObjectivesJson, Json) ?? []).Select(o => new ObjectiveView(o.ObjectiveId, o.Ordinal, o.Text, hide ? null : o.IsComplete, hide ? null : o.Evidence)).ToList();
            var taskViews = tasks.Where(t => t.WeekId == w.WeekId).Select(t =>
            {
                var subs = submissions.Where(s => s.TaskId == t.TaskId).Select(s => new SubmissionView(s.SubmissionId, s.VersionNumber, s.TaskRevision, s.Description, s.WorkUrl, s.SubmittedAt, s.Outcome, s.Feedback, s.ReviewedAt,
                    files.Where(f => f.SubmissionId == s.SubmissionId).Select(f => f.View).ToList())).ToList();
                return new TaskView(t.TaskId, t.Title, t.Instructions, t.DueDate, t.Revision, files.Where(f => f.TaskId == t.TaskId).Select(f => f.View).ToList(), subs, subs.LastOrDefault()?.Outcome);
            }).ToList();
            var reportViews = hide ? [] : reports.Where(r => r.WeekId == w.WeekId).Select(r => new ReportView(r.ReportId, r.SubmissionNumber, r.ReportedHours, r.CompanyFeedback, r.SubmittedAt,
                (JsonSerializer.Deserialize<List<StoredObjective>>(r.ObjectivesJson, Json) ?? []).Select(o => new ObjectiveView(o.ObjectiveId, o.Ordinal, o.Text, o.IsComplete, o.Evidence)).ToList(), r.Decision, r.Notes, r.ReviewedAt)).ToList();
            return new WeekView(w.WeekId, w.WeekNumber, w.AgreedTitle, w.WorkTitle, w.AllocatedHours, hide ? "Hidden" : w.Status, w.PlanRevision, IsUnlocked(w, weeks, reported), PlanEditable(w) && placement.Status == "Active",
                objectives, taskViews, reportViews, w.VerifiedHours, Convert.ToBase64String(w.RowVersion));
        }).ToList();

        return Outcome<PlacementView>.Ok(new PlacementView(placement.PlacementId, placement.ApplicationId, placement.StudentId, names.ProfileName, placement.CompanyId, names.Company, placement.CollegeId, names.College,
            placement.RoleTitle, placement.Status, placement.StartDate, placement.EndDate, placement.EndReason, placement.RequiredHours, placement.MinimumWeeks, placement.MaximumWeeklyHours,
            weeks.Sum(w => w.AllocatedHours), weeks.Sum(w => w.VerifiedHours ?? 0), weeks.Count(w => w.Status == "Verified"), weeks.Count, supervisorLink?.FullName, hide,
            weekViews, Convert.ToBase64String(placement.RowVersion), placement.EndType, endRequests));
    }

    // =====================================================================================
    // Rules and helpers
    // =====================================================================================

    private sealed record ScheduleItem(int WeekNumber, string Title, int AllocatedHours);
    private sealed record StoredObjective(Guid ObjectiveId, int Ordinal, string Text, bool IsComplete, string? Evidence);

    /// <summary>The week after the previous one's report: week 1 is always open.</summary>
    private static bool IsUnlocked(PlacementWeek week, IReadOnlyList<PlacementWeek> all, ISet<Guid> reportedWeekIds) =>
        week.WeekNumber == 1 || (all.FirstOrDefault(w => w.WeekNumber == week.WeekNumber - 1) is { } previous && reportedWeekIds.Contains(previous.WeekId));

    /// <summary>Plans, task instructions and attachments can be edited for any week that is not submitted or verified, even a future one.</summary>
    private static bool PlanEditable(PlacementWeek week) => week.Status is "Draft" or "Revision";

    /// <summary>Objective results, student submissions, task reviews and reports need an open week that is not submitted or verified.</summary>
    private static bool WorkEditable(PlacementWeek week, IReadOnlyList<PlacementWeek> all, ISet<Guid> reported) => PlanEditable(week) && IsUnlocked(week, all, reported);

    private static string LockedMessage(PlacementWeek week, IReadOnlyList<PlacementWeek> all, ISet<Guid> reported) =>
        !PlanEditable(week) ? "This week is submitted or verified, so it is read-only."
        : $"Week {week.WeekNumber} opens when the company submits the report for week {week.WeekNumber - 1}.";

    private async Task<bool> HasIncompleteTasksAsync(Guid weekId, CancellationToken ct)
    {
        var taskIds = await db.WorkTasks.AsNoTracking().Where(t => t.WeekId == weekId && t.RemovedAt == null).Select(t => t.TaskId).ToListAsync(ct);
        foreach (var id in taskIds)
        {
            var latest = await db.TaskSubmissions.AsNoTracking().Where(s => s.TaskId == id).OrderByDescending(s => s.VersionNumber).Select(s => s.Outcome).FirstOrDefaultAsync(ct);
            if (latest != "Completed") return true;
        }
        return false;
    }

    private async Task<Supervisor?> AssignedSupervisorAsync(Guid actorId, Guid placementId, CancellationToken ct)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return null;
        var studentId = await db.Placements.AsNoTracking().Where(p => p.PlacementId == placementId).Select(p => p.StudentId).FirstOrDefaultAsync(ct);
        return await (from sv in db.Supervisors join a in db.AcademicAssignments on sv.SupervisorId equals a.SupervisorId
                      where sv.UserId == actorId && a.StudentId == studentId && a.EndedAt == null select sv).FirstOrDefaultAsync(ct);
    }

    private sealed record WeekContext(PlacementWeek? Week, List<PlacementWeek>? Weeks, HashSet<Guid>? ReportedWeekIds, Outcome<PlacementView>? Denied);

    /// <summary>Loads a week for the company or the student of an active placement, with everything needed to decide whether it is open.</summary>
    private async Task<WeekContext> WeekAsync(Guid actorId, Guid weekId, string role, CancellationToken ct)
    {
        Outcome<PlacementView> Deny(AccountFailure f, string m) => Outcome<PlacementView>.Fail(f, m);
        var actor = await ActorAsync(actorId, ct);
        if (actor is null || actor.Role != role) return new(null, null, null, Deny(AccountFailure.Forbidden, role == "Student" ? "Only the student can do this." : "Only the host company can do this."));
        var week = await db.PlacementWeeks.FirstOrDefaultAsync(w => w.WeekId == weekId, ct);
        var placement = week is null ? null : await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == week.PlacementId, ct);
        if (week is null || placement is null) return new(null, null, null, Deny(AccountFailure.NotFound, "Week not found."));
        var mine = role == "CompanyAdmin" ? actor.OrganizationId == placement.CompanyId
            : await db.Students.AnyAsync(s => s.StudentId == placement.StudentId && s.UserId == actorId, ct);
        if (!mine) return new(null, null, null, Deny(AccountFailure.NotFound, "Week not found."));
        if (placement.Status != "Active") return new(null, null, null, Deny(AccountFailure.Invalid, "This placement is no longer active."));
        var weeks = await db.PlacementWeeks.Where(w => w.PlacementId == placement.PlacementId).OrderBy(w => w.WeekNumber).ToListAsync(ct);
        var weekIds = weeks.Select(w => w.WeekId).ToList();
        var reported = (await db.WeeklyReports.AsNoTracking().Where(r => weekIds.Contains(r.WeekId)).Select(r => r.WeekId).Distinct().ToListAsync(ct)).ToHashSet();
        return new(weeks.First(w => w.WeekId == weekId), weeks, reported, null);
    }

    private static string? ValidatePdf(FileInput f)
    {
        var name = AccountService.Clean(f.FileName);
        if (name.Length is 0 or > 255 || !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return "Attach a PDF file.";
        if (!string.Equals(f.MediaType, "application/pdf", StringComparison.OrdinalIgnoreCase)) return "Attach a PDF file.";
        if (f.ByteSize is <= 0 or > MaxPdfBytes || f.Content is { Length: > MaxPdfBytes })
            return "A PDF must be larger than 0 bytes and at most 1 MB.";
        if (f.Content is null || f.Content.Length != f.ByteSize || !f.Content.AsSpan().StartsWith("%PDF-"u8))
            return "Choose a valid PDF file.";
        return null;
    }

    /// <summary>The name decides the type and the content must match it; the type the browser claims is ignored.</summary>
    private static string? ValidateTaskFile(FileInput f)
    {
        var name = AccountService.Clean(f.FileName);
        if (name.Length is 0 or > 255 || !TaskFileTypes.TryGetValue(Path.GetExtension(name), out var type))
            return "Attach a PDF, Word, Excel, PowerPoint, PNG, JPG, TXT, CSV or ZIP file.";
        if (f.ByteSize is <= 0 or > MaxPdfBytes || f.Content is { Length: > MaxPdfBytes })
            return "Each file must be larger than 0 bytes and at most 1 MB.";
        if (f.Content is null || f.Content.Length != f.ByteSize || !f.Content.AsSpan().StartsWith(type.Signature)
            || (type.Signature.Length == 0 && f.Content.Contains((byte)0)))
            return $"The content of {name} does not match its file type.";
        return null;
    }

    private static FileAsset StoreFile(Guid actorId, FileInput file, Guid? taskId, Guid? submissionId)
    {
        var id = Guid.NewGuid();
        return new FileAsset
        {
            FileId = id, OwnerId = actorId, Purpose = taskId.HasValue ? "TaskAttachment" : "Submission",
            TaskId = taskId, SubmissionId = submissionId, FileName = AccountService.Clean(file.FileName),
            MediaType = TaskFileTypes[Path.GetExtension(AccountService.Clean(file.FileName))].MediaType, ByteSize = file.ByteSize, Content = file.Content,
            StorageState = "Available", StorageProvider = "SqlServer", StorageKey = id.ToString("D"),
            Sha256 = SHA256.HashData(file.Content!)
        };
    }

    private async Task<Outcome<PlacementView>> SaveThenAsync(Guid actorId, Guid placementId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<PlacementView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, placementId, ct);
    }

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private static TimeZoneInfo AmmanZone()
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("Amman", TimeSpan.FromHours(3), "Amman", "Amman");
    }

    private static History Entry(Guid actorId, string type, Guid entityId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = type, EntityId = entityId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };
}
