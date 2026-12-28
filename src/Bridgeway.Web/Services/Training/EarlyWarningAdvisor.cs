using System.Net.Http.Headers;
using System.Text.Json;

namespace Bridgeway.Web.Services.Training;

public sealed class EarlyWarningAdvisor(HttpClient http, IConfiguration config, ILogger<EarlyWarningAdvisor> logger)
{
    private string? Key => config["Groq:ApiKey"] ?? config["GROQ_API_KEY"] ?? SharedKey;
    // The Vllm section can hold another provider's key, so reuse it only when it is set up for Groq.
    private string? SharedKey => Uri.TryCreate(config["Vllm:BaseUrl"], UriKind.Absolute, out var url)
        && url is { Scheme: "https", Host: "api.groq.com" } ? config["Vllm:ApiKey"] : null;
    public bool Configured => !string.IsNullOrWhiteSpace(Key);

    public async Task<string?> SuggestAsync(WarningSignals data, CancellationToken ct, bool isSupervisor = false)
    {
        if (!Configured) return null;
        // Only aggregated counts leave Bridgeway. No names, IDs, grades, notes or uploaded text.
        var metrics = new {
            absencesLast28Days = data.Absences, overdueOpenTasks = data.OverdueTasks,
            elapsedWeeksWithoutCompanyReport = data.LateWeeks, companyRevisions = data.Revisions,
            supervisorReviewsPending = data.PendingReviews, verifiedHours = data.VerifiedHours,
            scheduledHoursThroughElapsedWeeks = data.ExpectedHours
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        request.Content = JsonContent.Create(new {
            model = config["Groq:Model"] ?? "qwen/qwen3.8-27b",
            temperature = 0.2, max_completion_tokens = 240,
            messages = new[] {
                new { role = "system", content = $"""
                    Help the {(isSupervisor ? "assigned academic supervisor" : "college internship administrator")} plan a supportive check-in. Use only the supplied counts.
                    In plain English, give one short observation and two actions the reader can take, under 100 words.
                    Follow this checklist: {string.Join(" ", data.Actions(isSupervisor))}
                    Only the host company submits and revises weekly reports. Ask the host directly about missing reports.
                    Only academic supervisors review reports and verify hours. Students submit task evidence, never weekly reports.
                    Do not invent deadlines or assign reporting work to a student.
                    Missing company reports or supervisor reviews are not student fault. Zero records do not prove attendance.
                    Do not infer causes, predict failure, score anyone or recommend penalties. If no issues exist, suggest routine monitoring.
                    """ },
                new { role = "user", content = JsonSerializer.Serialize(metrics) }
            }
        });
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Early warning advice unavailable (HTTP {Status})", (int)response.StatusCode);
                return null;
            }
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var answer = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
            return string.IsNullOrWhiteSpace(answer) ? null : answer;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or OperationCanceledException
            or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or IOException)
        {
            logger.LogWarning("Early warning advice unavailable ({Failure})", ex.GetType().Name);
            return null;
        }
    }
}
