using System.Security.Claims;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;

namespace Bridgeway.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public sealed class NotFoundModel : PageModel
{
    private sealed record Screen(int Code, string Heading, string Message);
    private static readonly Dictionary<string, Screen> Screens = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/400"] = new(400, "Bad request", "We couldn't read this request. Check the address or the information you entered."),
        ["/401"] = new(401, "Sign in required", "Sign in to your Bridgeway account to view this page."),
        ["/403"] = new(403, "Access denied", "You don't have permission to view this page."),
        ["/404"] = new(404, "Page not found", "The link may be outdated, or the page may have moved."),
        ["/405"] = new(405, "Method not allowed", "This page doesn't support that action. Open it from Bridgeway and try again."),
        ["/408"] = new(408, "Request timed out", "The request took too long. Check your connection and try again."),
        ["/429"] = new(429, "Too many requests", "You've made several requests in a short time. Wait a moment before trying again."),
        ["/500"] = new(500, "Internal server error", "Something went wrong on our end. Please try again in a moment."),
        ["/502"] = new(502, "Bad gateway", "A service Bridgeway depends on returned an invalid response. Please try again shortly."),
        ["/503"] = new(503, "Service unavailable", "Bridgeway is temporarily unavailable. Please try again in a few minutes."),
        ["/504"] = new(504, "Gateway timeout", "A service took too long to respond. Please try again shortly."),
        ["/offline"] = new(503, "You're offline", "We couldn't reach Bridgeway. Check your connection and try again."),
        ["/maintenance"] = new(503, "Under maintenance", "We're updating Bridgeway. Please check back in a few minutes."),
        ["/session-expired"] = new(401, "Session expired", "Sign in again to continue using Bridgeway."),
        ["/account-suspended"] = new(403, "Account suspended", "Contact your college or organization administrator to restore access."),
        ["/database-unavailable"] = new(503, "Database unavailable", "We can't reach the database right now. Please try again shortly."),
        ["/unexpected-error"] = new(500, "Unexpected error", "We couldn't complete your request. Please try again later.")
    };

    public static IEnumerable<string> Routes => Screens.Keys.Append("/Error");
    public static readonly object StateKey = new();
    public static bool DatabaseUnavailable(Exception? error)
    {
        // SQL connection errors can wrap a lower-level socket or Windows error.
        for (; error != null; error = error.InnerException)
            if (error is SqlException sql && (sql.IsTransient ||
                sql.Number is -2 or -1 or 2 or 26 or 40 or 53 or 64 or 233 or 258 or 4060 or 10060 or 10061 or 11001))
                return true;
        return false;
    }

    private Screen screen = Screens["/404"];
    public int Code => screen.Code;
    public string Heading => screen.Heading;
    public string Title => screen == Screens["/401"] ? "Unauthorized" : Heading;
    public string Message => screen.Message;
    public string? DashboardUrl { get; private set; }
    public bool Retry { get; private set; }
    public bool Offline => screen == Screens["/offline"];

    public void OnGet() => Describe();
    public void OnPost() => Describe();

    private void Describe()
    {
        var failure = HttpContext.Features.Get<IExceptionHandlerFeature>();
        var original = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        var path = Request.Path.Value?.TrimEnd('/') ?? "";
        if (failure is not null)
            screen = Screens[DatabaseUnavailable(failure.Error) ? "/database-unavailable" : "/500"];
        else if (original is not null)
        {
            var code = original.OriginalStatusCode;
            var state = HttpContext.Items[StateKey] as string;
            if (state != null && Screens.TryGetValue(state, out var special) && special.Code == code)
                screen = special;
            else
                screen = Screens.GetValueOrDefault($"/{code}") ?? Screens["/unexpected-error"] with { Code = code };
        }
        else if (path.Equals("/Error", StringComparison.OrdinalIgnoreCase))
            screen = Screens["/500"];
        else
            screen = Screens.GetValueOrDefault(path, Screens["/404"]);

        if (screen == Screens["/403"] || screen == Screens["/500"])
            DashboardUrl = SignInRoutes.DashboardFor(User.FindFirstValue(ClaimTypes.Role))
                ?? (Code == 403 ? SignInRoutes.Login : null);

        // Never replay a form submission.
        Retry = HttpMethods.IsGet(Request.Method) && Code is 408 or 429 or 502 or 503 or 504;
        Response.StatusCode = Code;
    }
}
