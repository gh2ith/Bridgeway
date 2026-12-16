using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages.Company;

public sealed class ApplicationsModel : BridgewayPageModel
{
    public ApplicationsModel() : base("company-candidates") { }

    public IActionResult OnGet() => Redirect("/Company/Dashboard" + Request.QueryString + "#tab-candidates");
}
