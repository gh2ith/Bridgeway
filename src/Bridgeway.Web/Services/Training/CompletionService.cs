using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Training;

/// <summary>
/// Completion: the company's final evaluation, the supervisor's separate academic assessment, and the college
/// administrator's explicit confirmation, which issues the certificate. Completion needs every agreed week verified, the
/// required hours, every active task completed, both evaluations and every academic outcome met. The supervisor can read the
/// company evaluation but cannot change it, and the assessment never alters company ratings or weekly reports. The
/// certificate is a snapshot kept on the placement, so later edits to names or colleges never change it.
/// The review moves company → supervisor → college. Each sent version is final; the supervisor can send the company
/// evaluation back to the company, and the college can send the academic assessment back to the supervisor, each with a
/// reason. The receiver then sends a new version (the supervisor may instead send it on back to the company).
/// </summary>
public sealed class CompletionService(BridgewayDbContext db)
{
    private const string NotAllowed = "You do not have access to this.";
    private static readonly string[] Outcomes = ["Meets requirements", "Needs follow-up"];
    private static bool AllMet(Evaluation assessment) => assessment is { LearningOutcome: "Meets requirements", EngagementOutcome: "Meets requirements", EvidenceOutcome: "Meets requirements" };

    public async Task<Outcome<CompletionView>> SubmitCompanyEvaluationAsync(Guid actorId, Guid placementId, CompanyEvaluationRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is not { Role: "CompanyAdmin" } || placement is null || actor.OrganizationId != placement.CompanyId) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Only an active placement can be evaluated.");
        var s = request.Scores;
        int[] scores = [s.Performance, s.Responsibility, s.Accuracy, s.Attendance, s.Teamwork, s.Adaptability, s.Learning, s.Curriculum];
        if (scores.Any(v => v is < 1 or > 5)) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Rate all eight criteria from 1 to 5.");
        var comments = AccountService.CleanOrNull(request.Comments);
        if (comments is { Length: > 3000 }) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Comments must be 3000 characters or fewer.");
        var facts = await FactsAsync(placement, ct);
        if (!facts.AllWeeksVerified || !facts.AllTasksCompleted) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Every agreed report must be verified and every task completed before the final evaluation.");
        if (facts.Stage != "Company") return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "The final evaluation has been submitted. It can change only when the academic supervisor sends it back to you.");
        var (signature, signatureError) = SignatureImage.Parse(request.Signature);
        if (signature is null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, signatureError!);

        var version = (await db.Evaluations.Where(e => e.PlacementId == placementId && e.Kind == "Company").MaxAsync(e => (int?)e.VersionNumber, ct) ?? 0) + 1;
        var evaluation = new Evaluation
        {
            EvaluationId = Guid.NewGuid(), PlacementId = placementId, Kind = "Company", VersionNumber = version, Comments = comments, SubmittedBy = actorId,
            PerformanceScore = (byte)s.Performance, ResponsibilityScore = (byte)s.Responsibility, AccuracyScore = (byte)s.Accuracy, AttendanceScore = (byte)s.Attendance,
            TeamworkScore = (byte)s.Teamwork, AdaptabilityScore = (byte)s.Adaptability, LearningScore = (byte)s.Learning, CurriculumScore = (byte)s.Curriculum
        };
        await SignAsync(evaluation, actor, signature, ct);
        db.Evaluations.Add(evaluation);
        db.Histories.Add(Entry(actorId, evaluation.EvaluationId, "Company evaluation submitted", null, new { placementId, version }));
        await db.NotifySupervisor(placement.StudentId, "tab-endorsement", "Company evaluation ready", placement.RoleTitle, ct);
        await ResolveOpenReturnAsync(placementId, "Company", ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(actorId, placementId, ct);
    }

    /// <summary>The assigned supervisor adds the academic assessment to the latest company evaluation and forwards it to the college.</summary>
    public async Task<Outcome<CompletionView>> SubmitAcademicAssessmentAsync(Guid actorId, Guid placementId, AcademicAssessmentRequest request, CancellationToken ct = default)
    {
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        var supervisor = placement is null ? null : await AssignedSupervisorAsync(actorId, placement.StudentId, ct);
        if (placement is null || supervisor is null) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "This placement can no longer be assessed.");
        if (!Outcomes.Contains(request.Learning) || !Outcomes.Contains(request.Engagement) || !Outcomes.Contains(request.Evidence)) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Choose an outcome for all three academic criteria.");
        var notes = AccountService.Clean(request.Notes);
        if (notes.Length is 0 or > 3000) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Add assessment notes of up to 3000 characters.");
        var latest = await db.Evaluations.AsNoTracking().Where(e => e.PlacementId == placementId && e.Kind == "Company").OrderByDescending(e => e.VersionNumber).FirstOrDefaultAsync(ct);
        if (latest is null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "The company evaluation must be submitted first.");
        // A forwarded assessment is final: a new one is accepted only for a newer company evaluation or after the college sends it back.
        var stage = (await FactsAsync(placement, ct)).Stage;
        if (stage == "Company") return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "The company evaluation was sent back to the company. Wait for its revised evaluation.");
        if (stage != "Supervisor") return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "The academic assessment has already been forwarded to the college and can no longer be changed.");
        var (signature, signatureError) = SignatureImage.Parse(request.Signature);
        if (signature is null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, signatureError!);

        var version = (await db.Evaluations.Where(e => e.PlacementId == placementId && e.Kind == "Academic").MaxAsync(e => (int?)e.VersionNumber, ct) ?? 0) + 1;
        var assessment = new Evaluation
        {
            EvaluationId = Guid.NewGuid(), PlacementId = placementId, Kind = "Academic", VersionNumber = version, Comments = notes, SubmittedBy = actorId, SupervisorId = supervisor.SupervisorId,
            LearningOutcome = request.Learning, EngagementOutcome = request.Engagement, EvidenceOutcome = request.Evidence, CompanyEvaluationId = latest.EvaluationId, LinkedKind = "Company"
        };
        await SignAsync(assessment, (await ActorAsync(actorId, ct))!, signature, ct);
        db.Evaluations.Add(assessment);
        db.Histories.Add(Entry(actorId, assessment.EvaluationId, "Academic assessment forwarded", null, new { placementId, version, evaluationId = latest.EvaluationId }));
        await db.NotifyAdmins("CollegeAdmin", placement.CollegeId, "tab-completion", "Completion awaiting review", placement.RoleTitle, ct);
        await ResolveOpenReturnAsync(placementId, "Supervisor", ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(actorId, placementId, ct);
    }

    /// <summary>The assigned supervisor sends the company evaluation back to the company with a reason, instead of forwarding it.</summary>
    public async Task<Outcome<CompletionView>> ReturnToCompanyAsync(Guid actorId, Guid placementId, ReturnCompletionRequest request, CancellationToken ct = default)
    {
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (placement is null || await AssignedSupervisorAsync(actorId, placement.StudentId, ct) is null) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "This placement can no longer be reviewed.");
        if ((await FactsAsync(placement, ct)).Stage != "Supervisor") return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Only a company evaluation waiting for your review can be sent back.");
        return await SendBackAsync(actorId, placementId, "Supervisor", "Company", request.Reason, ct);
    }

    /// <summary>The college administrator sends the academic assessment back to the supervisor with a reason, instead of confirming completion.</summary>
    public async Task<Outcome<CompletionView>> ReturnToSupervisorAsync(Guid actorId, Guid placementId, ReturnCompletionRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is not { Role: "CollegeAdmin" } || placement is null || actor.OrganizationId != placement.CollegeId) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "This placement can no longer be reviewed.");
        if ((await FactsAsync(placement, ct)).Stage != "College") return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Only an academic assessment waiting for the college can be sent back.");
        return await SendBackAsync(actorId, placementId, "College", "Supervisor", request.Reason, ct);
    }

    private async Task<Outcome<CompletionView>> SendBackAsync(Guid actorId, Guid placementId, string from, string to, string? reason, CancellationToken ct)
    {
        var text = AccountService.Clean(reason);
        if (text.Length is 0 or > 1000) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Explain what needs to change, in up to 1000 characters.");
        // A supervisor sending a returned assessment on to the company closes the college's return.
        await ResolveOpenReturnAsync(placementId, from, ct);
        var sent = new CompletionReturn { ReturnId = Guid.NewGuid(), PlacementId = placementId, FromRole = from, ToRole = to, Reason = text, ReturnedBy = actorId, ReturnedAt = DateTime.UtcNow };
        db.CompletionReturns.Add(sent);
        db.Histories.Add(Entry(actorId, placementId, to == "Company" ? "Evaluation returned to company" : "Assessment returned to supervisor", text, new { returnId = sent.ReturnId }, "Placement"));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); return Outcome<CompletionView>.Fail(AccountFailure.Conflict, "This review was changed by someone else. Reload and try again."); }
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, placementId, ct);
    }

    /// <summary>Marks the open return addressed to this role as handled. Saved with the caller's other changes.</summary>
    private async Task ResolveOpenReturnAsync(Guid placementId, string toRole, CancellationToken ct)
    {
        var open = await db.CompletionReturns.FirstOrDefaultAsync(r => r.PlacementId == placementId && r.ResolvedAt == null && r.ToRole == toRole, ct);
        if (open is not null) open.ResolvedAt = DateTime.UtcNow;
    }

    /// <summary>The college administrator confirms completion. Everything on the checklist is checked again here, then the certificate is issued.</summary>
    public async Task<Outcome<CompletionView>> ConfirmCompletionAsync(Guid actorId, Guid placementId, ConfirmCompletionRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is not { Role: "CollegeAdmin" } || placement is null || actor.OrganizationId != placement.CollegeId) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        if (!request.Confirmed) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Explicit college confirmation is required.");
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "Only an active placement can be completed.");
        var facts = await FactsAsync(placement, ct);
        if (!facts.Checklist.CanConfirm) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "The completion checklist is not satisfied yet.");
        var (signature, signatureError) = SignatureImage.Parse(request.Signature);
        if (signature is null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, signatureError!);

        var student = await db.Students.AsNoTracking().FirstAsync(s => s.StudentId == placement.StudentId, ct);
        var account = await db.UserAccounts.AsNoTracking().FirstAsync(u => u.UserId == student.UserId, ct);
        var college = await db.Organizations.AsNoTracking().FirstAsync(o => o.OrganizationId == placement.CollegeId, ct);
        var company = await db.Organizations.AsNoTracking().FirstAsync(o => o.OrganizationId == placement.CompanyId, ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, AmmanZone()));
        var now = DateTime.UtcNow;
        // The certificate keeps its own copy of all three signatures, so it never changes after it is issued.
        CertificateSignature Printed(string role, Evaluation e) =>
            new(role, e.SignerName!, e.SignerTitle!, DateTime.SpecifyKind(e.SignedAt!.Value, DateTimeKind.Utc), SignatureImage.DataUrl(e.SignaturePng!));
        CertificateSignature[] signatures =
        [
            Printed("Company", facts.Evaluation!),
            Printed("Supervisor", facts.Assessment!),
            new("College", actor.FullName, Title(actor.JobTitle, "College administrator", college.Name), now, SignatureImage.DataUrl(signature))
        ];
        var certificateId = Guid.NewGuid();
        var serial = "BW-" + certificateId;

        placement.Status = "Completed"; placement.EndDate = today;
        // A request to end the placement early no longer applies once it is completed.
        var openEnd = await db.PlacementEndRequests.FirstOrDefaultAsync(r => r.PlacementId == placementId && r.Status == "Open", ct);
        if (openEnd is not null)
        {
            openEnd.Status = "Cancelled"; openEnd.DecidedBy = actorId; openEnd.DecidedAt = DateTime.UtcNow; openEnd.DecisionNote = "Closed because the placement was completed.";
            db.Histories.Add(Entry(actorId, placementId, "End request closed", openEnd.DecisionNote, new { requestId = openEnd.RequestId }, "Placement"));
        }
        placement.ApprovedAssessmentId = facts.Assessment!.EvaluationId; placement.ApprovedAssessmentKind = "Academic";
        placement.CompletionApprovedBy = actorId; placement.CompletionApprovedAt = DateTime.UtcNow;
        placement.CertificateSerial = serial; placement.CertificateIssuedAt = DateTime.UtcNow;
        placement.CertificateJson = JsonSerializer.Serialize(new
        {
            studentName = account.FullName, studentNumber = student.StudentNumber, collegeName = college.Name, companyName = company.Name, roleTitle = placement.RoleTitle,
            startDate = placement.StartDate, endDate = today, verifiedHours = facts.VerifiedHours, evaluationId = facts.Evaluation!.EvaluationId, assessmentId = facts.Assessment.EvaluationId,
            signatures
        });
        db.Histories.Add(Entry(actorId, placementId, "Completion confirmed", null, new { serial, verifiedHours = facts.VerifiedHours, signed = true }, "Placement"));
        await db.NotifyStudent(placement.StudentId, "tab-progress", "Your certificate is ready", placement.RoleTitle, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<CompletionView>.Fail(AccountFailure.Conflict, "This placement was changed by someone else. Reload and try again."); }
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, placementId, ct);
    }

    /// <summary>Completion status, both evaluations as far as the role may see them, the checklist, and the certificate once issued.</summary>
    public async Task<Outcome<CompletionView>> GetAsync(Guid actorId, Guid placementId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is null || placement is null) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        var studentUser = await db.Students.AsNoTracking().Where(s => s.StudentId == placement.StudentId).Select(s => s.UserId).FirstAsync(ct);
        var isSupervisor = actor.Role == "Supervisor" && await AssignedSupervisorAsync(actorId, placement.StudentId, ct) is not null;
        var allowed = actor.Role switch
        {
            "Student" => studentUser == actorId,
            "CompanyAdmin" => actor.OrganizationId == placement.CompanyId,
            "CollegeAdmin" => actor.OrganizationId == placement.CollegeId,
            _ => isSupervisor
        };
        if (!allowed) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");

        var facts = await FactsAsync(placement, ct);
        // The student sees the outcome of completion, not the evaluations. The company sees only its own evaluation.
        var showCompany = actor.Role is "CompanyAdmin" or "CollegeAdmin" or "Supervisor";
        var showAssessment = actor.Role is "CollegeAdmin" or "Supervisor";
        CertificateView? certificate = null;
        if (placement.CertificateSerial is not null && placement.CertificateJson is not null)
        {
            var c = JsonSerializer.Deserialize<CertificateJson>(placement.CertificateJson, JsonOptions)!;
            certificate = new CertificateView(placement.CertificateSerial, c.StudentName, c.StudentNumber, c.CollegeName, c.CompanyName, c.RoleTitle, c.StartDate, c.EndDate, c.VerifiedHours,
                DateTime.SpecifyKind(placement.CertificateIssuedAt!.Value, DateTimeKind.Utc), c.EvaluationId, c.AssessmentId, c.Signatures ?? []);
        }
        return Outcome<CompletionView>.Ok(new CompletionView(placementId, placement.Status, facts.VerifiedHours, placement.RequiredHours, facts.Checklist,
            showCompany && facts.Evaluation is { } e ? new CompanyEvaluationView(e.EvaluationId, e.VersionNumber, new EvaluationScores(e.PerformanceScore!.Value, e.ResponsibilityScore!.Value, e.AccuracyScore!.Value, e.AttendanceScore!.Value, e.TeamworkScore!.Value, e.AdaptabilityScore!.Value, e.LearningScore!.Value, e.CurriculumScore!.Value), e.Comments, e.SubmittedAt, StatusOf(e)) : null,
            showAssessment && facts.Assessment is { } a ? new AcademicAssessmentView(a.EvaluationId, a.VersionNumber, a.CompanyEvaluationId!.Value, a.LearningOutcome!, a.EngagementOutcome!, a.EvidenceOutcome!, a.Comments!, a.SubmittedAt, StatusOf(a)) : null,
            certificate, await PendingSignatureAsync(actor, placement, facts, ct), facts.Stage, await ReturnsAsync(actor.Role, placementId, ct)));
    }

    /// <summary>Reviews sent back, oldest first. The student sees none; the company sees only those sent to it.</summary>
    private async Task<IReadOnlyList<CompletionReturnView>?> ReturnsAsync(string role, Guid placementId, CancellationToken ct)
    {
        if (role is not ("CompanyAdmin" or "Supervisor" or "CollegeAdmin")) return null;
        return await (from r in db.CompletionReturns.AsNoTracking()
                      join u in db.UserAccounts.AsNoTracking() on r.ReturnedBy equals u.UserId
                      where r.PlacementId == placementId && (role != "CompanyAdmin" || r.ToRole == "Company")
                      orderby r.ReturnedAt
                      select new CompletionReturnView(r.ReturnId, r.FromRole, r.ToRole, r.Reason, u.FullName,
                          DateTime.SpecifyKind(r.ReturnedAt, DateTimeKind.Utc), r.ResolvedAt == null ? null : DateTime.SpecifyKind(r.ResolvedAt.Value, DateTimeKind.Utc))).ToListAsync(ct);
    }

    /// <summary>
    /// Signs the latest company evaluation or academic assessment when it was submitted before signatures were required.
    /// Only the signature is added: scores, outcomes and notes stay as they were, so the assessment still matches the evaluation.
    /// </summary>
    public async Task<Outcome<CompletionView>> SignLatestAsync(Guid actorId, Guid placementId, SignEvaluationRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is null || placement is null || request.Kind is not ("Company" or "Academic")) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        Supervisor? supervisor = null;
        var allowed = request.Kind == "Company"
            ? actor.Role == "CompanyAdmin" && actor.OrganizationId == placement.CompanyId
            : (supervisor = await AssignedSupervisorAsync(actorId, placement.StudentId, ct)) is not null;
        if (!allowed) return Outcome<CompletionView>.Fail(AccountFailure.NotFound, "Placement not found.");
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "This placement can no longer be signed.");
        var latest = await db.Evaluations.Where(e => e.PlacementId == placementId && e.Kind == request.Kind).OrderByDescending(e => e.VersionNumber).FirstOrDefaultAsync(ct);
        if (latest is null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "There is nothing to sign yet.");
        if (latest.SignaturePng is not null) return await GetAsync(actorId, placementId, ct);
        // An assessment written by an earlier supervisor is signed by sending a new assessment, not by the new supervisor's signature.
        if (supervisor is not null && latest.SupervisorId != supervisor.SupervisorId)
            return Outcome<CompletionView>.Fail(AccountFailure.Invalid, "This assessment was written by another supervisor. Send a new assessment to sign it.");
        var (signature, signatureError) = SignatureImage.Parse(request.Signature);
        if (signature is null) return Outcome<CompletionView>.Fail(AccountFailure.Invalid, signatureError!);
        await SignAsync(latest, actor, signature, ct);
        db.Histories.Add(Entry(actorId, latest.EvaluationId, request.Kind == "Company" ? "Company evaluation signed" : "Academic assessment signed", null, new { placementId, version = latest.VersionNumber }));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, placementId, ct);
    }

    // ---- helpers ----

    /// <summary>Records the signature with the signer's own name and title, read from their account and organization.</summary>
    private async Task SignAsync(Evaluation evaluation, UserAccount signer, byte[] png, CancellationToken ct)
    {
        string title;
        if (evaluation.Kind == "Company")
        {
            var company = await db.Organizations.AsNoTracking().Where(o => o.OrganizationId == signer.OrganizationId).Select(o => o.Name).FirstAsync(ct);
            title = Title(signer.JobTitle, "Company representative", company);
        }
        else
        {
            var college = await db.Organizations.AsNoTracking().Where(o => o.OrganizationId == signer.OrganizationId).Select(o => o.Name).FirstOrDefaultAsync(ct);
            title = Title(null, "Academic supervisor", college);
        }
        evaluation.SignerName = signer.FullName;
        evaluation.SignerTitle = title;
        evaluation.SignaturePng = png;
        evaluation.SignedAt = DateTime.UtcNow;
    }

    private static string Title(string? jobTitle, string fallback, string? organization)
    {
        var role = string.IsNullOrWhiteSpace(jobTitle) ? fallback : jobTitle.Trim();
        return string.IsNullOrWhiteSpace(organization) ? role : $"{role}, {organization}";
    }

    private static SignatureStatus? StatusOf(Evaluation e) =>
        e.SignaturePng is null ? null : new SignatureStatus(e.SignerName!, e.SignerTitle!, DateTime.SpecifyKind(e.SignedAt!.Value, DateTimeKind.Utc));

    /// <summary>The viewer's own signature that the checklist still waits for, so their screen can offer to sign.</summary>
    private async Task<string?> PendingSignatureAsync(UserAccount actor, Placement placement, Facts facts, CancellationToken ct)
    {
        if (placement.Status != "Active" || placement.CertificateSerial is not null) return null;
        if (actor.Role == "CompanyAdmin" && actor.OrganizationId == placement.CompanyId && facts.Evaluation is { SignaturePng: null }) return "Company";
        if (actor.Role == "Supervisor" && facts.Assessment is { SignaturePng: null } assessment
            && await AssignedSupervisorAsync(actor.UserId, placement.StudentId, ct) is { } supervisor && supervisor.SupervisorId == assessment.SupervisorId)
            return "Academic";
        return null;
    }

    // Signatures is missing from certificates issued before signatures were added.
    private sealed record CertificateJson(string StudentName, string StudentNumber, string CollegeName, string CompanyName, string RoleTitle, DateOnly StartDate, DateOnly EndDate, int VerifiedHours, Guid EvaluationId, Guid AssessmentId, CertificateSignature[]? Signatures);
    private sealed record Facts(Evaluation? Evaluation, Evaluation? Assessment, int VerifiedHours, bool AllWeeksVerified, bool AllTasksCompleted, CompletionChecklist Checklist, string Stage);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private async Task<Facts> FactsAsync(Placement placement, CancellationToken ct)
    {
        var weeks = await db.PlacementWeeks.AsNoTracking().Where(w => w.PlacementId == placement.PlacementId).ToListAsync(ct);
        var verifiedHours = weeks.Sum(w => w.VerifiedHours ?? 0);
        var allVerified = weeks.Count > 0 && weeks.All(w => w.Status == "Verified" && w.VerifiedHours == w.AllocatedHours);
        var weekIds = weeks.Select(w => w.WeekId).ToList();
        var tasks = await db.WorkTasks.AsNoTracking().Where(t => weekIds.Contains(t.WeekId) && t.RemovedAt == null).Select(t => t.TaskId).ToListAsync(ct);
        var tasksDone = true;
        foreach (var id in tasks)
        {
            var latest = await db.TaskSubmissions.AsNoTracking().Where(s => s.TaskId == id).OrderByDescending(s => s.VersionNumber).Select(s => s.Outcome).FirstOrDefaultAsync(ct);
            if (latest != "Completed") { tasksDone = false; break; }
        }
        var evaluation = await db.Evaluations.AsNoTracking().Where(e => e.PlacementId == placement.PlacementId && e.Kind == "Company").OrderByDescending(e => e.VersionNumber).FirstOrDefaultAsync(ct);
        var assessment = await db.Evaluations.AsNoTracking().Where(e => e.PlacementId == placement.PlacementId && e.Kind == "Academic").OrderByDescending(e => e.VersionNumber).FirstOrDefaultAsync(ct);
        var matches = evaluation is not null && assessment?.CompanyEvaluationId == evaluation.EvaluationId;
        var allMet = assessment is not null && AllMet(assessment);
        var hoursMet = verifiedHours >= placement.RequiredHours;
        var companySigned = evaluation?.SignaturePng is not null;
        var academicSigned = assessment?.SignaturePng is not null;
        // Who holds the review now. An open return keeps it with the side it was sent back to.
        var open = await db.CompletionReturns.AsNoTracking().Where(r => r.PlacementId == placement.PlacementId && r.ResolvedAt == null).Select(r => r.ToRole).FirstOrDefaultAsync(ct);
        var stage = placement.Status != "Active" || placement.CertificateSerial is not null ? "Completed"
            : !allVerified || !tasksDone ? "Training"
            : evaluation is null || open == "Company" ? "Company"
            : !matches || open == "Supervisor" ? "Supervisor"
            : "College";
        var checklist = new CompletionChecklist(allVerified, hoursMet, tasksDone, evaluation is not null, assessment is not null, matches, allMet,
            stage == "College" && hoursMet && allMet && companySigned && academicSigned, companySigned, academicSigned);
        return new Facts(evaluation, assessment, verifiedHours, allVerified, tasksDone, checklist, stage);
    }

    private async Task<Supervisor?> AssignedSupervisorAsync(Guid actorId, Guid studentId, CancellationToken ct)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return null;
        return await (from sv in db.Supervisors join a in db.AcademicAssignments on sv.SupervisorId equals a.SupervisorId
                      where sv.UserId == actorId && a.StudentId == studentId && a.EndedAt == null select sv).FirstOrDefaultAsync(ct);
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

    private static History Entry(Guid actorId, Guid entityId, string action, string? reason, object details, string type = "Evaluation") => new()
    {
        ActorId = actorId, EntityType = type, EntityId = entityId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };
}
