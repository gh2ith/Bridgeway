using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Accounts;
using Bridgeway.Web.Services.Learning;
using Bridgeway.Web.Services.Listings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Synthetic data and a stand-in PayPal: nothing here reaches the network or the application's database.
var databaseName = "Bridgeway_Validation_Checkout_" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
var connection = $"Server=localhost;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True";
var fake = new FakePayPal();
var services = new ServiceCollection();
services.AddLogging(b => b.SetMinimumLevel(LogLevel.Critical));
services.AddDbContext<BridgewayDbContext>(o => o.UseSqlServer(connection));
services.Configure<PayPalOptions>(o => { o.ClientId = "client"; o.ClientSecret = "secret"; });
services.AddSingleton<PayPalTokenCache>();
services.AddHttpClient<PayPalClient>(c => c.BaseAddress = PayPalClient.SandboxAddress).ConfigurePrimaryHttpMessageHandler(() => fake).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
services.AddScoped<CourseCheckoutService>();
services.AddScoped<ListingService>();
await using var provider = services.BuildServiceProvider();

async Task<T> With<TService, T>(Func<TService, Task<T>> action) where TService : notnull
{
    await using var scope = provider.CreateAsyncScope();
    return await action(scope.ServiceProvider.GetRequiredService<TService>());
}
Task<T> Db<T>(Func<BridgewayDbContext, Task<T>> action) => With(action);
Task<Outcome<CheckoutStep>> Start(Guid user, Guid course, decimal amount = 17.63m) => With<CourseCheckoutService, Outcome<CheckoutStep>>(s => s.StartAsync(user, course, amount, default));
Task<Outcome<CheckoutStep>> Capture(Guid user, Guid order) => With<CourseCheckoutService, Outcome<CheckoutStep>>(s => s.CaptureAsync(user, order, default));
var failures = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}"); if (!ok) failures++; }
string State(Outcome<CheckoutStep> o) => o.Succeeded ? o.Value!.State : o.Failure.ToString()!;

