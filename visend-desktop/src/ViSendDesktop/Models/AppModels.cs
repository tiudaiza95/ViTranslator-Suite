using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ViSendDesktop.Models;

public sealed record TargetLanguageOption(
    string Code,
    string ShortLabel,
    string EnglishName,
    string ViName
);

public sealed record VibeOption(
    string Id,
    string Label,
    string Description
);

public sealed record PronounOption(
    string Id,
    string Label,
    string Instruction
);

public sealed class AppProfile
{
    public string ProcessName { get; set; } = string.Empty;
    public string TargetLang { get; set; } = "en";
    public string Vibe { get; set; } = "casual";
    public string PronounMode { get; set; } = "auto";
    public bool AutoEnterAllowed { get; set; } = true;
}

public sealed class HistoryItem
{
    public string Vi { get; set; } = string.Empty;
    public string Foreign { get; set; } = string.Empty;
    public string BackVi { get; set; } = string.Empty;
    public string TargetCode { get; set; } = "en";
    public long Timestamp { get; set; }
}

public sealed class AppSettings
{
    public int SettingsSchemaVersion { get; set; } = 3;
    public bool Enabled { get; set; } = true;
    public string Engine { get; set; } = "auto"; // auto | gemini | groq | google
    public string GroqApiKey { get; set; } = string.Empty;
    public string GroqModel { get; set; } = "qwen/qwen3.8-27b";
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-flash-lite-latest";
    public bool FallbackToGoogle { get; set; } = true;

    public string DefaultTargetLang { get; set; } = "auto";
    public string DefaultVibe { get; set; } = "casual";
    public string DefaultPronoun { get; set; } = "auto";
    public string CustomGlossary { get; set; } = string.Empty;

