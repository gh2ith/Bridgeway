using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages.Account;

public sealed class SettingsModel : BridgewayPageModel
{
    public SettingsModel() : base("account-settings") { }

    // The page scripts read ?role= to choose their wording, so keep it equal to the signed-in role.
    public IActionResult OnGet()
    {
        var expected = PortalRole;
        return Request.Query["role"] == expected ? Page() : RedirectToPage(new { role = expected });
    }
}
