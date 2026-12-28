using System.Text.RegularExpressions;
using ViSendDesktop.Models;

namespace ViSendDesktop.Core;

public static class TranslationQuality
{
    // Compare complete tokens, with repetitions, so 12 does not match 120.
    private static readonly Regex Literals = new(
        @"https?://[^\s<>""“”]+|www\.[^\s<>""“”]+|`[^`\r\n]+`|(?<![\w.+-])[\w.+-]+@[\w.-]+\.\w+|@[a-zA-Z0-9_]+|\d+(?:[.,:/-]\d+)*%?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static IEnumerable<string> Extract(string text) => Literals.Matches(text)
        .Select(m => m.Value.TrimEnd('.', ',', '!', '?', ')', '。', '，', '！', '？'))
        .OrderBy(x => x, StringComparer.Ordinal);

    public static bool PreservesLiterals(string source, string candidate) =>
        Extract(source).SequenceEqual(Extract(candidate), StringComparer.Ordinal);

    private static readonly Regex StrictTime = new(@"\btrước\s+(?:lúc\s+)?(?<time>\d{1,2}:\d{2})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool PreservesDetails(string draft, string candidate, string target)
    {
        if (!PreservesLiterals(draft, candidate)) return false;
        if (target != "en") return true;
        foreach (Match match in StrictTime.Matches(draft))
        {
            string time = match.Groups["time"].Value;
            if (Regex.IsMatch(candidate, $@"\b(?:by|after|at|until)\s+{Regex.Escape(time)}\b", RegexOptions.IgnoreCase))
                return false;
        }
        return true;
    }

    public static OutgoingResult Check(OutgoingResult result, string draft)
    {
        if (!result.Ok || result.SkipAsVietnamese) return result;
        if (!string.IsNullOrWhiteSpace(result.Alt) &&
            (string.Equals(result.Alt, result.Best, StringComparison.Ordinal) || !PreservesDetails(draft, result.Alt, result.TargetCode)))
        {
            result.Alt = result.AltBackVi = "";
        }
        if (!PreservesDetails(draft, result.Best, result.TargetCode))
            RequireReview(result, "Số, giờ, mã hoặc liên kết có thể đã thay đổi. Hãy kiểm tra trước khi gửi.");
        return result;
    }

    public static OutgoingResult RequireReview(OutgoingResult result, string reason)
    {
        result.RequiresReview = true;
        result.Warning = $"{reason} {result.Warning}".Trim();
        return result;
    }
}
