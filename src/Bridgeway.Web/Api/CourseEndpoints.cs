using System.Text.Json;
using Bridgeway.Web.Data;
using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Api;

internal static class CourseEndpoints
{
    internal record Topic(string Title, string Description, string? Content = null, string? VideoUrl = null);

    private static bool YouTube(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == "https" && url.IsDefaultPort
        && url.UserInfo.Length == 0 && url.Host is "www.youtube.com" or "youtube.com" or "youtu.be" or "m.youtube.com"
        && System.Text.RegularExpressions.Regex.IsMatch(url.AbsoluteUri,
            @"^https://(?:(?:www\.|m\.)?youtube\.com/(?:watch\?v=|shorts/|live/)|youtu\.be/)[A-Za-z0-9_-]{11}(?:[?&#].*)?$");

    private static Topic[] Lessons(Course course)
    {
        var topics = JsonSerializer.Deserialize<Topic[]>(course.LessonsJson) ?? [];
        return topics.Select(topic => string.IsNullOrWhiteSpace(topic.Content)
            ? CourseLessons.Complete(course.Slug, topic) : topic).ToArray();
    }
    internal record Edit(string Title, string Category, string Description, decimal? Price,
        string Status, Topic[] Topics, int Revision);

    internal static void MapCourseApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/courses").RequireAuthorization(PortalPolicies.SignedIn)
            .AddEndpointFilter<AntiforgeryFilter>();
        api.MapGet("/", async (BridgewayDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var admin = http.User.IsInRole("PlatformAdmin");
            var owned = new HashSet<Guid>();
            if (!admin && http.User.IsInRole("Student") && ApiResults.Actor(http) is Guid actor)
                owned = (await (from e in db.Enrollments join s in db.Students on e.StudentId equals s.StudentId
                                where s.UserId == actor && e.Status == "Active" select e.CourseId).ToListAsync(ct)).ToHashSet();
            var courses = await db.Courses.AsNoTracking()
                .Where(c => c.Kind == "Course" && (c.Status == "Published" || (admin && c.Status == "Draft") || (!admin && owned.Contains(c.CourseId))))
                .OrderBy(c => c.CreatedAt).ThenBy(c => c.Slug).ToListAsync(ct);
            return Results.Ok(courses.Select(c => new {
                id = c.CourseId, c.Slug, c.Title, c.Category, c.Description, c.Status,
                price = c.Currency == "XXX" ? (decimal?)null : c.Price,
                revision = c.ContentRevision, topics = Lessons(c).Select(t => admin || owned.Contains(c.CourseId) || (c.Currency == "JOD" && c.Price == 0)
                    ? t : new Topic(t.Title, t.Description))
            }));
        });
        api.MapPost("/", (Edit body, BridgewayDbContext db, CancellationToken ct) =>
            Save(null, body, db, ct)).RequireAuthorization(PortalPolicies.Platform);
        api.MapPut("/{id:guid}", (Guid id, Edit body, BridgewayDbContext db, CancellationToken ct) =>
            Save(id, body, db, ct)).RequireAuthorization(PortalPolicies.Platform);
        api.MapDelete("/{id:guid}", (Guid id, int revision, BridgewayDbContext db, CancellationToken ct) =>
            Save(id, null, db, ct, revision)).RequireAuthorization(PortalPolicies.Platform);
    }

    private static async Task<IResult> Save(Guid? id, Edit? body, BridgewayDbContext db, CancellationToken ct, int revision = 0)
    {
        static IResult Conflict() => Results.Conflict(new { message = "This course changed. Reload the catalog before editing it again." });
        static bool Invalid(string? value, int max) => string.IsNullOrWhiteSpace(value) || value.Length > max;
        Course course;
        if (id.HasValue)
        {
            var current = await db.Courses.SingleOrDefaultAsync(c => c.CourseId == id && c.Kind == "Course" && c.Status != "Retired", ct);
            if (current is null || current.ContentRevision != (body?.Revision ?? revision)) return Conflict();
            course = current;
            course.ContentRevision++;
        }
        else
        {
            course = new Course { Slug = Guid.NewGuid().ToString("N") };
            db.Courses.Add(course);
        }

        if (body is null) course.Status = "Retired"; // Preserve references from past orders.
        else
        {
            if (Invalid(body.Title, 160) || Invalid(body.Category, 100) || Invalid(body.Description, 4000)
                || body.Status is not ("Draft" or "Published"))
                return Results.BadRequest(new { message = "Enter a title, category, description and valid publication status." });
            if (body.Price is decimal price && (price < 0 || price >= 1_000_000_000_000_000m || decimal.Round(price, 3) != price))
                return Results.BadRequest(new { message = "Enter a non-negative JOD price with up to three decimal places." });
            if (body.Topics is not { Length: >= 1 and <= 100 } || body.Topics.Any(t =>
                t is null || Invalid(t.Title, 160) || t.Description is null || t.Description.Length > 2000
                || Invalid(t.Content, 20000) || (!string.IsNullOrWhiteSpace(t.VideoUrl) && (t.VideoUrl.Length > 500 || !YouTube(t.VideoUrl.Trim()))))
                || !body.Topics.Any(t => !string.IsNullOrWhiteSpace(t.VideoUrl)))
                return Results.BadRequest(new { message = "Add 1–100 lessons with a title and written content for each, and at least one valid YouTube video link per course." });
            course.Title = body.Title.Trim();
            course.Category = body.Category.Trim();
            course.Description = body.Description.Trim();
            course.Price = body.Price ?? 0;
            course.Currency = body.Price.HasValue ? "JOD" : "XXX"; // Unpriced outline, distinct from free.
            course.Status = body.Status;
            course.LessonsJson = JsonSerializer.Serialize(body.Topics.Select(t => new Topic(t.Title.Trim(), t.Description.Trim(), t.Content!.Trim(), t.VideoUrl?.Trim())));
        }
        course.UpdatedAt = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        return Results.Ok(new { id = course.CourseId });
    }
}
