using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace Bridgeway.Web.Api;

internal static class ChatEndpoints
{
    internal static void MapChatApi(this WebApplication app) =>
        app.MapPost("/api/chat", ReplyAsync).AllowAnonymous().RequireRateLimiting(RequestLimits.Chat).WithRequestTimeout(RequestLimits.Chat);

    [RequestSizeLimit(32 * 1024)]
    private static async Task<IResult> ReplyAsync(
        ChatMessage?[]? messages, HttpContext context, IAntiforgery antiforgery,
        IHttpClientFactory clients, IConfiguration configuration, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(context))
            return Results.BadRequest(new { message = "Refresh the page and try again." });

        if (messages is not { Length: 1 or 3 or 5 or 7 } ||
            messages.Where((message, index) => message?.Role != (index % 2 == 0 ? "user" : "assistant") ||
                string.IsNullOrWhiteSpace(message.Content) || message.Content.Length > 1500).Any())
            return Results.BadRequest(new { message = "Enter a question of up to 1,500 characters." });

        // Local only: chat goes to the llama.cpp server on this machine (LocalLlm section), with no API key.
        // Groq is switched off for testing. To bring it back, restore the commented lines below and remove the local-only check.
        // var useLocal = configuration.GetValue<bool>("LocalLlm:Enabled");
        // var settings = configuration.GetSection(useLocal ? "LocalLlm" : "Vllm");
        // var apiKey = settings["ApiKey"];
        // ... : baseUrl.Scheme != Uri.UriSchemeHttps || baseUrl.Host != "api.groq.com" || string.IsNullOrEmpty(apiKey)
        var settings = configuration.GetSection("LocalLlm");
        string? apiKey = null;
        if (!settings.GetValue<bool>("Enabled") ||
            !Uri.TryCreate(settings["BaseUrl"], UriKind.Absolute, out var baseUrl) ||
            !baseUrl.IsLoopback || (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps) ||
            settings["Model"] is not { Length: > 0 } model)
            return Unavailable();

        var audience = context.User switch
        {
            var user when user.IsInRole("Student") => "Student: browse internships, apply, respond to interviews, and submit training tasks.",
            var user when user.IsInRole("CompanyAdmin") => "Company: publish internships for platform approval, review applicants, and submit weekly reports and final evaluations.",
            var user when user.IsInRole("Supervisor") => "Supervisor: support assigned students, verify company reports or request revisions, and submit the academic assessment.",
            var user when user.IsInRole("CollegeAdmin") => "Coordinator: manage student and supervisor accounts, assign supervisors, and confirm training completion.",
            var user when user.IsInRole("PlatformAdmin") => "Platform admin: manage company and college accounts, moderate listings, and handle routed support tickets.",
            _ => "Visitor: explain Bridgeway internships and direct users to sign in with an administrator-provided account."
        };
        var signedIn = context.User.Identity?.IsAuthenticated == true;
        var instructions = string.Join("\n",
            "You are Bridgeway Help, the assistant inside the Bridgeway web app.",
            "",
            "FACTS (the only things you know about Bridgeway):",
            "- Bridgeway is an internship and work-based training platform connecting students, their college, academic supervisors and host companies.",
            "- There is no public sign-up. Administrators create all accounts: Platform Admin creates company administrator and coordinator accounts; each coordinator creates its student and supervisor accounts.",
            "- Companies publish internship listings; Platform Admin approves a listing before students can see it.",
            "- Students browse approved internships and apply, answering any questions the company added. Applying creates a pending application; it is not acceptance.",
            "- The host company reviews applications and sends offers or rejects applicants. It may request an interview, which the student confirms or asks to move. Only the student can accept or decline an offer. Accepting closes their other offers and pending applications. Declining affects only that offer.",
            "- Supervisors and colleges do not approve applications.",
            "- After acceptance, training runs in weeks. The company plans each week's tasks, the student submits task work, the company reviews it and submits a weekly report, and the assigned academic supervisor verifies the report's hours or requests a revision.",
            "- Attendance uses QR codes that expire after two minutes. Attendance never adds or removes training hours.",
            "- At the end, the company submits an evaluation, the supervisor adds a separate academic assessment, and the coordinator confirms completion and issues the certificate.",
            "- Help with an account or a problem goes through the Support section in the app's sidebar. Students' tickets go to their supervisor, supervisors' to their coordinator, companies' and coordinators' to Platform Admin.",
            "",
            "RULES:",
            "- Answer only from FACTS. If FACTS do not cover the question, say you don't know that and suggest " +
                (signedIn ? "opening Support in the sidebar." : "asking the administrator who gave them their account."),
            "- Never invent email addresses, phone numbers, links, names, prices, dates, deadlines or features. Bridgeway Help knows no contact details.",
            "- You cannot see records or take actions. Never ask for passwords or personal details.",
            "- Reply in the user's language, in 1–3 short sentences of plain text: no markdown, asterisks or headings.",
            "",
            "USER ROLE: " + audience);

        var endpoint = baseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/');
        if (!endpoint.EndsWith("/chat/completions", StringComparison.Ordinal))
            endpoint += "/chat/completions";

        var payload = new Dictionary<string, object>
        {
            ["model"] = model,
            ["max_completion_tokens"] = 220,
            ["temperature"] = 0.2,
            ["messages"] = new[] { new ChatMessage("system", instructions) }.Concat(messages)
        };
        if (!settings.GetValue<bool>("EnableThinking") && model.Contains("qwen3", StringComparison.OrdinalIgnoreCase))
            payload["reasoning_effort"] = "none";

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(payload) };
        if (!string.IsNullOrEmpty(apiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        try
        {
            using var client = clients.CreateClient("BridgewayChat");
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return Unavailable();

            var result = await response.Content.ReadFromJsonAsync<ChatCompletion>(cancellationToken);
            if (result?.Usage?.TotalTokens is long tokens && tokens >= 0)
                context.Items[ActivityRecorder.TokenCount] = tokens;
            var reply = result?.Choices?.FirstOrDefault()?.Message?.Content?.Trim();
            return string.IsNullOrEmpty(reply) ? Unavailable() : Results.Ok(new { reply });
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return Unavailable();
        }
    }

    private static IResult Unavailable() =>
        Results.Json(new { message = "Chat is unavailable right now. Try again shortly." }, statusCode: 503);

    private sealed record ChatMessage(string Role, string Content);
    private sealed record ChatChoice(ChatMessage? Message);
    private sealed record ChatCompletion(ChatChoice?[]? Choices, ChatUsage? Usage);
    private sealed record ChatUsage([property: System.Text.Json.Serialization.JsonPropertyName("total_tokens")] long? TotalTokens);
}
