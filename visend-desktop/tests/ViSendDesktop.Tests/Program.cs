using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ViSendDesktop.Core;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.Tests;

internal static class Program
{
    private sealed class MockHandler : HttpMessageHandler
    {
        public string Mode { get; set; } = "ok";
        public List<(string Url, string? Auth, string Body)> Calls { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.ToString() ?? string.Empty;
            var auth = request.Headers.Authorization?.Parameter;
            var body = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : string.Empty;
            Calls.Add((url, auth, body));

            if (url.Contains("api.groq.com/openai/v1/models"))
            {
                return JsonResp(HttpStatusCode.OK, JsonSerializer.Serialize(new
                {
                    data = new[] { new { id = "qwen/qwen3.8-27b" }, new { id = "openai/gpt-oss-120b" }, new { id = "whisper-large-v3" } }
                }));
            }

            if (url.Contains("api.groq.com/openai/v1/chat/completions"))
            {
                using var doc = JsonDocument.Parse(body);
                var model = doc.RootElement.GetProperty("model").GetString() ?? "";
                var sys = doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString() ?? "";

                if (Mode is "groq_429" or "all_429")
                {
                    return new HttpResponseMessage((HttpStatusCode)429)
                    {
                        Content = new StringContent("Rate limit reached. Please try again in 14m24s.")
                    };
                }
                if (Mode == "key1_429" && auth == "gsk_key_1")
                {
                    return new HttpResponseMessage((HttpStatusCode)429)
                    {
                        Content = new StringContent("Rate limit reached. Please try again in 14m24s.")
                    };
                }
                if (Mode == "qwen_429" && model == "qwen/qwen3.8-27b")
                {
                    return new HttpResponseMessage((HttpStatusCode)429)
                    {
                        Content = new StringContent("Qwen RPD limit reached. Please try again in 14m24s.")
                    };
                }

                if (body.Contains("image_url"))
                {
                    if (Mode == "vision_vi")
                    {
                        return GroqJson(new
                        {
                            detectedLang = "vi",
                            confidence = 0.95,
                            skipAsVietnamese = true,
                            chatName = "Em trai",
                            lastIncoming = "Dạ em học c1 825km á anh",
                            best = "Chào em",
                            alt = "",
                            backVi = "Chào em",
                            altBackVi = "",
                            note = "",
                            warning = ""
                        });
                    }
                    if (body.Contains("Detect the language") || body.Contains("Identify the partner"))
                    {
                        return GroqJson(new
                        {
                            lang = "zh-CN",
                            chatName = "星驰管家",
                            lastIncoming = "你好，欢迎加入群组！",
                            confidence = 0.96
                        });
                    }
                    return GroqJson(new
                    {
                        detectedLang = "zh-CN",
                        confidence = 0.96,
                        skipAsVietnamese = false,
                        chatName = "星驰管家",
                        lastIncoming = "你好，欢迎加入群组！",
                        best = "你好，谢谢！",
                        alt = "谢谢！",
                        backVi = "Xin chào, cảm ơn!",
                        altBackVi = "Cảm ơn!",
                        note = "",
                        warning = ""
                    });
                }

                if (sys.Contains("REFINE TASK"))
                {
                    return GroqJson(new
                    {
                        best = "Comedies, dramas, Marvel. U?",
                        alt = "Mostly comedies & Marvel!",
                        backVi = "Hài, tâm lý, Marvel. Còn bạn?",
                        altBackVi = "Chủ yếu hài và Marvel!",
                        note = "Đã rút gọn",
                        warning = ""
                    });
                }
                if (sys.Contains("slang"))
                {
                    return GroqJson(new
                    {
                        detectedLang = "en",
                        translatedVi = "Không biết nữa, chắc tại thấy nói chuyện với bạn khá vui",
                        summary = "Họ đang thoải mái và thấy bạn thú vị.",
                        slang = new[] { new { term = "idk", meaning = "Không biết nữa" }, new { term = "ig", meaning = "Chắc vậy" } },
                        tip = "Bạn có thể hỏi lại họ thích làm gì lúc rảnh."
                    });
                }

                return GroqJson(new
                {
                    best = "Mostly comedies, dramas, and Marvel. What do you watch?",
                    alt = "Comedies, dramas & Marvel. U?",
                    backVi = "Chủ yếu phim hài, tâm lý và Marvel. Bạn hay xem gì?",
                    altBackVi = "Hài, tâm lý và Marvel. Còn bạn?",
                    note = "Đã sửa 'mavel' thành 'Marvel'",
                    warning = ""
                });
            }

            if (url.Contains("generativelanguage.googleapis.com"))
            {
                if (url.Contains("/models?key="))
                {
                    return JsonResp(HttpStatusCode.OK, JsonSerializer.Serialize(new
                    {
                        models = new[]
                        {
                            new { name = "models/gemini-2.5-flash", supportedGenerationMethods = new[] { "generateContent" } },
                            new { name = "models/gemini-2.5-flash-lite", supportedGenerationMethods = new[] { "generateContent" } },
                            new { name = "models/gemini-2.0-flash", supportedGenerationMethods = new[] { "generateContent" } }
                        }
                    }));
                }
                if (Mode == "all_429")
                {
                    return new HttpResponseMessage((HttpStatusCode)429)
                    {
                        Content = new StringContent("Quota exceeded. Please try again in 30s.")
                    };
                }

                if (body.Contains("inlineData"))
                {
                    var gemPayload = body.Contains("Identify the partner")
                        ? JsonSerializer.Serialize(new
                        {
                            lang = "zh-CN",
                            chatName = "星驰管家",
                            lastIncoming = "你好，欢迎加入群组！",
                            confidence = 0.97
                        })
                        : JsonSerializer.Serialize(new
                        {
                            detectedLang = "zh-CN",
                            confidence = 0.96,
                            skipAsVietnamese = false,
                            best = "你好！(Gemini Vision)",
                            alt = "你好",
                            backVi = "Xin chào!",
                            altBackVi = "Chào",
                            note = "",
                            warning = ""
                        });
                    return JsonResp(HttpStatusCode.OK, JsonSerializer.Serialize(new
                    {
                        candidates = new[]
                        {
                            new { content = new { parts = new[] { new { text = gemPayload } } } }
                        }
                    }));
                }

                var payload = JsonSerializer.Serialize(new
                {
                    best = "Yeah, I love sci-fi movies! (Gemini)",
                    alt = "Love sci-fi! (Gemini)",
                    backVi = "Ừ, mình thích phim khoa học viễn tưởng! (Gemini)",
                    altBackVi = "Mê phim viễn tưởng! (Gemini)",
                    note = "",
                    warning = ""
                });
                return JsonResp(HttpStatusCode.OK, JsonSerializer.Serialize(new
                {
                    candidates = new[]
                    {
                        new { content = new { parts = new[] { new { text = payload } } } }
                    }
                }));
            }

            if (url.Contains("translate.googleapis.com"))
            {
                bool reverse = url.Contains("tl=vi");
                var textOut = reverse ? "Xin chào (Google ngược)" : "Hello there (Google)";
                return JsonResp(HttpStatusCode.OK, $"[[[\"{textOut}\",\"src\",null,null,1]],null,\"en\"]");
            }

            throw new InvalidOperationException("Unexpected HTTP URL: " + url);
        }

