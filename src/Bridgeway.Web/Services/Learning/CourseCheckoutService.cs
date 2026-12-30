using System.Data;
using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bridgeway.Web.Services.Learning;

/// <summary>State is "approve" (the buyer continues in PayPal), "processing" (PayPal is still clearing it) or "enrolled".
/// An enrolled step carries the order and amount only when that order was paid, so the page never confirms a payment that did not happen.</summary>
public sealed record CheckoutStep(string State, Guid? OrderId = null, string? PayPalOrderId = null, decimal? Amount = null);

public sealed record CourseOffer(Guid CourseId, int Revision, decimal Amount);

/// <summary>What the Courses tab needs to offer payment. ClientId is PayPal's public identifier; the secret never leaves the server.</summary>
public sealed record CheckoutSetup(string? ClientId, string Currency, IReadOnlyList<CourseOffer> Offers, IReadOnlyList<Guid> Enrolled, PlusOffer Plus);
public sealed record PlusOffer(Guid Id, decimal Price, int Days, int AlertThreshold, DateTime? ExpiresAt);

/// <summary>
/// One-time course purchases. The price always comes from the database, PayPal's answer is checked against the saved order,
/// and only a completed payment creates an enrollment. Enrollment never affects internship hours.
/// </summary>
public sealed class CourseCheckoutService(BridgewayDbContext db, PayPalClient paypal, IOptions<PayPalOptions> options, ILogger<CourseCheckoutService> logger)
{
    public const string Currency = "USD";
    private const string Provider = "PayPal";
    private sealed record Item(Guid CourseId, string Title, int Revision, decimal PriceJod, decimal UsdPerJod);

    public static decimal ToUsd(decimal jod, decimal rate) => decimal.Round(jod * rate, 2, MidpointRounding.AwayFromZero);

    public async Task<Outcome<CheckoutSetup>> GetSetupAsync(Guid actorId, CancellationToken ct)
    {
        var studentId = await StudentIdAsync(actorId, ct);
        if (studentId is null) return Outcome<CheckoutSetup>.Fail(AccountFailure.Forbidden, "Only students can buy courses.");
        var enrolled = await db.Enrollments.Where(e => e.StudentId == studentId && e.Status == "Active").Select(e => e.CourseId).ToListAsync(ct);
        var plus = new PlusOffer(StudentPlus.Id, StudentPlus.Price, StudentPlus.Days, StudentPlus.AlertThreshold, await StudentPlus.Expiry(db, actorId, ct));
        if (!options.Value.Enabled) return Outcome<CheckoutSetup>.Ok(new(null, Currency, [], enrolled, plus));
        var priced = await db.Courses.Where(c => c.Kind == "Course" && c.Status == "Published" && c.Currency == "JOD")
            .Select(c => new { c.CourseId, c.ContentRevision, c.Price }).ToListAsync(ct);
        var offers = priced.Select(c => new CourseOffer(c.CourseId, c.ContentRevision, ToUsd(c.Price, options.Value.UsdPerJod))).Where(c => c.Amount > 0).ToList();
        offers.Add(new CourseOffer(plus.Id, 1, ToUsd(plus.Price, options.Value.UsdPerJod)));
        return Outcome<CheckoutSetup>.Ok(new(options.Value.ClientId, Currency, offers, enrolled, plus));
    }

