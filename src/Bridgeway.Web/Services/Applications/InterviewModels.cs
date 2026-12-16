namespace Bridgeway.Web.Services.Applications;

/// <summary>When and how the interview happens. An online interview needs its own https link; phone and on-site interviews need a location.</summary>
public sealed record InterviewDetails(DateTime StartsAt, int DurationMinutes, string Mode, string? Location, string? MeetingUrl, string? Preparation);

/// <summary>Changed details always send the interview back to the student for a fresh response.</summary>
public sealed record ReviseInterviewRequest(string RowVersion, InterviewDetails Details);

public sealed record InterviewVersionBody(string RowVersion);

/// <summary>The student's answer: confirm the time, or ask for another one and say when.</summary>
public sealed record InterviewResponseBody(string RowVersion, string Response, DateTime? AlternativeStartsAt, string? Note);

public sealed record InterviewView(
    Guid MeetingId, Guid ApplicationId, string ListingTitle, string CompanyName, string StudentName, string ApplicationStatus,
    string Status, int RevisionNumber, DateTime StartsAt, int DurationMinutes, string Mode, string? Location, string? MeetingUrl,
    string? Preparation, DateTime? AlternativeStartsAt, bool CanChange, DateTime UpdatedAt, string RowVersion);
