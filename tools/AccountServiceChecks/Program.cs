using System.Security.Claims;
using System.Text.Json;
using System.Security.Cryptography;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;
using Bridgeway.Web.Services.Listings;
using Bridgeway.Web.Services.Applications;
using Bridgeway.Web.Services.Training;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Synthetic data only: every address ends in .invalid and no real person or organization is used.
// Passwords are generated per run, kept in memory and never printed.
var databaseName = "Bridgeway_Validation_Accounts_" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
if (!databaseName.StartsWith("Bridgeway_Validation_", StringComparison.Ordinal)) throw new InvalidOperationException("Refusing to use this database name.");
var connection = $"Server=localhost;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True";

var services = new ServiceCollection();
services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
services.AddDbContext<BridgewayDbContext>(o => o.UseSqlServer(connection));
services.AddBridgewayIdentity();
services.AddScoped<AccountService>();
services.AddScoped<AccountManagementService>();
services.AddScoped<ListingService>();
services.AddScoped<ApplicationService>();
services.AddScoped<InterviewService>();
services.AddScoped<TrainingService>();
services.AddScoped<CompletionService>();
services.AddScoped<AttendanceService>();
services.AddScoped<MeetingService>();
services.AddScoped<TicketService>();
services.AddScoped<ProfileService>();
await using var provider = services.BuildServiceProvider();

var passwords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
string NewPassword() => "Tmp-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
// Keep the first password recorded for an address: a later request for the same address is a duplicate that never creates a sign-in.
string PasswordFor(string email) { var p = NewPassword(); passwords.TryAdd(email, p); return p; }

async Task<T> Run<T>(Func<AccountService, Task<T>> action)
{
    await using var scope = provider.CreateAsyncScope();
    return await action(scope.ServiceProvider.GetRequiredService<AccountService>());
}
async Task<T> WithDb<T>(Func<BridgewayDbContext, Task<T>> action)
{
    await using var scope = provider.CreateAsyncScope();
    return await action(scope.ServiceProvider.GetRequiredService<BridgewayDbContext>());
}
async Task<T> WithServices<T>(Func<IServiceProvider, Task<T>> action)
{
    await using var scope = provider.CreateAsyncScope();
    return await action(scope.ServiceProvider);
}

var failures = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(ok || detail.Length == 0 ? "" : "  -> " + detail)}");
    if (!ok) failures++;
}
string Describe(AccountResult r) => r.Succeeded ? "succeeded" : $"{r.Failure}: {r.Message}";
bool Failed(AccountResult r, AccountFailure kind) => !r.Succeeded && r.Failure == kind;

CreateOrganizationRequest Org(string name, string reference, string adminEmail, string? website = "https://example.invalid") =>
    new(name, reference, "Amman", "1 Test Street", "+962 6 555 0100", website, name + " Admin", adminEmail, "+962 79 555 0101", "Administrator", PasswordFor(adminEmail));
CreateSupervisorRequest Sup(Guid college, string email, string title = "Dr.") =>
    new(college, "Synthetic Supervisor", email, "+962 79 555 0102", "Faculty of IT", "Software", title, PasswordFor(email));
CreateStudentRequest Stu(Guid college, string number, string email, Guid? supervisor = null, decimal gpa = 3.25m, string year = "3") =>
    new(college, "Synthetic Student", number, email, "+962 79 555 0103", "Faculty of IT", "Software", year, gpa, supervisor, PasswordFor(email));

