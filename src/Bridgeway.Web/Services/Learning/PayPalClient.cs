using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Bridgeway.Web.Services.Learning;

/// <summary>PayPal REST app credentials. They come from user secrets or environment variables, never from a committed file.</summary>
public sealed class PayPalOptions
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    /// <summary>PayPal does not list JOD as a supported currency, so JOD prices are charged in USD at this fixed rate.</summary>
    public decimal UsdPerJod { get; set; } = 1.41m;
    public bool Enabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && UsdPerJod > 0;
}

/// <summary>What PayPal holds for one order. Capture fields stay null until the buyer's payment is taken.</summary>
public sealed record PayPalOrder(string Id, string Status, string? CustomId, string? CaptureId, string? CaptureStatus, string? Currency, decimal? Amount);

/// <summary>A PayPal call that failed. Details are logged on the server and never shown to the student.</summary>
public sealed class PayPalException(string message, string? issue = null, Exception? inner = null) : Exception(message, inner)
{
    public string? Issue { get; } = issue;
}

/// <summary>Remembers the access token between requests.</summary>
public sealed class PayPalTokenCache
{
    internal readonly SemaphoreSlim Gate = new(1, 1);
    internal string? Token;
    internal DateTimeOffset ExpiresAt;
}

/// <summary>Orders v2 calls against the PayPal sandbox. The address is fixed on purpose: this code cannot take real money.</summary>
public sealed class PayPalClient(HttpClient http, IOptions<PayPalOptions> options, PayPalTokenCache cache, ILogger<PayPalClient> logger)
{
    public static readonly Uri SandboxAddress = new("https://api-m.sandbox.paypal.com/");

    public async Task<PayPalOrder> CreateAsync(Guid orderId, decimal amount, string currency, string title, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["intent"] = "CAPTURE",
            ["purchase_units"] = new JsonArray(new JsonObject
            {
                ["custom_id"] = orderId.ToString("D"),
                ["description"] = title.Length > 127 ? title[..127] : title,
                ["amount"] = new JsonObject { ["currency_code"] = currency, ["value"] = amount.ToString("0.00", CultureInfo.InvariantCulture) }
            }),
            ["payment_source"] = new JsonObject
            {
                ["paypal"] = new JsonObject
                {
                    ["experience_context"] = new JsonObject
                    {
                        ["shipping_preference"] = "NO_SHIPPING",
                        ["user_action"] = "PAY_NOW",
                        ["brand_name"] = "Bridgeway"
                    }
                }
            }
        };
        return await SendAsync(HttpMethod.Post, "v2/checkout/orders", body, RequestId("n", orderId), ct)
            ?? throw new PayPalException("PayPal sent no order.");
    }

    /// <summary>Takes the payment the buyer approved. The fixed request id makes a repeat return the first result.</summary>
    public async Task<PayPalOrder> CaptureAsync(Guid orderId, string payPalOrderId, CancellationToken ct)
    {
        try
        {
            return await SendAsync(HttpMethod.Post, $"v2/checkout/orders/{Uri.EscapeDataString(payPalOrderId)}/capture", new JsonObject(), RequestId("c", orderId), ct)
                ?? throw new PayPalException("PayPal sent no order.");
        }
        catch (PayPalException error) when (error.Issue == "ORDER_ALREADY_CAPTURED")
        {
            return await GetAsync(payPalOrderId, ct) ?? throw new PayPalException("PayPal no longer has the order.", inner: error);
        }
    }

    /// <summary>Null means PayPal no longer has the order, which happens when an unpaid one expires.</summary>
    public Task<PayPalOrder?> GetAsync(string payPalOrderId, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, $"v2/checkout/orders/{Uri.EscapeDataString(payPalOrderId)}", null, null, ct);

    // PayPal documents a 38-character limit: one letter, a dash and 32 hex digits fit.
    private static string RequestId(string kind, Guid orderId) => $"{kind}-{orderId:N}";

    private async Task<PayPalOrder?> SendAsync(HttpMethod method, string path, JsonObject? body, string? requestId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(ct));
        request.Headers.Add("Prefer", "return=representation");
        if (requestId is not null) request.Headers.Add("PayPal-Request-Id", requestId);
        if (body is not null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        var (status, json) = await ReadAsync(request, ct);
        if (method == HttpMethod.Get && status == HttpStatusCode.NotFound) return null;
        if ((int)status is < 200 or > 299)
        {
            if (status == HttpStatusCode.Unauthorized) cache.Token = null;
            var issue = Text(First(json?["details"])?["issue"]) ?? Text(json?["name"]);
            logger.LogWarning("PayPal {Method} failed with {Status} {Issue}, debug id {DebugId}", method, (int)status, issue, Text(json?["debug_id"]));
            throw new PayPalException("PayPal refused the request.", issue);
        }

        var unit = First(json?["purchase_units"]);
        var capture = First(unit?["payments"]?["captures"]);
        var amount = capture?["amount"] ?? unit?["amount"];
        return new PayPalOrder(
            Text(json?["id"]) ?? throw new PayPalException("PayPal sent an unreadable order."),
            Text(json?["status"]) ?? "",
            Text(capture?["custom_id"]) ?? Text(unit?["custom_id"]),
            Text(capture?["id"]), Text(capture?["status"]), Text(amount?["currency_code"]),
            decimal.TryParse(Text(amount?["value"]), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null);
    }

    private async Task<string> TokenAsync(CancellationToken ct)
    {
        await cache.Gate.WaitAsync(ct);
        try
        {
            if (cache.Token is { } current && cache.ExpiresAt > DateTimeOffset.UtcNow) return current;
            using var request = new HttpRequestMessage(HttpMethod.Post, "v1/oauth2/token");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes(options.Value.ClientId + ":" + options.Value.ClientSecret)));
            request.Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]);
            var (status, json) = await ReadAsync(request, ct);
            if (status != HttpStatusCode.OK || Text(json?["access_token"]) is not { } token)
            {
                logger.LogError("PayPal rejected the configured credentials with {Status}", (int)status);
                throw new PayPalException("PayPal sign-in failed.");
            }
            var seconds = json?["expires_in"] is JsonValue life && life.TryGetValue<int>(out var given) ? given : 0;
            cache.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(0, seconds - 60));
            return cache.Token = token;
        }
        finally { cache.Gate.Release(); }
    }

    private async Task<(HttpStatusCode Status, JsonObject? Json)> ReadAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            JsonObject? json = null;
            try { if (text.Length > 0) json = JsonNode.Parse(text) as JsonObject; }
            catch (JsonException) { /* An unreadable body is handled as a failed call. */ }
            return (response.StatusCode, json);
        }
        catch (Exception error) when (error is HttpRequestException || (error is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(error, "PayPal could not be reached");
            throw new PayPalException("PayPal could not be reached.", inner: error);
        }
    }

    private static JsonNode? First(JsonNode? node) => node is JsonArray { Count: > 0 } list ? list[0] : null;
    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
