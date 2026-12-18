using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
    private HotkeyService _hotkeys = null!;
    private AutoEnterHook _autoEnterHook = null!;

    private FloatingDockWindow _dockWindow = null!;
    private StudioWindow _studioWindow = null!;
    private QuickPopupWindow _popupWindow = null!;
    private SettingsWindow? _settingsWindow;

    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _autoEnterMenuItem;
    private WinForms.ToolStripMenuItem? _dockMenuItem;
    private Drawing.Icon? _trayDrawingIcon;

    private DispatcherTimer? _fgTrackerTimer;
    private ActiveWindowInfo _lastExternalWindow = new();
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

        _popupWindow = new QuickPopupWindow();
        _popupWindow.ReplyWithStudioRequested += foreign => OpenStudio(replyContext: foreign);

        _studioWindow = new StudioWindow(_engine, _store, _settings);
        _studioWindow.SettingsUpdated += SyncAllUiState;
        _studioWindow.ToastRequested += (title, sub, isErr) => _popupWindow.ShowToast(title, sub, isErr);

        _dockWindow = new FloatingDockWindow();
        _dockWindow.OpenStudioRequested += () => OpenStudio();
        _dockWindow.ToggleAutoEnterRequested += ToggleAutoEnterMode;
        _dockWindow.OpenSettingsRequested += OpenSettings;
        _dockWindow.ExplainSelectionRequested += () => _ = HandleExplainSelectionAsync();
        _dockWindow.TargetLangSelected += code =>
        {
            var proc = _lastExternalWindow.ProcessName;
            SettingsStore.SetAppTargetLang(_settings, proc, code);
            _store.Save(_settings);
            SyncAllUiState();
            _popupWindow.ShowToast($"✓ Đã đổi ngôn ngữ ({(string.IsNullOrEmpty(proc) ? "Mặc định" : proc)}) → {LanguageDetector.GetTargetLanguage(code).ShortLabel}", null, false, 1600);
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

        _fgTrackerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _fgTrackerTimer.Tick += (_, _) => TrackForegroundApp();
        _fgTrackerTimer.Start();

        SyncAllUiState();

        var hasGroq = TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count > 0;
        var hasGemini = TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count > 0;
        if (!hasGroq && !hasGemini)
        {
            _popupWindow.ShowToast(
                "ViSend Desktop đã sẵn sàng!",
                "Chưa có Groq/Gemini Key (đang dùng Google Dịch miễn phí). Bấm ⋯ → Cài đặt để thêm key AI.",
                false,
                4200);
        }
        else
        {
            _popupWindow.ShowToast(
                "⚡ ViSend Desktop đã khởi động",
                "Alt+Enter: Việt→Gửi · Ctrl+Shift+Y: Soạn & Dịch · Ctrl+Shift+Q: Giải thích",
                false,
                3000);
        }
    }

    private void TrackForegroundApp()
    {
        var info = Win32Interop.GetActiveWindowInfo();
        if (info.Hwnd == IntPtr.Zero) return;

        var selfName = Process.GetCurrentProcess().ProcessName;
        if (!string.Equals(info.ProcessName, selfName, StringComparison.OrdinalIgnoreCase))
        {
            if (info.Hwnd != _lastExternalWindow.Hwnd || info.ProcessName != _lastExternalWindow.ProcessName)
            {
                _lastExternalWindow = info;
                SyncAllUiState();
            }
        }
    }

    private void SyncAllUiState()
    {
        var proc = _lastExternalWindow.ProcessName;
        var lang = SettingsStore.GetEffectiveTargetLang(_settings, proc);
        bool hasAi = TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count > 0 ||
                     TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count > 0;

        _dockWindow.UpdateState(lang, proc, _settings.AutoEnterModeEnabled, _settings.Enabled, hasAi);
        _autoEnterHook.SetWhitelist(_settings.AutoEnterWhitelist);
        SyncTrayChecks();
    }

    private void SyncTrayChecks()
    {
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
        }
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
            _studioWindow.OpenAndFocus(_lastExternalWindow);
        }
    }

    private void OpenStudio(string? replyContext = null)
    {
        TrackForegroundApp();
        _studioWindow.OpenAndFocus(_lastExternalWindow, replyContext);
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
                "Gõ tiếng Việt trong Telegram / Discord / WhatsApp rồi nhấn Enter là tự dịch & gửi!",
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
        try
        {
            var fg = Win32Interop.GetActiveWindowInfo();
            var targetLang = SettingsStore.GetEffectiveTargetLang(_settings, fg.ProcessName);
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(selectAll: true);

            if (!LanguageDetector.ShouldAutoTranslateText(captured.Text, targetLang, _lastAutoInsertedForeign))
            {
                // Not Vietnamese draft -> restore cursor position by right-arrow or re-pasting?
                // Deselect right and pass Enter cleanly without altering text
                Win32Interop.SendKeyInputs(
                    Win32Interop.MakeKeyInput(0x27, false), // VK_RIGHT to clear Ctrl+A highlight safely at end
                    Win32Interop.MakeKeyInput(0x27, true)
                );
                await Task.Delay(15);
                ClipboardBridge.SendRawEnter();
                return;
            }

            await TranslateCapturedAndPasteAsync(fg, captured, pressEnterAfter: true);
        }
        finally
        {
            _autoEnterHook.SetBusy(false);
            _actionLock.Release();
        }
    }

    private async Task HandleFocusedInputTranslateAsync(bool pressEnterAfter)
    {
        if (!await _actionLock.WaitAsync(0)) return;
        _autoEnterHook.SetBusy(true);
        try
        {
            var fg = _lastExternalWindow.Hwnd != IntPtr.Zero ? _lastExternalWindow : Win32Interop.GetActiveWindowInfo();
            var captured = await ClipboardBridge.CaptureTextFromFocusedInputAsync(selectAll: true);
            if (string.IsNullOrWhiteSpace(captured.Text))
            {
                _popupWindow.ShowToast("⚠️ Không đọc được chữ trong ô nhập", "Hãy đặt con trỏ vào ô gõ tin nhắn rồi thử lại.", true, 2200);
                return;
            }
            await TranslateCapturedAndPasteAsync(fg, captured, pressEnterAfter);
        }
        finally
        {
            _autoEnterHook.SetBusy(false);
            _actionLock.Release();
        }
    }

    private async Task TranslateCapturedAndPasteAsync(
        ActiveWindowInfo fg,
        ClipboardBridge.CapturedInput captured,
        bool pressEnterAfter)
    {
        var targetLang = SettingsStore.GetEffectiveTargetLang(_settings, fg.ProcessName);
        var pronoun = SettingsStore.GetEffectivePronoun(_settings, fg.ProcessName);
        var langMeta = LanguageDetector.GetTargetLanguage(targetLang);

        _popupWindow.ShowToast($"⚡ Đang dịch sang {langMeta.ShortLabel}...", null, false, 0);

        var res = await _engine.TranslateOutgoingAsync(
            _settings,
            captured.Text,
            targetLang,
            _settings.DefaultVibe,
            pronoun,
            null);

        if (!res.Ok || string.IsNullOrWhiteSpace(res.Best))
        {
            _popupWindow.ShowToast("❌ Không dịch được", res.Error, true, 3000);
            return;
        }

        _lastAutoInsertedForeign = res.Best;
        await ClipboardBridge.PasteTextAsync(res.Best, pressEnterAfter, captured.PreviousClipboardText);

        SettingsStore.RecordHistory(_settings, captured.Text, res.Best, res.BackVi, targetLang);
        _store.Save(_settings);

        var title = pressEnterAfter ? $"✓ Đã dịch & gửi ({langMeta.ShortLabel})" : $"✓ Đã dịch vào ô chat ({langMeta.ShortLabel})";
        var sub = string.IsNullOrWhiteSpace(res.BackVi) ? res.Best : $"🔍 Nghĩa thật: {res.BackVi}";
        _popupWindow.ShowToast(title, sub, false, 2800);
    }

    private async Task HandleExplainSelectionAsync()
    {
        if (!await _actionLock.WaitAsync(0)) return;
        try
        {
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
                ClipboardBridge.SafeSetClipboardText(captured.PreviousClipboardText);
            }

            if (!res.Ok)
            {
                _popupWindow.ShowToast("❌ Lỗi giải thích", res.Error, true, 2800);
                return;
            }

            _popupWindow.ShowExplainResult(captured.Text, res);
        }
        finally
        {
            _actionLock.Release();
        }
    }

    private void SetupTrayIcon()
    {
        _trayDrawingIcon = CreateViBadgeIcon();

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("✍️ Mở Soạn & Dịch (Ctrl+Shift+Y)", null, (_, _) => Dispatcher.Invoke(() => OpenStudio()));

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

        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("⚙ Cài đặt & API Key", null, (_, _) => Dispatcher.Invoke(OpenSettings));
        menu.Items.Add("Thoát", null, (_, _) => Dispatcher.Invoke(ShutdownApp));

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = _trayDrawingIcon,
            Text = "ViSend Desktop · Alt+Enter: Việt→Gửi",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() => OpenStudio());
    }

    private static Drawing.Icon CreateViBadgeIcon()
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
        _autoEnterHook?.Dispose();
        _hotkeys?.Dispose();

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        _trayDrawingIcon?.Dispose();

        _dockWindow?.Close();
        _popupWindow?.Close();
        _studioWindow?.ForceClose();
        _settingsWindow?.ForceClose();
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        Shutdown();
    }
}
