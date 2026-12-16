namespace Bridgeway.Web.Services.Training;

/// <summary>The company's rating of the student on eight criteria, each from 1 to 5.</summary>
public sealed record EvaluationScores(int Performance, int Responsibility, int Accuracy, int Attendance, int Teamwork, int Adaptability, int Learning, int Curriculum);

/// <summary>Signature is a PNG data URL drawn or typed by the person submitting; it is required for each of the three completion steps.</summary>
public sealed record CompanyEvaluationRequest(EvaluationScores Scores, string? Comments, string? Signature = null);

/// <summary>The supervisor's separate academic assessment: three outcomes, each "Meets requirements" or "Needs follow-up", with notes.</summary>
public sealed record AcademicAssessmentRequest(string Learning, string Engagement, string Evidence, string Notes, string? Signature = null);

public sealed record ConfirmCompletionRequest(bool Confirmed, string? Signature = null);

/// <summary>Signs the latest company evaluation or academic assessment that was submitted before signatures were required. Kind is "Company" or "Academic".</summary>
public sealed record SignEvaluationRequest(string Kind, string? Signature);

/// <summary>Who signed a version and when. The image itself is only shown on the certificate.</summary>
public sealed record SignatureStatus(string Name, string Title, DateTime SignedAt);

public sealed record CompanyEvaluationView(Guid EvaluationId, int VersionNumber, EvaluationScores Scores, string? Comments, DateTime SubmittedAt, SignatureStatus? Signature = null);
public sealed record AcademicAssessmentView(Guid EvaluationId, int VersionNumber, Guid CompanyEvaluationId, string Learning, string Engagement, string Evidence, string Notes, DateTime SubmittedAt, SignatureStatus? Signature = null);

/// <summary>What the college administrator reviews before confirming completion. Each line is a fact the server checks again at confirmation.</summary>
public sealed record CompletionChecklist(
    bool AllWeeksVerified, bool RequiredHoursMet, bool AllTasksCompleted, bool CompanyEvaluationSubmitted, bool AcademicAssessmentSubmitted,
    bool AssessmentMatchesEvaluation, bool AllOutcomesMet, bool CanConfirm, bool CompanyEvaluationSigned = false, bool AcademicAssessmentSigned = false);

/// <summary>One signature as printed on the certificate. Role is "Company", "Supervisor" or "College".</summary>
public sealed record CertificateSignature(string Role, string Name, string Title, DateTime SignedAt, string Image);

/// <summary>Signatures is empty for certificates issued before signatures were added; they are shown without a signature row.</summary>
public sealed record CertificateView(
    string SerialNumber, string StudentName, string StudentNumber, string CollegeName, string CompanyName, string RoleTitle,
    DateOnly StartDate, DateOnly EndDate, int VerifiedHours, DateTime IssuedAt, Guid EvaluationId, Guid AssessmentId,
    IReadOnlyList<CertificateSignature> Signatures);

/// <summary>Sends the review back one step. Reason says what to change or clarify; it is required.</summary>
public sealed record ReturnCompletionRequest(string Reason);

/// <summary>A review sent back one step. From is "Supervisor" or "College"; To is "Company" or "Supervisor". ResolvedAt is set once the receiver acts.</summary>
public sealed record CompletionReturnView(Guid ReturnId, string From, string To, string Reason, string ReturnedByName, DateTime ReturnedAt, DateTime? ResolvedAt);

/// <summary>
/// SignaturePending tells the viewer which of their own signatures is still missing ("Company" or "Academic").
/// Stage says who holds the review now: "Training" (weeks or tasks still open), "Company", "Supervisor", "College" or "Completed".
/// Returns lists the reviews sent back that the viewer may see: the company sees only those sent to it.
/// </summary>
public sealed record CompletionView(
    Guid PlacementId, string Status, int VerifiedHours, int RequiredHours, CompletionChecklist Checklist,
    CompanyEvaluationView? CompanyEvaluation, AcademicAssessmentView? AcademicAssessment, CertificateView? Certificate,
    string? SignaturePending = null, string Stage = "Training", IReadOnlyList<CompletionReturnView>? Returns = null);
