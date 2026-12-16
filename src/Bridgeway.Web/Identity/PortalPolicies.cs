using Microsoft.AspNetCore.Authorization;

namespace Bridgeway.Web.Identity;

/// <summary>
/// Who may open each portal folder. The role comes from the signed-in session, which reads it from
/// <c>core.UserAccount</c>. A person still on a temporary password is held at the change-password page.
/// </summary>
public static class PortalPolicies
{
    public const string SignedIn = "Portal.SignedIn";
    public const string Student = "Portal.Student";
    public const string Supervisor = "Portal.Supervisor";
    public const string Company = "Portal.Company";
    public const string College = "Portal.College";
    public const string Platform = "Portal.Platform";

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(SignedIn, policy => policy.RequireAuthenticatedUser().RequireAssertion(NoTemporaryPassword));
        AddRole(options, Student, "Student");
        AddRole(options, Supervisor, "Supervisor");
        AddRole(options, Company, "CompanyAdmin");
        AddRole(options, College, "CollegeAdmin");
        AddRole(options, Platform, "PlatformAdmin");
    }

    private static void AddRole(AuthorizationOptions options, string policyName, string role) =>
        options.AddPolicy(policyName, policy => policy.RequireAuthenticatedUser().RequireRole(role).RequireAssertion(NoTemporaryPassword));

    private static bool NoTemporaryPassword(AuthorizationHandlerContext context) =>
        !context.User.HasClaim(claim => claim.Type == BridgewayClaimsPrincipalFactory.MustChangePasswordClaim);
}
