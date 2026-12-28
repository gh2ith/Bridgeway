using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Bridgeway.Web.Pages;

public record PageDefinition(string Key, string Title, string BodyClass, string BodyId, string Role);

// Presentation context for the page scripts. Access itself is enforced by the portal policies (see PortalPolicies).
public abstract class BridgewayPageModel(string pageKey) : PageModel
{
    private static readonly IReadOnlyDictionary<string, PageDefinition> Definitions = new Dictionary<string, PageDefinition>
    {
        ["home"] = new("home", "Bridgeway — Your Bridge to the Future", "", "page-home", ""),
        ["login"] = new("login", "Sign in — Bridgeway", "", "page-login", ""),
        ["account-settings"] = new("account-settings", "Account Settings & Security | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-account-settings", "student"),
        ["student-dashboard"] = new("student-dashboard", "Student Portal Dashboard | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-student-dashboard", "student"),
        ["student-profile"] = new("student-profile", "Student Academic Profile | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-student-profile", "student"),
        ["company-dashboard"] = new("company-dashboard", "Partner Company Portal | Bridgeway", "portal-layout dashboard-reference company-workspace platform-rework", "page-company-dashboard", "company"),
        ["company-listings"] = new("company-listings", "Internship Listings | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-company-listings", "company"),
        ["company-post-role"] = new("company-post-role", "Create an internship | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-company-post-role", "company"),
        ["company-profile"] = new("company-profile", "Company Profile Settings | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-company-profile", "company"),
        ["company-candidates"] = new("company-candidates", "Company Candidate Applications | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-company-candidates", "company"),
        ["admin-dashboard"] = new("admin-dashboard", "College Admin Portal | Bridgeway", "portal-layout dashboard-reference company-workspace portal-unified platform-rework", "page-admin-dashboard", "admin"),
        ["admin-register-student"] = new("admin-register-student", "Register New Student (Admin) | Bridgeway", "portal-layout company-workspace portal-unified platform-rework", "page-admin-register-student", "admin"),
        ["early-warning"] = new("early-warning", "Early warning | Bridgeway", "portal-layout dashboard-reference company-workspace portal-unified platform-rework", "page-supervisor-dashboard", "supervisor"),
        ["supervisor-dashboard"] = new("supervisor-dashboard", "Academic Supervisor Portal | Bridgeway", "portal-layout dashboard-reference company-workspace portal-unified platform-rework", "page-supervisor-dashboard", "supervisor"),
        ["platform-activity"] = new("platform-activity", "Audit log | Bridgeway", "portal-layout dashboard-reference company-workspace portal-unified platform-admin platform-rework", "page-platform-admin", "platform_admin"),
        ["platform-admin"] = new("platform-admin", "Platform Admin | Bridgeway", "portal-layout dashboard-reference company-workspace portal-unified platform-admin platform-rework", "page-platform-admin", "platform_admin"),
        ["database-reference"] = new("database-reference", "Database reference | Bridgeway", "", "", ""),
        ["database-reference-v3"] = new("database-reference-v3", "Compact database reference | Bridgeway", "", "", ""),
        ["change-password"] = new("change-password", "Choose a new password | Bridgeway", "", "", ""),
    };

    public PageDefinition Definition => Definitions[pageKey];
    public string PortalRole
    {
        get
        {
            if (pageKey is not ("account-settings" or "early-warning")) return Definition.Role;
            // These pages are shared across roles, so its presentation role comes from the signed-in account.
            return SignInRoutes.PresentationRole(User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value) ?? "student";
        }
    }
}
