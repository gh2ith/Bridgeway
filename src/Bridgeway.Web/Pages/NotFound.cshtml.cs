using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Bridgeway.Web.Pages;

// Shown when a page request ends without content (see UseStatusCodePagesWithReExecute in Program.cs).
// Keeps the original status code, so a missing page still answers 404.
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public sealed class NotFoundModel : PageModel
{
    public int Code { get; private set; } = StatusCodes.Status404NotFound;
    public string? RequestedPath { get; private set; }
    public string Title { get; private set; } = "Page not found";
    public string Heading { get; private set; } = "This bridge doesn't reach that page.";
    public string Message { get; private set; } = "The link may be old or mistyped, or the page has moved. Head back and try again from there.";

    public void OnGet() => Describe();

    public void OnPost() => Describe();

    private void Describe()
    {
        var reExecute = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        if (reExecute is not null)
        {
            Code = reExecute.OriginalStatusCode;
            RequestedPath = reExecute.OriginalPath + reExecute.OriginalQueryString;
        }

        switch (Code)
        {
            case StatusCodes.Status401Unauthorized:
            case StatusCodes.Status403Forbidden:
                Title = "No access";
                Heading = "This page is for another account.";
                Message = "You need to sign in with an account that has access to this page.";
                break;
            case StatusCodes.Status404NotFound:
                break;
            default:
                Title = "Unable to open page";
                Heading = "This page couldn't be opened.";
                Message = "Something went wrong on our side. Your browser-local records are still there. Try again in a moment.";
                break;
        }

        Response.StatusCode = Code;
    }
}
