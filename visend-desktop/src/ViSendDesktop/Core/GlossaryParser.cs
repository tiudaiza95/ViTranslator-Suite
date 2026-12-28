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

        return "\nCUSTOM GLOSSARY: Apply matching terms only in the relevant meaning and target language.\n" +
            ChatStyle.Data(pairs);
    }

    public static string VietnameseRoles(string? mode) => mode switch
    {
        "anh_em" => "User (right) calls self anh and partner em. Partner (left) calls self em and user anh.",
        "em_anh" => "User (right) calls self em and partner anh. Partner (left) calls self anh and user em.",
        "ban_minh" => "Each speaker uses mình for self and bạn for the other person.",
        "toi_ban" => "Each speaker uses tôi for self and bạn for the other person.",
        "tao_may" => "Each speaker uses tao for self and mày for the other person. Do not add insults.",
        _ => "Use the established forms of address if clear, otherwise omit pronouns or use neutral mình/bạn."
    };

    public static string BuildPronounInstruction(string? pronounMode)
    {
        return (pronounMode ?? "auto").ToLowerInvariant() switch
        {
            "ban_minh" => "REGISTER: Friendly equal-peer casual register (mình/bạn style, warm and relaxed).",
            "anh_em" => "REGISTER: Sender uses anh/em, speaking as anh to em. Avoid assuming a romantic or family relationship.",
            "em_anh" => "REGISTER: Sender uses em/anh, speaking as em to anh. Respectful yet friendly, without assuming a relationship.",
            "toi_ban" => "REGISTER: Neutral respectful register (tôi/bạn style, polite and clear).",
            "tao_may" => "REGISTER: Close friends (tao/mày). Direct informal speech without adding insults.",
            _ => "REGISTER: Natural conversational register suited to the vibe."
        };
    }
}
