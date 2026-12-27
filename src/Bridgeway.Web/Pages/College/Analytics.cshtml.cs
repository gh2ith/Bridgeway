using System.Security.Claims;
using Bridgeway.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Pages.College;

[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(Api.RequestLimits.Report)]
[Microsoft.AspNetCore.Http.Timeouts.RequestTimeout(Api.RequestLimits.Report)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AnalyticsModel(BridgewayDbContext db) : PageModel
{
    public record Cohort(int Year, string Department, Guid CompanyId, string Company,
        int Active, int Completed, int Left, int Hours, int Certificates);

    public string College { get; private set; } = "";
    public List<Cohort> Cohorts { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        var college = await (from user in db.UserAccounts
                             join org in db.Organizations on user.OrganizationId equals org.OrganizationId
                             where user.UserId == actor && user.Role == "CollegeAdmin" && user.Status == "Active"
                                 && org.Kind == "College" && org.Status == "Active"
                             select new { org.OrganizationId, org.Name }).SingleOrDefaultAsync(ct);
        if (college is null) return Forbid();
        College = college.Name;

        // Each placement contributes once, including placements with no verified weeks.
        var placements = await (from p in db.Placements
                                join student in db.Students on p.StudentId equals student.StudentId
                                join host in db.Organizations on p.CompanyId equals host.OrganizationId
                                where p.CollegeId == college.OrganizationId && student.CollegeId == college.OrganizationId
                                select new
                                {
                                    p.StartDate.Year, student.Department, p.CompanyId, host.Name, p.Status,
                                    Issued = p.CertificateIssuedAt != null,
                                    Hours = db.PlacementWeeks.Where(w => w.PlacementId == p.PlacementId && w.Status == "Verified")
                                        .Sum(w => w.VerifiedHours) ?? 0
                                }).ToListAsync(ct);

        Cohorts = placements.GroupBy(p => new { p.Year, p.Department, p.CompanyId, p.Name })
            .Select(g => new Cohort(g.Key.Year, g.Key.Department, g.Key.CompanyId, g.Key.Name,
                g.Count(p => p.Status == "Active"), g.Count(p => p.Status == "Completed"),
                g.Count(p => p.Status == "Left"), g.Sum(p => p.Hours), g.Count(p => p.Issued))).ToList();
        return Page();
    }
}
