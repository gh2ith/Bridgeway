using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Bridgeway.Web.Api;
using Bridgeway.Web.Data;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
// Also support running build output without a launch profile before publishing.
builder.WebHost.UseStaticWebAssets();
builder.Services.AddRazorPages(options =>
{
    // Each portal folder is open only to its own role. The home page, sign-in, sign-out, the database
    // reference and static files stay public. There is no fallback policy: it would also block the
    // sign-in page's own files.
    options.Conventions.AuthorizeFolder("/Student", PortalPolicies.Student);
    options.Conventions.AuthorizeFolder("/Supervisor", PortalPolicies.Supervisor);
    options.Conventions.AuthorizeFolder("/Company", PortalPolicies.Company);
    options.Conventions.AuthorizeFolder("/College", PortalPolicies.College);
    options.Conventions.AuthorizeFolder("/Platform", PortalPolicies.Platform);
    options.Conventions.AuthorizePage("/Account/Settings", PortalPolicies.SignedIn);
});
builder.Services.AddAuthorization(PortalPolicies.Register);
// The database is registered for the backend work to come. Pages still use browser storage.
// Migrations are applied explicitly with `dotnet ef database update`, never at startup.
builder.Services.AddDbContext<BridgewayDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("BridgewayApp")));
// Account rules. Sign-in now supplies a trusted actor, but nothing exposes them over HTTP yet.
builder.Services.AddBridgewayIdentity();
builder.Services.AddBridgewayClerk(builder.Configuration, builder.Environment);
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AccountManagementService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Listings.ListingService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Applications.ApplicationService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Applications.InterviewService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Applications.MeetingService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Applications.TicketService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Training.TrainingService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Training.CompletionService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Training.AttendanceService>();
builder.Services.AddScoped<Bridgeway.Web.Services.Dashboard.DashboardService>();
builder.Services.AddAntiforgery(options => options.HeaderName = "RequestVerificationToken");
builder.Services.AddHttpClient("BridgewayChat", client => client.Timeout = TimeSpan.FromSeconds(45));
if (builder.Environment.IsDevelopment())
    builder.Services.AddHostedService<Bridgeway.Web.Services.Chat.LocalLlmLauncher>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("BridgewayChat", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

// Page requests that end without content (a missing page, for example) show the Bridgeway status page.
// API calls and form posts keep their plain status codes so scripts can read them.
app.UseStatusCodePagesWithReExecute("/not-found");
app.Use((context, next) =>
{
    var isPageRequest = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
    if (!isPageRequest || context.Request.Path.StartsWithSegments("/api"))
    {
        var statusPages = context.Features.Get<IStatusCodePagesFeature>();
        if (statusPages is not null) statusPages.Enabled = false;
    }
    return next(context);
});

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapAccountApi();
app.MapListingApi();
app.MapApplicationApi();
app.MapTrainingApi();
app.MapCompletionApi();
app.MapAttendanceApi();
app.MapMeetingApi();
app.MapTicketApi();
app.MapDashboardApi();
app.MapProfileApi();
app.MapChatApi();

// Preserve bookmarked reference URLs and query strings.
// Browsers retain the fragment when Location does not replace it.
using (var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(app.Environment.ContentRootPath, "migration-manifest.json"))))
{
    foreach (var route in manifest.RootElement.GetProperty("legacyRoutes").EnumerateObject())
    {
        var destination = route.Value.GetString()!;
        app.MapGet(route.Name, (HttpRequest request) => Results.Redirect(destination + request.QueryString));
    }
}

// Explicit allowlist: schema documents only, no credentials or database records.
string[] referenceFiles = ["README.md", "schema.sql", "procedures.sql", "validation.sql"];
app.MapGet("/Reference/Files/{fileName}", (string fileName) =>
{
    if (!referenceFiles.Contains(fileName, StringComparer.Ordinal)) return Results.NotFound();
    var path = Path.Combine(AppContext.BaseDirectory, "DatabaseReference", fileName);
    return File.Exists(path) ? Results.File(path, "text/plain; charset=utf-8", fileDownloadName: fileName) : Results.NotFound();
});

app.Run();
