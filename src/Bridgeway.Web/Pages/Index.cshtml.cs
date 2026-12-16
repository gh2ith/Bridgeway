using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages;

public sealed class IndexModel : BridgewayPageModel
{
    public IndexModel() : base("home") { }

    public void OnGet() { }
}
