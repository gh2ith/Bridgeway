using System.Security.Cryptography;
using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Usage: SeedValidationData <Bridgeway_Validation_DatabaseName> <credentials.json>
// Synthetic data only (.invalid addresses). Refuses any database whose name does not start with
// Bridgeway_Validation_, and refuses a database that already has accounts.
if (args.Length != 2 || !args[0].StartsWith("Bridgeway_Validation_", StringComparison.Ordinal) || !System.Text.RegularExpressions.Regex.IsMatch(args[0], "^[A-Za-z0-9_]+$"))
{
    Console.Error.WriteLine("Usage: SeedValidationData Bridgeway_Validation_<Name> <credentials.json>");
    return 2;
}
var database = args[0];
var credentialsPath = Path.GetFullPath(args[1]);
if (credentialsPath.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(Path.GetDirectoryName(credentialsPath) ?? "", "Bridgeway.sln")))
{
    Console.Error.WriteLine("Write the credentials file outside the repository.");
    return 2;
}

var connection = $"Server=localhost;Database={database};Trusted_Connection=True;TrustServerCertificate=True";
var services = new ServiceCollection();
services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
services.AddDbContext<BridgewayDbContext>(o => o.UseSqlServer(connection));
services.AddBridgewayIdentity();
services.AddScoped<AccountService>();
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<BridgewayDbContext>();
var users = scope.ServiceProvider.GetRequiredService<UserManager<BridgewayUser>>();
var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();

await db.Database.MigrateAsync();
if (await db.UserAccounts.AnyAsync()) { Console.Error.WriteLine("This database already has accounts. Use a new name."); return 1; }

string NewPassword() => "Pw-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(10));
var written = new Dictionary<string, object>();
void Record(string email, string role, string password, bool temporary) => written[email] = new { role, password, temporary };

// The Platform Admin is what the bootstrap tool creates in the real database.
var platformPassword = NewPassword();
var platform = new UserAccount { Role = "PlatformAdmin", FullName = "Validation Platform Admin", Email = "platform@validation.invalid" };
db.UserAccounts.Add(platform);
await db.SaveChangesAsync();
await users.CreateAsync(new BridgewayUser { Id = platform.UserId, UserName = platform.Email, Email = platform.Email, MustChangePassword = false }, platformPassword);
Record(platform.Email, "PlatformAdmin", platformPassword, false);

CreateOrganizationRequest Org(string name, string reference, string email, string password) =>
    new(name, reference, "Amman", "1 Validation Street", "+962 6 555 0100", null, name + " Admin", email, "+962 79 555 0101", "Administrator", password);

var collegePassword = NewPassword();
var companyPassword = NewPassword();
var college = await accounts.CreateCollegeAsync(platform.UserId, Org("Validation College", "VAL-C", "college@validation.invalid", collegePassword));
var company = await accounts.CreateCompanyAsync(platform.UserId, Org("Validation Company", "VAL-K", "company@validation.invalid", companyPassword));
if (!college.Succeeded || !company.Succeeded) { Console.Error.WriteLine("Seeding failed: " + (college.Succeeded ? company.Message : college.Message)); return 1; }
Record("college@validation.invalid", "CollegeAdmin", collegePassword, true);
Record("company@validation.invalid", "CompanyAdmin", companyPassword, true);

var collegeId = college.Account!.OrganizationId!.Value;
var supervisorPassword = NewPassword();
var studentPassword = NewPassword();
var temporaryPassword = NewPassword();
var supervisor = await accounts.CreateSupervisorAsync(college.Account.UserId, new(collegeId, "Validation Supervisor", "supervisor@validation.invalid", "+962 79 555 0102", "Faculty of IT", "Software Engineering", "Dr.", supervisorPassword));
if (!supervisor.Succeeded) { Console.Error.WriteLine("Seeding failed: " + supervisor.Message); return 1; }
var student = await accounts.CreateStudentAsync(college.Account.UserId, new(collegeId, "Validation Student", "VAL-1", "student@validation.invalid", "+962 79 555 0103", "Faculty of IT", "Software Engineering", "3", 3.2m, supervisor.Account!.ProfileId, studentPassword));
var waiting = await accounts.CreateStudentAsync(college.Account.UserId, new(collegeId, "Validation Student Two", "VAL-2", "student2@validation.invalid", "+962 79 555 0104", "Faculty of IT", "Software Engineering", "2", 3.0m, null, temporaryPassword));
if (!student.Succeeded || !waiting.Succeeded) { Console.Error.WriteLine("Seeding failed: " + (student.Succeeded ? waiting.Message : student.Message)); return 1; }
Record("supervisor@validation.invalid", "Supervisor", supervisorPassword, true);
Record("student@validation.invalid", "Student", studentPassword, true);
Record("student2@validation.invalid", "Student", temporaryPassword, true);

// Everyone except student2 has already replaced the temporary password, so each role can open its portal.
foreach (var email in written.Keys.Where(e => e != "student2@validation.invalid").ToList())
{
    var user = (await users.FindByEmailAsync(email))!;
    user.MustChangePassword = false;
    await users.UpdateAsync(user);
    var entry = JsonSerializer.SerializeToElement(written[email]);
    written[email] = new { role = entry.GetProperty("role").GetString()!, password = entry.GetProperty("password").GetString()!, temporary = false };
}

Directory.CreateDirectory(Path.GetDirectoryName(credentialsPath)!);
File.WriteAllText(credentialsPath, JsonSerializer.Serialize(written, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Created {database} with {written.Count} accounts (one per role, plus a second student still on a temporary password).");
Console.WriteLine($"Credentials written to {credentialsPath}. They are not shown here.");
Console.WriteLine($"To run the app against it: set ConnectionStrings__BridgewayApp to the connection for {database}.");
return 0;
