using System.Security.Claims;
using Bridgeway.Web.Data;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Pages.Account;

public sealed record SignInRequest(string? Email, string? Password, bool Remember);

public sealed class LoginModel(
    SignInManager<BridgewayUser> signIn,
    UserManager<BridgewayUser> users,
    IPasswordHasher<BridgewayUser> hasher,
    BridgewayDbContext db,
    ClerkSettings clerk) : BridgewayPageModel("login")
{
    public bool UseClerk => clerk.Enabled;

    // One message for every failure that could reveal whether an account exists.
    private const string Rejected = "Email or password is incorrect.";
    private const string LockedOut = "Too many failed attempts. Try again in 15 minutes or contact your administrator.";

    /// <summary>
    /// Someone who is already signed in goes straight to their own portal. This is also where a person
    /// lands after opening a portal that is not theirs, so there is no separate access-denied page.
    /// </summary>
    public async Task<IActionResult> OnGetAsync()
    {
        if (User.Identity?.IsAuthenticated != true) return Page();
        // An invitation link opened while another account is signed in: stay here so the page can offer to sign out
        // and then accept the invitation, instead of sending the invitee into someone else's portal.
        if (UseClerk && Request.Query.ContainsKey("__clerk_ticket")) return Page();
        if (User.HasClaim(claim => claim.Type == BridgewayClaimsPrincipalFactory.MustChangePasswordClaim)) return Redirect(SignInRoutes.ChangePassword);
        var dashboard = SignInRoutes.DashboardFor(User.FindFirstValue(ClaimTypes.Role));
        if (dashboard is not null) return Redirect(dashboard);
        // A session whose role has no portal must not bounce back here forever.
        if (!UseClerk) await signIn.SignOutAsync();
        return Page();
    }

    /// <summary>
    /// Checks the email and password and starts the session. The destination comes from the role stored
    /// on the account, not from the role card the person selected. Antiforgery is validated by Razor Pages.
    /// </summary>
    public async Task<IActionResult> OnPostSignInAsync([FromBody] SignInRequest request)
    {
        if (UseClerk) return NotFound();
        var email = (request.Email ?? "").Trim();
        var password = request.Password ?? "";
        var user = email.Length == 0 ? null : await users.FindByEmailAsync(email);
        if (user is null)
        {
            // Do the same hashing work so a missing account takes about as long as a wrong password.
            hasher.VerifyHashedPassword(new BridgewayUser(), "AQAAAAIAAYagAAAAEDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyDummyA==", password);
            return Failure(Rejected);
        }

        var result = await signIn.PasswordSignInAsync(user, password, request.Remember, lockoutOnFailure: true);
        if (result.IsLockedOut) return Failure(LockedOut);
        if (!result.Succeeded) return Failure(Rejected);

        if (user.MustChangePassword) return new JsonResult(new { ok = true, redirect = SignInRoutes.ChangePassword });
        var role = await db.UserAccounts.AsNoTracking().Where(a => a.UserId == user.Id).Select(a => a.Role).FirstAsync();
        var dashboard = SignInRoutes.DashboardFor(role);
        if (dashboard is null)
        {
            await signIn.SignOutAsync();
            return Failure(Rejected);
        }
        return new JsonResult(new { ok = true, redirect = dashboard });
    }

    public IActionResult OnGetSession()
    {
        Response.Headers.CacheControl = "no-store";
        return User.Identity?.IsAuthenticated == true ? new OkResult() : Unauthorized();
    }

    private JsonResult Failure(string message) => new(new { ok = false, message }) { StatusCode = StatusCodes.Status401Unauthorized };
}
