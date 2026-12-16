using System.Security.Claims;
using Bridgeway.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bridgeway.Web.Identity;

/// <summary>Adds the role, organization and name from <c>core.UserAccount</c> to the signed-in session.</summary>
public sealed class BridgewayClaimsPrincipalFactory(
    UserManager<BridgewayUser> userManager,
    IOptions<IdentityOptions> options,
    BridgewayDbContext db) : UserClaimsPrincipalFactory<BridgewayUser>(userManager, options)
{
    public const string OrganizationClaim = "bridgeway:organization";
    public const string FullNameClaim = "bridgeway:full-name";
    public const string MustChangePasswordClaim = "bridgeway:must-change-password";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(BridgewayUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        var account = await db.UserAccounts.AsNoTracking().FirstAsync(a => a.UserId == user.Id);
        identity.AddClaim(new Claim(ClaimTypes.Role, account.Role));
        if (!string.IsNullOrWhiteSpace(account.Email) && !identity.HasClaim(c => c.Type == ClaimTypes.Email)) identity.AddClaim(new Claim(ClaimTypes.Email, account.Email));
        identity.AddClaim(new Claim(FullNameClaim, account.FullName));
        if (account.OrganizationId is { } organizationId) identity.AddClaim(new Claim(OrganizationClaim, organizationId.ToString()));
        if (user.MustChangePassword) identity.AddClaim(new Claim(MustChangePasswordClaim, "true"));
        return identity;
    }
}
