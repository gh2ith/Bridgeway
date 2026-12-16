using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Training;

/// <summary>
/// Ending a placement early. The college administrator ends a placement directly or decides a request; the student may ask
/// for a withdrawal or transfer and the host company for a termination or transfer; the assigned academic supervisor may add
/// a note but never decides. Ending keeps the weeks, reports and verified hours on record. Verified hours belong to the
/// placement that earned them and do not carry over to a later placement.
/// </summary>
public sealed partial class TrainingService
{
    private static readonly string[] EndTypes = ["Withdrawal", "Termination", "Transfer"];

    /// <summary>The student or the host company asks the college to end an active placement.</summary>
    public async Task<Outcome<PlacementView>> RequestEndAsync(Guid actorId, Guid placementId, RequestEndRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var placement = await db.Placements.AsNoTracking().FirstOrDefaultAsync(p => p.PlacementId == placementId, ct);
        if (actor is null || placement is null) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Placement not found.");
        var mine = actor.Role switch
        {
            "Student" => await db.Students.AnyAsync(s => s.StudentId == placement.StudentId && s.UserId == actorId, ct),
            "CompanyAdmin" => actor.OrganizationId == placement.CompanyId,
            _ => false
        };
        if (!mine) return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Placement not found.");

        string[] allowed = actor.Role == "Student" ? ["Withdrawal", "Transfer"] : ["Termination", "Transfer"];
        var type = allowed.FirstOrDefault(t => string.Equals(t, request.EndType?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (type is null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, $"Choose {allowed[0].ToLowerInvariant()} or {allowed[1].ToLowerInvariant()}.");
        var reason = AccountService.CleanOrNull(request.Reason);
        if (reason is null || reason.Length > 1500) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Give a reason of up to 1500 characters.");
        if (placement.Status != "Active") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Only an active placement can be ended.");
        if (await db.PlacementEndRequests.AnyAsync(r => r.PlacementId == placementId && r.Status == "Open", ct))
            return Outcome<PlacementView>.Fail(AccountFailure.Conflict, "A request to end this placement is already waiting for the college.");

        var row = new PlacementEndRequest
        {
            RequestId = Guid.NewGuid(), PlacementId = placementId, RequestedBy = actorId, RequesterRole = actor.Role, EndType = type, Reason = reason,
            Status = "Open", CreatedAt = DateTime.UtcNow
        };
        db.PlacementEndRequests.Add(row);
        db.Histories.Add(Entry(actorId, "Placement", placementId, "End requested", reason, new { requestId = row.RequestId, endType = type }));
        return await SaveEndRequestAsync(actorId, placementId, ct);
    }

    /// <summary>The requester withdraws their own open request.</summary>
    public async Task<Outcome<PlacementView>> CancelEndRequestAsync(Guid actorId, Guid requestId, CancellationToken ct = default)
    {
        var row = await db.PlacementEndRequests.FirstOrDefaultAsync(r => r.RequestId == requestId, ct);
        if (row is null || row.RequestedBy != actorId || await ActorAsync(actorId, ct) is null)
            return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Request not found.");
        if (row.Status != "Open") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This request has already been decided.");
        Close(row, "Cancelled", actorId, null);
        db.Histories.Add(Entry(actorId, "Placement", row.PlacementId, "End request cancelled", null, new { requestId }));
        return await SaveEndRequestAsync(actorId, row.PlacementId, ct);
    }

    /// <summary>The currently assigned academic supervisor adds or updates their note on an open request. It informs the college; it is not a decision.</summary>
    public async Task<Outcome<PlacementView>> NoteEndRequestAsync(Guid actorId, Guid requestId, EndRequestNoteRequest request, CancellationToken ct = default)
    {
        var row = await db.PlacementEndRequests.FirstOrDefaultAsync(r => r.RequestId == requestId, ct);
        if (row is null || await AssignedSupervisorAsync(actorId, row.PlacementId, ct) is null)
            return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Request not found.");
        var note = AccountService.CleanOrNull(request.Note);
        if (note is null || note.Length > 1500) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Write a note of up to 1500 characters.");
        if (row.Status != "Open") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This request has already been decided.");
        if (row.SupervisorNoteBy is { } author && author != actorId)
            return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Another supervisor's note is already on this request.");
        row.SupervisorNote = note; row.SupervisorNoteBy = actorId; row.SupervisorNoteAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, "Placement", row.PlacementId, "End request noted", note, new { requestId }));
        return await SaveEndRequestAsync(actorId, row.PlacementId, ct);
    }

