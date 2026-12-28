using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.Core;

public sealed class CachedChatContext
{
    public string ProcessName { get; set; } = string.Empty;
    public ulong HeaderHash { get; set; }
    public string Lang { get; set; } = "auto";
    public string ChatName { get; set; } = string.Empty;
    public string LastIncoming { get; set; } = string.Empty;
    public long IncomingAtMs { get; set; }

    public string RecentReply(string targetCode, long? nowMs = null)
    {
        long age = (nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) - IncomingAtMs;
        return age is >= 0 and <= 300000 && (targetCode == "auto" || targetCode == Lang)
            ? LastIncoming : string.Empty;
    }
    public double Confidence { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class CachedOverlayEntry
{
    public string ProcessName { get; set; } = string.Empty;
    public ulong HeaderHash { get; set; }
    public ulong ContentHash { get; set; }
    public ulong StrokeHash { get; set; }
    public ulong DetailHash { get; set; }
    public ScreenOverlayResult Result { get; set; } = new();
    public Win32Interop.RECT CropRect { get; set; }
    public long UpdatedAtMs { get; set; }
}

public sealed class ChatContextDetector
{
    public BubbleTranslationCache Bubbles { get; } = new();
    private const int MaxEntries = 40;
    private const int MaxOverlayEntries = 35;
    private const long TtlMs = 30L * 60L * 1000L; // 30 minutes
    private const int MaxHammingDistance = 4;
    private const int MaxOverlayHammingDistance = 3;

    private readonly object _lock = new();
    private readonly List<CachedChatContext> _entries = new();
    private readonly List<CachedOverlayEntry> _overlays = new();

    public bool TryGetCached(string? processName, ulong headerHash, out CachedChatContext? entry, long? nowMs = null)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(processName) || headerHash == 0UL) return false;

        long now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_lock)
        {
            _entries.RemoveAll(e => now - e.UpdatedAtMs > TtlMs);

            CachedChatContext? best = null;
            int bestDist = MaxHammingDistance + 1;

            foreach (var e in _entries)
            {
                if (!e.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase)) continue;
                int dist = ScreenChatCapture.HammingDistance(e.HeaderHash, headerHash);
                if (dist <= MaxHammingDistance && dist < bestDist)
                {
                    bestDist = dist;
                    best = e;
                }
            }

