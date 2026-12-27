using System.Security.Claims;
using Bridgeway.Web.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bridgeway.Web.Identity;

/// <summary>Refuses sign-in, and ends an existing session, for an account that is not Active.</summary>
public sealed class BridgewaySignInManager(
    UserManager<BridgewayUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<BridgewayUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<BridgewayUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<BridgewayUser> confirmation,
    BridgewayDbContext db) : SignInManager<BridgewayUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public override async Task<bool> CanSignInAsync(BridgewayUser user)
    {
        if (!await base.CanSignInAsync(user)) return false;
        var status = await db.UserAccounts.AsNoTracking().Where(a => a.UserId == user.Id).Select(a => a.Status).FirstOrDefaultAsync();
        return status == "Active";
    }

    // The security stamp check runs on every session once per validation interval, so a suspended
    // person's existing cookie stops working without waiting for it to expire.
    public override async Task<BridgewayUser?> ValidateSecurityStampAsync(ClaimsPrincipal? principal)
    {
        var user = await base.ValidateSecurityStampAsync(principal);
        if (user is null || !await base.CanSignInAsync(user)) return null;
        var status = await db.UserAccounts.AsNoTracking().Where(a => a.UserId == user.Id).Select(a => a.Status).FirstOrDefaultAsync();
        if (status == "Suspended") Context.Items[Pages.NotFoundModel.StateKey] = "/account-suspended";
        return status == "Active" ? user : null;
    }
}