    /// <summary>
    /// The student's college administrator approves or declines an open request. Approving ends the placement with the chosen
    /// type, which may differ from the one requested. Declining needs a note for the requester.
    /// </summary>
    public async Task<Outcome<PlacementView>> DecideEndRequestAsync(Guid actorId, Guid requestId, DecideEndRequest request, CancellationToken ct = default)
    {
        var row = await db.PlacementEndRequests.FirstOrDefaultAsync(r => r.RequestId == requestId, ct);
        var placement = row is null ? null : await db.Placements.FirstOrDefaultAsync(p => p.PlacementId == row.PlacementId, ct);
        if (row is null || placement is null || await ActorAsync(actorId, ct) is not { Role: "CollegeAdmin" } actor || actor.OrganizationId != placement.CollegeId)
            return Outcome<PlacementView>.Fail(AccountFailure.NotFound, "Request not found.");
        if (row.Status != "Open") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "This request has already been decided.");
        var note = AccountService.CleanOrNull(request.Note);
        if (note is { Length: > 1500 }) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Keep the note to 1500 characters.");

        switch (request.Decision?.Trim().ToLowerInvariant())
        {
            case "decline":
                if (note is null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Tell the requester why the placement continues.");
                Close(row, "Declined", actorId, note);
                db.Histories.Add(Entry(actorId, "Placement", placement.PlacementId, "End request declined", note, new { requestId }));
                break;
            case "approve":
                var type = ParseEndType(request.EndType ?? row.EndType);
                if (type is null) return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Choose withdrawal, termination or transfer.");
                if (placement.Status != "Active") return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Only an active placement can be ended.");
                Close(row, "Approved", actorId, note);
                EndPlacement(placement, type, note ?? row.Reason);
                db.Histories.Add(Entry(actorId, "Placement", placement.PlacementId, "Ended", placement.EndReason, new { requestId, endType = type }));
                break;
            default:
                return Outcome<PlacementView>.Fail(AccountFailure.Invalid, "Approve or decline the request.");
        }
        return await SaveEndRequestAsync(actorId, placement.PlacementId, ct);
    }

    /// <summary>Closes the placement's open request when it leaves Active some other way (ended directly or completed).</summary>
    internal async Task CloseOpenEndRequestAsync(Guid actorId, Guid placementId, string status, string note, CancellationToken ct)
    {
        var open = await db.PlacementEndRequests.FirstOrDefaultAsync(r => r.PlacementId == placementId && r.Status == "Open", ct);
        if (open is null) return;
        Close(open, status, actorId, note);
        db.Histories.Add(Entry(actorId, "Placement", placementId, status == "Approved" ? "End request approved" : "End request closed", note, new { requestId = open.RequestId }));
    }

    private static void Close(PlacementEndRequest row, string status, Guid actorId, string? note)
    {
        row.Status = status; row.DecidedBy = actorId; row.DecidedAt = DateTime.UtcNow; row.DecisionNote = note;
    }

    private static void EndPlacement(Placement placement, string type, string reason)
    {
        placement.Status = "Left"; placement.EndType = type; placement.EndReason = reason;
        placement.EndDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, AmmanZone()));
    }

    private static string? ParseEndType(string? value) =>
        EndTypes.FirstOrDefault(t => string.Equals(t, value?.Trim(), StringComparison.OrdinalIgnoreCase));

    private async Task<Outcome<PlacementView>> SaveEndRequestAsync(Guid actorId, Guid placementId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<PlacementView>.Fail(AccountFailure.Conflict, Changed); }
        catch (DbUpdateException failure) when (failure.InnerException?.Message.Contains("UX_PlacementEndRequest_Open", StringComparison.Ordinal) == true)
        {
            // Two requests raced past the check above; the filtered unique index kept only one.
            db.ChangeTracker.Clear();
            return Outcome<PlacementView>.Fail(AccountFailure.Conflict, "A request to end this placement is already waiting for the college.");
        }
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, placementId, ct);
    }

    /// <summary>The placement's end requests, newest first, with what this viewer may do with each.</summary>
    private async Task<List<EndRequestView>> EndRequestViewsAsync(UserAccount actor, Placement placement, bool viewerIsAssignedSupervisor, CancellationToken ct)
    {
        var rows = await db.PlacementEndRequests.AsNoTracking().Where(r => r.PlacementId == placement.PlacementId).OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        if (rows.Count == 0) return [];
        var people = rows.SelectMany(r => new[] { r.RequestedBy, r.SupervisorNoteBy, r.DecidedBy }).OfType<Guid>().Distinct().ToList();
        var names = await db.UserAccounts.AsNoTracking().Where(u => people.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName, ct);
        string? Name(Guid? id) => id is { } v && names.TryGetValue(v, out var n) ? n : null;
        return rows.Select(r =>
        {
            var open = r.Status == "Open" && placement.Status == "Active";
            return new EndRequestView(r.RequestId, r.RequesterRole, Name(r.RequestedBy) ?? "", r.EndType, r.Reason, r.Status, r.CreatedAt,
                r.SupervisorNote, Name(r.SupervisorNoteBy), r.SupervisorNoteAt, Name(r.DecidedBy), r.DecisionNote, r.DecidedAt,
                CanCancel: open && r.RequestedBy == actor.UserId,
                CanNote: open && viewerIsAssignedSupervisor && (r.SupervisorNoteBy is null || r.SupervisorNoteBy == actor.UserId),
                CanDecide: open && actor.Role == "CollegeAdmin" && actor.OrganizationId == placement.CollegeId);
        }).ToList();
    }
}