            if (best != null)
            {
                entry = best;
                return true;
            }
        }
        return false;
    }

    public void Record(
        string? processName,
        ulong headerHash,
        string lang,
        string? chatName = null,
        string? lastIncoming = null,
        double confidence = 0.85,
        long? nowMs = null)
    {
        if (string.IsNullOrWhiteSpace(processName) || headerHash == 0UL) return;
        var normLang = LanguageDetector.NormalizeLangCode(lang);
        if (normLang == "auto") return;

        long now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_lock)
        {
            var existing = _entries.FirstOrDefault(e =>
                e.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase) &&
                ScreenChatCapture.HammingDistance(e.HeaderHash, headerHash) <= MaxHammingDistance);

            if (existing != null)
            {
                existing.HeaderHash = headerHash;
                if (existing.Lang != normLang || (!string.IsNullOrWhiteSpace(chatName) && existing.ChatName != chatName.Trim()))
                    existing.LastIncoming = "";
                existing.Lang = normLang;
                if (!string.IsNullOrWhiteSpace(chatName)) existing.ChatName = chatName.Trim();
                if (lastIncoming != null)
                {
                    existing.LastIncoming = lastIncoming.Trim();
                    existing.IncomingAtMs = now;
                }
                existing.Confidence = confidence;
                existing.UpdatedAtMs = now;
            }
            else
            {
                _entries.Add(new CachedChatContext
                {
                    ProcessName = processName.Trim(),
                    HeaderHash = headerHash,
                    Lang = normLang,
                    ChatName = chatName?.Trim() ?? string.Empty,
                    LastIncoming = lastIncoming?.Trim() ?? string.Empty,
                    IncomingAtMs = now,
                    Confidence = confidence,
                    UpdatedAtMs = now
                });

                if (_entries.Count > MaxEntries)
                {
                    _entries.RemoveAt(0);
                }
            }
        }
    }

    public async Task<CachedChatContext?> DetectOrFetchAsync(
        TranslationEngine engine,
        AppSettings settings,
        ActiveWindowInfo window,
        ulong headerHash,
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        if (window.Hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(window.ProcessName)) return null;

        if (!forceRefresh && headerHash != 0UL && TryGetCached(window.ProcessName, headerHash, out var cached) && cached != null)
        {
            return cached;
        }

        // 1. Try 0-API-call UI Automation text scan (works for Discord/Slack/WinUI apps)
        if (!forceRefresh)
        {
            var uiaText = ScreenChatCapture.TryReadUiaChatText(window.Hwnd, window.ProcessName);
            if (!string.IsNullOrWhiteSpace(uiaText))
            {
                var (lang, conf) = LanguageDetector.DetectLanguage(uiaText);
                if (lang != "auto" && conf >= 0.72)
                {
                    Record(window.ProcessName, headerHash, lang, window.Title, uiaText.Substring(0, Math.Min(120, uiaText.Length)), conf);
                    TryGetCached(window.ProcessName, headerHash, out var saved);
                    return saved;
                }
            }
        }

        // 2. Fallback to fast multimodal Vision AI on cropped center chat pane (handles Telegram Desktop Qt6!)
        bool hasAi = TranslationEngine.ParseApiKeys(settings.GroqApiKey).Count > 0 ||
                     TranslationEngine.ParseApiKeys(settings.GeminiApiKey).Count > 0;
        if (!hasAi || settings.Engine.Equals("google", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var jpegB64 = ScreenChatCapture.CaptureChatPaneJpegBase64(window.Hwnd);
        if (string.IsNullOrWhiteSpace(jpegB64)) return null;

        var vision = await engine.DetectChatContextFromImageAsync(settings, jpegB64, ct);
        if (!vision.Ok || vision.DetectedLang == "auto") return null;

        Record(window.ProcessName, headerHash, vision.DetectedLang, vision.ChatName, vision.LastIncoming, vision.Confidence);
        return new CachedChatContext
        {
            ProcessName = window.ProcessName,
            HeaderHash = headerHash,
            Lang = vision.DetectedLang,
            ChatName = vision.ChatName,
            LastIncoming = vision.LastIncoming,
            Confidence = vision.Confidence,
            UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };
    }

    public bool TryGetOverlay(
        string? processName,
        ulong contentHash,
        ulong headerHash,
        Win32Interop.RECT cropRect,
        out CachedOverlayEntry? entry,
        long? nowMs = null,
        ulong detailHash = 0UL, ulong strokeHash = 0UL)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(processName) || contentHash == 0UL) return false;

        long now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_lock)
        {
            _overlays.RemoveAll(e => now - e.UpdatedAtMs > TtlMs);

            CachedOverlayEntry? best = null;
            int bestDist = int.MaxValue;
            foreach (var e in _overlays)
            {
                if (!e.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase)) continue;
                if (e.StrokeHash != strokeHash || !MatchesPane(e, headerHash, cropRect)) continue;
                int contentDist = ScreenChatCapture.HammingDistance(e.ContentHash, contentHash);
                if (contentDist > 4) continue;
                int detailDist = (detailHash != 0UL && e.DetailHash != 0UL)
                    ? ScreenChatCapture.HammingDistance(e.DetailHash, detailHash)
                    : 0;
                if (detailDist > 4) continue;

                int totalDist = contentDist + detailDist;
                if (totalDist < bestDist)
                {
                    bestDist = totalDist;
                    best = e;
                }
            }
            if (best != null)
            {
                entry = best;
                return true;
            }
        }
        return false;
    }

    private static bool MatchesPane(CachedOverlayEntry entry, ulong headerHash, Win32Interop.RECT crop) =>
        ScreenChatCapture.HammingDistance(entry.HeaderHash, headerHash) <= 5 &&
        Math.Abs(entry.CropRect.Width - crop.Width) <= 6 &&
        Math.Abs(entry.CropRect.Height - crop.Height) <= 6;

    public void RecordOverlay(
        string? processName,
        ulong headerHash,
        ulong contentHash,
        ScreenOverlayResult result,
        Win32Interop.RECT cropRect,
        long? nowMs = null,
        ulong detailHash = 0UL, ulong strokeHash = 0UL)
    {
        if (string.IsNullOrWhiteSpace(processName) || contentHash == 0UL || result == null) return;
        long now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        lock (_lock)
        {
            var existing = _overlays.FirstOrDefault(e =>
                e.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase) &&
                e.StrokeHash == strokeHash && MatchesPane(e, headerHash, cropRect) &&
                ScreenChatCapture.HammingDistance(e.ContentHash, contentHash) <= MaxOverlayHammingDistance &&
                (detailHash == 0UL || e.DetailHash == 0UL || ScreenChatCapture.HammingDistance(e.DetailHash, detailHash) <= 4));

            if (existing != null)
            {
                existing.HeaderHash = headerHash;
                existing.ContentHash = contentHash;
                existing.DetailHash = detailHash;
                existing.Result = result;
                existing.CropRect = cropRect;
                existing.UpdatedAtMs = now;
            }
            else
            {
                _overlays.Add(new CachedOverlayEntry
                {
                    ProcessName = processName.Trim(),
                    HeaderHash = headerHash,
                    ContentHash = contentHash,
                    DetailHash = detailHash,
                    StrokeHash = strokeHash,
                    Result = result,
                    CropRect = cropRect,
                    UpdatedAtMs = now
                });
                if (_overlays.Count > MaxOverlayEntries)
                {
                    _overlays.RemoveAt(0);
                }
            }
        }
    }

    public void ClearOverlays()
    {
        lock (_lock)
        {
            _overlays.Clear();
            Bubbles.Clear();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
            _overlays.Clear();
            Bubbles.Clear();
        }
    }
}
