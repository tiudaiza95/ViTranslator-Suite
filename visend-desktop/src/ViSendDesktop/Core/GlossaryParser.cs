using System;
using System.Collections.Generic;
using System.Linq;

namespace ViSendDesktop.Core;

public sealed record GlossaryPair(string Source, string Target);

public static class GlossaryParser
{
    public static List<GlossaryPair> Parse(string? raw)
    {
        var result = new List<GlossaryPair>();
        if (string.IsNullOrWhiteSpace(raw)) return result;

        var lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;

            string[]? parts = null;
            if (line.Contains("->"))
                parts = line.Split(new[] { "->" }, 2, StringSplitOptions.None);
            else if (line.Contains('='))
                parts = line.Split(new[] { '=' }, 2, StringSplitOptions.None);

            if (parts is not { Length: 2 }) continue;
            var src = parts[0].Trim();
            var dst = parts[1].Trim();
            if (!string.IsNullOrEmpty(src) && !string.IsNullOrEmpty(dst))
            {
                result.Add(new GlossaryPair(src, dst));
                if (result.Count >= 40) break;
            }
        }
        return result;
    }

    public static string BuildGlossaryBlock(string? customGlossary)
    {
        var pairs = Parse(customGlossary);
        if (pairs.Count == 0) return string.Empty;

        var lines = pairs.Select(p => $"- \"{p.Source}\" => \"{p.Target}\"");
        return "\nCUSTOM GLOSSARY (ALWAYS APPLY THESE EXACT MAPPINGS):\n" + string.Join("\n", lines);
    }

    public static string BuildPronounInstruction(string? pronounMode)
    {
        return (pronounMode ?? "auto").ToLowerInvariant() switch
        {
            "ban_minh" => "REGISTER: Friendly equal-peer casual register (mình/bạn style, warm and relaxed).",
            "anh_em" => "REGISTER: Warm older-mentor/affectionate register (anh/em style, caring and confident).",
            "em_anh" => "REGISTER: Polite younger-speaker register (em/anh style, respectful yet friendly).",
            "toi_ban" => "REGISTER: Neutral respectful register (tôi/bạn style, polite and clear).",
            "tao_may" => "REGISTER: Close-friend blunt banter register (tao/mày bro energy).",
            _ => "REGISTER: Natural conversational register suited to the vibe."
        };
    }
}