    public bool AutoSendOnAltEnter { get; set; } = true;
    public bool AutoEnterModeEnabled { get; set; } = false;
    public bool AutoDetectOnChatSwitch { get; set; } = true;
    public bool SyncLangFromClipboard { get; set; } = true;
    public bool LiveOverlayEnabled { get; set; } = true;
    public bool AutoOverlayOnChatSwitch { get; set; } = true;
    public bool ShowFloatingDock { get; set; } = true;
    public bool StudioPinned { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;

    public double DockLeft { get; set; } = -1;
    public double DockTop { get; set; } = -1;

    public List<string> AutoEnterWhitelist { get; set; } = new()
    {
        "Telegram",
        "Discord",
        "WhatsApp",
        "Slack",
        "ms-teams",
        "Teams",
        "WeChat",
        "LINE",
        "Messenger",
        "Zalo"
    };

    public Dictionary<string, AppProfile> AppProfiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<HistoryItem> RecentHistory { get; set; } = new();

    public List<string> Snippets { get; set; } = new()
    {
        "Chào bạn, dạo này bạn khỏe không?",
        "Cảm ơn bạn nhiều nha, mình hiểu rồi!",
        "Đợi mình một chút nhé, mình kiểm tra ngay.",
        "Ý bạn là sao nhỉ, nói rõ hơn giúp mình với?",
        "Ok chốt vậy nhé, hẹn gặp lại bạn sau!"
    };
}

public sealed class OutgoingResult
{
    public bool Ok { get; set; }
    public string Best { get; set; } = string.Empty;
    public string Alt { get; set; } = string.Empty;
    public string BackVi { get; set; } = string.Empty;
    public string AltBackVi { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public string Warning { get; set; } = string.Empty;
    public string Engine { get; set; } = "google";
    public string ModelUsed { get; set; } = string.Empty;
    public string TargetCode { get; set; } = "en";
    public string DetectedChatLang { get; set; } = string.Empty;
    public bool RequiresReview { get; set; }
    public bool SkipAsVietnamese { get; set; }
    public string StatusNote { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}

public sealed class ChatVisionContext
{
    public bool Ok { get; set; }
    public string DetectedLang { get; set; } = "en";
    public string ChatName { get; set; } = string.Empty;
    public string LastIncoming { get; set; } = string.Empty;
    public double Confidence { get; set; }
    public string Engine { get; set; } = string.Empty;
    public string ModelUsed { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}

public sealed class OverlayBubbleItem
{
    public int BandIndex { get; set; } = -1;
    public int NormY1 { get; set; }
    public int NormX1 { get; set; }
    public int NormY2 { get; set; }
    public int NormX2 { get; set; }
    public int PxX { get; set; }
    public int PxY { get; set; }
    public int PxWidth { get; set; }
    public int PxHeight { get; set; }
    public string OriginalText { get; set; } = string.Empty;
    public string TranslatedVi { get; set; } = string.Empty;
    public bool IsButton { get; set; }
    public byte FillR { get; set; } = 25;
    public byte FillG { get; set; } = 38;
    public byte FillB { get; set; } = 51;
    public bool UseLightText { get; set; } = true;
}

public sealed class ScreenOverlayResult
{
    public bool Ok { get; set; }
    public string DetectedLang { get; set; } = "auto";
    public string ChatName { get; set; } = string.Empty;
    public string LastIncoming { get; set; } = string.Empty;
    public HashSet<int> SkippedIds { get; set; } = new();
    public List<OverlayBubbleItem> Items { get; set; } = new();
    public string Engine { get; set; } = string.Empty;
    public string ModelUsed { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}

public sealed class SlangItem
{
    public string Term { get; set; } = string.Empty;
    public string Meaning { get; set; } = string.Empty;
}

public sealed class ExplainResult
{
    public bool Ok { get; set; }
    public string TranslatedVi { get; set; } = string.Empty;
    public string DetectedLang { get; set; } = "auto";
    public string Summary { get; set; } = string.Empty;
    public List<SlangItem> Slang { get; set; } = new();
    public string Tip { get; set; } = string.Empty;
    public string Engine { get; set; } = "google";
    public string ModelUsed { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}

public sealed class KeyTestResult
{
    public bool Ok { get; set; }
    public List<string> Models { get; set; } = new();
    public int KeyCount { get; set; }
    public string Error { get; set; } = string.Empty;
}

public sealed class ActiveWindowInfo
{
    public IntPtr Hwnd { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}

public static class Catalog
{
    public static readonly IReadOnlyList<TargetLanguageOption> TargetLanguages = new List<TargetLanguageOption>
    {
        new("auto", "AUTO", "Auto Detect", "Tự động theo đoạn chat"),
        new("en", "EN", "English", "Tiếng Anh"),
        new("zh-CN", "ZH", "Simplified Chinese", "Trung Giản thể"),
        new("zh-TW", "TW", "Traditional Chinese", "Trung Phồn thể"),
        new("ja", "JA", "Japanese", "Tiếng Nhật"),
        new("ko", "KO", "Korean", "Tiếng Hàn"),
        new("ru", "RU", "Russian", "Tiếng Nga"),
        new("uk", "UK", "Ukrainian", "Tiếng Ukraina"),
        new("ar", "AR", "Arabic", "Tiếng Ả Rập"),
        new("pt", "PT", "Portuguese", "Tiếng Bồ Đào Nha"),
        new("id", "ID", "Indonesian", "Tiếng Indonesia"),
        new("th", "TH", "Thai", "Tiếng Thái"),
        new("es", "ES", "Spanish", "Tây Ban Nha"),
        new("fr", "FR", "French", "Tiếng Pháp"),
        new("de", "DE", "German", "Tiếng Đức"),
        new("tr", "TR", "Turkish", "Thổ Nhĩ Kỳ")
    };

    public static readonly IReadOnlyList<VibeOption> Vibes = new List<VibeOption>
    {
        new("casual", "Tự nhiên", "Trò chuyện đời thường, trôi chảy như người bản xứ"),
        new("friendly", "Thân mật", "Ấm áp, gần gũi, dễ tạo thiện cảm"),
        new("playful", "Hài hước", "Nhẹ nhàng, dí dỏm, bắt trend"),
        new("polite", "Lịch sự", "Lịch thiệp, chuyên nghiệp với sếp / khách hàng"),
        new("tech", "Tech / Crypto", "Ngắn gọn, chuẩn thuật ngữ cộng đồng dev/crypto")
    };

    public static readonly IReadOnlyList<PronounOption> Pronouns = new List<PronounOption>
    {
        new("auto", "Tự động", "Keep tone consistent and natural for the conversation."),
        new("ban_minh", "Mình / Bạn", "Friendly equal-peer register (equivalent to casual I/you among peers)."),
        new("anh_em", "Anh / Em (gửi)", "Warm older-brother/mentor tone toward a younger person."),
        new("em_anh", "Em / Anh (gửi)", "Respectful younger-person tone toward an older mentor/senior."),
        new("toi_ban", "Tôi / Bạn", "Neutral polite, clean distance."),
        new("tao_may", "Tao / Mày", "Super-casual blunt bro banter among close friends.")
    };

    public static readonly string[] PresetGroqModels =
    {
        "qwen/qwen3.8-27b",
        "openai/gpt-oss-120b",
        "openai/gpt-oss-20b",
        "llama-3.3-70b-versatile"
    };

    public static readonly string[] PresetGeminiModels =
    {
        "gemini-flash-lite-latest",
        "gemini-3.5-flash-lite",
        "gemini-3.5-flash",
        "gemini-3-flash-preview",
        "gemini-flash-latest"
    };
}
