using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ViSendDesktop.Models;

namespace ViSendDesktop.Core;

public static class LanguageDetector
{
    private static readonly Regex UrlOnlyRegex = new(@"^\s*(https?://\S+|www\.\S+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SlashCommandRegex = new(@"^\s*/[a-zA-Z0-9_@]+(\s.*)?$", RegexOptions.Compiled);
    private static readonly Regex PunctNumOnlyRegex = new(@"^[\s\d\p{P}\p{S}]+$", RegexOptions.Compiled);
    private static readonly Regex ViDiacriticRegex = new(
        @"[àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HanRegex = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
    private static readonly Regex KanaRegex = new(@"[\u3040-\u30ff]", RegexOptions.Compiled);
    private static readonly Regex HangulRegex = new(@"[\uac00-\ud7af]", RegexOptions.Compiled);
    private static readonly Regex CyrillicRegex = new(@"[\u0400-\u04ff]", RegexOptions.Compiled);
    private static readonly Regex ThaiRegex = new(@"[\u0e00-\u0e7f]", RegexOptions.Compiled);

    private static readonly HashSet<string> UnaccentedViWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "chao", "ban", "minh", "toi", "khong", "duoc", "dc", "ko", "k", "kh",
        "anh", "em", "chi", "bac", "chu", "ong", "ba", "tao", "may", "cau", "to",
        "gi", "sao", "the", "nao", "nay", "kia", "day", "do", "roi", "chua",
        "nha", "nhe", "nhi", "nhe", "ha", "uh", "uk", "cam", "on", "xin", "loi",
        "vui", "buon", "met", "lam", "viec", "an", "com", "ngu", "nghi", "di",
        "ve", "den", "choi", "xem", "phim", "nghe", "nhac", "doc", "noi", "viet",
        "gui", "tin", "nhan", "ho", "giup", "voi", "nhe", "rat", "qua", "nhieu",
        "it", "hon", "nhat", "moi", "cu", "dang", "se", "da", "tung", "cung",
        "nhung", "ma", "neu", "thi", "vi", "tai", "nen", "cho", "cua", "va",
        "hoac", "hay", "biet", "hieu", "muon", "can", "phai", "thu", "kiem", "tra",
        "hom", "mai", "qua", "gio", "phut", "luc", "khi", "dau", "o", "trong",
        "ngoai", "tren", "duoi", "ben", "canh", "truoc", "sau", "ve", "lai", "ra",
        "vao", "len", "xuong", "gium", "dum", "m", "tui", "ae", "mn", "vs",
        "dc", "dk", "hk", "j", "z", "ck", "vk", "ny", "dt", "bt", "oke"
    };

    private static readonly HashSet<string> PureEnglishCommonWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "is", "are", "was", "were", "have", "has", "had", "what", "when",
        "where", "which", "who", "how", "why", "you", "your", "they", "their",
        "this", "that", "these", "those", "with", "from", "about", "would",
        "could", "should", "really", "actually", "because", "though", "please",
        "thanks", "thank", "sorry", "hello", "hey", "yeah", "sure", "okay",
        "just", "only", "want", "need", "like", "love", "know", "think", "feel",
        "good", "great", "nice", "cool", "watch", "movie", "movies", "music"
    };

    public static string NormalizeLangCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "en";
        var s = raw.Trim();
        var lower = s.ToLowerInvariant();
        return lower switch
        {
            "en" or "english" => "en",
            "zh" or "zh-cn" or "zh-hans" or "simplified chinese" or "chinese (simplified)" => "zh-CN",
            "zh-tw" or "zh-hant" or "traditional chinese" or "chinese (traditional)" => "zh-TW",
            "ja" or "jp" or "japanese" => "ja",
            "ko" or "kr" or "korean" => "ko",
            "ru" or "russian" => "ru",
            "id" or "indonesian" => "id",
            "th" or "thai" => "th",
            "es" or "spanish" => "es",
            "fr" or "french" => "fr",
            "de" or "german" => "de",
            "tr" or "turkish" => "tr",
            "vi" or "vn" or "vietnamese" => "vi",
            _ => s
        };
    }

    public static TargetLanguageOption GetTargetLanguage(string? code)
    {
        var norm = NormalizeLangCode(code);
        return Catalog.TargetLanguages.FirstOrDefault(x => x.Code.Equals(norm, StringComparison.OrdinalIgnoreCase))
               ?? Catalog.TargetLanguages[0];
    }

    public static bool IsLikelyVietnamese(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var clean = text.Trim();

        // Any Vietnamese tone diacritic or 'đ' is an immediate strong signal, provided it has no CJK/Cyrillic dominating
        if (ViDiacriticRegex.IsMatch(clean))
        {
            return true;
        }

        // Reject if clearly CJK / Cyrillic / Thai without Vietnamese diacritics
        if (HanRegex.IsMatch(clean) || KanaRegex.IsMatch(clean) || HangulRegex.IsMatch(clean) ||
            CyrillicRegex.IsMatch(clean) || ThaiRegex.IsMatch(clean))
        {
            return false;
        }

        // Tokenize Latin letters for unaccented Vietnamese detection (e.g. "chao ban, ban dang lam gi the")
        var tokens = Regex.Matches(clean.ToLowerInvariant(), @"[a-z]{1,12}")
            .Select(m => m.Value)
            .ToList();
        if (tokens.Count == 0) return false;

        int viHits = 0;
        int enHits = 0;
        foreach (var tok in tokens)
        {
            if (UnaccentedViWords.Contains(tok)) viHits++;
            if (PureEnglishCommonWords.Contains(tok)) enHits++;
        }

        // Ambiguous single English words like "an", "on", "to", "me", "may", "can", "my" shouldn't trigger alone
        if (tokens.Count == 1)
        {
            return tokens[0] is "chao" or "xin" or "cam" or "khong" or "duoc" or "minh" or "sao" or "roi";
        }

        if (enHits >= 2 && viHits < enHits) return false;
        return viHits >= 2 && (double)viHits / tokens.Count >= 0.34;
    }

    public static bool ShouldAutoTranslateText(string? text, string targetLang, string? lastInsertedText = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var clean = text.Trim();
        if (clean.Length < 2) return false;
        if (string.Equals(NormalizeLangCode(targetLang), "vi", StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrEmpty(lastInsertedText) && clean == lastInsertedText.Trim()) return false;
        if (UrlOnlyRegex.IsMatch(clean)) return false;
        if (SlashCommandRegex.IsMatch(clean)) return false;
        if (PunctNumOnlyRegex.IsMatch(clean)) return false;

        return IsLikelyVietnamese(clean);
    }
}
