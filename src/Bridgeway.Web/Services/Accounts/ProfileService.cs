using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Services.Listings;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Services.Accounts;

public sealed record CvView(Guid FileId, string FileName, long ByteSize, DateTime SelectedAt, bool Indexed = false);
public sealed record StudentProfileView(
    Guid StudentId, string FullName, string Email, string? Phone, string StudentNumber, string Faculty, string Department, string StudyYear, decimal Gpa,
    string? DisplayName, string? ProfilePhone, string? Bio, IReadOnlyList<string> Skills, CvView? Cv, DateTime? ProfileUpdatedAt, string RowVersion);
/// <summary>The details a student edits themselves. Their name, student ID, faculty and GPA are managed by the college.</summary>
public sealed record UpdateStudentProfileRequest(string RowVersion, string? DisplayName, string? ProfilePhone, string? Bio, IReadOnlyList<string> Skills);
public sealed record CvInput(string FileName, long ByteSize, string? MediaType, byte[]? Content = null);

public sealed record CompanyProfileView(Guid CompanyId, string Name, string ReferenceCode, string? City, string? Address, string? Phone, string? Website, string? Industry, string? About, string RowVersion);
public sealed record UpdateCompanyProfileRequest(string RowVersion, string Name, string City, string Address, string Phone, string? Website, string? Industry, string? About);

/// <summary>A college's one training program, shared by all its students.</summary>
public sealed record CollegeProgramView(Guid CollegeId, string CollegeName, int RequiredHours, int MinimumWeeks, int? MaximumWeeklyHours, DateTime? UpdatedAt, string RowVersion);
public sealed record UpdateCollegeProgramRequest(string RowVersion, int RequiredHours, int MinimumWeeks, int? MaximumWeeklyHours);

public sealed record SeenBody(string Section, string Version);

/// <summary>
/// Students can supply a CV for private matching. Only metadata and term fingerprints are retained.
/// Skills are copied into an application when it is submitted. Preferences and the "unseen activity" markers belong to each viewer. A company edits its
/// own profile, and a college administrator edits the college's single training program, which affects only applications made
/// afterwards: existing applications and placements keep the program they were made under. Every method takes the acting
/// account's id from the signed-in session.
/// </summary>
public sealed class ProfileService(BridgewayDbContext db, IConfiguration? configuration = null)
{
    private const string NotAllowed = "You do not have access to this.";
    private const string Changed = "This record was changed by someone else. Reload and try again.";
    private static readonly string[] CvTypes = [".pdf", ".doc", ".docx"];
    private const long MaxCvBytes = 5 * 1024 * 1024;

    // ---- student ----

