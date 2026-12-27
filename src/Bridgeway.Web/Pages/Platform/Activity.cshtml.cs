using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Pages.Platform;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ActivityModel(BridgewayDbContext db) : PageModel
{
    public sealed record Entry(DateTime At, string Actor, string Action, Guid? Target, int Status);
    public List<Entry> Entries { get; private set; } = [];
    public List<AiDailyUsage> Days { get; private set; } = [];
    public bool Ai { get; private set; }
    public int Current { get; private set; }
    public bool More { get; private set; }
    public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public async Task OnGetAsync(bool ai, int p = 1, CancellationToken ct = default)
    {
        Ai = ai;
        Current = Math.Clamp(p, 1, 1000000);
        if (ai)
        {
            Days = await db.AiUsage.AsNoTracking().OrderByDescending(x => x.Day).ToListAsync(ct);
            return;
        }

        var events = db.Histories.Select(h => new {
            h.CreatedAt, h.ActorId, Action = h.EntityType + " / " + h.Action,
            Target = (Guid?)h.EntityId, Status = 0, Number = h.HistoryNumber
        }).Concat(db.FailedChanges.Select(f => new {
            f.CreatedAt, ActorId = (Guid?)f.ActorId, Action = f.Operation,
            Target = f.RecordId, f.Status, Number = f.Id
        }));
        var rows = from e in events
                   join a in db.UserAccounts on e.ActorId equals a.UserId into accounts
                   from actor in accounts.DefaultIfEmpty()
                   orderby e.CreatedAt descending, e.Status, e.Number descending
                   select new Entry(e.CreatedAt, actor == null ? "System" : actor.FullName + " (" + actor.Role + ")",
                       e.Action, e.Target, e.Status);
        Entries = await rows.Skip((Current - 1) * 30).Take(31).ToListAsync(ct);
        More = Entries.Count > 30;
        if (More) Entries.RemoveAt(30);
    }
}
