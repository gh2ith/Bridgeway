using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Learning;

internal static class StudentPlus
{
    // Separate product namespace. No course or permanent enrollment is created.
    internal static readonly Guid Id = Guid.Parse("d920cf7d-f69c-48ee-84f5-f749d0ab34c9");
    internal const string Prefix = "student-plus:";
    internal const decimal Price = 2.99m;
    internal const int Days = 30;
    internal const int AlertThreshold = 70;
    internal static Course Product => new() { CourseId = Id, Title = "Student Plus", Price = Price, Currency = "JOD" };

    internal static IQueryable<PurchaseOrder> Active(BridgewayDbContext db)
    {
        var cutoff = DateTime.UtcNow.AddDays(-Days);
        return db.PurchaseOrders.Where(o => o.CheckoutKey.StartsWith(Prefix) && o.Status == "Paid" && o.PaidAt > cutoff);
    }

    internal static async Task<DateTime?> Expiry(BridgewayDbContext db, Guid buyer, CancellationToken ct)
    {
        var paid = await Active(db).Where(o => o.BuyerId == buyer).MaxAsync(o => o.PaidAt, ct);
        return paid.HasValue ? DateTime.SpecifyKind(paid.Value, DateTimeKind.Utc).AddDays(Days) : null;
    }
}
