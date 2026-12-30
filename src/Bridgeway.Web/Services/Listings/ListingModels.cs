namespace Bridgeway.Web.Services.Listings;

// Keep listing schedules and college training requirements on the same limits.
internal static class TrainingScheduleLimits
{
    public const int MaximumWeeks = 52;
    public const int MaximumWeeklyHours = 168;
    public const int MaximumHours = MaximumWeeks * MaximumWeeklyHours;
}

/// <summary>One week of the agreed schedule. Weeks are numbered 1, 2, 3 … with no gaps.</summary>
public sealed record ScheduleWeek(int WeekNumber, string Title, int AllocatedHours);

/// <summary>
/// The content of an internship opportunity, as the company writes it. CollegeIds are the colleges it is offered to,
/// chosen from the company's active partner colleges; at least one is required.
/// </summary>
public sealed record ListingContent(
    string Title, string Category, string? CategoryLabel, string City, string WorkplaceMode, string Description,
    int Capacity, DateOnly ApplicationDeadline,
    IReadOnlyList<string> Skills, IReadOnlyList<string> Prerequisites, IReadOnlyList<string> Questions,
    IReadOnlyList<ScheduleWeek> Schedule, IReadOnlyList<Guid> CollegeIds);

/// <summary>A college a listing is offered to. PartnershipActive is false while that partnership is paused: the listing is hidden there until it resumes.</summary>
public sealed record ListingCollegeView(Guid CollegeId, string Name, bool PartnershipActive);

/// <summary>An edit. Send the version from the last read. Changing content sends the listing back to review.</summary>
public sealed record UpdateListingRequest(string RowVersion, ListingContent Content);

public sealed record ModerationBody(string Decision, string? Reason);
public sealed record AvailabilityBody(bool Paused);

public sealed record ListingView(
    Guid ListingId, Guid CompanyId, string CompanyName, string Title, string Category, string? CategoryLabel, string City,
    string WorkplaceMode, string Description, int Capacity, DateOnly ApplicationDeadline,
    IReadOnlyList<string> Skills, IReadOnlyList<string> Prerequisites, IReadOnlyList<string> Questions, IReadOnlyList<ScheduleWeek> Schedule,
    int TotalHours, string Status, string? DecisionReason, DateTime? DecidedAt, int ContentRevision,
    DateTime CreatedAt, DateTime UpdatedAt, string RowVersion,
    bool? PausedForCollege,
    IReadOnlyList<ListingCollegeView>? Colleges, int? MatchPercent = null, bool MatchLocked = false, IReadOnlyList<string>? MissingSkills = null);
