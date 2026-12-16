using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Bridgeway.Web.Data;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Pages.Account;

/// <summary>
/// Where a signed-in person changes their current or temporary password.
/// </summary>
[Authorize]
public sealed class ChangePasswordModel(
    UserManager<BridgewayUser> users,
    SignInManager<BridgewayUser> signIn,
    BridgewayDbContext db,
    ClerkSettings clerk,
    ClerkAccounts clerkAccounts) : BridgewayPageModel("change-password")
{
    [BindProperty, DataType(DataType.Password)] public string CurrentPassword { get; set; } = "";
    [BindProperty, DataType(DataType.Password)] public string NewPassword { get; set; } = "";
    [BindProperty, DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";

    public bool UseClerk => clerk.Enabled;
    public bool IsTemporary { get; private set; }
    public string? Error { get; private set; }
    /// <summary>Where "Back to dashboard" goes. Null while a temporary password holds the person on this page.</summary>
    public string? Dashboard => IsTemporary ? null : SignInRoutes.DashboardFor(User.FindFirstValue(ClaimTypes.Role));
    public int MinimumLength => UseClerk ? ClerkAccounts.MinimumPasswordLength : BridgewayIdentityExtensions.MinimumPasswordLength;

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return RedirectToPage("/Account/Login");
        IsTemporary = user.MustChangePassword;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return RedirectToPage("/Account/Login");
        IsTemporary = user.MustChangePassword;
        if (NewPassword != ConfirmPassword) return Fail("The new password and its confirmation do not match.");
        if (NewPassword == CurrentPassword) return Fail("Choose a different password from your current one.");

        if (UseClerk) return await ChangeClerkPasswordAsync(user);

        var result = await users.ChangePasswordAsync(user, CurrentPassword, NewPassword);
        if (!result.Succeeded)
            return Fail(result.Errors.First().Code == "PasswordMismatch" ? "Your current password is incorrect." : result.Errors.First().Description);

        user.MustChangePassword = false;
        await users.UpdateAsync(user);
        // Start a fresh session so the change-password flag leaves the signed-in claims.
        await signIn.RefreshSignInAsync(user);
        var role = await db.UserAccounts.AsNoTracking().Where(a => a.UserId == user.Id).Select(a => a.Role).FirstAsync();
        var dashboard = SignInRoutes.DashboardFor(role);
        if (dashboard is null)
        {
            await signIn.SignOutAsync();
            return Redirect(SignInRoutes.Login);
        }
        return Redirect(dashboard);
    }

    private async Task<IActionResult> ChangeClerkPasswordAsync(BridgewayUser user)
    {
        if (NewPassword.Length is < ClerkAccounts.MinimumPasswordLength or > 72)
            return Fail($"Use {MinimumLength} to 72 characters for the new password.");
        var account = await db.UserAccounts.AsNoTracking().SingleAsync(a => a.UserId == user.Id);
        if (account.ExternalAuthSubject is not { } subject) return Fail("This account has no linked Clerk login.");
        try
        {
            if (!await clerkAccounts.VerifyPasswordAsync(subject, CurrentPassword, HttpContext.RequestAborted))
                return Fail("Your current password is incorrect.");
            await clerkAccounts.SetPasswordAsync(subject, NewPassword, CancellationToken.None);
        }
        catch (ClerkAccountException ex) { return Fail(ex.UserMessage); }
        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            var update = await users.UpdateAsync(user);
            if (!update.Succeeded)
                return Fail("Clerk changed the password. Retry this step using the new password as your current password.");
        }
        // Clerk signs out every session after a password change, so the person signs in again with the new password.
        return Redirect(SignInRoutes.Login + "?password=updated");
    }

    private PageResult Fail(string message)
    {
        Error = message;
        CurrentPassword = NewPassword = ConfirmPassword = "";
        return Page();
    }
}
