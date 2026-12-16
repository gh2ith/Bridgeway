using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages.Student;

public sealed class ProfileModel : BridgewayPageModel
{
    public ProfileModel() : base("student-profile") { }

    public void OnGet() { }
}
