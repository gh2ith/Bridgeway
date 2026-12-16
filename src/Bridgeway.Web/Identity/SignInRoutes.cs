namespace Bridgeway.Web.Identity;

/// <summary>Where each role lands after signing in, and the presentation role the portal scripts use.</summary>
public static class SignInRoutes
{
    public const string Login = "/Account/Login";
    public const string ChangePassword = "/Account/ChangePassword";

    /// <summary>The role's dashboard, or null for a role with no portal (which must never redirect back to Login).</summary>
    public static string? DashboardFor(string? role) => role switch
    {
        "Student" => "/Student/Dashboard",
        "Supervisor" => "/Supervisor/Dashboard",
        "CompanyAdmin" => "/Company/Dashboard",
        "CollegeAdmin" => "/College/Dashboard",
        "PlatformAdmin" => "/Platform/Dashboard",
        _ => null
    };

    /// <summary>The short role name the page scripts use for display (<c>data-portal-role</c>).</summary>
    public static string? PresentationRole(string? role) => role switch
    {
        "Student" => "student",
        "Supervisor" => "supervisor",
        "CompanyAdmin" => "company",
        "CollegeAdmin" => "admin",
        "PlatformAdmin" => "platform_admin",
        _ => null
    };
}
