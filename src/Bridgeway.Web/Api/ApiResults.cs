using System.Security.Claims;
using Bridgeway.Web.Services.Accounts;
using Microsoft.AspNetCore.Antiforgery;

namespace Bridgeway.Web.Api;

/// <summary>Shared helpers for the JSON API: who is acting, and how a failure is reported.</summary>
public static class ApiResults
{
    /// <summary>The acting account comes only from the signed-in session, never from a request body.</summary>
    public static Guid? Actor(HttpContext context) =>
        Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static string Code(AccountFailure failure) => failure switch
    {
        AccountFailure.Invalid => "invalid",
        AccountFailure.Forbidden => "forbidden",
        AccountFailure.NotFound => "notFound",
        AccountFailure.Duplicate => "duplicate",
        AccountFailure.Conflict => "conflict",
        _ => "invalid"
    };

    public static int Status(AccountFailure failure) => failure switch
    {
        AccountFailure.Invalid => StatusCodes.Status400BadRequest,
        AccountFailure.Forbidden => StatusCodes.Status403Forbidden,
        AccountFailure.NotFound => StatusCodes.Status404NotFound,
        AccountFailure.Duplicate => StatusCodes.Status409Conflict,
        AccountFailure.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest
    };

    public static IResult Error(AccountFailure failure, string message, object? extra = null) =>
        Results.Json(extra is null ? new { code = Code(failure), message } : (object)new { code = Code(failure), message, details = extra }, statusCode: Status(failure));

    public static IResult From(AccountResult result) =>
        result.Succeeded ? Results.Ok(result.Account) : Error(result.Failure!.Value, result.Message);

    public static IResult From<T>(Outcome<T> outcome) =>
        outcome.Succeeded ? Results.Ok(outcome.Value) : Error(outcome.Failure!.Value, outcome.Message, outcome.Value);

    public static IResult NotSignedIn() => Results.Json(new { code = "forbidden", message = "Sign in to continue." }, statusCode: StatusCodes.Status401Unauthorized);
}

/// <summary>
/// JSON endpoints are not covered by the automatic form protection, so every write must send the page's
/// antiforgery token in the RequestVerificationToken header.
/// </summary>
public sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method))
        {
            try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
            catch (AntiforgeryValidationException)
            {
                return Results.Json(new { code = "invalid", message = "Your session expired. Reload the page and try again." }, statusCode: StatusCodes.Status400BadRequest);
            }
        }
        return await next(context);
    }
}
