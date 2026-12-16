using System.Text.Json;
using System.Text.RegularExpressions;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Accounts;

/// <summary>Creates administrator-managed accounts and provisions their sign-in provider.</summary>
public sealed partial class AccountService(BridgewayDbContext db, UserManager<BridgewayUser> users,
    ClerkSettings? clerk = null, ClerkAccounts? clerkAccounts = null)
{
    // The program a new college starts with, copied from the browser workspace. It is an initial
    // value that the college can change later, not a rule. No weekly limit is stored as null.
    public static class InitialCollegeProgram
    {
        public const int RequiredHours = 120;
        public const int MinimumWeeks = 8;
        public static readonly int? MaximumWeeklyHours = null;
    }

    public static readonly string[] StudyYears = ["1", "2", "3", "4", "5", "6", "Graduate"];
    public static readonly string[] AcademicTitles = ["Dr.", "Prof.", "Mr.", "Ms."];

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^[+()0-9 .-]{7,30}$")]
    private static partial Regex PhonePattern();

    internal const string EmailTaken = "This login email already belongs to another account.";
    internal const string ReferenceTaken = "This organization reference ID already belongs to another organization.";
    internal const string StudentNumberTaken = "This student ID already belongs to another student.";

    public Task<AccountResult> CreateCollegeAsync(Guid actorId, CreateOrganizationRequest request, CancellationToken ct = default) =>
        CreateOrganizationAsync(actorId, "College", "CollegeAdmin", request, ct);

    public Task<AccountResult> CreateCompanyAsync(Guid actorId, CreateOrganizationRequest request, CancellationToken ct = default) =>
        CreateOrganizationAsync(actorId, "Company", "CompanyAdmin", request, ct);

    private async Task<AccountResult> CreateOrganizationAsync(Guid actorId, string kind, string adminRole, CreateOrganizationRequest request, CancellationToken ct)
    {
        var actor = await LoadActiveActorAsync(actorId, ct);
        if (actor is not { Role: "PlatformAdmin" })
            return AccountResult.Fail(AccountFailure.Forbidden, "Only Platform Admin can create college and company accounts.");

        var name = Clean(request.Name);
        var reference = Clean(request.ReferenceCode);
        var city = Clean(request.City);
        var address = Clean(request.Address);
        var phone = Clean(request.Phone);
        var website = CleanOrNull(request.Website);
        var adminName = Clean(request.AdminName);
        var adminEmail = Clean(request.AdminEmail).ToLowerInvariant();
        var adminPhone = Clean(request.AdminPhone);
        var jobTitle = Clean(request.AdminJobTitle);
        var password = request.AdminTemporaryPassword ?? "";

        var problem = First(
            Text(name, kind == "College" ? "College / university name" : "Company name", 200),
            Text(reference, "Organization reference ID", 40),
            Text(city, "City", 100),
            Text(address, "Address", 300),
            Phone(phone, "Organization phone"),
            website is null ? null : Url(website, "Website", 300),
            Text(adminName, "Administrator full name", 160),
            Email(adminEmail, "Administrator login email"),
            Phone(adminPhone, "Administrator phone"),
            Text(jobTitle, "Administrator job title", 160));
        if (problem is not null) return AccountResult.Fail(AccountFailure.Invalid, problem);
        var signIn = NewSignIn(adminEmail);
        var weak = UsesInvitations ? null : await PasswordProblemAsync(signIn, password);
        if (weak is not null) return AccountResult.Fail(AccountFailure.Invalid, weak);

        if (await db.UserAccounts.AnyAsync(u => u.Email == adminEmail, ct)) return AccountResult.Fail(AccountFailure.Duplicate, EmailTaken);
        if (await db.Organizations.AnyAsync(o => o.ReferenceCode == reference, ct)) return AccountResult.Fail(AccountFailure.Duplicate, ReferenceTaken);

        var organization = new Organization
        {
            OrganizationId = Guid.NewGuid(),
            Kind = kind,
            Name = name,
            ReferenceCode = reference,
            City = city,
            Address = address,
            Phone = phone,
            Website = website,
            Status = "Active"
        };
        if (kind == "College")
        {
            organization.RequiredHours = InitialCollegeProgram.RequiredHours;
            organization.MinimumWeeks = InitialCollegeProgram.MinimumWeeks;
            organization.MaximumWeeklyHours = InitialCollegeProgram.MaximumWeeklyHours;
            organization.ProgramUpdatedAt = DateTime.UtcNow;
        }
        var admin = NewUser(organization.OrganizationId, adminRole, adminName, adminEmail, adminPhone, jobTitle, actor.UserId);
        signIn.Id = admin.UserId;

        return await SaveAsync(
            parents: [organization, admin],
            children: [AccountHistory(actor.UserId, admin.UserId, adminRole, organization.OrganizationId)],
            created: new CreatedAccount(admin.UserId, organization.OrganizationId, organization.OrganizationId, null),
            signIn, password, ct);
    }

    public async Task<AccountResult> CreateSupervisorAsync(Guid actorId, CreateSupervisorRequest request, CancellationToken ct = default)
    {
        var denied = await RequireCollegeAdminAsync(actorId, request.CollegeId, ct);
        if (denied.Actor is null) return denied.Failure!;
        var actor = denied.Actor;

        var name = Clean(request.FullName);
        var email = Clean(request.Email).ToLowerInvariant();
        var phone = Clean(request.Phone);
        var faculty = Clean(request.Faculty);
        var department = Clean(request.Department);
        var title = Clean(request.AcademicTitle);
        var password = request.TemporaryPassword ?? "";

        var problem = First(
            Text(name, "Full name", 160),
            Email(email, "Institutional email"),
            Phone(phone, "Phone number"),
            Text(faculty, "Faculty / college", 160),
            Text(department, "Department / major", 160),
            AcademicTitles.Contains(title) ? null : "Choose an academic title.");
        if (problem is not null) return AccountResult.Fail(AccountFailure.Invalid, problem);
        var signIn = NewSignIn(email);
        var weak = UsesInvitations ? null : await PasswordProblemAsync(signIn, password);
        if (weak is not null) return AccountResult.Fail(AccountFailure.Invalid, weak);

        if (await db.UserAccounts.AnyAsync(u => u.Email == email, ct)) return AccountResult.Fail(AccountFailure.Duplicate, EmailTaken);

        var user = NewUser(request.CollegeId, "Supervisor", name, email, phone, null, actor.UserId);
        signIn.Id = user.UserId;
        var supervisor = new Supervisor
        {
            SupervisorId = Guid.NewGuid(),
            UserId = user.UserId,
            CollegeId = request.CollegeId,
            // Staff IDs are generated, never typed. The shape matches the browser workspace.
            StaffNumber = $"SUP-{Guid.NewGuid()}",
            AcademicTitle = title,
            Faculty = faculty,
            Department = department
        };

        return await SaveAsync(
            parents: [user],
            children: [supervisor, AccountHistory(actor.UserId, user.UserId, "Supervisor", request.CollegeId)],
            created: new CreatedAccount(user.UserId, request.CollegeId, supervisor.SupervisorId, supervisor.StaffNumber),
            signIn, password, ct);
    }

    public async Task<AccountResult> CreateStudentAsync(Guid actorId, CreateStudentRequest request, CancellationToken ct = default)
    {
        var denied = await RequireCollegeAdminAsync(actorId, request.CollegeId, ct);
        if (denied.Actor is null) return denied.Failure!;
        var actor = denied.Actor;

        var name = Clean(request.FullName);
        var number = Clean(request.StudentNumber);
        var email = Clean(request.Email).ToLowerInvariant();
        var phone = Clean(request.Phone);
        var faculty = Clean(request.Faculty);
        var department = Clean(request.Department);
        var year = Clean(request.StudyYear);
        var password = request.TemporaryPassword ?? "";

        var problem = First(
            Text(name, "Full name", 160),
            Text(number, "Student ID", 40),
            Email(email, "Institutional email"),
            Phone(phone, "Phone number"),
            Text(faculty, "Faculty / college", 160),
            Text(department, "Department / major", 160),
            StudyYears.Contains(year) ? null : "Choose the year of study.",
            request.Gpa is >= 0m and <= 4m && decimal.Round(request.Gpa, 2) == request.Gpa ? null : "Enter a GPA from 0 to 4 with at most two decimals.");
        if (problem is not null) return AccountResult.Fail(AccountFailure.Invalid, problem);
        var signIn = NewSignIn(email);
        var weak = UsesInvitations ? null : await PasswordProblemAsync(signIn, password);
        if (weak is not null) return AccountResult.Fail(AccountFailure.Invalid, weak);

        if (await db.UserAccounts.AnyAsync(u => u.Email == email, ct)) return AccountResult.Fail(AccountFailure.Duplicate, EmailTaken);
        if (await db.Students.AnyAsync(s => s.CollegeId == request.CollegeId && s.StudentNumber == number, ct)) return AccountResult.Fail(AccountFailure.Duplicate, StudentNumberTaken);

        if (request.SupervisorId is { } supervisorId)
        {
            // The supervisor must be an active supervisor of this same college.
            var usable = await (from s in db.Supervisors
                                join u in db.UserAccounts on s.UserId equals u.UserId
                                where s.SupervisorId == supervisorId && s.CollegeId == request.CollegeId && u.Status == "Active"
                                select s.SupervisorId).AnyAsync(ct);
            if (!usable) return AccountResult.Fail(AccountFailure.NotFound, "Choose an active academic supervisor from this college.");
        }

        var user = NewUser(request.CollegeId, "Student", name, email, phone, null, actor.UserId);
        signIn.Id = user.UserId;
        var student = new Student
        {
            StudentId = Guid.NewGuid(),
            UserId = user.UserId,
            CollegeId = request.CollegeId,
            StudentNumber = number,
            Faculty = faculty,
            Department = department,
            StudyYear = year,
            Gpa = request.Gpa
        };
        var children = new List<object> { student, AccountHistory(actor.UserId, user.UserId, "Student", request.CollegeId) };
        if (request.SupervisorId is { } assigned)
        {
            // Assigning a supervisor is academic only. It never accepts an application or starts training.
            var assignment = new AcademicAssignment
            {
                AssignmentId = Guid.NewGuid(),
                StudentId = student.StudentId,
                SupervisorId = assigned,
                CollegeId = request.CollegeId,
                CreatedBy = actor.UserId
            };
            children.Add(assignment);
            children.Add(new History
            {
                ActorId = actor.UserId,
                EntityType = "Assignment",
                EntityId = assignment.AssignmentId,
                Action = "Assigned",
                DetailsJson = JsonSerializer.Serialize(new { studentId = student.StudentId, supervisorId = assigned })
            });
        }

        return await SaveAsync(
            parents: [user],
            children: children,
            created: new CreatedAccount(user.UserId, request.CollegeId, student.StudentId, null),
            signIn, password, ct);
    }

    // ---- shared steps ----

    private async Task<UserAccount?> LoadActiveActorAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId, ct);
        return actor is { Status: "Active" } ? actor : null;
    }

    private async Task<(UserAccount? Actor, AccountResult? Failure)> RequireCollegeAdminAsync(Guid actorId, Guid collegeId, CancellationToken ct)
    {
        var actor = await LoadActiveActorAsync(actorId, ct);
        if (actor is not { Role: "CollegeAdmin" } || actor.OrganizationId != collegeId)
            return (null, AccountResult.Fail(AccountFailure.Forbidden, "Only an administrator of this college can create its student and supervisor accounts."));
        var collegeExists = await db.Organizations.AnyAsync(o => o.OrganizationId == collegeId && o.Kind == "College", ct);
        return collegeExists ? (actor, null) : (null, AccountResult.Fail(AccountFailure.NotFound, "College not found."));
    }

    private static UserAccount NewUser(Guid organizationId, string role, string name, string email, string phone, string? jobTitle, Guid createdBy) => new()
    {
        UserId = Guid.NewGuid(),
        OrganizationId = organizationId,
        Role = role,
        FullName = name,
        Email = email,
        Phone = phone,
        JobTitle = jobTitle,
        Status = "Active",
        CreatedBy = createdBy
    };

    /// <summary>
    /// With Clerk, a new account gets a Clerk invitation: the person chooses their own password from the emailed link,
    /// so there is no temporary password to replace. Without Clerk (the legacy profile) the typed temporary password stays.
    /// </summary>
    private bool UsesInvitations => clerk?.Enabled == true;

    private string InvitationRedirectUrl => clerk!.Origin + SignInRoutes.Login;

    private BridgewayUser NewSignIn(string email) => new()
    {
        UserName = email,
        Email = email,
        MustChangePassword = !UsesInvitations
    };

    /// <summary>Applies the password rules before anything is saved, so the person sees a clear message.</summary>
    private async Task<string?> PasswordProblemAsync(BridgewayUser signIn, string password)
    {
        if (password.Length == 0) return "Temporary password is required.";
        if (clerk?.Enabled == true && password.Length is < ClerkAccounts.MinimumPasswordLength or > 72)
            return $"Use a temporary password between {ClerkAccounts.MinimumPasswordLength} and 72 characters.";
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, signIn, password);
            if (!result.Succeeded) return result.Errors.First().Description;
        }
        return null;
    }

    private static History AccountHistory(Guid actorId, Guid userId, string role, Guid organizationId) => new()
    {
        ActorId = actorId,
        EntityType = "Account",
        EntityId = userId,
        Action = "Created",
        DetailsJson = JsonSerializer.Serialize(new { role, organizationId })
    };

    private async Task<AccountResult> SaveAsync(object[] parents, IEnumerable<object> children, CreatedAccount created, BridgewayUser signIn, string password, CancellationToken ct)
    {
        var attempted = new List<UserAccount>();
        var commitStarted = false;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.AddRange(parents);
            await db.SaveChangesAsync(ct);
            db.AddRange(children);
            await db.SaveChangesAsync(ct);

            var signInResult = await ProvisionSignInAsync(parents.OfType<UserAccount>().Single(), signIn, password, attempted, ct);
            if (!signInResult.Succeeded)
                return AccountResult.Fail(AccountFailure.Invalid, signInResult.Errors.First().Description);
            await db.SaveChangesAsync(ct);
            commitStarted = true;
            await transaction.CommitAsync(CancellationToken.None);
            return AccountResult.Success(created);
        }
        catch (ClerkAccountException ex)
        {
            return AccountResult.Fail(ex.Duplicate ? AccountFailure.Duplicate : AccountFailure.Invalid, ex.UserMessage);
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is SqlException { Number: 2627 or 2601 } sql)
        {
            return AccountResult.Fail(AccountFailure.Duplicate, sql.Message switch
            {
                var m when m.Contains("UQ_UserAccount_Email") => EmailTaken,
                var m when m.Contains("UQ_Organization_Reference") => ReferenceTaken,
                var m when m.Contains("UQ_Student_Number") => StudentNumberTaken,
                _ => "This record already exists."
            });
        }
        finally
        {
            if (!commitStarted) await UndoClerkProvisioningAsync(attempted);
            db.ChangeTracker.Clear();
        }
    }

    private async Task<IdentityResult> ProvisionSignInAsync(UserAccount account, BridgewayUser signIn, string password,
        List<UserAccount> attempted, CancellationToken ct)
    {
        if (!UsesInvitations) return await users.CreateAsync(signIn, password);

        // Keep the local sign-in row (no password hash), then ask Clerk to email the invitation.
        var result = await users.CreateAsync(signIn);
        if (!result.Succeeded) return result;
        attempted.Add(account);
        account.InvitationId = await clerkAccounts!.InviteAsync(account.UserId, account.Role, account.Email, InvitationRedirectUrl, ct);
        account.InvitedAt = DateTime.UtcNow;
        return result;
    }

    /// <summary>
    /// Revokes the invitations of a creation that did not commit. Clerk may already have sent the email;
    /// revoking makes its link stop working.
    /// </summary>
    private async Task UndoClerkProvisioningAsync(List<UserAccount> attempted)
    {
        var invitations = attempted.Where(a => a.InvitationId is not null).Select(a => a.InvitationId!).ToList();
        if (invitations.Count > 0) await clerkAccounts!.UndoInvitationsAsync(invitations);
        foreach (var account in attempted.Where(a => a.InvitationId is null && a.ExternalAuthSubject is not null))
            await clerkAccounts!.UndoCreationAsync(account.UserId, account.ExternalAuthSubject);
    }

    // ---- validation ----

    internal static string Clean(string? value) => (value ?? "").Trim();
    internal static string? CleanOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    internal static string? First(params string?[] problems) => problems.FirstOrDefault(p => p is not null);

    internal static string? Text(string value, string label, int max) =>
        value.Length == 0 ? $"{label} is required." : value.Length > max ? $"{label} must be {max} characters or fewer." : null;

    internal static string? Email(string value, string label) =>
        Text(value, label, 254) ?? (EmailPattern().IsMatch(value) ? null : $"{label} must be a valid email address.");

    internal static string? Phone(string value, string label) =>
        value.Length == 0 ? $"{label} is required." : PhonePattern().IsMatch(value) ? null : $"{label} must use 7 to 30 digits, spaces or + ( ) . - characters.";

    internal static string? Url(string value, string label, int max) =>
        value.Length > max ? $"{label} must be {max} characters or fewer."
        : value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? null
        : $"{label} must start with http:// or https://.";
}
