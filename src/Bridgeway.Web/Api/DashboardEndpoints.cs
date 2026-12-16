using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Dashboard;

namespace Bridgeway.Web.Api;

/// <summary>Role-scoped dashboard figures. Read-only.</summary>
public static class DashboardEndpoints
{
    public static void MapDashboardApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn);
        api.MapGet("/dashboard/insights", async (HttpContext http, DashboardService dashboard, CancellationToken ct) =>
            ApiResults.Actor(http) is { } actor ? ApiResults.From(await dashboard.InsightsAsync(actor, ct)) : ApiResults.NotSignedIn());
    }
}
