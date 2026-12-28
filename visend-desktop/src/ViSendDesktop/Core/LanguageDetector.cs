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
    private static readonly Regex ViExclusiveRegex = new(
        @"[ăđơưạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HanRegex = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
    private static readonly Regex KanaRegex = new(@"[\u3040-\u30ff]", RegexOptions.Compiled);
    private static readonly Regex HangulRegex = new(@"[\uac00-\ud7af]", RegexOptions.Compiled);
    private static readonly Regex CyrillicRegex = new(@"[\u0400-\u04ff]", RegexOptions.Compiled);
    private static readonly Regex UkrainianSpecificRegex = new(@"[іїєґІЇЄҐ]", RegexOptions.Compiled);
    private static readonly Regex ThaiRegex = new(@"[\u0e00-\u0e7f]", RegexOptions.Compiled);
    private static readonly Regex ArabicRegex = new(@"[\u0600-\u06ff]", RegexOptions.Compiled);

    private static readonly Regex SimplifiedChineseMarkers = new(
        @"[这那们请谢会说个为国来时间发对进过还关点电欢门问开东长车马风见体与实号转链钱币群码]",
        RegexOptions.Compiled);
    private static readonly Regex TraditionalChineseMarkers = new(
        @"[這那們請謝會說個為國來時間發對進過還關點電歡門問開東長車馬風見體與實號轉鏈錢幣群碼點擊獎勵綁定]",
        RegexOptions.Compiled);

    private static readonly HashSet<string> UnaccentedViWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "chao", "ban", "minh", "toi", "khong", "duoc", "dc", "ko", "k", "kh",
        "anh", "em", "chi", "bac", "chu", "ong", "ba", "tao", "may", "cau", "to",
        "gi", "sao", "the", "nao", "nay", "kia", "day", "do", "roi", "chua",
        "nha", "nhe", "nhi", "ha", "uh", "uk", "cam", "on", "xin", "loi",
        "vui", "buon", "met", "lam", "viec", "an", "com", "ngu", "nghi", "di",
        "ve", "den", "choi", "xem", "phim", "nghe", "nhac", "doc", "noi", "viet",
        "gui", "tin", "nhan", "ho", "giup", "voi", "rat", "qua", "nhieu",
        "it", "hon", "nhat", "moi", "cu", "dang", "se", "da", "tung", "cung",
        "nhung", "ma", "neu", "thi", "vi", "tai", "nen", "cho", "cua", "va",
        "hoac", "hay", "biet", "hieu", "muon", "can", "phai", "thu", "kiem", "tra",
        "hom", "mai", "gio", "phut", "luc", "khi", "dau", "o", "trong",
        "ngoai", "tren", "duoi", "ben", "canh", "truoc", "sau", "lai", "ra",
        "vao", "len", "xuong", "gium", "dum", "m", "tui", "ae", "mn", "vs",
        "dk", "hk", "j", "z", "ck", "vk", "ny", "dt", "bt", "oke"
    };

    private static readonly HashSet<string> AmbiguousEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        "can", "do", "it", "to", "the", "may", "day", "on", "an", "i", "in", "be", "uh", "me",
        "met", "ban", "cam", "doc", "hon", "ha", "uk", "vs", "no", "so", "ok"
    };

    private static readonly Dictionary<string, HashSet<string>> LatinStopwords = new()
    {
        ["en"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "the", "is", "are", "was", "were", "have", "has", "had", "what", "when",
            "where", "which", "who", "how", "why", "you", "your", "they", "their",
            "this", "that", "these", "those", "with", "from", "about", "would",
            "could", "should", "really", "actually", "because", "though", "please",
            "thanks", "thank", "sorry", "hello", "hey", "yeah", "sure", "okay",
            "just", "only", "want", "need", "like", "love", "know", "think", "feel",
            "good", "great", "nice", "cool", "watch", "movie", "movies", "music",
            "bored", "tbh", "idk", "lol", "ur", "ig", "gonna", "wanna", "pretty", "today", "group", "welcome"
        },
        ["id"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "yang", "dan", "di", "ke", "dari", "ini", "itu", "untuk", "dengan", "tidak",
            "bisa", "ada", "akan", "sudah", "saya", "kamu", "kami", "kita", "mereka",
            "selamat", "datang", "grup", "silakan", "klik", "terima", "kasih", "halo", "apa", "kabar"
        },
        ["es"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "el", "la", "los", "las", "de", "que", "en", "por", "para", "con",
            "una", "uno", "como", "pero", "muy", "hola", "gracias", "buenos", "buenas",
            "bienvenidos", "esta", "este", "esto", "aqui", "favor", "amigos", "todo"
        },
        ["fr"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "le", "la", "les", "de", "des", "du", "et", "est", "dans", "pour",
            "pas", "que", "qui", "vous", "nous", "bonjour", "salut", "merci", "bienvenue",
            "avec", "sur", "plus", "très", "cest", "tous", "ici", "cliquez"
        },
        ["de"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "der", "die", "das", "und", "ist", "nicht", "ich", "du", "wir", "sie",
            "mit", "für", "auf", "ein", "eine", "hallo", "danke", "bitte", "willkommen",
            "wie", "was", "aber", "auch", "noch", "schon", "hier", "zusammen"
        },
        ["pt"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "o", "a", "os", "as", "de", "do", "da", "e", "em", "para",
            "com", "não", "nao", "uma", "voce", "você", "olá", "ola", "obrigado", "obrigada",
            "bem", "vindos", "aqui", "tudo", "muito", "isso", "pessoal", "favor"
        },
        ["tr"] = new(StringComparer.OrdinalIgnoreCase)
        {
            "ve", "bir", "bu", "ne", "de", "da", "için", "icin", "ile", "ben",
            "sen", "biz", "siz", "merhaba", "selam", "teşekkürler", "tesekkurler", "hoş", "geldiniz",
            "nasıl", "nasil", "çok", "cok", "var", "yok", "değil", "degil", "arkadaşlar"
        }
    };

    private static readonly Regex PureEsChars = new(@"[ñ¿¡]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PureFrChars = new(@"[çœæ]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PureDeChars = new(@"[ßäöü]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PureTrChars = new(@"[ğşıİ]", RegexOptions.Compiled);

    public static string NormalizeLangCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "auto";
        var s = raw.Trim();
        var lower = s.ToLowerInvariant();
        return lower switch
        {
            "auto" or "automatic" => "auto",
            "en" or "english" => "en",
            "zh" or "zh-cn" or "zh-hans" or "simplified chinese" or "chinese (simplified)" => "zh-CN",
            "zh-tw" or "zh-hant" or "traditional chinese" or "chinese (traditional)" => "zh-TW",
            "ja" or "jp" or "japanese" => "ja",
            "ko" or "kr" or "korean" => "ko",
            "ru" or "russian" => "ru",
            "uk" or "ua" or "ukrainian" => "uk",
            "id" or "indonesian" => "id",
            "th" or "thai" => "th",
            "ar" or "arabic" => "ar",
            "es" or "spanish" => "es",
            "fr" or "french" => "fr",
            "de" or "german" => "de",
            "pt" or "portuguese" => "pt",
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

    public static TargetLanguageOption GetConcreteLanguage(string? code)
    {
        var norm = NormalizeLangCode(code);
        if (norm is "auto" or "vi")
        {
            return Catalog.TargetLanguages.First(x => x.Code == "en");
        }
        return Catalog.TargetLanguages.FirstOrDefault(x => x.Code.Equals(norm, StringComparison.OrdinalIgnoreCase))
               ?? Catalog.TargetLanguages.First(x => x.Code == "en");
    }

    public static (string Lang, double Confidence) DetectLanguage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ("auto", 0.0);
        var clean = Regex.Replace(text, @"https?://\S+|@\w+|#\w+", " ").Trim();
        if (clean.Length < 2) return ("auto", 0.0);

        int len = clean.Length;
        int kanaCount = KanaRegex.Matches(clean).Count;
        int hangulCount = HangulRegex.Matches(clean).Count;
        int hanCount = HanRegex.Matches(clean).Count;
        int cyrCount = CyrillicRegex.Matches(clean).Count;
        int thaiCount = ThaiRegex.Matches(clean).Count;
        int arabCount = ArabicRegex.Matches(clean).Count;
        int viDiaCount = ViDiacriticRegex.Matches(clean).Count;

        if (kanaCount > 0) return ("ja", Math.Min(0.99, 0.72 + kanaCount * 0.08));
        if (hangulCount > 0) return ("ko", Math.Min(0.99, 0.75 + hangulCount * 0.06));
        if (thaiCount > 0) return ("th", Math.Min(0.99, 0.75 + thaiCount * 0.06));
        if (arabCount > 0) return ("ar", Math.Min(0.99, 0.75 + arabCount * 0.06));

        if (cyrCount >= 2)
        {
            bool isUk = UkrainianSpecificRegex.IsMatch(clean);
            return (isUk ? "uk" : "ru", Math.Min(0.98, 0.78 + cyrCount * 0.03));
        }

        if (hanCount >= 2 || (hanCount == 1 && len <= 4))
        {
            int simpHits = SimplifiedChineseMarkers.Matches(clean).Count;
            int tradHits = TraditionalChineseMarkers.Matches(clean).Count;
            // Distinguish traditional-only chars vs simplified-only chars
            if (tradHits > simpHits) return ("zh-TW", Math.Min(0.97, 0.8 + tradHits * 0.04));
            return ("zh-CN", Math.Min(0.97, 0.8 + simpHits * 0.04));
        }

        if (viDiaCount > 0)
        {
            var words = Regex.Matches(clean.ToLowerInvariant(), @"[a-zà-ỹđ]+").Select(m => m.Value).ToList();
            bool hasViExclusive = ViExclusiveRegex.IsMatch(clean);
            if (!hasViExclusive)
            {
                // Shared diacritics like à/é/è/ê/ô/ù appear in French/Spanish/Portuguese/English
                string topLatin = "auto";
                int topLatinScore = 0;
                foreach (var code in new[] { "fr", "es", "pt", "en", "de" })
                {
                    int hits = words.Count(w => LatinStopwords[code].Contains(w));
                    if (hits > topLatinScore)
                    {
                        topLatinScore = hits;
                        topLatin = code;
                    }
                }
                if (topLatinScore >= 2)
                {
                    return (topLatin, Math.Min(0.92, 0.7 + topLatinScore * 0.05));
                }
            }
            // Guard against English sentences containing a single Vietnamese place name ("Welcome to Việt Nam!")
            int enHits = words.Count(w => LatinStopwords["en"].Contains(w));
            if (enHits >= 3 && viDiaCount <= 2) return ("en", 0.78);
            return ("vi", Math.Min(0.98, 0.76 + viDiaCount * 0.06));
        }

        // Latin scoring
        var tokens = Regex.Matches(clean.ToLowerInvariant(), @"[\p{L}]{1,16}")
            .Select(m => m.Value)
            .ToList();
        if (tokens.Count == 0) return ("auto", 0.0);

        // Special Latin diacritics
        if (PureTrChars.IsMatch(clean)) return ("tr", 0.86);
        if (PureEsChars.IsMatch(clean)) return ("es", 0.85);
        if (PureDeChars.IsMatch(clean)) return ("de", 0.85);
        if (PureFrChars.IsMatch(clean)) return ("fr", 0.82);

        if (IsLikelyVietnamese(clean)) return ("vi", 0.78);

        string bestLang = "auto";
        int bestScore = 0;
        int secondScore = 0;
        foreach (var (code, set) in LatinStopwords)
        {
            int hits = tokens.Count(t => set.Contains(t));
            if (hits > bestScore)
            {
                secondScore = bestScore;
                bestScore = hits;
                bestLang = code;
            }
            else if (hits > secondScore)
            {
                secondScore = hits;
            }
        }

        if (bestScore >= 2 || (bestScore == 1 && tokens.Count <= 4))
        {
            double conf = Math.Min(0.94, 0.55 + (bestScore - secondScore) * 0.12 + bestScore * 0.04);
            return (bestLang, conf);
        }

        // Fallback: ASCII English-looking sentence
        if (bestLang == "auto" && tokens.Count >= 3 && Regex.IsMatch(clean, @"^[ -~]+$"))
        {
            return ("en", 0.58);
        }

        return ("auto", 0.0);
    }

    public static bool IsLikelyVietnamese(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var clean = text.Trim();

        if (ViDiacriticRegex.IsMatch(clean))
        {
            var words = Regex.Matches(clean.ToLowerInvariant(), @"[a-zà-ỹđ]+").Select(m => m.Value).ToList();
            int enHitsCheck = words.Count(w => LatinStopwords["en"].Contains(w));
            int viDiaCount = ViDiacriticRegex.Matches(clean).Count;
            if (enHitsCheck >= 3 && viDiaCount <= 2) return false;
            // Shared accents alone do not make a French or Spanish sentence Vietnamese.
            if (!ViExclusiveRegex.IsMatch(clean))
            {
                if (PureEsChars.IsMatch(clean) || PureFrChars.IsMatch(clean) ||
                    PureTrChars.IsMatch(clean) || PureDeChars.IsMatch(clean)) return false;
                if (LatinStopwords.Values.Any(set => words.Count(set.Contains) >= 2) &&
                    !words.Any(w => UnaccentedViWords.Contains(w) && !LatinStopwords.Values.Any(set => set.Contains(w))))
                    return false;
            }
            return true;
        }

        if (HanRegex.IsMatch(clean) || KanaRegex.IsMatch(clean) || HangulRegex.IsMatch(clean) ||
            CyrillicRegex.IsMatch(clean) || ThaiRegex.IsMatch(clean) || ArabicRegex.IsMatch(clean))
        {
            return false;
        }

        var tokens = Regex.Matches(clean.ToLowerInvariant(), @"[a-z]{1,12}")
            .Select(m => m.Value)
            .ToList();
        if (tokens.Count == 0) return false;

        int viHits = 0;
        int enHits = 0;
        foreach (var tok in tokens)
        {
            if (UnaccentedViWords.Contains(tok)) viHits++;
            if (LatinStopwords["en"].Contains(tok)) enHits++;
        }

        if (tokens.Count == 1)
        {
            return tokens[0] is "chao" or "xin" or "cam" or "khong" or "duoc" or "minh" or "sao" or "roi";
        }

        // Shared ASCII tokens (can, do, it, to, the...) are not evidence of Vietnamese by themselves.
        if (tokens.All(t => !UnaccentedViWords.Contains(t) || AmbiguousEnglish.Contains(t))) return false;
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
