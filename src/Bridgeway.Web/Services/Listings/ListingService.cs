using System.Text.Json;
using Bridgeway.Web.Services.Learning;
using Bridgeway.Web.Services.Applications;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Listings;

/// <summary>
/// Internship opportunities: a company writes and edits them, Platform Admin decides whether they are published,
/// a college can pause one for its own students, and students discover what is open to them. Every method takes the
/// acting account's id, which must come from the signed-in session. Publication is separate from hiring: accepting
/// applicants is a different decision made later by the company.
/// </summary>
public sealed class ListingService(BridgewayDbContext db)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This listing was changed by someone else. Reload and try again.";

    public static readonly string[] WorkplaceModes = ["On-site", "Hybrid", "Remote"];

    // ---- company ----

    public async Task<Outcome<ListingView>> CreateAsync(Guid actorId, ListingContent content, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<ListingView>.Fail(AccountFailure.Forbidden, "Only a company administrator can publish an internship.");
        var problem = Validate(content);
        if (problem is not null) return Outcome<ListingView>.Fail(AccountFailure.Invalid, problem);
        var (colleges, collegeProblem) = await TargetsAsync(companyId, content.CollegeIds, [], ct);
        if (colleges is null) return Outcome<ListingView>.Fail(AccountFailure.Invalid, collegeProblem!);

        var listing = new Listing { ListingId = Guid.NewGuid(), CompanyId = companyId, CreatedBy = actorId, Status = "Pending review" };
        Apply(listing, content);
        db.Listings.Add(listing);
        db.ListingColleges.AddRange(colleges.Select(id => new ListingCollege { ListingId = listing.ListingId, CollegeId = id, AddedBy = actorId }));
        db.Histories.Add(Entry(actorId, listing.ListingId, "Created", null, new { revision = listing.ContentRevision, colleges }));
        await db.NotifyAdmins("PlatformAdmin", null, "platform-publications", "Listing awaiting review", listing.Title, ct);
        await db.SaveChangesAsync(ct);
        return Outcome<ListingView>.Ok(await ViewAsync(listing.ListingId, null, ct, colleges: true));
    }

    /// <summary>Edits an opportunity. A change to its content creates a new revision and returns it to review; applications already submitted keep their own copy.</summary>
    public async Task<Outcome<ListingView>> UpdateAsync(Guid actorId, Guid listingId, UpdateListingRequest request, CancellationToken ct = default)
    {
        var (listing, denied) = await OwnListingAsync(actorId, listingId, ct);
        if (listing is null) return Outcome<ListingView>.Fail(denied!.Value.Failure, denied.Value.Message);
        var problem = Validate(request.Content);
        if (problem is not null) return Outcome<ListingView>.Fail(AccountFailure.Invalid, problem);
        if (!TryOriginal(request.RowVersion, out var original)) return Outcome<ListingView>.Fail(AccountFailure.Invalid, Changed);
        var current = await db.ListingColleges.Where(t => t.ListingId == listingId).ToListAsync(ct);
        var (colleges, collegeProblem) = await TargetsAsync(listing.CompanyId, request.Content.CollegeIds, current.Select(t => t.CollegeId).ToList(), ct);
        if (colleges is null) return Outcome<ListingView>.Fail(AccountFailure.Invalid, collegeProblem!);

        db.Entry(listing).Property(l => l.RowVersion).OriginalValue = original;
        var before = listing.Status;
        Apply(listing, request.Content);
        var removed = current.Where(t => !colleges.Contains(t.CollegeId)).ToList();
        var added = colleges.Where(id => current.All(t => t.CollegeId != id)).ToList();
        db.ListingColleges.RemoveRange(removed);
        db.ListingColleges.AddRange(added.Select(id => new ListingCollege { ListingId = listingId, CollegeId = id, AddedBy = actorId }));
        listing.ContentRevision += 1;
        listing.Status = "Pending review";
        listing.DecidedBy = null; listing.DecidedAt = null; listing.DecisionReason = null;
        listing.UpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, listingId, "Edited", null, new { revision = listing.ContentRevision, previousStatus = before, collegesAdded = added, collegesRemoved = removed.Select(t => t.CollegeId) }));
        await db.NotifyAdmins("PlatformAdmin", null, "platform-publications", "Listing awaiting review", listing.Title, ct);
        return await SaveAsync(listing.ListingId, null, ct);
    }

    /// <summary>Removes an opportunity from view. Existing applications and training are left as they are.</summary>
    public async Task<Outcome<bool>> DeleteAsync(Guid actorId, Guid listingId, CancellationToken ct = default)
    {
        var (listing, denied) = await OwnListingAsync(actorId, listingId, ct);
        if (listing is null) return Outcome<bool>.Fail(denied!.Value.Failure, denied.Value.Message);
        listing.DeletedFromStatus = listing.Status;
        listing.Status = "Deleted";
        listing.DeletedAt = DateTime.UtcNow;
        listing.UpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, listingId, "Deleted", null, new { from = listing.DeletedFromStatus }));
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    public async Task<Outcome<IReadOnlyList<ListingView>>> ListForCompanyAsync(Guid actorId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<IReadOnlyList<ListingView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        return Outcome<IReadOnlyList<ListingView>>.Ok(await ViewsAsync(db.Listings.Where(l => l.CompanyId == companyId && l.Status != "Deleted"), null, ct, colleges: true));
    }

    // ---- Platform Admin ----

    public async Task<Outcome<IReadOnlyList<ListingView>>> ListForModerationAsync(Guid actorId, string? status, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "PlatformAdmin" }) return Outcome<IReadOnlyList<ListingView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var query = db.Listings.Where(l => l.Status != "Deleted");
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(l => l.Status == status);
        return Outcome<IReadOnlyList<ListingView>>.Ok(await ViewsAsync(query, null, ct, colleges: true));
    }

    /// <summary>
    /// Platform Admin publishes, rejects or pauses an opportunity. A rejection or pause needs a reason.
    /// A new listing or an edited one is Pending review; a published one can be paused and a paused one published again.
    /// </summary>
    public async Task<Outcome<ListingView>> ModerateAsync(Guid actorId, Guid listingId, ModerationBody body, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "PlatformAdmin" }) return Outcome<ListingView>.Fail(AccountFailure.Forbidden, "Only Platform Admin can decide on publication.");
        if (body.Decision is not ("Published" or "Rejected" or "Paused")) return Outcome<ListingView>.Fail(AccountFailure.Invalid, "Decision must be Published, Rejected or Paused.");
        var reason = AccountService.CleanOrNull(body.Reason);
        if (body.Decision != "Published" && (reason is null || reason.Length > 2000)) return Outcome<ListingView>.Fail(AccountFailure.Invalid, "Give a reason of up to 2000 characters.");
        var listing = await db.Listings.FirstOrDefaultAsync(l => l.ListingId == listingId, ct);
        if (listing is null || listing.Status == "Deleted") return Outcome<ListingView>.Fail(AccountFailure.NotFound, "Listing not found.");

        var allowed = (listing.Status, body.Decision) switch
        {
            ("Pending review", "Published" or "Rejected") => true,
            ("Published", "Paused") => true,
            ("Paused", "Published") => true,
            _ => false
        };
        if (!allowed) return Outcome<ListingView>.Fail(AccountFailure.Invalid, $"A listing that is {listing.Status} cannot be set to {body.Decision}.");

        var newlyPublished = listing.Status == "Pending review" && body.Decision == "Published";
        listing.Status = body.Decision;
        listing.DecidedBy = actorId; listing.DecidedAt = DateTime.UtcNow; listing.DecisionReason = body.Decision == "Published" ? null : reason;
        listing.UpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, listingId, body.Decision, reason, new { revision = listing.ContentRevision }));
        await db.NotifyAdmins("CompanyAdmin", listing.CompanyId, "tab-posts", $"Listing {listing.Status.ToLowerInvariant()}", listing.Title, ct);
        if (!newlyPublished) return await SaveAsync(listingId, null, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var saved = await SaveAsync(listingId, null, ct);
        if (!saved.Succeeded) return saved;
        var buyers = StudentPlus.Active(db).Select(o => o.BuyerId);
        var recipients = await (from s in db.Students
                                join c in db.Organizations on s.CollegeId equals c.OrganizationId
                                join target in db.ListingColleges on s.CollegeId equals target.CollegeId
                                where target.ListingId == listingId && buyers.Contains(s.UserId)
                                select new { s.UserId, s.StudentId, College = c }).AsNoTracking().ToListAsync(ct);
        foreach (var recipient in recipients)
        {
            if (ApplicationService.Eligibility(recipient.College, saved.Value!) != null) continue;
            // Use the same scoped catalog and weights as Opportunities, including college pauses.
            var catalog = await ListForCollegeAsync(recipient.UserId, recipient.College.OrganizationId, ct);
            var match = catalog.Value?.FirstOrDefault(r => r.ListingId == listingId);
            if (match?.MatchPercent >= StudentPlus.AlertThreshold)
                await db.NotifyStudent(recipient.StudentId, "tab-opportunities", $"New internship · {match.MatchPercent}% match",
                    $"{match.Title} at {match.CompanyName}", ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return saved;
    }

    // ---- colleges and students ----

    /// <summary>
    /// A college administrator pauses or resumes a published listing for their own students only. Nothing else changes:
    /// the listing, other colleges, and existing applications and training are untouched.
    /// </summary>
    public async Task<Outcome<bool>> SetCollegeAvailabilityAsync(Guid actorId, Guid collegeId, Guid listingId, bool paused, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CollegeAdmin" } actor || actor.OrganizationId != collegeId) return Outcome<bool>.Fail(AccountFailure.Forbidden, NotAllowed);
        if (!await db.Listings.AnyAsync(l => l.ListingId == listingId && l.Status == "Published"
                && db.ListingColleges.Any(t => t.ListingId == l.ListingId && t.CollegeId == collegeId), ct)) return Outcome<bool>.Fail(AccountFailure.NotFound, "Listing not found.");
        var row = await db.CollegeAvailabilities.FirstOrDefaultAsync(a => a.CollegeId == collegeId && a.ListingId == listingId, ct);
        if (row is null) db.CollegeAvailabilities.Add(new CollegeAvailability { CollegeId = collegeId, ListingId = listingId, IsPaused = paused, UpdatedBy = actorId });
        else if (row.IsPaused == paused) return Outcome<bool>.Ok(true);
        else { row.IsPaused = paused; row.UpdatedBy = actorId; row.UpdatedAt = DateTime.UtcNow; }
        db.Histories.Add(Entry(actorId, listingId, paused ? "Paused for college" : "Resumed for college", null, new { collegeId }));
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    /// <summary>
    /// What a college's students can apply to: published, not past its deadline (Amman date), the company and the college
    /// active, the company chose this college for the listing, the college has not paused it, and the college has an active
    /// partnership with the company. A student sees this list
    /// for their own college. A college administrator also sees it, with the college's own pause marked, to manage it.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<ListingView>>> ListForCollegeAsync(Guid actorId, Guid collegeId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var isAdmin = actor is { Role: "CollegeAdmin" } && actor.OrganizationId == collegeId;
        var isStudent = actor is { Role: "Student" } && actor.OrganizationId == collegeId;
        if (!isAdmin && !isStudent) return Outcome<IReadOnlyList<ListingView>>.Fail(AccountFailure.Forbidden, NotAllowed);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, AmmanZone()));
        var paused = await db.CollegeAvailabilities.AsNoTracking().Where(a => a.CollegeId == collegeId && a.IsPaused).Select(a => a.ListingId).ToListAsync(ct);
        var linkedCompanies = await db.Partnerships.AsNoTracking().Where(p => p.CollegeId == collegeId && p.Status == "Active").Select(p => p.CompanyId).ToListAsync(ct);
        var collegeActive = await db.Organizations.AnyAsync(o => o.OrganizationId == collegeId && o.Status == "Active", ct);
        if (isStudent && !collegeActive) return Outcome<IReadOnlyList<ListingView>>.Ok([]);

        var targeted = db.ListingColleges.Where(t => t.CollegeId == collegeId).Select(t => t.ListingId);
        var query = from l in db.Listings
                    join c in db.Organizations on l.CompanyId equals c.OrganizationId
                    where l.Status == "Published" && l.ApplicationDeadline >= today && c.Status == "Active" && linkedCompanies.Contains(l.CompanyId)
                          && targeted.Contains(l.ListingId)
                    select l;
        if (isStudent) query = query.Where(l => !paused.Contains(l.ListingId));
        var views = await ViewsAsync(query, isAdmin ? paused : null, ct);
        if (isStudent && views.Count > 0)
        {
            var profile = await db.Students.AsNoTracking().Where(s => s.UserId == actorId)
                .Select(s => new { s.SkillsJson, s.CvFileId }).SingleOrDefaultAsync(ct);
            if (profile != null)
            {
                var terms = profile.CvFileId == null ? null : await db.FileAssets.AsNoTracking()
                    .Where(f => f.FileId == profile.CvFileId && f.OwnerId == actorId && f.Purpose == "Cv"
                        && f.StorageProvider == InternshipMatcher.Provider && f.RemovedAt == null)
                    .Select(f => f.Content).SingleOrDefaultAsync(ct);
                views = InternshipMatcher.Rank(views, JsonSerializer.Deserialize<string[]>(profile.SkillsJson) ?? [],
                    profile.CvFileId, terms, await StudentPlus.Active(db).AnyAsync(o => o.BuyerId == actorId, ct));
            }
        }
        return Outcome<IReadOnlyList<ListingView>>.Ok(views);
    }

    public async Task<Outcome<ListingView>> GetAsync(Guid actorId, Guid listingId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var listing = await db.Listings.AsNoTracking().FirstOrDefaultAsync(l => l.ListingId == listingId && l.Status != "Deleted", ct);
        if (actor is null || listing is null) return Outcome<ListingView>.Fail(AccountFailure.NotFound, "Listing not found.");
        var allowed = actor.Role switch
        {
            "PlatformAdmin" => true,
            "CompanyAdmin" => actor.OrganizationId == listing.CompanyId,
            "CollegeAdmin" or "Student" => listing.Status == "Published" && await OfferedToAsync(listing, actor.OrganizationId, ct)
                || actor.Role == "Student" && await db.Applications.AnyAsync(a => a.ListingId == listingId && db.Students.Any(s => s.StudentId == a.StudentId && s.UserId == actorId), ct),
            _ => false
        };
        // A listing outside the person's reach is reported as not found, so its existence is not revealed.
        var colleges = actor.Role is "PlatformAdmin" or "CompanyAdmin";
        return allowed ? Outcome<ListingView>.Ok(await ViewAsync(listingId, null, ct, colleges)) : Outcome<ListingView>.Fail(AccountFailure.NotFound, "Listing not found.");
    }

    // ---- helpers ----

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private async Task<(Listing? Listing, (AccountFailure Failure, string Message)? Denied)> OwnListingAsync(Guid actorId, Guid listingId, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "CompanyAdmin" }) return (null, (AccountFailure.Forbidden, "Only a company administrator can change an internship."));
        var listing = await db.Listings.FirstOrDefaultAsync(l => l.ListingId == listingId && l.CompanyId == actor.OrganizationId && l.Status != "Deleted", ct);
        return listing is null ? (null, (AccountFailure.NotFound, "Listing not found.")) : (listing, null);
    }

    /// <summary>True when the listing is offered to this college: chosen by the company and the partnership is active.</summary>
    private async Task<bool> OfferedToAsync(Listing listing, Guid? collegeId, CancellationToken ct) =>
        collegeId is { } id
        && await db.ListingColleges.AnyAsync(t => t.ListingId == listing.ListingId && t.CollegeId == id, ct)
        && await db.Partnerships.AnyAsync(p => p.CollegeId == id && p.CompanyId == listing.CompanyId && p.Status == "Active", ct);

    /// <summary>
    /// The colleges a listing will be offered to. Each chosen college must be an active partner of the company. When editing,
    /// colleges already chosen whose partnership is now paused are kept: the form shows only active partners, so dropping them
    /// silently would stop the listing from returning there when the partnership resumes.
    /// </summary>
    private async Task<(List<Guid>? Colleges, string? Problem)> TargetsAsync(Guid companyId, IReadOnlyList<Guid>? requested, IReadOnlyCollection<Guid> existing, CancellationToken ct)
    {
        var chosen = (requested ?? []).Distinct().ToList();
        if (chosen.Count == 0) return (null, "Choose at least one college for this internship.");
        var active = await db.Partnerships.AsNoTracking().Where(p => p.CompanyId == companyId && p.Status == "Active").Select(p => p.CollegeId).ToListAsync(ct);
        if (chosen.Any(id => !active.Contains(id) && !existing.Contains(id))) return (null, "Choose colleges from your company's active partners.");
        return (chosen.Union(existing.Where(id => !active.Contains(id))).ToList(), null);
    }

    private static string? Validate(ListingContent c)
    {
        string? first = AccountService.First(
            AccountService.Text(AccountService.Clean(c.Title), "Role title", 160),
            AccountService.Text(AccountService.Clean(c.Category), "Category", 100),
            AccountService.Text(AccountService.Clean(c.City), "City", 100),
            AccountService.Text(AccountService.Clean(c.Description), "Description", 6000),
            WorkplaceModes.Contains(c.WorkplaceMode) ? null : "Choose On-site, Hybrid or Remote.",
            c.Capacity is >= 1 and <= 500 ? null : "Capacity must be from 1 to 500.",
            c.ApplicationDeadline >= DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, AmmanZone())) ? null : "The application deadline cannot be in the past.",
            c.Category == "other" && string.IsNullOrWhiteSpace(c.CategoryLabel) ? "Name the category." : null,
            c.CategoryLabel is { Length: > 100 } ? "Category name must be 100 characters or fewer." : null,
            List(c.Skills, "Skills", 20, 80, false), List(c.Prerequisites, "Prerequisites", 10, 160, false), List(c.Questions, "Application questions", 10, 300, false));
        if (first is not null) return first;

        var schedule = c.Schedule ?? [];
        if (schedule.Count is < 1 or > TrainingScheduleLimits.MaximumWeeks)
            return $"The schedule needs from 1 to {TrainingScheduleLimits.MaximumWeeks} weeks.";
        for (var i = 0; i < schedule.Count; i++)
        {
            var week = schedule[i];
            if (week.WeekNumber != i + 1) return "Weeks must be numbered 1, 2, 3 … without gaps.";
            if (AccountService.Text(AccountService.Clean(week.Title), $"Week {week.WeekNumber} title", 160) is { } titleProblem) return titleProblem;
            if (week.AllocatedHours is < 1 or > TrainingScheduleLimits.MaximumWeeklyHours)
                return $"Week {week.WeekNumber} needs from 1 to {TrainingScheduleLimits.MaximumWeeklyHours} hours.";
        }
        return null;
    }

    private static string? List(IReadOnlyList<string>? items, string label, int maxItems, int maxLength, bool required)
    {
        items ??= [];
        if (required && items.Count == 0) return $"{label} are required.";
        if (items.Count > maxItems) return $"{label}: use at most {maxItems}.";
        return items.Any(i => string.IsNullOrWhiteSpace(i) || i.Trim().Length > maxLength) ? $"{label}: each entry must be 1 to {maxLength} characters." : null;
    }

    private static void Apply(Listing l, ListingContent c)
    {
        l.Title = AccountService.Clean(c.Title); l.Category = AccountService.Clean(c.Category); l.CategoryLabel = AccountService.CleanOrNull(c.CategoryLabel);
        l.City = AccountService.Clean(c.City); l.WorkplaceMode = c.WorkplaceMode; l.Description = AccountService.Clean(c.Description);
        l.Capacity = c.Capacity; l.ApplicationDeadline = c.ApplicationDeadline;
        l.SkillsJson = JsonSerializer.Serialize(c.Skills.Select(s => s.Trim()));
        l.PrerequisitesJson = JsonSerializer.Serialize(c.Prerequisites.Select(s => s.Trim()));
        l.QuestionsJson = JsonSerializer.Serialize(c.Questions.Select(s => s.Trim()));
        l.ScheduleJson = JsonSerializer.Serialize(c.Schedule.Select(w => new { weekNumber = w.WeekNumber, title = AccountService.Clean(w.Title), allocatedHours = w.AllocatedHours }));
    }

    private async Task<ListingView> ViewAsync(Guid listingId, IReadOnlyCollection<Guid>? paused, CancellationToken ct, bool colleges = false) =>
        (await ViewsAsync(db.Listings.Where(l => l.ListingId == listingId), paused, ct, colleges)).Single();

    /// <param name="colleges">Include the chosen colleges. Only for the owning company and Platform Admin; colleges and students do not see who else is offered a listing.</param>
    private async Task<IReadOnlyList<ListingView>> ViewsAsync(IQueryable<Listing> query, IReadOnlyCollection<Guid>? paused, CancellationToken ct, bool colleges = false)
    {
        var rows = await (from l in query.AsNoTracking() join c in db.Organizations on l.CompanyId equals c.OrganizationId orderby l.UpdatedAt descending select new { l, c.Name }).ToListAsync(ct);
        var ids = rows.Select(r => r.l.ListingId).ToList();
        var targets = !colleges ? null : await (from t in db.ListingColleges.AsNoTracking()
                                              join l in db.Listings on t.ListingId equals l.ListingId
                                              join o in db.Organizations on t.CollegeId equals o.OrganizationId
                                              where ids.Contains(t.ListingId)
                                              orderby o.Name
                                              select new { t.ListingId, t.CollegeId, o.Name,
                                                  Active = db.Partnerships.Any(p => p.CollegeId == t.CollegeId && p.CompanyId == l.CompanyId && p.Status == "Active") }).ToListAsync(ct);
        return rows.Select(x =>
        {
            var l = x.l;
            var schedule = JsonSerializer.Deserialize<List<ScheduleWeek>>(l.ScheduleJson, JsonOptions) ?? [];
            return new ListingView(l.ListingId, l.CompanyId, x.Name, l.Title, l.Category, l.CategoryLabel, l.City, l.WorkplaceMode, l.Description, l.Capacity, l.ApplicationDeadline,
                JsonSerializer.Deserialize<List<string>>(l.SkillsJson) ?? [], JsonSerializer.Deserialize<List<string>>(l.PrerequisitesJson) ?? [], JsonSerializer.Deserialize<List<string>>(l.QuestionsJson) ?? [],
                schedule, schedule.Sum(w => w.AllocatedHours), l.Status, l.DecisionReason, l.DecidedAt, l.ContentRevision, l.CreatedAt, l.UpdatedAt, Convert.ToBase64String(l.RowVersion),
                paused?.Contains(l.ListingId),
                targets is not null ? targets.Where(t => t.ListingId == l.ListingId).Select(t => new ListingCollegeView(t.CollegeId, t.Name, t.Active)).ToList() : null);
        }).ToList();
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static TimeZoneInfo AmmanZone()
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("Amman", TimeSpan.FromHours(3), "Amman", "Amman");
    }

    private static bool TryOriginal(string? token, out byte[] value)
    {
        value = [];
        if (string.IsNullOrWhiteSpace(token)) return false;
        try { value = Convert.FromBase64String(token); return value.Length == 8; } catch (FormatException) { return false; }
    }

    private static History Entry(Guid actorId, Guid listingId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = "Listing", EntityId = listingId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };

    private async Task<Outcome<ListingView>> SaveAsync(Guid listingId, IReadOnlyCollection<Guid>? paused, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return Outcome<ListingView>.Ok(await ViewAsync(listingId, paused, ct, colleges: true));
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<ListingView>.Fail(AccountFailure.Conflict, Changed); }
    }
}
