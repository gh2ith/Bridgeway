using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Applications;

/// <summary>An academic meeting's details. The link must be a real Zoom meeting link that the supervisor pastes in.</summary>
public sealed record AcademicMeetingDetails(string Title, DateTime StartsAt, int DurationMinutes, string MeetingUrl, string? Preparation);
public sealed record RequestAcademicMeetingRequest(Guid StudentId, AcademicMeetingDetails Details);
public sealed record ReviseAcademicMeetingRequest(string RowVersion, AcademicMeetingDetails Details);

/// <summary>
/// One line of the student's meetings page: academic meetings and company interviews together. An interview is read from
/// its own application and keeps its own format and link; this view never turns it into a Zoom meeting.
/// </summary>
public sealed record StudentMeetingView(
    Guid MeetingId, string Kind, string OrganizerType, string Organizer, string? Title, string Status, int RevisionNumber, DateTime StartsAt, int DurationMinutes,
    string Mode, string? Location, string? MeetingUrl, string? Preparation, DateTime? AlternativeStartsAt, bool CanRespond, bool ReadOnly, string RowVersion);

public sealed record AcademicMeetingView(
    Guid MeetingId, Guid AssignmentId, Guid StudentId, string StudentName, string SupervisorName, string Title, string Status, int RevisionNumber, DateTime StartsAt,
    int DurationMinutes, string MeetingUrl, string? Preparation, DateTime? AlternativeStartsAt, bool CanChange, string RowVersion);