try
{
    await WithDb(async db => { await db.Database.MigrateAsync(); return 0; });
    Console.WriteLine($"Created {databaseName} from the migrations.\n");

    // The first Platform Admin is created with the bootstrap tool in the real database. Here it is a synthetic stand-in.
    var platformAdmin = await WithDb(async db =>
    {
        var admin = new UserAccount { Role = "PlatformAdmin", FullName = "Synthetic Platform Admin", Email = "platform@checks.invalid" };
        db.UserAccounts.Add(admin);
        await db.SaveChangesAsync();
        return admin.UserId;
    });

    // ---- Platform Admin creates organizations ----
    var collegeA = await Run(s => s.CreateCollegeAsync(platformAdmin, Org("College A", "COL-A", "admin.a@checks.invalid")));
    var collegeB = await Run(s => s.CreateCollegeAsync(platformAdmin, Org("College B", "COL-B", "admin.b@checks.invalid")));
    var company = await Run(s => s.CreateCompanyAsync(platformAdmin, Org("Company One", "COMP-1", "hr@checks.invalid")));
    Check("Platform Admin creates college A, college B and a company", collegeA.Succeeded && collegeB.Succeeded && company.Succeeded, Describe(collegeA) + " / " + Describe(collegeB) + " / " + Describe(company));
    if (!collegeA.Succeeded || !collegeB.Succeeded || !company.Succeeded) throw new InvalidOperationException("Cannot continue without the organizations.");
    var collegeAId = collegeA.Account!.OrganizationId!.Value;
    var collegeBId = collegeB.Account!.OrganizationId!.Value;
    var adminA = collegeA.Account!.UserId;
    var adminB = collegeB.Account!.UserId;
    var companyAdmin = company.Account!.UserId;

    await WithDb(async read =>
    {
        var org = await read.Organizations.AsNoTracking().SingleAsync(o => o.OrganizationId == collegeAId);
        Check("a new college starts Active with the initial program (120 hours, 8 weeks, no weekly limit)",
            org.Status == "Active" && org.RequiredHours == 120 && org.MinimumWeeks == 8 && org.MaximumWeeklyHours is null && org.Kind == "College");
        var user = await read.UserAccounts.AsNoTracking().SingleAsync(u => u.UserId == adminA);
        Check("the college administrator is Active, role CollegeAdmin, has no external subject and records its creator",
            user.Status == "Active" && user.Role == "CollegeAdmin" && user.ExternalAuthSubject is null && user.CreatedBy == platformAdmin && user.Email == "admin.a@checks.invalid");
        var comp = await read.Organizations.AsNoTracking().SingleAsync(o => o.ReferenceCode == "COMP-1");
        Check("a company has no training program", comp.Kind == "Company" && comp.RequiredHours is null);
        Check("account creation is written to History",
            await read.Histories.AnyAsync(h => h.EntityType == "Account" && h.EntityId == adminA && h.Action == "Created" && h.ActorId == platformAdmin));
        return 0;
    });

    // ---- College admin creates a supervisor, then a student assigned to them ----
    var supervisor = await Run(s => s.CreateSupervisorAsync(adminA, Sup(collegeAId, "Sup.One@Checks.Invalid")));
    Check("college A admin creates a supervisor with a generated staff ID", supervisor.Succeeded && supervisor.Account!.StaffNumber!.StartsWith("SUP-"), Describe(supervisor));
    var supervisorId = supervisor.Account!.ProfileId!.Value;
    await WithDb(async read =>
    {
        var u = await read.UserAccounts.AsNoTracking().SingleAsync(x => x.UserId == supervisor.Account!.UserId);
        Check("the email is saved trimmed and lowercase, and the supervisor is Active", u.Email == "sup.one@checks.invalid" && u.Status == "Active" && u.Role == "Supervisor");
        return 0;
    });

    var student = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-100", "stu.one@checks.invalid", supervisorId)));
    Check("college A admin creates a student assigned to that supervisor", student.Succeeded, Describe(student));
    await WithDb(async read =>
    {
        var s = await read.Students.AsNoTracking().SingleAsync(x => x.StudentId == student.Account!.ProfileId);
        Check("the student is saved with their details", s.StudentNumber == "S-100" && s.StudyYear == "3" && s.Gpa == 3.25m && s.CollegeKind == "College" && s.SkillsJson == "[]");
        var assignment = await read.AcademicAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.StudentId == s.StudentId);
        Check("the supervisor assignment is current and records the administrator", assignment is { EndedAt: null } && assignment.SupervisorId == supervisorId && assignment.CreatedBy == adminA);
        Check("the assignment is written to History", await read.Histories.AnyAsync(h => h.EntityType == "Assignment" && h.EntityId == assignment!.AssignmentId));
        var hasApplication = await read.Applications.AnyAsync() || await read.Placements.AnyAsync();
        Check("assigning a supervisor creates no application or placement", !hasApplication);
        return 0;
    });

    // ---- who may create what ----
    AccountResult r;
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeBId, "S-200", "other.college@checks.invalid")));
    Check("college A admin cannot create a student in college B", Failed(r, AccountFailure.Forbidden), Describe(r));
    r = await Run(s => s.CreateStudentAsync(student.Account!.UserId, Stu(collegeAId, "S-201", "by.student@checks.invalid")));
    Check("a student account cannot create accounts", Failed(r, AccountFailure.Forbidden), Describe(r));
    r = await Run(s => s.CreateSupervisorAsync(supervisor.Account!.UserId, Sup(collegeAId, "by.supervisor@checks.invalid")));
    Check("a supervisor account cannot create accounts", Failed(r, AccountFailure.Forbidden), Describe(r));
    r = await Run(s => s.CreateCollegeAsync(companyAdmin, Org("Bad College", "COL-X", "x@checks.invalid")));
    Check("a company administrator cannot create a college", Failed(r, AccountFailure.Forbidden), Describe(r));
    r = await Run(s => s.CreateCompanyAsync(adminA, Org("Bad Company", "COMP-X", "y@checks.invalid")));
    Check("a college administrator cannot create a company", Failed(r, AccountFailure.Forbidden), Describe(r));
    r = await Run(s => s.CreateStudentAsync(Guid.NewGuid(), Stu(collegeAId, "S-202", "ghost@checks.invalid")));
    Check("an unknown actor is rejected", Failed(r, AccountFailure.Forbidden), Describe(r));

    await WithDb(db => db.UserAccounts.Where(u => u.UserId == adminA).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Suspended")));
    r = await Run(s => s.CreateSupervisorAsync(adminA, Sup(collegeAId, "suspended@checks.invalid")));
    Check("a suspended administrator cannot create accounts", Failed(r, AccountFailure.Forbidden), Describe(r));
    await WithDb(db => db.UserAccounts.Where(u => u.UserId == adminA).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Active")));

    // ---- duplicates and scope ----
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-101", "STU.ONE@checks.invalid")));
    Check("the same email in a different case is a duplicate", Failed(r, AccountFailure.Duplicate) && r.Message == "This login email already belongs to another account.", Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-100", "second@checks.invalid")));
    Check("the same student ID in the same college is a duplicate", Failed(r, AccountFailure.Duplicate) && r.Message == "This student ID already belongs to another student.", Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminB, Stu(collegeBId, "S-100", "b.student@checks.invalid")));
    Check("the same student ID in another college is allowed", r.Succeeded, Describe(r));
    r = await Run(s => s.CreateCollegeAsync(platformAdmin, Org("Another", "COL-A", "another@checks.invalid")));
    Check("a repeated organization reference ID is a duplicate", Failed(r, AccountFailure.Duplicate), Describe(r));
    r = await Run(s => s.CreateCompanyAsync(platformAdmin, Org("Another Co", "COMP-2", "admin.a@checks.invalid")));
    Check("an administrator email already used by a college is a duplicate", Failed(r, AccountFailure.Duplicate), Describe(r));

    // ---- supervisor choice ----
    var supB = await Run(s => s.CreateSupervisorAsync(adminB, Sup(collegeBId, "sup.b@checks.invalid")));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-103", "wrong.sup@checks.invalid", supB.Account!.ProfileId)));
    Check("a supervisor from another college cannot be assigned", Failed(r, AccountFailure.NotFound), Describe(r));
    await WithDb(db => db.UserAccounts.Where(u => u.UserId == supervisor.Account!.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Suspended")));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-104", "susp.sup@checks.invalid", supervisorId)));
    Check("a suspended supervisor cannot be assigned", Failed(r, AccountFailure.NotFound), Describe(r));
    await WithDb(db => db.UserAccounts.Where(u => u.UserId == supervisor.Account!.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Active")));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-105", "no.sup@checks.invalid")));
    Check("a student can be created without a supervisor", r.Succeeded, Describe(r));
    var unassigned = r.Account;
    await WithDb(async read => { Check("an unassigned student has no assignment row", !await read.AcademicAssignments.AnyAsync(a => a.StudentId == unassigned!.ProfileId)); return 0; });

    // ---- validation messages ----
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-110", "gpa@checks.invalid", gpa: 4.5m)));
    Check("a GPA above 4 is rejected", Failed(r, AccountFailure.Invalid), Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-111", "gpa2@checks.invalid", gpa: 3.255m)));
    Check("a GPA with three decimals is rejected", Failed(r, AccountFailure.Invalid), Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-112", "year@checks.invalid", year: "7")));
    Check("an unknown year of study is rejected", Failed(r, AccountFailure.Invalid), Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-113", "not-an-email")));
    Check("an invalid email is rejected", Failed(r, AccountFailure.Invalid), Describe(r));
    r = await Run(s => s.CreateSupervisorAsync(adminA, Sup(collegeAId, "title@checks.invalid", "King")));
    Check("an unknown academic title is rejected", Failed(r, AccountFailure.Invalid), Describe(r));
    r = await Run(s => s.CreateCompanyAsync(platformAdmin, Org("Site Co", "COMP-3", "site@checks.invalid", "ftp://example.invalid")));
    Check("a website must start with http:// or https://", Failed(r, AccountFailure.Invalid), Describe(r));
    r = await Run(s => s.CreateCompanyAsync(platformAdmin, Org("No Site Co", "COMP-4", "nosite@checks.invalid", null)));
    Check("the website is optional", r.Succeeded, Describe(r));

    // ---- temporary password rules ----
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-120", "short.pw@checks.invalid") with { TemporaryPassword = "short" }));
    Check("a password under 12 characters is rejected with a clear message", Failed(r, AccountFailure.Invalid) && r.Message.Contains("12"), Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-121", "blank.pw@checks.invalid") with { TemporaryPassword = "" }));
    Check("a missing password is rejected", Failed(r, AccountFailure.Invalid) && r.Message == "Temporary password is required.", Describe(r));
    r = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "S-122", "same.chars@checks.invalid") with { TemporaryPassword = "aaaaaaaaaaaaaaaa" }));
    Check("a password of one repeated character is rejected", Failed(r, AccountFailure.Invalid), Describe(r));
    await WithDb(async read =>
    {
        var left = await read.UserAccounts.CountAsync(u => u.Email == "short.pw@checks.invalid" || u.Email == "blank.pw@checks.invalid" || u.Email == "same.chars@checks.invalid")
                   + await read.Students.CountAsync(x => x.StudentNumber == "S-120" || x.StudentNumber == "S-121" || x.StudentNumber == "S-122");
        Check("a rejected password leaves no account behind", left == 0, $"{left} row(s) left");
        return 0;
    });

    // ---- sign-in ----
    var studentEmail = "stu.one@checks.invalid";
    await WithServices(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var factory = sp.GetRequiredService<IUserClaimsPrincipalFactory<BridgewayUser>>();
        var user = (await users.FindByEmailAsync(studentEmail))!;
        Check("the sign-in record shares the account id and email", user.Id == student.Account!.UserId && user.UserName == studentEmail && user.Email == studentEmail);
        Check("the first password is temporary, so a change is required", user.MustChangePassword);
        Check("only a hash is stored, never the password", user.PasswordHash is { Length: > 20 } hash && !hash.Contains(passwords[studentEmail]) && hash.StartsWith("AQAAAA"));
        Check("the temporary password signs in", (await signIn.CheckPasswordSignInAsync(user, passwords[studentEmail], false)).Succeeded);
        Check("a wrong password is refused", !(await signIn.CheckPasswordSignInAsync(user, passwords[studentEmail] + "x", false)).Succeeded);

        var principal = await factory.CreateAsync(user);
        Check("the session carries the role, organization, name and change-password flag",
            principal.IsInRole("Student") && principal.FindFirstValue(BridgewayClaimsPrincipalFactory.OrganizationClaim) == collegeAId.ToString()
            && principal.FindFirstValue(BridgewayClaimsPrincipalFactory.FullNameClaim) == "Synthetic Student"
            && principal.FindFirstValue(BridgewayClaimsPrincipalFactory.MustChangePasswordClaim) == "true");
        var adminPrincipal = await factory.CreateAsync((await users.FindByEmailAsync("admin.a@checks.invalid"))!);
        Check("a college administrator's session carries the CollegeAdmin role", adminPrincipal.IsInRole("CollegeAdmin"));
        Check("an active account's session passes the security check", await signIn.ValidateSecurityStampAsync(principal) is not null);
        return 0;
    });

    // choosing a password clears the temporary flag and replaces the password
    var newPassword = NewPassword();
    await WithServices(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var user = (await users.FindByEmailAsync(studentEmail))!;
        var change = await users.ChangePasswordAsync(user, passwords[studentEmail], newPassword);
        user.MustChangePassword = false;
        await users.UpdateAsync(user);
        Check("the person can replace the temporary password", change.Succeeded, string.Join(", ", change.Errors.Select(e => e.Description)));
        return 0;
    });
    await WithServices(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var user = (await users.FindByEmailAsync(studentEmail))!;
        Check("the old password stops working and the new one works", !(await signIn.CheckPasswordSignInAsync(user, passwords[studentEmail], false)).Succeeded && (await signIn.CheckPasswordSignInAsync(user, newPassword, false)).Succeeded);
        Check("the change-password requirement is cleared", !user.MustChangePassword);
        return 0;
    });

    // lockout after repeated wrong passwords
    var lockEmail = "no.sup@checks.invalid";
    await WithServices(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var user = (await users.FindByEmailAsync(lockEmail))!;
        for (var i = 0; i < BridgewayIdentityExtensions.MaxFailedAttempts; i++) await signIn.CheckPasswordSignInAsync(user, "wrong-" + i + "-password", lockoutOnFailure: true);
        var locked = await signIn.CheckPasswordSignInAsync(user, passwords[lockEmail], lockoutOnFailure: true);
        Check($"the account locks after {BridgewayIdentityExtensions.MaxFailedAttempts} wrong passwords, even for the right one", locked.IsLockedOut);
        return 0;
    });

    // a suspended account cannot sign in, and an open session stops working
    var suspendEmail = "sup.one@checks.invalid";
    var openSession = await WithServices(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var factory = sp.GetRequiredService<IUserClaimsPrincipalFactory<BridgewayUser>>();
        return await factory.CreateAsync((await users.FindByEmailAsync(suspendEmail))!);
    });
    await WithDb(db => db.UserAccounts.Where(u => u.UserId == supervisor.Account!.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Suspended")));
    await WithServices(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var user = (await users.FindByEmailAsync(suspendEmail))!;
        var result = await signIn.CheckPasswordSignInAsync(user, passwords[suspendEmail], false);
        Check("a suspended account is refused even with the right password", !result.Succeeded && result.IsNotAllowed);
        Check("a suspended account's open session stops working", await signIn.ValidateSecurityStampAsync(openSession) is null);
        return 0;
    });
    await WithDb(db => db.UserAccounts.Where(u => u.UserId == supervisor.Account!.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Active")));

    // ---- nothing is left behind by a failure, and a race creates one account ----
    for (var round = 0; round < 6; round++)
    {
        var sameEmail = $"race.{round}@checks.invalid";
        var number = $"R-{round}";
        var one = Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, number, sameEmail)));
        var two = Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, number, sameEmail)));
        var results = await Task.WhenAll(one, two);
        var (accounts, students, signIns) = await WithDb(async read => (
            await read.UserAccounts.CountAsync(u => u.Email == sameEmail),
            await read.Students.CountAsync(s => s.CollegeId == collegeAId && s.StudentNumber == number),
            await read.Set<BridgewayUser>().CountAsync(u => u.Email == sameEmail)));
        var ok = results.Count(x => x.Succeeded) == 1 && results.Count(x => !x.Succeeded && x.Failure == AccountFailure.Duplicate) == 1 && accounts == 1 && students == 1 && signIns == 1;
        Check($"two simultaneous identical requests create exactly one account (round {round + 1})", ok, string.Join(" | ", results.Select(Describe)) + $" accounts={accounts} students={students} signIns={signIns}");
    }
    for (var round = 0; round < 6; round++)
    {
        // Different emails but the same student ID: the loser fails on the last save, after its account and sign-in rows were inserted.
        var number = $"O-{round}";
        var one = Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, number, $"orphan.a.{round}@checks.invalid")));
        var two = Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, number, $"orphan.b.{round}@checks.invalid")));
        var results = await Task.WhenAll(one, two);
        var (accounts, students, signIns) = await WithDb(async read => (
            await read.UserAccounts.CountAsync(u => u.Email.StartsWith("orphan.") && u.Email.EndsWith($".{round}@checks.invalid")),
            await read.Students.CountAsync(s => s.CollegeId == collegeAId && s.StudentNumber == number),
            await read.Set<BridgewayUser>().CountAsync(u => u.Email!.StartsWith("orphan.") && u.Email.EndsWith($".{round}@checks.invalid"))));
        Check($"a failed request leaves no orphan account or sign-in record (round {round + 1})", accounts == 1 && students == 1 && signIns == 1 && results.Count(x => x.Succeeded) == 1, string.Join(" | ", results.Select(Describe)) + $" accounts={accounts} students={students} signIns={signIns}");
    }

    await WithDb(async read =>
    {
        var notActive = await read.UserAccounts.CountAsync(u => u.Status != "Active");
        Check("every account created by the service is Active", notActive == 0, $"{notActive} not active");
        var withSubject = await read.UserAccounts.CountAsync(u => u.ExternalAuthSubject != null);
        Check("no account holds an external subject", withSubject == 0);
        var accountCount = await read.UserAccounts.CountAsync();
        var signInCount = await read.Set<BridgewayUser>().CountAsync();
        Check("every account except the synthetic bootstrap admin has exactly one sign-in record", signInCount == accountCount - 1, $"accounts={accountCount} signIns={signInCount}");
        var allTemporary = await read.Set<BridgewayUser>().CountAsync(u => u.MustChangePassword);
        Check("every account created by the service starts with a temporary password, except the one that was changed", allTemporary == signInCount - 1, $"temporary={allTemporary} of {signInCount}");
        return 0;
    });
    // =====================================================================================
    // Phase 1: directories, edits, suspension, supervisor assignment, partnerships, import
    // =====================================================================================
    Console.WriteLine("\n-- account management --");
    Task<T> Manage<T>(Func<AccountManagementService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<AccountManagementService>()));
    bool Is<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    string Say<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";

    // directories
    var studentsA = await Manage(m => m.ListStudentsAsync(adminA, collegeAId));
    var s100 = studentsA.Value?.FirstOrDefault(s => s.StudentNumber == "S-100");
    Check("a college administrator lists their students with supervisor and version", studentsA.Succeeded && s100 is { SupervisorName: "Synthetic Supervisor", RowVersion.Length: > 0 }, Say(studentsA));
    Check("Platform Admin can read a college's students", (await Manage(m => m.ListStudentsAsync(platformAdmin, collegeAId))).Succeeded);
    Check("another college's administrator cannot read them", Is(await Manage(m => m.ListStudentsAsync(adminB, collegeAId)), AccountFailure.Forbidden));
    Check("a student cannot read the directory", Is(await Manage(m => m.ListStudentsAsync(student.Account!.UserId, collegeAId)), AccountFailure.Forbidden));
    var supsA = await Manage(m => m.ListSupervisorsAsync(adminA, collegeAId));
    Check("supervisors are listed with their current student count", supsA.Succeeded && supsA.Value!.Any(s => s.StaffNumber.StartsWith("SUP-") && s.StudentCount >= 1), Say(supsA));
    var collegesList = await Manage(m => m.ListOrganizationsAsync(platformAdmin, "College"));
    Check("Platform Admin lists colleges with their administrator", collegesList.Succeeded && collegesList.Value!.Any(o => o.ReferenceCode == "COL-A" && o.Admin?.Email == "admin.a@checks.invalid"), Say(collegesList));
    Check("a college administrator cannot list organizations", Is(await Manage(m => m.ListOrganizationsAsync(adminA, "College")), AccountFailure.Forbidden));

    // edits
    var edit = new UpdateAccountRequest(s100!.RowVersion, "Edited Student", s100.Email, "+962 79 555 0199", null, "S-100", "Faculty of Engineering", "Civil", "4", 3.5m, null, null, null);
    var edited = await Manage(m => m.UpdateAccountAsync(adminA, s100.UserId, edit));
    Check("a college administrator edits a student", edited.Succeeded, Say(edited));
    var after = (await Manage(m => m.ListStudentsAsync(adminA, collegeAId))).Value!.First(s => s.StudentNumber == "S-100");
    Check("the edit is saved and the version moves", after is { FullName: "Edited Student", Faculty: "Faculty of Engineering", StudyYear: "4", Gpa: 3.5m } && after.RowVersion != s100.RowVersion);
    var stale = await Manage(m => m.UpdateAccountAsync(adminA, s100.UserId, edit with { FullName = "Stale Edit" }));
    Check("editing with an old version is a conflict and changes nothing", Is(stale, AccountFailure.Conflict) && (await Manage(m => m.ListStudentsAsync(adminA, collegeAId))).Value!.First(s => s.StudentNumber == "S-100").FullName == "Edited Student", Say(stale));
    var fresh = edit with { RowVersion = after.RowVersion };
    Check("a repeated student ID in the same college is rejected on edit", Is(await Manage(m => m.UpdateAccountAsync(adminA, s100.UserId, fresh with { StudentNumber = "S-105" })), AccountFailure.Duplicate));
    Check("an email already in use is rejected on edit", Is(await Manage(m => m.UpdateAccountAsync(adminA, s100.UserId, fresh with { Email = "sup.one@checks.invalid" })), AccountFailure.Duplicate));
    Check("an invalid GPA is rejected on edit", Is(await Manage(m => m.UpdateAccountAsync(adminA, s100.UserId, fresh with { Gpa = 4.2m })), AccountFailure.Invalid));
    Check("another college's administrator cannot edit the student", Is(await Manage(m => m.UpdateAccountAsync(adminB, s100.UserId, fresh)), AccountFailure.Forbidden));
    Check("Platform Admin cannot edit a student", Is(await Manage(m => m.UpdateAccountAsync(platformAdmin, s100.UserId, fresh)), AccountFailure.Forbidden));
    var moved = await Manage(m => m.UpdateAccountAsync(adminA, s100.UserId, fresh with { Email = "Edited.Student@Checks.Invalid" }));
    Check("an email change is accepted", moved.Succeeded, Say(moved));
    await WithServices(async sp =>
    {
        var u = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var renamed = await u.FindByEmailAsync("edited.student@checks.invalid");
        Check("sign-in follows the new email, and the old email no longer signs in", renamed is not null && await u.FindByEmailAsync("stu.one@checks.invalid") is null && renamed.UserName == "edited.student@checks.invalid");
        Check("the person still signs in with their own password after an email change", renamed is not null && (await signIn.CheckPasswordSignInAsync(renamed, newPassword, false)).Succeeded);
        return 0;
    });
    var supRow = supsA.Value!.First(s => s.FullName == "Synthetic Supervisor");
    var supEdit = await Manage(m => m.UpdateAccountAsync(adminA, supRow.UserId, new UpdateAccountRequest(supRow.RowVersion, "Synthetic Supervisor", supRow.Email, "+962 79 555 0102", null, null, "Faculty of IT", "Software", null, null, "Prof.", "B-204", "Sun 10:00-12:00")));
    var supAfter = (await Manage(m => m.ListSupervisorsAsync(adminA, collegeAId))).Value!.First(s => s.UserId == supRow.UserId);
    Check("a supervisor's title, office and hours can be edited", supEdit.Succeeded && supAfter is { AcademicTitle: "Prof.", Office: "B-204", OfficeHours: "Sun 10:00-12:00" } && supAfter.StaffNumber == supRow.StaffNumber, Say(supEdit));
    var adminRow = collegesList.Value!.First(o => o.ReferenceCode == "COL-A").Admin!;
    var adminEdit = await Manage(m => m.UpdateAccountAsync(platformAdmin, adminRow.UserId, new UpdateAccountRequest(adminRow.RowVersion, "College A Head", adminRow.Email, "+962 79 555 0101", "Registrar", null, null, null, null, null, null, null, null)));
    Check("Platform Admin edits an organization administrator", adminEdit.Succeeded, Say(adminEdit));
    Check("an organization administrator cannot edit their own account here", Is(await Manage(m => m.UpdateAccountAsync(adminA, adminRow.UserId, new UpdateAccountRequest("", "x", adminRow.Email, "+962 79 555 0101", "Registrar", null, null, null, null, null, null, null, null))), AccountFailure.Forbidden));
    Check("edits are written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityType == "Account" && h.EntityId == s100.UserId && h.Action == "Updated" && h.ActorId == adminA)));

    // organizations
    var orgA = collegesList.Value!.First(o => o.ReferenceCode == "COL-A");
    var orgEdit = await Manage(m => m.UpdateOrganizationAsync(platformAdmin, orgA.Id, new UpdateOrganizationRequest(orgA.RowVersion, "College A Renamed", "Salt", "2 Test Road", "+962 6 555 0111", "https://college-a.invalid")));
    Check("Platform Admin edits an organization", orgEdit.Succeeded && orgEdit.Value!.Name == "College A Renamed" && orgEdit.Value.RowVersion != orgA.RowVersion, Say(orgEdit));
    Check("an old organization version is a conflict", Is(await Manage(m => m.UpdateOrganizationAsync(platformAdmin, orgA.Id, new UpdateOrganizationRequest(orgA.RowVersion, "Stale", "Salt", "x", "+962 6 555 0111", null))), AccountFailure.Conflict));
    Check("a college administrator cannot edit the organization", Is(await Manage(m => m.UpdateOrganizationAsync(adminA, orgA.Id, new UpdateOrganizationRequest(orgEdit.Value!.RowVersion, "Mine", "Salt", "x", "+962 6 555 0111", null))), AccountFailure.Forbidden));
    Check("an unknown organization status is rejected", Is(await Manage(m => m.SetOrganizationStatusAsync(platformAdmin, orgA.Id, "Frozen")), AccountFailure.Invalid));

    // suspension ends sessions
    var principal = await WithServices(async sp => await sp.GetRequiredService<IUserClaimsPrincipalFactory<BridgewayUser>>().CreateAsync((await sp.GetRequiredService<UserManager<BridgewayUser>>().FindByEmailAsync("edited.student@checks.invalid"))!));
    var suspended = await Manage(m => m.SetAccountStatusAsync(adminA, s100.UserId, "Suspended"));
    Check("a college administrator suspends a student", suspended.Succeeded, Say(suspended));
    await WithServices(async sp =>
    {
        var u = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var user = (await u.FindByEmailAsync("edited.student@checks.invalid"))!;
        Check("a suspended student cannot sign in", (await signIn.CheckPasswordSignInAsync(user, newPassword, false)).IsNotAllowed);
        Check("suspending ends the student's open session", await signIn.ValidateSecurityStampAsync(principal) is null);
        return 0;
    });
    Check("reactivating restores sign-in", (await Manage(m => m.SetAccountStatusAsync(adminA, s100.UserId, "Active"))).Succeeded
        && await WithServices(async sp => (await sp.GetRequiredService<SignInManager<BridgewayUser>>().CheckPasswordSignInAsync((await sp.GetRequiredService<UserManager<BridgewayUser>>().FindByEmailAsync("edited.student@checks.invalid"))!, newPassword, false)).Succeeded));
    Check("an administrator cannot suspend themselves", Is(await Manage(m => m.SetAccountStatusAsync(platformAdmin, platformAdmin, "Suspended")), AccountFailure.Forbidden));
    Check("another college's administrator cannot suspend the student", Is(await Manage(m => m.SetAccountStatusAsync(adminB, s100.UserId, "Suspended")), AccountFailure.Forbidden));
    Check("Platform Admin cannot suspend a student", Is(await Manage(m => m.SetAccountStatusAsync(platformAdmin, s100.UserId, "Suspended")), AccountFailure.Forbidden));
    Check("a college administrator cannot suspend the Platform Admin", Is(await Manage(m => m.SetAccountStatusAsync(adminA, platformAdmin, "Suspended")), AccountFailure.Forbidden));
    Check("Platform Admin suspends a company administrator", (await Manage(m => m.SetAccountStatusAsync(platformAdmin, companyAdmin, "Suspended"))).Succeeded);
    Check("suspension is written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == s100.UserId && h.Action == "Suspended" && h.ActorId == adminA)));
    await Manage(m => m.SetAccountStatusAsync(platformAdmin, companyAdmin, "Active"));

    // supervisor assignment
    var secondSup = await Run(s => s.CreateSupervisorAsync(adminA, Sup(collegeAId, "second.sup@checks.invalid") with { FullName = "Second Supervisor" }));
    var secondSupId = secondSup.Account!.ProfileId!.Value;
    var s105 = (await Manage(m => m.ListStudentsAsync(adminA, collegeAId))).Value!.First(s => s.StudentNumber == "S-105");
    Check("an unassigned student has no supervisor to start with", s105.SupervisorId is null);
    Check("a supervisor can be assigned", (await Manage(m => m.AssignSupervisorAsync(adminA, s105.StudentId, supervisorId))).Succeeded);
    Check("reassigning ends the old assignment and keeps exactly one current", (await Manage(m => m.AssignSupervisorAsync(adminA, s105.StudentId, secondSupId))).Succeeded
        && await WithDb(async db => await db.AcademicAssignments.CountAsync(a => a.StudentId == s105.StudentId) == 2
            && await db.AcademicAssignments.CountAsync(a => a.StudentId == s105.StudentId && a.EndedAt == null) == 1
            && await db.AcademicAssignments.AnyAsync(a => a.StudentId == s105.StudentId && a.EndedAt == null && a.SupervisorId == secondSupId)));
    Check("unassigning leaves no current assignment but keeps the history", (await Manage(m => m.AssignSupervisorAsync(adminA, s105.StudentId, null))).Succeeded
        && await WithDb(async db => await db.AcademicAssignments.CountAsync(a => a.StudentId == s105.StudentId && a.EndedAt == null) == 0 && await db.AcademicAssignments.CountAsync(a => a.StudentId == s105.StudentId) == 2));
    Check("a supervisor from another college cannot be assigned", Is(await Manage(m => m.AssignSupervisorAsync(adminA, s105.StudentId, supB.Account!.ProfileId)), AccountFailure.NotFound));
    Check("another college's administrator cannot assign", Is(await Manage(m => m.AssignSupervisorAsync(adminB, s105.StudentId, supervisorId)), AccountFailure.Forbidden));
    Check("assigning a supervisor creates no application or placement", !await WithDb(async db => await db.Applications.AnyAsync() || await db.Placements.AnyAsync()));

    // partnerships (opt-in: Platform Admin links the pair first)
    Check("Platform Admin links college A and the company", (await Manage(m => m.LinkPartnershipsAsync(platformAdmin, collegeAId, [company.Account!.OrganizationId!.Value]))).Succeeded);
    var link = await Manage(m => m.SetPartnershipAsync(platformAdmin, collegeAId, company.Account!.OrganizationId!.Value, "Inactive", "Review"));
    var companyId = company.Account!.OrganizationId!.Value;
    Check("Platform Admin pauses a partnership (the first pause creates it)", link.Succeeded && link.Value!.Status == "Inactive", Say(link));
    Check("the linked college administrator resumes it", (await Manage(m => m.SetPartnershipAsync(adminA, collegeAId, companyId, "Active", null))).Value?.Status == "Active");
    Check("the company administrator can pause its own partnership", (await Manage(m => m.SetPartnershipAsync(companyAdmin, collegeAId, companyId, "Inactive", null))).Value?.Status == "Inactive");
    Check("the company administrator cannot resume", Is(await Manage(m => m.SetPartnershipAsync(companyAdmin, collegeAId, companyId, "Active", null)), AccountFailure.Forbidden));
    Check("another college's administrator cannot change the link", Is(await Manage(m => m.SetPartnershipAsync(adminB, collegeAId, companyId, "Active", null)), AccountFailure.Forbidden));
    Check("an administrator sees only their own partnerships", (await Manage(m => m.ListPartnershipsAsync(adminB))).Value!.All(x => x.CollegeId != collegeAId) && (await Manage(m => m.ListPartnershipsAsync(adminA))).Value!.All(x => x.CollegeId == collegeAId) && (await Manage(m => m.ListPartnershipsAsync(adminA))).Value!.Any(x => x.CompanyId == companyId && x.Status == "Inactive") && (await Manage(m => m.ListPartnershipsAsync(platformAdmin))).Value!.Any(x => x.CollegeId == collegeAId && x.CompanyId == companyId));
    await Manage(m => m.SetOrganizationStatusAsync(platformAdmin, companyId, "Inactive"));
    Check("resuming needs both organizations to be active", Is(await Manage(m => m.SetPartnershipAsync(adminA, collegeAId, companyId, "Active", null)), AccountFailure.Invalid));
    await Manage(m => m.SetOrganizationStatusAsync(platformAdmin, companyId, "Active"));
    Check("resuming works again once both are active", (await Manage(m => m.SetPartnershipAsync(adminA, collegeAId, companyId, "Active", null))).Value?.Status == "Active");
    Check("pausing and resuming are written to History", await WithDb(async db => await db.Histories.CountAsync(h => h.EntityType == "Partnership" && h.Action == "Paused") >= 2 && await db.Histories.AnyAsync(h => h.EntityType == "Partnership" && h.Action == "Resumed")));

    // student import: all or none
    var batchPassword = NewPassword();
    var before = await WithDb(db => db.Students.CountAsync());
    ImportStudentRow Row(string name, string number, string email, string? supervisor = null, string year = "2", decimal gpa = 3.1m) =>
        new(name, number, email, "+962 79 555 0140", "Faculty of IT", "Software", year, gpa, supervisor);
    var good = new[] { Row("Import One", "I-1", "import.one@checks.invalid", "Synthetic Supervisor"), Row("Import Two", "I-2", "import.two@checks.invalid", "second.sup@checks.invalid"), Row("Import Three", "I-3", "import.three@checks.invalid") };
    var bad = new[]
    {
        Row("Bad One", "B-1", "bad.one@checks.invalid"), Row("", "B-2", "bad.two@checks.invalid"), Row("Dup Email", "B-3", "bad.one@checks.invalid"),
        Row("Dup Id", "B-1", "bad.four@checks.invalid"), Row("Taken Email", "B-5", "edited.student@checks.invalid"), Row("Taken Id", "S-105", "bad.six@checks.invalid"),
        Row("Unknown Sup", "B-7", "bad.seven@checks.invalid", "Nobody Atall"), Row("Bad Year", "B-8", "bad.eight@checks.invalid", null, "9"), Row("Bad Gpa", "B-9", "bad.nine@checks.invalid", null, "2", 5m)
    };
    var failed = await Run(s => s.ImportStudentsAsync(adminA, collegeAId, new ImportStudentsRequest(batchPassword, bad)));
    var problemRows = failed.Value?.Problems.Select(p => p.Row).ToHashSet() ?? [];
    Check("a file with problems creates nothing and lists every problem row", Is(failed, AccountFailure.Invalid) && failed.Value!.Created == 0 && problemRows.SetEquals(new[] { 3, 4, 5, 6, 7, 8, 9, 10 }), Say(failed) + " rows=" + string.Join(",", problemRows.OrderBy(x => x)));
    Check("no student was created by the failed import", await WithDb(db => db.Students.CountAsync()) == before);
    Check("the first valid row is not blamed for other rows", !problemRows.Contains(2));
    Check("a weak batch password is rejected", Is(await Run(s => s.ImportStudentsAsync(adminA, collegeAId, new ImportStudentsRequest("short", good))), AccountFailure.Invalid));
    Check("an empty file is rejected", Is(await Run(s => s.ImportStudentsAsync(adminA, collegeAId, new ImportStudentsRequest(batchPassword, []))), AccountFailure.Invalid));
    Check("more than 500 rows is rejected", Is(await Run(s => s.ImportStudentsAsync(adminA, collegeAId, new ImportStudentsRequest(batchPassword, Enumerable.Range(0, 501).Select(i => Row("N" + i, "X" + i, $"x{i}@checks.invalid")).ToArray()))), AccountFailure.Invalid));
    Check("another college's administrator cannot import", Is(await Run(s => s.ImportStudentsAsync(adminB, collegeAId, new ImportStudentsRequest(batchPassword, good))), AccountFailure.Forbidden));
    var imported = await Run(s => s.ImportStudentsAsync(adminA, collegeAId, new ImportStudentsRequest(batchPassword, good)));
    Check("a clean file creates every student", imported.Succeeded && imported.Value!.Created == 3 && await WithDb(db => db.Students.CountAsync()) == before + 3, Say(imported));
    await WithServices(async sp =>
    {
        var u = sp.GetRequiredService<UserManager<BridgewayUser>>();
        var signIn = sp.GetRequiredService<SignInManager<BridgewayUser>>();
        var one = (await u.FindByEmailAsync("import.one@checks.invalid"))!;
        Check("imported students sign in with the batch password and must replace it", (await signIn.CheckPasswordSignInAsync(one, batchPassword, false)).Succeeded && one.MustChangePassword);
        return 0;
    });
    var importedList = (await Manage(m => m.ListStudentsAsync(adminA, collegeAId))).Value!;
    Check("supervisors named by full name or by email are assigned", importedList.First(s => s.StudentNumber == "I-1").SupervisorName == "Synthetic Supervisor" && importedList.First(s => s.StudentNumber == "I-2").SupervisorId == secondSupId && importedList.First(s => s.StudentNumber == "I-3").SupervisorId is null);
    Check("imported accounts are Active and written to History", importedList.Where(s => s.StudentNumber.StartsWith("I-")).All(s => s.Status == "Active") && await WithDb(db => db.Histories.CountAsync(h => h.EntityType == "Account" && h.Action == "Created" && h.DetailsJson.Contains("\"import\":true"))) == 3);
    Check("importing the same file again is refused as duplicates", Is(await Run(s => s.ImportStudentsAsync(adminA, collegeAId, new ImportStudentsRequest(batchPassword, good))), AccountFailure.Invalid));
    // =====================================================================================
    // Phase 2: listings, moderation, college availability, discovery
    // =====================================================================================
    Console.WriteLine("\n-- listings --");
    Task<T> Lst<T>(Func<ListingService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<ListingService>()));
    string SayL<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    var inThirty = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);
    ListingContent Content(string title = "Backend Intern", int weeks = 4, int hours = 15, IReadOnlyList<Guid>? colleges = null) => new(title, "software", "Software", "Amman", "Hybrid", "Build services.", 3, inThirty,
        ["C#", "SQL"], ["Basic programming"], ["Why this role?"], Enumerable.Range(1, weeks).Select(i => new ScheduleWeek(i, $"Week {i}", hours)).ToArray(), colleges ?? [collegeAId, collegeBId]);
    bool IsL<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;

    var otherCompany = await Run(s => s.CreateCompanyAsync(platformAdmin, Org("Second Company", "COMP-9", "second.company@checks.invalid")));
    var otherCompanyAdmin = otherCompany.Account!.UserId;
    await Manage(m => m.LinkPartnershipsAsync(platformAdmin, otherCompany.Account!.OrganizationId!.Value, [collegeAId, collegeBId]));
    await Manage(m => m.LinkPartnershipsAsync(platformAdmin, collegeBId, [company.Account!.OrganizationId!.Value]));
    var bStudentUser = (await Manage(m => m.ListStudentsAsync(adminB, collegeBId))).Value!.First().UserId;

    var createdListing = await Lst(l => l.CreateAsync(companyAdmin, Content()));
    var listingId = createdListing.Value?.ListingId ?? Guid.Empty;
    Check("a company administrator creates a listing, which starts Pending review", createdListing.Succeeded && createdListing.Value is { Status: "Pending review", ContentRevision: 1, TotalHours: 60, CompanyName: "Company One" }, SayL(createdListing));
    Check("the schedule keeps its weeks and hours", createdListing.Value!.Schedule.Count == 4 && createdListing.Value.Schedule.All(w => w.AllocatedHours == 15) && createdListing.Value.Questions.SequenceEqual(["Why this role?"]));
    Check("a college administrator cannot create a listing", IsL(await Lst(l => l.CreateAsync(adminA, Content())), AccountFailure.Forbidden));
    Check("a student cannot create a listing", IsL(await Lst(l => l.CreateAsync(student.Account!.UserId, Content())), AccountFailure.Forbidden));
    Check("Platform Admin cannot create a listing", IsL(await Lst(l => l.CreateAsync(platformAdmin, Content())), AccountFailure.Forbidden));
    Check("a deadline in the past is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { ApplicationDeadline = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2) })), AccountFailure.Invalid));
    Check("a schedule with no weeks is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { Schedule = [] })), AccountFailure.Invalid));
    Check("a schedule with more than 52 weeks is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content(weeks: 53))), AccountFailure.Invalid));
    Check("weeks with a gap in their numbers are rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { Schedule = [new(1, "A", 10), new(3, "B", 10)] })), AccountFailure.Invalid));
    Check("a week with zero hours is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content(hours: 0))), AccountFailure.Invalid));
    Check("a week with more than 168 hours is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content(hours: 169))), AccountFailure.Invalid));
    Check("a capacity of zero is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { Capacity = 0 })), AccountFailure.Invalid));
    Check("an unknown workplace mode is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { WorkplaceMode = "Underwater" })), AccountFailure.Invalid));
    Check("more than 10 questions are rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { Questions = Enumerable.Range(0, 11).Select(i => "Question " + i).ToArray() })), AccountFailure.Invalid));
    Check("a question over 300 characters is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content() with { Questions = [new string('q', 301)] })), AccountFailure.Invalid));
    Check("a missing title is rejected", IsL(await Lst(l => l.CreateAsync(companyAdmin, Content(title: " "))), AccountFailure.Invalid));

    // nobody but its company and Platform Admin sees a listing before it is publishedListing
    Check("a pending listing is not offered to students", (await Lst(l => l.ListForCollegeAsync(student.Account!.UserId, collegeAId))).Value!.Count == 0);
    Check("a student cannot open a pending listing", IsL(await Lst(l => l.GetAsync(student.Account!.UserId, listingId)), AccountFailure.NotFound));
    Check("another company cannot open it", IsL(await Lst(l => l.GetAsync(otherCompanyAdmin, listingId)), AccountFailure.NotFound));
    Check("its own company and Platform Admin can open it", (await Lst(l => l.GetAsync(companyAdmin, listingId))).Succeeded && (await Lst(l => l.GetAsync(platformAdmin, listingId))).Succeeded);
    Check("the company lists its own listings only", (await Lst(l => l.ListForCompanyAsync(companyAdmin))).Value!.Count == 1 && (await Lst(l => l.ListForCompanyAsync(otherCompanyAdmin))).Value!.Count == 0);

    // moderation
    Check("a company cannot moderate", IsL(await Lst(l => l.ModerateAsync(companyAdmin, listingId, new ModerationBody("Published", null))), AccountFailure.Forbidden));
    Check("a college administrator cannot moderate", IsL(await Lst(l => l.ModerateAsync(adminA, listingId, new ModerationBody("Published", null))), AccountFailure.Forbidden));
    Check("a rejection needs a reason", IsL(await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Rejected", " "))), AccountFailure.Invalid));
    Check("an unknown decision is rejected", IsL(await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Maybe", "x"))), AccountFailure.Invalid));
    Check("a pending listing cannot be paused", IsL(await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Paused", "x"))), AccountFailure.Invalid));
    var pendingQueue = await Lst(l => l.ListForModerationAsync(platformAdmin, "Pending review"));
    Check("Platform Admin sees the pending queue", pendingQueue.Succeeded && pendingQueue.Value!.Any(v => v.ListingId == listingId));
    var publishedListing = await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Published", null)));
    Check("Platform Admin publishes it", publishedListing.Succeeded && publishedListing.Value is { Status: "Published", DecisionReason: null }, SayL(publishedListing));
    Check("a published listing cannot be rejectedListing directly", IsL(await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Rejected", "x"))), AccountFailure.Invalid));
    Check("a published listing can be paused with a reason and publishedListing again", (await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Paused", "Under review")))).Value?.Status == "Paused"
        && (await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Published", null)))).Value?.Status == "Published");

    // editing returns it to review; the version protects against overwrites
    var liveListing = (await Lst(l => l.GetAsync(companyAdmin, listingId))).Value!;
    var relisted = await Lst(l => l.UpdateAsync(companyAdmin, listingId, new UpdateListingRequest(liveListing.RowVersion, Content("Backend Intern II", 6, 10))));
    Check("editing a published listing creates a new revision and returns it to review", relisted.Succeeded && relisted.Value is { Status: "Pending review", ContentRevision: 2, TotalHours: 60, Title: "Backend Intern II", DecidedAt: null }, SayL(relisted));
    Check("an edit with the old version is a conflict", IsL(await Lst(l => l.UpdateAsync(companyAdmin, listingId, new UpdateListingRequest(liveListing.RowVersion, Content("Stale")))), AccountFailure.Conflict));
    Check("an edit that changes nothing still needs the current version", IsL(await Lst(l => l.UpdateAsync(companyAdmin, listingId, new UpdateListingRequest(liveListing.RowVersion, Content("Backend Intern II", 6, 10)))), AccountFailure.Conflict));
    Check("another company cannot edit or delete it", IsL(await Lst(l => l.UpdateAsync(otherCompanyAdmin, listingId, new UpdateListingRequest(relisted.Value!.RowVersion, Content()))), AccountFailure.NotFound)
        && IsL(await Lst(l => l.DeleteAsync(otherCompanyAdmin, listingId)), AccountFailure.NotFound));
    var rejectedListing = await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Rejected", "Needs a clearer description")));
    Check("a rejection records the reason", rejectedListing.Value is { Status: "Rejected", DecisionReason: "Needs a clearer description" }, SayL(rejectedListing));
    var fixedUp = await Lst(l => l.UpdateAsync(companyAdmin, listingId, new UpdateListingRequest(rejectedListing.Value!.RowVersion, Content("Backend Intern II", 6, 10))));
    Check("editing a rejected listing sends it back to review and clears the old decision", fixedUp.Value is { Status: "Pending review", DecisionReason: null, ContentRevision: 3 }, SayL(fixedUp));
    await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Published", null)));

    // discovery
    var aStudent = student.Account!.UserId;
    Check("a published listing is offered to students of every college", (await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any(v => v.ListingId == listingId) && (await Lst(l => l.ListForCollegeAsync(bStudentUser, collegeBId))).Value!.Any(v => v.ListingId == listingId));
    Check("a student cannot list another college's opportunities", IsL(await Lst(l => l.ListForCollegeAsync(aStudent, collegeBId)), AccountFailure.Forbidden));
    Check("a company administrator cannot use the college list", IsL(await Lst(l => l.ListForCollegeAsync(companyAdmin, collegeAId)), AccountFailure.Forbidden));
    Check("another college's administrator cannot pause it for college A", IsL(await Lst(l => l.SetCollegeAvailabilityAsync(adminB, collegeAId, listingId, true)), AccountFailure.Forbidden));
    Check("a student cannot pause a listing", IsL(await Lst(l => l.SetCollegeAvailabilityAsync(aStudent, collegeAId, listingId, true)), AccountFailure.Forbidden));
    Check("college A pauses the listing for its own students", (await Lst(l => l.SetCollegeAvailabilityAsync(adminA, collegeAId, listingId, true))).Succeeded);
    Check("the pause hides it from college A's students only", !(await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any(v => v.ListingId == listingId) && (await Lst(l => l.ListForCollegeAsync(bStudentUser, collegeBId))).Value!.Any(v => v.ListingId == listingId));
    Check("the college administrator still sees it, marked paused", (await Lst(l => l.ListForCollegeAsync(adminA, collegeAId))).Value!.First(v => v.ListingId == listingId).PausedForCollege == true);
    Check("the company's listing itself is unchanged by a college pause", (await Lst(l => l.GetAsync(companyAdmin, listingId))).Value!.Status == "Published");
    Check("college A resumes it", (await Lst(l => l.SetCollegeAvailabilityAsync(adminA, collegeAId, listingId, false))).Succeeded && (await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any(v => v.ListingId == listingId));
    Check("a paused partnership hides the company's listings from that college only", (await Manage(m => m.SetPartnershipAsync(adminA, collegeAId, companyId, "Inactive", null))).Succeeded
        && !(await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any(v => v.ListingId == listingId) && (await Lst(l => l.ListForCollegeAsync(bStudentUser, collegeBId))).Value!.Any(v => v.ListingId == listingId));
    await Manage(m => m.SetPartnershipAsync(adminA, collegeAId, companyId, "Active", null));
    await Manage(m => m.SetOrganizationStatusAsync(platformAdmin, companyId, "Inactive"));
    Check("an inactive company's listings are hidden", !(await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any(v => v.ListingId == listingId));
    await Manage(m => m.SetOrganizationStatusAsync(platformAdmin, companyId, "Active"));
    await WithDb(db => db.Listings.Where(l => l.ListingId == listingId).ExecuteUpdateAsync(s => s.SetProperty(l => l.ApplicationDeadline, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3))));
    Check("a listing past its deadline is no longer offered", !(await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any(v => v.ListingId == listingId));
    await WithDb(db => db.Listings.Where(l => l.ListingId == listingId).ExecuteUpdateAsync(s => s.SetProperty(l => l.ApplicationDeadline, inThirty)));

    // deleting
    Check("a company deletes its listing; it leaves every list but its history stays", (await Lst(l => l.DeleteAsync(companyAdmin, listingId))).Succeeded
        && (await Lst(l => l.ListForCompanyAsync(companyAdmin))).Value!.Count == 0 && !(await Lst(l => l.ListForCollegeAsync(aStudent, collegeAId))).Value!.Any()
        && IsL(await Lst(l => l.GetAsync(platformAdmin, listingId)), AccountFailure.NotFound)
        && await WithDb(db => db.Listings.AnyAsync(l => l.ListingId == listingId && l.Status == "Deleted" && l.DeletedFromStatus == "Published")));
    Check("a deleted listing cannot be moderated or relisted", IsL(await Lst(l => l.ModerateAsync(platformAdmin, listingId, new ModerationBody("Published", null))), AccountFailure.NotFound)
        && IsL(await Lst(l => l.UpdateAsync(companyAdmin, listingId, new UpdateListingRequest("", Content()))), AccountFailure.NotFound));
    Check("listing actions are written to History", await WithDb(async db => await db.Histories.CountAsync(h => h.EntityType == "Listing" && h.EntityId == listingId) >= 9));
    // =====================================================================================
    // Phase 3: applications and the company's decision
    // =====================================================================================
    Console.WriteLine("\n-- applications --");
    Task<T> App<T>(Func<ApplicationService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<ApplicationService>()));
    string SayA<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsA<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    async Task<Guid> Publish(Guid company, ListingContent content)
    {
        var made = await Lst(l => l.CreateAsync(company, content));
        await Lst(l => l.ModerateAsync(platformAdmin, made.Value!.ListingId, new ModerationBody("Published", null)));
        return made.Value!.ListingId;
    }

    // college A's program is 120 hours over at least 8 weeks, with no weekly limit
    var listingOne = await Publish(companyAdmin, Content("Backend Intern", 8, 15));
    var listingTwo = await Publish(otherCompanyAdmin, Content("Data Intern", 8, 15));
    var shortWeeks = await Publish(companyAdmin, Content("Short Internship", 4, 30));
    var fewHours = await Publish(companyAdmin, Content("Light Internship", 8, 10));
    var heavyWeeks = await Publish(companyAdmin, Content("Intense Internship", 8, 15));
    var studentUser = student.Account!.UserId;
    string[] oneAnswer = ["Because I like it"];

    // eligibility and answers
    var tooShort = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(shortWeeks, oneAnswer)));
    Check("a schedule shorter than the college minimum blocks the application and explains why", IsA(tooShort, AccountFailure.Invalid) && tooShort.Message.Contains("4 weeks") && tooShort.Message.Contains("at least 8"), SayA(tooShort));
    var tooLight = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(fewHours, oneAnswer)));
    Check("a schedule with too few hours blocks the application and explains why", IsA(tooLight, AccountFailure.Invalid) && tooLight.Message.Contains("80 hours") && tooLight.Message.Contains("120"), SayA(tooLight));
    await WithDb(db => db.Organizations.Where(o => o.OrganizationId == collegeAId).ExecuteUpdateAsync(s => s.SetProperty(o => o.MaximumWeeklyHours, 10)));
    var overLimit = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(heavyWeeks, oneAnswer)));
    Check("a week above the college's weekly limit blocks the application and names the week", IsA(overLimit, AccountFailure.Invalid) && overLimit.Message.Contains("Week 1") && overLimit.Message.Contains("at most 10"), SayA(overLimit));
    await WithDb(db => db.Organizations.Where(o => o.OrganizationId == collegeAId).ExecuteUpdateAsync(s => s.SetProperty(o => o.MaximumWeeklyHours, (int?)null)));
    Check("a missing answer is rejected", IsA(await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingOne, ["  "]))), AccountFailure.Invalid));
    Check("the wrong number of answers is rejected", IsA(await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingOne, []))), AccountFailure.Invalid));
    Check("an answer over 1000 characters is rejected", IsA(await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingOne, [new string('a', 1001)]))), AccountFailure.Invalid));
    Check("a company administrator cannot apply", IsA(await App(a => a.ApplyAsync(companyAdmin, new ApplyRequest(listingOne, oneAnswer))), AccountFailure.Forbidden));
    Check("an unknown listing is not found", IsA(await App(a => a.ApplyAsync(studentUser, new ApplyRequest(Guid.NewGuid(), oneAnswer))), AccountFailure.NotFound));

    // applying
    var applied = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingOne, ["  Because I like it  "])));
    Check("a student applies: the application is Pending, not accepted, and no placement exists", applied.Succeeded && applied.Value!.Status == "Pending" && !await WithDb(db => db.Placements.AnyAsync()), SayA(applied));
    var snap = applied.Value!;
    Check("the application keeps the college requirements, the agreed schedule, the questions and the answers", snap is { RequiredHours: 120, MinimumWeeks: 8, MaximumWeeklyHours: null, TotalHours: 120, ListingTitle: "Backend Intern" } && snap.Schedule.Count == 8 && snap.Answers.Count == 1 && snap.Answers[0].Question == "Why this role?" && snap.Answers[0].Answer == "Because I like it");
    Check("applying twice to the same listing is refused", IsA(await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingOne, oneAnswer))), AccountFailure.Duplicate));
    var listingOneNow = (await Lst(x => x.GetAsync(companyAdmin, listingOne))).Value!;
    await Lst(l => l.UpdateAsync(companyAdmin, listingOne, new UpdateListingRequest(listingOneNow.RowVersion, Content("Backend Intern Renamed", 8, 15))));
    await Lst(l => l.ModerateAsync(platformAdmin, listingOne, new ModerationBody("Published", null)));
    await WithDb(db => db.Organizations.Where(o => o.OrganizationId == collegeAId).ExecuteUpdateAsync(s => s.SetProperty(o => o.RequiredHours, 200)));
    var snapAgain = (await App(a => a.GetAsync(studentUser, snap.ApplicationId))).Value!;
    Check("editing the listing or the college program later does not change an existing application", snapAgain is { ListingTitle: "Backend Intern", RequiredHours: 120, TotalHours: 120 });
    await WithDb(db => db.Organizations.Where(o => o.OrganizationId == collegeAId).ExecuteUpdateAsync(s => s.SetProperty(o => o.RequiredHours, 120)));
    Check("an application is written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityType == "Application" && h.EntityId == snap.ApplicationId && h.Action == "Submitted")));
    Check("a college pause hides the listing from applications", (await Lst(l => l.SetCollegeAvailabilityAsync(adminA, collegeAId, listingTwo, true))).Succeeded && IsA(await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingTwo, oneAnswer))), AccountFailure.NotFound));
    await Lst(l => l.SetCollegeAvailabilityAsync(adminA, collegeAId, listingTwo, false));

    // withdrawing
    var withdrawn = await App(a => a.WithdrawAsync(studentUser, snap.ApplicationId));
    Check("a student withdraws a pending application", withdrawn.Succeeded && (await App(a => a.ListForStudentAsync(studentUser))).Value!.First(v => v.ApplicationId == snap.ApplicationId).Status == "Withdrawn", SayA(withdrawn));
    Check("a withdrawn application cannot be withdrawn again", IsA(await App(a => a.WithdrawAsync(studentUser, snap.ApplicationId)), AccountFailure.Invalid));
    var reapplied = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingOne, oneAnswer)));
    Check("after withdrawing, the student can apply again", reapplied.Succeeded, SayA(reapplied));

    // visibility and who may decide
    var secondApp = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(listingTwo, oneAnswer)));
    Check("a student can apply to several internships at once", secondApp.Succeeded && (await App(a => a.ListForStudentAsync(studentUser))).Value!.Count(v => v.Status == "Pending") == 2, SayA(secondApp));
    Check("each company sees only applications to its own listings", (await App(a => a.ListForCompanyAsync(companyAdmin, null))).Value!.All(v => v.CompanyName == "Company One") && (await App(a => a.ListForCompanyAsync(otherCompanyAdmin, null))).Value!.All(v => v.CompanyName == "Second Company"));
    Check("the company's queue can be filtered by status", (await App(a => a.ListForCompanyAsync(companyAdmin, "Pending"))).Value!.All(v => v.Status == "Pending"));
    Check("a college administrator cannot read the company queue", IsA(await App(a => a.ListForCompanyAsync(adminA, null)), AccountFailure.Forbidden));
    Check("another company cannot open or decide the application", IsA(await App(a => a.GetAsync(otherCompanyAdmin, reapplied.Value!.ApplicationId)), AccountFailure.NotFound) && IsA(await App(a => a.DecideAsync(otherCompanyAdmin, reapplied.Value!.ApplicationId, new DecideRequest("Accepted", null))), AccountFailure.NotFound));
    Check("a college administrator, a supervisor and a student cannot decide", IsA(await App(a => a.DecideAsync(adminA, reapplied.Value!.ApplicationId, new DecideRequest("Accepted", null))), AccountFailure.Forbidden)
        && IsA(await App(a => a.DecideAsync(supervisor.Account!.UserId, reapplied.Value!.ApplicationId, new DecideRequest("Accepted", null))), AccountFailure.Forbidden)
        && IsA(await App(a => a.DecideAsync(studentUser, reapplied.Value!.ApplicationId, new DecideRequest("Accepted", null))), AccountFailure.Forbidden));
    Check("an unknown decision is rejected", IsA(await App(a => a.DecideAsync(companyAdmin, reapplied.Value!.ApplicationId, new DecideRequest("Maybe", null))), AccountFailure.Invalid));

    var offerId = reapplied.Value!.ApplicationId;
    var offered = await App(a => a.DecideAsync(companyAdmin, offerId, new DecideRequest("Offered", null)));
    Check("company sends an offer", offered.Value is { Status: "Offered", CompanyAcceptedAt: not null }, SayA(offered));
    Check("offer delivered only to the applicant's inbox", await WithDb(async db =>
    {
        var offers = await db.Notifications.Where(n => n.Subject == "New internship offer" && n.Body == offered.Value!.ListingTitle).ToListAsync();
        return offers.Count == 1 && offers[0].RecipientId == studentUser && offers[0].Channel == "InApp"
            && offers[0].Status == "Delivered" && offers[0].ReadAt is null;
    }));
    Check("an unanswered offer cannot start training", IsT(await Tr(t => t.ActivateAsync(adminA, offerId)), AccountFailure.Invalid));
    Check("company offer leaves other applications pending", (await App(a => a.GetAsync(studentUser, secondApp.Value!.ApplicationId))).Value?.Status == "Pending");
    Check("only the student can accept", IsA(await App(a => a.RespondToOfferAsync(companyAdmin, offerId, new("Accepted"))), AccountFailure.Forbidden));
    Check("another student cannot accept", IsA(await App(a => a.RespondToOfferAsync(bStudentUser, offerId, new("Accepted"))), AccountFailure.NotFound));
    Check("pending applications cannot be accepted", IsA(await App(a => a.RespondToOfferAsync(studentUser, secondApp.Value!.ApplicationId, new("Accepted"))), AccountFailure.Conflict));
    var declinedListing = await Publish(otherCompanyAdmin, Content("Decline test", 8, 15));
    var declineId = (await App(a => a.ApplyAsync(studentUser, new ApplyRequest(declinedListing, oneAnswer)))).Value!.ApplicationId;
    await App(a => a.DecideAsync(otherCompanyAdmin, declineId, new("Offered", null)));
    Check("declining affects only that offer", (await App(a => a.RespondToOfferAsync(studentUser, declineId, new("Declined")))).Value?.Status == "Declined"
        && (await App(a => a.GetAsync(studentUser, offerId))).Value?.Status == "Offered"
        && (await App(a => a.GetAsync(studentUser, secondApp.Value!.ApplicationId))).Value?.Status == "Pending");
    Check("a declined offer cannot be accepted later", IsA(await App(a => a.RespondToOfferAsync(studentUser, declineId, new("Accepted"))), AccountFailure.Conflict));
    var accepted = await App(a => a.RespondToOfferAsync(studentUser, offerId, new("Accepted")));
    Check("the student accepts the offer", accepted.Value?.Status == "Accepted", SayA(accepted));
    var mine = (await App(a => a.ListForStudentAsync(studentUser))).Value!;
    Check("the student's other pending application is closed automatically with a reason", mine.First(v => v.ApplicationId == secondApp.Value!.ApplicationId) is { Status: "Closed", ClosedReason: "The student accepted another internship" });
    Check("acceptance does not create a placement or start training", !await WithDb(db => db.Placements.AnyAsync()));
    Check("the closure is written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == secondApp.Value!.ApplicationId && h.Action == "Closed")));
    Check("a decided application cannot be decided again", IsA(await App(a => a.DecideAsync(companyAdmin, reapplied.Value!.ApplicationId, new DecideRequest("Rejected", null))), AccountFailure.Invalid));
    Check("a closed application cannot be accepted by the other company", IsA(await App(a => a.DecideAsync(otherCompanyAdmin, secondApp.Value!.ApplicationId, new DecideRequest("Accepted", null))), AccountFailure.Invalid));
    var lateListing = await Publish(otherCompanyAdmin, Content("Late Internship", 8, 15));
    var lateApp = await App(a => a.ApplyAsync(studentUser, new ApplyRequest(lateListing, oneAnswer)));
    Check("a student who has accepted an offer can still apply elsewhere", lateApp.Succeeded, SayA(lateApp));
    Check("but a second offer cannot be accepted", IsA(await App(a => a.DecideAsync(otherCompanyAdmin, lateApp.Value!.ApplicationId, new DecideRequest("Accepted", null))), AccountFailure.Invalid));

    // rejecting
    var bStudent = bStudentUser;
    var bApp = await App(a => a.ApplyAsync(bStudent, new ApplyRequest(listingOne, oneAnswer)));
    Check("a student from another college applies under that college's program", bApp.Succeeded && bApp.Value!.CollegeName == "College B", SayA(bApp));
    var rejectedApp = await App(a => a.DecideAsync(companyAdmin, bApp.Value!.ApplicationId, new DecideRequest("Rejected", "Position filled")));
    Check("the company rejects with a reason, which the application keeps", rejectedApp.Value is { Status: "Rejected", ClosedReason: "Position filled" }, SayA(rejectedApp));
    Check("a rejected application cannot be withdrawn", IsA(await App(a => a.WithdrawAsync(bStudent, bApp.Value!.ApplicationId)), AccountFailure.Invalid));
    Check("a student cannot open another student's application", IsA(await App(a => a.GetAsync(studentUser, bApp.Value!.ApplicationId)), AccountFailure.NotFound));

    // two companies accept the same student at the same moment: exactly one offer stands
    for (var round = 0; round < 5; round++)
    {
        var racer = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, $"RC-{round}", $"racer.{round}@checks.invalid")));
        var racerUser = racer.Account!.UserId;
        var raceOne = await App(a => a.ApplyAsync(racerUser, new ApplyRequest(listingOne, oneAnswer)));
        var raceTwo = await App(a => a.ApplyAsync(racerUser, new ApplyRequest(listingTwo, oneAnswer)));
        await App(a => a.DecideAsync(companyAdmin, raceOne.Value!.ApplicationId, new("Offered", null)));
        await App(a => a.DecideAsync(otherCompanyAdmin, raceTwo.Value!.ApplicationId, new("Offered", null)));
        var decisions = await Task.WhenAll(
            App(a => a.RespondToOfferAsync(racerUser, raceOne.Value!.ApplicationId, new("Accepted"))),
            App(a => a.RespondToOfferAsync(racerUser, raceTwo.Value!.ApplicationId, new("Accepted"))));
        var states = (await App(a => a.ListForStudentAsync(racerUser))).Value!.Select(v => v.Status).OrderBy(x => x).ToArray();
        Check($"two simultaneous acceptances leave exactly one accepted offer (round {round + 1})", states.Count(s => s == "Accepted") == 1 && decisions.Count(d => d.Succeeded) == 1 && states.Contains("Closed"), string.Join(",", states) + " | " + string.Join(" / ", decisions.Select(SayA)));
    }

    // =====================================================================================
    // Phase 3b: company interviews
    // =====================================================================================
    Console.WriteLine("\n-- interviews --");
    Task<T> Iv<T>(Func<InterviewService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<InterviewService>()));
    string SayI<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsI<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    InterviewDetails Online(int days = 5) => new(DateTime.UtcNow.AddDays(days), 30, "Online", null, "https://meet.example.invalid/room-1", "Bring your portfolio");

    // a fresh student and a pending application for the interview tests
    var ivStudent = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "IV-1", "iv.student@checks.invalid")));
    var ivUser = ivStudent.Account!.UserId;
    var ivApp = await App(a => a.ApplyAsync(ivUser, new ApplyRequest(listingOne, oneAnswer)));
    var ivAppId = ivApp.Value!.ApplicationId;

    Check("a student cannot request an interview", IsI(await Iv(i => i.RequestAsync(ivUser, ivAppId, Online())), AccountFailure.Forbidden));
    Check("another company cannot request an interview for this application", IsI(await Iv(i => i.RequestAsync(otherCompanyAdmin, ivAppId, Online())), AccountFailure.NotFound));
    Check("a time in the past is rejected", IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online(-1))), AccountFailure.Invalid));
    Check("a duration outside 15, 30, 45 or 60 minutes is rejected", IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online() with { DurationMinutes = 20 })), AccountFailure.Invalid));
    Check("an online interview without an https link is rejected", IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online() with { MeetingUrl = "http://insecure.invalid/x" })), AccountFailure.Invalid) && IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online() with { MeetingUrl = null })), AccountFailure.Invalid));
    Check("an on-site interview without a location is rejected", IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, new InterviewDetails(DateTime.UtcNow.AddDays(3), 30, "On site", null, null, null))), AccountFailure.Invalid));
    Check("an unknown format is rejected", IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online() with { Mode = "Telepathy" })), AccountFailure.Invalid));

    var requested = await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online()));
    var mid = requested.Value?.MeetingId ?? Guid.Empty;
    Check("the company requests an interview for a pending application", requested.Succeeded && requested.Value is { Status: "Requested", Mode: "Online", RevisionNumber: 1, CanChange: true, MeetingUrl: "https://meet.example.invalid/room-1" }, SayI(requested));
    Check("requesting does not change the application or create a placement", (await App(a => a.GetAsync(ivUser, ivAppId))).Value!.Status == "Pending" && !await WithDb(db => db.Placements.AnyAsync(p => p.ApplicationId == ivAppId)));
    Check("a second interview for the same application is refused", IsI(await Iv(i => i.RequestAsync(companyAdmin, ivAppId, Online(6))), AccountFailure.Duplicate));
    Check("the student sees the interview with the company's exact link", (await Iv(i => i.ListForStudentAsync(ivUser))).Value!.Any(v => v.MeetingId == mid && v.MeetingUrl == "https://meet.example.invalid/room-1"));
    Check("another student does not see it", !(await Iv(i => i.ListForStudentAsync(studentUser))).Value!.Any(v => v.MeetingId == mid));
    Check("the company lists it and another company does not", (await Iv(i => i.ListForCompanyAsync(companyAdmin))).Value!.Any(v => v.MeetingId == mid) && !(await Iv(i => i.ListForCompanyAsync(otherCompanyAdmin))).Value!.Any(v => v.MeetingId == mid));
    Check("a supervisor and a college administrator cannot read company interviews", IsI(await Iv(i => i.ListForCompanyAsync(adminA)), AccountFailure.Forbidden) && IsI(await Iv(i => i.ListForStudentAsync(supervisor.Account!.UserId)), AccountFailure.Forbidden));

    // the student responds
    var v1 = requested.Value!;
    Check("another student cannot respond", IsI(await Iv(i => i.RespondAsync(studentUser, mid, new InterviewResponseBody(v1.RowVersion, "Confirm", null, null))), AccountFailure.NotFound));
    Check("a company cannot respond for the student", IsI(await Iv(i => i.RespondAsync(companyAdmin, mid, new InterviewResponseBody(v1.RowVersion, "Confirm", null, null))), AccountFailure.Forbidden));
    Check("another time must be in the future", IsI(await Iv(i => i.RespondAsync(ivUser, mid, new InterviewResponseBody(v1.RowVersion, "RequestAnotherTime", DateTime.UtcNow.AddDays(-1), null))), AccountFailure.Invalid));
    var alt = DateTime.UtcNow.AddDays(8);
    var another = await Iv(i => i.RespondAsync(ivUser, mid, new InterviewResponseBody(v1.RowVersion, "RequestAnotherTime", alt, "Exams that day")));
    Check("the student asks for another time", another.Value is { Status: "Reschedule requested", AlternativeStartsAt: not null }, SayI(another));
    Check("the student cannot respond twice to the same revision", IsI(await Iv(i => i.RespondAsync(ivUser, mid, new InterviewResponseBody(another.Value!.RowVersion, "Confirm", null, null))), AccountFailure.Invalid));

    // the company revises: new details need a fresh confirmation, the earlier schedule stays in History
    var revised = await Iv(i => i.ReviseAsync(companyAdmin, mid, new ReviseInterviewRequest(another.Value!.RowVersion, Online(8) with { MeetingUrl = "https://meet.example.invalid/room-2" })));
    Check("the company revises the interview, which needs a fresh response", revised.Value is { Status: "Requested", RevisionNumber: 2, AlternativeStartsAt: null, MeetingUrl: "https://meet.example.invalid/room-2" }, SayI(revised));
    Check("the earlier schedule is kept in History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == mid && h.Action == "Revised" && h.DetailsJson.Contains("room-1"))));
    Check("a stale version is a conflict", IsI(await Iv(i => i.ReviseAsync(companyAdmin, mid, new ReviseInterviewRequest(v1.RowVersion, Online(9)))), AccountFailure.Conflict) && IsI(await Iv(i => i.RespondAsync(ivUser, mid, new InterviewResponseBody(v1.RowVersion, "Confirm", null, null))), AccountFailure.Conflict));
    var confirmed = await Iv(i => i.RespondAsync(ivUser, mid, new InterviewResponseBody(revised.Value!.RowVersion, "Confirm", null, null)));
    Check("the student confirms the new time", confirmed.Value is { Status: "Confirmed" }, SayI(confirmed));
    Check("a confirmed interview can be revised again, returning to Requested", (await Iv(i => i.ReviseAsync(companyAdmin, mid, new ReviseInterviewRequest(confirmed.Value!.RowVersion, new InterviewDetails(DateTime.UtcNow.AddDays(9), 45, "On site", "Head office, room 4", null, null))))).Value is { Status: "Requested", Mode: "On site", MeetingUrl: null, Location: "Head office, room 4" });
    var current2 = (await Iv(i => i.ListForCompanyAsync(companyAdmin))).Value!.First(v => v.MeetingId == mid);
    Check("only a confirmed interview can be marked completed", IsI(await Iv(i => i.CompleteAsync(companyAdmin, mid, new InterviewVersionBody(current2.RowVersion))), AccountFailure.Invalid));
    var reconfirmed = await Iv(i => i.RespondAsync(ivUser, mid, new InterviewResponseBody(current2.RowVersion, "Confirm", null, null)));
    var completed = await Iv(i => i.CompleteAsync(companyAdmin, mid, new InterviewVersionBody(reconfirmed.Value!.RowVersion)));
    Check("the company marks a confirmed interview completed", completed.Value is { Status: "Completed", CanChange: false }, SayI(completed));
    Check("a completed interview cannot be revised, cancelled or answered", IsI(await Iv(i => i.ReviseAsync(companyAdmin, mid, new ReviseInterviewRequest(completed.Value!.RowVersion, Online()))), AccountFailure.Invalid)
        && IsI(await Iv(i => i.CancelAsync(companyAdmin, mid, new InterviewVersionBody(completed.Value!.RowVersion))), AccountFailure.Invalid));

    // cancelling and asking again
    var cancelApp = (await App(a => a.ApplyAsync(ivUser, new ApplyRequest(listingTwo, oneAnswer)))).Value!;
    var cancelIv = (await Iv(i => i.RequestAsync(otherCompanyAdmin, cancelApp.ApplicationId, Online()))).Value!;
    var cancelled = await Iv(i => i.CancelAsync(otherCompanyAdmin, cancelIv.MeetingId, new InterviewVersionBody(cancelIv.RowVersion)));
    Check("the company cancels an interview", cancelled.Value is { Status: "Cancelled", CanChange: false }, SayI(cancelled));
    var again = await Iv(i => i.RequestAsync(otherCompanyAdmin, cancelApp.ApplicationId, Online(7)));
    Check("a cancelled interview can be requested again, keeping its history", again.Value is { Status: "Requested", RevisionNumber: 2, MeetingId: var sameId } && sameId == cancelIv.MeetingId, SayI(again));

    // closing the application makes the interview read-only
    var closedApp = (await App(a => a.ApplyAsync(ivUser, new ApplyRequest(lateListing, oneAnswer)))).Value!;
    var closedIv = (await Iv(i => i.RequestAsync(otherCompanyAdmin, closedApp.ApplicationId, Online()))).Value!;
    await App(a => a.DecideAsync(otherCompanyAdmin, closedApp.ApplicationId, new DecideRequest("Rejected", "Not a fit")));
    Check("a closed application keeps its interview visible but read-only", (await Iv(i => i.ListForStudentAsync(ivUser))).Value!.First(v => v.MeetingId == closedIv.MeetingId) is { CanChange: false, ApplicationStatus: "Rejected" }
        && IsI(await Iv(i => i.RespondAsync(ivUser, closedIv.MeetingId, new InterviewResponseBody(closedIv.RowVersion, "Confirm", null, null))), AccountFailure.Invalid)
        && IsI(await Iv(i => i.ReviseAsync(otherCompanyAdmin, closedIv.MeetingId, new ReviseInterviewRequest(closedIv.RowVersion, Online()))), AccountFailure.Invalid));
    Check("an interview cannot be requested for a closed application", IsI(await Iv(i => i.RequestAsync(otherCompanyAdmin, closedApp.ApplicationId, Online())), AccountFailure.Duplicate) || IsI(await Iv(i => i.RequestAsync(otherCompanyAdmin, closedApp.ApplicationId, Online())), AccountFailure.Invalid));
    Check("interview actions are written to History", await WithDb(async db => await db.Histories.CountAsync(h => h.EntityType == "Meeting" && h.EntityId == mid) >= 7));

    // =====================================================================================
    // Phase 4: placements, weekly plans, tasks, reports, verification
    // =====================================================================================
    Console.WriteLine("\n-- training --");
    Task<T> Tr<T>(Func<TrainingService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<TrainingService>()));
    string SayT<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsT<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    var acceptedAppId = reapplied.Value!.ApplicationId;
    var assignedSupUser = supervisor.Account!.UserId;

    // activation
    Check("a company cannot activate a placement", IsT(await Tr(t => t.ActivateAsync(companyAdmin, acceptedAppId)), AccountFailure.NotFound));
    Check("another college's administrator cannot activate it", IsT(await Tr(t => t.ActivateAsync(adminB, acceptedAppId)), AccountFailure.NotFound));
    Check("a rejected application cannot be activated", IsT(await Tr(t => t.ActivateAsync(bStudentUser, bApp.Value!.ApplicationId)), AccountFailure.Invalid));
    Check("a pending application cannot be activated", IsT(await Tr(t => t.ActivateAsync(adminA, lateApp.Value!.ApplicationId)), AccountFailure.Invalid));
    var placed = await Tr(t => t.ActivateAsync(adminA, acceptedAppId));
    var pid = placed.Value?.PlacementId ?? Guid.Empty;
    Check("the college administrator activates the accepted application", placed.Succeeded && placed.Value is { Status: "Active", TotalWeeks: 8, AgreedHours: 120, RequiredHours: 120, MinimumWeeks: 8, VerifiedHours: 0 }, SayT(placed));
    Check("every agreed week starts in Draft with its agreed hours, and only week 1 is open", placed.Value!.Weeks.All(w => w.Status == "Draft" && w.AllocatedHours == 15 && w.PlanRevision == 1) && placed.Value.Weeks[0].Unlocked && placed.Value.Weeks.Skip(1).All(w => !w.Unlocked));
    Check("activation marks the application Placed and is written to History", (await App(a => a.GetAsync(studentUser, acceptedAppId))).Value!.Status == "Placed" && await WithDb(db => db.Histories.AnyAsync(h => h.EntityType == "Placement" && h.EntityId == pid && h.Action == "Activated")));
    Check("activating the same application again is refused", IsT(await Tr(t => t.ActivateAsync(adminA, acceptedAppId)), AccountFailure.Invalid));
    var w1 = placed.Value.Weeks[0]; var w2 = placed.Value.Weeks[1]; var w3 = placed.Value.Weeks[2];

    // who can read it
    Check("the student, company, college administrator and assigned supervisor can read the placement", (await Tr(t => t.GetAsync(studentUser, pid))).Succeeded && (await Tr(t => t.GetAsync(companyAdmin, pid))).Succeeded
        && (await Tr(t => t.GetAsync(adminA, pid))).Succeeded && (await Tr(t => t.GetAsync(assignedSupUser, pid))).Succeeded);
    Check("another student, another company, another college and an unassigned supervisor cannot", IsT(await Tr(t => t.GetAsync(bStudentUser, pid)), AccountFailure.NotFound) && IsT(await Tr(t => t.GetAsync(otherCompanyAdmin, pid)), AccountFailure.NotFound)
        && IsT(await Tr(t => t.GetAsync(adminB, pid)), AccountFailure.NotFound) && IsT(await Tr(t => t.GetAsync(secondSup.Account!.UserId, pid)), AccountFailure.NotFound));
    Check("each role lists only its own placements", (await Tr(t => t.ListAsync(studentUser))).Value!.Count == 1 && (await Tr(t => t.ListAsync(otherCompanyAdmin))).Value!.Count == 0 && (await Tr(t => t.ListAsync(companyAdmin))).Value!.Any(p => p.PlacementId == pid));

    // planning, including ahead of time
    Check("a student cannot edit the plan", IsT(await Tr(t => t.UpdateWeekPlanAsync(studentUser, w1.WeekId, new UpdateWeekPlanRequest("x", [new(null, "a")]))), AccountFailure.Forbidden));
    Check("another company cannot edit the plan", IsT(await Tr(t => t.UpdateWeekPlanAsync(otherCompanyAdmin, w1.WeekId, new UpdateWeekPlanRequest("x", [new(null, "a")]))), AccountFailure.NotFound));
    Check("a plan needs at least one objective, distinct wording and a title", IsT(await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w1.WeekId, new UpdateWeekPlanRequest("Week one", []))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w1.WeekId, new UpdateWeekPlanRequest("Week one", [new(null, "Same"), new(null, "same")]))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w1.WeekId, new UpdateWeekPlanRequest(" ", [new(null, "A")]))), AccountFailure.Invalid));
    var planned = await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w1.WeekId, new UpdateWeekPlanRequest("Onboarding", [new(null, "Set up tools"), new(null, "Meet the team")])));
    var wk1 = planned.Value!.Weeks[0];
    Check("the company plans week 1, which becomes revision 2 with the hours unchanged", planned.Succeeded && wk1 is { WorkTitle: "Onboarding", PlanRevision: 2, AllocatedHours: 15 } && wk1.Objectives.Count == 2 && wk1.Objectives.All(o => o.IsComplete == false), SayT(planned));
    Check("future weeks can be planned before they open", (await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w3.WeekId, new UpdateWeekPlanRequest("Build the API", [new(null, "Design endpoints")])))).Value!.Weeks[2] is { Unlocked: false, PlanRevision: 2 });
    Check("the earlier title and objectives are kept in History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == w1.WeekId && h.Action == "Plan updated")));

    // objective results need an open week
    var objA = wk1.Objectives[0].ObjectiveId;
    var resulted = await Tr(t => t.SetObjectiveResultAsync(companyAdmin, w1.WeekId, objA, new SetObjectiveResultRequest(true, "Done and checked")));
    Check("the company records an objective result in the open week", resulted.Value!.Weeks[0].Objectives.First(o => o.ObjectiveId == objA) is { IsComplete: true, Evidence: "Done and checked" }, SayT(resulted));
    var replanned = await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w1.WeekId, new UpdateWeekPlanRequest("Onboarding", [new(objA, "Set up tools"), new(null, "Meet the whole team")])));
    Check("an unchanged objective keeps its result and a reworded one starts again", replanned.Value!.Weeks[0].Objectives.First(o => o.Text == "Set up tools").IsComplete == true && replanned.Value.Weeks[0].Objectives.First(o => o.Text == "Meet the whole team").IsComplete == false);
    var objectiveInWeek2 = (await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w2.WeekId, new UpdateWeekPlanRequest("Second week", [new(null, "Ship a feature")])))).Value!.Weeks[1].Objectives[0].ObjectiveId;
    var lockedResult = await Tr(t => t.SetObjectiveResultAsync(companyAdmin, w2.WeekId, objectiveInWeek2, new SetObjectiveResultRequest(true, null)));
    Check("a locked week cannot record an objective result and says why", IsT(lockedResult, AccountFailure.Invalid) && lockedResult.Message.Contains("opens when the company submits the report for week 1"), SayT(lockedResult));
    Check("an unknown objective is not found", IsT(await Tr(t => t.SetObjectiveResultAsync(companyAdmin, w1.WeekId, Guid.NewGuid(), new SetObjectiveResultRequest(true, null))), AccountFailure.NotFound));

    // tasks
    Check("a student cannot create a task", IsT(await Tr(t => t.SaveTaskAsync(studentUser, w1.WeekId, null, new SaveTaskRequest("Task", null, null))), AccountFailure.Forbidden));
    Check("a task needs a title", IsT(await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, null, new SaveTaskRequest(" ", null, null))), AccountFailure.Invalid));
    FileInput[] taskFiles = [new("notes.txt", "text/plain", 5, "notes"u8.ToArray())];
    var taskDue = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);
    Check("a new task needs a due date and at least one file",
        IsT(await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, null, new SaveTaskRequest("No date", null, null, taskFiles))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, null, new SaveTaskRequest("No file", null, taskDue))), AccountFailure.Invalid));
    var taskMade = await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, null, new SaveTaskRequest("Write the setup guide", "Cover the tools.", taskDue, taskFiles)));
    var task1 = taskMade.Value!.Weeks[0].Tasks[0];
    Check("the company creates a task in week 1", taskMade.Succeeded && task1 is { Title: "Write the setup guide", Revision: 1 } && task1.Submissions.Count == 0, SayT(taskMade));
    var taskEdited = await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, task1.TaskId, new SaveTaskRequest("Write the setup guide", "Cover the tools and the VPN.", taskDue)));
    Check("editing a task's instructions makes a new revision and keeps the old one in History", taskEdited.Value!.Weeks[0].Tasks[0] is { Revision: 2 } && await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == task1.TaskId && h.Action == "Edited" && h.DetailsJson.Contains("Cover the tools.\"") )));
    var taskPdf = "%PDF-1.7\n% task resource\n%%EOF\n"u8.ToArray();
    var submissionPdf = "%PDF-1.7\n% student work\n%%EOF\n"u8.ToArray();
    var attached = await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("brief.pdf", "application/pdf", taskPdf.Length, taskPdf)));
    var brief = attached.Value!.Weeks[0].Tasks[0].Files.Single(f => f.FileName == "brief.pdf");
    Check("a file can be attached to a task, but not without content or over 1 MB", brief.StorageState == "Available"
        && IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("notes.docx", "application/msword", 2000))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("big.pdf", "application/pdf", 2_000_000))), AccountFailure.Invalid));
    var taskDownload = await Tr(t => t.DownloadPdfAsync(studentUser, brief.FileId));
    Check("a student downloads the host company's PDF byte for byte", taskDownload.Value is { FileName: "brief.pdf" } download && download.Content.SequenceEqual(taskPdf));
    Check("a different company cannot download the task PDF", (await Tr(t => t.DownloadPdfAsync(otherCompanyAdmin, brief.FileId))).Failure == AccountFailure.NotFound);
    Check("fake content and metadata-only uploads are rejected",
        IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("fake.pdf", "application/pdf", 4, "text"u8.ToArray()))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("missing.pdf", "application/pdf", 10))), AccountFailure.Invalid));
    Check("a program is refused and a Word file must have Word content",
        IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("setup.exe", "application/pdf", taskPdf.Length, taskPdf))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("brief.docx", "application/pdf", taskPdf.Length, taskPdf))), AccountFailure.Invalid));
    Check("removing a task PDF leaves its record but blocks downloads",
        (await Tr(t => t.RemoveTaskFileAsync(companyAdmin, w1.WeekId, brief.FileId))).Succeeded
        && (await Tr(t => t.DownloadPdfAsync(studentUser, brief.FileId))).Failure == AccountFailure.NotFound
        && await WithDb(db => db.FileAssets.AnyAsync(f => f.FileId == brief.FileId && f.RemovedAt != null)));
    var removable = (await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, null, new SaveTaskRequest("Temporary task", null, taskDue, taskFiles)))).Value!.Weeks[0].Tasks.First(t => t.Title == "Temporary task");
    Check("the last file of a task cannot be removed", IsT(await Tr(t => t.RemoveTaskFileAsync(companyAdmin, w1.WeekId, removable.Files.Single().FileId)), AccountFailure.Invalid));
    Check("a task can be removed and it leaves the week", (await Tr(t => t.RemoveTaskAsync(companyAdmin, w1.WeekId, removable.TaskId))).Value!.Weeks[0].Tasks.All(t => t.Title != "Temporary task") && await WithDb(db => db.WorkTasks.AnyAsync(t => t.TaskId == removable.TaskId && t.RemovedAt != null)));
    var week2Task = (await Tr(t => t.SaveTaskAsync(companyAdmin, w2.WeekId, null, new SaveTaskRequest("Week two task", null, taskDue, taskFiles)))).Value!.Weeks[1].Tasks[0];
    Check("tasks can be added to a week that is not open yet", week2Task.Title == "Week two task");

    // student work
    Check("a student cannot submit work for a locked week", IsT(await Tr(t => t.SubmitTaskAsync(studentUser, week2Task.TaskId, new SubmitTaskRequest("Early", null, null))), AccountFailure.Invalid));
    Check("another student cannot submit work for this task", IsT(await Tr(t => t.SubmitTaskAsync(bStudentUser, task1.TaskId, new SubmitTaskRequest("Mine", null, null))), AccountFailure.Forbidden) || IsT(await Tr(t => t.SubmitTaskAsync(bStudentUser, task1.TaskId, new SubmitTaskRequest("Mine", null, null))), AccountFailure.NotFound));
    Check("a company cannot submit student work", IsT(await Tr(t => t.SubmitTaskAsync(companyAdmin, task1.TaskId, new SubmitTaskRequest("x", null, null))), AccountFailure.Forbidden));
    Check("a submission needs a description, a link or a PDF", IsT(await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest(null, null, null))), AccountFailure.Invalid));
    Check("a link must be http or https", IsT(await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("x", "javascript:alert(1)", null))), AccountFailure.Invalid));
    var sub1 = await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("First draft of the guide", "https://docs.example.invalid/guide", [new FileInput("guide.pdf", "application/pdf", submissionPdf.Length, submissionPdf)])));
    var s1 = sub1.Value!.Weeks[0].Tasks.First(t => t.TaskId == task1.TaskId).Submissions[0];
    Check("the student submits version 1 with a link and a PDF", sub1.Succeeded && s1 is { VersionNumber: 1, TaskRevision: 2, WorkUrl: "https://docs.example.invalid/guide" } && s1.Files.Count == 1, SayT(sub1));
    var pendingAgain = await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("Sent twice", null, null)));
    Check("work awaiting review cannot be replaced", IsT(pendingAgain, AccountFailure.Invalid) && pendingAgain.Message.Contains("awaiting company review"), SayT(pendingAgain));
    var workDownload = await Tr(t => t.DownloadPdfAsync(companyAdmin, s1.Files.Single().FileId));
    Check("the host company can download the student's PDF byte for byte", workDownload.Value is { FileName: "guide.pdf" } work && work.Content.SequenceEqual(submissionPdf));
    Check("a different student cannot download the submission PDF", (await Tr(t => t.DownloadPdfAsync(bStudentUser, s1.Files.Single().FileId))).Failure == AccountFailure.NotFound);
    Check("work is not reviewed until the company reviews it, and a week is not reportable yet", s1.Outcome is null);
    var earlyReport = await Tr(t => t.SubmitReportAsync(companyAdmin, w1.WeekId, new SubmitReportRequest("Good week")));
    Check("the week cannot be reported while a task is not Completed", IsT(earlyReport, AccountFailure.Invalid) && earlyReport.Message.Contains("Completed"), SayT(earlyReport));
    Check("only the company reviews work", IsT(await Tr(t => t.ReviewTaskAsync(studentUser, s1.SubmissionId, new ReviewTaskRequest("Completed", null))), AccountFailure.Forbidden));
    Check("Changes requested needs feedback", IsT(await Tr(t => t.ReviewTaskAsync(companyAdmin, s1.SubmissionId, new ReviewTaskRequest("Changes requested", " "))), AccountFailure.Invalid));
    Check("an unknown outcome is rejected", IsT(await Tr(t => t.ReviewTaskAsync(companyAdmin, s1.SubmissionId, new ReviewTaskRequest("Perfect", null))), AccountFailure.Invalid));
    var changes = await Tr(t => t.ReviewTaskAsync(companyAdmin, s1.SubmissionId, new ReviewTaskRequest("Changes requested", "Add the VPN steps")));
    Check("the company asks for changes with feedback", changes.Value!.Weeks[0].Tasks.First(t => t.TaskId == task1.TaskId) is { LatestOutcome: "Changes requested" }, SayT(changes));
    Check("a reviewed submission cannot be reviewed again", IsT(await Tr(t => t.ReviewTaskAsync(companyAdmin, s1.SubmissionId, new ReviewTaskRequest("Completed", null))), AccountFailure.Invalid));
    var revisions = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("Second draft with VPN steps", null, null)))));
    Check("one change request accepts exactly one revision, even when sent twice at once", revisions.Count(r => r.Succeeded) == 1, string.Join(" / ", revisions.Select(SayT)));
    var sub2 = revisions.First(r => r.Succeeded);
    var tv = sub2.Value!.Weeks[0].Tasks.First(t => t.TaskId == task1.TaskId);
    Check("a previous submission version keeps its downloadable PDF",
        (await Tr(t => t.DownloadPdfAsync(companyAdmin, tv.Submissions[0].Files.Single().FileId))).Value?.Content.SequenceEqual(submissionPdf) == true);
    Check("the student resubmits as version 2 and version 1 with its feedback is kept", tv.Submissions.Count == 2 && tv.Submissions[0] is { VersionNumber: 1, Feedback: "Add the VPN steps" } && tv.Submissions[1] is { VersionNumber: 2, Outcome: null }, SayT(sub2));
    Check("only the latest version can be reviewed", IsT(await Tr(t => t.ReviewTaskAsync(companyAdmin, s1.SubmissionId, new ReviewTaskRequest("Completed", null))), AccountFailure.Invalid));
    var s2Id = tv.Submissions[1].SubmissionId;
    var completedTask = await Tr(t => t.ReviewTaskAsync(companyAdmin, s2Id, new ReviewTaskRequest("Completed", "Great")));
    Check("the company marks the latest version Completed", completedTask.Value!.Weeks[0].Tasks.First(t => t.TaskId == task1.TaskId).LatestOutcome == "Completed", SayT(completedTask));
    var completedAgain = await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("Third draft", null, null)));
    Check("completed work cannot be replaced", IsT(completedAgain, AccountFailure.Invalid) && completedAgain.Message.Contains("complete"), SayT(completedAgain));
    Check("task completion does not credit any hours", completedTask.Value!.VerifiedHours == 0);

    // the weekly report unlocks the next week and locks this one
    Check("only the company reports a week", IsT(await Tr(t => t.SubmitReportAsync(studentUser, w1.WeekId, new SubmitReportRequest("x"))), AccountFailure.Forbidden));
    Check("a report needs feedback", IsT(await Tr(t => t.SubmitReportAsync(companyAdmin, w1.WeekId, new SubmitReportRequest(" "))), AccountFailure.Invalid));
    var reported = await Tr(t => t.SubmitReportAsync(companyAdmin, w1.WeekId, new SubmitReportRequest("Strong first week")));
    var rw1 = reported.Value?.Weeks[0];
    Check("the company submits the report for the full agreed 15 hours", reported.Succeeded && rw1 is { Status: "Submitted" } && rw1.Reports.Count == 1 && rw1.Reports[0] is { SubmissionNumber: 1, ReportedHours: 15 } && rw1.Reports[0].Objectives.Count == 2, SayT(reported));
    Check("submitting the report opens week 2 without waiting for verification", reported.Value!.Weeks[1].Unlocked && !reported.Value.Weeks[2].Unlocked);
    Check("a submitted week is read-only for plans, tasks, results, work and reviews",
        IsT(await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, w1.WeekId, new UpdateWeekPlanRequest("Changed", [new(null, "x")]))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.SaveTaskAsync(companyAdmin, w1.WeekId, null, new SaveTaskRequest("Late task", null, taskDue, taskFiles))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.SetObjectiveResultAsync(companyAdmin, w1.WeekId, objA, new SetObjectiveResultRequest(false, null))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("Late", null, null))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.AttachTaskFileAsync(companyAdmin, w1.WeekId, task1.TaskId, new FileInput("late.pdf", "application/pdf", 100))), AccountFailure.Invalid));
    Check("a week cannot be reported twice", IsT(await Tr(t => t.SubmitReportAsync(companyAdmin, w1.WeekId, new SubmitReportRequest("Again"))), AccountFailure.Invalid));
    Check("week 2 now accepts work from the student", (await Tr(t => t.SubmitTaskAsync(studentUser, week2Task.TaskId, new SubmitTaskRequest("Week two work", null, null)))).Succeeded);

    // supervisor verification
    var report1 = rw1!.Reports[0].ReportId;
    Check("the company, the student and the college cannot review a report", IsT(await Tr(t => t.ReviewReportAsync(companyAdmin, report1, new ReviewReportRequest("Verified", null))), AccountFailure.NotFound)
        && IsT(await Tr(t => t.ReviewReportAsync(studentUser, report1, new ReviewReportRequest("Verified", null))), AccountFailure.NotFound) && IsT(await Tr(t => t.ReviewReportAsync(adminA, report1, new ReviewReportRequest("Verified", null))), AccountFailure.NotFound));
    Check("a supervisor who is not assigned to the student cannot review", IsT(await Tr(t => t.ReviewReportAsync(secondSup.Account!.UserId, report1, new ReviewReportRequest("Verified", null))), AccountFailure.NotFound));
    Check("a revision request needs notes", IsT(await Tr(t => t.ReviewReportAsync(assignedSupUser, report1, new ReviewReportRequest("Revision requested", " "))), AccountFailure.Invalid));
    Check("an unknown decision is rejected", IsT(await Tr(t => t.ReviewReportAsync(assignedSupUser, report1, new ReviewReportRequest("Approved", null))), AccountFailure.Invalid));
    var verifies = await Task.WhenAll(Tr(t => t.ReviewReportAsync(assignedSupUser, report1, new ReviewReportRequest("Verified", "Well done"))), Tr(t => t.ReviewReportAsync(assignedSupUser, report1, new ReviewReportRequest("Verified", "Well done"))));
    var afterVerify = (await Tr(t => t.GetAsync(assignedSupUser, pid))).Value!;
    Check("two simultaneous verifications credit the week exactly once", verifies.Count(v => v.Succeeded) == 1 && afterVerify.VerifiedHours == 15 && afterVerify.VerifiedWeeks == 1, string.Join(" / ", verifies.Select(SayT)) + $" hours={afterVerify.VerifiedHours}");
    Check("the verified week carries its credited hours and the report its decision", afterVerify.Weeks[0] is { Status: "Verified", VerifiedHours: 15 } && afterVerify.Weeks[0].Reports[0] is { Decision: "Verified", Notes: "Well done" });
    Check("a verified report cannot be reviewed again", IsT(await Tr(t => t.ReviewReportAsync(assignedSupUser, report1, new ReviewReportRequest("Revision requested", "No"))), AccountFailure.Invalid));
    Check("a verified week stays read-only", IsT(await Tr(t => t.SubmitReportAsync(companyAdmin, w1.WeekId, new SubmitReportRequest("x"))), AccountFailure.Invalid));
    Check("verification is written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityType == "Report" && h.EntityId == report1 && h.Action == "Verified" && h.ActorId == assignedSupUser)));

    // a revision request earns no hours, keeps the history, and does not relock later weeks
    var week2Sub = (await Tr(t => t.GetAsync(companyAdmin, pid))).Value!.Weeks[1].Tasks[0].Submissions[0];
    await Tr(t => t.ReviewTaskAsync(companyAdmin, week2Sub.SubmissionId, new ReviewTaskRequest("Completed", null)));
    var reported2 = await Tr(t => t.SubmitReportAsync(companyAdmin, w2.WeekId, new SubmitReportRequest("Week two done")));
    var r2 = reported2.Value!.Weeks[1].Reports[0].ReportId;
    var revisionAsked = await Tr(t => t.ReviewReportAsync(assignedSupUser, r2, new ReviewReportRequest("Revision requested", "Clarify the results")));
    Check("a revision request reopens the week and credits no hours", revisionAsked.Value!.Weeks[1].Status == "Revision" && revisionAsked.Value.VerifiedHours == 15 && revisionAsked.Value.Weeks[1].VerifiedHours is null, SayT(revisionAsked));
    Check("a revision request does not relock the later weeks", revisionAsked.Value!.Weeks[2].Unlocked);
    Check("the revision-requested week accepts company work again", (await Tr(t => t.SaveTaskAsync(companyAdmin, w2.WeekId, null, new SaveTaskRequest("Fix the results", null, taskDue, taskFiles)))).Succeeded);
    var week2New = (await Tr(t => t.GetAsync(companyAdmin, pid))).Value!.Weeks[1].Tasks.First(t => t.Title == "Fix the results");
    Check("a new unreviewed task blocks resubmitting the report", IsT(await Tr(t => t.SubmitReportAsync(companyAdmin, w2.WeekId, new SubmitReportRequest("Retry"))), AccountFailure.Invalid));
    await Tr(t => t.SubmitTaskAsync(studentUser, week2New.TaskId, new SubmitTaskRequest("Results clarified", null, null)));
    var newSub = (await Tr(t => t.GetAsync(companyAdmin, pid))).Value!.Weeks[1].Tasks.First(t => t.TaskId == week2New.TaskId).Submissions[0];
    await Tr(t => t.ReviewTaskAsync(companyAdmin, newSub.SubmissionId, new ReviewTaskRequest("Completed", null)));
    var resubmitted = await Tr(t => t.SubmitReportAsync(companyAdmin, w2.WeekId, new SubmitReportRequest("Week two, revised")));
    Check("the company resubmits as report 2, and report 1 is kept", resubmitted.Value!.Weeks[1].Reports.Count == 2 && resubmitted.Value.Weeks[1].Reports[1].SubmissionNumber == 2 && resubmitted.Value.Weeks[1].Reports[0].Decision == "Revision requested", SayT(resubmitted));
    Check("an older report cannot be verified once a newer one exists", IsT(await Tr(t => t.ReviewReportAsync(assignedSupUser, r2, new ReviewReportRequest("Verified", null))), AccountFailure.Invalid));
    var r2b = resubmitted.Value!.Weeks[1].Reports[1].ReportId;
    var verified2 = await Tr(t => t.ReviewReportAsync(assignedSupUser, r2b, new ReviewReportRequest("Verified", null)));
    Check("verifying the revised report adds the week's hours once", verified2.Value!.VerifiedHours == 30 && verified2.Value.VerifiedWeeks == 2, SayT(verified2));

    // supervisor-wide report visibility
    Check("only a supervisor changes the report policy", IsT(await Tr(t => t.SetReportVisibilityAsync(studentUser, new VisibilityRequest(true))), AccountFailure.Forbidden) && IsT(await Tr(t => t.SetReportVisibilityAsync(companyAdmin, new VisibilityRequest(true))), AccountFailure.Forbidden));
    Check("the supervisor restricts report visibility", (await Tr(t => t.SetReportVisibilityAsync(assignedSupUser, new VisibilityRequest(true)))).Succeeded);
    var hidden = (await Tr(t => t.GetAsync(studentUser, pid))).Value!;
    Check("a student then sees the plan, tasks and verified totals but not statuses, results, feedback or notes",
        hidden.ReportsHidden && hidden.VerifiedHours == 30 && hidden.Weeks.All(w => w.Status == "Hidden" && w.Reports.Count == 0) && hidden.Weeks[0].Objectives.All(o => o.IsComplete is null && o.Evidence is null) && hidden.Weeks[0].Tasks.Count == 1 && hidden.Weeks[0].WorkTitle == "Onboarding");
    var companySees = (await Tr(t => t.GetAsync(companyAdmin, pid))).Value!;
    var supervisorSees = (await Tr(t => t.GetAsync(assignedSupUser, pid))).Value!;
    Check("the company and the supervisor still see everything", !companySees.ReportsHidden && companySees.Weeks[0].Status == "Verified" && companySees.Weeks[0].Reports.Count == 1 && !supervisorSees.ReportsHidden && supervisorSees.Weeks[1].Reports.Count == 2);
    Check("the restriction does not change verification or totals", (await Tr(t => t.GetAsync(adminA, pid))).Value!.VerifiedHours == 30);
    await Tr(t => t.SetReportVisibilityAsync(assignedSupUser, new VisibilityRequest(false)));
    Check("restoring visibility shows statuses and reports again", (await Tr(t => t.GetAsync(studentUser, pid))).Value is { ReportsHidden: false } shown && shown.Weeks[0].Status == "Verified" && shown.Weeks[0].Reports.Count == 1);

    // requests to end a placement early: the student or company asks, the assigned supervisor notes, the college decides
    EndRequestView OpenRequest(Outcome<PlacementView> o) => o.Value!.EndRequests!.First(r => r.Status == "Open");
    Check("a supervisor cannot ask to end a placement", IsT(await Tr(t => t.RequestEndAsync(assignedSupUser, pid, new RequestEndRequest("Withdrawal", "x"))), AccountFailure.NotFound));
    Check("another company or college cannot ask to end it", IsT(await Tr(t => t.RequestEndAsync(otherCompanyAdmin, pid, new RequestEndRequest("Termination", "x"))), AccountFailure.NotFound)
        && IsT(await Tr(t => t.RequestEndAsync(adminB, pid, new RequestEndRequest("Withdrawal", "x"))), AccountFailure.NotFound));
    Check("a student cannot ask for a termination, nor a company for a withdrawal", IsT(await Tr(t => t.RequestEndAsync(studentUser, pid, new RequestEndRequest("Termination", "x"))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.RequestEndAsync(companyAdmin, pid, new RequestEndRequest("Withdrawal", "x"))), AccountFailure.Invalid));
    Check("a request needs a reason", IsT(await Tr(t => t.RequestEndAsync(studentUser, pid, new RequestEndRequest("Withdrawal", " "))), AccountFailure.Invalid));
    var studentAsks = await Tr(t => t.RequestEndAsync(studentUser, pid, new RequestEndRequest("Withdrawal", "Family reasons")));
    Check("the student asks for a withdrawal; the placement stays active and the request waits", studentAsks.Value is { Status: "Active" } && OpenRequest(studentAsks) is { RequesterRole: "Student", EndType: "Withdrawal", CanCancel: true, CanDecide: false }, SayT(studentAsks));
    var askId = OpenRequest(studentAsks).RequestId;
    Check("the company and the supervisor see the student's request; only the college may decide",
        (await Tr(t => t.GetAsync(companyAdmin, pid))).Value!.EndRequests!.Single(r => r.Status == "Open") is { CanCancel: false, CanDecide: false, CanNote: false }
        && (await Tr(t => t.GetAsync(assignedSupUser, pid))).Value!.EndRequests!.Single(r => r.Status == "Open") is { CanNote: true, CanDecide: false }
        && (await Tr(t => t.GetAsync(adminA, pid))).Value!.EndRequests!.Single(r => r.Status == "Open") is { CanDecide: true, CanNote: false });
    Check("the college list flags the open request", (await Tr(t => t.ListAsync(adminA))).Value!.Single(p => p.PlacementId == pid).OpenEndRequest);
    Check("only one request can be open at a time", IsT(await Tr(t => t.RequestEndAsync(companyAdmin, pid, new RequestEndRequest("Termination", "x"))), AccountFailure.Conflict));
    Check("only the requester can cancel", IsT(await Tr(t => t.CancelEndRequestAsync(companyAdmin, askId)), AccountFailure.NotFound));
    Check("only the assigned supervisor can add a note", IsT(await Tr(t => t.NoteEndRequestAsync(studentUser, askId, new EndRequestNoteRequest("x"))), AccountFailure.NotFound)
        && IsT(await Tr(t => t.NoteEndRequestAsync(adminA, askId, new EndRequestNoteRequest("x"))), AccountFailure.NotFound));
    var noted = await Tr(t => t.NoteEndRequestAsync(assignedSupUser, askId, new EndRequestNoteRequest("Talked with the student; a pause may help")));
    Check("the supervisor's note is recorded and decides nothing", OpenRequest(noted) is { SupervisorNote: "Talked with the student; a pause may help", Status: "Open" } && noted.Value!.Status == "Active", SayT(noted));
    Check("only this college's administrator can decide", IsT(await Tr(t => t.DecideEndRequestAsync(adminB, askId, new DecideEndRequest("approve", null, null))), AccountFailure.NotFound)
        && IsT(await Tr(t => t.DecideEndRequestAsync(assignedSupUser, askId, new DecideEndRequest("approve", null, null))), AccountFailure.NotFound)
        && IsT(await Tr(t => t.DecideEndRequestAsync(companyAdmin, askId, new DecideEndRequest("approve", null, null))), AccountFailure.NotFound));
    Check("declining needs a note for the requester", IsT(await Tr(t => t.DecideEndRequestAsync(adminA, askId, new DecideEndRequest("decline", null, " "))), AccountFailure.Invalid));
    var declined = await Tr(t => t.DecideEndRequestAsync(adminA, askId, new DecideEndRequest("decline", null, "Try a two-week pause first")));
    Check("a declined request closes and the placement continues", declined.Value is { Status: "Active" } && declined.Value.EndRequests!.Single(r => r.RequestId == askId) is { Status: "Declined", DecisionNote: "Try a two-week pause first" }, SayT(declined));
    Check("a decided request cannot be decided, noted or cancelled again", IsT(await Tr(t => t.DecideEndRequestAsync(adminA, askId, new DecideEndRequest("approve", null, null))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.NoteEndRequestAsync(assignedSupUser, askId, new EndRequestNoteRequest("x"))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.CancelEndRequestAsync(studentUser, askId)), AccountFailure.Invalid));
    var companyAsks = await Tr(t => t.RequestEndAsync(companyAdmin, pid, new RequestEndRequest("Termination", "Repeated absences")));
    var companyAskId = OpenRequest(companyAsks).RequestId;
    Check("the student sees the company's termination request", (await Tr(t => t.GetAsync(studentUser, pid))).Value!.EndRequests!.Any(r => r.RequestId == companyAskId && r.Status == "Open"));
    var endCancelled = await Tr(t => t.CancelEndRequestAsync(companyAdmin, companyAskId));
    Check("the requester cancels their own request", endCancelled.Value!.EndRequests!.Single(r => r.RequestId == companyAskId).Status == "Cancelled" && endCancelled.Value.Status == "Active", SayT(endCancelled));
    var transferAsk = OpenRequest(await Tr(t => t.RequestEndAsync(companyAdmin, pid, new RequestEndRequest("Transfer", "The team is closing")))).RequestId;
    Check("every step is written to History", await WithDb(db => db.Histories.CountAsync(h => h.EntityType == "Placement" && h.EntityId == pid && h.Action.StartsWith("End request"))) >= 4
        && await WithDb(db => db.Histories.CountAsync(h => h.EntityType == "Placement" && h.EntityId == pid && h.Action == "End requested")) == 3);

    // ending a placement keeps its record
    Check("another college's administrator cannot end the placement", IsT(await Tr(t => t.EndAsync(adminB, pid, new EndPlacementRequest("x", "Withdrawal"))), AccountFailure.NotFound));
    Check("ending needs a reason", IsT(await Tr(t => t.EndAsync(adminA, pid, new EndPlacementRequest(" ", "Withdrawal"))), AccountFailure.Invalid));
    Check("ending needs a withdrawal, termination or transfer", IsT(await Tr(t => t.EndAsync(adminA, pid, new EndPlacementRequest("The student left the programme"))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.EndAsync(adminA, pid, new EndPlacementRequest("The student left the programme", "Paused"))), AccountFailure.Invalid));
    var ended = await Tr(t => t.EndAsync(adminA, pid, new EndPlacementRequest("The student left the programme", "Withdrawal")));
    Check("the college administrator ends the placement and its verified hours stay on record", ended.Value is { Status: "Left", VerifiedHours: 30, EndReason: "The student left the programme", EndType: "Withdrawal" } && ended.Value.EndDate is not null, SayT(ended));
    Check("ending directly closes the open request as approved", ended.Value!.EndRequests!.Single(r => r.RequestId == transferAsk) is { Status: "Approved", CanDecide: false }
        && IsT(await Tr(t => t.RequestEndAsync(studentUser, pid, new RequestEndRequest("Withdrawal", "x"))), AccountFailure.Invalid));
    Check("an ended placement accepts no more work or reports", IsT(await Tr(t => t.SubmitTaskAsync(studentUser, task1.TaskId, new SubmitTaskRequest("x", null, null))), AccountFailure.Invalid) && IsT(await Tr(t => t.SubmitReportAsync(companyAdmin, w3.WeekId, new SubmitReportRequest("x"))), AccountFailure.Invalid));
    Check("the student can start a new placement once the old one has ended", (await Tr(t => t.ListAsync(studentUser))).Value!.Count == 1);

    // =====================================================================================
    // Phase 5: evaluation, assessment, completion, certificate
    // =====================================================================================
    Console.WriteLine("\n-- completion --");
    Task<T> Cp<T>(Func<CompletionService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<CompletionService>()));
    string SayC<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsC<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    var goodScores = new EvaluationScores(5, 4, 4, 5, 4, 4, 5, 4);

    // a student whose supervisor and company are in place, with an accepted application and an active placement
    var cpStudent = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "CP-1", "cp.student@checks.invalid", supervisorId)));
    var cpUser = cpStudent.Account!.UserId;
    var cpApp = (await App(a => a.ApplyAsync(cpUser, new ApplyRequest(listingOne, oneAnswer)))).Value!;
    await App(a => a.DecideAsync(companyAdmin, cpApp.ApplicationId, new DecideRequest("Offered", null)));
    await App(a => a.RespondToOfferAsync(cpUser, cpApp.ApplicationId, new("Accepted")));
    var cpPlacement = (await Tr(t => t.ActivateAsync(adminA, cpApp.ApplicationId))).Value!;
    var cpId = cpPlacement.PlacementId;

    Check("a company cannot evaluate before every week is verified", IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores, "Good"))), AccountFailure.Invalid));
    Check("the assessment cannot come before the company evaluation", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, new AcademicAssessmentRequest("Meets requirements", "Meets requirements", "Meets requirements", "Fine"))), AccountFailure.Invalid));
    var notReady = (await Cp(c => c.GetAsync(adminA, cpId))).Value!;
    Check("the checklist shows what is missing", notReady.Checklist is { AllWeeksVerified: false, RequiredHoursMet: false, CompanyEvaluationSubmitted: false, AcademicAssessmentSubmitted: false, CanConfirm: false } && notReady.VerifiedHours == 0);
    Check("confirming too early is refused", IsC(await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(true))), AccountFailure.Invalid));

    // eight weeks reported by the company and verified by the supervisor
    var cpWeeks = cpPlacement.Weeks;
    foreach (var week in cpWeeks)
    {
        var rep = await Tr(t => t.SubmitReportAsync(companyAdmin, week.WeekId, new SubmitReportRequest($"Week {week.WeekNumber} complete")));
        var reportId = rep.Value!.Weeks[week.WeekNumber - 1].Reports[0].ReportId;
        await Tr(t => t.ReviewReportAsync(assignedSupUser, reportId, new ReviewReportRequest("Verified", null)));
    }
    var verifiedAll = (await Cp(c => c.GetAsync(adminA, cpId))).Value!;
    Check("after all eight weeks are verified the hours are met", verifiedAll.VerifiedHours == 120 && verifiedAll.Checklist is { AllWeeksVerified: true, RequiredHoursMet: true, AllTasksCompleted: true, CanConfirm: false });

    // company evaluation
    Check("a rating outside 1 to 5 is rejected", IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores with { Teamwork = 6 }, null))), AccountFailure.Invalid) && IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores with { Accuracy = 0 }, null))), AccountFailure.Invalid));
    Check("only the host company evaluates", IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(otherCompanyAdmin, cpId, new CompanyEvaluationRequest(goodScores, null))), AccountFailure.NotFound) && IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(assignedSupUser, cpId, new CompanyEvaluationRequest(goodScores, null))), AccountFailure.NotFound)
        && IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(cpUser, cpId, new CompanyEvaluationRequest(goodScores, null))), AccountFailure.NotFound));
    Check("an unsigned or malformed evaluation signature is refused", IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores, "x"))), AccountFailure.Invalid)
        && IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores, "x", "data:image/png;base64,AAAA"))), AccountFailure.Invalid));
    var evaluated = await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores, "Reliable and curious", Sig)));
    Check("the evaluation carries the company's signature with the name from its account", evaluated.Value?.CompanyEvaluation?.Signature is { Name.Length: > 0 } && evaluated.Value.Checklist.CompanyEvaluationSigned, SayC(evaluated));
    Check("the company submits the final evaluation", evaluated.Value?.CompanyEvaluation is { VersionNumber: 1, Comments: "Reliable and curious" } e1 && e1.Scores == goodScores && evaluated.Value.Checklist.CompanyEvaluationSubmitted, SayC(evaluated));

    // academic assessment
    var met = new AcademicAssessmentRequest("Meets requirements", "Meets requirements", "Meets requirements", "Solid engagement and evidence", Sig);
    Check("an unsigned assessment is refused", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met with { Signature = null })), AccountFailure.Invalid));
    Check("an unassigned supervisor cannot assess", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(secondSup.Account!.UserId, cpId, met)), AccountFailure.NotFound));
    Check("a company, a student and a college cannot assess", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(companyAdmin, cpId, met)), AccountFailure.NotFound) && IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(cpUser, cpId, met)), AccountFailure.NotFound) && IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(adminA, cpId, met)), AccountFailure.NotFound));
    Check("the assessment needs all three outcomes and notes", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met with { Learning = "Great" })), AccountFailure.Invalid) && IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met with { Notes = " " })), AccountFailure.Invalid));
    var followUp = await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met with { Evidence = "Needs follow-up" }));
    Check("the supervisor adds a separate assessment that is bound to the company evaluation", followUp.Value?.AcademicAssessment is { VersionNumber: 1, Evidence: "Needs follow-up" } a1 && a1.CompanyEvaluationId == evaluated.Value!.CompanyEvaluation!.EvaluationId && followUp.Value.CompanyEvaluation!.Scores == goodScores, SayC(followUp));
    Check("an assessment that needs follow-up does not satisfy the checklist", followUp.Value!.Checklist is { AcademicAssessmentSubmitted: true, AssessmentMatchesEvaluation: true, AllOutcomesMet: false, CanConfirm: false } && IsC(await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(true))), AccountFailure.Invalid));
    // send-backs: the college returns the assessment to the supervisor, the supervisor returns the evaluation to the company
    Check("a forwarded assessment waits for the college and cannot be resent", followUp.Value!.Stage == "College" && IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met)), AccountFailure.Invalid));
    Check("the company cannot resubmit an evaluation that was not sent back", IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores, "again", Sig))), AccountFailure.Invalid));
    Check("only the college of this placement can send the assessment back, with a reason", IsC(await Cp(c => c.ReturnToSupervisorAsync(adminB, cpId, new ReturnCompletionRequest("x"))), AccountFailure.NotFound)
        && IsC(await Cp(c => c.ReturnToSupervisorAsync(assignedSupUser, cpId, new ReturnCompletionRequest("x"))), AccountFailure.NotFound)
        && IsC(await Cp(c => c.ReturnToSupervisorAsync(adminA, cpId, new ReturnCompletionRequest("  "))), AccountFailure.Invalid));
    Check("the supervisor cannot send back what the college holds", IsC(await Cp(c => c.ReturnToCompanyAsync(assignedSupUser, cpId, new ReturnCompletionRequest("x"))), AccountFailure.Invalid));
    var toSupervisor = await Cp(c => c.ReturnToSupervisorAsync(adminA, cpId, new ReturnCompletionRequest("Evidence outcome needs the follow-up result.")));
    Check("the college sends the assessment back to the supervisor", toSupervisor.Value is { Stage: "Supervisor", Checklist.CanConfirm: false } && toSupervisor.Value.Returns!.Single() is { From: "College", To: "Supervisor", ResolvedAt: null }, SayC(toSupervisor));
    Check("the college cannot send it back twice or confirm while it is with the supervisor", IsC(await Cp(c => c.ReturnToSupervisorAsync(adminA, cpId, new ReturnCompletionRequest("again"))), AccountFailure.Invalid)
        && IsC(await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(true, Sig))), AccountFailure.Invalid));
    Check("the company does not see a return between the college and the supervisor", (await Cp(c => c.GetAsync(companyAdmin, cpId))).Value!.Returns!.Count == 0 && (await Cp(c => c.GetAsync(cpUser, cpId))).Value!.Returns is null);
    var metAgain = await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met));
    Check("a new assessment (version 2) with every outcome met satisfies it", metAgain.Value is { AcademicAssessment.VersionNumber: 2, Checklist.CanConfirm: true }, SayC(metAgain));
    Check("a forwarded assessment that meets every outcome is final", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met with { Notes = "Changed my mind" })), AccountFailure.Invalid)
        && (await Cp(c => c.GetAsync(assignedSupUser, cpId))).Value!.AcademicAssessment!.VersionNumber == 2);
    Check("forwarding the revised assessment closes the college's return", metAgain.Value!.Returns!.Single().ResolvedAt is not null && metAgain.Value.Stage == "College");
    await Cp(c => c.ReturnToSupervisorAsync(adminA, cpId, new ReturnCompletionRequest("Ask the company to explain the teamwork rating.")));
    var toCompany = await Cp(c => c.ReturnToCompanyAsync(assignedSupUser, cpId, new ReturnCompletionRequest("Please explain the teamwork rating.")));
    Check("the supervisor can send it on to the company, which closes the college's return", toCompany.Value is { Stage: "Company" } && toCompany.Value.Returns!.Count(r => r.ResolvedAt is null) == 1 && toCompany.Value.Returns!.Last() is { From: "Supervisor", To: "Company" }, SayC(toCompany));
    Check("the company sees only the return sent to it", (await Cp(c => c.GetAsync(companyAdmin, cpId))).Value!.Returns!.Single() is { To: "Company", Reason: "Please explain the teamwork rating." });
    Check("the supervisor cannot forward while the evaluation is with the company", IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met)), AccountFailure.Invalid));
    var reEvaluated = await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores with { Teamwork = 5 }, "Updated after reflection", Sig)));
    Check("a newer company evaluation means the earlier assessment no longer matches", reEvaluated.Value is { CompanyEvaluation.VersionNumber: 2, Checklist.AssessmentMatchesEvaluation: false, Checklist.CanConfirm: false, Stage: "Supervisor" } && reEvaluated.Value.Returns!.All(r => r.ResolvedAt is not null));
    Check("the supervisor must assess the newer evaluation", (await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met))).Value is { AcademicAssessment.VersionNumber: 3, Checklist.CanConfirm: true });

    // who sees what
    var viewAs = async (Guid who) => (await Cp(c => c.GetAsync(who, cpId))).Value!;
    var asStudent = await viewAs(cpUser); var asCompany = await viewAs(companyAdmin); var asSupervisor = await viewAs(assignedSupUser); var asCollege = await viewAs(adminA);
    Check("the company sees its evaluation but not the academic assessment", asCompany.CompanyEvaluation is not null && asCompany.AcademicAssessment is null);
    Check("the supervisor reads the company evaluation and their own assessment", asSupervisor.CompanyEvaluation is not null && asSupervisor.AcademicAssessment is not null);
    Check("the college reviews both and the checklist", asCollege.CompanyEvaluation is not null && asCollege.AcademicAssessment is not null && asCollege.Checklist.CanConfirm);
    Check("the student sees neither evaluation", asStudent.CompanyEvaluation is null && asStudent.AcademicAssessment is null);
    Check("another college and another student cannot read it", IsC(await Cp(c => c.GetAsync(adminB, cpId)), AccountFailure.NotFound) && IsC(await Cp(c => c.GetAsync(bStudentUser, cpId)), AccountFailure.NotFound));

    // college confirmation and the certificate
    Check("an explicit confirmation is required", IsC(await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(false))), AccountFailure.Invalid));
    Check("only this college's administrator can confirm", IsC(await Cp(c => c.ConfirmCompletionAsync(adminB, cpId, new ConfirmCompletionRequest(true))), AccountFailure.NotFound) && IsC(await Cp(c => c.ConfirmCompletionAsync(assignedSupUser, cpId, new ConfirmCompletionRequest(true))), AccountFailure.NotFound)
        && IsC(await Cp(c => c.ConfirmCompletionAsync(companyAdmin, cpId, new ConfirmCompletionRequest(true))), AccountFailure.NotFound));
    var lateAsk = await Tr(t => t.RequestEndAsync(cpUser, cpId, new RequestEndRequest("Transfer", "Moving city")));
    Check("an open request does not block completion", lateAsk.Succeeded, SayT(lateAsk));
    // An assessment saved before signatures were required: it blocks completion until its author signs it.
    await WithDb(db => db.Evaluations.Where(e => e.PlacementId == cpId && e.Kind != "Company").ExecuteUpdateAsync(s => s.SetProperty(e => e.SignaturePng, (byte[]?)null).SetProperty(e => e.SignerName, (string?)null).SetProperty(e => e.SignerTitle, (string?)null).SetProperty(e => e.SignedAt, (DateTime?)null)));
    var unsignedView = await viewAs(assignedSupUser);
    Check("an unsigned older assessment blocks completion and asks its author to sign", unsignedView.Checklist is { AcademicAssessmentSigned: false, CanConfirm: false } && unsignedView.SignaturePending == "Academic" && (await viewAs(adminA)).SignaturePending is null);
    Check("only the supervisor who wrote it can sign it later", IsC(await Cp(c => c.SignLatestAsync(companyAdmin, cpId, new SignEvaluationRequest("Academic", Sig))), AccountFailure.NotFound) || IsC(await Cp(c => c.SignLatestAsync(companyAdmin, cpId, new SignEvaluationRequest("Academic", Sig))), AccountFailure.Forbidden));
    var signedLater = await Cp(c => c.SignLatestAsync(assignedSupUser, cpId, new SignEvaluationRequest("Academic", Sig)));
    Check("signing later keeps the version and unblocks completion", signedLater.Value is { AcademicAssessment.VersionNumber: 3, Checklist: { AcademicAssessmentSigned: true, CanConfirm: true } }, SayC(signedLater));
    Check("the college must sign to issue the certificate", IsC(await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(true))), AccountFailure.Invalid));
    var completionResult = await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(true, Sig)));
    Check("completing the placement closes its open request", (await Tr(t => t.GetAsync(adminA, cpId))).Value!.EndRequests!.Single() is { Status: "Cancelled", DecisionNote: "Closed because the placement was completed." });
    var cert = completionResult.Value?.Certificate;
    Check("the college confirms completion and the certificate is issued", completionResult.Value is { Status: "Completed", VerifiedHours: 120 } && cert is { VerifiedHours: 120, CollegeName: "College A Renamed", CompanyName: "Company One", RoleTitle: "Backend Intern Renamed", StudentNumber: "CP-1" } && cert.SerialNumber.StartsWith("BW-"), SayC(completionResult));
    Check("the certificate carries three signatures: company, supervisor and college", cert!.Signatures.Select(x => x.Role).SequenceEqual(["Company", "Supervisor", "College"]) && cert.Signatures.All(x => x.Name.Length > 0 && x.Title.Length > 0 && x.Image.StartsWith("data:image/png;base64,")));
    Check("the student receives the certificate", (await viewAs(cpUser)).Certificate?.SerialNumber == cert!.SerialNumber && (await viewAs(assignedSupUser)).Certificate is not null && (await viewAs(companyAdmin)).Certificate is not null);
    Check("a completed placement cannot be completionResult, evaluated or assessed again", IsC(await Cp(c => c.ConfirmCompletionAsync(adminA, cpId, new ConfirmCompletionRequest(true))), AccountFailure.Invalid)
        && IsC(await Cp(c => c.SubmitCompanyEvaluationAsync(companyAdmin, cpId, new CompanyEvaluationRequest(goodScores, null))), AccountFailure.Invalid) && IsC(await Cp(c => c.SubmitAcademicAssessmentAsync(assignedSupUser, cpId, met)), AccountFailure.Invalid));
    Check("a completed placement accepts no more training work", IsC(await Tr(t => t.SubmitReportAsync(companyAdmin, cpWeeks[0].WeekId, new SubmitReportRequest("x"))), AccountFailure.Invalid));
    await WithDb(db => db.UserAccounts.Where(u => u.UserId == cpUser).ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, "Renamed Student")));
    await WithDb(db => db.Organizations.Where(o => o.OrganizationId == collegeAId).ExecuteUpdateAsync(s => s.SetProperty(o => o.Name, "College A Changed Again")));
    var certLater = (await viewAs(cpUser)).Certificate!;
    Check("later changes to names never change an issued certificate", certLater.StudentName == "Synthetic Student" && certLater.CollegeName == "College A Renamed" && certLater.SerialNumber == cert.SerialNumber);
    Check("completion is written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityType == "Placement" && h.EntityId == cpId && h.Action == "Completion confirmed")));
    Check("the placement keeps its weeks, reports and verified hours", (await Tr(t => t.GetAsync(cpUser, cpId))).Value is { Status: "Completed", VerifiedHours: 120, VerifiedWeeks: 8 });

    // =====================================================================================
    // Phase 6: QR attendance
    // =====================================================================================
    Console.WriteLine("\n-- attendance --");
    Task<T> At<T>(Func<AttendanceService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<AttendanceService>()));
    string SayAt<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsAt<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    async Task<(Guid User, Guid Placement)> ActiveIntern(string number, string email)
    {
        var created = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, number, email, supervisorId)));
        var user = created.Account!.UserId;
        var application = (await App(a => a.ApplyAsync(user, new ApplyRequest(listingOne, oneAnswer)))).Value!;
        await App(a => a.DecideAsync(companyAdmin, application.ApplicationId, new DecideRequest("Offered", null)));
        await App(a => a.RespondToOfferAsync(user, application.ApplicationId, new("Accepted")));
        return (user, (await Tr(t => t.ActivateAsync(adminA, application.ApplicationId))).Value!.PlacementId);
    }
    var (atUser1, atPlacement1) = await ActiveIntern("AT-1", "at.one@checks.invalid");
    var (atUser2, atPlacement2) = await ActiveIntern("AT-2", "at.two@checks.invalid");
    var (atUser3, atPlacement3) = await ActiveIntern("AT-3", "at.three@checks.invalid");
    var (atUser4, atPlacement4) = await ActiveIntern("AT-4", "at.four@checks.invalid");

    // issuing
    Check("a student cannot issue a code", IsAt(await At(a => a.IssueAsync(atUser1, new IssueCodeRequest("Shared", "CheckIn", null))), AccountFailure.Forbidden));
    Check("an individual code needs one of the company's active placements", IsAt(await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", null))), AccountFailure.NotFound)
        && IsAt(await At(a => a.IssueAsync(otherCompanyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement1))), AccountFailure.NotFound)
        && IsAt(await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", cpId))), AccountFailure.NotFound));
    Check("a shared code needs active interns", IsAt(await At(a => a.IssueAsync(otherCompanyAdmin, new IssueCodeRequest("Shared", "CheckIn", null))), AccountFailure.Invalid));
    Check("an unknown kind or action is rejected", IsAt(await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Group", "CheckIn", null))), AccountFailure.Invalid) && IsAt(await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Shared", "Lunch", null))), AccountFailure.Invalid));
    var codeIn = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement1)));
    Check("the company issues an individual code that lives exactly two minutes", codeIn.Succeeded && (codeIn.Value!.ExpiresAt - codeIn.Value.IssuedAt) == TimeSpan.FromSeconds(120), SayAt(codeIn));
    Check("only a hash of the code is stored, never the code", await WithDb(async db =>
    {
        var row = await db.QrSessions.AsNoTracking().FirstAsync(s => s.SessionId == codeIn.Value!.SessionId);
        var raw = Convert.FromBase64String(codeIn.Value!.Token);
        return row.TokenHash.SequenceEqual(System.Security.Cryptography.SHA256.HashData(raw)) && !row.TokenHash.SequenceEqual(raw);
    }));
    Check("the company lists its open codes without their tokens", (await At(a => a.ListOpenCodesAsync(companyAdmin))).Value!.Any(c => c.SessionId == codeIn.Value!.SessionId) && !(await At(a => a.ListOpenCodesAsync(otherCompanyAdmin))).Value!.Any());

    // scanning an individual code
    Check("a student cannot scan an individual code", IsAt(await At(a => a.RedeemAsync(atUser1, new RedeemCodeRequest(codeIn.Value!.Token))), AccountFailure.Forbidden));
    Check("another company cannot scan it", IsAt(await At(a => a.RedeemAsync(otherCompanyAdmin, new RedeemCodeRequest(codeIn.Value!.Token))), AccountFailure.Forbidden));
    Check("a code that is not a valid token is rejected", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest("not-a-code"))), AccountFailure.Invalid) && IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(Convert.ToBase64String(new byte[32])))), AccountFailure.Invalid));
    var scanned = await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(codeIn.Value!.Token)));
    Check("the company scans the intern's code and a Present check-in is recorded", scanned.Value is { Status: "Present", CheckInAt: not null, CheckOutAt: null }, SayAt(scanned));
    Check("an individual code can be used only once", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(codeIn.Value!.Token))), AccountFailure.Invalid));
    var codeIn2 = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement1)));
    Check("a second check-in on the same day is not recorded", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(codeIn2.Value!.Token))), AccountFailure.Invalid));
    var outFirst = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckOut", atPlacement2)));
    Check("a check-out without a check-in is not recorded", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(outFirst.Value!.Token))), AccountFailure.Invalid));
    var codeOut = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckOut", atPlacement1)));
    var scannedOut = await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(codeOut.Value!.Token)));
    Check("the check-out completes the day", scannedOut.Value is { CheckInAt: not null, CheckOutAt: not null } && scannedOut.Value.CheckOutAt >= scannedOut.Value.CheckInAt, SayAt(scannedOut));
    var codeOut2 = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckOut", atPlacement1)));
    Check("a second check-out is not recorded", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(codeOut2.Value!.Token))), AccountFailure.Invalid));

    // replaced, closed and expired codes
    var first = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement2)));
    var second = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement2)));
    Check("issuing a new code replaces the earlier one", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(first.Value!.Token))), AccountFailure.Invalid));
    Check("another company cannot close a code", IsAt(await At(a => a.CloseAsync(otherCompanyAdmin, second.Value!.SessionId)), AccountFailure.NotFound) && IsAt(await At(a => a.CloseAsync(atUser2, second.Value!.SessionId)), AccountFailure.Forbidden));
    Check("the company closes a code, which then cannot be scanned", (await At(a => a.CloseAsync(companyAdmin, second.Value!.SessionId))).Succeeded && IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(second.Value!.Token))), AccountFailure.Invalid));
    var expiring = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement2)));
    await WithDb(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE attendance.QrSession SET IssuedAt = DATEADD(minute, -3, IssuedAt), ExpiresAt = DATEADD(minute, -3, ExpiresAt) WHERE SessionId = {expiring.Value!.SessionId}"));
    var late = await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(expiring.Value!.Token)));
    Check("a code is refused after two minutes", IsAt(late, AccountFailure.Invalid) && late.Message.Contains("expired"), SayAt(late));
    var oldDay = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement2)));
    await WithDb(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE attendance.QrSession SET TrainingDate = DATEADD(day, -1, TrainingDate) WHERE SessionId = {oldDay.Value!.SessionId}"));
    Check("a code from another day is refused", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(oldDay.Value!.Token))), AccountFailure.Invalid));

    // two scans of one individual code at the same moment: one wins
    var raceCode = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", atPlacement2)));
    var raced = await Task.WhenAll(At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(raceCode.Value!.Token))), At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(raceCode.Value!.Token))));
    Check("two simultaneous scans of one code record exactly one check-in", raced.Count(r => r.Succeeded) == 1 && await WithDb(db => db.AttendanceRecords.CountAsync(r => r.PlacementId == atPlacement2)) == 1, string.Join(" / ", raced.Select(SayAt)));

    // shared codes are scanned from the student's account, once each
    var shared = await At(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Shared", "CheckIn", null)));
    Check("the company cannot scan a shared code", IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(shared.Value!.Token))), AccountFailure.Forbidden));
    Check("a student with no placement at this company cannot use the code", IsAt(await At(a => a.RedeemAsync(bStudentUser, new RedeemCodeRequest(shared.Value!.Token))), AccountFailure.Invalid));
    var sharedScan1 = await At(a => a.RedeemAsync(atUser3, new RedeemCodeRequest(shared.Value!.Token)));
    Check("a student scans the shared code from their own account", sharedScan1.Value is { Status: "Present", CheckInAt: not null } && sharedScan1.Value.PlacementId == atPlacement3, SayAt(sharedScan1));
    var sharedScan4 = await At(a => a.RedeemAsync(atUser4, new RedeemCodeRequest(shared.Value!.Token)));
    Check("the same shared code works once for each other intern, with a separate record", sharedScan4.Value is { Status: "Present" } && sharedScan4.Value.PlacementId == atPlacement4 && sharedScan4.Value.RecordId != sharedScan1.Value!.RecordId, SayAt(sharedScan4));
    Check("a student cannot scan the same shared code twice", IsAt(await At(a => a.RedeemAsync(atUser3, new RedeemCodeRequest(shared.Value!.Token))), AccountFailure.Invalid));
    Check("the company can close the shared code", (await At(a => a.CloseAsync(companyAdmin, shared.Value!.SessionId))).Succeeded && IsAt(await At(a => a.RedeemAsync(atUser1, new RedeemCodeRequest(shared.Value!.Token))), AccountFailure.Invalid));

    // corrections
    var recordId = scannedOut.Value!.RecordId;
    Check("a student asks for a correction on their own day", (await At(a => a.RequestCorrectionAsync(atUser1, recordId, new RequestCorrectionBody("I arrived at 9 not 10")))).Value!.OpenRequest is { Reason: "I arrived at 9 not 10" });
    Check("another student cannot request a correction for it", IsAt(await At(a => a.RequestCorrectionAsync(atUser2, recordId, new RequestCorrectionBody("x"))), AccountFailure.NotFound));
    Check("only one request can be open for a day", IsAt(await At(a => a.RequestCorrectionAsync(atUser1, recordId, new RequestCorrectionBody("again"))), AccountFailure.Duplicate));
    var atRecord2 = (await At(x => x.ListAsync(atUser2, atPlacement2))).Value!.First().RecordId;
    Check("a correction request needs a reason", IsAt(await At(a => a.RequestCorrectionAsync(atUser2, atRecord2, new RequestCorrectionBody(" "))), AccountFailure.Invalid));
    var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
    Check("a correction needs a status and a reason", IsAt(await At(a => a.CorrectAsync(companyAdmin, new CorrectAttendanceRequest(atPlacement1, today, "Excused", " "))), AccountFailure.Invalid) && IsAt(await At(a => a.CorrectAsync(companyAdmin, new CorrectAttendanceRequest(atPlacement1, today, "Late", "x"))), AccountFailure.Invalid));
    Check("a student and another company cannot record a correction", IsAt(await At(a => a.CorrectAsync(atUser1, new CorrectAttendanceRequest(atPlacement1, today, "Present", "x"))), AccountFailure.Forbidden) && IsAt(await At(a => a.CorrectAsync(otherCompanyAdmin, new CorrectAttendanceRequest(atPlacement1, today, "Present", "x"))), AccountFailure.NotFound));
    Check("a future date is refused", IsAt(await At(a => a.CorrectAsync(companyAdmin, new CorrectAttendanceRequest(atPlacement1, today.AddDays(2), "Present", "x"))), AccountFailure.Invalid));
    Check("a date before the placement started is refused", IsAt(await At(a => a.CorrectAsync(companyAdmin, new CorrectAttendanceRequest(atPlacement1, today.AddDays(-30), "Present", "x"))), AccountFailure.Invalid));
    var corrected = await At(a => a.CorrectAsync(companyAdmin, new CorrectAttendanceRequest(atPlacement1, today, "Excused", "Medical note provided")));
    Check("the company corrects the day with a reason, which resolves the student's request", corrected.Value is { Status: "Excused", CorrectionReason: "Medical note provided", OpenRequest: null }, SayAt(corrected));
    Check("the correction keeps the earlier status in History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == recordId && h.Action == "Correction" && h.DetailsJson.Contains("\"before\":\"Present\"") && h.DetailsJson.Contains("\"after\":\"Excused\""))));
    var unrecorded = await At(a => a.ListAsync(atUser3, atPlacement3));
    Check("a day with no record is simply unrecorded, never absent", unrecorded.Value!.Count == 1 && (await At(a => a.ListAsync(companyAdmin, atPlacement2))).Value!.All(r => r.TrainingDate == today));

    // who reads attendance, and the hours rule
    Check("the student, company, supervisor and college read a placement's attendance", (await At(a => a.ListAsync(atUser1, atPlacement1))).Succeeded && (await At(a => a.ListAsync(companyAdmin, atPlacement1))).Succeeded
        && (await At(a => a.ListAsync(assignedSupUser, atPlacement1))).Succeeded && (await At(a => a.ListAsync(adminA, atPlacement1))).Succeeded);
    Check("another student, another company, another college and an unassigned supervisor cannot", IsAt(await At(a => a.ListAsync(atUser2, atPlacement1)), AccountFailure.NotFound) && IsAt(await At(a => a.ListAsync(otherCompanyAdmin, atPlacement1)), AccountFailure.NotFound)
        && IsAt(await At(a => a.ListAsync(adminB, atPlacement1)), AccountFailure.NotFound) && IsAt(await At(a => a.ListAsync(secondSup.Account!.UserId, atPlacement1)), AccountFailure.NotFound));
    var afterAttendance = (await Tr(t => t.GetAsync(atUser1, atPlacement1))).Value!;
    Check("attendance never adds, deducts or verifies hours or changes the weeks", afterAttendance.VerifiedHours == 0 && afterAttendance.VerifiedWeeks == 0 && afterAttendance.Weeks.All(w => w.Status == "Draft" && w.VerifiedHours is null));
    Check("attendance actions are written to History", await WithDb(async db => await db.Histories.CountAsync(h => h.EntityType == "Attendance") >= 6));

    // =====================================================================================
    // Phase 7: academic meetings and the student's combined meetings page
    // =====================================================================================
    Console.WriteLine("\n-- academic meetings --");
    Task<T> Mt<T>(Func<MeetingService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<MeetingService>()));
    string SayM<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsM<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    AcademicMeetingDetails Zoom(string title = "Progress check", int days = 4, string url = "https://us02web.zoom.us/j/84251234567") => new(title, DateTime.UtcNow.AddDays(days), 30, url, "Bring your logbook");

    // a student with a supervisor and a company interview too
    var mtStudent = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "MT-1", "mt.student@checks.invalid", supervisorId)));
    var mtUser = mtStudent.Account!.UserId; var mtStudentId = mtStudent.Account.ProfileId!.Value;
    var mtApp = (await App(a => a.ApplyAsync(mtUser, new ApplyRequest(listingOne, oneAnswer)))).Value!;
    var mtInterview = (await Iv(i => i.RequestAsync(companyAdmin, mtApp.ApplicationId, Online()))).Value!;

    Check("a student, a company and a college administrator cannot request an academic meeting", IsM(await Mt(m => m.RequestAsync(mtUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom()))), AccountFailure.Forbidden)
        && IsM(await Mt(m => m.RequestAsync(companyAdmin, new RequestAcademicMeetingRequest(mtStudentId, Zoom()))), AccountFailure.Forbidden) && IsM(await Mt(m => m.RequestAsync(adminA, new RequestAcademicMeetingRequest(mtStudentId, Zoom()))), AccountFailure.Forbidden));
    Check("a supervisor cannot request a meeting with a student who is not assigned to them", IsM(await Mt(m => m.RequestAsync(secondSup.Account!.UserId, new RequestAcademicMeetingRequest(mtStudentId, Zoom()))), AccountFailure.NotFound));
    foreach (var (label, url) in new[] { ("a non-Zoom host", "https://example.invalid/j/12345"), ("an insecure Zoom link", "http://zoom.us/j/12345"), ("a look-alike host", "https://zoom.us.evil.invalid/j/12345"), ("a Zoom path that is not a meeting", "https://zoom.us/account/12345"), ("an empty meeting id", "https://zoom.us/j/") })
        Check($"{label} is rejected", IsM(await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom(url: url)))), AccountFailure.Invalid));
    Check("a missing title, a time in the past and an odd duration are rejected", IsM(await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom(title: " ")))), AccountFailure.Invalid)
        && IsM(await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom(days: -1)))), AccountFailure.Invalid)
        && IsM(await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom() with { DurationMinutes = 20 }))), AccountFailure.Invalid));
    var meetingMade = await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom())));
    var amid = meetingMade.Value?.MeetingId ?? Guid.Empty;
    Check("the assigned supervisor requests a Zoom meeting, before any placement", meetingMade.Succeeded && meetingMade.Value is { Status: "Requested", RevisionNumber: 1, CanChange: true, MeetingUrl: "https://us02web.zoom.us/j/84251234567" } && !await WithDb(db => db.Placements.AnyAsync(p => p.StudentId == mtStudentId)), SayM(meetingMade));
    Check("a 90 minute academic meeting is allowed (an interview cannot be that long)", (await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom("Long review", 6) with { DurationMinutes = 90 })))).Succeeded);

    // the student's combined page
    var combined = (await Mt(m => m.ListForStudentAsync(mtUser))).Value!;
    Check("the student's page lists the academic meeting and the company interview together", combined.Any(c => c.MeetingId == amid && c.Kind == "Academic") && combined.Any(c => c.MeetingId == mtInterview.MeetingId && c.Kind == "Interview"));
    Check("each line says who organised it", combined.First(c => c.MeetingId == amid) is { OrganizerType: "Academic supervisor", Organizer: "Synthetic Supervisor" } && combined.First(c => c.MeetingId == mtInterview.MeetingId) is { OrganizerType: "Company", Organizer: "Company One" });
    Check("an interview keeps its own format and link and is not turned into a Zoom meeting", combined.First(c => c.MeetingId == mtInterview.MeetingId) is { Mode: "Online", MeetingUrl: "https://meet.example.invalid/room-1" });
    Check("a supervisor never sees company interviews and a company never sees academic meetings", (await Mt(m => m.ListForSupervisorAsync(assignedSupUser))).Value!.All(v => v.MeetingId != mtInterview.MeetingId) && !(await Iv(i => i.ListForCompanyAsync(companyAdmin))).Value!.Any(v => v.MeetingId == amid));
    Check("another student sees neither", !(await Mt(m => m.ListForStudentAsync(studentUser))).Value!.Any(c => c.MeetingId == amid || c.MeetingId == mtInterview.MeetingId));

    // responding
    var amView = combined.First(c => c.MeetingId == amid);
    Check("another student cannot respond to the meeting", IsM(await Mt(m => m.RespondAsync(studentUser, amid, new InterviewResponseBody(amView.RowVersion, "Confirm", null, null))), AccountFailure.NotFound));
    Check("a supervisor cannot respond for the student", IsM(await Mt(m => m.RespondAsync(assignedSupUser, amid, new InterviewResponseBody(amView.RowVersion, "Confirm", null, null))), AccountFailure.Forbidden));
    var asked = await Mt(m => m.RespondAsync(mtUser, amid, new InterviewResponseBody(amView.RowVersion, "RequestAnotherTime", DateTime.UtcNow.AddDays(7), "Exam week")));
    Check("the student asks for another time", asked.Value is { Status: "Reschedule requested", AlternativeStartsAt: not null, CanRespond: false }, SayM(asked));
    var revisedMeeting = await Mt(m => m.ReviseAsync(assignedSupUser, amid, new ReviseAcademicMeetingRequest(asked.Value!.RowVersion, Zoom("Progress check", 8, "https://zoom.us/my/ahmad.office"))));
    Check("the supervisor revises it, which needs a fresh confirmation, and the old link is kept in History", revisedMeeting.Value is { Status: "Requested", RevisionNumber: 2, AlternativeStartsAt: null } && await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == amid && h.Action == "Revised" && h.DetailsJson.Contains("84251234567"))), SayM(revisedMeeting));
    Check("a stale version is a conflict", IsM(await Mt(m => m.ReviseAsync(assignedSupUser, amid, new ReviseAcademicMeetingRequest(meetingMade.Value!.RowVersion, Zoom()))), AccountFailure.Conflict));
    var confirmedMeeting = await Mt(m => m.RespondAsync(mtUser, amid, new InterviewResponseBody(revisedMeeting.Value!.RowVersion, "Confirm", null, null)));
    Check("the student confirms the revised meeting", confirmedMeeting.Value is { Status: "Confirmed", CanRespond: false }, SayM(confirmedMeeting));

    // an interview answered from the combined page updates the original interview
    var interviewLine = (await Mt(m => m.ListForStudentAsync(mtUser))).Value!.First(c => c.MeetingId == mtInterview.MeetingId);
    var interviewResponse = await Mt(m => m.RespondAsync(mtUser, mtInterview.MeetingId, new InterviewResponseBody(interviewLine.RowVersion, "Confirm", null, null)));
    Check("answering an interview from the combined page confirms the original interview", interviewResponse.Value is { Kind: "Interview", Status: "Confirmed" } && (await Iv(i => i.ListForCompanyAsync(companyAdmin))).Value!.First(v => v.MeetingId == mtInterview.MeetingId).Status == "Confirmed", SayM(interviewResponse));
    Check("no copy of the interview was created", await WithDb(db => db.Meetings.CountAsync(m => m.ApplicationId == mtApp.ApplicationId)) == 1);

    // completing and cancelling
    var draftMeeting = (await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom("Draft", 9))))).Value!;
    Check("only a confirmed meeting can be completed", IsM(await Mt(m => m.CompleteAsync(assignedSupUser, draftMeeting.MeetingId, new InterviewVersionBody(draftMeeting.RowVersion))), AccountFailure.Invalid));
    var current3 = (await Mt(m => m.ListForSupervisorAsync(assignedSupUser))).Value!.First(v => v.MeetingId == amid);
    var done = await Mt(m => m.CompleteAsync(assignedSupUser, amid, new InterviewVersionBody(current3.RowVersion)));
    Check("the supervisor marks a confirmed meeting completed", done.Value is { Status: "Completed", CanChange: false }, SayM(done));
    Check("a completed meeting cannot be revised, cancelled or answered", IsM(await Mt(m => m.ReviseAsync(assignedSupUser, amid, new ReviseAcademicMeetingRequest(done.Value!.RowVersion, Zoom()))), AccountFailure.Invalid) && IsM(await Mt(m => m.CancelAsync(assignedSupUser, amid, new InterviewVersionBody(done.Value!.RowVersion))), AccountFailure.Invalid));
    var toCancel = (await Mt(m => m.ListForSupervisorAsync(assignedSupUser))).Value!.First(v => v.Title == "Long review");
    var cancelledMeeting = await Mt(m => m.CancelAsync(assignedSupUser, toCancel.MeetingId, new InterviewVersionBody(toCancel.RowVersion)));
    Check("the supervisor cancels a meeting, which stays on record", cancelledMeeting.Value is { Status: "Cancelled", CanChange: false } && (await Mt(m => m.ListForStudentAsync(mtUser))).Value!.Any(c => c.MeetingId == toCancel.MeetingId && c.Status == "Cancelled" && c.ReadOnly), SayM(cancelledMeeting));

    // reassignment keeps the record and does not hand it on
    var openMeeting = (await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom("Open at reassignment", 10))))).Value!;
    Check("the college reassigns the student to another supervisor", (await Manage(m => m.AssignSupervisorAsync(adminA, mtStudentId, secondSupId))).Succeeded);
    var studentView = (await Mt(m => m.ListForStudentAsync(mtUser))).Value!;
    Check("the student keeps the earlier meetings, read-only, and cannot respond to them", studentView.Where(c => c.Kind == "Academic").All(c => c.ReadOnly) && IsM(await Mt(m => m.RespondAsync(mtUser, openMeeting.MeetingId, new InterviewResponseBody(openMeeting.RowVersion, "Confirm", null, null))), AccountFailure.Invalid));
    Check("the former supervisor still sees them but cannot change them", (await Mt(m => m.ListForSupervisorAsync(assignedSupUser))).Value!.Any(v => v.MeetingId == openMeeting.MeetingId && !v.CanChange)
        && IsM(await Mt(m => m.ReviseAsync(assignedSupUser, openMeeting.MeetingId, new ReviseAcademicMeetingRequest(openMeeting.RowVersion, Zoom()))), AccountFailure.Invalid) && IsM(await Mt(m => m.RequestAsync(assignedSupUser, new RequestAcademicMeetingRequest(mtStudentId, Zoom()))), AccountFailure.NotFound));
    Check("the new supervisor sees none of the earlier supervisor's meetings or links", (await Mt(m => m.ListForSupervisorAsync(secondSup.Account!.UserId))).Value!.Count == 0 && IsM(await Mt(m => m.ReviseAsync(secondSup.Account!.UserId, openMeeting.MeetingId, new ReviseAcademicMeetingRequest(openMeeting.RowVersion, Zoom()))), AccountFailure.NotFound));
    var newOne = await Mt(m => m.RequestAsync(secondSup.Account!.UserId, new RequestAcademicMeetingRequest(mtStudentId, Zoom("New supervisor intro", 5, "https://zoom.us/j/99887766"))));
    Check("the new supervisor can request their own meeting, which the student can answer", newOne.Succeeded && (await Mt(m => m.RespondAsync(mtUser, newOne.Value!.MeetingId, new InterviewResponseBody(newOne.Value.RowVersion, "Confirm", null, null)))).Value is { Status: "Confirmed" }, SayM(newOne));
    Check("meetings change no application decision, hour or attendance", (await App(a => a.GetAsync(mtUser, mtApp.ApplicationId))).Value!.Status == "Pending" && !await WithDb(db => db.AttendanceRecords.AnyAsync(r => r.PlacementId == Guid.Empty)));
    Check("meeting actions are written to History", await WithDb(async db => await db.Histories.CountAsync(h => h.EntityType == "Meeting" && h.EntityId == amid) >= 5));

    // =====================================================================================
    // Phase 8: support tickets
    // =====================================================================================
    Console.WriteLine("\n-- tickets --");
    Task<T> Tk<T>(Func<TicketService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<TicketService>()));
    string SayK<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsK<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    OpenTicketRequest Topic(string subject = "Question about my training", Guid? placement = null) => new(subject, "Training", "Can you help me with this?", placement, null, null);

    // who receives what
    var supUserB = (await Run(s => s.CreateSupervisorAsync(adminB, Sup(collegeBId, "tk.sup.b@checks.invalid")))).Account!.UserId;
    var studentTicket = await Tk(t => t.OpenAsync(studentUser, Topic()));
    var tid = studentTicket.Value?.Ticket.TicketId ?? Guid.Empty;
    Check("a student's ticket starts In progress and goes to their assigned supervisor", studentTicket.Value?.Ticket is { Status: "In progress", RecipientRole: "Supervisor", WaitingForAssignment: false, HandlerName: "Synthetic Supervisor", IsMine: true } && studentTicket.Value.Entries.Count == 1 && studentTicket.Value.Entries[0].Action == "Opened", SayK(studentTicket));
    Check("the assigned supervisor sees it in their inbox", (await Tk(t => t.ListAsync(assignedSupUser, "inbox", null))).Value!.Any(x => x.TicketId == tid));
    Check("no one else sees it: another supervisor, the college, the company, Platform Admin or another student", IsK(await Tk(t => t.GetAsync(secondSup.Account!.UserId, tid)), AccountFailure.NotFound) && IsK(await Tk(t => t.GetAsync(adminA, tid)), AccountFailure.NotFound)
        && IsK(await Tk(t => t.GetAsync(companyAdmin, tid)), AccountFailure.NotFound) && IsK(await Tk(t => t.GetAsync(platformAdmin, tid)), AccountFailure.NotFound) && IsK(await Tk(t => t.GetAsync(atUser1, tid)), AccountFailure.NotFound));
    Check("the college administrator's and Platform Admin's inboxes do not include it", !(await Tk(t => t.ListAsync(adminA, "inbox", null))).Value!.Any(x => x.TicketId == tid) && !(await Tk(t => t.ListAsync(platformAdmin, "inbox", null))).Value!.Any(x => x.TicketId == tid));
    var supTicket = (await Tk(t => t.OpenAsync(assignedSupUser, Topic("Student attendance policy")))).Value!;
    Check("a supervisor's ticket goes to their college administrator only", supTicket.Ticket.RecipientRole == "CollegeAdmin" && (await Tk(t => t.ListAsync(adminA, "inbox", null))).Value!.Any(x => x.TicketId == supTicket.Ticket.TicketId)
        && IsK(await Tk(t => t.GetAsync(adminB, supTicket.Ticket.TicketId)), AccountFailure.NotFound) && IsK(await Tk(t => t.GetAsync(platformAdmin, supTicket.Ticket.TicketId)), AccountFailure.NotFound));
    var collegeTicket = (await Tk(t => t.OpenAsync(adminA, Topic("Program question")))).Value!;
    var companyTicket = (await Tk(t => t.OpenAsync(companyAdmin, Topic("Listing question")))).Value!;
    Check("a college administrator's and a company's tickets go to Platform Admin", collegeTicket.Ticket.RecipientRole == "PlatformAdmin" && companyTicket.Ticket.RecipientRole == "PlatformAdmin" && (await Tk(t => t.ListAsync(platformAdmin, "inbox", null))).Value!.Count == 2);
    Check("Platform Admin cannot open a ticket", IsK(await Tk(t => t.OpenAsync(platformAdmin, Topic())), AccountFailure.Forbidden));
    Check("a ticket needs a subject, a category and a message", IsK(await Tk(t => t.OpenAsync(studentUser, Topic(" "))), AccountFailure.Invalid) && IsK(await Tk(t => t.OpenAsync(studentUser, new OpenTicketRequest("S", " ", "b", null, null, null))), AccountFailure.Invalid) && IsK(await Tk(t => t.OpenAsync(studentUser, new OpenTicketRequest("S", "C", " ", null, null, null))), AccountFailure.Invalid));
    Check("a ticket can only refer to the person's own placement", IsK(await Tk(t => t.OpenAsync(studentUser, Topic("About a placement", atPlacement1))), AccountFailure.Invalid) && (await Tk(t => t.OpenAsync(atUser1, Topic("About my placement", atPlacement1)))).Value?.Context == "Backend Intern Renamed");

    // a student without a supervisor waits
    var loner = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "TK-1", "tk.loner@checks.invalid")));
    var lonerUser = loner.Account!.UserId; var lonerId = loner.Account.ProfileId!.Value;
    var waitingTicket = (await Tk(t => t.OpenAsync(lonerUser, Topic("I have no supervisor yet")))).Value!;
    Check("a student's ticket waits for an assignment while staying In progress", waitingTicket.Ticket is { Status: "In progress", WaitingForAssignment: true, HandlerName: null } && !(await Tk(t => t.ListAsync(assignedSupUser, "inbox", null))).Value!.Any(x => x.TicketId == waitingTicket.Ticket.TicketId));
    Check("nobody can answer a waiting ticket yet", IsK(await Tk(t => t.ReplyAsync(adminA, waitingTicket.Ticket.TicketId, new TicketReplyRequest("Hello"))), AccountFailure.NotFound) && (await Tk(t => t.GetAsync(lonerUser, waitingTicket.Ticket.TicketId))).Value!.Ticket.CanReply);
    Check("assigning a supervisor puts the waiting ticket in their inbox with a routing note", (await Manage(m => m.AssignSupervisorAsync(adminA, lonerId, supervisorId))).Succeeded
        && (await Tk(t => t.GetAsync(assignedSupUser, waitingTicket.Ticket.TicketId))).Value is { Ticket.WaitingForAssignment: false } routed && routed.Entries.Any(e => e.Kind == "Routing"));
    Check("reassigning the student moves their open ticket to the new supervisor, and the old one loses access", (await Manage(m => m.AssignSupervisorAsync(adminA, lonerId, secondSupId))).Succeeded
        && (await Tk(t => t.GetAsync(secondSup.Account!.UserId, waitingTicket.Ticket.TicketId))).Succeeded && IsK(await Tk(t => t.GetAsync(assignedSupUser, waitingTicket.Ticket.TicketId)), AccountFailure.NotFound));

    // replies drive the status
    Check("an outsider cannot reply", IsK(await Tk(t => t.ReplyAsync(atUser1, tid, new TicketReplyRequest("Hi"))), AccountFailure.NotFound) && IsK(await Tk(t => t.ReplyAsync(adminA, tid, new TicketReplyRequest("Hi"))), AccountFailure.NotFound));
    Check("a reply needs text", IsK(await Tk(t => t.ReplyAsync(assignedSupUser, tid, new TicketReplyRequest(" "))), AccountFailure.Invalid));
    Check("a handler cannot resolve before replying", IsK(await Tk(t => t.ResolveAsync(assignedSupUser, tid, new ResolveTicketRequest(true))), AccountFailure.Invalid));
    var handlerReply = await Tk(t => t.ReplyAsync(assignedSupUser, tid, new TicketReplyRequest("Let me look into it.")));
    Check("the handler's reply sets the ticket to Awaiting requester", handlerReply.Value!.Ticket is { Status: "Awaiting requester", CanResolve: true } && handlerReply.Value.Entries[^1] is { FromStatus: "In progress", ToStatus: "Awaiting requester" }, SayK(handlerReply));
    var requesterReply = await Tk(t => t.ReplyAsync(studentUser, tid, new TicketReplyRequest("Thank you, one more question.")));
    Check("the requester's reply returns it to In progress", requesterReply.Value!.Ticket.Status == "In progress" && requesterReply.Value.Entries.Count == 3, SayK(requesterReply));
    Check("entries stay in the order they were written", requesterReply.Value!.Entries.Select(e => e.EntryNumber).SequenceEqual(requesterReply.Value.Entries.Select(e => e.EntryNumber).OrderBy(n => n)));
    Check("there is no way to set a status directly", !typeof(TicketService).GetMethods().Any(m => m.Name.Contains("SetStatus", StringComparison.OrdinalIgnoreCase)));

    // resolving
    Check("the requester cannot resolve their own ticket", IsK(await Tk(t => t.ResolveAsync(studentUser, tid, new ResolveTicketRequest(true))), AccountFailure.Forbidden));
    Check("resolving needs a separate confirmation", IsK(await Tk(t => t.ResolveAsync(assignedSupUser, tid, new ResolveTicketRequest(false))), AccountFailure.Invalid));
    var resolved = await Tk(t => t.ResolveAsync(assignedSupUser, tid, new ResolveTicketRequest(true)));
    Check("the handler resolves the ticket after replying", resolved.Value!.Ticket is { Status: "Resolved", CanReply: false, CanResolve: false } && resolved.Value.Entries[^1] is { Kind: "Status", ToStatus: "Resolved", Body: null }, SayK(resolved));
    Check("a resolved ticket is read-only for everyone and a reply never reopens it", IsK(await Tk(t => t.ReplyAsync(studentUser, tid, new TicketReplyRequest("Reopen"))), AccountFailure.Invalid) && IsK(await Tk(t => t.ReplyAsync(assignedSupUser, tid, new TicketReplyRequest("More"))), AccountFailure.Invalid)
        && IsK(await Tk(t => t.ResolveAsync(assignedSupUser, tid, new ResolveTicketRequest(true))), AccountFailure.Invalid) && (await Tk(t => t.GetAsync(studentUser, tid))).Value!.Ticket.Status == "Resolved");
    var s100Id = (await Manage(x => x.ListStudentsAsync(adminA, collegeAId))).Value!.First(s => s.StudentNumber == "S-100").StudentId;
    Check("a resolved ticket stays resolved when the student's supervisor changes", (await Manage(m => m.AssignSupervisorAsync(adminA, s100Id, secondSupId))).Succeeded
        && (await Tk(t => t.GetAsync(studentUser, tid))).Value!.Ticket.Status == "Resolved" && IsK(await Tk(t => t.GetAsync(secondSup.Account!.UserId, tid)), AccountFailure.NotFound));

    // lists, status filter and export respect routing
    var mineList = (await Tk(t => t.ListAsync(studentUser, "mine", null))).Value!;
    Check("a person's own list holds only their tickets", mineList.All(x => x.IsMine && x.RequesterName == "Edited Student") && mineList.Count >= 1);
    Check("the inbox can be filtered by status", (await Tk(t => t.ListAsync(platformAdmin, "inbox", "Resolved"))).Value!.Count == 0 && (await Tk(t => t.ListAsync(platformAdmin, "inbox", "In progress"))).Value!.Count == 2);
    Check("a student has no inbox and an unknown box is rejected", (await Tk(t => t.ListAsync(studentUser, "inbox", null))).Value!.Count == 0 && IsK(await Tk(t => t.ListAsync(studentUser, "everything", null)), AccountFailure.Invalid));
    var platformCsv = (await Tk(t => t.ExportAsync(platformAdmin, null))).Value!;
    Check("Platform Admin's export holds only the tickets routed to them", platformCsv.Contains("Listing question") && platformCsv.Contains("Program question") && !platformCsv.Contains("Question about my training") && !platformCsv.Contains("Student attendance policy"));
    var collegeCsv = (await Tk(t => t.ExportAsync(adminA, null))).Value!;
    Check("the college administrator's export holds only their supervisors' tickets", collegeCsv.Contains("Student attendance policy") && !collegeCsv.Contains("Listing question"));
    Check("a spreadsheet formula in a subject cannot run from an export", (await Tk(t => t.OpenAsync(companyAdmin, Topic("=HYPERLINK(\"http://evil.invalid\")")))).Succeeded && (await Tk(t => t.ExportAsync(platformAdmin, null))).Value!.Contains("\"'=HYPERLINK"));

    // =====================================================================================
    // Phase 9: profile, CV details, company profile, college program, preferences, seen markers
    // =====================================================================================
    Console.WriteLine("\n-- profiles and settings --");
    Task<T> Pf<T>(Func<ProfileService, Task<T>> action) => WithServices(sp => action(sp.GetRequiredService<ProfileService>()));
    string SayP<T>(Outcome<T> o) => o.Succeeded ? "succeeded" : $"{o.Failure}: {o.Message}";
    bool IsP<T>(Outcome<T> o, AccountFailure f) => !o.Succeeded && o.Failure == f;
    var pfStudent = await Run(s => s.CreateStudentAsync(adminA, Stu(collegeAId, "PF-1", "pf.student@checks.invalid")));
    var pfUser = pfStudent.Account!.UserId;

    // student profile and skills
    var profile0 = (await Pf(p => p.GetStudentProfileAsync(pfUser))).Value!;
    Check("a student reads their profile, with the college-managed details", profile0 is { StudentNumber: "PF-1", Faculty: "Faculty of IT", StudyYear: "3" } && profile0.Skills.Count == 0 && profile0.Cv is null);
    Check("only a student has a student profile", IsP(await Pf(p => p.GetStudentProfileAsync(companyAdmin)), AccountFailure.Forbidden) && IsP(await Pf(p => p.GetStudentProfileAsync(adminA)), AccountFailure.Forbidden));
    UpdateStudentProfileRequest Edit(string[] skills, string? bio = "Keen on backend work") => new(profile0.RowVersion, "PF", "+962 79 555 0190", bio, skills);
    Check("more than 20 skills, a repeated skill and a long skill are rejected", IsP(await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit(Enumerable.Range(0, 21).Select(i => "Skill" + i).ToArray()))), AccountFailure.Invalid)
        && IsP(await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit(["SQL", "sql"]))), AccountFailure.Invalid) && IsP(await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit([new string('s', 41)]))), AccountFailure.Invalid));
    Check("a profile phone must be a valid phone number", IsP(await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit(["SQL"]) with { ProfilePhone = "call me" })), AccountFailure.Invalid));
    var saved = await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit(["C#", "SQL", "Docker"])));
    Check("the student saves their display name, bio and skills", saved.Value is { DisplayName: "PF", Bio: "Keen on backend work" } && saved.Value.Skills.SequenceEqual(["C#", "SQL", "Docker"]) && saved.Value.RowVersion != profile0.RowVersion, SayP(saved));
    Check("a profile edit with an old version is a conflict", IsP(await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit(["Go"]))), AccountFailure.Conflict));

    // skills and CV are copied into an application when it is submitted, then left alone
    Check("a CV must be a PDF, DOC or DOCX of up to 5 MB", IsP(await Pf(p => p.SelectCvAsync(pfUser, new CvInput("cv.txt", 100, null))), AccountFailure.Invalid) && IsP(await Pf(p => p.SelectCvAsync(pfUser, new CvInput("cv.pdf", 6 * 1024 * 1024, null))), AccountFailure.Invalid)
        && IsP(await Pf(p => p.SelectCvAsync(pfUser, new CvInput("cv.pdf", 0, null))), AccountFailure.Invalid));
    var withCv = await Pf(p => p.SelectCvAsync(pfUser, new CvInput("My CV.pdf", 120_000, "application/pdf")));
    Check("selecting a CV keeps only its name and size", withCv.Value?.Cv is { FileName: "My CV.pdf", ByteSize: 120_000 } && await WithDb(db => db.FileAssets.AnyAsync(f => f.FileId == withCv.Value!.Cv!.FileId && f.StorageState == "MetadataOnly" && f.Sha256 == null && f.StorageKey == null)), SayP(withCv));
    var pfApp = await App(a => a.ApplyAsync(pfUser, new ApplyRequest(listingTwo, oneAnswer)));
    Check("the application keeps the skills and the CV selection as they were at submission", pfApp.Value!.Skills.SequenceEqual(["C#", "SQL", "Docker"]) && pfApp.Value.ProfileBio == "Keen on backend work"
        && await WithDb(db => db.Applications.AnyAsync(a => a.ApplicationId == pfApp.Value!.ApplicationId && a.CvFileId == withCv.Value!.Cv!.FileId)));
    var newer = (await Pf(p => p.GetStudentProfileAsync(pfUser))).Value!;
    var changed = await Pf(p => p.UpdateStudentProfileAsync(pfUser, new UpdateStudentProfileRequest(newer.RowVersion, "PF", null, "New bio", ["Rust"])));
    var otherCv = await Pf(p => p.SelectCvAsync(pfUser, new CvInput("Newer CV.docx", 50_000, null)));
    Check("changing the profile or CV later does not change the submitted application, and the earlier CV row stays", (await App(a => a.GetAsync(pfUser, pfApp.Value!.ApplicationId))).Value is { ProfileBio: "Keen on backend work" } kept && kept.Skills.SequenceEqual(["C#", "SQL", "Docker"])
        && await WithDb(db => db.FileAssets.AnyAsync(f => f.FileId == withCv.Value!.Cv!.FileId)) && changed.Succeeded && otherCv.Value?.Cv?.FileName == "Newer CV.docx", SayP(otherCv));
    Check("clearing the CV leaves the application's copy in place", (await Pf(p => p.ClearCvAsync(pfUser))).Value!.Cv is null && await WithDb(db => db.Applications.AnyAsync(a => a.ApplicationId == pfApp.Value!.ApplicationId && a.CvFileId != null)));
    // A private match uses both the saved skills and an indexed CV. Clearing the CV removes its contribution.
    async Task<int?> MatchFor(Guid user) => (await Lst(l => l.ListForCollegeAsync(user, collegeAId)))
        .Value!.Single(l => l.ListingId == listingTwo).MatchPercent;
    var baseline = await MatchFor(pfUser);
    using var sampleCv = new MemoryStream();
    using (var doc = new System.IO.Compression.ZipArchive(sampleCv, System.IO.Compression.ZipArchiveMode.Create, true))
    using (var xml = new StreamWriter(doc.CreateEntry("word/document.xml").Open()))
        xml.Write("<document><p><t>SQL programming</t></p></document>");
    var uploaded = await Pf(p => p.SelectCvAsync(pfUser, new CvInput("sample.docx", sampleCv.Length, null, sampleCv.ToArray())));
    var cvScore = await MatchFor(pfUser);
    Check("CV text increases the match for the student only", uploaded.Value?.Cv?.Indexed == true &&
        cvScore > baseline && await MatchFor(adminA) is null, SayP(uploaded));
    Check("unreadable uploads preserve the previous match",
        IsP(await Pf(p => p.SelectCvAsync(pfUser, new CvInput("bad.pdf", 3, null, [1,2,3]))), AccountFailure.Invalid)
        && await MatchFor(pfUser) == cvScore);
    var combinedProfile = await Pf(p => p.UpdateStudentProfileAsync(pfUser, Edit(["C#"]) with { RowVersion = uploaded.Value!.RowVersion }));
    Check("profile and CV skills combine", combinedProfile.Succeeded && await MatchFor(pfUser) > cvScore);
    var cleared = await Pf(p => p.ClearCvAsync(pfUser));
    Check("removing the CV removes the term index and leaves profile matches",
        cleared.Succeeded && await MatchFor(pfUser) is > 0 and < 85 &&
        await WithDb(db => db.FileAssets.AnyAsync(f => f.FileId == uploaded.Value!.Cv!.FileId && f.Content == null)));

    // company profile
    var company0 = (await Pf(p => p.GetCompanyProfileAsync(companyAdmin))).Value!;
    Check("only a company administrator reads and edits the company profile", IsP(await Pf(p => p.GetCompanyProfileAsync(studentUser)), AccountFailure.Forbidden) && IsP(await Pf(p => p.GetCompanyProfileAsync(adminA)), AccountFailure.Forbidden));
    var companyEdit = new UpdateCompanyProfileRequest(company0.RowVersion, "Company One Ltd", "Amman", "5 Tech Road", "+962 6 555 0123", "https://company-one.invalid", "Software", "We build services.");
    var companySaved = await Pf(p => p.UpdateCompanyProfileAsync(companyAdmin, companyEdit));
    Check("the company edits its own profile", companySaved.Value is { Name: "Company One Ltd", Industry: "Software", About: "We build services." } && companySaved.Value.RowVersion != company0.RowVersion, SayP(companySaved));
    Check("a company profile edit with an old version is a conflict", IsP(await Pf(p => p.UpdateCompanyProfileAsync(companyAdmin, companyEdit)), AccountFailure.Conflict));
    Check("a company profile needs a valid phone and website", IsP(await Pf(p => p.UpdateCompanyProfileAsync(companyAdmin, companyEdit with { RowVersion = companySaved.Value!.RowVersion, Phone = "x" })), AccountFailure.Invalid) && IsP(await Pf(p => p.UpdateCompanyProfileAsync(companyAdmin, companyEdit with { RowVersion = companySaved.Value!.RowVersion, Website = "ftp://x.invalid" })), AccountFailure.Invalid));

    // college program: affects only later applications
    var program0 = (await Pf(p => p.GetCollegeProgramAsync(adminA, collegeAId))).Value!;
    Check("the college administrator, its students and supervisors, and Platform Admin read the program", program0 is { RequiredHours: 120, MinimumWeeks: 8, MaximumWeeklyHours: null } && (await Pf(p => p.GetCollegeProgramAsync(pfUser, collegeAId))).Succeeded
        && (await Pf(p => p.GetCollegeProgramAsync(assignedSupUser, collegeAId))).Succeeded && (await Pf(p => p.GetCollegeProgramAsync(platformAdmin, collegeAId))).Succeeded);
    Check("another college and a company cannot read or edit it", IsP(await Pf(p => p.GetCollegeProgramAsync(adminB, collegeAId)), AccountFailure.NotFound) && IsP(await Pf(p => p.GetCollegeProgramAsync(companyAdmin, collegeAId)), AccountFailure.NotFound)
        && IsP(await Pf(p => p.UpdateCollegeProgramAsync(adminB, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 100, 8, null))), AccountFailure.NotFound) && IsP(await Pf(p => p.UpdateCollegeProgramAsync(platformAdmin, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 100, 8, null))), AccountFailure.NotFound));
    Check("program values outside their limits are rejected", IsP(await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 0, 8, null))), AccountFailure.Invalid) && IsP(await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 120, 53, null))), AccountFailure.Invalid)
        && IsP(await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 120, 8, 169))), AccountFailure.Invalid));
    var impossibleProgram = await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 105, 12, 2)));
    Check("college requirements above the maximum achievable training hours are rejected without changing the program",
        IsP(impossibleProgram, AccountFailure.Invalid) && impossibleProgram.Message.Contains("at most 104 hours across 52 weeks", StringComparison.Ordinal)
        && (await Pf(p => p.GetCollegeProgramAsync(adminA, collegeAId))).Value == program0, SayP(impossibleProgram));
    var tighter = await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 200, 8, 20)));
    Check("the college edits its program, with a weekly limit", tighter.Value is { RequiredHours: 200, MinimumWeeks: 8, MaximumWeeklyHours: 20 } && tighter.Value.UpdatedAt is not null, SayP(tighter));
    Check("an edit with an old version is a conflict", IsP(await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(program0.RowVersion, 150, 8, null))), AccountFailure.Conflict));
    Check("the new program blocks later applications that do not meet it, with the reason", (await App(a => a.ApplyAsync(pfUser, new ApplyRequest(listingOne, oneAnswer)))) is { Succeeded: false, Message: var why } && why.Contains("200"));
    Check("applications made earlier keep the program they were made under", (await App(a => a.GetAsync(pfUser, pfApp.Value!.ApplicationId))).Value is { RequiredHours: 120, MinimumWeeks: 8, MaximumWeeklyHours: null });
    Check("the program change is written to History with before and after", await WithDb(db => db.Histories.AnyAsync(h => h.EntityId == collegeAId && h.Action == "College program updated" && h.DetailsJson.Contains("200"))));
    var boundaryProgram = await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(tighter.Value!.RowVersion, 104, 12, 2)));
    Check("college requirements exactly at the longest capped schedule's capacity are accepted, even with a shorter minimum duration",
        boundaryProgram.Value is { RequiredHours: 104, MinimumWeeks: 12, MaximumWeeklyHours: 2 }, SayP(boundaryProgram));
    await Pf(p => p.UpdateCollegeProgramAsync(adminA, collegeAId, new UpdateCollegeProgramRequest(boundaryProgram.Value?.RowVersion ?? tighter.Value!.RowVersion, 120, 8, null)));

    // preferences and seen markers belong to each viewer
    Check("preferences start empty and merge what is saved", (await Pf(p => p.GetPreferencesAsync(pfUser))).Value.ToString() == "{}"
        && (await Pf(p => p.SavePreferencesAsync(pfUser, JsonDocument.Parse("{\"emailDigest\":{\"value\":true}}").RootElement))).Succeeded
        && (await Pf(p => p.SavePreferencesAsync(pfUser, JsonDocument.Parse("{\"theme\":{\"value\":\"dark\"}}").RootElement))).Value.GetRawText().Contains("emailDigest") && (await Pf(p => p.GetPreferencesAsync(pfUser))).Value.GetRawText().Contains("theme"));
    Check("one person's preferences are not another's", (await Pf(p => p.GetPreferencesAsync(studentUser))).Value.ToString() == "{}");
    Check("preferences must be an object with sensible names and size", IsP(await Pf(p => p.SavePreferencesAsync(pfUser, JsonDocument.Parse("[1,2]").RootElement)), AccountFailure.Invalid) && IsP(await Pf(p => p.SavePreferencesAsync(pfUser, JsonDocument.Parse("{\"" + new string('n', 61) + "\":1}").RootElement)), AccountFailure.Invalid)
        && IsP(await Pf(p => p.SavePreferencesAsync(pfUser, JsonDocument.Parse("{\"big\":\"" + new string('x', 9000) + "\"}").RootElement)), AccountFailure.Invalid));
    Check("opening a section records the version seen, for that person only", (await Pf(p => p.MarkSeenAsync(pfUser, new SeenBody("tab-opportunities", "v7")))).Value!["tab-opportunities"] == "v7" && (await Pf(p => p.GetSeenAsync(pfUser))).Value!.Count == 1 && (await Pf(p => p.GetSeenAsync(studentUser))).Value!.Count == 0);
    Check("a newer version overwrites and a bad section is rejected", (await Pf(p => p.MarkSeenAsync(pfUser, new SeenBody("tab-opportunities", "v8")))).Value!["tab-opportunities"] == "v8" && IsP(await Pf(p => p.MarkSeenAsync(pfUser, new SeenBody(" ", "v1"))), AccountFailure.Invalid) && IsP(await Pf(p => p.MarkSeenAsync(pfUser, new SeenBody(new string('s', 81), "v1"))), AccountFailure.Invalid));
    Check("a suspended person can no longer read or change settings", await WithDb(db => db.UserAccounts.Where(u => u.UserId == pfUser).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Suspended"))) == 1 && IsP(await Pf(p => p.GetPreferencesAsync(pfUser)), AccountFailure.Forbidden) && IsP(await Pf(p => p.MarkSeenAsync(pfUser, new SeenBody("x", "y"))), AccountFailure.Forbidden));

    // a student shows their own individual code; only the company's scan records attendance
    Check("only a student with an active placement can show their own code", IsAt(await At(a => a.IssueOwnAsync(companyAdmin, "CheckOut")), AccountFailure.Forbidden) && IsAt(await At(a => a.IssueOwnAsync(bStudentUser, "CheckOut")), AccountFailure.NotFound) && IsAt(await At(a => a.IssueOwnAsync(atUser3, "Lunch")), AccountFailure.Invalid));
    var ownCode = await At(a => a.IssueOwnAsync(atUser3, "CheckOut"));
    Check("a student's own code lives two minutes and cannot be scanned by the student", ownCode.Succeeded && ownCode.Value!.ExpiresAt - ownCode.Value.IssuedAt == TimeSpan.FromSeconds(120) && IsAt(await At(a => a.RedeemAsync(atUser3, new RedeemCodeRequest(ownCode.Value!.Token))), AccountFailure.Forbidden), SayAt(ownCode));
    var ownScan = await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(ownCode.Value!.Token)));
    Check("the company scanning the student's own code records the check-out, once", ownScan.Value is { CheckOutAt: not null } && IsAt(await At(a => a.RedeemAsync(companyAdmin, new RedeemCodeRequest(ownCode.Value!.Token))), AccountFailure.Invalid), SayAt(ownScan));

    // A true boolean must be saved as true. An earlier model setting stored it as false by mistake.
    await WithDb(async db => { var sup = await db.Supervisors.FirstAsync(); sup.IsRestricted = true; await db.SaveChangesAsync(); return 0; });
    Check("a true boolean is saved as true (supervisor report restriction)", await WithDb(db => db.Supervisors.AnyAsync(x => x.IsRestricted)));
    await WithDb(db => db.Supervisors.ExecuteUpdateAsync(x => x.SetProperty(y => y.IsRestricted, false)));

    // approving a request ends the placement with the type the college chooses, keeping its weeks
    var (enUser, enPlacement) = await ActiveIntern("EN-1", "en.one@checks.invalid");
    var enAsk = (await Tr(t => t.RequestEndAsync(companyAdmin, enPlacement, new RequestEndRequest("Transfer", "Project cancelled")))).Value!.EndRequests!.Single().RequestId;
    var weeksBefore = (await Tr(t => t.GetAsync(adminA, enPlacement))).Value!.Weeks.Count;
    Check("approving needs a known type", IsT(await Tr(t => t.DecideEndRequestAsync(adminA, enAsk, new DecideEndRequest("approve", "Paused", null))), AccountFailure.Invalid)
        && IsT(await Tr(t => t.DecideEndRequestAsync(adminA, enAsk, new DecideEndRequest("maybe", null, null))), AccountFailure.Invalid));
    var approved = await Tr(t => t.DecideEndRequestAsync(adminA, enAsk, new DecideEndRequest("approve", "Termination", null)));
    Check("approval ends the placement as the college recorded it, with the requester's reason and its weeks kept",
        approved.Value is { Status: "Left", EndType: "Termination", EndReason: "Project cancelled" } && approved.Value.Weeks.Count == weeksBefore && approved.Value.EndRequests!.Single() is { Status: "Approved" }, SayT(approved));
    Check("approval is written to History", await WithDb(db => db.Histories.AnyAsync(h => h.EntityType == "Placement" && h.EntityId == enPlacement && h.Action == "Ended")));
    Check("the student can be placed again after an approved transfer or termination", !(await WithDb(db => db.Placements.AnyAsync(p => p.PlacementId == enPlacement && p.Status == "Active"))));
}
finally
{
    // Always remove the disposable database.
    if (databaseName.StartsWith("Bridgeway_Validation_", StringComparison.Ordinal))
    {
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BridgewayDbContext>().Database.EnsureDeletedAsync();
        Console.WriteLine($"\nDropped {databaseName}.");
    }
}

