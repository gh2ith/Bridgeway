using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

// Bootstrap only the first Platform Admin in the configured database. Password entry is hidden.
var legacy = args.Contains("--legacy");
var production = args.Contains("--production");
var configBuilder = new ConfigurationBuilder();
if (!production) configBuilder.AddUserSecrets(typeof(BridgewayDbContext).Assembly, optional: true);
var configuration = configBuilder.AddEnvironmentVariables().Build();
var connection = ConnectionFromArguments(args) ?? configuration.GetConnectionString("BridgewayApp") ?? (production ? null : ConnectionFromAppSettings());
if (connection is null) return Fail("Provide the Bridgeway SQL Server connection string.");
var clerkSecret = configuration["Clerk:SecretKey"];
if (!legacy && clerkSecret?.StartsWith(production ? "sk_live_" : "sk_test_", StringComparison.Ordinal) != true)
    return Fail("Set the Clerk secret key for this environment in server configuration.");
var minimumPasswordLength = legacy ? BridgewayIdentityExtensions.MinimumPasswordLength : ClerkAccounts.MinimumPasswordLength;

var services = new ServiceCollection();
services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
services.AddDbContext<BridgewayDbContext>(o => o.UseSqlServer(connection));
services.AddBridgewayIdentity();
services.AddHttpClient<ClerkAccounts>(client => ClerkAccounts.ConfigureClient(client, clerkSecret));
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<BridgewayDbContext>();
var users = scope.ServiceProvider.GetRequiredService<UserManager<BridgewayUser>>();

try
{
    if (!await db.Database.CanConnectAsync()) return Fail("Cannot connect to the database. Check that SQL Server is running and the database exists.");
    if ((await db.Database.GetPendingMigrationsAsync()).Any()) return Fail("The database is not up to date. Run: dotnet ef database update --project src/Bridgeway.Web");
    if (await db.UserAccounts.AnyAsync(u => u.Role == "PlatformAdmin")) return Fail("A Platform Admin already exists. This tool only creates the first one.");
}
catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException)
{
    return Fail("Cannot use the database: " + ex.Message);
}

Console.WriteLine("Create the first Platform Admin.\n");
var name = Ask("Full name: ");
var email = Ask("Email (used to sign in): ").ToLowerInvariant();
if (name.Length is 0 or > 160) return Fail("Enter a full name of up to 160 characters.");
if (email.Length > 254 || !Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return Fail("Enter a valid email address.");

var password = AskSecret($"Password (at least {minimumPasswordLength} characters): ");
var confirm = AskSecret("Confirm password: ");
if (password.Length < minimumPasswordLength || !legacy && password.Length > 72)
    return Fail("The password does not meet the minimum or maximum length.");
if (password != confirm) return Fail("The passwords do not match. Nothing was created.");

var account = new UserAccount { UserId = Guid.NewGuid(), Role = "PlatformAdmin", FullName = name, Email = email, Status = "Active" };
var clerk = scope.ServiceProvider.GetRequiredService<ClerkAccounts>();
var attempted = false;
var commitStarted = false;
try
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    db.UserAccounts.Add(account);
    await db.SaveChangesAsync();

    // The administrator chooses this password themselves, so they can enter the portal immediately.
    var signIn = new BridgewayUser { Id = account.UserId, UserName = email, Email = email };
    var created = legacy ? await users.CreateAsync(signIn, password) : await users.CreateAsync(signIn);
    if (!created.Succeeded) return Fail(created.Errors.First().Description + " Nothing was created.");
    if (!legacy)
    {
        attempted = true;
        account.ExternalAuthSubject = await clerk.CreateAsync(account.UserId, email, password, CancellationToken.None);
    }
    db.Histories.Add(new History { ActorId = null, EntityType = "Account", EntityId = account.UserId, Action = "Created", Reason = "First Platform Admin", DetailsJson = JsonSerializer.Serialize(new { role = "PlatformAdmin", bootstrap = true }) });
    await db.SaveChangesAsync();
    commitStarted = true;
    await transaction.CommitAsync();
}
catch (ClerkAccountException ex) { return Fail(ex.UserMessage); }
finally
{
    if (attempted && !commitStarted) await clerk.UndoCreationAsync(account.UserId, account.ExternalAuthSubject);
}

Console.WriteLine($"\nPlatform Admin created: {name} <{email}>. You can sign in with this email and the password you just entered.");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine("\n" + message);
    return 1;
}

static string Ask(string prompt)
{
    Console.Write(prompt);
    // Piped input can start with an invisible byte-order mark; it must not become part of the name.
    return (Console.ReadLine() ?? "").Trim().TrimStart('﻿').Trim();
}

// Reads a password without showing it. When input is piped (automated checks) it reads a line instead.
static string AskSecret(string prompt)
{
    Console.Write(prompt);
    if (Console.IsInputRedirected) { var line = Console.ReadLine() ?? ""; Console.WriteLine(); return line; }
    var buffer = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace) { if (buffer.Length > 0) buffer.Length--; continue; }
        if (!char.IsControl(key.KeyChar)) buffer.Append(key.KeyChar);
    }
    Console.WriteLine();
    return buffer.ToString();
}

static string? ConnectionFromArguments(string[] args)
{
    var index = Array.IndexOf(args, "--connection");
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string? ConnectionFromAppSettings()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Bridgeway.sln"))) directory = directory.Parent;
    if (directory is null) return null;
    var file = Path.Combine(directory.FullName, "src", "Bridgeway.Web", "appsettings.Development.json");
    if (!File.Exists(file)) return null;
    using var document = JsonDocument.Parse(File.ReadAllText(file));
    return document.RootElement.TryGetProperty("ConnectionStrings", out var strings) && strings.TryGetProperty("BridgewayApp", out var value) ? value.GetString() : null;
}
