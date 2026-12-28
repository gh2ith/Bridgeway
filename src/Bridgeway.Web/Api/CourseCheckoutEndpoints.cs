using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Learning;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

namespace Bridgeway.Web.Api;

/// <summary>Students pay for courses through PayPal. The browser names a course or order; amounts are decided on the server.</summary>
public static class CourseCheckoutEndpoints
{
    public sealed record StartBody(Guid CourseId, decimal Amount);

    public static void AddCourseCheckout(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PayPalOptions>(configuration.GetSection("PayPal"));
        services.AddSingleton<PayPalTokenCache>();
        services.AddHttpClient<PayPalClient>(client =>
        {
            client.BaseAddress = PayPalClient.SandboxAddress;
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<CourseCheckoutService>();
        services.Configure<RateLimiterOptions>(options => options.AddPolicy("CourseCheckout", context => RateLimitPartition.GetFixedWindowLimiter(
            ApiResults.Actor(context)?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) })));
    }

    public static void MapCourseCheckoutApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/course-checkout").RequireAuthorization(PortalPolicies.Student).AddEndpointFilter<AntiforgeryFilter>();

        api.MapGet("", (HttpContext http, CourseCheckoutService checkout, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await checkout.GetSetupAsync(a, ct))));
        api.MapPost("", (HttpContext http, CourseCheckoutService checkout, StartBody body, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await checkout.StartAsync(a, body.CourseId, body.Amount, ct)))).RequireRateLimiting("CourseCheckout");
        api.MapPost("/{orderId:guid}/capture", (Guid orderId, HttpContext http, CourseCheckoutService checkout, CancellationToken ct) =>
            Act(http, async a => ApiResults.From(await checkout.CaptureAsync(a, orderId, ct)))).RequireRateLimiting("CourseCheckout");
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
