using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Bridgeway.Web.Api;
using Bridgeway.Web.Pages;
using Bridgeway.Web.Data;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http.Timeouts;

var builder = WebApplication.CreateBuilder(args);
// Also support running build output without a launch profile before publishing.
builder.WebHost.UseStaticWebAssets();
builder.Services.AddRazorPages(options =>
{
    // Each portal folder is open only to its own role. The home page, sign-in, sign-out, the database
    // reference and static files stay public. There is no fallback policy: it would also block the
    // sign-in page's own files.
    foreach (var route in NotFoundModel.Routes)
        options.Conventions.AddPageRoute("/NotFound", route);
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
builder.Services.AddCourseCheckout(builder.Configuration);
builder.Services.AddAntiforgery(options => options.HeaderName = "RequestVerificationToken");
builder.Services.AddHttpClient("BridgewayChat", client => client.Timeout = Timeout.InfiniteTimeSpan);
if (builder.Environment.IsDevelopment())
    builder.Services.AddHostedService<Bridgeway.Web.Services.Chat.LocalLlmLauncher>();
builder.Services.AddHttpClient<Bridgeway.Web.Services.Training.EarlyWarningAdvisor>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.MaxResponseContentBufferSize = 64 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddRequestLimits(builder.Configuration);
var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseExceptionHandler("/Error", createScopeForErrors: true);
app.Use(async (context, next) =>
{
    var exception = context.Features.Get<IExceptionHandlerPathFeature>();
    if (exception is not null && new PathString(exception.Path).StartsWithSegments("/api"))
    {
        var unavailable = NotFoundModel.DatabaseUnavailable(exception.Error);
        await Results.Problem(statusCode: unavailable ? 503 : 500,
            title: unavailable ? "Database unavailable" : "Internal server error").ExecuteAsync(context);
        return;
    }
    await next(context);
});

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

static bool IsRecoveryAsset(PathString path) =>
    path == "/offline" || path == "/bridgeway-sw.js" ||
    path.StartsWithSegments("/page-assets/not-found") ||
    path.Value?.StartsWith("/assets/bridgeway-support-cap.", StringComparison.OrdinalIgnoreCase) == true;

app.UseRouting();
// Keep the recovery pages available even when SQL-backed authentication is down.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (app.Configuration.GetValue<bool>("Maintenance:Enabled") &&
        context.Features.Get<IStatusCodeReExecuteFeature>() is null &&
        context.Features.Get<IExceptionHandlerFeature>() is null &&
        !IsRecoveryAsset(path))
    {
        context.Response.Headers.RetryAfter = "300";
        context.Response.Headers.CacheControl = "no-store";
        if (path.StartsWithSegments("/api"))
            await Results.Problem(statusCode: 503, title: "Under maintenance").ExecuteAsync(context);
        else
        {
            context.Items[NotFoundModel.StateKey] = "/maintenance";
            context.Response.StatusCode = 503;
        }
        return;
    }
    await next(context);
});
app.UseWhen(context => context.Features.Get<IExceptionHandlerFeature>() is null &&
    context.Features.Get<IStatusCodeReExecuteFeature>() is null &&
    !IsRecoveryAsset(context.Request.Path),
    branch =>
    {
        // Bound authentication work, then partition by the verified account before authorization.
        branch.UseRequestTimeouts();
        branch.UseAuthentication();
        branch.UseRateLimiter();
    });
app.UseMiddleware<ActivityRecorder>();
app.UseAuthorization();
app.MapStaticAssets().DisableRateLimiting().DisableRequestTimeout();
app.MapRazorPages().WithStaticAssets();
app.MapAccountApi();
app.MapListingApi();
app.MapApplicationApi();
app.MapNotificationApi();
app.MapTrainingApi();
app.MapCourseApi();
app.MapCourseCheckoutApi();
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