        private static HttpResponseMessage GroqJson(object obj)
        {
            var wrapper = new
            {
                choices = new[] { new { message = new { content = JsonSerializer.Serialize(obj) } } }
            };
            return JsonResp(HttpStatusCode.OK, JsonSerializer.Serialize(wrapper));
        }

        private static HttpResponseMessage JsonResp(HttpStatusCode code, string json) =>
            new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERTION FAILED: " + msg);
    }

    public static async Task<int> Main()
    {
        Console.WriteLine("1. Checking Win32 INPUT struct layout size...");
        int expectedInputSize = IntPtr.Size == 8 ? 40 : 28;
        int actualInputSize = Marshal.SizeOf<Win32Interop.INPUT>();
        Assert(actualInputSize == expectedInputSize, $"Expected INPUT size {expectedInputSize}, got {actualInputSize}");
        Console.WriteLine("   OK");

        Console.WriteLine("2. Testing LanguageDetector...");
        Assert(LanguageDetector.IsLikelyVietnamese("Mình thích xem phim hài với Marvel"), "Accented Vi");
        Assert(LanguageDetector.IsLikelyVietnamese("chao ban, minh muon hoi cai nay duoc khong"), "Unaccented Vi");
        Assert(!LanguageDetector.IsLikelyVietnamese("What do you mean?"), "English false positive");
        Assert(!LanguageDetector.IsLikelyVietnamese("你好"), "Chinese false positive");
        Assert(!LanguageDetector.IsLikelyVietnamese("こんにちは"), "Japanese false positive");
        Assert(!LanguageDetector.IsLikelyVietnamese("Привет"), "Russian false positive");

        Assert(LanguageDetector.ShouldAutoTranslateText("Hài, tâm lý, mavel", "en"), "Should translate Vi");
        Assert(!LanguageDetector.ShouldAutoTranslateText("https://x.com/home", "en"), "Skip URL");
        Assert(!LanguageDetector.ShouldAutoTranslateText("/start", "en"), "Skip slash command");
        Assert(!LanguageDetector.ShouldAutoTranslateText("Yeah, I love Marvel!", "en"), "Skip English");
        Assert(!LanguageDetector.ShouldAutoTranslateText("Hài, tâm lý", "en", "Hài, tâm lý"), "Skip last inserted");
        Assert(!LanguageDetector.ShouldAutoTranslateText("Xin chào", "vi"), "Skip when target is vi");
        Console.WriteLine("   OK");

        Console.WriteLine("3. Testing GlossaryParser & RateLimitTracker...");
        var pairs = GlossaryParser.Parse("mavel = Marvel\nphim tam ly -> drama movies");
        Assert(pairs.Count == 2 && pairs[0].Target == "Marvel" && pairs[1].Target == "drama movies", "Glossary parse");
        Assert(GlossaryParser.BuildPronounInstruction("anh_em").Contains("anh/em"), "Pronoun instruction");

        Assert(RateLimitTracker.ParseRateLimitWaitMs("Please try again in 14m24s.", 0) == 864000, "14m24s == 864000ms");
        Assert(RateLimitTracker.ParseRateLimitWaitMs("Please try again in 90m.", 0) == 20 * 60 * 1000, "Cap 20 min");

        var tracker = new RateLimitTracker();
        tracker.MarkRateLimited("groq:k1:m1", 5000, nowMs: 1000);
        Assert(tracker.IsBlocked("groq:k1:m1", nowMs: 2000), "Cooldown active");
        Assert(!tracker.IsBlocked("groq:k1:m1", nowMs: 7000), "Cooldown expired");
        tracker.MarkAuthBlocked("groq:kbad:m1");
        Assert(tracker.IsBlocked("groq:kbad:m1", nowMs: 999999999), "Auth block persists");
        Console.WriteLine("   OK");

        Console.WriteLine("4. Testing TranslationEngine failover, multi-key rotation, Gemini & Google fallback...");
        var handler = new MockHandler();
        var engine = new TranslationEngine(new HttpClient(handler), new RateLimitTracker());

        var keys = TranslationEngine.ParseApiKeys("k1, k2; k3\nk1");
        Assert(keys.Count == 3, "ParseApiKeys count");

        // Multi-key Groq rotation
        var sRot = new AppSettings { GroqApiKey = "gsk_key_1, gsk_key_2", GroqModel = "qwen/qwen3.8-27b", Engine = "groq" };
        handler.Mode = "key1_429";
        var rRot = await engine.TranslateOutgoingAsync(sRot, "Hài, tâm lý, mavel", "en", "casual", "auto", null);
        Assert(rRot.Ok && rRot.Engine == "groq" && rRot.Best.Contains("Marvel"), "Multi-key Groq rotation");

        // Multi-model Groq failover (qwen 429 -> gpt-oss-120b)
        handler.Mode = "qwen_429";
        var sModelFo = new AppSettings { GroqApiKey = "gsk_single", GroqModel = "qwen/qwen3.8-27b", Engine = "groq" };
        var rModelFo = await engine.TranslateOutgoingAsync(sModelFo, "Xin chào", "en", "casual", "auto", null);
        Assert(rModelFo.Ok && rModelFo.Engine == "groq" && rModelFo.ModelUsed == "openai/gpt-oss-120b", "Multi-model failover");

        // Groq exhausted -> automatic failover to Gemini
        handler.Mode = "groq_429";
        var sGemFo = new AppSettings { GroqApiKey = "gsk_dead", GeminiApiKey = "AIzaTest1", Engine = "auto" };
        var rGemFo = await engine.TranslateOutgoingAsync(sGemFo, "Mình thích phim viễn tưởng", "en", "friendly", "auto", null);
        Assert(rGemFo.Ok && rGemFo.Engine == "gemini" && rGemFo.Best.Contains("Gemini"), "Groq -> Gemini failover");

        // Direct Gemini + TestGeminiKeyAsync
        handler.Mode = "ok";
        var sGemDirect = new AppSettings { GeminiApiKey = "AIzaKey1, AIzaKey2", Engine = "gemini", GeminiModel = "gemini-2.5-flash" };
        var gemKeyRes = await engine.TestGeminiKeyAsync(sGemDirect.GeminiApiKey);
        Assert(gemKeyRes.Ok && gemKeyRes.KeyCount == 2 && gemKeyRes.Models.Contains("gemini-2.5-flash"), "TestGeminiKeyAsync");
        var rGemDirect = await engine.TranslateOutgoingAsync(sGemDirect, "Mình thích phim viễn tưởng", "en", "casual", "auto", null);
        Assert(rGemDirect.Ok && rGemDirect.Engine == "gemini", "Direct Gemini engine");

        // Refine & Explain
        var sGroqOk = new AppSettings { GroqApiKey = "gsk_ok", Engine = "groq" };
        var refRes = await engine.RefineOutgoingAsync(sGroqOk, "Comedies, dramas, Marvel. What do you watch?", "Hài, tâm lý, mavel", "shorter", "en", "casual");
        Assert(refRes.Ok && refRes.Best == "Comedies, dramas, Marvel. U?", "RefineOutgoingAsync");

        var expRes = await engine.TranslateAndExplainIncomingAsync(sGroqOk, "idk u seem fun ig");
        Assert(expRes.Ok && expRes.Slang.Count == 2 && expRes.Slang[0].Term == "idk", "TranslateAndExplainIncomingAsync");

        // All 429 -> Google Translate fallback with BackVi
        handler.Mode = "all_429";
        var sAll429 = new AppSettings { GroqApiKey = "gsk_lim", GeminiApiKey = "AIzaLim", Engine = "auto", FallbackToGoogle = true };
        var rGoogle = await engine.TranslateOutgoingAsync(sAll429, "Xin chào", "en", "casual", "auto", null);
        Assert(rGoogle.Ok && rGoogle.Engine == "google" && rGoogle.Best.Contains("Google") && rGoogle.BackVi.Contains("Google ngược"), "Google fallback");
        Console.WriteLine("   OK");

        Console.WriteLine("5. Testing SettingsStore round-trip & per-app target language memory...");
        var tempDir = Path.Combine(Path.GetTempPath(), "ViSendDesktopTests_" + Guid.NewGuid().ToString("N"));
        var tempFile = Path.Combine(tempDir, "settings.json");
        try
        {
            var store = new SettingsStore(tempFile);
            var cfg = store.Load();
            Assert(cfg.GroqApiKey == string.Empty && cfg.DefaultTargetLang == "auto", "Default sanitized settings (v2 auto)");
            SettingsStore.SetAppTargetLang(cfg, "Telegram", "zh-CN");
            SettingsStore.SetAppPronoun(cfg, "Telegram", "anh_em");
            SettingsStore.RecordHistory(cfg, "Xin chào", "你好", "Xin chào", "zh-CN");
            store.Save(cfg);

            var reloaded = store.Load();
            Assert(SettingsStore.GetEffectiveTargetLang(reloaded, "Telegram") == "zh-CN", "Per-app target lang persisted");
            Assert(SettingsStore.GetEffectiveTargetLang(reloaded, "Discord") == "auto", "Fallback to default auto lang");
            Assert(SettingsStore.GetEffectivePronoun(reloaded, "Telegram") == "anh_em", "Per-app pronoun persisted");
            Assert(reloaded.RecentHistory.Count == 1 && reloaded.RecentHistory[0].Foreign == "你好", "History persisted");

            // Schema v1 -> v2 migration test
            File.WriteAllText(tempFile, "{\"DefaultTargetLang\":\"en\",\"AppProfiles\":{}}");
            var migrated = store.Load();
            Assert(migrated.SettingsSchemaVersion == 2 && migrated.DefaultTargetLang == "auto" &&
                   migrated.AutoDetectOnChatSwitch && migrated.SyncLangFromClipboard, "v1 -> v2 migration");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
        Console.WriteLine("   OK");

        Console.WriteLine("6. Testing 15-lang detector, perceptual hash cache, Vision AI & embedded icon...");
        Assert(LanguageDetector.DetectLanguage("你好，欢迎加入群组！请点击下方按钮领取奖励。").Lang == "zh-CN", "Detect zh-CN");
        Assert(LanguageDetector.DetectLanguage("歡迎加入我們的社群，請點擊按鈕領取獎勵！").Lang == "zh-TW", "Detect zh-TW");
        Assert(LanguageDetector.DetectLanguage("こんにちは！よろしくお願いします。").Lang == "ja", "Detect ja");
        Assert(LanguageDetector.DetectLanguage("안녕하세요! 반갑습니다.").Lang == "ko", "Detect ko");
        Assert(LanguageDetector.DetectLanguage("Привет! Как дела в группе?").Lang == "ru", "Detect ru");
        Assert(LanguageDetector.DetectLanguage("Привіт! Як справи в Україні?").Lang == "uk", "Detect uk");
        Assert(LanguageDetector.DetectLanguage("สวัสดีครับ ยินดีต้อนรับเข้าสู่กลุ่ม").Lang == "th", "Detect th");
        Assert(LanguageDetector.DetectLanguage("مرحباً بكم في مجموعتنا الرسمية").Lang == "ar", "Detect ar");
        Assert(LanguageDetector.DetectLanguage("Welcome to the group, please check!").Lang == "en", "Detect en");
        Assert(LanguageDetector.DetectLanguage("Dạ em học c1 825km á anh").Lang == "vi", "Detect vi");
        Assert(LanguageDetector.DetectLanguage("Selamat datang di grup resmi kami!").Lang == "id", "Detect id");
        Assert(LanguageDetector.DetectLanguage("¡Hola amigos! Bienvenidos al grupo.").Lang == "es", "Detect es");
        Assert(LanguageDetector.DetectLanguage("Bonjour à tous ! Bienvenue dans le groupe.").Lang == "fr", "Detect fr");
        Assert(LanguageDetector.DetectLanguage("Hallo zusammen! Willkommen in der Gruppe.").Lang == "de", "Detect de");
        Assert(LanguageDetector.DetectLanguage("Merhaba arkadaşlar! Hoş geldiniz.").Lang == "tr", "Detect tr");

        var bytesA = new byte[64];
        var bytesB = new byte[64];
        for (int i = 0; i < 64; i++) { bytesA[i] = i >= 32 ? (byte)200 : (byte)40; bytesB[i] = bytesA[i]; }
        bytesB[0] = 200; // flip 1 bit
        ulong hA = ScreenChatCapture.ComputePerceptualHash(bytesA);
        ulong hB = ScreenChatCapture.ComputePerceptualHash(bytesB);
        Assert(ScreenChatCapture.HammingDistance(hA, hB) == 1, "Hamming distance == 1");

        var chatCache = new ChatContextDetector();
        chatCache.Record("Telegram", hA, "zh-CN", "星驰管家", "你好", 0.96, nowMs: 1000);
        Assert(chatCache.TryGetCached("Telegram", hB, out var hit, nowMs: 2000) && hit!.Lang == "zh-CN", "Fuzzy cache hit (dist 1)");
        ulong hFar = ~hA;
        Assert(!chatCache.TryGetCached("Telegram", hFar, out _, nowMs: 2000), "Cache miss (dist 64)");

        // Gemini Vision preferred when Gemini key present
        handler.Mode = "ok";
        var sGemVis = new AppSettings { GroqApiKey = "gsk_vis", GeminiApiKey = "AIzaVis", Engine = "auto" };
        var gemVis = await engine.DetectChatContextFromImageAsync(sGemVis, "AAAA");
        Assert(gemVis.Ok && gemVis.Engine == "gemini" && gemVis.DetectedLang == "zh-CN", "Gemini Vision preferred");

        // Groq Vision fallback when no Gemini key
        var sGroqVis = new AppSettings { GroqApiKey = "gsk_vis_only", GeminiApiKey = "", Engine = "auto" };
        var groqVis = await engine.DetectChatContextFromImageAsync(sGroqVis, "AAAA");
        Assert(groqVis.Ok && groqVis.Engine == "groq" && groqVis.DetectedLang == "zh-CN", "Groq Vision fallback");

        // Single-call Vision + Translate (foreign zh-CN & Vietnamese skip)
        var vOutZh = await engine.TranslateOutgoingWithVisionAsync(sGroqVis, "Xin chào, cảm ơn!", "AAAA", "casual", "auto");
        Assert(vOutZh.Ok && !vOutZh.SkipAsVietnamese && vOutZh.DetectedChatLang == "zh-CN" && vOutZh.Best.Contains("你好"), "Vision+Translate zh-CN");

        handler.Mode = "vision_vi";
        var vOutVi = await engine.TranslateOutgoingWithVisionAsync(sGroqVis, "Chào em", "AAAA", "casual", "auto");
        Assert(vOutVi.Ok && vOutVi.SkipAsVietnamese && vOutVi.DetectedChatLang == "vi" && vOutVi.Best == "Chào em", "Vision+Translate skips vi chat");

        // Embedded ICO header verification
        var icoPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\src\ViSendDesktop\Assets\visend.ico"));
        Assert(File.Exists(icoPath), "visend.ico exists at " + icoPath);
        var icoBytes = File.ReadAllBytes(icoPath);
        Assert(icoBytes.Length > 1000 && icoBytes[0] == 0x00 && icoBytes[1] == 0x00 && icoBytes[2] == 0x01 && icoBytes[3] == 0x00, "Valid ICO header");
        Console.WriteLine("   OK");

        Console.WriteLine("\nALL VISEND DESKTOP TESTS PASSED!");
        return 0;
    }
}
