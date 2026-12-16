using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Bridgeway.Web.Identity;

/// <summary>Server-side Clerk user operations. Bridgeway supplies the relationship to its local account.</summary>
public sealed class ClerkAccounts(HttpClient http, ILogger<ClerkAccounts> logger)
{
    public const int MinimumPasswordLength = 15;

    public static void ConfigureClient(HttpClient client, string? secret)
    {
        client.BaseAddress = new Uri("https://api.clerk.com/v1/");
        client.Timeout = TimeSpan.FromSeconds(20);
        if (!string.IsNullOrWhiteSpace(secret))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
    }

    public async Task<string> CreateAsync(Guid accountId, string email, string password, CancellationToken ct)
    {
        var user = await SendAsync(HttpMethod.Post, "users", new
        {
            email_address = new[] { email },
            external_id = accountId.ToString("D"),
            password,
            delete_self_enabled = false
        }, ct);
        return user.GetProperty("id").GetString()!;
    }

    /// <summary>How long an invitation link stays usable. Sent to Clerk explicitly so the admin view can show expiry.</summary>
    public const int InvitationDays = 30;

    /// <summary>
    /// Asks Clerk to email an invitation. The person sets their own password from the link, so Bridgeway never
    /// creates or sees one. The metadata is copied to the Clerk user on acceptance and is used to link the account.
    /// </summary>
    public async Task<string> InviteAsync(Guid accountId, string role, string email, string redirectUrl, CancellationToken ct)
    {
        var invitation = await SendAsync(HttpMethod.Post, "invitations", InvitationBody(accountId, role, email, redirectUrl), ct);
        return invitation.GetProperty("id").GetString()!;
    }

    /// <summary>
    /// Creates invitations in bulk requests. <paramref name="created"/> receives each person's index and invitation id as
    /// soon as Clerk returns it, so a later failure can still revoke the invitations that were made.
    /// </summary>
    public async Task InviteManyAsync(IReadOnlyList<(Guid AccountId, string Role, string Email)> people, string redirectUrl,
        Action<int, string> created, CancellationToken ct)
    {
        var index = 0;
        // Clerk documents no item limit for bulk invitations, so stay small; the bulk route allows 25 requests an hour.
        foreach (var chunk in people.Chunk(50))
        {
            var response = await SendAsync(HttpMethod.Post, "invitations/bulk",
                chunk.Select(p => InvitationBody(p.AccountId, p.Role, p.Email, redirectUrl)).ToArray(), ct);
            var byEmail = response.EnumerateArray().ToDictionary(
                i => i.GetProperty("email_address").GetString()!.ToLowerInvariant(), i => i.GetProperty("id").GetString()!);
            var expected = chunk.Select(p => p.Email.ToLowerInvariant()).ToHashSet();
            foreach (var (email, id) in byEmail)
                if (!expected.Contains(email)) created(-1, id); // never expected; reported so it can be revoked
            var missing = false;
            foreach (var person in chunk)
            {
                if (byEmail.TryGetValue(person.Email.ToLowerInvariant(), out var id)) created(index, id);
                else missing = true;
                index++;
            }
            if (missing) throw new ClerkAccountException(HttpStatusCode.BadGateway, "unknown");
        }
    }

    /// <summary>Stops an invitation link from working. An invitation that is already revoked or accepted is left as it is.</summary>
    public async Task RevokeInvitationAsync(string invitationId, CancellationToken ct)
    {
        try { await SendAsync(HttpMethod.Post, "invitations/" + Uri.EscapeDataString(invitationId) + "/revoke", null, ct); }
        catch (ClerkAccountException ex) when (ex.Status is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity) { }
    }

    /// <summary>Best effort clean-up for invitations whose SQL transaction rolled back.</summary>
    public async Task UndoInvitationsAsync(IEnumerable<string> invitationIds)
    {
        foreach (var id in invitationIds)
        {
            try { await RevokeInvitationAsync(id, CancellationToken.None); }
            catch (ClerkAccountException) { logger.LogError("Could not revoke Clerk invitation {InvitationId}.", id); }
        }
    }