    /// <summary>The student sends the amount they were shown; a different current price stops the checkout.</summary>
    public Task<Outcome<CheckoutStep>> StartAsync(Guid actorId, Guid courseId, decimal shownAmount, CancellationToken ct) =>
        LockedAsync(actorId, courseId, async studentId =>
        {
            if (await EnrolledAsync(studentId, courseId, ct)) return Ok("enrolled");
            var course = courseId == StudentPlus.Id ? StudentPlus.Product : await db.Courses.AsNoTracking().SingleOrDefaultAsync(c => c.CourseId == courseId && c.Kind == "Course" && c.Status == "Published", ct);
            var total = course is null ? 0 : ToUsd(course.Price, options.Value.UsdPerJod);

            // Settle or reuse earlier attempts first, so a lost reply never leads to a second payment.
            var prefix = Prefix(courseId);
            var pending = await db.PurchaseOrders.Where(o => o.BuyerId == actorId && o.Status == "Pending" && o.CheckoutKey.StartsWith(prefix))
                .OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
            PurchaseOrder? reusable = null;
            foreach (var order in pending)
            {
                var known = await paypal.GetAsync(order.ProviderPaymentId!, ct);
                if (known?.CaptureId is not null)
                {
                    // Money may have moved: only a payment PayPal clearly refused lets the student pay again.
                    var settled = await SettleAsync(order, known, studentId, ct);
                    if (settled.Succeeded || order.Status == "Pending") return settled;
                }
                else if (reusable is null && known is { Status: "CREATED" or "APPROVED" or "PAYER_ACTION_REQUIRED" } && Matches(order, known)
                    && order.TotalAmount == total && ItemOf(order).Revision == course?.ContentRevision) reusable = order;
                else order.Status = "Cancelled";
            }
            await db.SaveChangesAsync(ct);

            if (course is null) return Fail(AccountFailure.NotFound, "This course is not available.");
            if (course.Currency != "JOD" || total <= 0) return Fail(AccountFailure.Invalid, "This course cannot be bought yet.");
            if (total != shownAmount) return Fail(AccountFailure.Conflict, "The price changed. Reload the page to see the current price.");
            if (reusable is not null) return Ok("approve", reusable.OrderId, reusable.ProviderPaymentId);

            var orderId = Guid.NewGuid();
            var created = await paypal.CreateAsync(orderId, total, Currency, course.Title, ct);
            db.PurchaseOrders.Add(new PurchaseOrder
            {
                OrderId = orderId, BuyerId = actorId, Currency = Currency, TotalAmount = total,
                CheckoutKey = prefix + orderId.ToString("N"),
                ItemsJson = JsonSerializer.Serialize(new[] { new Item(courseId, course.Title, course.ContentRevision, course.Price, options.Value.UsdPerJod) }),
                Provider = Provider, ProviderPaymentId = created.Id, CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(ct);
            return Ok("approve", orderId, created.Id);
        }, ct);

    public async Task<Outcome<CheckoutStep>> CaptureAsync(Guid actorId, Guid orderId, CancellationToken ct)
    {
        // Another student's order looks the same as a missing one.
        var found = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.OrderId == orderId && o.BuyerId == actorId, ct);
        if (found is null) return Fail(AccountFailure.NotFound, "This order was not found.");
        var courseId = ItemOf(found).CourseId;

        // Once this starts it is finished and saved, even if the browser disconnects.
        var always = CancellationToken.None;
        return await LockedAsync(actorId, courseId, async studentId =>
        {
            var order = await db.PurchaseOrders.SingleAsync(o => o.OrderId == orderId, always);
            if (order.Status == "Paid") return Paid(order);
            if (order.Status != "Pending") return Closed();
            var known = await paypal.GetAsync(order.ProviderPaymentId!, always);
            if (known is null) return Closed();
            if (known.CaptureId is null)
            {
                // Nothing has been charged yet, so these checks can still stop the payment.
                if (await EnrolledAsync(studentId, courseId, always)) return Ok("enrolled");
                if (courseId != StudentPlus.Id && !await db.Courses.AnyAsync(c => c.CourseId == courseId && c.Status == "Published", always))
                    return Fail(AccountFailure.Conflict, "This course is no longer available. You have not been charged.");
                if (!Matches(order, known)) return Closed();
                try { known = await paypal.CaptureAsync(orderId, order.ProviderPaymentId!, always); }
                catch (PayPalException error) when (error.Issue == "INSTRUMENT_DECLINED")
                {
                    return await DeclinedAsync(order, always);
                }
            }
            return await SettleAsync(order, known, studentId, always);
        }, always);
    }

    private async Task<Outcome<CheckoutStep>> SettleAsync(PurchaseOrder order, PayPalOrder result, Guid studentId, CancellationToken ct)
    {
        if (!Matches(order, result))
        {
            logger.LogError("PayPal order {PayPalOrderId} does not match purchase order {OrderId}", result.Id, order.OrderId);
            return Fail(AccountFailure.Conflict, "The payment does not match this order. Contact support before paying again.");
        }
        if (result.CaptureStatus is "DECLINED" or "FAILED") return await DeclinedAsync(order, ct);
        if (result.CaptureStatus != "COMPLETED")
        {
            if (result.CaptureStatus != "PENDING")
                logger.LogError("PayPal capture for purchase order {OrderId} is {Status}; review it by hand", order.OrderId, result.CaptureStatus);
            return Ok("processing", order.OrderId);
        }

        var item = ItemOf(order);
        order.Status = "Paid";
        order.PaidAt = DateTime.UtcNow;
        order.ProviderPaymentId = result.CaptureId; // A later refund refers to the capture, not to the PayPal order.
        if (item.CourseId == StudentPlus.Id)
        {
            await db.SaveChangesAsync(ct);
            return Paid(order);
        }
        if (await EnrolledAsync(studentId, item.CourseId, ct))
            logger.LogError("Purchase order {OrderId} was paid for a course the student already has; review it for a refund", order.OrderId);
        else
            db.Enrollments.Add(new Enrollment { EnrollmentId = Guid.NewGuid(), StudentId = studentId, CourseId = item.CourseId, OrderId = order.OrderId, CourseRevision = item.Revision, GrantedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        return Paid(order);
    }

    private async Task<Outcome<CheckoutStep>> DeclinedAsync(PurchaseOrder order, CancellationToken ct)
    {
        order.Status = "Failed";
        await db.SaveChangesAsync(ct);
        return Fail(AccountFailure.Conflict, "Payment declined. You were not charged. Try a different card or your PayPal account.");
    }

    /// <summary>One checkout step at a time per student and course, so two tabs cannot both take a payment.</summary>
    private async Task<Outcome<CheckoutStep>> LockedAsync(Guid actorId, Guid courseId, Func<Guid, Task<Outcome<CheckoutStep>>> step, CancellationToken ct)
    {
        if (!options.Value.Enabled) return Fail(AccountFailure.Conflict, "Enrollment is closed.");
        if (await StudentIdAsync(actorId, ct) is not { } studentId) return Fail(AccountFailure.Forbidden, "Only students can buy courses.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var name = $"checkout:{actorId:N}:{courseId:N}";
        var locked = new SqlParameter("@locked", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlAsync($"EXEC {locked} = sp_getapplock @Resource={name}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000", ct);
        if (locked.Value is not (int and >= 0)) return Fail(AccountFailure.Conflict, "Another payment step is still running. Try again in a moment.");
        try
        {
            var outcome = await step(studentId);
            await transaction.CommitAsync(CancellationToken.None);
            return outcome;
        }
        catch (PayPalException)
        {
            return Fail(AccountFailure.Conflict, "PayPal did not answer as expected. Choose Pay again: an earlier payment is checked first, so you are not charged twice.");
        }
    }

    private Task<Guid?> StudentIdAsync(Guid actorId, CancellationToken ct) =>
        db.Students.Where(s => s.UserId == actorId && db.UserAccounts.Any(u => u.UserId == actorId && u.Status == "Active"))
            .Select(s => (Guid?)s.StudentId).SingleOrDefaultAsync(ct);

    private Task<bool> EnrolledAsync(Guid studentId, Guid courseId, CancellationToken ct) =>
        courseId == StudentPlus.Id
            ? StudentPlus.Active(db).AnyAsync(o => db.Students.Any(s => s.StudentId == studentId && s.UserId == o.BuyerId), ct)
            : db.Enrollments.AnyAsync(e => e.StudentId == studentId && e.CourseId == courseId && e.Status == "Active", ct);

    private static bool Matches(PurchaseOrder order, PayPalOrder result) =>
        result.CustomId == order.OrderId.ToString("D") && result.Currency == order.Currency && result.Amount == order.TotalAmount;

    private static string Prefix(Guid courseId) => courseId == StudentPlus.Id ? StudentPlus.Prefix : $"course:{courseId:N}:";
    private static Item ItemOf(PurchaseOrder order) => JsonSerializer.Deserialize<Item[]>(order.ItemsJson)![0];
    private static Outcome<CheckoutStep> Ok(string state, Guid? orderId = null, string? payPalOrderId = null) => Outcome<CheckoutStep>.Ok(new(state, orderId, payPalOrderId));
    private static Outcome<CheckoutStep> Paid(PurchaseOrder order) => Outcome<CheckoutStep>.Ok(new("enrolled", order.OrderId, Amount: order.TotalAmount));
    private static Outcome<CheckoutStep> Fail(AccountFailure failure, string message) => Outcome<CheckoutStep>.Fail(failure, message);
    private static Outcome<CheckoutStep> Closed() => Fail(AccountFailure.Conflict, "This order is closed. Start again from the course.");
}
