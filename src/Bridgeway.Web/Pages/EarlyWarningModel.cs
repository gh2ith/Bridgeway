using System.Security.Claims;
using Bridgeway.Web.Data;
using Bridgeway.Web.Services.Training;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Pages;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(Api.RequestLimits.EarlyWarningAi)]
public sealed class EarlyWarningModel(BridgewayDbContext db, EarlyWarningAdvisor advisor) : PageModel
{
    public string College { get; private set; } = "";
    public bool IsSupervisor => User.IsInRole("Supervisor");
    public bool AiReady => advisor.Configured;
    public List<Case> Cases { get; private set; } = [];
    public DateOnly Today { get; } = AttendanceService.AmmanToday(DateTime.UtcNow);

    public sealed record Case(Guid PlacementId, string Name, string Number, string Department, string Host, WarningSignals Data);

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await LoadAsync(null, ct)) return Forbid();
        return Page();
    }

    public async Task<IActionResult> OnPostAdviceAsync(Guid placementId, CancellationToken ct)
    {
        // Re-read the authorized placement. Never accept client-supplied metrics or prompts.
        if (!await LoadAsync(placementId, ct)) return Forbid();
        var item = Cases.SingleOrDefault();
        if (item is null) return new JsonResult(new { message = "Placement unavailable. Refresh the list." }) { StatusCode = 404 };
        if (!advisor.Configured) return new JsonResult(new { message = "AI is not configured. Use the checklist above." }) { StatusCode = 503 };
        var result = await advisor.SuggestAsync(item.Data, ct, IsSupervisor);
        return result is null
            ? new JsonResult(new { message = "AI is unavailable. Use the checklist above or try again later." }) { StatusCode = 503 }
            : new JsonResult(new { advice = result });
    }

    private async Task<bool> LoadAsync(Guid? placementId, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return false;
        var requiredRole = IsSupervisor ? "Supervisor" : "CollegeAdmin";
        if (!User.IsInRole(requiredRole)) return false;
        var college = await (from a in db.UserAccounts
                             join o in db.Organizations on a.OrganizationId equals o.OrganizationId
                             where a.UserId == actor && a.Role == requiredRole && a.Status == "Active"
                                && o.Kind == "College" && o.Status == "Active"
                             select new { o.OrganizationId, o.Name }).SingleOrDefaultAsync(ct);
        if (college is null) return false;
        College = college.Name;
        var active = db.Placements.Where(p => p.CollegeId == college.OrganizationId && p.Status == "Active"
            && db.Students.Any(s => s.StudentId == p.StudentId && s.CollegeId == p.CollegeId));
        // Both the list and every advice request use the current academic assignment.
        if (IsSupervisor)
        {
            var assignedStudents = from a in db.AcademicAssignments
                                   join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                                   where sv.UserId == actor && sv.CollegeId == college.OrganizationId
                                       && a.CollegeId == sv.CollegeId && a.EndedAt == null
                                   select a.StudentId;
            active = active.Where(p => assignedStudents.Contains(p.StudentId));
        }
        if (placementId.HasValue) active = active.Where(p => p.PlacementId == placementId.Value);

        var start = Today.AddDays(-27);
        var rows = await (from p in active
                          join s in db.Students on p.StudentId equals s.StudentId
                          join u in db.UserAccounts on s.UserId equals u.UserId
                          join h in db.Organizations on p.CompanyId equals h.OrganizationId
                          select new {
                              p.PlacementId, p.StartDate, u.FullName, s.StudentNumber, s.Department, Host = h.Name,
                              Absent = db.AttendanceRecords.Count(a => a.PlacementId == p.PlacementId &&
                                  a.TrainingDate >= start && a.TrainingDate <= Today && a.Status == "Absent")
                          }).ToListAsync(ct);

        var weeks = await (from p in active
                           join w in db.PlacementWeeks on p.PlacementId equals w.PlacementId
                           select new { p.PlacementId, w.WeekNumber, w.Status, w.AllocatedHours, w.VerifiedHours })
                           .ToListAsync(ct);
        var byPlacement = weeks.ToLookup(w => w.PlacementId);
        // Only count unlocked tasks. Pending reviews and completed submissions are not overdue.
        var overdue = await (from p in active
                             join w in db.PlacementWeeks on p.PlacementId equals w.PlacementId
                             join task in db.WorkTasks on w.WeekId equals task.WeekId
                             where task.RemovedAt == null && task.DueDate < Today && w.Status != "Verified"
                               && (w.WeekNumber == 1 || db.PlacementWeeks.Any(prev => prev.PlacementId == p.PlacementId
                                   && prev.WeekNumber == w.WeekNumber - 1 && db.WeeklyReports.Any(r => r.WeekId == prev.WeekId)))
                               && !db.TaskSubmissions.Any(sub => sub.TaskId == task.TaskId && sub.TaskRevision == task.Revision
                                   && (sub.Outcome == null || sub.Outcome == "Completed"))
                             group task by p.PlacementId into g
                             select new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(r => r.Id, r => r.Count, ct);
        Cases = rows.Select(r =>
        {
            var all = byPlacement[r.PlacementId];
            var due = all.Where(w => w.WeekNumber * 7 <= Today.DayNumber - r.StartDate.DayNumber).ToList();
            var data = new WarningSignals(r.Absent, overdue.GetValueOrDefault(r.PlacementId),
                due.Count(w => w.Status == "Draft"), all.Count(w => w.Status == "Revision"),
                all.Sum(w => w.VerifiedHours ?? 0), due.Sum(w => w.AllocatedHours), all.Count(w => w.Status == "Submitted"));
            return new Case(r.PlacementId, r.FullName, r.StudentNumber, r.Department, r.Host, data);
        }).OrderByDescending(c => c.Data.Score).ThenBy(c => c.Name).ToList();
        return true;
    }
}
