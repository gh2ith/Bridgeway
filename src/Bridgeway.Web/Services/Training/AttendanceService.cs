using System.Security.Cryptography;
using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Training;

public sealed record IssueCodeRequest(string Kind, string Action, Guid? PlacementId);
public sealed record RedeemCodeRequest(string Token);
public sealed record OwnCodeRequest(string Action);
public sealed record CorrectAttendanceRequest(Guid PlacementId, DateOnly Date, string Status, string Reason);
public sealed record RequestCorrectionBody(string Reason);

/// <summary>The code to show as a QR image. The raw token is returned once and never stored: only its hash is kept.</summary>
public sealed record IssuedCodeView(Guid SessionId, string Token, string Kind, string Action, DateOnly TrainingDate, DateTime IssuedAt, DateTime ExpiresAt);
public sealed record OpenCodeView(Guid SessionId, string Kind, string Action, Guid? PlacementId, DateOnly TrainingDate, DateTime ExpiresAt);
public sealed record CorrectionRequestView(Guid RequestId, string Reason, DateTime RequestedAt, DateTime? ResolvedAt);
public sealed record AttendanceStudent(Guid StudentId, string Name, string StudentNumber);
public sealed record AttendanceRecordView(Guid RecordId, Guid PlacementId, string StudentName, DateOnly TrainingDate, string Status, DateTime? CheckInAt, DateTime? CheckOutAt,
    string? CorrectionReason, DateTime? CorrectedAt, CorrectionRequestView? OpenRequest);

/// <summary>
/// Attendance by QR code. A student shows an individual code from their own account (scanned by the company, single use); a company issues a shared
/// code (scanned from each intern's own account, one check-in or check-out per intern, closable by the company). Codes
/// expire after two minutes. Records are kept per placement and Amman calendar day. Days without a record are unrecorded,
/// never absent. The company records corrections with a reason and history; students request them. Attendance is stored by
/// this server and is not a signed or cross-device proof. It never adds, deducts or verifies training hours.
/// </summary>
public sealed class AttendanceService(BridgewayDbContext db)
{
    private const string NotAllowed = "You do not have access to this.";
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(120);
    public static readonly string[] Statuses = ["Present", "Absent", "Excused"];

    public async Task<Outcome<IReadOnlyList<AttendanceStudent>>> AssignedStudentsAsync(Guid actorId, CancellationToken ct)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Supervisor" })
            return Outcome<IReadOnlyList<AttendanceStudent>>.Fail(AccountFailure.Forbidden, NotAllowed);

