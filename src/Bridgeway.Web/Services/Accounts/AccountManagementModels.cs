namespace Bridgeway.Web.Services.Accounts;

/// <summary>
/// The state of a person's Clerk invitation: Pending, Expired, Revoked or Accepted. Null when the account was not
/// set up by invitation (for example older accounts, or the legacy sign-in profile).
/// </summary>
public sealed record InvitationSummary(string State, DateTime? SentAt);

/// <summary>The first administrator of an organization.</summary>
public sealed record AdminSummary(Guid UserId, string FullName, string Email, string? Phone, string? JobTitle, string Status, string RowVersion,
    InvitationSummary? Invitation = null);

public sealed record OrganizationSummary(
    Guid Id, string Kind, string Name, string ReferenceCode, string? City, string? Address, string? Phone, string? Website,
    string Status, string RowVersion, AdminSummary? Admin, DateTime CreatedAt);

public sealed record StudentSummary(
    Guid StudentId, Guid UserId, string FullName, string StudentNumber, string Email, string? Phone, string Faculty,
    string Department, string StudyYear, decimal Gpa, string Status, Guid? SupervisorId, string? SupervisorName, string RowVersion,
    InvitationSummary? Invitation = null);

public sealed record SupervisorSummary(
    Guid SupervisorId, Guid UserId, string FullName, string StaffNumber, string Email, string? Phone, string AcademicTitle,
    string Faculty, string Department, string? Office, string? OfficeHours, string Status, int StudentCount, string RowVersion,
    InvitationSummary? Invitation = null);

public sealed record PartnershipSummary(
    Guid PartnershipId, Guid CollegeId, string CollegeName, Guid CompanyId, string CompanyName, string Status, DateTime UpdatedAt, string RowVersion);

/// <summary>Editable organization details. The training program is edited elsewhere.</summary>
public sealed record UpdateOrganizationRequest(string RowVersion, string Name, string City, string Address, string Phone, string? Website);

/// <summary>
/// Edits an account. Send the fields that belong to the person's role: a student needs the student fields,
/// a supervisor the supervisor fields, an administrator a job title. Status is changed separately.
/// </summary>
public sealed record UpdateAccountRequest(
    string RowVersion, string FullName, string Email, string Phone,
    string? JobTitle, string? StudentNumber, string? Faculty, string? Department, string? StudyYear, decimal? Gpa,
    string? AcademicTitle, string? Office, string? OfficeHours);

public sealed record ImportStudentRow(
    string FullName, string StudentNumber, string Email, string Phone, string Faculty, string Department,
    string StudyYear, decimal Gpa, string? Supervisor);

/// <summary>
/// With Clerk every student receives an invitation email, and TemporaryPassword is ignored. The legacy profile starts
/// every student on the same temporary password, replaced at first sign-in.
/// </summary>
public sealed record ImportStudentsRequest(string? TemporaryPassword, IReadOnlyList<ImportStudentRow> Rows);

/// <summary>Row numbers match the file: the header is row 1, so the first student is row 2.</summary>
public sealed record ImportRowProblem(int Row, string Message);

public sealed record ImportResult(int Created, IReadOnlyList<ImportRowProblem> Problems);
