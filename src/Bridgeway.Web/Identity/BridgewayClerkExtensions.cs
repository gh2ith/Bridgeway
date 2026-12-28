using System.Security.Claims;
using Bridgeway.Web.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Bridgeway.Web.Identity;

public sealed record ClerkSettings(bool Enabled, string Issuer, string PublishableKey, string Origin)
{
    public string UiScript => Issuer + "/npm/@clerk/ui@1/dist/ui.browser.js";
    public string ClientScript => Issuer + "/npm/@clerk/clerk-js@6/dist/clerk.browser.js";

}

public static class BridgewayClerkExtensions
{
    /// <summary>
    /// Development only: the local address this app was started on (from --urls, ASPNETCORE_URLS or the launch profile),
    /// so changing the port needs no second edit to Clerk:Origin. It comes from how the app was started, never from a
    /// request's Host header, so a caller cannot change it. Returns null when no usable local address is configured.
    /// </summary>
    private static string? OwnLocalOrigin(IConfiguration configuration)
    {
        var candidates = (configuration["urls"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(url => url.Replace("://*", "://localhost").Replace("://+", "://localhost")
                .Replace("://0.0.0.0", "://localhost").Replace("://[::]", "://localhost"))
            .Select(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null)
            .Where(uri => uri is { IsLoopback: true, Port: > 0 } && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .ToList();
        // Prefer https when the app listens on both.
        var chosen = candidates.FirstOrDefault(uri => uri!.Scheme == Uri.UriSchemeHttps) ?? candidates.FirstOrDefault();
        return chosen?.GetLeftPart(UriPartial.Authority);
    }

    private static async Task<bool> RequiresPasswordChangeAsync(BridgewayDbContext db, ClerkAccounts clerkAccounts,
        Guid userId, string subject, CancellationToken ct)
    {
        var pending = db.Users.Where(user => user.Id == userId && user.MustChangePassword);
        if (!await pending.AnyAsync(ct)) return false;

        try
        {
            if (!await clerkAccounts.HasChangedInitialPasswordAsync(subject, ct)) return true;
        }
        catch (ClerkAccountException)
        {
            // Keep the requirement if Clerk cannot confirm the reset. Retry on the next request.
            return true;
        }

        await pending.ExecuteUpdateAsync(update => update.SetProperty(user => user.MustChangePassword, false), ct);
        return false;
    }

    public static void AddBridgewayClerk(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        var settings = new ClerkSettings(
            configuration.GetValue<bool>("Clerk:Enabled"),
            (configuration["Clerk:Issuer"] ?? "").TrimEnd('/'),
            configuration["Clerk:PublishableKey"] ?? "",
            (environment.IsDevelopment() ? OwnLocalOrigin(configuration) : null) ?? (configuration["Clerk:Origin"] ?? "").TrimEnd('/'));
        services.AddSingleton(settings);
        services.AddHttpClient<ClerkAccounts>(client => ClerkAccounts.ConfigureClient(client, configuration["Clerk:SecretKey"]));
        if (!settings.Enabled) return;

        var keyPrefix = environment.IsDevelopment() ? "test" : "live";
        if (!Uri.TryCreate(settings.Issuer, UriKind.Absolute, out var issuer)
            || issuer.Scheme != Uri.UriSchemeHttps
            || issuer.GetLeftPart(UriPartial.Authority) != settings.Issuer
            || !settings.PublishableKey.StartsWith($"pk_{keyPrefix}_", StringComparison.Ordinal)
            || configuration["Clerk:SecretKey"]?.StartsWith($"sk_{keyPrefix}_", StringComparison.Ordinal) != true
            || !Uri.TryCreate(settings.Origin, UriKind.Absolute, out var origin)
            || origin.GetLeftPart(UriPartial.Authority) != settings.Origin
            || (environment.IsDevelopment() ? !origin.IsLoopback : origin.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Configure the Clerk issuer, publishable key, secret key and application origin for this environment.");

        // Development only: one extra https origin (for example a Cloudflare tunnel) whose Clerk sessions are also accepted,
        // so the local app can be signed in to from another device. Never honoured outside Development.
        var acceptedOrigins = new HashSet<string>(StringComparer.Ordinal) { settings.Origin };
        var tunnelOrigin = (configuration["Clerk:DevelopmentTunnelOrigin"] ?? "").TrimEnd('/');
        if (tunnelOrigin.Length > 0)
        {
            if (!environment.IsDevelopment())
                throw new InvalidOperationException("Clerk:DevelopmentTunnelOrigin is only allowed in Development.");
            if (!Uri.TryCreate(tunnelOrigin, UriKind.Absolute, out var tunnel)
                || tunnel.Scheme != Uri.UriSchemeHttps
                || tunnel.GetLeftPart(UriPartial.Authority) != tunnelOrigin)
                throw new InvalidOperationException("Clerk:DevelopmentTunnelOrigin must be an https origin with no path.");
            acceptedOrigins.Add(tunnelOrigin);
        }

        var encodedDomain = settings.PublishableKey[$"pk_{keyPrefix}_".Length..];
        string clerkDomain;
        try
        {
            clerkDomain = System.Text.Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(encodedDomain)).TrimEnd('$');
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("The Clerk publishable key is invalid.");
        }
        if (!string.Equals(clerkDomain, issuer.Host, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The Clerk issuer and publishable key must belong to the same instance.");

        // Clerk issues short-lived session tokens. Read the current cookie on each request and resolve roles in SQL.
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.Authority = settings.Issuer;
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = settings.Issuer,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidateIssuerSigningKey = true,
                ValidateIssuer = true,
                ValidateLifetime = true,
                ValidateAudience = false, // Clerk's standard session token has no aud. Bind it to the configured azp below.
                ClockSkew = TimeSpan.FromSeconds(5)
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    if (context.Request.Cookies.TryGetValue("__session", out var token)) context.Token = token;
                    else context.NoResult();
                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var token = context.Principal!;
                    var subject = token.FindFirstValue("sub");
                    var session = token.FindFirstValue("sid");
                    if (token.FindFirstValue("azp") is not { } party || !acceptedOrigins.Contains(party)
                        || subject is null || !subject.StartsWith("user_", StringComparison.Ordinal)
                        || session is null || !session.StartsWith("sess_", StringComparison.Ordinal)
                        || token.FindFirstValue("sts") is { } status && status != "active")
                    {
                        context.Fail("Invalid Clerk session.");
                        return;
                    }

                    var db = context.HttpContext.RequestServices.GetRequiredService<BridgewayDbContext>();
                    var clerkAccounts = context.HttpContext.RequestServices.GetRequiredService<ClerkAccounts>();
                    var account = await db.UserAccounts.AsNoTracking()
                        .SingleOrDefaultAsync(a => a.ExternalAuthSubject == subject, context.HttpContext.RequestAborted);
                    if (account is { Status: not "Active" })
                    {
                        if (account.Status == "Suspended")
                            context.HttpContext.Items[Pages.NotFoundModel.StateKey] = "/account-suspended";
                        context.Fail("Bridgeway account unavailable.");
                        return;
                    }
                    // First session after someone accepted a Bridgeway invitation: link the new Clerk user to its account.
                    account ??= await ClerkInvitationLink.TryLinkAsync(db, clerkAccounts, subject,
                        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ClerkInvitationLink)),
                        context.HttpContext.RequestAborted);
                    if (account is null || !string.Equals(account.ExternalAuthSubject, subject, StringComparison.Ordinal)
                        || SignInRoutes.DashboardFor(account.Role) is null)
                    {
                        context.Fail("Bridgeway account unavailable.");
                        return;
                    }

                    var identity = new ClaimsIdentity(JwtBearerDefaults.AuthenticationScheme);
                    identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, account.UserId.ToString()));
                    identity.AddClaim(new Claim(ClaimTypes.Name, account.FullName));
                    identity.AddClaim(new Claim(ClaimTypes.Role, account.Role));
                    if (!string.IsNullOrWhiteSpace(account.Email))
                        identity.AddClaim(new Claim(ClaimTypes.Email, account.Email));
                    identity.AddClaim(new Claim(BridgewayClaimsPrincipalFactory.FullNameClaim, account.FullName));
                    if (account.OrganizationId is { } organizationId)
                        identity.AddClaim(new Claim(BridgewayClaimsPrincipalFactory.OrganizationClaim, organizationId.ToString()));
                    if (await RequiresPasswordChangeAsync(db, clerkAccounts, account.UserId, subject, context.HttpContext.RequestAborted))
                        identity.AddClaim(new Claim(BridgewayClaimsPrincipalFactory.MustChangePasswordClaim, "true"));
                    context.Principal = new ClaimsPrincipal(identity);
                },
                OnChallenge = context =>
                {
                    if (context.AuthenticateFailure is SecurityTokenExpiredException)
                        context.HttpContext.Items[Pages.NotFoundModel.StateKey] = "/session-expired";
                    if (SignInRoutes.Suspended(context.HttpContext)) context.HandleResponse();
                    return Task.CompletedTask;
                },
                OnForbidden = context =>
                {
                    SignInRoutes.HandleForbidden(context.HttpContext);
                    return Task.CompletedTask;
                }
            };
        });
    }
}
