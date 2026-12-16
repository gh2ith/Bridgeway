using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Identity;

/// <summary>
/// Links a Clerk user created from a Bridgeway invitation to its local account, the first time its session is seen.
/// Everything is read from Clerk's Backend API, never from the browser or the token: the account id comes from the
/// invitation's public metadata (only the backend can write it), and Clerk's verified primary email must match.
/// </summary>
public static class ClerkInvitationLink
{
    public static async Task<UserAccount?> TryLinkAsync(BridgewayDbContext db, ClerkAccounts clerk, string subject, ILogger logger, CancellationToken ct)
    {
        ClerkAccounts.InvitedUser user;
        try { user = await clerk.GetInvitedUserAsync(subject, ct); }
        catch (ClerkAccountException) { return null; }
        if (!Guid.TryParse(user.BridgewayAccountId, out var accountId) || user.VerifiedPrimaryEmail is null) return null;

        var account = await db.UserAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.UserId == accountId, ct);
        if (account is not { Status: "Active", ExternalAuthSubject: null, InvitationId: not null, InvitationRevokedAt: null }
            || !string.Equals(account.Email, user.VerifiedPrimaryEmail, StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            // Only one Clerk user can ever claim the account: the update requires the link to still be empty.
            var linked = await db.UserAccounts
                .Where(a => a.UserId == accountId && a.ExternalAuthSubject == null && a.InvitationRevokedAt == null && a.Status == "Active")
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.ExternalAuthSubject, subject), ct);
            if (linked == 0) return null;
        }
        catch (Exception ex) when (ex.GetBaseException() is SqlException { Number: 2627 or 2601 }) { return null; }

        db.Histories.Add(new History
        {
            ActorId = accountId,
            EntityType = "Account",
            EntityId = accountId,
            Action = "InvitationAccepted",
            DetailsJson = JsonSerializer.Serialize(new { role = account.Role })
        });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        if (user.ExternalId is null)
        {
            try { await clerk.SetExternalIdAsync(subject, accountId, ct); }
            catch (ClerkAccountException) { logger.LogWarning("Linked Bridgeway account {AccountId}, but Clerk did not store its external id.", accountId); }
        }
        account.ExternalAuthSubject = subject;
        return account;
    }
}
