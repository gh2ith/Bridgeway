using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages.Supervisor;

public sealed class DashboardModel : BridgewayPageModel
{
    public DashboardModel() : base("supervisor-dashboard") { }

    public void OnGet() { }
}