        var students = await (from sv in db.Supervisors
                              join a in db.AcademicAssignments on sv.SupervisorId equals a.SupervisorId
                              join s in db.Students on a.StudentId equals s.StudentId
                              join u in db.UserAccounts on s.UserId equals u.UserId
                              where sv.UserId == actorId && a.EndedAt == null
                              orderby u.FullName, s.StudentNumber
                              select new AttendanceStudent(s.StudentId, u.FullName, s.StudentNumber)).ToListAsync(ct);
        return Outcome<IReadOnlyList<AttendanceStudent>>.Ok(students);
    }

    // ---- codes ----

    public async Task<Outcome<IssuedCodeView>> IssueAsync(Guid actorId, IssueCodeRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<IssuedCodeView>.Fail(AccountFailure.Forbidden, "Only the host company issues attendance codes.");
        // Individual codes are shown by the student from their own account (IssueOwnAsync) and scanned by the company, so a
        // company issues only shared codes: an individual code it issued could only be scanned by the company itself.
        if (request.Kind != "Shared") return Outcome<IssuedCodeView>.Fail(AccountFailure.Invalid, "Students show their individual code from their own account. Issue a shared code instead.");
        if (request.Action is not ("CheckIn" or "CheckOut")) return Outcome<IssuedCodeView>.Fail(AccountFailure.Invalid, "Choose check-in or check-out.");
        if (!await db.Placements.AnyAsync(p => p.CompanyId == companyId && p.Status == "Active", ct))
            return Outcome<IssuedCodeView>.Fail(AccountFailure.Invalid, "There are no active interns for a shared code.");

        return await CreateAsync(actorId, companyId, "Shared", request.Action, null, ct);
    }

    /// <summary>
    /// A student asks for their own individual code to show on their screen. The host company scans it, which is what records
    /// the attendance. Only a code for the student's own active placement is issued, and it works exactly like one the company issues.
    /// </summary>
    public async Task<Outcome<IssuedCodeView>> IssueOwnAsync(Guid actorId, string action, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<IssuedCodeView>.Fail(AccountFailure.Forbidden, "Only a student shows their own attendance code.");
        if (action is not ("CheckIn" or "CheckOut")) return Outcome<IssuedCodeView>.Fail(AccountFailure.Invalid, "Choose check-in or check-out.");
        var placement = await (from p in db.Placements join st in db.Students on p.StudentId equals st.StudentId where st.UserId == actorId && p.Status == "Active" select p).AsNoTracking().FirstOrDefaultAsync(ct);
        if (placement is null) return Outcome<IssuedCodeView>.Fail(AccountFailure.NotFound, "You have no active placement.");
        return await CreateAsync(actorId, placement.CompanyId, "Individual", action, placement.PlacementId, ct);
    }

    /// <summary>The company closes a code before it expires, for example a shared code once everyone has scanned.</summary>
    public async Task<Outcome<bool>> CloseAsync(Guid actorId, Guid sessionId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<bool>.Fail(AccountFailure.Forbidden, NotAllowed);
        var session = await db.QrSessions.FirstOrDefaultAsync(s => s.SessionId == sessionId && s.CompanyId == companyId && s.Status == "Open", ct);
        if (session is null) return Outcome<bool>.Fail(AccountFailure.NotFound, "Only the issuing company can close an open code.");
        session.Status = "Closed";
        await db.SaveChangesAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    public async Task<Outcome<IReadOnlyList<OpenCodeView>>> ListOpenCodesAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<IReadOnlyList<OpenCodeView>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var now = DateTime.UtcNow;
        var list = await db.QrSessions.AsNoTracking().Where(s => s.CompanyId == companyId && s.Status == "Open" && s.ExpiresAt > now).OrderByDescending(s => s.IssuedAt)
            .Select(s => new OpenCodeView(s.SessionId, s.Kind, s.Action, s.PlacementId, s.TrainingDate, s.ExpiresAt)).ToListAsync(ct);
        return Outcome<IReadOnlyList<OpenCodeView>>.Ok(list);
    }

    /// <summary>
    /// Scans a code. An individual code is scanned by the issuing company and can be used once. A shared code is scanned from a
    /// student's own account, once per student for that code. A day has one record: a check-in, then at most one check-out.
    /// </summary>
    public async Task<Outcome<AttendanceRecordView>> RedeemAsync(Guid actorId, RedeemCodeRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Forbidden, NotAllowed);
        byte[] token;
        try { token = Convert.FromBase64String(request.Token ?? ""); } catch (FormatException) { return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This attendance code is not valid."); }
        if (token.Length != 32) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This attendance code is not valid.");
        var hash = SHA256.HashData(token);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var session = await db.QrSessions.FirstOrDefaultAsync(s => s.TokenHash == hash, ct);
        if (session is null || session.Status != "Open") return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This attendance code is unavailable, used, closed or replaced.");
        var now = Truncate(DateTime.UtcNow);
        var today = AmmanToday(now);
        if (session.ExpiresAt <= now || session.TrainingDate != today) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This attendance code has expired.");

        Guid placementId;
        if (session.Kind == "Individual")
        {
            if (actor is not { Role: "CompanyAdmin" } || actor.OrganizationId != session.CompanyId) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Forbidden, "Only the issuing company scans an individual student code.");
            placementId = session.PlacementId!.Value;
            // The first scan wins: the code is marked used before anything else changes.
            var claimed = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE attendance.QrSession SET Status = N'Consumed' WHERE SessionId = {session.SessionId} AND Status = N'Open'", ct);
            if (claimed != 1) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This attendance code is unavailable, used, closed or replaced.");
        }
        else
        {
            if (actor.Role != "Student") return Outcome<AttendanceRecordView>.Fail(AccountFailure.Forbidden, "Shared company codes are scanned from a student account.");
            var mine = await (from p in db.Placements join s in db.Students on p.StudentId equals s.StudentId
                              where s.UserId == actorId && p.CompanyId == session.CompanyId && p.Status == "Active" select p.PlacementId).FirstOrDefaultAsync(ct);
            if (mine == Guid.Empty) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This code does not belong to one of your active placements.");
            placementId = mine;
        }
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId && p.CompanyId == session.CompanyId && p.Status == "Active" && p.StartDate <= today, ct);
        if (placement is null) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "This code does not belong to a current eligible placement.");

        var record = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.PlacementId == placementId && r.TrainingDate == today, ct);
        var checkIn = session.Action == "CheckIn";
        if ((checkIn && record?.CheckInAt is not null) || (!checkIn && (record?.CheckInAt is null || record.CheckOutAt is not null)))
            return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "Duplicate attendance, or a check-out without a check-in, is not recorded.");
        var before = record?.Status;
        if (record is null)
        {
            record = new AttendanceRecord { RecordId = Guid.NewGuid(), PlacementId = placementId, TrainingDate = today, Status = "Present" };
            db.AttendanceRecords.Add(record);
        }
        // A status the host company recorded with a reason stands: the scan adds its time, and only a new correction changes the status.
        if (record.CorrectedAt is null) record.Status = "Present";
        if (checkIn) { record.CheckInAt = now; record.CheckInSessionId = session.SessionId; record.CheckInAction = "CheckIn"; }
        else { record.CheckOutAt = now; record.CheckOutSessionId = session.SessionId; record.CheckOutAction = "CheckOut"; }
        db.Histories.Add(Entry(actorId, record.RecordId, session.Action, null, new { sessionId = session.SessionId, kind = session.Kind, before, after = record.Status }));
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            // The same day was changed at the same moment, for example by a company correction.
            db.ChangeTracker.Clear();
            return Outcome<AttendanceRecordView>.Fail(AccountFailure.Conflict, "This attendance day changed at the same time. Refresh and scan again.");
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            // A second scan of the same code for the same intern, or a second record for the same day.
            db.ChangeTracker.Clear();
            return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "Duplicate attendance is not recorded.");
        }
        return Outcome<AttendanceRecordView>.Ok((await ViewsAsync(db.AttendanceRecords.Where(r => r.RecordId == record.RecordId), ct)).Single());
    }

    // ---- corrections ----

    /// <summary>The host company records or corrects a day with a reason. The earlier values stay in History. A missing day is never inferred as absent.</summary>
    public async Task<Outcome<AttendanceRecordView>> CorrectAsync(Guid actorId, CorrectAttendanceRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } companyId }) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Forbidden, "Only the host company records corrections.");
        var reason = AccountService.Clean(request.Reason);
        if (!Statuses.Contains(request.Status) || reason.Length is 0 or > 1000) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "A correction needs a status and a reason of up to 1000 characters.");
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == request.PlacementId && p.CompanyId == companyId && p.Status == "Active", ct);
        var today = AmmanToday(DateTime.UtcNow);
        if (placement is null) return Outcome<AttendanceRecordView>.Fail(AccountFailure.NotFound, "Choose one of your active placements.");
        if (request.Date < placement.StartDate || request.Date > today) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "Choose a date from the placement's start up to today.");

        var record = await db.AttendanceRecords.FirstOrDefaultAsync(r => r.PlacementId == request.PlacementId && r.TrainingDate == request.Date, ct);
        var before = record?.Status;
        if (record is null)
        {
            record = new AttendanceRecord { RecordId = Guid.NewGuid(), PlacementId = request.PlacementId, TrainingDate = request.Date, Status = request.Status };
            db.AttendanceRecords.Add(record);
        }
        else record.Status = request.Status;
        record.CorrectedBy = actorId; record.CorrectedAt = DateTime.UtcNow; record.CorrectionReason = reason;
        db.Histories.Add(Entry(actorId, record.RecordId, "Correction", reason, new { before, after = request.Status, date = request.Date }));
        var open = await db.CorrectionRequests.Where(c => c.RecordId == record.RecordId && c.ResolvedAt == null).ToListAsync(ct);
        foreach (var c in open) { c.ResolvedAt = DateTime.UtcNow; c.ResolvedBy = actorId; }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Outcome<AttendanceRecordView>.Fail(AccountFailure.Conflict, "This attendance day changed while you were editing. Refresh and try again.");
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            // A scan created this day's record at the same moment.
            db.ChangeTracker.Clear();
            return Outcome<AttendanceRecordView>.Fail(AccountFailure.Conflict, "This attendance day changed while you were editing. Refresh and try again.");
        }
        return Outcome<AttendanceRecordView>.Ok((await ViewsAsync(db.AttendanceRecords.Where(r => r.RecordId == record.RecordId), ct)).Single());
    }

    /// <summary>A student asks the company to look at one of their recorded days again.</summary>
    public async Task<Outcome<AttendanceRecordView>> RequestCorrectionAsync(Guid actorId, Guid recordId, RequestCorrectionBody body, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var student = await db.Students.AsNoTracking().FirstAsync(s => s.UserId == actorId, ct);
        var record = await (from r in db.AttendanceRecords join p in db.Placements on r.PlacementId equals p.PlacementId
                            where r.RecordId == recordId && p.StudentId == student.StudentId select r).AsNoTracking().FirstOrDefaultAsync(ct);
        if (record is null) return Outcome<AttendanceRecordView>.Fail(AccountFailure.NotFound, "Attendance record not found.");
        var reason = AccountService.Clean(body.Reason);
        if (reason.Length is 0 or > 1000) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Invalid, "Say what should be corrected, in up to 1000 characters.");
        if (await db.CorrectionRequests.AnyAsync(c => c.RecordId == recordId && c.ResolvedAt == null, ct)) return Outcome<AttendanceRecordView>.Fail(AccountFailure.Duplicate, "You already have an open request for this day.");
        db.CorrectionRequests.Add(new CorrectionRequest { RequestId = Guid.NewGuid(), RecordId = recordId, StudentId = student.StudentId, Reason = reason });
        db.Histories.Add(Entry(actorId, recordId, "Correction requested", reason, new { }));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            db.ChangeTracker.Clear();
            return Outcome<AttendanceRecordView>.Fail(AccountFailure.Duplicate, "You already have an open request for this day.");
        }
        return Outcome<AttendanceRecordView>.Ok((await ViewsAsync(db.AttendanceRecords.Where(r => r.RecordId == recordId), ct)).Single());
    }

    // ---- reading ----

    /// <summary>A placement's attendance for the student, the host company, the assigned supervisor and the college administrator.</summary>
    public async Task<Outcome<IReadOnlyList<AttendanceRecordView>>> ListAsync(Guid actorId, Guid placementId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is null || placement is null) return Outcome<IReadOnlyList<AttendanceRecordView>>.Fail(AccountFailure.NotFound, "Placement not found.");
        var allowed = actor.Role switch
        {
            "Student" => await db.Students.AnyAsync(s => s.StudentId == placement.StudentId && s.UserId == actorId, ct),
            "CompanyAdmin" => actor.OrganizationId == placement.CompanyId,
            "CollegeAdmin" => actor.OrganizationId == placement.CollegeId,
            "Supervisor" => await (from sv in db.Supervisors join a in db.AcademicAssignments on sv.SupervisorId equals a.SupervisorId
                                   where sv.UserId == actorId && a.StudentId == placement.StudentId && a.EndedAt == null select sv.SupervisorId).AnyAsync(ct),
            _ => false
        };
        if (!allowed) return Outcome<IReadOnlyList<AttendanceRecordView>>.Fail(AccountFailure.NotFound, "Placement not found.");
        return Outcome<IReadOnlyList<AttendanceRecordView>>.Ok(await ViewsAsync(db.AttendanceRecords.Where(r => r.PlacementId == placementId), ct));
    }

    // ---- helpers ----
    private async Task<Outcome<IssuedCodeView>> CreateAsync(Guid issuedBy, Guid companyId, string kind, string action, Guid? placementId, CancellationToken ct)
    {
        var issued = Truncate(DateTime.UtcNow);
        var today = AmmanToday(issued);
        var token = RandomNumberGenerator.GetBytes(32);
        // A new code replaces the open one of the same kind, action and intern.
        var open = await db.QrSessions.Where(s => s.CompanyId == companyId && s.Kind == kind && s.Action == action && s.Status == "Open" && s.PlacementId == placementId).ToListAsync(ct);
        foreach (var old in open) old.Status = "Replaced";
        var session = new QrSession
        {
            SessionId = Guid.NewGuid(), CompanyId = companyId, PlacementId = placementId, Kind = kind, Action = action, TrainingDate = today,
            TokenHash = SHA256.HashData(token), IssuedAt = issued, ExpiresAt = issued + CodeLifetime, Status = "Open", IssuedBy = issuedBy
        };
        db.QrSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return Outcome<IssuedCodeView>.Ok(new IssuedCodeView(session.SessionId, Convert.ToBase64String(token), session.Kind, session.Action, today, session.IssuedAt, session.ExpiresAt));
    }


    private async Task<IReadOnlyList<AttendanceRecordView>> ViewsAsync(IQueryable<AttendanceRecord> query, CancellationToken ct)
    {
        var rows = await (from r in query.AsNoTracking()
                          join p in db.Placements on r.PlacementId equals p.PlacementId
                          join a in db.Applications on p.ApplicationId equals a.ApplicationId
                          orderby r.TrainingDate descending
                          select new { r, a.ProfileName }).ToListAsync(ct);
        var ids = rows.Select(x => x.r.RecordId).ToList();
        var requests = await db.CorrectionRequests.AsNoTracking().Where(c => ids.Contains(c.RecordId) && c.ResolvedAt == null).ToListAsync(ct);
        return rows.Select(x =>
        {
            var open = requests.FirstOrDefault(c => c.RecordId == x.r.RecordId);
            return new AttendanceRecordView(x.r.RecordId, x.r.PlacementId, x.ProfileName, x.r.TrainingDate, x.r.Status, x.r.CheckInAt, x.r.CheckOutAt, x.r.CorrectionReason, x.r.CorrectedAt,
                open is null ? null : new CorrectionRequestView(open.RequestId, open.Reason, open.RequestedAt, open.ResolvedAt));
        }).ToList();
    }

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private static DateTime Truncate(DateTime value) => new(value.Ticks - value.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);

    internal static DateOnly AmmanToday(DateTime utc)
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try { return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(id))); } catch (TimeZoneNotFoundException) { }
        }
        return DateOnly.FromDateTime(utc.AddHours(3));
    }

    private static History Entry(Guid actorId, Guid recordId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = "Attendance", EntityId = recordId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };
}
