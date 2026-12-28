using Bridgeway.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Bridgeway.Web.Identity;

public static class BridgewayIdentityExtensions
{
    /// <summary>Password length and lockout settings. Shared so the application and its checks use the same ones.</summary>
    public const int MinimumPasswordLength = 12;
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Sign-in with ASP.NET Identity, without Identity roles: <c>core.UserAccount.Role</c> is the only
    /// place a role is stored. Passwords are stored only as hashes, never in the browser.
    /// </summary>
    public static IServiceCollection AddBridgewayIdentity(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies(o => { });
        services.AddIdentityCore<BridgewayUser>(options =>
            {
                // Length matters more than character mix. The account form already asks for 12 characters.
                options.Password.RequiredLength = MinimumPasswordLength;
                options.Password.RequiredUniqueChars = 4;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false; // No email service exists yet.
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = MaxFailedAttempts;
                options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;
            })
            .AddEntityFrameworkStores<BridgewayDbContext>()
            .AddSignInManager<BridgewaySignInManager>()
            .AddClaimsPrincipalFactory<BridgewayClaimsPrincipalFactory>();

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.Cookie.Name = "Bridgeway.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            // The local site runs over plain HTTP. Switch to Always when it is served over HTTPS.
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            // Browser requests get the shared status page. API responses stay bodyless.
            options.Events.OnRedirectToLogin = context =>
            {
                if (!SignInRoutes.Suspended(context.HttpContext))
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                SignInRoutes.HandleForbidden(context.HttpContext);
                return Task.CompletedTask;
            };
        });
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(1));
        return services;
    }
}
