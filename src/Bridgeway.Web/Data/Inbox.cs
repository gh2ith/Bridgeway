using Bridgeway.Web.Data.Model;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Data;

// Stage each inbox item on the workflow's context so it commits or rolls back with the event.
internal static class Inbox
{
    public static Task NotifyStudent(this BridgewayDbContext db, Guid studentId, string tab, string subject, string body, CancellationToken ct) =>
        db.Deliver(db.Students.Where(s => s.StudentId == studentId).Select(s => s.UserId), tab, subject, body, ct);

    public static Task NotifyAdmins(this BridgewayDbContext db, string role, Guid? organization, string tab, string subject, string body, CancellationToken ct) =>
        db.Deliver(db.UserAccounts.Where(u => u.Role == role && u.OrganizationId == organization).Select(u => u.UserId), tab, subject, body, ct);

    public static Task NotifySupervisor(this BridgewayDbContext db, Guid studentId, string tab, string subject, string body, CancellationToken ct) =>
        db.Deliver(from a in db.AcademicAssignments
                   join s in db.Supervisors on a.SupervisorId equals s.SupervisorId
                   where a.StudentId == studentId && a.EndedAt == null
                   select s.UserId, tab, subject, body, ct);

    public static async Task NotifyInterview(this BridgewayDbContext db, Meeting meeting, bool toStudent, string subject, CancellationToken ct)
    {
        var app = await db.Applications.Where(a => a.ApplicationId == meeting.ApplicationId)
            .Select(a => new { a.StudentId, a.CompanyId, a.ListingTitle, a.ProfileName }).SingleAsync(ct);
        if (toStudent)
            await db.NotifyStudent(app.StudentId, "tab-applications", subject, app.ListingTitle, ct);
        else
            await db.NotifyAdmins("CompanyAdmin", app.CompanyId, "tab-meetings", subject, $"{app.ProfileName} · {app.ListingTitle}", ct);
    }

    private static async Task Deliver(this BridgewayDbContext db, IQueryable<Guid> recipients, string tab, string subject, string body, CancellationToken ct)
    {
        var ids = await db.UserAccounts.Where(u => u.Status == "Active" && recipients.Contains(u.UserId))
            .Select(u => u.UserId).ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var id in ids)
            db.Notifications.Add(new Notification
            {
                RecipientId = id, Channel = "InApp", TemplateKey = tab, Subject = subject, Body = body,
                Status = "Delivered", AttemptCount = 1, LastAttemptAt = now, CreatedAt = now,
                IdempotencyKey = Guid.NewGuid().ToString("N")
            });
    }
}
