namespace Bridgeway.Web.Services.Training;

// The score ranks follow-up work, not the student's ability or probability of failure.
public sealed record WarningSignals(int Absences, int OverdueTasks, int LateWeeks, int Revisions,
    int VerifiedHours, int ExpectedHours, int PendingReviews)
{
    public int Score => 10 * (Math.Min(Absences, 3) + Math.Min(OverdueTasks, 3)
        + Math.Min(LateWeeks, 3) + Math.Min(Revisions, 1));
    public string Level => Score >= 50 ? "High priority" : Score >= 20 ? "Needs attention" : "Monitor";
    public IEnumerable<string> Actions(bool isSupervisor = false)
    {
        if (Absences > 0) yield return "Check the attendance record with the student and ask about barriers to attending.";
        if (OverdueTasks > 0) yield return "Agree on the next task deadline with the student and company mentor.";
        if (LateWeeks > 0) yield return "Ask the host company to confirm the schedule and submit missing weekly reports.";
        if (Revisions > 0) yield return "Ask the company to address the supervisor's revision request.";
        if (PendingReviews > 0) yield return isSupervisor
            ? "Review the pending weekly reports and verify hours or request revisions."
            : "Follow up with the academic supervisor about pending reviews.";
        if (Score == 0 && PendingReviews == 0) yield return "No current flags. Check progress at the next scheduled review.";
    }
}