try
{
    await Db(async db => { await db.Database.MigrateAsync(); return 0; });
    var college = Guid.NewGuid();
    Guid ana = Guid.NewGuid(), ben = Guid.NewGuid(), staff = Guid.NewGuid();
    await Db(async db =>
    {
        db.Organizations.Add(new Organization { OrganizationId = college, Kind = "College", Name = "Synthetic College", ReferenceCode = "SYN", RequiredHours = 120, MinimumWeeks = 8, ProgramUpdatedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        foreach (var (id, role) in new[] { (ana, "Student"), (ben, "Student"), (staff, "CollegeAdmin") })
            db.UserAccounts.Add(new UserAccount { UserId = id, OrganizationId = college, Role = role, FullName = "Synthetic " + role, Email = id.ToString("N") + "@checks.invalid", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        foreach (var id in new[] { ana, ben })
            db.Students.Add(new Student { StudentId = Guid.NewGuid(), UserId = id, CollegeId = college, StudentNumber = id.ToString("N")[..12], Faculty = "F", Department = "D", StudyYear = "3", Gpa = 3, CreatedAt = DateTime.UtcNow });
        return await db.SaveChangesAsync();
    });
    async Task<Guid> Course(decimal price = 12.5m, string currency = "JOD", string status = "Published")
    {
        var id = Guid.NewGuid();
        await Db(async db => { db.Courses.Add(new Course { CourseId = id, Slug = id.ToString("N"), Title = "Synthetic course", Category = "C", Description = "D", Price = price, Currency = currency, Status = status, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }); return await db.SaveChangesAsync(); });
        return id;
    }
    Task<int> Enrolled(Guid course) => Db(db => db.Enrollments.CountAsync(e => e.CourseId == course && e.Status == "Active"));
    Task<string> OrderStatus(Guid order) => Db(db => db.PurchaseOrders.Where(o => o.OrderId == order).Select(o => o.Status).SingleAsync());

    var a = await Course();
    var first = await Start(ana, a);
    Check("starting creates a pending order and no enrollment", State(first) == "approve" && await OrderStatus(first.Value!.OrderId!.Value) == "Pending" && await Enrolled(a) == 0);
    Check("PayPal is asked for the server's USD amount", (string?)fake.Orders[first.Value!.PayPalOrderId!].Amount == "17.63" && fake.Orders[first.Value.PayPalOrderId!].Currency == "USD");
    Check("starting again reuses the open order", (await Start(ana, a)).Value?.OrderId == first.Value.OrderId && fake.Created == 1);
    Check("another student cannot capture the order", State(await Capture(ben, first.Value.OrderId!.Value)) == "NotFound" && fake.Captures == 0);
    Check("an unapproved order is not enrolled", !(await Capture(ana, first.Value.OrderId.Value)).Succeeded && await Enrolled(a) == 0);
    fake.Orders[first.Value.PayPalOrderId!].Status = "APPROVED";
    var both = await Task.WhenAll(Capture(ana, first.Value.OrderId.Value), Capture(ana, first.Value.OrderId.Value));
    Check("two captures at once charge once and enroll once", both.All(o => State(o) == "enrolled") && fake.Captures == 1 && await Enrolled(a) == 1);
    var paid = await Db(db => db.PurchaseOrders.SingleAsync(o => o.OrderId == first.Value.OrderId));
    Check("the paid order keeps the capture reference", paid is { Status: "Paid", PaidAt: not null } && paid.ProviderPaymentId!.StartsWith("CAP"));
    Check("a paid order returns its number and amount to confirm", both.All(o => o.Value is { Amount: 17.63m } s && s.OrderId == first.Value.OrderId));
    var again = await Start(ana, a);
    Check("an enrolled student is not charged again, and no payment is confirmed", again.Value is { State: "enrolled", OrderId: null, Amount: null } && fake.Created == 1);

    Check("staff cannot buy", State(await Start(staff, a)) == "Forbidden");
    Check("a tampered or old amount is refused", State(await Start(ben, a, 0.01m)) == "Conflict" && fake.Created == 1);
    Check("an unpriced course is refused", State(await Start(ben, await Course(0, "XXX"), 0)) == "Invalid");
    Check("a free course never reaches PayPal", State(await Start(ben, await Course(0), 0)) == "Invalid" && fake.Created == 1);
    Check("a draft course is refused", State(await Start(ben, await Course(status: "Draft"))) == "NotFound");

    async Task<(Guid Course, Guid Order, FakePayPal.Entry PayPal)> Approved()
    {
        var course = await Course(); var step = (await Start(ana, course)).Value!; var entry = fake.Orders[step.PayPalOrderId!]; entry.Status = "APPROVED";
        return (course, step.OrderId!.Value, entry);
    }
    var lost = await Approved(); fake.LoseReply = true;
    Check("a lost reply does not claim success", !(await Capture(ana, lost.Order)).Succeeded && await Enrolled(lost.Course) == 0);
    var before = (fake.Created, fake.Captures);
    Check("paying again after a lost reply settles the first payment", State(await Start(ana, lost.Course)) == "enrolled" && (fake.Created, fake.Captures) == before && await Enrolled(lost.Course) == 1);

    var pending = await Approved(); fake.CaptureStatus = "PENDING";
    Check("a pending payment does not enroll", State(await Capture(ana, pending.Order)) == "processing" && await Enrolled(pending.Course) == 0);
    Check("a pending payment cannot be paid twice", State(await Start(ana, pending.Course)) == "processing");
    pending.PayPal.CaptureStatus = "COMPLETED"; fake.CaptureStatus = "COMPLETED";
    Check("a cleared payment enrolls", State(await Capture(ana, pending.Order)) == "enrolled" && await Enrolled(pending.Course) == 1);

    var declined = await Approved(); fake.Decline = true;
    Check("a declined payment fails the order", !(await Capture(ana, declined.Order)).Succeeded && await OrderStatus(declined.Order) == "Failed" && await Enrolled(declined.Course) == 0);
    Check("the student can try again after a decline", (await Start(ana, declined.Course)).Value is { State: "approve" } retry && retry.OrderId != declined.Order);

    var forged = await Approved(); forged.PayPal.Amount = "0.01"; var taken = fake.Captures;
    Check("a mismatched PayPal amount is never captured", !(await Capture(ana, forged.Order)).Succeeded && fake.Captures == taken && await Enrolled(forged.Course) == 0);
    var odd = await Approved(); fake.CaptureAmount = "0.01";
    Check("a mismatched capture does not enroll", !(await Capture(ana, odd.Order)).Succeeded && await Enrolled(odd.Course) == 0);
    var made = fake.Created;
    Check("a mismatched capture blocks a second charge", State(await Start(ana, odd.Course)) == "Conflict" && fake.Created == made);
    fake.CaptureAmount = null;

    var retired = await Approved(); taken = fake.Captures;
    await Db(db => db.Courses.Where(c => c.CourseId == retired.Course).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "Retired")));
    Check("a retired course is not charged", !(await Capture(ana, retired.Order)).Succeeded && fake.Captures == taken);

    var repriced = await Approved();
    await Db(db => db.Courses.Where(c => c.CourseId == repriced.Course).ExecuteUpdateAsync(s => s.SetProperty(c => c.Price, 20m).SetProperty(c => c.ContentRevision, 2)));
    var fresh = await Start(ana, repriced.Course, 28.20m);
    Check("a new price opens a new order and closes the old one", State(fresh) == "approve" && fresh.Value!.OrderId != repriced.Order && await OrderStatus(repriced.Order) == "Cancelled");
    Check("a closed order cannot be captured", State(await Capture(ana, repriced.Order)) == "Conflict");

    var setup = (await With<CourseCheckoutService, Outcome<CheckoutSetup>>(s => s.GetSetupAsync(ana, default))).Value!;
    Check("setup lists only payable courses and the student's own enrollments", setup.Enrolled.Count == 3 && setup.Offers.All(o => o.Amount > 0) && setup.ClientId == "client");

    var plus = setup.Plus;
    var amount = setup.Offers.Single(o => o.CourseId == plus.Id).Amount;
    Check("Plus starts inactive at 2.99 JOD", plus.ExpiresAt == null && plus.Price == 2.99m && plus.Days == 30 && amount == 4.22m);
    Check("Plus rejects a changed amount", ! (await Start(ana, plus.Id, 1m)).Succeeded);
    var purchase = (await Start(ana, plus.Id, amount)).Value!;
    fake.Orders[purchase.PayPalOrderId!].Status = "APPROVED";
    var capture = await Capture(ana, purchase.OrderId!.Value);
    var plan = (await With<CourseCheckoutService, Outcome<CheckoutSetup>>(s => s.GetSetupAsync(ana, default))).Value!.Plus;
    Check("Plus expires after 30 days without creating a course enrollment", capture.Succeeded &&
        plan.ExpiresAt > DateTime.UtcNow.AddDays(30).AddMinutes(-1) && plan.ExpiresAt <= DateTime.UtcNow.AddDays(30) && await Enrolled(plus.Id) == 0);
    Check("active membership prevents duplicate checkout", State(await Start(ana, plus.Id, amount)) == "enrolled");

    var host = Guid.NewGuid();
    var platform = Guid.NewGuid();
    var company = Guid.NewGuid();
    await Db(async db =>
    {
        db.Organizations.Add(new Organization { OrganizationId = host, Kind = "Company", Name = "Test host", ReferenceCode = "HOST", CreatedAt = DateTime.UtcNow });
        db.UserAccounts.Add(new UserAccount { UserId = platform, Role = "PlatformAdmin", FullName = "Platform", Email = "platform@checks.invalid", CreatedAt = DateTime.UtcNow });
        db.UserAccounts.Add(new UserAccount { UserId = company, OrganizationId = host, Role = "CompanyAdmin", FullName = "Company", Email = "company@checks.invalid", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        db.Partnerships.Add(new Partnership { PartnershipId = Guid.NewGuid(), CompanyId = host, CollegeId = college, CreatedBy = platform, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        foreach (var student in await db.Students.ToListAsync()) student.SkillsJson = """["SQL","Git","C#","Testing"]""";
        return await db.SaveChangesAsync();
    });
    async Task Publish(int weeks, string[] skills)
    {
        var listing = new ListingContent("Testing", "software", "Software development", "Amman", "Hybrid", "Testing SQL", 3,
            DateOnly.FromDateTime(DateTime.UtcNow).AddDays(20), skills, [], [],
            Enumerable.Range(1, weeks).Select(i => new ScheduleWeek(i, $"Testing {i}", 15)).ToList(), [college]);
        var created = await With<ListingService, Outcome<ListingView>>(s => s.CreateAsync(company, listing));
        if (!created.Succeeded) throw new Exception(created.Message);
        var result = await With<ListingService, Outcome<ListingView>>(s => s.ModerateAsync(platform, created.Value!.ListingId, new("Published", null)));
        if (!result.Succeeded) throw new Exception(result.Message);
    }
    Task<Outcome<IReadOnlyList<ListingView>>> Browse(Guid user) =>
        With<ListingService, Outcome<IReadOnlyList<ListingView>>>(s => s.ListForCollegeAsync(user, college));
    await Publish(8, ["SQL"]);
    await Publish(8, ["Git"]);
    await Publish(7, ["SQL"]);
    await Publish(8, ["Rust"]);
    var free = (await Browse(ben)).Value!;
    var premium = (await Browse(ana)).Value!;
    Check("only the top three scores are returned to free accounts", free.Count(r => r.MatchPercent.HasValue) == 3 &&
        free.Single(r => r.MatchLocked).Skills.Contains("Rust") && free.All(r => r.MissingSkills == null));
    Check("Plus unlocks scores and identifies skill gaps", premium.All(r => r.MatchPercent.HasValue) &&
        premium.Any(r => r.MissingSkills?.Contains("Rust") == true));
    Check("alerts exclude unsuitable schedules, weak matches and free accounts",
        await Db(db => db.Notifications.CountAsync(n => n.TemplateKey == "tab-opportunities" && n.RecipientId == ana)) == 2 &&
        await Db(db => db.Notifications.CountAsync(n => n.TemplateKey == "tab-opportunities" && n.RecipientId == ben)) == 0);
    await Db(db => db.PurchaseOrders.Where(o => o.OrderId == purchase.OrderId)
        .ExecuteUpdateAsync(u => u.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddDays(-32)).SetProperty(o => o.PaidAt, DateTime.UtcNow.AddDays(-31))));
    Check("expiry restores the free limit", (await Browse(ana)).Value!.Count(r => r.MatchLocked) == 1);
    Check("renewal is manual", State(await Start(ana, plus.Id, amount)) == "approve");
}
finally
{
    await Db(db => db.Database.EnsureDeletedAsync());
    Console.WriteLine($"Dropped {databaseName}.");
}
Console.WriteLine(failures == 0 ? "ALL CHECKOUT CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;

sealed class FakePayPal : HttpMessageHandler
{
    public sealed class Entry { public string Custom = "", Amount = "", Currency = "", Status = "CREATED"; public string? Capture, CaptureStatus, CaptureAmount; }
    public readonly Dictionary<string, Entry> Orders = [];
    public int Created, Captures;
    public bool LoseReply, Decline;
    public string CaptureStatus = "COMPLETED";
    public string? CaptureAmount;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.RequestUri.Host != "api-m.sandbox.paypal.com") throw new InvalidOperationException("Unexpected host.");
        if (path == "/v1/oauth2/token") return Reply(200, new JsonObject { ["access_token"] = "t", ["expires_in"] = 3600 });
        if (request.Headers.Authorization?.Parameter != "t") return Reply(401, new JsonObject());
        if (request.Headers.TryGetValues("PayPal-Request-Id", out var ids) && ids.Single().Length > 38) throw new InvalidOperationException("Request id is too long.");
        if (path == "/v2/checkout/orders")
        {
            var unit = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!["purchase_units"]![0]!;
            var id = "ORDER" + ++Created;
            Orders[id] = new Entry { Custom = (string)unit["custom_id"]!, Amount = (string)unit["amount"]!["value"]!, Currency = (string)unit["amount"]!["currency_code"]! };
            return Reply(201, Json(id));
        }
        var key = path.Split('/')[4];
        if (!Orders.TryGetValue(key, out var order)) return Reply(404, Issue("INVALID_RESOURCE_ID"));
        if (path.EndsWith("/capture"))
        {
            if (order.Capture is not null) return Reply(422, Issue("ORDER_ALREADY_CAPTURED"));
            if (order.Status != "APPROVED") return Reply(422, Issue("ORDER_NOT_APPROVED"));
            if (Decline) { Decline = false; return Reply(422, Issue("INSTRUMENT_DECLINED")); }
            order.Capture = "CAP" + ++Captures; order.CaptureStatus = CaptureStatus; order.CaptureAmount = CaptureAmount; order.Status = "COMPLETED";
            if (LoseReply) { LoseReply = false; throw new HttpRequestException("lost"); }
        }
        return Reply(200, Json(key));
    }
    private JsonObject Json(string id)
    {
        var o = Orders[id];
        JsonObject Money(string value) => new() { ["currency_code"] = o.Currency, ["value"] = value };
        var unit = new JsonObject { ["custom_id"] = o.Custom, ["amount"] = Money(o.Amount) };
        if (o.Capture is not null) unit["payments"] = new JsonObject { ["captures"] = new JsonArray(new JsonObject { ["id"] = o.Capture, ["status"] = o.CaptureStatus, ["custom_id"] = o.Custom, ["amount"] = Money(o.CaptureAmount ?? o.Amount) }) };
        return new JsonObject { ["id"] = id, ["status"] = o.Status, ["purchase_units"] = new JsonArray(unit) };
    }
    private static JsonObject Issue(string issue) => new() { ["name"] = "UNPROCESSABLE_ENTITY", ["details"] = new JsonArray(new JsonObject { ["issue"] = issue }) };
    private static HttpResponseMessage Reply(int status, JsonObject body) => new((HttpStatusCode)status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}
