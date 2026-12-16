using System.Text.Json;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Accounts;

public sealed partial class AccountService
{
    public const int MaxImportRows = 500;

    /// <summary>
    /// Creates up to 500 students for the actor's college, all or none. Every row is checked first. If any row
    /// has a problem nothing is created and the reply lists every row's problem, so the file can be fixed once.
    /// All students start Active. With Clerk each one gets an invitation email to choose their own password;
    /// the legacy profile uses one temporary password that must be replaced at first sign-in.
    /// </summary>
    public async Task<Outcome<ImportResult>> ImportStudentsAsync(Guid actorId, Guid collegeId, ImportStudentsRequest request, CancellationToken ct = default)
    {
        var access = await RequireCollegeAdminAsync(actorId, collegeId, ct);
        if (access.Actor is null) return Outcome<ImportResult>.Fail(access.Failure!.Failure!.Value, access.Failure.Message);
        var actor = access.Actor;

        var rows = request.Rows ?? [];
        if (rows.Count == 0 || rows.Count > MaxImportRows)
            return Outcome<ImportResult>.Fail(AccountFailure.Invalid, $"Choose a file containing 1–{MaxImportRows} student rows.");
        var password = request.TemporaryPassword ?? "";
        var weak = UsesInvitations ? null : await PasswordProblemAsync(NewSignIn("import@validation.invalid"), password);
        if (weak is not null) return Outcome<ImportResult>.Fail(AccountFailure.Invalid, weak);

        var supervisors = await (from s in db.Supervisors
                                 join u in db.UserAccounts on s.UserId equals u.UserId
                                 where s.CollegeId == collegeId && u.Status == "Active"
                                 select new { s.SupervisorId, u.FullName, u.Email }).AsNoTracking().ToListAsync(ct);

        var clean = rows.Select(r => new
        {
            Name = Clean(r.FullName), Number = Clean(r.StudentNumber), Email = Clean(r.Email).ToLowerInvariant(), Phone = Clean(r.Phone),
            Faculty = Clean(r.Faculty), Department = Clean(r.Department), Year = Clean(r.StudyYear), r.Gpa, Supervisor = Clean(r.Supervisor)
        }).ToList();

        var emails = clean.Select(c => c.Email).Where(e => e.Length > 0).Distinct().ToList();
        var numbers = clean.Select(c => c.Number).Where(n => n.Length > 0).Distinct().ToList();
        var takenEmails = (await db.UserAccounts.AsNoTracking().Where(u => emails.Contains(u.Email)).Select(u => u.Email).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var takenNumbers = (await db.Students.AsNoTracking().Where(s => s.CollegeId == collegeId && numbers.Contains(s.StudentNumber)).Select(s => s.StudentNumber).ToListAsync(ct)).ToHashSet();

        var problems = new List<ImportRowProblem>();
        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNumbers = new HashSet<string>();
        var resolved = new Guid?[clean.Count];
        for (var i = 0; i < clean.Count; i++)
        {
            var c = clean[i];
            var messages = new List<string>();
            void Add(string? message) { if (message is not null) messages.Add(message); }
            Add(Text(c.Name, "Full name", 160)); Add(Text(c.Number, "Student ID", 40)); Add(Email(c.Email, "Institutional email"));
            Add(Phone(c.Phone, "Phone number")); Add(Text(c.Faculty, "Faculty / college", 160)); Add(Text(c.Department, "Department / major", 160));
            if (!StudyYears.Contains(c.Year)) messages.Add("Year must be 1–6 or Graduate.");
            if (!(c.Gpa is >= 0m and <= 4m && decimal.Round(c.Gpa, 2) == c.Gpa)) messages.Add("GPA must be between 0 and 4 with at most two decimals.");
            if (c.Email.Length > 0 && (takenEmails.Contains(c.Email) || !seenEmails.Add(c.Email))) messages.Add(EmailTaken);
            if (c.Number.Length > 0 && (takenNumbers.Contains(c.Number) || !seenNumbers.Add(c.Number))) messages.Add(StudentNumberTaken);
            if (c.Supervisor.Length > 0)
            {
                // A supervisor can be named by email or by full name. A name shared by two supervisors is ambiguous.
                var matches = supervisors.Where(s => string.Equals(s.Email, c.Supervisor, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 0) matches = supervisors.Where(s => string.Equals(s.FullName, c.Supervisor, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 1) resolved[i] = matches[0].SupervisorId;
                else messages.Add(matches.Count == 0 ? "Unknown academic supervisor." : "More than one supervisor has this name. Use the supervisor's email.");
            }
            if (messages.Count > 0) problems.Add(new ImportRowProblem(i + 2, string.Join(" ", messages)));
        }
        if (problems.Count > 0)
            return Outcome<ImportResult>.Fail(AccountFailure.Invalid, $"{problems.Count} {(problems.Count == 1 ? "row needs" : "rows need")} attention. No students were created.", new ImportResult(0, problems));

        var accounts = new List<UserAccount>();
        var signIns = new List<BridgewayUser>();
        var children = new List<object>();
        for (var i = 0; i < clean.Count; i++)
        {
            var c = clean[i];
            var user = NewUser(collegeId, "Student", c.Name, c.Email, c.Phone, null, actor.UserId);
            var signIn = NewSignIn(c.Email);
            signIn.Id = user.UserId;
            var student = new Student
            {
                StudentId = Guid.NewGuid(), UserId = user.UserId, CollegeId = collegeId, StudentNumber = c.Number,
                Faculty = c.Faculty, Department = c.Department, StudyYear = c.Year, Gpa = c.Gpa
            };
            accounts.Add(user); signIns.Add(signIn); children.Add(student);
            children.Add(new History { ActorId = actor.UserId, EntityType = "Account", EntityId = user.UserId, Action = "Created", DetailsJson = JsonSerializer.Serialize(new { role = "Student", organizationId = collegeId, import = true }) });
            if (resolved[i] is { } supervisorId)
            {
                var assignment = new AcademicAssignment { AssignmentId = Guid.NewGuid(), StudentId = student.StudentId, SupervisorId = supervisorId, CollegeId = collegeId, CreatedBy = actor.UserId };
                children.Add(assignment);
                children.Add(new History { ActorId = actor.UserId, EntityType = "Assignment", EntityId = assignment.AssignmentId, Action = "Assigned", DetailsJson = JsonSerializer.Serialize(new { studentId = student.StudentId, supervisorId }) });
            }
        }

        var attempted = new List<UserAccount>();
        var commitStarted = false;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.UserAccounts.AddRange(accounts);
            await db.SaveChangesAsync(ct);
            db.AddRange(children);
            await db.SaveChangesAsync(ct);
            if (UsesInvitations)
            {
                // Local sign-in rows first (no passwords), then one bulk request asks Clerk to email every invitation.
                foreach (var signIn in signIns)
                {
                    var created = await users.CreateAsync(signIn);
                    if (!created.Succeeded)
                        return Outcome<ImportResult>.Fail(AccountFailure.Invalid, created.Errors.First().Description + " No students were created.");
                }
                var now = DateTime.UtcNow;
                var strays = new List<string>();
                try
                {
                    await clerkAccounts!.InviteManyAsync(accounts.Select(a => (a.UserId, a.Role, a.Email)).ToList(), InvitationRedirectUrl, (i, id) =>
                    {
                        if (i < 0) { strays.Add(id); return; }
                        accounts[i].InvitationId = id;
                        accounts[i].InvitedAt = now;
                        attempted.Add(accounts[i]);
                    }, ct);
                }
                finally { if (strays.Count > 0) await clerkAccounts!.UndoInvitationsAsync(strays); }
            }
            else
            {
                for (var i = 0; i < accounts.Count; i++)
                {
                    var created = await ProvisionSignInAsync(accounts[i], signIns[i], password, attempted, ct);
                    if (!created.Succeeded)
                        return Outcome<ImportResult>.Fail(AccountFailure.Invalid, created.Errors.First().Description + " No students were created.");
                }
            }
            await db.SaveChangesAsync(ct);
            commitStarted = true;
            await transaction.CommitAsync(CancellationToken.None);
            return Outcome<ImportResult>.Ok(new ImportResult(accounts.Count, []));
        }
        catch (ClerkAccountException ex)
        {
            return Outcome<ImportResult>.Fail(ex.Duplicate ? AccountFailure.Duplicate : AccountFailure.Invalid, ex.UserMessage + " No students were created in Bridgeway.");
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 } sql)
        {
            return Outcome<ImportResult>.Fail(AccountFailure.Duplicate, (sql.Message.Contains("UQ_Student_Number") ? StudentNumberTaken : EmailTaken) + " No students were created.");
        }
        finally
        {
            if (!commitStarted) await UndoClerkProvisioningAsync(attempted);
            db.ChangeTracker.Clear();
        }
    }
}
