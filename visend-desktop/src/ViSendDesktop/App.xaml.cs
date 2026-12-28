using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using ViSendDesktop.Core;
using ViSendDesktop.Models;
using ViSendDesktop.Native;
using ViSendDesktop.UI;

namespace ViSendDesktop;

public partial class App : Application
{
    private const string MutexName = @"Global\ViSendDesktop_SingleInstance_v1";

    private Mutex? _instanceMutex;
    private SettingsStore _store = null!;
    private AppSettings _settings = null!;
    private TranslationEngine _engine = null!;
    private ChatContextDetector _chatDetector = null!;
    private HotkeyService _hotkeys = null!;
    private AutoEnterHook _autoEnterHook = null!;

    private FloatingDockWindow _dockWindow = null!;
    private OverlayWindow _overlayWindow = null!;
    private StudioWindow _studioWindow = null!;
    private QuickPopupWindow _popupWindow = null!;
    private SettingsWindow? _settingsWindow;

    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _overlayMenuItem;
    private WinForms.ToolStripMenuItem? _autoEnterMenuItem;
    private WinForms.ToolStripMenuItem? _dockMenuItem;
    private Drawing.Icon? _trayDrawingIcon;

    private HwndSource? _clipListenerSource;
    private long _ignoreClipboardUntilMs;

    private DispatcherTimer? _fgTrackerTimer;
    private DispatcherTimer? _chatScanDebounceTimer;
    private CancellationTokenSource? _chatScanCts;
    private ActiveWindowInfo _lastExternalWindow = new();
    private ulong _lastHeaderHash;
    private ulong _lastContentHash;
    private ulong _lastDetailHash;
    private ulong _previousSample;
    private ulong _lastStrokeHash;
    private ulong _previousStrokes;
    private int _restoredCount;
    private int _missingCount;
    private (ulong Content, ulong Detail)? _visibleOverlaySample;
    private long _overlaySettlesAt;
    private Win32Interop.RECT _lastCropRect;
    private long _lastVisionScanAtMs;
    private bool _pendingForceScan;
    private long _lastOverlayErrorAtMs;
    private int _overlayFailures;
    private bool _retriedOmission;
    private string _scanStatus = "";
    private bool _isScanningChat;
    private string _resolvedAutoLang = "auto";
    private string _detectedChatName = string.Empty;
    private string _detectedLastIncoming = string.Empty;

    private string _lastAutoInsertedForeign = string.Empty;
    private readonly SemaphoreSlim _actionLock = new(1, 1);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "ViSend Desktop đang chạy ở khay hệ thống (góc phải dưới thanh Taskbar).",
                "ViSend Desktop",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _store = new SettingsStore();
        _settings = _store.Load();
        _engine = new TranslationEngine();
        _chatDetector = new ChatContextDetector();

        _overlayWindow = new OverlayWindow();

        _popupWindow = new QuickPopupWindow();
        _popupWindow.ReplyWithStudioRequested += foreign => OpenStudio(replyContext: foreign);

        _studioWindow = new StudioWindow(_engine, _store, _settings);
        _studioWindow.SettingsUpdated += SyncAllUiState;
        _studioWindow.PronounChanged += () =>
        {
            InvalidateScan();
            _chatDetector.ClearOverlays();
            _overlayWindow.ClearAndHide();
            _lastContentHash = 0;
        };
        _studioWindow.ToastRequested += (title, sub, isErr) => _popupWindow.ShowToast(title, sub, isErr);

        _dockWindow = new FloatingDockWindow();
        _dockWindow.OpenStudioRequested += () => OpenStudio();
        _dockWindow.ToggleOverlayRequested += ToggleOverlayMode;
        _dockWindow.CaptureRequested += CopyTranslatedChat;
        _overlayWindow.Toggled += () =>
        {
            _visibleOverlaySample = null;
            _overlaySettlesAt = Environment.TickCount64 + 100;
        };
        _dockWindow.ToggleAutoEnterRequested += ToggleAutoEnterMode;
        _dockWindow.OpenSettingsRequested += OpenSettings;
        _dockWindow.ExplainSelectionRequested += () => _ = HandleExplainSelectionAsync();
        _dockWindow.RescanChatRequested += RequestManualRefresh;
        _dockWindow.TargetLangSelected += code =>
        {
            var proc = _lastExternalWindow.ProcessName;
            SettingsStore.SetAppTargetLang(_settings, proc, code);
            _store.Save(_settings);

            if (code == "auto")
            {
                _resolvedAutoLang = "auto";
                SyncAllUiState();
                _popupWindow.ShowToast(
                    $"🤖 Đã bật Tự động nhận diện ({(string.IsNullOrEmpty(proc) ? "Mặc định" : proc)})",
                    "Đang quét & dịch đoạn chat hiện tại...",
                    false,
                    1800);
                _ = TriggerActiveChatRefreshAsync(forceRefresh: true);
            }
            else
            {
                _resolvedAutoLang = code;
                SyncAllUiState();
                _popupWindow.ShowToast(
                    $"✓ Đã khóa ngôn ngữ ({(string.IsNullOrEmpty(proc) ? "Mặc định" : proc)}) → {LanguageDetector.GetTargetLanguage(code).ShortLabel}",
                    null,
                    false,
                    1600);
            }
        };
        _dockWindow.HideDockRequested += () =>
        {
            _settings.ShowFloatingDock = false;
            _store.Save(_settings);
            _dockWindow.Hide();
            SyncTrayChecks();
        };
        _dockWindow.ExitRequested += ShutdownApp;
        _dockWindow.PositionChanged += (left, top) =>
        {
            _settings.DockLeft = left;
            _settings.DockTop = top;
            _store.Save(_settings);
        };

        SetupTrayIcon();
        SetupClipboardListener();

        _hotkeys = new HotkeyService();
        _hotkeys.HotkeyPressed += OnHotkeyPressed;
        _hotkeys.Initialize();

        _autoEnterHook = new AutoEnterHook(Dispatcher, () => _ = HandleWhitelistedAutoEnterAsync());
        _autoEnterHook.SetWhitelist(_settings.AutoEnterWhitelist);
        if (_settings.AutoEnterModeEnabled)
        {
            _autoEnterHook.Install();
        }

        _dockWindow.RestorePosition(_settings.DockLeft, _settings.DockTop);
        if (_settings.ShowFloatingDock)
        {
            _dockWindow.Show();
        }

        _chatScanDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        _chatScanDebounceTimer.Tick += (_, _) =>
        {
            _chatScanDebounceTimer.Stop();
            var force = _pendingForceScan;
            _pendingForceScan = false;
            _ = TriggerActiveChatRefreshAsync(force);
        };

