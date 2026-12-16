using System.Text;
using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Applications;

public sealed record OpenTicketRequest(string Subject, string Category, string Body, Guid? PlacementId, Guid? ListingId, Guid? WeekId);
public sealed record TicketReplyRequest(string Body);
public sealed record ResolveTicketRequest(bool Confirmed);

public sealed record TicketSummary(
    Guid TicketId, string Subject, string Category, string Status, string RequesterName, string RequesterRole, string RecipientRole, string? HandlerName,
    bool WaitingForAssignment, DateTime CreatedAt, DateTime UpdatedAt, bool IsMine, bool CanReply, bool CanResolve);

public sealed record TicketEntryView(long EntryNumber, string ActorName, string ActorRole, string Kind, string? Body, string Action, string? FromStatus, string ToStatus, DateTime CreatedAt);

public sealed record TicketDetail(TicketSummary Ticket, string? Context, IReadOnlyList<TicketEntryView> Entries);

/// <summary>
/// Support tickets and their routing. A student's ticket goes to their assigned academic supervisor and waits, still In progress,
/// until one is assigned. A supervisor's ticket goes to their college administrator. A company's or a college administrator's
/// ticket goes to Platform Admin. The requester keeps their own conversations; only the receiving role manages the ticket. A
/// ticket starts In progress. The handler's reply sets it to Awaiting requester and the requester's reply sets it back to
/// In progress. There is no manual status change. The handler can resolve only after replying, with a separate confirmation. A
/// resolved ticket is closed and read-only for everyone, and a reply never reopens it. The ticket's own entries are its permanent
/// history. Every method takes the acting account's
/// id from the signed-in session.
/// </summary>
public sealed class TicketService(BridgewayDbContext db)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string ClosedMessage = "This ticket is resolved and closed.";

    // ---- opening and replying ----

    public async Task<Outcome<TicketDetail>> OpenAsync(Guid actorId, OpenTicketRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null or { Role: "PlatformAdmin" }) return Outcome<TicketDetail>.Fail(AccountFailure.Forbidden, "Platform Admin receives tickets and does not open them.");
        var subject = AccountService.Clean(request.Subject);
        var category = AccountService.Clean(request.Category);
        var body = AccountService.Clean(request.Body);
        var problem = AccountService.Text(subject, "Subject", 120) ?? AccountService.Text(category, "Category", 40) ?? AccountService.Text(body, "Message", 3000);
        if (problem is not null) return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, problem);

        // Optional context the ticket is about: it must belong to the person opening it.
        string? context = null;
        if (request.PlacementId is { } placementId)
        {
            var mine = actor.Role switch
            {
                "Student" => await (from p in db.Placements join s in db.Students on p.StudentId equals s.StudentId where p.PlacementId == placementId && s.UserId == actorId select p.PlacementId).AnyAsync(ct),
                "CompanyAdmin" => await db.Placements.AnyAsync(p => p.PlacementId == placementId && p.CompanyId == actor.OrganizationId, ct),
                "CollegeAdmin" => await db.Placements.AnyAsync(p => p.PlacementId == placementId && p.CollegeId == actor.OrganizationId, ct),
                _ => await (from p in db.Placements join a in db.AcademicAssignments on p.StudentId equals a.StudentId join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                            where p.PlacementId == placementId && sv.UserId == actorId && a.EndedAt == null select p.PlacementId).AnyAsync(ct)
            };
            if (!mine) return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, "Choose one of your own placements.");
            context = (await db.Placements.AsNoTracking().Where(p => p.PlacementId == placementId).Select(p => p.RoleTitle).FirstAsync(ct));
        }
        if (request.ListingId is { } listingId)
        {
            // A college-side account can refer to a listing its college is offered, or one its college already has
            // applications to (a company may later stop offering it there; existing applications and training stay).
            var ok = actor.Role switch
            {
                "CompanyAdmin" => await db.Listings.AnyAsync(l => l.ListingId == listingId && l.CompanyId == actor.OrganizationId, ct),
                "PlatformAdmin" => await db.Listings.AnyAsync(l => l.ListingId == listingId && l.Status == "Published", ct),
                _ => await db.Listings.AnyAsync(l => l.ListingId == listingId && l.Status == "Published"
                         && db.ListingColleges.Any(t => t.ListingId == listingId && t.CollegeId == actor.OrganizationId), ct)
                     || await db.Applications.AnyAsync(a => a.ListingId == listingId && a.CollegeId == actor.OrganizationId, ct)
            };
            if (!ok) return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, "Choose a listing you can see.");
            context = await db.Listings.AsNoTracking().Where(l => l.ListingId == listingId).Select(l => l.Title).FirstAsync(ct);
        }
        if (request.WeekId is { } weekId && request.PlacementId is { } wp && !await db.PlacementWeeks.AnyAsync(w => w.WeekId == weekId && w.PlacementId == wp, ct))
            return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, "Choose a week of that placement.");

        var ticket = new Ticket
        {
            TicketId = Guid.NewGuid(), RequesterId = actorId, Subject = subject, Category = category, Context = context is { Length: > 180 } ? context[..180] : context,
            PlacementId = request.PlacementId, ListingId = request.ListingId, WeekId = request.WeekId, Status = "In progress"
        };
        switch (actor.Role)
        {
            case "Student":
                ticket.RecipientRole = "Supervisor";
                // The assigned supervisor, or nobody yet: the ticket waits for an assignment.
                ticket.RecipientSupervisorId = await (from a in db.AcademicAssignments join s in db.Students on a.StudentId equals s.StudentId
                                                      where s.UserId == actorId && a.EndedAt == null select (Guid?)a.SupervisorId).FirstOrDefaultAsync(ct);
                break;
            case "Supervisor":
                ticket.RecipientRole = "CollegeAdmin"; ticket.RecipientOrganizationId = actor.OrganizationId;
                break;
            default:
                ticket.RecipientRole = "PlatformAdmin";
                break;
        }
        db.Tickets.Add(ticket);
        await db.SaveChangesAsync(ct);
        db.TicketEntries.Add(new TicketEntry { EntryId = Guid.NewGuid(), TicketId = ticket.TicketId, ActorId = actorId, Kind = "Message", Body = body, Action = "Opened", ToStatus = "In progress", RecipientSupervisorId = ticket.RecipientSupervisorId });
        await db.SaveChangesAsync(ct);
        return await GetAsync(actorId, ticket.TicketId, ct);
    }

    public async Task<Outcome<TicketDetail>> ReplyAsync(Guid actorId, Guid ticketId, TicketReplyRequest request, CancellationToken ct = default)
    {
        var (ticket, role, denied) = await OpenTicketAsync(actorId, ticketId, ct);
        if (ticket is null) return denied!;
        if (ticket.Status == "Resolved") return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, ClosedMessage);
        var body = AccountService.Clean(request.Body);
        var problem = AccountService.Text(body, "Reply", 3000);
        if (problem is not null) return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, problem);
        // A student's ticket that is still waiting for a supervisor cannot be answered by anyone yet.
        if (role == "Handler" && ticket.RecipientRole == "Supervisor" && ticket.RecipientSupervisorId is null) return Outcome<TicketDetail>.Fail(AccountFailure.Forbidden, NotAllowed);

        var next = role == "Handler" ? "Awaiting requester" : "In progress";
        db.TicketEntries.Add(new TicketEntry { EntryId = Guid.NewGuid(), TicketId = ticketId, ActorId = actorId, Kind = "Message", Body = body, Action = role == "Handler" ? "Replied" : "Requester replied", FromStatus = ticket.Status, ToStatus = next });
        ticket.Status = next; ticket.UpdatedAt = DateTime.UtcNow;
        return await SaveAsync(actorId, ticketId, ct);
    }

    /// <summary>The receiving handler resolves a ticket they have replied to, with a separate confirmation and no extra text. A resolved ticket is closed for good.</summary>
    public async Task<Outcome<TicketDetail>> ResolveAsync(Guid actorId, Guid ticketId, ResolveTicketRequest request, CancellationToken ct = default)
    {
        var (ticket, role, denied) = await OpenTicketAsync(actorId, ticketId, ct);
        if (ticket is null) return denied!;
        if (role != "Handler") return Outcome<TicketDetail>.Fail(AccountFailure.Forbidden, "Only the person handling a ticket can resolve it.");
        if (ticket.Status == "Resolved") return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, ClosedMessage);
        if (!request.Confirmed) return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, "Confirm that you want to resolve this ticket.");
        if (!await db.TicketEntries.AnyAsync(e => e.TicketId == ticketId && e.Kind == "Message" && e.ActorId != ticket.RequesterId, ct))
            return Outcome<TicketDetail>.Fail(AccountFailure.Invalid, "Send a reply before resolving the ticket.");
        db.TicketEntries.Add(new TicketEntry { EntryId = Guid.NewGuid(), TicketId = ticketId, ActorId = actorId, Kind = "Status", Action = "Resolved", FromStatus = ticket.Status, ToStatus = "Resolved" });
        ticket.Status = "Resolved"; ticket.ResolvedAt = DateTime.UtcNow; ticket.UpdatedAt = DateTime.UtcNow;
        return await SaveAsync(actorId, ticketId, ct);
    }

    // ---- reading ----

    /// <summary>The requester's own tickets, or a handler's inbox: only what is routed to them. Optional status filter.</summary>
    public async Task<Outcome<IReadOnlyList<TicketSummary>>> ListAsync(Guid actorId, string box, string? status, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null) return Outcome<IReadOnlyList<TicketSummary>>.Fail(AccountFailure.Forbidden, NotAllowed);
        IQueryable<Ticket> query;
        if (box == "mine") query = db.Tickets.Where(t => t.RequesterId == actorId);
        else if (box == "inbox")
        {
            var supervisorId = actor.Role == "Supervisor" ? await db.Supervisors.Where(s => s.UserId == actorId).Select(s => (Guid?)s.SupervisorId).FirstOrDefaultAsync(ct) : null;
            query = actor.Role switch
            {
                "PlatformAdmin" => db.Tickets.Where(t => t.RecipientRole == "PlatformAdmin"),
                "CollegeAdmin" => db.Tickets.Where(t => t.RecipientRole == "CollegeAdmin" && t.RecipientOrganizationId == actor.OrganizationId),
                "Supervisor" => db.Tickets.Where(t => t.RecipientRole == "Supervisor" && t.RecipientSupervisorId == supervisorId),
                _ => db.Tickets.Where(_ => false)
            };
        }
        else return Outcome<IReadOnlyList<TicketSummary>>.Fail(AccountFailure.Invalid, "Choose mine or inbox.");
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(t => t.Status == status);
        return Outcome<IReadOnlyList<TicketSummary>>.Ok(await SummariesAsync(query, actor, ct));
    }

    public async Task<Outcome<TicketDetail>> GetAsync(Guid actorId, Guid ticketId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var ticket = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.TicketId == ticketId, ct);
        if (actor is null || ticket is null || await RoleOnAsync(actor, ticket, ct) is null) return Outcome<TicketDetail>.Fail(AccountFailure.NotFound, "Ticket not found.");
        var summary = (await SummariesAsync(db.Tickets.Where(t => t.TicketId == ticketId), actor, ct)).Single();
        var entries = await (from e in db.TicketEntries.AsNoTracking() join u in db.UserAccounts on e.ActorId equals u.UserId where e.TicketId == ticketId orderby e.EntryNumber
                             select new TicketEntryView(e.EntryNumber, u.FullName, u.Role, e.Kind, e.Body, e.Action, e.FromStatus, e.ToStatus, e.CreatedAt)).ToListAsync(ct);
        return Outcome<TicketDetail>.Ok(new TicketDetail(summary, ticket.Context, entries));
    }

    /// <summary>A CSV of the tickets in the handler's own inbox. Routing applies to exports exactly as it does to the inbox.</summary>
    public async Task<Outcome<string>> ExportAsync(Guid actorId, string? status, CancellationToken ct = default)
    {
        var list = await ListAsync(actorId, "inbox", status, ct);
        if (!list.Succeeded) return Outcome<string>.Fail(list.Failure!.Value, list.Message);
        static string Cell(string? v) { v ??= ""; if (v.Length > 0 && "=+-@".Contains(v[0])) v = "'" + v; return "\"" + v.Replace("\"", "\"\"") + "\""; }
        var sb = new StringBuilder("Ticket,Subject,Category,Status,Requester,Requester role,Created,Updated\r\n");
        foreach (var t in list.Value!) sb.Append(string.Join(',', Cell(t.TicketId.ToString()), Cell(t.Subject), Cell(t.Category), Cell(t.Status), Cell(t.RequesterName), Cell(t.RequesterRole), Cell(t.CreatedAt.ToString("O")), Cell(t.UpdatedAt.ToString("O")))).Append("\r\n");
        return Outcome<string>.Ok(sb.ToString());
    }

    // ---- helpers ----

    /// <summary>"Requester", "Handler" or null for no access.</summary>
    private async Task<string?> RoleOnAsync(UserAccount actor, Ticket ticket, CancellationToken ct)
    {
        if (ticket.RequesterId == actor.UserId) return "Requester";
        return actor.Role switch
        {
            "PlatformAdmin" => ticket.RecipientRole == "PlatformAdmin" ? "Handler" : null,
            "CollegeAdmin" => ticket.RecipientRole == "CollegeAdmin" && ticket.RecipientOrganizationId == actor.OrganizationId ? "Handler" : null,
            "Supervisor" => ticket.RecipientRole == "Supervisor" && ticket.RecipientSupervisorId is { } sid && await db.Supervisors.AnyAsync(s => s.SupervisorId == sid && s.UserId == actor.UserId, ct) ? "Handler" : null,
            _ => null
        };
    }

    private async Task<(Ticket? Ticket, string? Role, Outcome<TicketDetail>? Denied)> OpenTicketAsync(Guid actorId, Guid ticketId, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.TicketId == ticketId, ct);
        var role = actor is null || ticket is null ? null : await RoleOnAsync(actor, ticket, ct);
        return role is null ? (null, null, Outcome<TicketDetail>.Fail(AccountFailure.NotFound, "Ticket not found.")) : (ticket, role, null);
    }

    private async Task<IReadOnlyList<TicketSummary>> SummariesAsync(IQueryable<Ticket> query, UserAccount viewer, CancellationToken ct)
    {
        var rows = await (from t in query.AsNoTracking() join u in db.UserAccounts on t.RequesterId equals u.UserId orderby t.UpdatedAt descending select new { t, u.FullName, u.Role }).ToListAsync(ct);
        var supervisorIds = rows.Where(r => r.t.RecipientSupervisorId != null).Select(r => r.t.RecipientSupervisorId!.Value).Distinct().ToList();
        var handlerNames = await (from s in db.Supervisors join u in db.UserAccounts on s.UserId equals u.UserId where supervisorIds.Contains(s.SupervisorId) select new { s.SupervisorId, s.UserId, u.FullName }).ToListAsync(ct);
        var result = new List<TicketSummary>();
        foreach (var r in rows)
        {
            var role = await RoleOnAsync(viewer, r.t, ct);
            var open = r.t.Status != "Resolved";
            var waiting = r.t.RecipientRole == "Supervisor" && r.t.RecipientSupervisorId is null;
            var canReply = open && role is not null && !(role == "Handler" && waiting);
            var replied = role == "Handler" && open && await db.TicketEntries.AnyAsync(e => e.TicketId == r.t.TicketId && e.Kind == "Message" && e.ActorId != r.t.RequesterId, ct);
            result.Add(new TicketSummary(r.t.TicketId, r.t.Subject, r.t.Category, r.t.Status, r.FullName, r.Role, r.t.RecipientRole,
                r.t.RecipientSupervisorId is { } sid ? handlerNames.FirstOrDefault(h => h.SupervisorId == sid)?.FullName : null, waiting, r.t.CreatedAt, r.t.UpdatedAt, r.t.RequesterId == viewer.UserId, canReply, replied));
        }
        return result;
    }

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private async Task<Outcome<TicketDetail>> SaveAsync(Guid actorId, Guid ticketId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<TicketDetail>.Fail(AccountFailure.Conflict, "This ticket changed while you were replying. Reload and try again."); }
        db.ChangeTracker.Clear();
        return await GetAsync(actorId, ticketId, ct);
    }
}
