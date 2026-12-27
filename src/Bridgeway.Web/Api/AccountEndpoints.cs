using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;

namespace Bridgeway.Web.Api;

public sealed record StatusBody(string Status);
public sealed record SupervisorBody(Guid? SupervisorId);
public sealed record PartnershipBody(string Status, string? Reason);
public sealed record LinkPartnershipsBody(Guid OrganizationId, IReadOnlyList<Guid> PartnerIds);

/// <summary>
/// Phase 1 API: accounts, directories, suspension, supervisor assignment and partnerships.
/// See docs/backend/api-contract-phase-1.md. The role policy is the first check and each service checks scope again.
/// </summary>
public static class AccountEndpoints
{
    public static void MapAccountApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(PortalPolicies.SignedIn).AddEndpointFilter<AntiforgeryFilter>();

        // organizations (Platform Admin)
        api.MapPost("/colleges", (HttpContext http, AccountService accounts, CreateOrganizationRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await accounts.CreateCollegeAsync(actor, body, ct))));
        api.MapPost("/companies", (HttpContext http, AccountService accounts, CreateOrganizationRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await accounts.CreateCompanyAsync(actor, body, ct))));
        api.MapGet("/colleges", (HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.ListOrganizationsAsync(actor, "College", ct))));
        api.MapGet("/companies", (HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.ListOrganizationsAsync(actor, "Company", ct))));
        api.MapPatch("/organizations/{id:guid}", (Guid id, HttpContext http, AccountManagementService manage, UpdateOrganizationRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.UpdateOrganizationAsync(actor, id, body, ct))));
        api.MapPut("/organizations/{id:guid}/status", (Guid id, HttpContext http, AccountManagementService manage, StatusBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.SetOrganizationStatusAsync(actor, id, body.Status, ct))));

        // people in a college (that college's administrator; Platform Admin may read)
        api.MapPost("/colleges/{collegeId:guid}/students", (Guid collegeId, HttpContext http, AccountService accounts, CreateStudentRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await accounts.CreateStudentAsync(actor, body with { CollegeId = collegeId }, ct))));
        api.MapPost("/colleges/{collegeId:guid}/supervisors", (Guid collegeId, HttpContext http, AccountService accounts, CreateSupervisorRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await accounts.CreateSupervisorAsync(actor, body with { CollegeId = collegeId }, ct))));
        api.MapPost("/colleges/{collegeId:guid}/students/import", (Guid collegeId, HttpContext http, AccountService accounts, ImportStudentsRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await accounts.ImportStudentsAsync(actor, collegeId, body, ct))))
            .WithRequestTimeout(RequestLimits.Import);
        api.MapGet("/colleges/{collegeId:guid}/students", (Guid collegeId, HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.ListStudentsAsync(actor, collegeId, ct))));
        api.MapGet("/colleges/{collegeId:guid}/supervisors", (Guid collegeId, HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.ListSupervisorsAsync(actor, collegeId, ct))));
        api.MapPatch("/accounts/{userId:guid}", (Guid userId, HttpContext http, AccountManagementService manage, UpdateAccountRequest body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.UpdateAccountAsync(actor, userId, body, ct))));
        api.MapPut("/accounts/{userId:guid}/status", (Guid userId, HttpContext http, AccountManagementService manage, StatusBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.SetAccountStatusAsync(actor, userId, body.Status, ct))));
        // Clerk invitations for people who have not set up their sign-in yet (same scope as editing the account)
        api.MapPost("/accounts/{userId:guid}/invitation", (Guid userId, HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.ResendInvitationAsync(actor, userId, ct))));
        api.MapDelete("/accounts/{userId:guid}/invitation", (Guid userId, HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.RevokeInvitationAsync(actor, userId, ct))));
        api.MapPut("/students/{studentId:guid}/supervisor", (Guid studentId, HttpContext http, AccountManagementService manage, SupervisorBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.AssignSupervisorAsync(actor, studentId, body.SupervisorId, ct))));

        // partnerships
        api.MapGet("/partnerships", (HttpContext http, AccountManagementService manage, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.ListPartnershipsAsync(actor, ct))));
        api.MapPost("/partnerships", (HttpContext http, AccountManagementService manage, LinkPartnershipsBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.LinkPartnershipsAsync(actor, body.OrganizationId, body.PartnerIds, ct))));
        api.MapPut("/partnerships/{collegeId:guid}/{companyId:guid}", (Guid collegeId, Guid companyId, HttpContext http, AccountManagementService manage, PartnershipBody body, CancellationToken ct) =>
            Act(http, async actor => ApiResults.From(await manage.SetPartnershipAsync(actor, collegeId, companyId, body.Status, body.Reason, ct))));
    }

    private static async Task<IResult> Act(HttpContext http, Func<Guid, Task<IResult>> action) =>
        ApiResults.Actor(http) is { } actor ? await action(actor) : ApiResults.NotSignedIn();
}
