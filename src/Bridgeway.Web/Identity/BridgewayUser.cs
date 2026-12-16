using Microsoft.AspNetCore.Identity;

namespace Bridgeway.Web.Identity;

/// <summary>
/// The sign-in record for one account. Its Id is the <c>core.UserAccount</c> id and its user name and
/// email match that account's email. The role and organization are never stored here: they are read
/// from <c>core.UserAccount</c> when someone signs in.
/// </summary>
public sealed class BridgewayUser : IdentityUser<Guid>
{
    /// <summary>True while the password is the temporary one an administrator set. Cleared when the person chooses their own.</summary>
    public bool MustChangePassword { get; set; }
}
