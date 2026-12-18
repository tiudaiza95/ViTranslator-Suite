using System;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace ViSendDesktop.Core;

public sealed class RateLimitTracker
{
    private const long MaxCooldownMs = 20L * 60L * 1000L; // 20 minutes
    private readonly ConcurrentDictionary<string, long> _cooldownUntilMs = new();
    private readonly ConcurrentDictionary<string, bool> _authBlocked = new();

    private static readonly Regex TimeUnitRegex = new(
        @"(?:(\d+)h)?\s*(?:(\d+)m(?!s))?\s*(?:(\d+(?:\.\d+)?)s)?\s*(?:(\d+)ms)?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TryAgainFragmentRegex = new(
        @"try again in\s+([0-9hms.\s]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static long ParseRateLimitWaitMs(string? rawBody, double retryAfterSeconds = 0)
    {
        long parsedMs = 0;

        if (retryAfterSeconds > 0)
        {
            parsedMs = Math.Max(parsedMs, (long)Math.Ceiling(retryAfterSeconds * 1000));
        }

        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            var fragMatch = TryAgainFragmentRegex.Match(rawBody);
            string target = fragMatch.Success ? fragMatch.Groups[1].Value : rawBody;

            foreach (Match m in TimeUnitRegex.Matches(target))
            {
                if (!m.Success) continue;
                bool hasAny = m.Groups[1].Success || m.Groups[2].Success || m.Groups[3].Success || m.Groups[4].Success;
                if (!hasAny) continue;

                double ms = 0;
                if (m.Groups[1].Success && double.TryParse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out var h))
                    ms += h * 3600_000;
                if (m.Groups[2].Success && double.TryParse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture, out var min))
                    ms += min * 60_000;
                if (m.Groups[3].Success && double.TryParse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture, out var sec))
                    ms += sec * 1000;
                if (m.Groups[4].Success && double.TryParse(m.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture, out var millis))
                    ms += millis;

                if (ms > parsedMs) parsedMs = (long)Math.Ceiling(ms);
            }
        }

        if (parsedMs <= 0) parsedMs = 35_000;
        return Math.Min(parsedMs, MaxCooldownMs);
    }

    public bool IsBlocked(string slotKey, long? nowMs = null)
    {
        if (_authBlocked.ContainsKey(slotKey)) return true;
        if (_cooldownUntilMs.TryGetValue(slotKey, out var until))
        {
            long now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (until > now) return true;
            _cooldownUntilMs.TryRemove(slotKey, out _);
        }
        return false;
    }

    public void MarkRateLimited(string slotKey, long waitMs, long? nowMs = null)
    {
        long now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long capped = Math.Clamp(waitMs, 1000, MaxCooldownMs);
        _cooldownUntilMs[slotKey] = now + capped;
    }

    public void MarkAuthBlocked(string slotKey)
    {
        _authBlocked[slotKey] = true;
    }

    public void ClearAll()
    {
        _cooldownUntilMs.Clear();
        _authBlocked.Clear();
    }
}
