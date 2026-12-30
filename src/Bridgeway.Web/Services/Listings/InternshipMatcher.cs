using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Bridgeway.Web.Services.Listings;

// Content-based recommendation. Fit IDF on the student's visible catalog only.
// Each requirement counts once, even if repeated throughout a CV or profile.
internal static class InternshipMatcher
{
    internal const string Provider = "CvTermsV1";

    private static readonly Regex Token = new(@"[.]?[\p{L}\p{N}]+(?:[.][\p{L}\p{N}]+)*(?:#|[+][+])?",
        RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));
    private static readonly HashSet<string> Stop = new(
        "a an the to for or of in with and on we are you your our is as at be will this that intern internship role team work working experience knowledge skills basic required familiar familiarity using ability looking training students".Split(' '));

    private static IEnumerable<string> Terms(string text)
    {
        text = text.Normalize(NormalizationForm.FormKC).ToLowerInvariant()
            .Replace("c sharp", "c#").Replace("c-sharp", "c#").Replace("machine learning", "machinelearning")
            .Replace("artificial intelligence", "artificialintelligence").Replace("power bi", "powerbi");
        foreach (Match match in Token.Matches(text))
        {
            var term = match.Value switch
            {
                "js" => "javascript", "ts" => "typescript", "react.js" or "reactjs" => "react",
                "node.js" or "nodejs" => "node", "vue.js" or "vuejs" => "vue",
                "csharp" => "c#", "dotnet" => ".net", "postgres" => "postgresql",
                "ml" => "machinelearning", "ai" => "artificialintelligence",
                _ => match.Value
            };
            if (term.Length <= 60 && !Stop.Contains(term) && term.Any(char.IsLetter)) yield return term;
            if (term == "asp.net") yield return ".net";
        }
    }

    // Store a per-file fingerprint set, without document bytes, raw text or word order.
    private static byte[] Fingerprint(Guid id, string term) =>
        SHA256.HashData(Encoding.UTF8.GetBytes($"{id:N}:{term}"))[..16];

    internal static byte[]? Index(string text, Guid id)
    {
        var terms = Terms(text).Distinct().Take(8001).Order().ToArray();
        return terms.Length is 0 or > 8000 ? null : terms.SelectMany(t => Fingerprint(id, t)).ToArray();
    }

    internal static IReadOnlyList<ListingView> Rank(IReadOnlyList<ListingView> roles, string[] skills, Guid? fileId, byte[]? index, bool plus = false)
    {
        var evidence = skills.SelectMany(Terms).ToHashSet();
        var cv = new HashSet<string>();
        if (index != null && fileId.HasValue)
            for (int i = 0; i + 16 <= index.Length; i += 16)
                cv.Add(Convert.ToHexString(index, i, 16));
        if (cv.Count == 0 && evidence.Count == 0) return roles;

        var documents = roles.Select(role => {
            var requirements = role.Skills.SelectMany(Terms).ToHashSet();
            var context = Terms(string.Join(" ", role.Prerequisites.Prepend(role.Title).Append(role.Description))).ToHashSet();
            context.ExceptWith(requirements);
            return (role, requirements, context);
        }).ToArray();
        var frequencies = documents.SelectMany(d => d.requirements.Concat(d.context)).CountBy(t => t).ToDictionary();
        var weights = frequencies.ToDictionary(x => x.Key, x => 1 + Math.Log((1d + roles.Count) / (1 + x.Value)));
        if (cv.Count > 0)
            foreach (var term in weights.Keys)
                if (cv.Contains(Convert.ToHexString(Fingerprint(fileId!.Value, term)))) evidence.Add(term);

        double Coverage(HashSet<string> terms) =>
            terms.Where(evidence.Contains).Sum(t => weights[t]) / terms.Sum(t => weights[t]);

        var ranked = documents.Select(d => {
            if (d.requirements.Count + d.context.Count == 0) return d.role;
            // Explicit skills dominate. With no skill tags, use the full listing text.
            var fit = d.requirements.Count == 0 ? Coverage(d.context)
                : d.context.Count == 0 ? Coverage(d.requirements)
                : .85 * Coverage(d.requirements) + .15 * Coverage(d.context);
            return d.role with {
                MatchPercent = (int)Math.Round(100 * fit, MidpointRounding.AwayFromZero),
                MissingSkills = plus ? d.role.Skills.Where(skill => Terms(skill).Any(term => !evidence.Contains(term))).ToArray() : null
            };
        }).ToArray();
        if (plus) return ranked;
        var free = ranked.Where(r => r.MatchPercent.HasValue).OrderByDescending(r => r.MatchPercent)
            .ThenBy(r => r.ListingId).Take(3).Select(r => r.ListingId).ToHashSet();
        return ranked.Select(r => !r.MatchPercent.HasValue || free.Contains(r.ListingId) ? r
            : r with { MatchPercent = null, MatchLocked = true }).ToArray();
    }
}