    public async Task<Outcome<StudentProfileView>> GetStudentProfileAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<StudentProfileView>.Fail(AccountFailure.Forbidden, NotAllowed);
        return Outcome<StudentProfileView>.Ok(await StudentViewAsync(actorId, ct));
    }

    public async Task<Outcome<StudentProfileView>> UpdateStudentProfileAsync(Guid actorId, UpdateStudentProfileRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<StudentProfileView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var student = await db.Students.FirstAsync(s => s.UserId == actorId, ct);
        var display = AccountService.CleanOrNull(request.DisplayName);
        var phone = AccountService.CleanOrNull(request.ProfilePhone);
        var bio = AccountService.CleanOrNull(request.Bio);
        var skills = (request.Skills ?? []).Select(s => AccountService.Clean(s)).ToList();
        var problem = (display is { Length: > 160 } ? "The display name must be 160 characters or fewer." : null)
            ?? (phone is not null ? AccountService.Phone(phone, "Phone number") : null)
            ?? (bio is { Length: > 3000 } ? "The bio must be 3000 characters or fewer." : null)
            ?? (skills.Count > 20 ? "Choose at most 20 skills." : null)
            ?? (skills.Any(s => s.Length is 0 or > 40) ? "Each skill needs 1 to 40 characters." : null)
            ?? (skills.Distinct(StringComparer.OrdinalIgnoreCase).Count() != skills.Count ? "Each skill can be chosen once." : null);
        if (problem is not null) return Outcome<StudentProfileView>.Fail(AccountFailure.Invalid, problem);
        if (!TryOriginal(request.RowVersion, out var original)) return Outcome<StudentProfileView>.Fail(AccountFailure.Invalid, Changed);

        db.Entry(student).Property(s => s.RowVersion).OriginalValue = original;
        student.DisplayName = display; student.ProfilePhone = phone; student.Bio = bio; student.SkillsJson = JsonSerializer.Serialize(skills); student.ProfileUpdatedAt = DateTime.UtcNow;
        db.Entry(student).Property(s => s.ProfileUpdatedAt).IsModified = true;
        return await SaveStudentAsync(actorId, ct);
    }

    /// <summary>Records the CV the student selects. Legacy clients may submit just the metadata.</summary>
    public async Task<Outcome<StudentProfileView>> SelectCvAsync(Guid actorId, CvInput cv, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<StudentProfileView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var name = AccountService.Clean(cv.FileName);
        if (name.Length is 0 or > 255 || !CvTypes.Any(t => name.EndsWith(t, StringComparison.OrdinalIgnoreCase))) return Outcome<StudentProfileView>.Fail(AccountFailure.Invalid, "Choose a PDF, DOC or DOCX file.");
        if (cv.ByteSize is <= 0 or > MaxCvBytes) return Outcome<StudentProfileView>.Fail(AccountFailure.Invalid, "A CV must be larger than 0 bytes and at most 5 MB.");
        var student = await db.Students.FirstAsync(s => s.UserId == actorId, ct);
        var media = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document" : "application/msword";
        var file = new FileAsset { FileId = Guid.NewGuid(), OwnerId = actorId, Purpose = "Cv", FileName = name, MediaType = media, ByteSize = cv.ByteSize };
        if (cv.Content is { } bytes)
        {
            if (bytes.Length != cv.ByteSize || await CvReader.ReadIndexAsync(name, bytes, file.FileId, configuration, ct) is not { } terms)
                return Outcome<StudentProfileView>.Fail(AccountFailure.Invalid,
                    "We could not read this CV. Choose an unlocked document with selectable text, up to 30 PDF pages.");
            file.Content = terms;
            file.StorageProvider = InternshipMatcher.Provider;
        }
        await RemoveCvIndexAsync(student.CvFileId, actorId, ct);
        db.FileAssets.Add(file);
        student.CvFileId = file.FileId; student.ProfileUpdatedAt = DateTime.UtcNow;
        return await SaveStudentAsync(actorId, ct);
    }

    public async Task<Outcome<StudentProfileView>> ClearCvAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "Student" }) return Outcome<StudentProfileView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var student = await db.Students.FirstAsync(s => s.UserId == actorId, ct);
        await RemoveCvIndexAsync(student.CvFileId, actorId, ct);
        student.CvFileId = null; student.ProfileUpdatedAt = DateTime.UtcNow;
        return await SaveStudentAsync(actorId, ct);
    }

    private async Task RemoveCvIndexAsync(Guid? id, Guid owner, CancellationToken ct)
    {
        if (id is null) return;
        var previous = await db.FileAssets.SingleOrDefaultAsync(f => f.FileId == id && f.OwnerId == owner
            && f.Purpose == "Cv" && f.StorageProvider == InternshipMatcher.Provider, ct);
        if (previous is null) return;
        previous.Content = null;
        previous.StorageProvider = null;
        previous.RemovedAt = DateTime.UtcNow;
    }

    // ---- company ----

    public async Task<Outcome<CompanyProfileView>> GetCompanyProfileAsync(Guid actorId, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } id }) return Outcome<CompanyProfileView>.Fail(AccountFailure.Forbidden, NotAllowed);
        return Outcome<CompanyProfileView>.Ok(await CompanyViewAsync(id, ct));
    }

    public async Task<Outcome<CompanyProfileView>> UpdateCompanyProfileAsync(Guid actorId, UpdateCompanyProfileRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CompanyAdmin", OrganizationId: { } id }) return Outcome<CompanyProfileView>.Fail(AccountFailure.Forbidden, NotAllowed);
        var company = await db.Organizations.FirstAsync(o => o.OrganizationId == id, ct);
        var name = AccountService.Clean(request.Name); var city = AccountService.Clean(request.City); var address = AccountService.Clean(request.Address); var phone = AccountService.Clean(request.Phone);
        var website = AccountService.CleanOrNull(request.Website); var industry = AccountService.CleanOrNull(request.Industry); var about = AccountService.CleanOrNull(request.About);
        var problem = AccountService.First(AccountService.Text(name, "Company name", 200), AccountService.Text(city, "City", 100), AccountService.Text(address, "Address", 300), AccountService.Phone(phone, "Organization phone"),
            website is null ? null : AccountService.Url(website, "Website", 300), industry is { Length: > 160 } ? "Industry must be 160 characters or fewer." : null, about is { Length: > 4000 } ? "About must be 4000 characters or fewer." : null);
        if (problem is not null) return Outcome<CompanyProfileView>.Fail(AccountFailure.Invalid, problem);
        if (!TryOriginal(request.RowVersion, out var original)) return Outcome<CompanyProfileView>.Fail(AccountFailure.Invalid, Changed);
        db.Entry(company).Property(o => o.RowVersion).OriginalValue = original;
        company.Name = name; company.City = city; company.Address = address; company.Phone = phone; company.Website = website; company.Industry = industry; company.About = about;
        db.Entry(company).Property(o => o.Name).IsModified = true;
        db.Histories.Add(Entry(actorId, "Account", id, "Company profile updated", null));
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<CompanyProfileView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return Outcome<CompanyProfileView>.Ok(await CompanyViewAsync(id, ct));
    }

    // ---- college program ----

    public async Task<Outcome<CollegeProgramView>> GetCollegeProgramAsync(Guid actorId, Guid collegeId, CancellationToken ct = default)
    {
        var actor = await ActorAsync(actorId, ct);
        var allowed = actor is not null && ((actor.Role == "CollegeAdmin" && actor.OrganizationId == collegeId) || (actor.Role == "PlatformAdmin")
            || (actor.Role is "Student" or "Supervisor" && actor.OrganizationId == collegeId));
        if (!allowed) return Outcome<CollegeProgramView>.Fail(AccountFailure.NotFound, "College not found.");
        var view = await ProgramViewAsync(collegeId, ct);
        return view is null ? Outcome<CollegeProgramView>.Fail(AccountFailure.NotFound, "College not found.") : Outcome<CollegeProgramView>.Ok(view);
    }

    /// <summary>
    /// The college administrator edits the college's single program: required hours, minimum weeks and an optional weekly limit.
    /// It applies to applications made afterwards. Applications and placements already made keep the program they were made under.
    /// </summary>
    public async Task<Outcome<CollegeProgramView>> UpdateCollegeProgramAsync(Guid actorId, Guid collegeId, UpdateCollegeProgramRequest request, CancellationToken ct = default)
    {
        if (await ActorAsync(actorId, ct) is not { Role: "CollegeAdmin" } actor || actor.OrganizationId != collegeId) return Outcome<CollegeProgramView>.Fail(AccountFailure.NotFound, "College not found.");
        var problem = request.RequiredHours is < 1 or > TrainingScheduleLimits.MaximumHours ? $"Required hours must be from 1 to {TrainingScheduleLimits.MaximumHours}."
            : request.MinimumWeeks is < 1 or > TrainingScheduleLimits.MaximumWeeks ? $"Minimum weeks must be from 1 to {TrainingScheduleLimits.MaximumWeeks}."
            : request.MaximumWeeklyHours is < 1 or > TrainingScheduleLimits.MaximumWeeklyHours ? $"The weekly limit must be from 1 to {TrainingScheduleLimits.MaximumWeeklyHours} hours, or empty for no limit."
            : null;
        if (problem is not null) return Outcome<CollegeProgramView>.Fail(AccountFailure.Invalid, problem);
        if (request.MaximumWeeklyHours is { } weeklyLimit)
        {
            // MinimumWeeks is a floor. A schedule can go up to the listing limit to meet the required hours.
            var possibleHours = TrainingScheduleLimits.MaximumWeeks * weeklyLimit;
            if (request.RequiredHours > possibleHours)
                return Outcome<CollegeProgramView>.Fail(AccountFailure.Invalid,
                    $"A {weeklyLimit} h weekly limit allows at most {possibleHours} hours across {TrainingScheduleLimits.MaximumWeeks} weeks. Lower the required hours or raise the weekly limit.");
        }
        if (!TryOriginal(request.RowVersion, out var original)) return Outcome<CollegeProgramView>.Fail(AccountFailure.Invalid, Changed);
        var college = await db.Organizations.FirstAsync(o => o.OrganizationId == collegeId && o.Kind == "College", ct);
        db.Entry(college).Property(o => o.RowVersion).OriginalValue = original;
        var before = new { college.RequiredHours, college.MinimumWeeks, college.MaximumWeeklyHours };
        college.RequiredHours = request.RequiredHours; college.MinimumWeeks = request.MinimumWeeks; college.MaximumWeeklyHours = request.MaximumWeeklyHours; college.ProgramUpdatedAt = DateTime.UtcNow;
        db.Histories.Add(Entry(actorId, "Account", collegeId, "College program updated", null, new { before, after = new { request.RequiredHours, request.MinimumWeeks, request.MaximumWeeklyHours } }));
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<CollegeProgramView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return Outcome<CollegeProgramView>.Ok((await ProgramViewAsync(collegeId, ct))!);
    }

    // ---- preferences and unseen activity (every role) ----

    public async Task<Outcome<JsonElement>> GetPreferencesAsync(Guid actorId, CancellationToken ct = default)
    {
        var account = await ActorAsync(actorId, ct);
        return account is null ? Outcome<JsonElement>.Fail(AccountFailure.Forbidden, NotAllowed) : Outcome<JsonElement>.Ok(JsonDocument.Parse(account.PreferencesJson).RootElement.Clone());
    }

    /// <summary>Merges the given settings into the person's own preferences. They are consent inputs: they never prove that anything was delivered.</summary>
    public async Task<Outcome<JsonElement>> SavePreferencesAsync(Guid actorId, JsonElement values, CancellationToken ct = default)
    {
        if (values.ValueKind != JsonValueKind.Object) return Outcome<JsonElement>.Fail(AccountFailure.Invalid, "Send preferences as an object.");
        var account = await db.UserAccounts.FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);
        if (account is null) return Outcome<JsonElement>.Fail(AccountFailure.Forbidden, NotAllowed);
        var merged = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(account.PreferencesJson) ?? [];
        foreach (var property in values.EnumerateObject())
        {
            if (property.Name.Length is 0 or > 60) return Outcome<JsonElement>.Fail(AccountFailure.Invalid, "A preference name needs 1 to 60 characters.");
            merged[property.Name] = property.Value.Clone();
        }
        var json = JsonSerializer.Serialize(merged);
        if (merged.Count > 100 || json.Length > 8000) return Outcome<JsonElement>.Fail(AccountFailure.Invalid, "Preferences are too large.");
        account.PreferencesJson = json;
        db.Entry(account).Property(u => u.PreferencesJson).IsModified = true;
        await db.SaveChangesAsync(ct);
        return Outcome<JsonElement>.Ok(JsonDocument.Parse(json).RootElement.Clone());
    }

    public async Task<Outcome<Dictionary<string, string>>> GetSeenAsync(Guid actorId, CancellationToken ct = default)
    {
        var account = await ActorAsync(actorId, ct);
        return account is null ? Outcome<Dictionary<string, string>>.Fail(AccountFailure.Forbidden, NotAllowed)
            : Outcome<Dictionary<string, string>>.Ok(JsonSerializer.Deserialize<Dictionary<string, string>>(account.SeenJson) ?? []);
    }

    /// <summary>Records that this person has opened a sidebar section at a given version of its activity, which clears its small dot for them only.</summary>
    public async Task<Outcome<Dictionary<string, string>>> MarkSeenAsync(Guid actorId, SeenBody body, CancellationToken ct = default)
    {
        var section = AccountService.Clean(body.Section); var version = AccountService.Clean(body.Version);
        if (section.Length is 0 or > 80 || version.Length is 0 or > 100) return Outcome<Dictionary<string, string>>.Fail(AccountFailure.Invalid, "A section and a version are required.");
        var account = await db.UserAccounts.FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);
        if (account is null) return Outcome<Dictionary<string, string>>.Fail(AccountFailure.Forbidden, NotAllowed);
        var seen = JsonSerializer.Deserialize<Dictionary<string, string>>(account.SeenJson) ?? [];
        if (!seen.ContainsKey(section) && seen.Count >= 100) return Outcome<Dictionary<string, string>>.Fail(AccountFailure.Invalid, "Too many sections.");
        seen[section] = version;
        account.SeenJson = JsonSerializer.Serialize(seen);
        db.Entry(account).Property(u => u.SeenJson).IsModified = true;
        await db.SaveChangesAsync(ct);
        return Outcome<Dictionary<string, string>>.Ok(seen);
    }

    // ---- helpers ----

    private async Task<StudentProfileView> StudentViewAsync(Guid userId, CancellationToken ct)
    {
        var row = await (from s in db.Students.AsNoTracking() join u in db.UserAccounts on s.UserId equals u.UserId where s.UserId == userId
                         select new { s, u.FullName, u.Email, u.Phone }).FirstAsync(ct);
        CvView? cv = null;
        if (row.s.CvFileId is { } fileId)
        {
            var f = await db.FileAssets.AsNoTracking().FirstAsync(x => x.FileId == fileId, ct);
            cv = new CvView(f.FileId, f.FileName, f.ByteSize, f.CreatedAt, f.StorageProvider == InternshipMatcher.Provider);
        }
        return new StudentProfileView(row.s.StudentId, row.FullName, row.Email, row.Phone, row.s.StudentNumber, row.s.Faculty, row.s.Department, row.s.StudyYear, row.s.Gpa,
            row.s.DisplayName, row.s.ProfilePhone, row.s.Bio, JsonSerializer.Deserialize<List<string>>(row.s.SkillsJson) ?? [], cv, row.s.ProfileUpdatedAt, Convert.ToBase64String(row.s.RowVersion));
    }

    private async Task<Outcome<StudentProfileView>> SaveStudentAsync(Guid userId, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return Outcome<StudentProfileView>.Fail(AccountFailure.Conflict, Changed); }
        db.ChangeTracker.Clear();
        return Outcome<StudentProfileView>.Ok(await StudentViewAsync(userId, ct));
    }

    private async Task<CompanyProfileView> CompanyViewAsync(Guid id, CancellationToken ct)
    {
        var o = await db.Organizations.AsNoTracking().FirstAsync(x => x.OrganizationId == id, ct);
        return new CompanyProfileView(o.OrganizationId, o.Name, o.ReferenceCode, o.City, o.Address, o.Phone, o.Website, o.Industry, o.About, Convert.ToBase64String(o.RowVersion));
    }

    private async Task<CollegeProgramView?> ProgramViewAsync(Guid id, CancellationToken ct)
    {
        var o = await db.Organizations.AsNoTracking().FirstOrDefaultAsync(x => x.OrganizationId == id && x.Kind == "College", ct);
        return o is null ? null : new CollegeProgramView(o.OrganizationId, o.Name, o.RequiredHours!.Value, o.MinimumWeeks!.Value, o.MaximumWeeklyHours, o.ProgramUpdatedAt, Convert.ToBase64String(o.RowVersion));
    }

    private static bool TryOriginal(string? token, out byte[] value)
    {
        value = [];
        if (string.IsNullOrWhiteSpace(token)) return false;
        try { value = Convert.FromBase64String(token); return value.Length == 8; } catch (FormatException) { return false; }
    }

    private Task<UserAccount?> ActorAsync(Guid actorId, CancellationToken ct) =>
        db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == actorId && u.Status == "Active", ct);

    private static History Entry(Guid actorId, string type, Guid entityId, string action, string? reason, object? details = null) => new()
    {
        ActorId = actorId, EntityType = type, EntityId = entityId, Action = action, Reason = reason, DetailsJson = JsonSerializer.Serialize(details ?? new { })
    };
}