        _fgTrackerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _fgTrackerTimer.Tick += (_, _) => TrackForegroundApp();
        _fgTrackerTimer.Start();

        SyncAllUiState();

        var hasGroq = TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count > 0;
        var hasGemini = TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count > 0;
        if (!hasGroq && !hasGemini)
        {
            _popupWindow.ShowToast(
                "ViSend Desktop v1.5.0 đã sẵn sàng!",
                "Thêm Groq/Gemini Key trong ⋯ → Cài đặt để bật dịch đè & tự nhận diện ngôn ngữ.",
                false,
                4200);
        }
        else
        {
            _popupWindow.ShowToast(
                "⚡ ViSend Desktop v1.5.0 đã khởi động",
                "👁 Dịch đè (Ctrl+Alt+T) · ⚡ Việt→Gửi (Alt+Enter) · ✍️ Soạn & Dịch (Ctrl+Shift+Y)",
                false,
                3200);
        }
    }

    private void SetupClipboardListener()
    {
        var p = new HwndSourceParameters("ViSendClipboardSink")
        {
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };
        _clipListenerSource = new HwndSource(p);
        _clipListenerSource.AddHook(ClipboardWndProc);
        Win32Interop.AddClipboardFormatListener(_clipListenerSource.Handle);
    }

    private IntPtr ClipboardWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_CLIPBOARDUPDATE)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (_settings.SyncLangFromClipboard && now >= _ignoreClipboardUntilMs && _actionLock.CurrentCount > 0)
            {
                Dispatcher.BeginInvoke(HandlePassiveClipboardUpdate);
            }
        }
        return IntPtr.Zero;
    }

    private void HandlePassiveClipboardUpdate()
    {
        if (_lastExternalWindow.Hwnd == IntPtr.Zero || Win32Interop.GetForegroundWindow() != _lastExternalWindow.Hwnd) return;
        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, _lastExternalWindow.ProcessName);
        if (configuredLang != "auto") return;

        var copied = ClipboardBridge.SafeGetClipboardText();
        if (string.IsNullOrWhiteSpace(copied) || copied.Length < 4 || copied.Length > 1200) return;

        var (lang, conf) = LanguageDetector.DetectLanguage(copied);
        if (lang is "auto" or "vi" || conf < 0.7) return;

        if (_lastHeaderHash == 0UL)
        {
            ScreenChatCapture.TryCaptureHeaderHash(_lastExternalWindow.Hwnd, out _lastHeaderHash);
        }

        _resolvedAutoLang = lang;
        // Passive clipboard text is a language hint, not necessarily a message.
        _chatDetector.Record(_lastExternalWindow.ProcessName, _lastHeaderHash, lang, _detectedChatName, null, conf);
        SyncAllUiState();
    }

    private void SuppressClipboardEventsFor(int ms = 700)
    {
        _ignoreClipboardUntilMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ms;
    }

    private bool IsWhitelistedChatApp(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        return _settings.AutoEnterWhitelist.Any(w =>
            !string.IsNullOrWhiteSpace(w) &&
            processName.Contains(w.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private void RequestManualRefresh()
    {
        // Let the context menu close before capturing foreground pixels.
        InvalidateScan();
        _overlayWindow.ClearAndHide();
        _chatDetector.ClearOverlays();
        QueueScan(300, force: true);
    }

    private void QueueScan(int delayMs = 750, bool force = false)
    {
        if (_chatScanDebounceTimer == null) return;
        _pendingForceScan |= force;
        _chatScanDebounceTimer.Stop();
        _chatScanDebounceTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
        _chatScanDebounceTimer.Start();
    }

    private void InvalidateScan()
    {
        _scanStatus = "";
        _retriedOmission = false;
        _pendingForceScan = false;
        _missingCount = _restoredCount = 0;
        _overlayFailures = 0;
        _chatScanDebounceTimer?.Stop();
        _chatScanCts?.Cancel();
    }

    private void ShowTranslations(Win32Interop.RECT crop, System.Collections.Generic.List<OverlayBubbleItem> items, IntPtr hwnd)
    {
        _visibleOverlaySample = null;
        _overlaySettlesAt = Environment.TickCount64 + 100;
        _overlayWindow.RenderOverlay(crop, items, Win32Interop.GetWindowDpiScale(hwnd));
    }

    private readonly string _selfName = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "ViSendDesktop";

    private void TrackForegroundApp()
    {
        var info = Win32Interop.GetActiveWindowInfo();
        if (info.Hwnd == IntPtr.Zero)
        {
            _overlayWindow.ClearAndHide();
            _lastContentHash = 0;
            return;
        }

        if (string.Equals(info.ProcessName, _selfName, StringComparison.OrdinalIgnoreCase))
        {
            // Keep overlay alive only if Studio/Settings temporarily focused over our chat
            if (_lastExternalWindow.Hwnd == IntPtr.Zero ||
                !Win32Interop.IsWindowVisible(_lastExternalWindow.Hwnd) ||
                Win32Interop.IsWindowMinimized(_lastExternalWindow.Hwnd))
            {
                _overlayWindow.ClearAndHide();
                _lastContentHash = 0;
            }
            return;
        }

        bool windowChanged = info.Hwnd != _lastExternalWindow.Hwnd ||
                             !string.Equals(info.ProcessName, _lastExternalWindow.ProcessName, StringComparison.OrdinalIgnoreCase);

        if (windowChanged)
        {
            _overlayWindow.ClearAndHide();
            InvalidateScan();
            _lastExternalWindow = info;
            _lastHeaderHash = 0UL;
            _lastContentHash = 0UL;
            _lastCropRect = default;
            _detectedChatName = string.Empty;
            _detectedLastIncoming = string.Empty;
        }

        if (!_settings.Enabled || (!_settings.LiveOverlayEnabled && !_settings.AutoDetectOnChatSwitch) ||
            !IsWhitelistedChatApp(info.ProcessName) ||
            !Win32Interop.IsWindowVisible(info.Hwnd) ||
            Win32Interop.IsWindowMinimized(info.Hwnd))
        {
            _overlayWindow.ClearAndHide();
            _lastContentHash = 0;
            if (windowChanged)
            {
                var cfg = SettingsStore.GetEffectiveTargetLang(_settings, info.ProcessName);
                _resolvedAutoLang = cfg == "auto" ? "auto" : cfg;
                SyncAllUiState();
            }
            return;
        }

        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, info.ProcessName);
        if (!ScreenChatCapture.TryCapturePaneHashes(info.Hwnd, out var headerHash, out var contentHash, out var cropRect, out var detailHash, out var strokes,
                info.ProcessName.Equals("Telegram", StringComparison.OrdinalIgnoreCase)))
        {
            _overlayWindow.ClearAndHide();
            _lastContentHash = 0;
            if (windowChanged) SyncAllUiState();
            return;
        }

        bool sizeChanged = _lastCropRect.Width > 0 &&
                           (Math.Abs(cropRect.Width - _lastCropRect.Width) > 6 ||
                            Math.Abs(cropRect.Height - _lastCropRect.Height) > 6);
        bool moved = cropRect.Left != _lastCropRect.Left || cropRect.Top != _lastCropRect.Top;

        if (!sizeChanged && moved)
        {
            _overlayWindow.UpdateWindowPosition(cropRect, Win32Interop.GetWindowDpiScale(info.Hwnd));
            _lastCropRect = cropRect;
        }

        bool headerChanged = _lastHeaderHash == 0UL ||
                             ScreenChatCapture.HammingDistance(_lastHeaderHash, headerHash) > 5;
        // Fallback only when WDA_EXCLUDEFROMCAPTURE is unsupported on an older OS build.
        if (_overlayWindow.IsVisible && !_overlayWindow.ExcludeFromCaptureSupported)
        {
            if (!headerChanged && !sizeChanged && !windowChanged && !moved && _lastContentHash != 0)
            {
                if (Environment.TickCount64 < _overlaySettlesAt) return;
                _visibleOverlaySample ??= (contentHash, detailHash);
                var sample = _visibleOverlaySample.Value;
                bool changed = ScreenChatCapture.HammingDistance(sample.Content, contentHash) > 4 ||
                               (ScreenChatCapture.HammingDistance(sample.Detail, detailHash) > 3 &&
                                ScreenChatCapture.HammingDistance(_previousSample, detailHash) <= 1);
                _previousSample = detailHash;
                if (!changed) return;
            }
            _overlayWindow.ClearAndHide();
            _lastContentHash = 0;
            return;
        }

        bool majorContentChanged = _lastContentHash == 0UL ||
                                   ScreenChatCapture.HammingDistance(_lastContentHash, contentHash) > 4;
        bool structureDiff = _lastDetailHash != 0UL &&
                             ScreenChatCapture.HammingDistance(_lastDetailHash, detailHash) > 3;
        bool stableEdit = structureDiff && ScreenChatCapture.HammingDistance(_previousSample, detailHash) <= 1;
        _previousSample = detailHash;
        bool stableStrokes = _lastStrokeHash != strokes && _previousStrokes == strokes;
        _previousStrokes = strokes;
        bool contentChanged = majorContentChanged || stableEdit || stableStrokes;

        if (windowChanged || headerChanged || contentChanged || sizeChanged)
        {
            bool keepManualRequest = _pendingForceScan && !windowChanged;
            InvalidateScan();
            _overlayWindow.ClearAndHide();
            _lastStrokeHash = strokes;
            _lastHeaderHash = headerHash;
            _lastContentHash = contentHash;
            _lastDetailHash = detailHash;
            _lastCropRect = cropRect;

            // 1. Check overlay cache (0 API calls!)
            if (!keepManualRequest && _chatDetector.TryGetOverlay(info.ProcessName, contentHash, headerHash, cropRect,
                    out var cachedOverlay, detailHash: detailHash, strokeHash: strokes) && cachedOverlay != null)
            {
                _restoredCount = cachedOverlay.Result.Items.Count;
                if (!string.IsNullOrWhiteSpace(cachedOverlay.Result.DetectedLang) &&
                    cachedOverlay.Result.DetectedLang != "auto")
                {
                    _resolvedAutoLang = cachedOverlay.Result.DetectedLang;
                    _detectedChatName = cachedOverlay.Result.ChatName;
                    _detectedLastIncoming = cachedOverlay.Result.LastIncoming;
                }
                SyncAllUiState();

                if (_settings.LiveOverlayEnabled && _settings.Enabled &&
                    cachedOverlay.Result.Items.Count > 0)
                {
                    ShowTranslations(cropRect, cachedOverlay.Result.Items, info.Hwnd);
                }
                else
                {
                    _overlayWindow.ClearAndHide();
                }
                return;
            }

            // 2. Check header context cache so AUTO · ZH badge updates instantly
            if (configuredLang == "auto" &&
                _chatDetector.TryGetCached(info.ProcessName, headerHash, out var cachedCtx) && cachedCtx != null)
            {
                _resolvedAutoLang = cachedCtx.Lang;
                _detectedChatName = cachedCtx.ChatName;
                _detectedLastIncoming = cachedCtx.LastIncoming;
            }
            else if (headerChanged || windowChanged)
            {
                _resolvedAutoLang = configuredLang == "auto" ? "auto" : configuredLang;
                _detectedChatName = string.Empty;
                _detectedLastIncoming = string.Empty;
            }

            SyncAllUiState();

            // 3. Schedule debounced Vision call (live overlay if enabled, else language detect only)
            if (keepManualRequest || (_settings.LiveOverlayEnabled && _settings.AutoOverlayOnChatSwitch) ||
                (configuredLang == "auto" && _settings.AutoDetectOnChatSwitch))
            {
                // Wait through one tracker interval to avoid encoding frames mid-scroll.
                QueueScan(_settings.LiveOverlayEnabled ? 245 : 750, keepManualRequest);
            }
        }
    }

    private Task TriggerActiveChatRefreshAsync(bool forceRefresh)
    {
        if (_settings.LiveOverlayEnabled && IsWhitelistedChatApp(_lastExternalWindow.ProcessName))
        {
            return TriggerLiveOverlayTranslateAsync(forceRefresh);
        }
        return TriggerChatScanOnlyAsync(forceRefresh);
    }

    private async Task TriggerLiveOverlayTranslateAsync(bool forceRefresh)
    {
        if (!_settings.Enabled || !_settings.LiveOverlayEnabled) return;
        var win = _lastExternalWindow;
        if (win.Hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(win.ProcessName)) return;
        if (!Win32Interop.IsWindowVisible(win.Hwnd) || Win32Interop.IsWindowMinimized(win.Hwnd)) return;

        bool hasAi = TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count > 0 ||
                     TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count > 0;
        if (!hasAi || _settings.Engine.Equals("google", StringComparison.OrdinalIgnoreCase))
        {
            if (forceRefresh)
            {
                _popupWindow.ShowToast("⚠️ Cần Groq hoặc Gemini Key", "Dịch đè trực tiếp trên màn hình cần Vision AI Key (bấm ⋯ → Cài đặt).", true, 3000);
            }
            return;
        }

        // Always retain the latest request while the previous call unwinds or cools down.
        if (Win32Interop.GetForegroundWindow() != win.Hwnd)
        {
            _lastContentHash = 0;
            return;
        }
        if (_isScanningChat)
        {
            QueueScan(120, forceRefresh);
            return;
        }
        _chatScanDebounceTimer?.Stop();
        _pendingForceScan = false;
        _chatScanCts?.Dispose();
        _chatScanCts = new CancellationTokenSource();
        var ct = _chatScanCts.Token;

        _isScanningChat = true;
        try
        {
            if (!_overlayWindow.ExcludeFromCaptureSupported && _overlayWindow.IsVisible)
            {
                _overlayWindow.Hide();
                await Task.Delay(80, ct);
            }

            if (Win32Interop.GetForegroundWindow() != win.Hwnd) return;
            var pane = ScreenChatCapture.CaptureChatPaneForOverlay(win.Hwnd, _chatDetector.Bubbles, win.ProcessName, forceRefresh);
            if (pane == null)
            {
                ReportOverlayFailure("Hãy mở cửa sổ chat và để vùng tin nhắn hiện trên màn hình.", forceRefresh);
                return;
            }

            _lastHeaderHash = pane.HeaderHash;
            _lastContentHash = pane.ContentHash;
            _lastDetailHash = pane.DetailHash;
            _lastCropRect = pane.CropScreenRect;
            _lastStrokeHash = _previousStrokes = pane.StrokeHash;
            _previousSample = pane.DetailHash;

            _scanStatus = "";
            if (pane.TextOnly && pane.Bands.Count == 0)
            {
                _scanStatus = "Chưa thấy chữ";
                _overlayWindow.ClearAndHide();
                if (forceRefresh)
                    _popupWindow.ShowToast("Chưa tìm thấy tin nhắn chữ", "ViSend bỏ qua ảnh và sticker. Hãy thử cuộn để thấy trọn tin.", false, 2600);
                return;
            }

            var batch = pane.Batch;
            _restoredCount = batch?.Restored.Count ?? 0;
            _missingCount = batch?.Missing.Count ?? 0;
            if (batch != null && (batch.Complete || (_restoredCount > 0 && _overlayWindow.ExcludeFromCaptureSupported)))
            {
                BubbleSnapper.ApplyIndexedBands(batch.Restored, pane.Bands, pane.Width, pane.Height,
                    pane.CanvasR, pane.CanvasG, pane.CanvasB);
                ShowTranslations(pane.CropScreenRect, batch.Restored, win.Hwnd);
                if (batch.Complete)
                {
                    if (batch.Restored.Count == 0) _scanStatus = "Không cần dịch";
                    return;
                }
            }

            // Local hits never wait behind the network throttle. Delay only a fresh AI call.
            SyncAllUiState();
            if (!forceRefresh)
            {
                long wait = Math.Max(375, 2500 - (Environment.TickCount64 - _lastVisionScanAtMs));
                await Task.Delay((int)wait, ct);
                if (!IsCurrentPane(win.Hwnd, pane, out _))
                {
                    _lastContentHash = 0;
                    return;
                }
            }
            _lastVisionScanAtMs = Environment.TickCount64;
            var pronoun = SettingsStore.GetEffectivePronoun(_settings, win.ProcessName);
            var res = batch != null
                ? await _engine.TranslateScreenChatIndexedAsync(_settings, pane.AnnotatedJpegBase64, batch.Missing.Count, ct, pronoun)
                : await _engine.TranslateScreenChatAsync(_settings, pane.JpegBase64, ct, pronoun);
            if (ct.IsCancellationRequested || _lastExternalWindow.Hwnd != win.Hwnd) return;
            if (!IsCurrentPane(win.Hwnd, pane, out var bounds))
            {
                _lastContentHash = 0;
                return;
            }
            if (!res.Ok)
            {
                ReportOverlayFailure(res.Error?.StartsWith("AI ") == true || res.Error?.StartsWith("Hãy kiểm tra") == true
                    ? res.Error : "Kiểm tra kết nối hoặc API, rồi chọn Dịch lại màn hình chat ngay.", forceRefresh);
                return;
            }
            _overlayFailures = 0;

            if (!string.IsNullOrWhiteSpace(res.DetectedLang) && res.DetectedLang != "auto")
            {
                _resolvedAutoLang = res.DetectedLang;
                _detectedChatName = res.ChatName;
                _detectedLastIncoming = res.LastIncoming;
                _chatDetector.Record(win.ProcessName, pane.HeaderHash, res.DetectedLang, res.ChatName, res.LastIncoming, 0.92);
            }

            if (pane.TextOnly)
                res.Items.RemoveAll(item => item.BandIndex < 0 || item.BandIndex >= batch!.Missing.Count);
            batch?.Merge(res);
            TranslationEngine.ApplyRecentHistoryMatches(res.Items, _settings.RecentHistory, pane.Bands, pane.Width);
            if (batch != null) _chatDetector.Bubbles.Record(batch, res);

            bool complete = batch == null || batch.Requests.All(request => res.SkippedIds.Contains(request.Index) ||
                res.Items.Any(item => item.BandIndex == request.Index));
            if (!complete && (!_retriedOmission || forceRefresh))
            {
                _retriedOmission = true;
                QueueScan(500);
            }
            else if (!complete)
                ReportOmittedTranslation();
            if (res.Items.Count == 0)
            {
                _overlayWindow.ClearAndHide();
                if (!complete) return;
                _scanStatus = "Không cần dịch";
                if (forceRefresh)
                {
                    _popupWindow.ShowToast(
                        res.DetectedLang == "vi" ? "ℹ️ Đoạn chat này đang là tiếng Việt" : "ℹ️ Không thấy tin nhắn ngoại ngữ nào",
                        null, false, 2000);
                }
                return;
            }

            if (batch != null)
            {
                BubbleSnapper.ApplyIndexedBands(
                    res.Items,
                    pane.Bands,
                    pane.Width,
                    pane.Height,
                    pane.CanvasR,
                    pane.CanvasG,
                    pane.CanvasB);
            }
            else
            {
                BubbleSnapper.SnapItemsToBands(
                    res.Items,
                    pane.Bands,
                    pane.Width,
                    pane.Height,
                    pane.CanvasR,
                    pane.CanvasG,
                    pane.CanvasB);
            }

            // Never let an incomplete reply suppress retries for an omitted bubble.
            if (complete)
            {
                _chatDetector.RecordOverlay(win.ProcessName, pane.HeaderHash, pane.ContentHash, res,
                    pane.CropScreenRect, detailHash: pane.DetailHash, strokeHash: pane.StrokeHash);
            }

            if (_settings.LiveOverlayEnabled && _settings.Enabled)
                ShowTranslations(bounds, res.Items, win.Hwnd);
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer scroll/switch
        }
        finally
        {
            _isScanningChat = false;
            _missingCount = 0;
            SyncAllUiState();
        }
    }

    private static bool IsCurrentPane(IntPtr hwnd, CapturedChatPane pane, out Win32Interop.RECT bounds)
    {
        bounds = default;
        return Win32Interop.GetForegroundWindow() == hwnd &&
            ScreenChatCapture.TryCapturePaneHashes(hwnd, out var hdr, out var body, out bounds, out var detail, out var strokes, pane.TextOnly) &&
            ScreenChatCapture.HammingDistance(hdr, pane.HeaderHash) <= 5 &&
            ScreenChatCapture.HammingDistance(body, pane.ContentHash) <= 4 &&
            ScreenChatCapture.HammingDistance(detail, pane.DetailHash) <= 3 &&
            strokes == pane.StrokeHash &&
            Math.Abs(bounds.Width - pane.Width) <= 6 && Math.Abs(bounds.Height - pane.Height) <= 6;
    }

    private void ReportOmittedTranslation()
    {
        _scanStatus = "Còn tin thiếu";
        long now = Environment.TickCount64;
        if (_lastOverlayErrorAtMs != 0 && now - _lastOverlayErrorAtMs < 60000) return;
        _lastOverlayErrorAtMs = now;
        _popupWindow.ShowToast("Còn tin chưa dịch được", "Chọn ⋯ → Dịch lại màn hình chat ngay để thử lại.", false, 2400);
    }

    private void ReportOverlayFailure(string message, bool forceRefresh)
    {
        _scanStatus = "Lỗi dịch";
        if (++_overlayFailures == 1 && !forceRefresh)
        {
            QueueScan(3500);
            return;
        }
        var now = Environment.TickCount64;
        if (forceRefresh || _lastOverlayErrorAtMs == 0 || now - _lastOverlayErrorAtMs >= 60000)
        {
            _lastOverlayErrorAtMs = now;
            _popupWindow.ShowToast("Không dịch đè được", message, true, 3500);
        }
    }

    private async Task TriggerChatScanOnlyAsync(bool forceRefresh)
    {
        if (!_settings.Enabled) return;
        if (_isScanningChat)
        {
            QueueScan(200, forceRefresh);
            return;
        }
        var win = _lastExternalWindow;
        if (win.Hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(win.ProcessName)) return;

        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, win.ProcessName);
        if (configuredLang != "auto" && !forceRefresh) return;

        if (Win32Interop.GetForegroundWindow() != win.Hwnd) return;
        long now = Environment.TickCount64;
        if (!forceRefresh && now - _lastVisionScanAtMs < 3000)
        {
            QueueScan((int)(3000 - (now - _lastVisionScanAtMs)));
            return;
        }

        _chatScanCts?.Cancel();
        _chatScanCts?.Dispose();
        _chatScanCts = new CancellationTokenSource();
        var ct = _chatScanCts.Token;

        _isScanningChat = true;
        _lastVisionScanAtMs = now;
        SyncAllUiState();

        try
        {
            var detected = await _chatDetector.DetectOrFetchAsync(_engine, _settings, win, _lastHeaderHash, forceRefresh, ct);
            if (ct.IsCancellationRequested || Win32Interop.GetForegroundWindow() != win.Hwnd) return;

            if (detected != null && detected.Lang != "auto")
            {
                _resolvedAutoLang = detected.Lang;
                _detectedChatName = detected.ChatName;
                _detectedLastIncoming = detected.LastIncoming;

                if (forceRefresh)
                {
                    _popupWindow.ShowToast(
                        $"✓ Đã nhận diện: {LanguageDetector.GetTargetLanguage(detected.Lang).ViName}",
                        string.IsNullOrWhiteSpace(detected.ChatName) ? null : $"Đoạn chat: {detected.ChatName}",
                        false,
                        2000);
                }
            }
        }
        finally
        {
            _isScanningChat = false;
            SyncAllUiState();
        }
    }

    private void ToggleOverlayMode()
    {
        _settings.LiveOverlayEnabled = !_settings.LiveOverlayEnabled;
        _settings.AutoOverlayOnChatSwitch = _settings.LiveOverlayEnabled;
        _store.Save(_settings);

        if (!_settings.LiveOverlayEnabled)
        {
            InvalidateScan();
            _overlayWindow.ClearAndHide();
            _popupWindow.ShowToast("👁 Dịch đè màn hình: ĐÃ TẮT", "Bấm Ctrl+Alt+T để bật lại bất cứ lúc nào.", false, 1800);
        }
        else
        {
            if (_settings.Engine == "google" || (TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count == 0 &&
                TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count == 0))
                _popupWindow.ShowToast("Dịch đè cần AI", "Chọn Groq hoặc Gemini và thêm API Key trong ⋯ → Cài đặt.", true, 3200);
            else
                _popupWindow.ShowToast("👁 Dịch đè đã bật", "Tự động dịch tin nhắn ngoại ngữ khi mở chat.", false, 2000);
            _lastContentHash = 0UL;
            TrackForegroundApp();
        }
        SyncAllUiState();
    }

    private void SyncAllUiState()
    {
        var proc = _lastExternalWindow.ProcessName;
        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, proc);
        var resolvedLang = configuredLang == "auto" ? _resolvedAutoLang : configuredLang;
        bool hasAi = TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count > 0 ||
                     TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count > 0;

        _dockWindow.UpdateState(
            configuredLang,
            resolvedLang,
            _detectedChatName,
            proc,
            _settings.LiveOverlayEnabled,
            _settings.AutoEnterModeEnabled,
            _settings.Enabled,
            hasAi && _settings.Engine != "google",
            _isScanningChat, _restoredCount, _missingCount, _scanStatus);
        SyncTrayChecks();
    }

    private void SyncTrayChecks()
    {
        if (_overlayMenuItem != null) _overlayMenuItem.Checked = _settings.LiveOverlayEnabled;
        if (_autoEnterMenuItem != null) _autoEnterMenuItem.Checked = _settings.AutoEnterModeEnabled;
        if (_dockMenuItem != null) _dockMenuItem.Checked = _settings.ShowFloatingDock;
    }

    private void CopyTranslatedChat()
    {
        var win = _lastExternalWindow;
        bool active() => win.Hwnd != IntPtr.Zero && win.Hwnd == Win32Interop.GetForegroundWindow() &&
            _overlayWindow.IsVisible && IsWhitelistedChatApp(win.ProcessName);
        if (!active() || !ScreenChatCapture.TryCapturePaneHashes(win.Hwnd, out var header, out _, out var crop,
                out _, out var strokes, win.ProcessName.Equals("Telegram", StringComparison.OrdinalIgnoreCase)) ||
            !crop.Equals(_lastCropRect) || ScreenChatCapture.HammingDistance(header, _lastHeaderHash) > 5 ||
            (_overlayWindow.ExcludeFromCaptureSupported && _lastStrokeHash != strokes))
        {
            _popupWindow.ShowToast("Chưa chụp vùng chat", "Mở cửa sổ chat, chờ bản dịch hiện rồi bấm Chụp.", false, 2500);
            return;
        }
        try
        {
            using var image = _overlayWindow.CaptureVisibleChat(crop);
            if (!active()) return;
            SuppressClipboardEventsFor(900);
            WinForms.Clipboard.SetDataObject(image, true, 5, 60);
            _popupWindow.ShowToast("Đã sao chép ảnh vùng chat", "Nhấn Ctrl+V để dán. Ảnh có cả tệp đính kèm đang hiện.", false, 2600);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or
            System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
        {
            _popupWindow.ShowToast("Chưa sao chép được ảnh", "Đợi một chút rồi bấm Chụp lần nữa.", true, 2400);
        }
    }

    private void OnHotkeyPressed(int id)
    {
        TrackForegroundApp();
        switch (id)
        {
            case HotkeyService.HOTKEY_TRANSLATE_SEND:
                _ = HandleFocusedInputTranslateAsync(pressEnterAfter: _settings.AutoSendOnAltEnter);
                break;
            case HotkeyService.HOTKEY_TRANSLATE_INSERT:
                _ = HandleFocusedInputTranslateAsync(pressEnterAfter: false);
                break;
            case HotkeyService.HOTKEY_TOGGLE_STUDIO:
                ToggleStudio();
                break;
            case HotkeyService.HOTKEY_EXPLAIN_SELECTION:
                _ = HandleExplainSelectionAsync();
                break;
            case HotkeyService.HOTKEY_TOGGLE_AUTO_ENTER:
                ToggleAutoEnterMode();
                break;
            case HotkeyService.HOTKEY_CAPTURE_CHAT:
                CopyTranslatedChat();
                break;
            case HotkeyService.HOTKEY_TOGGLE_OVERLAY:
                ToggleOverlayMode();
                break;
        }
    }

    private CachedChatContext? GetCurrentCachedContext()
    {
        if (_lastExternalWindow.Hwnd == IntPtr.Zero || _lastHeaderHash == 0UL) return null;
        return _chatDetector.TryGetCached(_lastExternalWindow.ProcessName, _lastHeaderHash, out var cached)
            ? cached
            : null;
    }

    private void ToggleStudio()
    {
        TrackForegroundApp();
        if (_studioWindow.IsVisible)
        {
            _studioWindow.Hide();
        }
        else
        {
            _studioWindow.OpenAndFocus(_lastExternalWindow, detectedContext: GetCurrentCachedContext());
        }
    }

    private void OpenStudio(string? replyContext = null)
    {
        TrackForegroundApp();
        _studioWindow.OpenAndFocus(_lastExternalWindow, replyContext, GetCurrentCachedContext());
    }

    private void OpenSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_engine, _store, _settings);
            _settingsWindow.SettingsSaved += updated =>
            {
                _settings = updated;
                _autoEnterHook.SetWhitelist(updated.AutoEnterWhitelist);
                _studioWindow.SyncFromSettings(updated);
                InvalidateScan();
                _lastContentHash = 0;
                _chatDetector.ClearOverlays();
                if (!updated.LiveOverlayEnabled) _overlayWindow.ClearAndHide();
                if (updated.ShowFloatingDock) _dockWindow.Show();
                else _dockWindow.Hide();
                SyncAllUiState();
            };
        }
        else
        {
            _settingsWindow.LoadFromSettings(_settings);
        }

        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ToggleAutoEnterMode()
    {
        _settings.AutoEnterModeEnabled = !_settings.AutoEnterModeEnabled;
        if (_settings.AutoEnterModeEnabled)
        {
            _autoEnterHook.Install();
            _popupWindow.ShowToast(
                "⚡ Việt→Gửi Auto-Enter: BẬT",
                "Gõ tiếng Việt trong Telegram / Discord / WhatsApp rồi nhấn Enter là tự nhận diện & gửi!",
                false,
                2800);
        }
        else
        {
            _autoEnterHook.Uninstall();
            _popupWindow.ShowToast("⚡ Việt→Gửi Auto-Enter: ĐÃ TẮT", "Dùng Alt+Enter bất cứ lúc nào để dịch & gửi.", false, 2000);
        }
        _store.Save(_settings);
        SyncAllUiState();
    }

    private void ReportInterruptedInput() =>
        _popupWindow.ShowToast("Đã dừng thao tác", "Kiểm tra cửa sổ chat và nội dung ô nhập trước khi thử lại.", true, 2800);

    private async Task ForwardEnterAsync(IntPtr hwnd, ulong header)
    {
        if (!ClipboardBridge.IsCurrentTarget(hwnd, header) ||
            !Win32Interop.SendKeyInputs(Win32Interop.MakeKeyInput(0x27, false), Win32Interop.MakeKeyInput(0x27, true)))
        {
            ReportInterruptedInput();
            return;
        }
        await Task.Delay(15);
        if (!ClipboardBridge.SendRawEnter(hwnd, header)) ReportInterruptedInput();
        else _popupWindow.Hide();
    }

    private async Task HandleWhitelistedAutoEnterAsync()
    {
        if (!await _actionLock.WaitAsync(0)) return;
        _autoEnterHook.SetBusy(true);
        SuppressClipboardEventsFor(1200);
        try
        {
            var fg = Win32Interop.GetActiveWindowInfo();
            if (!IsWhitelistedChatApp(fg.ProcessName)) return;
            var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, fg.ProcessName);
            if (!ClipboardBridge.IsCurrentTarget(fg.Hwnd)) return;
            ScreenChatCapture.TryCaptureHeaderHash(fg.Hwnd, out var header);
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(fg.Hwnd, selectAll: true);
            if (!ClipboardBridge.IsCurrentTarget(fg.Hwnd, header))
            {
                ReportInterruptedInput();
                return;
            }

            if (!LanguageDetector.ShouldAutoTranslateText(captured.Text, configuredLang, _lastAutoInsertedForeign))
            {
                await ForwardEnterAsync(fg.Hwnd, header);
                return;
            }

            await TranslateCapturedAndPasteAsync(fg, captured, header, pressEnterAfter: true, isAutoEnter: true);
        }
        finally
        {
            SuppressClipboardEventsFor(600);
            _autoEnterHook.SetBusy(false);
            _actionLock.Release();
        }
    }

    private async Task HandleFocusedInputTranslateAsync(bool pressEnterAfter)
    {
        if (!await _actionLock.WaitAsync(0)) return;
        _autoEnterHook.SetBusy(true);
        SuppressClipboardEventsFor(1200);
        try
        {
            var fg = _lastExternalWindow.Hwnd != IntPtr.Zero ? _lastExternalWindow : Win32Interop.GetActiveWindowInfo();
            if (!ClipboardBridge.IsCurrentTarget(fg.Hwnd)) return;
            ScreenChatCapture.TryCaptureHeaderHash(fg.Hwnd, out var header);
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(fg.Hwnd, selectAll: true);
            if (!ClipboardBridge.IsCurrentTarget(fg.Hwnd, header))
            {
                ReportInterruptedInput();
                return;
            }
            if (string.IsNullOrWhiteSpace(captured.Text))
            {
                _popupWindow.ShowToast("⚠️ Không đọc được chữ trong ô nhập", "Hãy đặt con trỏ vào ô gõ tin nhắn rồi thử lại.", true, 2200);
                return;
            }
            await TranslateCapturedAndPasteAsync(fg, captured, header, pressEnterAfter, isAutoEnter: false);
        }
        finally
        {
            SuppressClipboardEventsFor(600);
            _autoEnterHook.SetBusy(false);
            _actionLock.Release();
        }
    }

    private async Task TranslateCapturedAndPasteAsync(
        ActiveWindowInfo fg,
        ClipboardBridge.CapturedInput captured,
        ulong headerHash,
        bool pressEnterAfter,
        bool isAutoEnter)
    {
        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, fg.ProcessName);
        var pronoun = SettingsStore.GetEffectivePronoun(_settings, fg.ProcessName);

        OutgoingResult res;
        string targetLangToShow;

        if (configuredLang == "auto")
        {
            if (_chatDetector.TryGetCached(fg.ProcessName, headerHash, out var cached) && cached != null && cached.Lang != "auto")
            {
                if (cached.Lang == "vi" && isAutoEnter)
                {
                    await ForwardEnterAsync(fg.Hwnd, headerHash);
                    return;
                }

                targetLangToShow = cached.Lang == "vi" ? "en" : cached.Lang;
                _popupWindow.ShowToast($"⚡ Đang dịch sang {LanguageDetector.GetTargetLanguage(targetLangToShow).ShortLabel}...", null, false, 0);
                res = await _engine.TranslateOutgoingAsync(
                    _settings,
                    captured.Text,
                    targetLangToShow,
                    _settings.DefaultVibe,
                    pronoun,
                    cached.RecentReply(targetLangToShow));
            }
            else
            {
                _popupWindow.ShowToast("⚡ Đang nhận diện & dịch...", null, false, 0);
                var jpeg = ScreenChatCapture.CaptureChatPaneJpegBase64(fg.Hwnd);
                res = await _engine.TranslateOutgoingWithVisionAsync(
                    _settings,
                    captured.Text,
                    jpeg ?? string.Empty,
                    _settings.DefaultVibe,
                    pronoun);

                if (!ClipboardBridge.IsCurrentTarget(fg.Hwnd, headerHash))
                {
                    ReportInterruptedInput();
                    return;
                }
                if (res.Ok && !string.IsNullOrWhiteSpace(res.DetectedChatLang))
                {
                    _resolvedAutoLang = res.DetectedChatLang;
                    _chatDetector.Record(fg.ProcessName, headerHash, res.DetectedChatLang, null, null, 0.9);
                    SyncAllUiState();

                    if (res.SkipAsVietnamese && isAutoEnter)
                    {
                        await ForwardEnterAsync(fg.Hwnd, headerHash);
                        return;
                    }
                }
                targetLangToShow = string.IsNullOrWhiteSpace(res.TargetCode) ? "en" : res.TargetCode;
            }
        }
        else
        {
            targetLangToShow = configuredLang;
            _popupWindow.ShowToast($"⚡ Đang dịch sang {LanguageDetector.GetTargetLanguage(targetLangToShow).ShortLabel}...", null, false, 0);
            res = await _engine.TranslateOutgoingAsync(
                _settings,
                captured.Text,
                targetLangToShow,
                _settings.DefaultVibe,
                pronoun,
                _chatDetector.TryGetCached(fg.ProcessName, headerHash, out var recent)
                    ? recent?.RecentReply(configuredLang) : null);
        }

        if (!res.Ok || string.IsNullOrWhiteSpace(res.Best))
        {
            _popupWindow.ShowToast("❌ Không dịch được", res.Error, true, 3000);
            return;
        }

        if (res.RequiresReview) pressEnterAfter = false;
        var langMeta = LanguageDetector.GetTargetLanguage(targetLangToShow);
        SuppressClipboardEventsFor(1200);
        if (!await ClipboardBridge.PasteTextAsync(res.Best, pressEnterAfter, fg.Hwnd, headerHash))
        {
            ReportInterruptedInput();
            return;
        }
        _lastAutoInsertedForeign = res.Best;

        if (res.RequiresReview)
        {
            _popupWindow.ShowToast("Đã chèn, chưa gửi", res.Warning, true, 4800);
            return;
        }
        SettingsStore.RecordHistory(_settings, captured.Text, res.Best, res.BackVi, targetLangToShow);
        _store.Save(_settings);

        var title = pressEnterAfter ? $"✓ Đã dịch & gửi ({langMeta.ShortLabel})" : $"✓ Đã dịch vào ô chat ({langMeta.ShortLabel})";
        var sub = string.IsNullOrWhiteSpace(res.BackVi) ? res.Best : $"🔍 Nghĩa thật: {res.BackVi}";
        _popupWindow.ShowToast(title, sub, false, 2800);
    }

    private async Task HandleExplainSelectionAsync()
    {
        if (!await _actionLock.WaitAsync(0)) return;
        SuppressClipboardEventsFor(1200);
        try
        {
            var fg = _lastExternalWindow.Hwnd != IntPtr.Zero ? _lastExternalWindow : Win32Interop.GetActiveWindowInfo();
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(fg.Hwnd, selectAll: false);
            if (string.IsNullOrWhiteSpace(captured.Text))
            {
                _popupWindow.ShowToast("💡 Hãy bôi đen tin nhắn trước", "Bôi đen đoạn ngoại ngữ rồi nhấn Ctrl+Shift+Q.", false, 2400);
                return;
            }

            _popupWindow.ShowToast("💡 Đang dịch & phân tích sắc thái...", null, false, 0);
            var res = await _engine.TranslateAndExplainIncomingAsync(_settings, captured.Text,
                pronounMode: SettingsStore.GetEffectivePronoun(_settings, fg.ProcessName));

            if (!res.Ok)
            {
                _popupWindow.ShowToast("❌ Lỗi giải thích", res.Error, true, 2800);
                return;
            }

            if (ClipboardBridge.IsCurrentTarget(fg.Hwnd) && !string.IsNullOrWhiteSpace(res.DetectedLang) && res.DetectedLang != "auto")
            {
                ScreenChatCapture.TryCaptureHeaderHash(fg.Hwnd, out var hHash);
                _lastHeaderHash = hHash;
                _resolvedAutoLang = res.DetectedLang;
                _detectedLastIncoming = captured.Text.Length > 120 ? captured.Text.Substring(0, 120) : captured.Text;
                _chatDetector.Record(fg.ProcessName, hHash, res.DetectedLang, _detectedChatName, _detectedLastIncoming, 0.92);
                SyncAllUiState();
            }

            _popupWindow.ShowExplainResult(captured.Text, res);
        }
        finally
        {
            SuppressClipboardEventsFor(600);
            _actionLock.Release();
        }
    }

    private void SetupTrayIcon()
    {
        _trayDrawingIcon = LoadEmbeddedTrayIcon() ?? CreateFallbackViBadgeIcon();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("✍️ Mở Soạn & Dịch (Ctrl+Shift+Y)", null, (_, _) => Dispatcher.Invoke(() => OpenStudio()));

        _overlayMenuItem = new WinForms.ToolStripMenuItem("👁 Dịch đè màn hình chat (Ctrl+Alt+T)")
        {
            Checked = _settings.LiveOverlayEnabled
        };
        _overlayMenuItem.Click += (_, _) => Dispatcher.Invoke(ToggleOverlayMode);
        menu.Items.Add(_overlayMenuItem);

        _autoEnterMenuItem = new WinForms.ToolStripMenuItem("⚡ Việt→Gửi Auto-Enter (Ctrl+Alt+V)")
        {
            Checked = _settings.AutoEnterModeEnabled
        };
        _autoEnterMenuItem.Click += (_, _) => Dispatcher.Invoke(ToggleAutoEnterMode);
        menu.Items.Add(_autoEnterMenuItem);

        _dockMenuItem = new WinForms.ToolStripMenuItem("Hiện thanh công cụ nổi")
        {
            Checked = _settings.ShowFloatingDock
        };
        _dockMenuItem.Click += (_, _) => Dispatcher.Invoke(() =>
        {
            _settings.ShowFloatingDock = !_settings.ShowFloatingDock;
            _store.Save(_settings);
            if (_settings.ShowFloatingDock) _dockWindow.Show();
            else _dockWindow.Hide();
            SyncTrayChecks();
        });
        menu.Items.Add(_dockMenuItem);

        menu.Items.Add("🔄 Dịch lại màn hình chat ngay", null, (_, _) => Dispatcher.Invoke(RequestManualRefresh));
        menu.Items.Add("🖥️ Tạo biểu tượng ngoài Desktop", null, (_, _) => Dispatcher.Invoke(() =>
        {
            var (ok, info) = ShortcutHelper.CreateDesktopShortcut();
            _popupWindow.ShowToast(ok ? "✓ Đã tạo biểu tượng ngoài Desktop!" : $"❌ Lỗi: {info}", null, !ok, 2400);
        }));

        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("⚙ Cài đặt & API Key", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add("Thoát", null, (_, _) => Dispatcher.Invoke(ShutdownApp));

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = _trayDrawingIcon,
            Text = "ViSend Desktop v1.5.0 · Dịch đè + Việt→Gửi",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() => OpenStudio());
    }

    private static Drawing.Icon? LoadEmbeddedTrayIcon()
    {
        try
        {
            var streamInfo = GetResourceStream(new Uri("pack://application:,,,/Assets/visend.ico"));
            if (streamInfo?.Stream != null)
            {
                using var ms = new MemoryStream();
                streamInfo.Stream.CopyTo(ms);
                ms.Position = 0;
                return new Drawing.Icon(ms, new Drawing.Size(32, 32));
            }
        }
        catch
        {
            // Fall back to programmatic icon
        }
        return null;
    }

    private static Drawing.Icon CreateFallbackViBadgeIcon()
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using var g = Drawing.Graphics.FromImage(bmp);
        g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(Drawing.Color.Transparent);

        using var bgBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(29, 155, 240));
        g.FillEllipse(bgBrush, 1, 1, 30, 30);

        using var font = new Drawing.Font("Segoe UI", 12.5f, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
        using var fgBrush = new Drawing.SolidBrush(Drawing.Color.White);
        var sf = new Drawing.StringFormat
        {
            Alignment = Drawing.StringAlignment.Center,
            LineAlignment = Drawing.StringAlignment.Center
        };
        g.DrawString("Vi", font, fgBrush, new Drawing.RectangleF(0, 1, 32, 31), sf);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            return (Drawing.Icon)Drawing.Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            Win32Interop.DestroyIcon(hIcon);
        }
    }

    private void ShutdownApp()
    {
        _fgTrackerTimer?.Stop();
        _chatScanDebounceTimer?.Stop();
        _chatScanCts?.Cancel();
        _autoEnterHook?.Dispose();
        _hotkeys?.Dispose();

        if (_clipListenerSource != null)
        {
            Win32Interop.RemoveClipboardFormatListener(_clipListenerSource.Handle);
            _clipListenerSource.RemoveHook(ClipboardWndProc);
            _clipListenerSource.Dispose();
            _clipListenerSource = null;
        }

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _trayDrawingIcon?.Dispose();

        _overlayWindow?.Close();
        _dockWindow?.Close();
        _popupWindow?.Close();
        _studioWindow?.ForceClose();
        _settingsWindow?.ForceClose();
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        Shutdown();
    }
}
