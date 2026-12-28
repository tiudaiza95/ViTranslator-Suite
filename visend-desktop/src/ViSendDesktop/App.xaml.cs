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
    private (ulong Content, ulong Detail)? _visibleOverlaySample;
    private long _overlaySettlesAt;
    private Win32Interop.RECT _lastCropRect;
    private long _lastVisionScanAtMs;
    private bool _pendingForceScan;
    private long _lastOverlayErrorAtMs;
    private int _overlayFailures;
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
        _studioWindow.ToastRequested += (title, sub, isErr) => _popupWindow.ShowToast(title, sub, isErr);

        _dockWindow = new FloatingDockWindow();
        _dockWindow.OpenStudioRequested += () => OpenStudio();
        _dockWindow.ToggleOverlayRequested += ToggleOverlayMode;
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
                "ViSend Desktop v1.2.4 đã sẵn sàng!",
                "Thêm Groq/Gemini Key trong ⋯ → Cài đặt để bật dịch đè & tự nhận diện ngôn ngữ.",
                false,
                4200);
        }
        else
        {
            _popupWindow.ShowToast(
                "⚡ ViSend Desktop v1.2.4 đã khởi động",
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
        _detectedLastIncoming = copied.Length > 120 ? copied.Substring(0, 120) : copied;
        _chatDetector.Record(_lastExternalWindow.ProcessName, _lastHeaderHash, lang, _detectedChatName, _detectedLastIncoming, conf);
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
        _pendingForceScan = false;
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

    private void TrackForegroundApp()
    {
        var info = Win32Interop.GetActiveWindowInfo();
        if (info.Hwnd == IntPtr.Zero)
        {
            _overlayWindow.ClearAndHide();
            _lastContentHash = 0;
            return;
        }

        using var self = Process.GetCurrentProcess();
        var selfName = self.ProcessName;
        if (string.Equals(info.ProcessName, selfName, StringComparison.OrdinalIgnoreCase))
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

        if (!IsWhitelistedChatApp(info.ProcessName) ||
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
        if (!ScreenChatCapture.TryCapturePaneHashes(info.Hwnd, out var headerHash, out var contentHash, out var cropRect, out var detailHash))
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
        bool contentChanged = majorContentChanged || stableEdit;

        if (windowChanged || headerChanged || contentChanged || sizeChanged)
        {
            bool keepManualRequest = _pendingForceScan && !windowChanged;
            InvalidateScan();
            // Clear stale translations immediately on real scroll/switch/resize.
            // For minor in-place edits while WDA excludes our overlay from capture, keep
            // the current translation visible until the replacement paints atomically.
            bool mustHideImmediately = windowChanged || headerChanged || sizeChanged ||
                                       majorContentChanged || !_overlayWindow.ExcludeFromCaptureSupported;
            if (mustHideImmediately)
            {
                _overlayWindow.ClearAndHide();
            }
            _lastHeaderHash = headerHash;
            _lastContentHash = contentHash;
            _lastDetailHash = detailHash;
            _lastCropRect = cropRect;

            // 1. Check overlay cache (0 API calls!)
            if (_chatDetector.TryGetOverlay(info.ProcessName, contentHash, headerHash, cropRect,
                    out var cachedOverlay, detailHash: detailHash) && cachedOverlay != null)
            {
                _chatScanDebounceTimer?.Stop();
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
                QueueScan(force: keepManualRequest);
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

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        // Always retain the latest request while the previous call unwinds or cools down.
        if (Win32Interop.GetForegroundWindow() != win.Hwnd)
        {
            _lastContentHash = 0;
            return;
        }
        var remaining = 2500 - (now - _lastVisionScanAtMs);
        if (_isScanningChat || (!forceRefresh && remaining > 0))
        {
            QueueScan(_isScanningChat ? 250 : (int)Math.Min(2500, remaining), forceRefresh);
            return;
        }
        _chatScanDebounceTimer?.Stop();
        _pendingForceScan = false;
        _chatScanCts?.Dispose();
        _chatScanCts = new CancellationTokenSource();
        var ct = _chatScanCts.Token;

        _isScanningChat = true;
        _lastVisionScanAtMs = now;
        SyncAllUiState();

        try
        {
            if (!_overlayWindow.ExcludeFromCaptureSupported && _overlayWindow.IsVisible)
            {
                _overlayWindow.Hide();
                await Task.Delay(80, ct);
            }

            if (Win32Interop.GetForegroundWindow() != win.Hwnd) return;
            var pane = ScreenChatCapture.CaptureChatPaneForOverlay(win.Hwnd);
            if (pane == null || string.IsNullOrWhiteSpace(pane.JpegBase64))
            {
                ReportOverlayFailure("Hãy mở cửa sổ chat và để vùng tin nhắn hiện trên màn hình.", forceRefresh);
                return;
            }

            _lastHeaderHash = pane.HeaderHash;
            _lastContentHash = pane.ContentHash;
            _lastDetailHash = pane.DetailHash;
            _lastCropRect = pane.CropScreenRect;

            bool useIndexed = pane.Bands.Count > 0 && !string.IsNullOrWhiteSpace(pane.AnnotatedJpegBase64);
            var res = useIndexed
                ? await _engine.TranslateScreenChatIndexedAsync(_settings, pane.AnnotatedJpegBase64, pane.Bands.Count, ct)
                : await _engine.TranslateScreenChatAsync(_settings, pane.JpegBase64, ct);
            if (ct.IsCancellationRequested || _lastExternalWindow.Hwnd != win.Hwnd) return;
            if (Win32Interop.GetForegroundWindow() != win.Hwnd)
            {
                _lastContentHash = 0;
                return;
            }

            // Verify against live pixels with jitter tolerance so a 1-bit status update doesn't discard valid translations.
            if (!ScreenChatCapture.TryCapturePaneHashes(win.Hwnd, out var hdr, out var body, out var bounds) ||
                ScreenChatCapture.HammingDistance(hdr, pane.HeaderHash) > 5 ||
                ScreenChatCapture.HammingDistance(body, pane.ContentHash) > 4 ||
                Math.Abs(bounds.Width - pane.Width) > 6 ||
                Math.Abs(bounds.Height - pane.Height) > 6)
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

            if (res.Items.Count == 0)
            {
                _overlayWindow.ClearAndHide();
                if (forceRefresh)
                {
                    _popupWindow.ShowToast(
                        res.DetectedLang == "vi" ? "ℹ️ Đoạn chat này đang là tiếng Việt" : "ℹ️ Không thấy tin nhắn ngoại ngữ nào",
                        null, false, 2000);
                }
                return;
            }

            TranslationEngine.ApplyRecentHistoryMatches(res.Items, _settings.RecentHistory);
            if (useIndexed)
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

            _chatDetector.RecordOverlay(win.ProcessName, pane.HeaderHash, pane.ContentHash, res,
                pane.CropScreenRect, detailHash: pane.DetailHash);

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
            SyncAllUiState();
        }
    }

    private void ReportOverlayFailure(string message, bool forceRefresh)
    {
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
        if (!_settings.Enabled || _isScanningChat) return;
        var win = _lastExternalWindow;
        if (win.Hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(win.ProcessName)) return;

        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, win.ProcessName);
        if (configuredLang != "auto" && !forceRefresh) return;

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!forceRefresh && now - _lastVisionScanAtMs < 3000) return;

        _chatScanCts?.Cancel();
        _chatScanCts = new CancellationTokenSource();
        var ct = _chatScanCts.Token;

        _isScanningChat = true;
        _lastVisionScanAtMs = now;
        SyncAllUiState();

        try
        {
            var detected = await _chatDetector.DetectOrFetchAsync(_engine, _settings, win, _lastHeaderHash, forceRefresh, ct);
            if (ct.IsCancellationRequested) return;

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
            _popupWindow.ShowToast("👁 Dịch đè màn hình: BẬT", "Tự động dịch đè tin nhắn ngoại ngữ khi mở chat.", false, 2000);
            _lastContentHash = 0UL;
            if (IsWhitelistedChatApp(_lastExternalWindow.ProcessName))
            {
                _ = TriggerLiveOverlayTranslateAsync(forceRefresh: true);
            }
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
            hasAi,
            _isScanningChat);
        _autoEnterHook.SetWhitelist(_settings.AutoEnterWhitelist);
        SyncTrayChecks();
    }

    private void SyncTrayChecks()
    {
        if (_overlayMenuItem != null) _overlayMenuItem.Checked = _settings.LiveOverlayEnabled;
        if (_autoEnterMenuItem != null) _autoEnterMenuItem.Checked = _settings.AutoEnterModeEnabled;
        if (_dockMenuItem != null) _dockMenuItem.Checked = _settings.ShowFloatingDock;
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

    private async Task HandleWhitelistedAutoEnterAsync()
    {
        if (!await _actionLock.WaitAsync(0)) return;
        _autoEnterHook.SetBusy(true);
        SuppressClipboardEventsFor(1200);
        try
        {
            var fg = Win32Interop.GetActiveWindowInfo();
            var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, fg.ProcessName);
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(selectAll: true);

            if (!LanguageDetector.ShouldAutoTranslateText(captured.Text, configuredLang, _lastAutoInsertedForeign))
            {
                Win32Interop.SendKeyInputs(
                    Win32Interop.MakeKeyInput(0x27, false),
                    Win32Interop.MakeKeyInput(0x27, true)
                );
                await Task.Delay(15);
                ClipboardBridge.SendRawEnter();
                return;
            }

            await TranslateCapturedAndPasteAsync(fg, captured, pressEnterAfter: true, isAutoEnter: true);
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
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(selectAll: true);
            if (string.IsNullOrWhiteSpace(captured.Text))
            {
                _popupWindow.ShowToast("⚠️ Không đọc được chữ trong ô nhập", "Hãy đặt con trỏ vào ô gõ tin nhắn rồi thử lại.", true, 2200);
                return;
            }
            await TranslateCapturedAndPasteAsync(fg, captured, pressEnterAfter, isAutoEnter: false);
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
        bool pressEnterAfter,
        bool isAutoEnter)
    {
        var configuredLang = SettingsStore.GetEffectiveTargetLang(_settings, fg.ProcessName);
        var pronoun = SettingsStore.GetEffectivePronoun(_settings, fg.ProcessName);
        ScreenChatCapture.TryCaptureHeaderHash(fg.Hwnd, out var headerHash);

        OutgoingResult res;
        string targetLangToShow;

        if (configuredLang == "auto")
        {
            if (_chatDetector.TryGetCached(fg.ProcessName, headerHash, out var cached) && cached != null && cached.Lang != "auto")
            {
                if (cached.Lang == "vi" && isAutoEnter)
                {
                    Win32Interop.SendKeyInputs(Win32Interop.MakeKeyInput(0x27, false), Win32Interop.MakeKeyInput(0x27, true));
                    await Task.Delay(15);
                    ClipboardBridge.SendRawEnter();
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
                    cached.LastIncoming);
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

                if (res.Ok && !string.IsNullOrWhiteSpace(res.DetectedChatLang))
                {
                    _resolvedAutoLang = res.DetectedChatLang;
                    _chatDetector.Record(fg.ProcessName, headerHash, res.DetectedChatLang, null, null, 0.9);
                    SyncAllUiState();

                    if (res.SkipAsVietnamese && isAutoEnter)
                    {
                        Win32Interop.SendKeyInputs(Win32Interop.MakeKeyInput(0x27, false), Win32Interop.MakeKeyInput(0x27, true));
                        await Task.Delay(15);
                        ClipboardBridge.SendRawEnter();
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
                null);
        }

        if (!res.Ok || string.IsNullOrWhiteSpace(res.Best))
        {
            _popupWindow.ShowToast("❌ Không dịch được", res.Error, true, 3000);
            return;
        }

        var langMeta = LanguageDetector.GetTargetLanguage(targetLangToShow);
        _lastAutoInsertedForeign = res.Best;
        SuppressClipboardEventsFor(1200);
        await ClipboardBridge.PasteTextAsync(res.Best, pressEnterAfter, captured.PreviousClipboardText);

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
            var captured = await ClipboardBridge.CaptureSelectionAsync();
            if (string.IsNullOrWhiteSpace(captured.Text))
            {
                _popupWindow.ShowToast("💡 Hãy bôi đen tin nhắn trước", "Bôi đen đoạn ngoại ngữ rồi nhấn Ctrl+Shift+Q.", false, 2400);
                return;
            }

            _popupWindow.ShowToast("💡 Đang dịch & phân tích sắc thái...", null, false, 0);
            var res = await _engine.TranslateAndExplainIncomingAsync(_settings, captured.Text);

            if (captured.PreviousClipboardText != null)
            {
                SuppressClipboardEventsFor(600);
                ClipboardBridge.SafeSetClipboardText(captured.PreviousClipboardText);
            }

            if (!res.Ok)
            {
                _popupWindow.ShowToast("❌ Lỗi giải thích", res.Error, true, 2800);
                return;
            }

            if (!string.IsNullOrWhiteSpace(res.DetectedLang) && res.DetectedLang != "auto")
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
            Text = "ViSend Desktop v1.2.2 · Dịch đè + Việt→Gửi",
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