/// <summary>
/// Academic meetings. An assigned supervisor can request a Zoom meeting with their student, even before any placement. The
/// student confirms or asks for another time; changed details need a fresh confirmation; cancelling and completing keep the
/// history. Meetings never change application decisions, attendance, reports or hours. When a student is reassigned, their
/// earlier meetings stay on record, read-only, and the new supervisor sees none of the earlier supervisor's meetings or
/// links. No Zoom room is created and no invitation or notification is sent: the supervisor pastes a real link.
/// </summary>
public sealed class MeetingService(BridgewayDbContext db, InterviewService interviews)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This meeting was changed by someone else. Reload and try again.";
    public static readonly int[] Durations = [15, 30, 45, 60, 90];

    // ---- supervisor ----

    public async Task<Outcome<AcademicMeetingView>> RequestAsync(Guid actorId, RequestAcademicMeetingRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return Outcome<AcademicMeetingView>.Fail(AccountFailure.Forbidden, "Only an academic supervisor can request an academic meeting.");
        var assignment = await (from a in db.AcademicAssignments join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                                where sv.UserId == actorId && a.StudentId == request.StudentId && a.EndedAt == null select a).FirstOrDefaultAsync(ct);
        if (assignment is null) return Outcome<AcademicMeetingView>.Fail(AccountFailure.NotFound, "This student is not assigned to you.");
        var problem = Validate(request.Details);
        if (problem is not null) return Outcome<AcademicMeetingView>.Fail(AccountFailure.Invalid, problem);

        var meeting = new Meeting { MeetingId = Guid.NewGuid(), Kind = "Academic", AssignmentId = assignment.AssignmentId, Status = "Requested", RequestedBy = actorId };
        Apply(meeting, request.Details);
        db.Meetings.Add(meeting);
        db.Histories.Add(Entry(actorId, meeting.MeetingId, "Requested", null, new { studentId = request.StudentId }));
        return await SaveAsync(actorId, meeting.MeetingId, ct);
    }

    public async Task<Outcome<AcademicMeetingView>> ReviseAsync(Guid actorId, Guid meetingId, ReviseAcademicMeetingRequest request, CancellationToken ct = default)
    {
        var (meeting, denied) = await OwnMeetingAsync(actorId, meetingId, ct);
        if (meeting is null) return denied!;
        var problem = Validate(request.Details) ?? CheckOpen(meeting) ?? CheckVersion(meeting, request.RowVersion);
        if (problem is not null) return Outcome<AcademicMeetingView>.Fail(problem == Changed ? AccountFailure.Conflict : AccountFailure.Invalid, problem);
        db.Histories.Add(Entry(actorId, meetingId, "Revised", null, Snapshot(meeting)));
        Apply(meeting, request.Details); meeting.RevisionNumber += 1; meeting.Status = "Requested"; meeting.AlternativeStartsAt = null; meeting.UpdatedAt = DateTime.UtcNow;
        return await SaveAsync(actorId, meetingId, ct);
    }

    public Task<Outcome<AcademicMeetingView>> CancelAsync(Guid actorId, Guid meetingId, InterviewVersionBody body, CancellationToken ct = default) =>
        TransitionAsync(actorId, meetingId, body, "Cancelled", ["Requested", "Confirmed", "Reschedule requested"], ct);

    public Task<Outcome<AcademicMeetingView>> CompleteAsync(Guid actorId, Guid meetingId, InterviewVersionBody body, CancellationToken ct = default) =>
        TransitionAsync(actorId, meetingId, body, "Completed", ["Confirmed"], ct);

    /// <summary>A supervisor's own meetings, including those of students they no longer supervise, which are read-only.</summary>
    public async Task<Outcome<IReadOnlyList<AcademicMeetingView>>> ListForSupervisorAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return Outcome<IReadOnlyList<AcademicMeetingView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var query = from m in db.Meetings join a in db.AcademicAssignments on m.AssignmentId equals a.AssignmentId join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                    where m.Kind == "Academic" && sv.UserId == actorId select m;
        return Outcome<IReadOnlyList<AcademicMeetingView>>.Ok(await AcademicViewsAsync(query, ct));
    }

    // ---- student ----

    /// <summary>The student's meetings page: academic meetings and company interviews together, each labelled with its organizer.</summary>
    public async Task<Outcome<IReadOnlyList<StudentMeetingView>>> ListForStudentAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<IReadOnlyList<StudentMeetingView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var student = await db.Students.AsNoTracking().FirstAsync(s => s.UserId == actorId, ct);
        var academic = await (from m in db.Meetings.AsNoTracking()
                              join a in db.AcademicAssignments on m.AssignmentId equals a.AssignmentId
                              join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                              join u in db.UserAccounts on sv.UserId equals u.UserId
                              where m.Kind == "Academic" && a.StudentId == student.StudentId
                              select new { m, Organizer = u.FullName, Current = a.EndedAt == null }).ToListAsync(ct);
        var list = academic.Select(x => new StudentMeetingView(x.m.MeetingId, "Academic", "Academic supervisor", x.Organizer, x.m.Title, x.m.Status, x.m.RevisionNumber, x.m.StartsAt, x.m.DurationMinutes,
            x.m.Mode, null, x.m.MeetingUrl, x.m.Preparation, x.m.AlternativeStartsAt, x.Current && x.m.Status == "Requested", !x.Current || x.m.Status is "Cancelled" or "Completed", Convert.ToBase64String(x.m.RowVersion))).ToList();
        var theirs = await interviews.ListForStudentAsync(actorId, ct);
        list.AddRange((theirs.Value ?? []).Select(i => new StudentMeetingView(i.MeetingId, "Interview", "Company", i.CompanyName, i.ListingTitle, i.Status, i.RevisionNumber, i.StartsAt, i.DurationMinutes,
            i.Mode, i.Location, i.MeetingUrl, i.Preparation, i.AlternativeStartsAt, i.CanChange && i.Status == "Requested", !i.CanChange, i.RowVersion)));
        return Outcome<IReadOnlyList<StudentMeetingView>>.Ok(list.OrderByDescending(m => m.StartsAt).ToList());
    }

    /// <summary>
    /// The student responds to either kind of meeting. An interview response updates the original application interview, not a
    /// copy. Responses to meetings of a former supervisor, closed applications and finished meetings are refused.
    /// </summary>
    public async Task<Outcome<StudentMeetingView>> RespondAsync(Guid actorId, Guid meetingId, InterviewResponseBody body, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<StudentMeetingView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var meeting = await db.Meetings.AsNoTracking().FirstOrDefaultAsync(m => m.MeetingId == meetingId, ct);
        if (meeting is null) return Outcome<StudentMeetingView>.Fail(AccountFailure.NotFound, "Meeting not found.");
        if (meeting.Kind == "Interview")
        {
            var result = await interviews.RespondAsync(actorId, meetingId, body, ct);
            if (!result.Succeeded) return Outcome<StudentMeetingView>.Fail(result.Failure!.Value, result.Message);
            return Outcome<StudentMeetingView>.Ok((await ListForStudentAsync(actorId, ct)).Value!.First(m => m.MeetingId == meetingId));
        }

        var student = await db.Students.AsNoTracking().FirstAsync(s => s.UserId == actorId, ct);
        var row = await (from m in db.Meetings join a in db.AcademicAssignments on m.AssignmentId equals a.AssignmentId
                         where m.MeetingId == meetingId && a.StudentId == student.StudentId select new { Meeting = m, Current = a.EndedAt == null }).FirstOrDefaultAsync(ct);
        if (row is null) return Outcome<StudentMeetingView>.Fail(AccountFailure.NotFound, "Meeting not found.");
        var tracked = await db.Meetings.FirstAsync(m => m.MeetingId == meetingId, ct);
        if (!row.Current) return Outcome<StudentMeetingView>.Fail(AccountFailure.Invalid, "This meeting belongs to a former supervisor and is read-only.");
        var problem = CheckOpen(tracked) ?? CheckVersion(tracked, body.RowVersion);
        if (problem is not null) return Outcome<StudentMeetingView>.Fail(problem == Changed ? AccountFailure.Conflict : AccountFailure.Invalid, problem);
        if (tracked.Status != "Requested") return Outcome<StudentMeetingView>.Fail(AccountFailure.Invalid, "This meeting is waiting for your supervisor, not for you.");
        var note = AccountService.CleanOrNull(body.Note);
        if (note is { Length: > 1000 }) return Outcome<StudentMeetingView>.Fail(AccountFailure.Invalid, "The note must be 1000 characters or fewer.");
        switch (body.Response)
        {
            case "Confirm":
                tracked.Status = "Confirmed";
                db.Histories.Add(Entry(actorId, meetingId, "Confirmed", note, new { revision = tracked.RevisionNumber }));
                break;
            case "RequestAnotherTime":
                if (body.AlternativeStartsAt is not { } alt || alt <= DateTime.UtcNow) return Outcome<StudentMeetingView>.Fail(AccountFailure.Invalid, "Suggest a time in the future.");
                tracked.Status = "Reschedule requested"; tracked.AlternativeStartsAt = alt;
                db.Histories.Add(Entry(actorId, meetingId, "Reschedule requested", note, new { revision = tracked.RevisionNumber, alternative = alt }));
                break;
            default:
                return Outcome<StudentMeetingView>.Fail(AccountFailure.Invalid, "Response must be Confirm or RequestAnotherTime.");
        }
        tracked.UpdatedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<StudentMeetingView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return Outcome<StudentMeetingView>.Ok((await ListForStudentAsync(actorId, ct)).Value!.First(m => m.MeetingId == meetingId));
    }

    // ---- helpers ----

    private async Task<Outcome<AcademicMeetingView>> TransitionAsync(Guid actorId, Guid meetingId, InterviewVersionBody body, string next, string[] from, CancellationToken ct)
    {
        var (meeting, denied) = await OwnMeetingAsync(actorId, meetingId, ct);
        if (meeting is null) return denied!;
        var problem = CheckOpen(meeting) ?? CheckVersion(meeting, body.RowVersion);
        if (problem is not null) return Outcome<AcademicMeetingView>.Fail(problem == Changed ? AccountFailure.Conflict : AccountFailure.Invalid, problem);
        if (!from.Contains(meeting.Status)) return Outcome<AcademicMeetingView>.Fail(AccountFailure.Invalid, $"A meeting that is {meeting.Status.ToLowerInvariant()} cannot be set to {next.ToLowerInvariant()}.");
        meeting.Status = next; meeting.UpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, meetingId, next, null, new { revision = meeting.RevisionNumber }));
        return await SaveAsync(actorId, meetingId, ct);
    }

    /// <summary>A meeting can be changed only by the supervisor of its own current assignment.</summary>
    private async Task<(Meeting? Meeting, Outcome<AcademicMeetingView>? Denied)> OwnMeetingAsync(Guid actorId, Guid meetingId, CancellationToken ct)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" }) return (null, Outcome<AcademicMeetingView>.Fail(AccountFailure.Forbidden, "Only an academic supervisor can change an academic meeting."));
        var meeting = await (from m in db.Meetings join a in db.AcademicAssignments on m.AssignmentId equals a.AssignmentId join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                             where m.MeetingId == meetingId && m.Kind == "Academic" && sv.UserId == actorId select m).FirstOrDefaultAsync(ct);
        if (meeting is null) return (null, Outcome<AcademicMeetingView>.Fail(AccountFailure.NotFound, "Meeting not found."));
        var current = await db.AcademicAssignments.AnyAsync(a => a.AssignmentId == meeting.AssignmentId && a.EndedAt == null, ct);
        return current ? (meeting, null) : (null, Outcome<AcademicMeetingView>.Fail(AccountFailure.Invalid, "This student is no longer assigned to you, so the meeting is read-only."));
    }

    private static string? CheckOpen(Meeting m) => m.Status is "Cancelled" or "Completed" ? $"This meeting is already {m.Status.ToLowerInvariant()}." : null;
    private static string? CheckVersion(Meeting m, string? token) => string.Equals(Convert.ToBase64String(m.RowVersion), token, StringComparison.Ordinal) ? null : Changed;

    /// <summary>A real Zoom meeting link: https, host zoom.us or a zoom.us subdomain, and a /j/, /my/ or /wc/ path.</summary>
    internal static bool IsZoomLink(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || url!.Length > 2048) return false;
        var host = uri.Host.ToLowerInvariant();
        if (!(host == "zoom.us" || host.EndsWith(".zoom.us", StringComparison.Ordinal)) || host.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))) return false;
        var path = uri.AbsolutePath;
        return new[] { "/j/", "/my/", "/wc/" }.Any(p => path.StartsWith(p, StringComparison.Ordinal) && path.Length > p.Length && char.IsAsciiLetterOrDigit(path[p.Length]));
    }

    private static string? Validate(AcademicMeetingDetails d)
    {
        var title = AccountService.Clean(d.Title);
        if (title.Length is 0 or > 120) return "Give the meeting a title of up to 120 characters.";
        if (d.StartsAt <= DateTime.UtcNow) return "Choose a time in the future.";
        if (!Durations.Contains(d.DurationMinutes)) return "Choose a duration of 15, 30, 45, 60 or 90 minutes.";
        if (!IsZoomLink(AccountService.CleanOrNull(d.MeetingUrl))) return "Paste a real Zoom meeting link (https://…zoom.us/j/…). The system does not create Zoom rooms.";
        return AccountService.CleanOrNull(d.Preparation) is { Length: > 2000 } ? "Preparation notes must be 2000 characters or fewer." : null;
    }

    private static void Apply(Meeting m, AcademicMeetingDetails d)
    {
        m.Title = AccountService.Clean(d.Title); m.StartsAt = d.StartsAt; m.DurationMinutes = d.DurationMinutes; m.Mode = "Online";
        m.MeetingUrl = AccountService.CleanOrNull(d.MeetingUrl); m.Location = null; m.Preparation = AccountService.CleanOrNull(d.Preparation);
    }

    private static object Snapshot(Meeting m) => new { revision = m.RevisionNumber, m.Title, m.StartsAt, m.DurationMinutes, m.MeetingUrl, m.Preparation, m.Status };

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private static History Entry(Guid actorId, Guid meetingId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = "Meeting", EntityId = meetingId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };

    private async Task<IReadOnlyList<AcademicMeetingView>> AcademicViewsAsync(IQueryable<Meeting> query, CancellationToken ct)
    {
        var rows = await (from m in query.AsNoTracking()
                          join a in db.AcademicAssignments on m.AssignmentId equals a.AssignmentId
                          join st in db.Students on a.StudentId equals st.StudentId
                          join su in db.UserAccounts on st.UserId equals su.UserId
                          join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                          join vu in db.UserAccounts on sv.UserId equals vu.UserId
                          orderby m.StartsAt descending
                          select new { m, a.AssignmentId, a.StudentId, StudentName = su.FullName, SupervisorName = vu.FullName, Current = a.EndedAt == null }).ToListAsync(ct);
        return rows.Select(x => new AcademicMeetingView(x.m.MeetingId, x.AssignmentId, x.StudentId, x.StudentName, x.SupervisorName, x.m.Title ?? "", x.m.Status, x.m.RevisionNumber, x.m.StartsAt, x.m.DurationMinutes,
            x.m.MeetingUrl ?? "", x.m.Preparation, x.m.AlternativeStartsAt, x.Current && x.m.Status is not ("Cancelled" or "Completed"), Convert.ToBase64String(x.m.RowVersion))).ToList();
    }

    private async Task<Outcome<AcademicMeetingView>> SaveAsync(Guid actorId, Guid meetingId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<AcademicMeetingView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return Outcome<AcademicMeetingView>.Ok((await AcademicViewsAsync(db.Meetings.Where(m => m.MeetingId == meetingId), ct)).Single());
    }
}
