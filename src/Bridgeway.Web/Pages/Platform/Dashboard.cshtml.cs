using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages.Platform;

public sealed class DashboardModel : BridgewayPageModel
{
    public DashboardModel() : base("platform-admin") { }

    public void OnGet() { }
}
