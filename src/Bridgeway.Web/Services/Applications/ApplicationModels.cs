using Bridgeway.Web.Services.Listings;

namespace Bridgeway.Web.Services.Applications;

/// <summary>A student's application. The student answers every question the company asked.</summary>
public sealed record ApplyRequest(Guid ListingId, IReadOnlyList<string> Answers);

/// <summary>The company's decision on a pending application. A rejection may give a reason.</summary>
public sealed record DecideRequest(string Decision, string? Reason);

public sealed record OfferResponse(string Decision);

public sealed record AnswerView(string Question, string Answer);

/// <summary>An application with everything that was agreed at submission. Later edits to the listing or the college's program never change it.</summary>
public sealed record ApplicationView(
    Guid ApplicationId, Guid ListingId, string ListingTitle, Guid CompanyId, string CompanyName,
    Guid StudentId, string StudentName, Guid CollegeId, string CollegeName, string Status,
    DateTime SubmittedAt, DateTime? CompanyAcceptedAt, DateTime? ClosedAt, string? ClosedReason,
    int RequiredHours, int MinimumWeeks, int? MaximumWeeklyHours,
    IReadOnlyList<ScheduleWeek> Schedule, int TotalHours,
    IReadOnlyList<AnswerView> Answers, IReadOnlyList<string> Skills, string? ProfileBio, string RowVersion);
