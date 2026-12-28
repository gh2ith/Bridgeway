using System.Data.Common;
using System.Text.Json;
using Bridgeway.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Pages;

[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(Api.RequestLimits.Verification)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VerifyModel(BridgewayDbContext db, ILogger<VerifyModel> logger) : PageModel
{
    // Only display the public fields frozen at issuance, never the complete signed snapshot.
    public sealed record Details(string StudentName, string CollegeName, string CompanyName,
        string RoleTitle, DateOnly StartDate, DateOnly EndDate, int VerifiedHours);

    public Details? Certificate { get; private set; }
    public string? Serial { get; private set; }
    public DateTime IssuedAt { get; private set; }
    public string? Error { get; private set; }

    public async Task OnGetAsync(string? serial, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (serial is null && !Request.Query.ContainsKey("serial")) return;
        serial = serial?.Trim();
        if (serial is not { Length: 39 } || !serial.StartsWith("BW-", StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(serial[3..], "D", out var id))
        {
            Error = "Enter the full serial number printed at the bottom of the certificate, starting with BW-.";
            Response.StatusCode = 400;
            return;
        }

        var key = $"BW-{id:D}";
        try
        {
            var row = await db.Placements
                .Where(p => p.CertificateSerial == key && p.Status == "Completed" &&
                    p.CompletionApprovedAt != null && p.CertificateIssuedAt != null && p.CertificateJson != null)
                .Select(p => new { p.CertificateSerial, p.CertificateIssuedAt, p.CertificateJson })
                .SingleOrDefaultAsync(ct);
            if (row is null)
            {
                Error = "No issued certificate matches this serial number. Check the number with the student.";
                Response.StatusCode = 404;
                return;
            }
            var details = JsonSerializer.Deserialize<Details>(row.CertificateJson!, JsonSerializerOptions.Web);
            if (details is null || string.IsNullOrWhiteSpace(details.StudentName) ||
                string.IsNullOrWhiteSpace(details.CollegeName) || string.IsNullOrWhiteSpace(details.CompanyName) ||
                details.StartDate == default || details.EndDate < details.StartDate || details.VerifiedHours <= 0)
                throw new JsonException("Incomplete certificate snapshot.");
            Certificate = details;
            Serial = row.CertificateSerial;
            IssuedAt = row.CertificateIssuedAt!.Value;
        }
        catch (Exception ex) when (ex is DbException or JsonException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Certificate verification unavailable");
            Error = "We couldn’t check the record right now. Please try again later.";
            Response.StatusCode = 503;
        }
    }
}
