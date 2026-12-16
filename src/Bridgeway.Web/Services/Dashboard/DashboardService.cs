using Bridgeway.Web.Data;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Dashboard;

public sealed record WeekInsight(int Week, int Verified, int Submitted, int Revision, int Hours, int PendingHours);
public sealed record LearnerInsight(Guid PlacementId, string Name, int Hours, int Target);
public sealed record CompletionInsight(int Training, int Evaluations, int College, int Completed, int Ended);
public sealed record DashboardCounts(int Students, int Supervisors, int ActivePlacements, int PendingApplications, int PublishedListings, int ActivePartnerships, int Companies, int Colleges, int OpenTickets);
public sealed record DashboardInsights(DashboardCounts Counts, IReadOnlyList<WeekInsight> Weeks, IReadOnlyDictionary<string, int> WeekStatuses, CompletionInsight Completion, IReadOnlyList<LearnerInsight> Learners);

/// <summary>
/// Role-scoped dashboard figures computed from the stored placements, weeks and evaluations. Counts are page-level
/// statistics only; sidebar indicators are separate.
/// </summary>
public sealed class DashboardService(BridgewayDbContext db)
{
    public async Task<Outcome<DashboardInsights>> InsightsAsync(Guid actorId, CancellationToken ct = default)
    {
        var actor = await db.UserAccounts.AsNoTracking().Where(u => u.UserId == actorId && u.Status == "Active")
            .Select(u => new { u.Role, u.OrganizationId }).FirstOrDefaultAsync(ct);
        if (actor is null) return Outcome<DashboardInsights>.Fail(AccountFailure.Forbidden, "You are not allowed to do this.");

        var placementQuery = actor.Role switch
        {
            "PlatformAdmin" => db.Placements.AsNoTracking(),
            "CompanyAdmin" => db.Placements.AsNoTracking().Where(p => p.CompanyId == actor.OrganizationId),
            "CollegeAdmin" => db.Placements.AsNoTracking().Where(p => p.CollegeId == actor.OrganizationId),
            "Supervisor" => from p in db.Placements.AsNoTracking()
                            join a in db.AcademicAssignments on p.StudentId equals a.StudentId
                            join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                            where a.EndedAt == null && sv.UserId == actorId
                            select p,
            _ => db.Placements.AsNoTracking().Where(_ => false)
        };
        var placements = await (from p in placementQuery
                                join a in db.Applications on p.ApplicationId equals a.ApplicationId
                                select new { p.PlacementId, p.Status, p.RequiredHours, Name = a.ProfileName }).ToListAsync(ct);
        var ids = placements.Select(p => p.PlacementId).ToList();
        var weeks = await db.PlacementWeeks.AsNoTracking().Where(w => ids.Contains(w.PlacementId))
            .Select(w => new { w.PlacementId, w.WeekNumber, w.Status, w.AllocatedHours, w.VerifiedHours }).ToListAsync(ct);
        var evaluated = await db.Evaluations.AsNoTracking().Where(e => ids.Contains(e.PlacementId)).Select(e => new { e.PlacementId, e.Kind }).Distinct().ToListAsync(ct);

        var byWeek = weeks.GroupBy(w => w.WeekNumber).OrderBy(g => g.Key).Select(g => new WeekInsight(
            g.Key,
            g.Count(w => w.Status == "Verified"), g.Count(w => w.Status == "Submitted"), g.Count(w => w.Status == "Revision"),
            g.Where(w => w.Status == "Verified").Sum(w => w.VerifiedHours ?? 0),
            g.Where(w => w.Status == "Submitted").Sum(w => w.AllocatedHours))).ToList();
        var statuses = new Dictionary<string, int> { ["Draft"] = 0, ["Submitted"] = 0, ["Revision"] = 0, ["Verified"] = 0 };
        foreach (var w in weeks) statuses[w.Status] = statuses.GetValueOrDefault(w.Status) + 1;

        int training = 0, evaluations = 0, college = 0, completed = 0, ended = 0;
        var learners = new List<LearnerInsight>();
        foreach (var p in placements)
        {
            var mine = weeks.Where(w => w.PlacementId == p.PlacementId).ToList();
            var hours = mine.Sum(w => w.VerifiedHours ?? 0);
            learners.Add(new LearnerInsight(p.PlacementId, p.Name, hours, p.RequiredHours));
            if (p.Status == "Completed") { completed++; continue; }
            if (p.Status == "Left") { ended++; continue; }
            var ready = mine.Count > 0 && mine.All(w => w.Status == "Verified") && hours >= p.RequiredHours;
            if (!ready) { training++; continue; }
            var kinds = evaluated.Where(e => e.PlacementId == p.PlacementId).Select(e => e.Kind).ToHashSet();
            if (kinds.Contains("Company") && kinds.Contains("Academic")) college++; else evaluations++;
        }

        // Active partnerships: linked pairs that are not paused, with both organizations active.
        var activeOrganizations = db.Organizations.Where(o => o.Status == "Active").Select(o => o.OrganizationId);
        var linkScope = db.Partnerships.Where(x => x.Status == "Active" && activeOrganizations.Contains(x.CollegeId) && activeOrganizations.Contains(x.CompanyId));
        if (actor.Role == "CollegeAdmin") linkScope = linkScope.Where(x => x.CollegeId == actor.OrganizationId);
        if (actor.Role == "CompanyAdmin") linkScope = linkScope.Where(x => x.CompanyId == actor.OrganizationId);
        var partnerships = await linkScope.CountAsync(ct);

        var counts = new DashboardCounts(
            actor.Role switch
            {
                "CollegeAdmin" => await db.Students.CountAsync(s => s.CollegeId == actor.OrganizationId, ct),
                "PlatformAdmin" => await db.Students.CountAsync(ct),
                _ => placements.Count
            },
            actor.Role switch
            {
                "CollegeAdmin" => await db.Supervisors.CountAsync(s => s.CollegeId == actor.OrganizationId, ct),
                "PlatformAdmin" => await db.Supervisors.CountAsync(ct),
                _ => 0
            },
            placements.Count(p => p.Status == "Active"),
            actor.Role switch
            {
                "CompanyAdmin" => await (from a in db.Applications join l in db.Listings on a.ListingId equals l.ListingId where a.Status == "Pending" && l.CompanyId == actor.OrganizationId select a.ApplicationId).CountAsync(ct),
                "PlatformAdmin" => await db.Applications.CountAsync(a => a.Status == "Pending", ct),
                _ => 0
            },
            actor.Role switch
            {
                "CompanyAdmin" => await db.Listings.CountAsync(l => l.CompanyId == actor.OrganizationId && l.Status == "Published", ct),
                "PlatformAdmin" => await db.Listings.CountAsync(l => l.Status == "Published", ct),
                _ => 0
            },
            partnerships,
            actor.Role == "PlatformAdmin" ? await db.Organizations.CountAsync(o => o.Kind == "Company", ct) : 0,
            actor.Role == "PlatformAdmin" ? await db.Organizations.CountAsync(o => o.Kind == "College", ct) : 0,
            await db.Tickets.CountAsync(t => t.Status != "Resolved" && (actor.Role == "PlatformAdmin" ? t.RecipientRole == "PlatformAdmin" :
                actor.Role == "CollegeAdmin" ? t.RecipientRole == "CollegeAdmin" && t.RecipientOrganizationId == actor.OrganizationId :
                actor.Role == "CompanyAdmin" ? t.RecipientOrganizationId == actor.OrganizationId && t.RecipientRole == "CompanyAdmin" : false), ct));

        return Outcome<DashboardInsights>.Ok(new DashboardInsights(counts, byWeek, statuses, new CompletionInsight(training, evaluations, college, completed, ended), learners));
    }
}
