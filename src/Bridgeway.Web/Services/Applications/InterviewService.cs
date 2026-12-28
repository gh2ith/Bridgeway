using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Applications;

/// <summary>
/// Company interviews belong to an application. A company requests one for a pending application to its own
/// listing, the student confirms or asks for another time, and the company can revise, cancel or mark it completed.
/// Interviews never change the hiring decision and never create a placement. The format and link are kept exactly as
/// the company gave them: the system creates no meeting rooms and sends no invitations. Once an application is
/// closed, its interview stays on record but can no longer change. Every method takes the acting account's id from
/// the signed-in session.
/// </summary>
public sealed class InterviewService(BridgewayDbContext db)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This interview was changed by someone else. Reload and try again.";
    private const string Closed = "This application is closed, so its interview can no longer change.";

    public static readonly int[] Durations = [15, 30, 45, 60];
    public static readonly string[] Modes = ["Online", "Phone", "On site"];

    public async Task<Outcome<InterviewView>> RequestAsync(Guid actorId, Guid applicationId, InterviewDetails details, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<InterviewView>.Fail(AccountFailure.Forbidden, "Only the host company can request an interview.");
        var application = await db.Applications.AsNoTracking().FirstOrDefaultAsync(a => a.ApplicationId == applicationId && a.CompanyId == companyId, ct);
        if (application is null) return Outcome<InterviewView>.Fail(AccountFailure.NotFound, "Application not found.");
        if (application.Status != "Pending") return Outcome<InterviewView>.Fail(AccountFailure.Invalid, "An interview can only be requested for a pending application.");
        var problem = Validate(details);
        if (problem is not null) return Outcome<InterviewView>.Fail(AccountFailure.Invalid, problem);

        var existing = await db.Meetings.FirstOrDefaultAsync(m => m.ApplicationId == applicationId, ct);
        if (existing is { Status: not "Cancelled" }) return Outcome<InterviewView>.Fail(AccountFailure.Duplicate, "This application already has an interview. Revise it instead.");
        if (existing is not null)
        {
            // A cancelled interview can be requested again; the earlier schedule stays in History.
            db.Histories.Add(Entry(actorId, existing.MeetingId, "Requested again", null, Snapshot(existing)));
            await db.NotifyInterview(existing, true, "New interview request", ct);
            Apply(existing, details); existing.RevisionNumber += 1; existing.Status = "Requested"; existing.AlternativeStartsAt = null; existing.UpdatedAt = DateTime.UtcNow;
            return await SaveAsync(existing.MeetingId, ct);
        }
        var meeting = new Meeting { MeetingId = Guid.NewGuid(), Kind = "Interview", ApplicationId = applicationId, Status = "Requested", RequestedBy = actorId };
        Apply(meeting, details);
        db.Meetings.Add(meeting);
        db.Histories.Add(Entry(actorId, meeting.MeetingId, "Requested", null, new { applicationId }));
        await db.NotifyInterview(meeting, true, "New interview request", ct);
        return await SaveAsync(meeting.MeetingId, ct);
    }

    public async Task<Outcome<InterviewView>> ReviseAsync(Guid actorId, Guid meetingId, ReviseInterviewRequest request, CancellationToken ct = default)
    {
        var (meeting, denied) = await CompanyInterviewAsync(actorId, meetingId, ct);
        if (meeting is null) return denied!;
        var problem = Validate(request.Details) ?? CheckOpen(meeting) ?? CheckVersion(meeting, request.RowVersion);
        if (problem is not null) return Outcome<InterviewView>.Fail(problem == Changed ? AccountFailure.Conflict : AccountFailure.Invalid, problem);
        db.Histories.Add(Entry(actorId, meetingId, "Revised", null, Snapshot(meeting)));
        await db.NotifyInterview(meeting, true, "Interview details updated", ct);
        Apply(meeting, request.Details); meeting.RevisionNumber += 1; meeting.Status = "Requested"; meeting.AlternativeStartsAt = null; meeting.UpdatedAt = DateTime.UtcNow;
        return await SaveAsync(meetingId, ct);
    }

    public Task<Outcome<InterviewView>> CancelAsync(Guid actorId, Guid meetingId, InterviewVersionBody body, CancellationToken ct = default) =>
        CompanyTransitionAsync(actorId, meetingId, body, "Cancelled", ["Requested", "Confirmed", "Reschedule requested"], ct);

    public Task<Outcome<InterviewView>> CompleteAsync(Guid actorId, Guid meetingId, InterviewVersionBody body, CancellationToken ct = default) =>
        CompanyTransitionAsync(actorId, meetingId, body, "Completed", ["Confirmed"], ct);

    /// <summary>The student confirms the time or asks for another one. A response updates this interview, not a copy of it.</summary>
    public async Task<Outcome<InterviewView>> RespondAsync(Guid actorId, Guid meetingId, InterviewResponseBody body, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<InterviewView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var meeting = await (from m in db.Meetings join a in db.Applications on m.ApplicationId equals a.ApplicationId
                             join s in db.Students on a.StudentId equals s.StudentId
                             where m.MeetingId == meetingId && m.Kind == "Interview" && s.UserId == actorId select m).FirstOrDefaultAsync(ct);
        if (meeting is null) return Outcome<InterviewView>.Fail(AccountFailure.NotFound, "Interview not found.");
        var problem = CheckOpen(meeting) ?? CheckVersion(meeting, body.RowVersion);
        if (problem is not null) return Outcome<InterviewView>.Fail(problem == Changed ? AccountFailure.Conflict : AccountFailure.Invalid, problem);
        if (meeting.Status != "Requested") return Outcome<InterviewView>.Fail(AccountFailure.Invalid, "This interview is waiting for the company, not for you.");

        var note = AccountService.CleanOrNull(body.Note);
        if (note is { Length: > 1000 }) return Outcome<InterviewView>.Fail(AccountFailure.Invalid, "The note must be 1000 characters or fewer.");
        switch (body.Response)
        {
            case "Confirm":
                meeting.Status = "Confirmed";
                db.Histories.Add(Entry(actorId, meetingId, "Confirmed", note, new { revision = meeting.RevisionNumber }));
                await db.NotifyInterview(meeting, false, "Interview confirmed", ct);
                break;
            case "RequestAnotherTime":
                if (body.AlternativeStartsAt is not { } alternative || alternative <= DateTime.UtcNow) return Outcome<InterviewView>.Fail(AccountFailure.Invalid, "Suggest a time in the future.");
                meeting.Status = "Reschedule requested"; meeting.AlternativeStartsAt = alternative;
                db.Histories.Add(Entry(actorId, meetingId, "Reschedule requested", note, new { revision = meeting.RevisionNumber, alternative }));
                await db.NotifyInterview(meeting, false, "New interview time requested", ct);
                break;
            default:
                return Outcome<InterviewView>.Fail(AccountFailure.Invalid, "Response must be Confirm or RequestAnotherTime.");
        }
        meeting.UpdatedAt = DateTime.UtcNow;
        return await SaveAsync(meetingId, ct);
    }

    public async Task<Outcome<IReadOnlyList<InterviewView>>> ListForCompanyAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<IReadOnlyList<InterviewView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        return Outcome<IReadOnlyList<InterviewView>>.Ok(await ViewsAsync(db.Meetings.Where(m => m.Kind == "Interview" && db.Applications.Any(a => a.ApplicationId == m.ApplicationId && a.CompanyId == companyId)), ct));
    }

    /// <summary>The student's interviews, including those of closed applications, which stay visible but read-only.</summary>
    public async Task<Outcome<IReadOnlyList<InterviewView>>> ListForStudentAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<IReadOnlyList<InterviewView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var query = from m in db.Meetings join a in db.Applications on m.ApplicationId equals a.ApplicationId join s in db.Students on a.StudentId equals s.StudentId
                    where m.Kind == "Interview" && s.UserId == actorId select m;
        return Outcome<IReadOnlyList<InterviewView>>.Ok(await ViewsAsync(query, ct));
    }

    // ---- helpers ----

    private async Task<Outcome<InterviewView>> CompanyTransitionAsync(Guid actorId, Guid meetingId, InterviewVersionBody body, string next, string[] from, CancellationToken ct)
    {
        var (meeting, denied) = await CompanyInterviewAsync(actorId, meetingId, ct);
        if (meeting is null) return denied!;
        var problem = CheckOpen(meeting) ?? CheckVersion(meeting, body.RowVersion);
        if (problem is not null) return Outcome<InterviewView>.Fail(problem == Changed ? AccountFailure.Conflict : AccountFailure.Invalid, problem);
        if (!from.Contains(meeting.Status)) return Outcome<InterviewView>.Fail(AccountFailure.Invalid, $"An interview that is {meeting.Status.ToLowerInvariant()} cannot be set to {next.ToLowerInvariant()}.");
        meeting.Status = next; meeting.UpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, meetingId, next, null, new { revision = meeting.RevisionNumber }));
        await db.NotifyInterview(meeting, true, $"Interview {next.ToLowerInvariant()}", ct);
        return await SaveAsync(meetingId, ct);
    }

    private async Task<(Meeting? Meeting, Outcome<InterviewView>? Denied)> CompanyInterviewAsync(Guid actorId, Guid meetingId, CancellationToken ct)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return (null, Outcome<InterviewView>.Fail(AccountFailure.Forbidden, "Only the host company can change an interview."));
        var meeting = await (from m in db.Meetings join a in db.Applications on m.ApplicationId equals a.ApplicationId
                             where m.MeetingId == meetingId && m.Kind == "Interview" && a.CompanyId == companyId select m).FirstOrDefaultAsync(ct);
        return meeting is null ? (null, Outcome<InterviewView>.Fail(AccountFailure.NotFound, "Interview not found.")) : (meeting, null);
    }

    /// <summary>An interview can change only while its application is pending and it is not already cancelled or completed.</summary>
    private string? CheckOpen(Meeting meeting)
    {
        var applicationStatus = db.Applications.Where(a => a.ApplicationId == meeting.ApplicationId).Select(a => a.Status).First();
        if (applicationStatus != "Pending") return Closed;
        return meeting.Status is "Cancelled" or "Completed" ? $"This interview is already {meeting.Status.ToLowerInvariant()}." : null;
    }

    private static string? CheckVersion(Meeting meeting, string? token) => string.Equals(Convert.ToBase64String(meeting.RowVersion), token, StringComparison.Ordinal) ? null : Changed;

    private static string? Validate(InterviewDetails d)
    {
        if (d.StartsAt <= DateTime.UtcNow) return "Choose a time in the future.";
        if (!Durations.Contains(d.DurationMinutes)) return "Choose a duration of 15, 30, 45 or 60 minutes.";
        if (!Modes.Contains(d.Mode)) return "Choose Online, Phone or On site.";
        var url = AccountService.CleanOrNull(d.MeetingUrl);
        var location = AccountService.CleanOrNull(d.Location);
        if (AccountService.CleanOrNull(d.Preparation) is { Length: > 2000 }) return "Preparation notes must be 2000 characters or fewer.";
        if (d.Mode == "Online")
        {
            if (url is null || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.Length <= 8) return "An online interview needs its own https meeting link.";
            return url.Length > 2048 ? "The meeting link must be 2048 characters or fewer." : null;
        }
        if (location is null) return "Give the location or phone details for this interview.";
        return location.Length > 300 ? "The location must be 300 characters or fewer." : null;
    }

    private static void Apply(Meeting m, InterviewDetails d)
    {
        m.StartsAt = d.StartsAt; m.DurationMinutes = d.DurationMinutes; m.Mode = d.Mode;
        m.MeetingUrl = d.Mode == "Online" ? AccountService.CleanOrNull(d.MeetingUrl) : null;
        m.Location = d.Mode == "Online" ? AccountService.CleanOrNull(d.Location) : AccountService.CleanOrNull(d.Location);
        m.Preparation = AccountService.CleanOrNull(d.Preparation);
    }

    private static object Snapshot(Meeting m) => new { revision = m.RevisionNumber, m.StartsAt, m.DurationMinutes, m.Mode, m.Location, m.MeetingUrl, m.Preparation, m.Status };

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private static History Entry(Guid actorId, Guid meetingId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = "Meeting", EntityId = meetingId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };

    private async Task<IReadOnlyList<InterviewView>> ViewsAsync(IQueryable<Meeting> query, CancellationToken ct)
    {
        var rows = await (from m in query.AsNoTracking()
                          join a in db.Applications on m.ApplicationId equals a.ApplicationId
                          join c in db.Organizations on a.CompanyId equals c.OrganizationId
                          orderby m.StartsAt descending
                          select new { m, a.ListingTitle, CompanyName = c.Name, StudentName = a.ProfileName, ApplicationStatus = a.Status }).ToListAsync(ct);
        return rows.Select(x => new InterviewView(x.m.MeetingId, x.m.ApplicationId!.Value, x.ListingTitle, x.CompanyName, x.StudentName, x.ApplicationStatus, x.m.Status, x.m.RevisionNumber,
            x.m.StartsAt, x.m.DurationMinutes, x.m.Mode, x.m.Location, x.m.MeetingUrl, x.m.Preparation, x.m.AlternativeStartsAt,
            x.ApplicationStatus == "Pending" && x.m.Status is not ("Cancelled" or "Completed"), x.m.UpdatedAt, Convert.ToBase64String(x.m.RowVersion))).ToList();
    }

    private async Task<Outcome<InterviewView>> SaveAsync(Guid meetingId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<InterviewView>.Fail(AccountFailure.Conflict, Changed); }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            db.ChangeTracker.Clear();
            return Outcome<InterviewView>.Fail(AccountFailure.Duplicate, "This application already has an interview.");
        }
        return Outcome<InterviewView>.Ok((await ViewsAsync(db.Meetings.Where(m => m.MeetingId == meetingId), ct)).Single());
    }
}
