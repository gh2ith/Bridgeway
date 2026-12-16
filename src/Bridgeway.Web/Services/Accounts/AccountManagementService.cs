using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Accounts;

/// <summary>
/// Reads and changes accounts after they are created: directories, edits, suspension, supervisor
/// assignment and partnerships. Every method takes the acting account's id, which must come from the signed-in
/// session. Scope is checked here as well as by the route's policy: a college administrator can only act
/// inside their own college, and Platform Admin manages only organizations and their administrators.
/// </summary>
public sealed class AccountManagementService(BridgewayDbContext db, UserManager<BridgewayUser> users, ClerkSettings? clerk = null, ClerkAccounts? clerkAccounts = null, ILogger<AccountManagementService>? logger = null)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This record was changed by someone else. Reload and try again.";

    // ---- directories ----

    public async Task<Outcome<IReadOnlyList<OrganizationSummary>>> ListOrganizationsAsync(Guid actorId, string kind, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "PlatformAdmin" })
            return Outcome<IReadOnlyList<OrganizationSummary>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var organizations = await db.Organizations.AsNoTracking().Where(o => o.Kind == kind).OrderBy(o => o.Name).ToListAsync(ct);
        var ids = organizations.Select(o => o.OrganizationId).ToList();
        var admins = await db.UserAccounts.AsNoTracking()
            .Where(u => u.OrganizationId != null && ids.Contains(u.OrganizationId.Value) && (u.Role == "CollegeAdmin" || u.Role == "CompanyAdmin"))
            .OrderBy(u => u.CreatedAt).ToListAsync(ct);
        var list = organizations.Select(o =>
        {
            var admin = admins.FirstOrDefault(a => a.OrganizationId == o.OrganizationId);
            return new OrganizationSummary(o.OrganizationId, o.Kind, o.Name, o.ReferenceCode, o.City, o.Address, o.Phone, o.Website, o.Status, Token(o.RowVersion),
                admin is null ? null : new AdminSummary(admin.UserId, admin.FullName, admin.Email, admin.Phone, admin.JobTitle, admin.Status, Token(admin.RowVersion), InvitationOf(admin)),
                DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc));
        }).ToList();
        return Outcome<IReadOnlyList<OrganizationSummary>>.Ok(list);
    }

    public async Task<Outcome<IReadOnlyList<StudentSummary>>> ListStudentsAsync(Guid actorId, Guid collegeId, CancellationToken ct = default)
    {
        if (!await CanReadCollegeAsync(actorId, collegeId, ct)) return Outcome<IReadOnlyList<StudentSummary>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var students = await (from s in db.Students
                              join u in db.UserAccounts on s.UserId equals u.UserId
                              where s.CollegeId == collegeId
                              orderby u.FullName
                              select new { s, u }).AsNoTracking().ToListAsync(ct);
        var current = await (from a in db.AcademicAssignments
                             join sv in db.Supervisors on a.SupervisorId equals sv.SupervisorId
                             join su in db.UserAccounts on sv.UserId equals su.UserId
                             where a.CollegeId == collegeId && a.EndedAt == null
                             select new { a.StudentId, a.SupervisorId, su.FullName }).AsNoTracking().ToListAsync(ct);
        var list = students.Select(x =>
        {
            var link = current.FirstOrDefault(c => c.StudentId == x.s.StudentId);
            return new StudentSummary(x.s.StudentId, x.u.UserId, x.u.FullName, x.s.StudentNumber, x.u.Email, x.u.Phone, x.s.Faculty, x.s.Department,
                x.s.StudyYear, x.s.Gpa, x.u.Status, link?.SupervisorId, link?.FullName, Token(x.u.RowVersion), InvitationOf(x.u));
        }).ToList();
        return Outcome<IReadOnlyList<StudentSummary>>.Ok(list);
    }

    public async Task<Outcome<IReadOnlyList<SupervisorSummary>>> ListSupervisorsAsync(Guid actorId, Guid collegeId, CancellationToken ct = default)
    {
        if (!await CanReadCollegeAsync(actorId, collegeId, ct)) return Outcome<IReadOnlyList<SupervisorSummary>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var supervisors = await (from s in db.Supervisors
                                 join u in db.UserAccounts on s.UserId equals u.UserId
                                 where s.CollegeId == collegeId
                                 orderby u.FullName
                                 select new { s, u }).AsNoTracking().ToListAsync(ct);
        var counts = await db.AcademicAssignments.AsNoTracking().Where(a => a.CollegeId == collegeId && a.EndedAt == null)
            .GroupBy(a => a.SupervisorId).Select(g => new { SupervisorId = g.Key, Count = g.Count() }).ToListAsync(ct);
        var list = supervisors.Select(x => new SupervisorSummary(x.s.SupervisorId, x.u.UserId, x.u.FullName, x.s.StaffNumber, x.u.Email, x.u.Phone,
            x.s.AcademicTitle, x.s.Faculty, x.s.Department, x.s.Office, x.s.OfficeHours, x.u.Status,
            counts.FirstOrDefault(c => c.SupervisorId == x.s.SupervisorId)?.Count ?? 0, Token(x.u.RowVersion), InvitationOf(x.u))).ToList();
        return Outcome<IReadOnlyList<SupervisorSummary>>.Ok(list);
    }

    // ---- organizations ----

    public async Task<Outcome<OrganizationSummary>> UpdateOrganizationAsync(Guid actorId, Guid organizationId, UpdateOrganizationRequest request, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "PlatformAdmin" }) return Outcome<OrganizationSummary>.Fail(AccountFailure.Forbidden, NotAllowed);
        var organization = await db.Organizations.FirstOrDefaultAsync(o => o.OrganizationId == organizationId, ct);
        if (organization is null) return Outcome<OrganizationSummary>.Fail(AccountFailure.NotFound, "Organization not found.");

        var name = AccountService.Clean(request.Name);
        var city = AccountService.Clean(request.City);
        var address = AccountService.Clean(request.Address);
        var phone = AccountService.Clean(request.Phone);
        var website = AccountService.CleanOrNull(request.Website);
        var problem = AccountService.First(
            AccountService.Text(name, organization.Kind == "College" ? "College / university name" : "Company name", 200),
            AccountService.Text(city, "City", 100), AccountService.Text(address, "Address", 300),
            AccountService.Phone(phone, "Organization phone"),
            website is null ? null : AccountService.Url(website, "Website", 300));
        if (problem is not null) return Outcome<OrganizationSummary>.Fail(AccountFailure.Invalid, problem);
        if (!TryOriginal(request.RowVersion, out var original)) return Outcome<OrganizationSummary>.Fail(AccountFailure.Invalid, Changed);

        db.Entry(organization).Property(o => o.RowVersion).OriginalValue = original;
        organization.Name = name; organization.City = city; organization.Address = address; organization.Phone = phone; organization.Website = website;
        // Always write the row, so the version check runs and moves even when the values did not change.
        db.Entry(organization).Property(o => o.Name).IsModified = true;
        db.Histories.Add(Entry(actorId, "Account", organization.OrganizationId, "Organization updated", null, new { organizationId, fields = new[] { "name", "city", "address", "phone", "website" } }));
        return await SaveAsync(() => Summary(organization), ct);
    }

    public async Task<Outcome<OrganizationSummary>> SetOrganizationStatusAsync(Guid actorId, Guid organizationId, string status, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "PlatformAdmin" }) return Outcome<OrganizationSummary>.Fail(AccountFailure.Forbidden, NotAllowed);
        if (status is not ("Active" or "Inactive")) return Outcome<OrganizationSummary>.Fail(AccountFailure.Invalid, "Status must be Active or Inactive.");
        var organization = await db.Organizations.FirstOrDefaultAsync(o => o.OrganizationId == organizationId, ct);
        if (organization is null) return Outcome<OrganizationSummary>.Fail(AccountFailure.NotFound, "Organization not found.");
        organization.Status = status;
        db.Histories.Add(Entry(actorId, "Account", organization.OrganizationId, status == "Active" ? "Organization activated" : "Organization deactivated", null, new { organizationId }));
        return await SaveAsync(() => Summary(organization), ct);
    }

    // ---- accounts ----

    public async Task<Outcome<CreatedAccount>> UpdateAccountAsync(Guid actorId, Guid userId, UpdateAccountRequest request, CancellationToken ct = default)
    {
        var account = await db.UserAccounts.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        var denied = await CheckManageAsync<CreatedAccount>(actorId, account, ct);
        if (denied is not null) return denied;
        var target = account!;

        var name = AccountService.Clean(request.FullName);
        var email = AccountService.Clean(request.Email).ToLowerInvariant();
        var phone = AccountService.Clean(request.Phone);
        var problem = AccountService.First(AccountService.Text(name, "Full name", 160), AccountService.Email(email, "Institutional email"), AccountService.Phone(phone, "Phone number"));

        Student? student = null; Supervisor? supervisor = null;
        string? number = null, faculty = null, department = null, year = null, title = null, office = null, hours = null, job = null;
        switch (target.Role)
        {
            case "Student":
                student = await db.Students.FirstAsync(s => s.UserId == userId, ct);
                number = AccountService.Clean(request.StudentNumber); faculty = AccountService.Clean(request.Faculty); department = AccountService.Clean(request.Department); year = AccountService.Clean(request.StudyYear);
                problem ??= AccountService.First(AccountService.Text(number, "Student ID", 40), AccountService.Text(faculty, "Faculty / college", 160), AccountService.Text(department, "Department / major", 160),
                    AccountService.StudyYears.Contains(year) ? null : "Choose the year of study.",
                    request.Gpa is >= 0m and <= 4m && decimal.Round(request.Gpa.Value, 2) == request.Gpa ? null : "Enter a GPA from 0 to 4 with at most two decimals.");
                break;
            case "Supervisor":
                supervisor = await db.Supervisors.FirstAsync(s => s.UserId == userId, ct);
                faculty = AccountService.Clean(request.Faculty); department = AccountService.Clean(request.Department); title = AccountService.Clean(request.AcademicTitle);
                office = AccountService.CleanOrNull(request.Office); hours = AccountService.CleanOrNull(request.OfficeHours);
                problem ??= AccountService.First(AccountService.Text(faculty, "Faculty / college", 160), AccountService.Text(department, "Department / major", 160),
                    AccountService.AcademicTitles.Contains(title) ? null : "Choose an academic title.",
                    office is { Length: > 160 } ? "Office / room must be 160 characters or fewer." : null,
                    hours is { Length: > 300 } ? "Office hours must be 300 characters or fewer." : null);
                break;
            default:
                job = AccountService.Clean(request.JobTitle);
                problem ??= AccountService.Text(job, "Administrator job title", 160);
                break;
        }
        if (problem is not null) return Outcome<CreatedAccount>.Fail(AccountFailure.Invalid, problem);
        if (!TryOriginal(request.RowVersion, out var original)) return Outcome<CreatedAccount>.Fail(AccountFailure.Invalid, Changed);

        if (!string.Equals(email, target.Email, StringComparison.OrdinalIgnoreCase) && await db.UserAccounts.AnyAsync(u => u.Email == email && u.UserId != userId, ct))
            return Outcome<CreatedAccount>.Fail(AccountFailure.Duplicate, AccountService.EmailTaken);
        if (student is not null && !string.Equals(number, student.StudentNumber, StringComparison.Ordinal) && await db.Students.AnyAsync(s => s.CollegeId == student.CollegeId && s.StudentNumber == number && s.StudentId != student.StudentId, ct))
            return Outcome<CreatedAccount>.Fail(AccountFailure.Duplicate, AccountService.StudentNumberTaken);

        var oldEmail = target.Email;
        var clerkSubject = target.ExternalAuthSubject;
        var emailChanged = !string.Equals(email, oldEmail, StringComparison.Ordinal);
        // Not signed up yet: the invitation goes to the new address instead, and the old link is revoked after the save.
        var oldInvitation = target.InvitationId;
        var reinvite = clerk?.Enabled == true && emailChanged && clerkSubject is null && oldInvitation is not null
            && target.InvitationRevokedAt is null && target.Status == "Active";
        if (clerk?.Enabled == true && emailChanged && clerkSubject is null && oldInvitation is null)
            return Outcome<CreatedAccount>.Fail(AccountFailure.Invalid, "This account has no linked Clerk login.");

        var clerkEmailAttempted = false;
        string? newInvitation = null;
        var committed = false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (emailChanged)
            {
                // The email is part of a unique key, which EF will not modify through the tracked entity.
                // Update it directly, checking the version, then reload so the rest of the edit sees the new version.
                var updated = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE core.UserAccount SET Email = {email} WHERE UserId = {userId} AND RowVersion = {original}", ct);
                if (updated == 0) { await transaction.RollbackAsync(ct); db.ChangeTracker.Clear(); return Outcome<CreatedAccount>.Fail(AccountFailure.Conflict, Changed); }
                // Reloading a changed key value is refused too, so read the rows again from a clean tracker.
                db.ChangeTracker.Clear();
                target = await db.UserAccounts.FirstAsync(u => u.UserId == userId, ct);
                if (student is not null) student = await db.Students.FirstAsync(s => s.UserId == userId, ct);
                if (supervisor is not null) supervisor = await db.Supervisors.FirstAsync(s => s.UserId == userId, ct);
            }
            else db.Entry(target).Property(u => u.RowVersion).OriginalValue = original;
            target.FullName = name; target.Phone = phone;
            if (job is not null) target.JobTitle = job;
            // Touch the account row on every edit so its version always moves, even when only the profile changed.
            db.Entry(target).Property(u => u.FullName).IsModified = true;
            if (student is not null) { student.StudentNumber = number!; student.Faculty = faculty!; student.Department = department!; student.StudyYear = year!; student.Gpa = request.Gpa!.Value; student.ProfileUpdatedAt = DateTime.UtcNow; }
            if (supervisor is not null) { supervisor.Faculty = faculty!; supervisor.Department = department!; supervisor.AcademicTitle = title!; supervisor.Office = office; supervisor.OfficeHours = hours; }
            db.Histories.Add(Entry(actorId, "Account", userId, "Updated", null, new { role = target.Role, emailChanged }));
            if (reinvite)
            {
                newInvitation = await clerkAccounts!.InviteAsync(userId, target.Role, email, clerk!.Origin + SignInRoutes.Login, ct);
                target.InvitationId = newInvitation;
                target.InvitedAt = DateTime.UtcNow;
                db.Histories.Add(Entry(actorId, "Account", userId, "InvitationSent", null, new { role = target.Role, reason = "email-changed" }));
            }
            await db.SaveChangesAsync(ct);

            if (emailChanged)
            {
                var signIn = await users.FindByIdAsync(userId.ToString());
                if (signIn is not null)
                {
                    var set = await users.SetEmailAsync(signIn, email);
                    if (set.Succeeded) set = await users.SetUserNameAsync(signIn, email);
                    if (!set.Succeeded) { await transaction.RollbackAsync(ct); db.ChangeTracker.Clear(); return Outcome<CreatedAccount>.Fail(AccountFailure.Invalid, set.Errors.First().Description); }
                }
            }
            if (clerk?.Enabled == true && emailChanged && clerkSubject is not null)
            {
                clerkEmailAttempted = true;
                await clerkAccounts!.ReplaceEmailAsync(clerkSubject, email, oldEmail, ct);
            }
            await transaction.CommitAsync(CancellationToken.None);
            committed = true;
            if (reinvite) await clerkAccounts!.UndoInvitationsAsync([oldInvitation!]);
            return Outcome<CreatedAccount>.Ok(new CreatedAccount(userId, target.OrganizationId, student?.StudentId ?? supervisor?.SupervisorId, supervisor?.StaffNumber));
        }
        catch (ClerkAccountException ex)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            if (clerkEmailAttempted) await RestoreClerkEmailAsync(clerkSubject!, oldEmail, email, userId);
            return Outcome<CreatedAccount>.Fail(ex.Duplicate ? AccountFailure.Duplicate : AccountFailure.Invalid, ex.UserMessage);
        }
        catch (OperationCanceledException) when (clerkEmailAttempted)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            await RestoreClerkEmailAsync(clerkSubject!, oldEmail, email, userId);
            throw;
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<CreatedAccount>.Fail(AccountFailure.Conflict, Changed); }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException && ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 })
        {
            // Another request took the same email or student ID after the check above.
            var sql = (Microsoft.Data.SqlClient.SqlException)ex.GetBaseException();
            db.ChangeTracker.Clear();
            return Outcome<CreatedAccount>.Fail(AccountFailure.Duplicate, sql.Message.Contains("UQ_Student_Number") ? AccountService.StudentNumberTaken : AccountService.EmailTaken);
        }
        catch (DbUpdateException ex) when (ex.GetBaseException() is Microsoft.Data.SqlClient.SqlException { Number: 2627 or 2601 } sql)
        {
            db.ChangeTracker.Clear();
            return Outcome<CreatedAccount>.Fail(AccountFailure.Duplicate, sql.Message.Contains("UQ_Student_Number") ? AccountService.StudentNumberTaken : AccountService.EmailTaken);
        }
        finally
        {
            // The new address's invitation must not outlive an edit that was not saved.
            if (!committed && newInvitation is not null) await clerkAccounts!.UndoInvitationsAsync([newInvitation]);
        }
    }

    private async Task RestoreClerkEmailAsync(string subject, string oldEmail, string attemptedEmail, Guid userId)
    {
        try { await clerkAccounts!.ReplaceEmailAsync(subject, oldEmail, attemptedEmail, CancellationToken.None); }
        catch (ClerkAccountException)
        {
            logger?.LogError("Could not restore the Clerk sign-in email for Bridgeway account {UserId}.", userId);
        }
    }

    public async Task<Outcome<bool>> SetAccountStatusAsync(Guid actorId, Guid userId, string status, CancellationToken ct = default)
    {
        if (status is not ("Active" or "Suspended")) return Outcome<bool>.Fail(AccountFailure.Invalid, "Status must be Active or Suspended.");
        var account = await db.UserAccounts.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        var denied = await CheckManageAsync<bool>(actorId, account, ct);
        if (denied is not null) return denied;
        if (userId == actorId) return Outcome<bool>.Fail(AccountFailure.Forbidden, "You cannot change the status of your own account.");
        var target = account!;
        var statusChanged = target.Status != status;
        var subject = clerk?.Enabled == true ? target.ExternalAuthSubject : null;
        if (!statusChanged && subject is null) return Outcome<bool>.Ok(true);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        target.Status = status;
        if (statusChanged)
            db.Histories.Add(Entry(actorId, "Account", userId, status == "Suspended" ? "Suspended" : "Reactivated", null, new { role = target.Role }));
        // Hold the SQL account row until the remote operation and local update finish.
        db.Entry(target).Property(u => u.Status).IsModified = true;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<bool>.Fail(AccountFailure.Conflict, Changed); }

        if (subject is not null)
        {
            try
            {
                var suspend = status == "Suspended";
                // If a previous suspension reached only SQL during an outage, revoke old sessions before reactivation.
                if (!suspend && statusChanged) await clerkAccounts!.SetSuspensionAsync(subject, true, CancellationToken.None);
                await clerkAccounts!.SetSuspensionAsync(subject, suspend, CancellationToken.None);
            }
            catch (ClerkAccountException ex)
            {
                if (status == "Suspended") await transaction.CommitAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                return Outcome<bool>.Fail(AccountFailure.Invalid, status == "Suspended"
                    ? "Bridgeway access is suspended. Clerk could not revoke sessions. Retry the suspension to finish."
                    : ex.UserMessage);
            }
        }
        else if (clerk?.Enabled == true)
        {
            // Not signed up yet: a suspended account's invitation link stops working. Reactivation does not resend it.
            if (status == "Suspended" && target.InvitationId is { } invitation && target.InvitationRevokedAt is null)
            {
                try { await clerkAccounts!.RevokeInvitationAsync(invitation, CancellationToken.None); }
                catch (ClerkAccountException ex)
                {
                    db.ChangeTracker.Clear();
                    return Outcome<bool>.Fail(AccountFailure.Invalid, "Nothing was changed. Clerk could not revoke the invitation. " + ex.UserMessage);
                }
                target.InvitationRevokedAt = DateTime.UtcNow;
                db.Histories.Add(Entry(actorId, "Account", userId, "InvitationRevoked", null, new { role = target.Role, reason = "suspended" }));
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        else
        {
            var signIn = await users.FindByIdAsync(userId.ToString());
            if (signIn is not null) await users.UpdateSecurityStampAsync(signIn);
        }
        await transaction.CommitAsync(CancellationToken.None);
        return Outcome<bool>.Ok(true);
    }

    // ---- invitations ----

    /// <summary>
    /// Sends a new Clerk invitation to someone who has not set up their sign-in yet. The new link is saved first;
    /// then the previous link is revoked. Clerk sends the email; Bridgeway does not see whether it was delivered.
    /// </summary>
    public async Task<Outcome<InvitationSummary>> ResendInvitationAsync(Guid actorId, Guid userId, CancellationToken ct = default)
    {
        var account = await db.UserAccounts.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        var denied = await CheckManageAsync<InvitationSummary>(actorId, account, ct);
        if (denied is not null) return denied;
        var target = account!;
        if (clerk?.Enabled != true) return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "Invitations need Clerk sign-in, which is off here.");
        if (target.ExternalAuthSubject is not null) return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "This person has already set up their sign-in.");
        if (target.Status != "Active") return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "Reactivate the account before sending an invitation.");

        var previous = target.InvitationRevokedAt is null ? target.InvitationId : null;
        string created;
        try { created = await clerkAccounts!.InviteAsync(userId, target.Role, target.Email, clerk.Origin + SignInRoutes.Login, ct); }
        catch (ClerkAccountException ex) { return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "No invitation was sent. " + ex.UserMessage); }

        target.InvitationId = created;
        target.InvitedAt = DateTime.UtcNow;
        target.InvitationRevokedAt = null;
        db.Histories.Add(Entry(actorId, "Account", userId, "InvitationSent", null, new { role = target.Role, resend = previous is not null }));
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex) when (ex is DbUpdateException or OperationCanceledException)
        {
            db.ChangeTracker.Clear();
            await clerkAccounts.UndoInvitationsAsync([created]);
            if (ex is DbUpdateConcurrencyException) return Outcome<InvitationSummary>.Fail(AccountFailure.Conflict, Changed);
            throw;
        }
        if (previous is not null) await clerkAccounts.UndoInvitationsAsync([previous]);
        return Outcome<InvitationSummary>.Ok(InvitationOf(target)!);
    }

    /// <summary>Stops the current invitation link from working. The account stays; a new invitation can be sent later.</summary>
    public async Task<Outcome<InvitationSummary>> RevokeInvitationAsync(Guid actorId, Guid userId, CancellationToken ct = default)
    {
        var account = await db.UserAccounts.FirstOrDefaultAsync(u => u.UserId == userId, ct);
        var denied = await CheckManageAsync<InvitationSummary>(actorId, account, ct);
        if (denied is not null) return denied;
        var target = account!;
        if (clerk?.Enabled != true) return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "Invitations need Clerk sign-in, which is off here.");
        if (target.ExternalAuthSubject is not null) return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "This person has already set up their sign-in. Suspend the account to block access.");
        if (target.InvitationId is not { } invitation) return Outcome<InvitationSummary>.Fail(AccountFailure.NotFound, "This account has no invitation.");
        if (target.InvitationRevokedAt is not null) return Outcome<InvitationSummary>.Ok(InvitationOf(target)!);

        try { await clerkAccounts!.RevokeInvitationAsync(invitation, ct); }
        catch (ClerkAccountException ex) { return Outcome<InvitationSummary>.Fail(AccountFailure.Invalid, "The invitation is still active. " + ex.UserMessage); }
        target.InvitationRevokedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, "Account", userId, "InvitationRevoked", null, new { role = target.Role }));
        return await SaveAsync(() => InvitationOf(target)!, ct);
    }

    internal static InvitationSummary? InvitationOf(UserAccount u) =>
        u.InvitationId is null ? null
        : new InvitationSummary(
            u.ExternalAuthSubject is not null ? "Accepted"
            : u.InvitationRevokedAt is not null ? "Revoked"
            : u.InvitedAt < DateTime.UtcNow.AddDays(-ClerkAccounts.InvitationDays) ? "Expired"
            : "Pending",
            u.InvitedAt is { } sent ? DateTime.SpecifyKind(sent, DateTimeKind.Utc) : null);

    /// <summary>Changes a student's academic supervisor. This is academic only: it never touches applications or training.</summary>
    public async Task<Outcome<bool>> AssignSupervisorAsync(Guid actorId, Guid studentId, Guid? supervisorId, CancellationToken ct = default)
    {
        var student = await db.Students.FirstOrDefaultAsync(s => s.StudentId == studentId, ct);
        if (student is null) return Outcome<bool>.Fail(AccountFailure.NotFound, "Student not found.");
        if (await ActorAsync(actorId, ct) is not { Role: "CollegeAdmin" } actor || actor.OrganizationId != student.CollegeId) return Outcome<bool>.Fail(AccountFailure.Forbidden, NotAllowed);
        if (supervisorId is { } id)
        {
            var usable = await (from s in db.Supervisors join u in db.UserAccounts on s.UserId equals u.UserId
                                where s.SupervisorId == id && s.CollegeId == student.CollegeId && u.Status == "Active" select s.SupervisorId).AnyAsync(ct);
            if (!usable) return Outcome<bool>.Fail(AccountFailure.NotFound, "Choose an active academic supervisor from this college.");
        }
        var current = await db.AcademicAssignments.FirstOrDefaultAsync(a => a.StudentId == studentId && a.EndedAt == null, ct);
        if (current?.SupervisorId == supervisorId) return Outcome<bool>.Ok(true);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (current is not null)
        {
            current.EndedAt = DateTime.UtcNow; current.EndedBy = actorId;
            db.Histories.Add(Entry(actorId, "Assignment", current.AssignmentId, "Ended", null, new { studentId, supervisorId = current.SupervisorId }));
            await db.SaveChangesAsync(ct);
        }
        if (supervisorId is { } next)
        {
            var assignment = new AcademicAssignment { AssignmentId = Guid.NewGuid(), StudentId = studentId, SupervisorId = next, CollegeId = student.CollegeId, CreatedBy = actorId };
            db.AcademicAssignments.Add(assignment);
            db.Histories.Add(Entry(actorId, "Assignment", assignment.AssignmentId, "Assigned", null, new { studentId, supervisorId = next }));
            await db.SaveChangesAsync(ct);
        }
        // The student's open support tickets follow the assignment: to the new supervisor, or back to waiting for one.
        var open = await db.Tickets.Where(t => t.RequesterId == student.UserId && t.RecipientRole == "Supervisor" && t.Status != "Resolved" && t.RecipientSupervisorId != supervisorId).ToListAsync(ct);
        foreach (var ticket in open)
        {
            ticket.RecipientSupervisorId = supervisorId; ticket.UpdatedAt = DateTime.UtcNow;
            db.TicketEntries.Add(new TicketEntry { EntryId = Guid.NewGuid(), TicketId = ticket.TicketId, ActorId = actorId, Kind = "Routing", Action = supervisorId is null ? "Waiting for a supervisor" : "Routed to the new supervisor", ToStatus = ticket.Status, RecipientSupervisorId = supervisorId });
        }
        if (open.Count > 0) await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Outcome<bool>.Ok(true);
    }

    // ---- partnerships ----

    public async Task<Outcome<IReadOnlyList<PartnershipSummary>>> ListPartnershipsAsync(Guid actorId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "PlatformAdmin" or "CollegeAdmin" or "CompanyAdmin" }) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.Forbidden, NotAllowed);
        // A college and a company are linked only when Platform Admin has created a partnership row for them.
        var links = db.Partnerships.AsNoTracking();
        if (actor.Role == "CollegeAdmin") links = links.Where(p => p.CollegeId == actor.OrganizationId);
        if (actor.Role == "CompanyAdmin") links = links.Where(p => p.CompanyId == actor.OrganizationId);
        var rows = await (from p in links
                          join college in db.Organizations on p.CollegeId equals college.OrganizationId
                          join company in db.Organizations on p.CompanyId equals company.OrganizationId
                          orderby college.Name, company.Name
                          select new { p, CollegeName = college.Name, CompanyName = company.Name }).ToListAsync(ct);
        return Outcome<IReadOnlyList<PartnershipSummary>>.Ok(rows.Select(r => PartnershipOf(r.p, r.CollegeName, r.CompanyName)).ToList());
    }

    /// <summary>
    /// Platform Admin links one organization to colleges or companies of the other kind. Both sides must be active.
    /// Pairs that already have a partnership row are left as they are, so a paused link is not resumed here.
    /// Returns the partnerships created.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<PartnershipSummary>>> LinkPartnershipsAsync(Guid actorId, Guid organizationId, IReadOnlyList<Guid> partnerIds, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is not { Role: "PlatformAdmin" }) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.Forbidden, "Only Platform Admin can link colleges and companies.");
        var ids = (partnerIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.Invalid, "Choose at least one organization to link.");
        if (ids.Count > 500) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.Invalid, "Link at most 500 organizations at a time.");
        var organization = await db.Organizations.AsNoTracking().FirstOrDefaultAsync(o => o.OrganizationId == organizationId, ct);
        if (organization is null || organization.Kind is not ("College" or "Company")) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.NotFound, "Organization not found.");
        if (organization.Status != "Active") return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.Invalid, $"{organization.Name} must be active before it can be linked.");
        var partnerKind = organization.Kind == "College" ? "Company" : "College";
        var partners = await db.Organizations.AsNoTracking().Where(o => ids.Contains(o.OrganizationId) && o.Kind == partnerKind).ToListAsync(ct);
        if (partners.Count != ids.Count) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.NotFound, $"One or more selected {partnerKind.ToLowerInvariant()} accounts were not found. Reload and try again.");
        var inactive = partners.FirstOrDefault(o => o.Status != "Active");
        if (inactive is not null) return Outcome<IReadOnlyList<PartnershipSummary>>.Fail(AccountFailure.Invalid, $"{inactive.Name} is inactive, so it cannot be linked.");

        var isCollege = organization.Kind == "College";
        var existing = await db.Partnerships.AsNoTracking()
            .Where(p => isCollege ? p.CollegeId == organizationId && ids.Contains(p.CompanyId) : p.CompanyId == organizationId && ids.Contains(p.CollegeId))
            .Select(p => isCollege ? p.CompanyId : p.CollegeId).ToListAsync(ct);
        var created = new List<(Partnership Link, string CollegeName, string CompanyName)>();
        foreach (var partner in partners.Where(p => !existing.Contains(p.OrganizationId)).OrderBy(p => p.Name))
        {
            var college = isCollege ? organization : partner;
            var company = isCollege ? partner : organization;
            var link = new Partnership { PartnershipId = Guid.NewGuid(), CollegeId = college.OrganizationId, CompanyId = company.OrganizationId, Status = "Active", CreatedBy = actorId };
            db.Partnerships.Add(link);
            db.Histories.Add(Entry(actorId, "Partnership", link.PartnershipId, "Linked", null, new { collegeId = college.OrganizationId, companyId = company.OrganizationId }));
            created.Add((link, college.Name, company.Name));
        }
        if (created.Count == 0) return Outcome<IReadOnlyList<PartnershipSummary>>.Ok([]);
        return await SaveAsync<IReadOnlyList<PartnershipSummary>>(() => created.Select(c => PartnershipOf(c.Link, c.CollegeName, c.CompanyName)).ToList(), ct);
    }

    /// <summary>
    /// Pauses or resumes an existing link between a college and a company. Without a row the two are not linked,
    /// and Platform Admin links them with LinkPartnershipsAsync. Platform Admin can pause or resume. A college administrator can pause or resume
    /// only links to their college. A company administrator can pause only links to their company, and resuming
    /// needs both organizations to be Active. Existing training and history are never changed by pausing.
    /// </summary>
    public async Task<Outcome<PartnershipSummary>> SetPartnershipAsync(Guid actorId, Guid collegeId, Guid companyId, string status, string? reason, CancellationToken ct = default)
    {
        if (status is not ("Active" or "Inactive")) return Outcome<PartnershipSummary>.Fail(AccountFailure.Invalid, "Status must be Active or Inactive.");
        var actor = await ActorAsync(actorId, ct);
        var pausing = status == "Inactive";
        var allowed = actor switch
        {
            { Role: "PlatformAdmin" } => true,
            { Role: "CollegeAdmin" } => actor.OrganizationId == collegeId,
            { Role: "CompanyAdmin" } => pausing && actor.OrganizationId == companyId,
            _ => false
        };
        if (!allowed) return Outcome<PartnershipSummary>.Fail(AccountFailure.Forbidden, pausing ? NotAllowed : "Only Platform Admin or the linked college administrator can resume a partnership.");

        var college = await db.Organizations.FirstOrDefaultAsync(o => o.OrganizationId == collegeId && o.Kind == "College", ct);
        var company = await db.Organizations.FirstOrDefaultAsync(o => o.OrganizationId == companyId && o.Kind == "Company", ct);
        if (college is null || company is null) return Outcome<PartnershipSummary>.Fail(AccountFailure.NotFound, "College or company not found.");
        if (!pausing && (college.Status != "Active" || company.Status != "Active"))
            return Outcome<PartnershipSummary>.Fail(AccountFailure.Invalid, "Both organization accounts must be active before resuming this partnership.");

        var link = await db.Partnerships.FirstOrDefaultAsync(p => p.CollegeId == collegeId && p.CompanyId == companyId, ct);
        if (link is null)
            return Outcome<PartnershipSummary>.Fail(AccountFailure.NotFound, $"{college.Name} and {company.Name} are not linked. Platform Admin links them from Partnerships.");
        if (link.Status == status) return Outcome<PartnershipSummary>.Ok(PartnershipOf(link, college.Name, company.Name));
        else { link.Status = status; link.UpdatedAt = DateTime.UtcNow; }
        db.Histories.Add(Entry(actorId, "Partnership", link.PartnershipId, pausing ? "Paused" : "Resumed", AccountService.CleanOrNull(reason), new { collegeId, companyId }));
        return await SaveAsync(() => PartnershipOf(link, college.Name, company.Name), ct);
    }

    // ---- shared helpers ----

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private async Task<bool> CanReadCollegeAsync(Guid actorId, Guid collegeId, CancellationToken ct) =>
        await ActorAsync(actorId, ct) is { } actor && (actor.Role == "PlatformAdmin" || (actor.Role == "CollegeAdmin" && actor.OrganizationId == collegeId));

    /// <summary>Who may manage whom: a college administrator manages students and supervisors of their own college; Platform Admin manages organization administrators.</summary>
    private async Task<Outcome<T>?> CheckManageAsync<T>(Guid actorId, UserAccount? target, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null) return Outcome<T>.Fail(AccountFailure.Forbidden, NotAllowed);
        if (target is null) return Outcome<T>.Fail(AccountFailure.NotFound, "Account not found.");
        var allowed = target.Role switch
        {
            "Student" or "Supervisor" => actor is { Role: "CollegeAdmin" } && actor.OrganizationId == target.OrganizationId,
            "CollegeAdmin" or "CompanyAdmin" => actor.Role == "PlatformAdmin",
            _ => false
        };
        return allowed ? null : Outcome<T>.Fail(AccountFailure.Forbidden, NotAllowed);
    }

    private static string Token(byte[] rowVersion) => Convert.ToBase64String(rowVersion);

    private static bool TryOriginal(string? token, out byte[] value)
    {
        value = [];
        if (string.IsNullOrWhiteSpace(token)) return false;
        try { value = Convert.FromBase64String(token); return value.Length == 8; } catch (FormatException) { return false; }
    }

    private static History Entry(Guid actorId, string type, Guid entityId, string action, string? reason, object details) => new()
    {
        ActorId = actorId, EntityType = type, EntityId = entityId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details)
    };

    private static OrganizationSummary Summary(Organization o) =>
        new(o.OrganizationId, o.Kind, o.Name, o.ReferenceCode, o.City, o.Address, o.Phone, o.Website, o.Status, Token(o.RowVersion), null,
            DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc));

    private static PartnershipSummary PartnershipOf(Partnership p, string collegeName, string companyName) =>
        new(p.PartnershipId, p.CollegeId, collegeName, p.CompanyId, companyName, p.Status, p.UpdatedAt, Token(p.RowVersion));

    private async Task<Outcome<T>> SaveAsync<T>(Func<T> result, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return Outcome<T>.Ok(result());
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<T>.Fail(AccountFailure.Conflict, Changed); }
    }
}
