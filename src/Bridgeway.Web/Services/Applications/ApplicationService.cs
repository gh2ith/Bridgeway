using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Bridgeway.Web.Services.Listings;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Applications;

/// <summary>
/// Applications for internships. Applying creates a pending application and nothing more: it is not acceptance and it
/// does not create a placement. Only the host company decides, and only on applications to its own listings. When a
/// company accepts a student, that student's other pending applications close in the same transaction. Academic
/// supervisors and colleges have no part in the hiring decision. Every method takes the acting account's id, which
/// must come from the signed-in session.
/// </summary>
public sealed class ApplicationService(BridgewayDbContext db, ListingService listings)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This application was changed by someone else. Reload and try again.";

    // ---- student ----

    public async Task<Outcome<ApplicationView>> ApplyAsync(Guid actorId, ApplyRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "Student", OrganizationId: { } collegeId }) return Outcome<ApplicationView>.Fail(AccountFailure.Forbidden, "Only a student can apply for an internship.");
        var student = await db.Students.FirstAsync(s => s.UserId == actorId, ct);

        // Only what is open to this student's college can be applied to.
        var offered = await listings.ListForCollegeAsync(actorId, collegeId, ct);
        var listing = offered.Value?.FirstOrDefault(l => l.ListingId == request.ListingId);
        if (listing is null) return Outcome<ApplicationView>.Fail(AccountFailure.NotFound, "This internship is not open for applications.");

        var college = await db.Organizations.AsNoTracking().FirstAsync(o => o.OrganizationId == collegeId, ct);
        var eligibility = Eligibility(college, listing);
        if (eligibility is not null) return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, eligibility);

        var answers = request.Answers ?? [];
        if (answers.Count != listing.Questions.Count || answers.Any(a => string.IsNullOrWhiteSpace(a)))
            return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, listing.Questions.Count == 0 ? "This internship has no application questions." : "Answer every question to apply.");
        if (answers.Any(a => a.Trim().Length > 1000)) return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, "Each answer must be 1000 characters or fewer.");

        if (await db.Applications.AnyAsync(a => a.StudentId == student.StudentId && a.ListingId == listing.ListingId && a.Status != "Withdrawn", ct))
            return Outcome<ApplicationView>.Fail(AccountFailure.Duplicate, "You have already applied to this internship.");

        var account = await db.UserAccounts.AsNoTracking().FirstAsync(u => u.UserId == actorId, ct);
        var application = new Application
        {
            ApplicationId = Guid.NewGuid(), StudentId = student.StudentId, CollegeId = collegeId, CompanyId = listing.CompanyId, ListingId = listing.ListingId,
            ListingRevision = listing.ContentRevision, ListingTitle = listing.Title,
            RequiredHours = college.RequiredHours!.Value, MinimumWeeks = college.MinimumWeeks!.Value, MaximumWeeklyHours = college.MaximumWeeklyHours,
            CvFileId = student.CvFileId,
            ProfileName = student.DisplayName ?? account.FullName, ProfilePhone = student.ProfilePhone ?? account.Phone, ProfileBio = student.Bio,
            Status = "Pending",
            AnswersJson = JsonSerializer.Serialize(listing.Questions.Select((q, i) => new { question = q, answer = answers[i].Trim() })),
            SkillsJson = student.SkillsJson,
            ScheduleJson = JsonSerializer.Serialize(listing.Schedule.Select(w => new { weekNumber = w.WeekNumber, title = w.Title, allocatedHours = w.AllocatedHours }))
        };
        db.Applications.Add(application);
        db.Histories.Add(Entry(actorId, application.ApplicationId, "Submitted", null, new { listingId = listing.ListingId, revision = listing.ContentRevision }));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            db.ChangeTracker.Clear();
            return Outcome<ApplicationView>.Fail(AccountFailure.Duplicate, "You have already applied to this internship.");
        }
        return Outcome<ApplicationView>.Ok((await ViewsAsync(db.Applications.Where(a => a.ApplicationId == application.ApplicationId), ct)).Single());
    }

    /// <summary>The program a college requires against the schedule a company published: total hours, minimum weeks and any weekly limit.</summary>
    internal static string? Eligibility(Organization college, ListingView listing)
    {
        if (listing.Schedule.Count < college.MinimumWeeks) return $"This internship has {listing.Schedule.Count} {(listing.Schedule.Count == 1 ? "week" : "weeks")}, but your college requires at least {college.MinimumWeeks}.";
        if (listing.TotalHours < college.RequiredHours) return $"This internship offers {listing.TotalHours} hours, but your college requires {college.RequiredHours}.";
        if (college.MaximumWeeklyHours is { } limit && listing.Schedule.FirstOrDefault(w => w.AllocatedHours > limit) is { } over)
            return $"Week {over.WeekNumber} has {over.AllocatedHours} hours, but your college allows at most {limit} hours a week.";
        return null;
    }

    public async Task<Outcome<bool>> WithdrawAsync(Guid actorId, Guid applicationId, CancellationToken ct = default)
    {
        var application = await (from a in db.Applications join s in db.Students on a.StudentId equals s.StudentId
                                 where a.ApplicationId == applicationId && s.UserId == actorId select a).FirstOrDefaultAsync(ct);
        if (application is null || await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<bool>.Fail(AccountFailure.NotFound, "Application not found.");
        if (application.Status != "Pending") return Outcome<bool>.Fail(AccountFailure.Invalid, "Only a pending application can be withdrawn.");
        application.Status = "Withdrawn"; application.ClosedAt = DateTime.UtcNow; application.ClosedReason = "Withdrawn by the student";
        db.Histories.Add(Entry(actorId, applicationId, "Withdrawn", null, new { }));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<bool>.Fail(AccountFailure.Conflict, Changed); }
        return Outcome<bool>.Ok(true);
    }

    public async Task<Outcome<IReadOnlyList<ApplicationView>>> ListForStudentAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<IReadOnlyList<ApplicationView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var query = from a in db.Applications join s in db.Students on a.StudentId equals s.StudentId where s.UserId == actorId select a;
        return Outcome<IReadOnlyList<ApplicationView>>.Ok(await ViewsAsync(query, ct));
    }

    // ---- company ----

    public async Task<Outcome<IReadOnlyList<ApplicationView>>> ListForCompanyAsync(Guid actorId, string? status, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<IReadOnlyList<ApplicationView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var query = db.Applications.Where(a => a.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(a => a.Status == status);
        return Outcome<IReadOnlyList<ApplicationView>>.Ok(await ViewsAsync(query, ct));
    }

    /// <summary>Accepted applications of the college's own students, so it can activate training. Read-only; not a hiring decision.</summary>
    public async Task<Outcome<IReadOnlyList<ApplicationView>>> ListForCollegeAsync(Guid actorId, string? status, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CollegeAdmin", OrganizationId: { } collegeId }) return Outcome<IReadOnlyList<ApplicationView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var query = db.Applications.Where(a => a.CollegeId == collegeId);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(a => a.Status == status);
        return Outcome<IReadOnlyList<ApplicationView>>.Ok(await ViewsAsync(query, ct));
    }

    /// <summary>
    /// The host company accepts or rejects a pending application to one of its own listings. Accepting also closes the
    /// student's other pending applications. This is the only hiring decision: it does not start training. A college
    /// activates the placement afterwards, and that is not a second hiring decision.
    /// </summary>
    public async Task<Outcome<ApplicationView>> DecideAsync(Guid actorId, Guid applicationId, DecideRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<ApplicationView>.Fail(AccountFailure.Forbidden, "Only the host company can decide on an application.");
        if (request.Decision is not ("Accepted" or "Rejected")) return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, "Decision must be Accepted or Rejected.");
        var reason = AccountService.CleanOrNull(request.Reason);
        if (reason is { Length: > 1000 }) return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, "The reason must be 1000 characters or fewer.");

        var application = await db.Applications.FirstOrDefaultAsync(a => a.ApplicationId == applicationId && a.CompanyId == companyId, ct);
        if (application is null) return Outcome<ApplicationView>.Fail(AccountFailure.NotFound, "Application not found.");
        if (application.Status != "Pending") return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, $"This application is already {application.Status.ToLowerInvariant()}.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            application.DecidedBy = actorId;
            if (request.Decision == "Rejected")
            {
                application.Status = "Rejected"; application.ClosedAt = DateTime.UtcNow; application.ClosedReason = reason ?? "Rejected by the company";
                db.Histories.Add(Entry(actorId, applicationId, "Rejected", reason, new { }));
            }
            else
            {
                // A student can hold one offer, and cannot accept while already in training.
                if (await db.Placements.AnyAsync(p => p.StudentId == application.StudentId && p.Status == "Active", ct))
                    return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, "This student already has an active placement.");
                if (await db.Applications.AnyAsync(a => a.StudentId == application.StudentId && a.Status == "Accepted" && a.ApplicationId != applicationId, ct))
                    return Outcome<ApplicationView>.Fail(AccountFailure.Invalid, "This student has already accepted another internship.");

                application.Status = "Accepted"; application.CompanyAcceptedAt = DateTime.UtcNow;
                db.Histories.Add(Entry(actorId, applicationId, "Accepted", null, new { }));
                var others = await db.Applications.Where(a => a.StudentId == application.StudentId && a.Status == "Pending" && a.ApplicationId != applicationId).ToListAsync(ct);
                foreach (var other in others)
                {
                    other.Status = "Closed"; other.ClosedAt = DateTime.UtcNow; other.ClosedReason = "The student accepted another internship";
                    db.Histories.Add(Entry(actorId, other.ApplicationId, "Closed", "The student accepted another internship", new { acceptedApplicationId = applicationId }));
                }
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<ApplicationView>.Fail(AccountFailure.Conflict, Changed); }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            // Two decisions for the same student at once: the unique index allows only one accepted offer.
            db.ChangeTracker.Clear();
            return Outcome<ApplicationView>.Fail(AccountFailure.Conflict, "This student has already accepted another internship.");
        }
        return Outcome<ApplicationView>.Ok((await ViewsAsync(db.Applications.Where(a => a.ApplicationId == applicationId), ct)).Single());
    }

    // ---- shared ----

    public async Task<Outcome<ApplicationView>> GetAsync(Guid actorId, Guid applicationId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var application = await db.Applications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == applicationId, ct);
        if (actor is null || application is null) return Outcome<ApplicationView>.Fail(AccountFailure.NotFound, "Application not found.");
        var allowed = actor.Role switch
        {
            "Student" => await db.Students.AnyAsync(s => s.StudentId == application.StudentId && s.UserId == actorId, ct),
            "CompanyAdmin" => actor.OrganizationId == application.CompanyId,
            _ => false
        };
        return allowed ? Outcome<ApplicationView>.Ok((await ViewsAsync(db.Applications.Where(a => a.ApplicationId == applicationId), ct)).Single())
                       : Outcome<ApplicationView>.Fail(AccountFailure.NotFound, "Application not found.");
    }

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private async Task<IReadOnlyList<ApplicationView>> ViewsAsync(IQueryable<Application> query, CancellationToken ct)
    {
        var rows = await (from a in query.AsNoTracking()
                          join company in db.Organizations on a.CompanyId equals company.OrganizationId
                          join college in db.Organizations on a.CollegeId equals college.OrganizationId
                          orderby a.SubmittedAt descending
                          select new { a, CompanyName = company.Name, CollegeName = college.Name }).ToListAsync(ct);
        return rows.Select(x =>
        {
            var a = x.a;
            var schedule = JsonSerializer.Deserialize<List<ScheduleWeek>>(a.ScheduleJson, JsonOptions) ?? [];
            return new ApplicationView(a.ApplicationId, a.ListingId, a.ListingTitle, a.CompanyId, x.CompanyName, a.StudentId, a.ProfileName, a.CollegeId, x.CollegeName, a.Status,
                a.SubmittedAt, a.CompanyAcceptedAt, a.ClosedAt, a.ClosedReason, a.RequiredHours, a.MinimumWeeks, a.MaximumWeeklyHours, schedule, schedule.Sum(w => w.AllocatedHours),
                JsonSerializer.Deserialize<List<AnswerView>>(a.AnswersJson, JsonOptions) ?? [], JsonSerializer.Deserialize<List<string>>(a.SkillsJson) ?? [], a.ProfileBio, Convert.ToBase64String(a.RowVersion));
        }).ToList();
    }

    private static History Entry(Guid actorId, Guid applicationId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = "Application", EntityId = applicationId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };
}