    /// <summary>What Bridgeway needs from a Clerk user to link it to an invited account. Read server-side, never from the token.</summary>
    public sealed record InvitedUser(string UserId, string? BridgewayAccountId, string? VerifiedPrimaryEmail, string? ExternalId);

    public async Task<InvitedUser> GetInvitedUserAsync(string userId, CancellationToken ct)
    {
        var user = await SendAsync(HttpMethod.Get, UserPath(userId), null, ct);
        string? accountId = null;
        if (user.TryGetProperty("public_metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object
            && metadata.TryGetProperty("bridgewayUserId", out var id) && id.ValueKind == JsonValueKind.String)
            accountId = id.GetString();
        string? email = null;
        var primary = user.TryGetProperty("primary_email_address_id", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        foreach (var address in user.GetProperty("email_addresses").EnumerateArray())
        {
            if (address.GetProperty("id").GetString() != primary) continue;
            var verified = address.TryGetProperty("verification", out var v) && v.ValueKind == JsonValueKind.Object
                && v.TryGetProperty("status", out var s) && s.GetString() == "verified";
            if (verified) email = address.GetProperty("email_address").GetString();
        }
        var externalId = user.TryGetProperty("external_id", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        return new InvitedUser(userId, accountId, email, externalId);
    }

    /// <summary>Records the Bridgeway account id on a Clerk user created from an invitation.</summary>
    public async Task SetExternalIdAsync(string userId, Guid accountId, CancellationToken ct) =>
        _ = await SendAsync(HttpMethod.Patch, UserPath(userId), new { external_id = accountId.ToString("D") }, ct);

    private static object InvitationBody(Guid accountId, string role, string email, string redirectUrl) => new
    {
        email_address = email,
        redirect_url = redirectUrl,
        public_metadata = new { bridgewayUserId = accountId.ToString("D"), role },
        expires_in_days = InvitationDays,
        // A link left by an earlier failed attempt must not block a new one; that older link is revoked separately.
        ignore_existing = true
    };

    public async Task ReplaceEmailAsync(string userId, string email, string previousEmail, CancellationToken ct)
    {
        var path = UserPath(userId);
        var user = await SendAsync(HttpMethod.Get, path, null, ct);
        var addresses = user.GetProperty("email_addresses").EnumerateArray().ToArray();
        string? AddressId(string value) => addresses.FirstOrDefault(a =>
            string.Equals(a.GetProperty("email_address").GetString(), value, StringComparison.OrdinalIgnoreCase))
            is { ValueKind: JsonValueKind.Object } address ? address.GetProperty("id").GetString() : null;
        var previous = AddressId(previousEmail);
        var replacement = AddressId(email);
        if (replacement is null)
        {
            var added = await SendAsync(HttpMethod.Post, "email_addresses",
                new { user_id = userId, email_address = email, verified = true, primary = true }, ct);
            replacement = added.GetProperty("id").GetString();
        }
        else if (user.GetProperty("primary_email_address_id").GetString() != replacement)
        {
            await SendAsync(HttpMethod.Patch, path, new { primary_email_address_id = replacement, notify_primary_email_address_changed = false }, ct);
        }
        if (previous is not null && previous != replacement)
            await IgnoreMissingAsync(HttpMethod.Delete, "email_addresses/" + Uri.EscapeDataString(previous), ct);
    }

    public async Task SetSuspensionAsync(string userId, bool suspend, CancellationToken ct)
    {
        var path = UserPath(userId);
        var current = await SendAsync(HttpMethod.Get, path, null, ct);
        if (current.GetProperty("banned").GetBoolean() != suspend)
            await SendAsync(HttpMethod.Post, path + (suspend ? "/ban" : "/unban"), null, ct);
    }

    public async Task<bool> VerifyPasswordAsync(string userId, string password, CancellationToken ct)
    {
        try
        {
            var result = await SendAsync(HttpMethod.Post, UserPath(userId) + "/verify_password", new { password }, ct);
            return result.GetProperty("verified").GetBoolean();
        }
        catch (ClerkAccountException ex) when (ex.Code is "form_password_incorrect" or "password_incorrect") { return false; }
    }

    public async Task<bool> HasChangedInitialPasswordAsync(string userId, CancellationToken ct)
    {
        var user = await SendAsync(HttpMethod.Get, UserPath(userId), null, ct);
        // Clerk records the initial password at account creation and advances this timestamp on reset.
        return user.TryGetProperty("created_at", out var created)
            && created.ValueKind == JsonValueKind.Number && created.TryGetInt64(out var createdAt)
            && user.TryGetProperty("password_last_updated_at", out var password)
            && password.ValueKind == JsonValueKind.Number && password.TryGetInt64(out var changedAt)
            && changedAt > createdAt;
    }

    public async Task SetPasswordAsync(string userId, string password, CancellationToken ct) =>
        _ = await SendAsync(HttpMethod.Patch, UserPath(userId), new { password, sign_out_of_other_sessions = true }, ct);

    /// <summary>Only removes users provisioned for Bridgeway IDs whose SQL transaction rolled back.</summary>
    public async Task UndoCreationAsync(Guid accountId, string? knownSubject)
    {
        try
        {
            if (knownSubject is null)
            {
                var matches = await SendAsync(HttpMethod.Get, "users?external_id=" + accountId.ToString("D"), null, CancellationToken.None);
                var user = matches.EnumerateArray().SingleOrDefault(u =>
                    u.GetProperty("external_id").GetString() == accountId.ToString("D"));
                knownSubject = user.ValueKind == JsonValueKind.Object ? user.GetProperty("id").GetString() : null;
            }
            if (knownSubject is not null) await IgnoreMissingAsync(HttpMethod.Delete, UserPath(knownSubject), CancellationToken.None);
        }
        catch (Exception ex) when (ex is ClerkAccountException or JsonException or InvalidOperationException)
        {
            logger.LogError("Could not clean up the failed Clerk provisioning attempt for Bridgeway account {AccountId}.", accountId);
        }
    }

    private async Task IgnoreMissingAsync(HttpMethod method, string path, CancellationToken ct)
    {
        try { await SendAsync(method, path, null, ct); }
        catch (ClerkAccountException ex) when (ex.Status == HttpStatusCode.NotFound) { }
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            try
            {
                using var response = await http.SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3)
                {
                    var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, 1, 10)), ct);
                    continue;
                }
                var content = await response.Content.ReadAsByteArrayAsync(ct);
                if (response.IsSuccessStatusCode)
                {
                    if (content.Length == 0) return default;
                    using var json = JsonDocument.Parse(content);
                    return json.RootElement.Clone();
                }
                var code = ReadErrorCode(content);
                logger.LogWarning("Clerk account request returned {Status} ({Code}).", (int)response.StatusCode, code);
                throw new ClerkAccountException(response.StatusCode, code);
            }
            catch (HttpRequestException) { throw new ClerkAccountException(HttpStatusCode.ServiceUnavailable, "unavailable"); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ClerkAccountException(HttpStatusCode.ServiceUnavailable, "unavailable"); }
        }
    }

    private static string ReadErrorCode(byte[] content)
    {
        try
        {
            using var json = JsonDocument.Parse(content);
            var code = json.RootElement.GetProperty("errors")[0].GetProperty("code").GetString();
            return code is not null && code.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? code : "unknown";
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException) { return "unknown"; }
    }

    private static string UserPath(string userId) => "users/" + Uri.EscapeDataString(userId);
}

public sealed class ClerkAccountException(HttpStatusCode status, string code) : Exception("Clerk account request failed.")
{
    public HttpStatusCode Status { get; } = status;
    public string Code { get; } = code;
    public bool Duplicate => Code is "form_identifier_exists" or "form_identifier_exists_reserved";
    public bool Unavailable => (int)Status >= 500 || Status == HttpStatusCode.TooManyRequests;
    public string UserMessage => Duplicate ? "This sign-in email already belongs to a Clerk account."
        : Code.StartsWith("form_password", StringComparison.Ordinal) ? "Choose a stronger password that meets Clerk's password requirements."
        : Code is "form_param_format_invalid" or "form_identifier_invalid" ? "Clerk rejected the sign-in information. Check the email address."
        : "Clerk could not complete this account change. Try again.";
}
