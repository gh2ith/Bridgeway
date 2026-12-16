using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Pages.College;

public sealed class RegisterStudentModel : BridgewayPageModel
{
    public RegisterStudentModel() : base("admin-register-student") { }

    public IActionResult OnGet() => Redirect("/College/Dashboard?create=student#tab-students");
}