Console.WriteLine(failures == 0 ? "ALL ACCOUNT CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;

partial class Program
{
    const string Sig = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAPAAAABQCAYAAAAnSfh8AAADLUlEQVR42u3dwXXcMAwFQHThTtJN+i8Duec9J1qZIEFyDv8WB5aMIbVakYqvX79DRPaMkyACsIgALCIAiwAsIgCLCMAiArAIwCICsIgALAKwiAAsNyT/yqm1tjg2DQkVVBvX0vwaXS2AoQJYLYDNiqPqqAWwWVGjX1+r/bHdBFijQ3VcrW54AYZKrYaAv/slodLoT3tGrUWA//XHBhgqtQDeZpbKCfcPTqgFcHPAlU3+v0YDWK2ugPN2wPkCcB4COADefrAA+OH/XVVvJaqbauVEwNW1ojPgfImqGvCIegnwcYAD4DGAc1PAObHR8zJUodZawAFw6dUFwABPeYAji07ap5+tqwFHg8EiJzzuChXAJYDjIsBxEODbB4vsDnjkv+9QawaqT+/aVw4YcSHgBPhswPFBk3cHnI0Adxks2h4bwO/qvfk5gMc2eW4GOHcDnAAPObZs9vGgS62cMMGsAvy45s2AA+AhCz9y4LHlQlTVi2De1GoDOA6eFU8fLE4C/NNjq+7PawEnwMvOYxXg6sEpbwJ8Q8MCvPZ3zJdNXvlzswGXrQeGYy8cN10ljABceZVQuqQUYJf5FbVKLhcbzqQJsLvJJx7bzJtRAEPlu+qDAHf7/rh0CyeA7wA8o8m7fJ/b7WmxLQHv+pjiTQsuYvMFF7sAjg4v+F45c5wMeOVjiicveTxpwcVywNWPYCZULdYsd12qB/CLP/rIxqteNfJk2x+AAV65Znko4CeNXg24w95WO+7kcft2NdWAE2CAT0XVYZfOXbejHbKY4e0Ok3aX/PnukgDfvc3ucMDZAHBORJUTmyEnAr4N1a61pgJOgAH29giAnyKqesdRNALc+gVbAO8NOL5qHhv7tNbsRj+1VhosAK4A7I30BouutXIHwPHhXdOcdKev8oQZLPatlZMB546Aoxjwp1cCpwBWq3+tAHj85+OdBwyozhngoyvgJRt3NQQcmk+tEwHPyk2ADRZqHQfYbK/RAd4c8MoZ32ABFcDiowHAAJ+M2JVF7+OKlXgBlhMHC4BFZI84CSIAiwjAIgKwCMAiArCIACwiAIsALCIAiwjAIgCLyI75Awex2YAMFLykAAAAAElFTkSuQmCC";
}
