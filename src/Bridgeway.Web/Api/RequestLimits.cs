using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;

namespace Bridgeway.Web.Api;

public static class RequestLimits
{
    public const string EarlyWarningAi = "EarlyWarningAi";
    public const string Chat = "Chat";
    public const string Upload = "Upload";
    public const string Report = "Report";
    public const string Import = "Import";
    public const string Verification = "Verification";

    public static void AddRequestLimits(this IServiceCollection services, IConfiguration config)
    {
        var limits = config.GetRequiredSection("RequestLimits");
        int Read(string key, int max)
        {
            var value = limits.GetValue<int>(key);
            if (value < 1 || value > max)
                throw new InvalidOperationException($"RequestLimits:{key} must be between 1 and {max}.");
            return value;
        }

        int PerMinute(string key) => Read($"PerMinute:{key}", 1_000_000);
        var api = PerMinute("Api");
        var pages = PerMinute("Pages");
        var login = PerMinute("Login");
        var special = new[] { Chat, Upload, Report, Verification }.ToDictionary(name => name, PerMinute);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (rejection, ct) =>
            {
                var context = rejection.HttpContext;
                if (rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
                    context.Response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                await WriteError(context, 429, "Too many requests. Please wait before trying again.", ct);
            };
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var request = context.Request;
                if (HttpMethods.IsPost(request.Method) && request.Path.Value?.TrimEnd('/').Equals("/Account/Login", StringComparison.OrdinalIgnoreCase) == true)
                    return Window("Login", Ip(context), login);
                return request.Path.StartsWithSegments("/api")
                    ? Window("Api", Caller(context), api)
                    : Window("Pages", Caller(context), pages);
            });
            options.AddPolicy(EarlyWarningAi, context => HttpMethods.IsPost(context.Request.Method)
                ? Window(EarlyWarningAi, Caller(context), special[Chat])
                : RateLimitPartition.GetNoLimiter("EarlyWarningPage"));
            // Each endpoint policy also consumes the global budget. All upload routes share one bucket.
            foreach (var (name, count) in special)
                options.AddPolicy(name, context => Window(name, name == Verification ? Ip(context) : Caller(context), count));
        });

        RequestTimeoutPolicy TimeoutFor(string name) => new()
        {
            Timeout = TimeSpan.FromSeconds(Read($"TimeoutSeconds:{name}", 3600)),
            TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
            WriteTimeoutResponse = context => WriteError(context, 504, "The request timed out. Check its status before retrying.", CancellationToken.None)
        };
        var defaultTimeout = TimeoutFor("Default");
        var timeouts = new[] { Chat, Upload, Report, Import }.ToDictionary(name => name, TimeoutFor);
        services.AddRequestTimeouts(options =>
        {
            options.DefaultPolicy = defaultTimeout;
            foreach (var (name, policy) in timeouts) options.AddPolicy(name, policy);
        });
    }

    private static string Ip(HttpContext context) => "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    private static string Caller(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true && context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } id
            ? "user:" + id : Ip(context);

    private static RateLimitPartition<string> Window(string name, string caller, int count) =>
        RateLimitPartition.GetFixedWindowLimiter(name + ":" + caller, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = count, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        });

    private static Task WriteError(HttpContext context, int status, string message, CancellationToken ct)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        // Leave page responses empty so the existing status middleware renders the branded page.
        if (!context.Request.Path.StartsWithSegments("/api") &&
            (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
            return Task.CompletedTask;
        return context.Response.WriteAsJsonAsync(new { status, code = status == 429 ? "rate_limited" : "timeout", message }, ct);
    }
}
