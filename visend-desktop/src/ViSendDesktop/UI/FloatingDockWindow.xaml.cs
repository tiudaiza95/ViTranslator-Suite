using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ViSendDesktop.Core;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.UI;

public partial class FloatingDockWindow : Window
{
    public event Action? OpenStudioRequested;
    public event Action? CaptureRequested;
    public event Action? ToggleOverlayRequested;
    public event Action? ToggleAutoEnterRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ExplainSelectionRequested;
    public event Action? RescanChatRequested;
    public event Action<string>? TargetLangSelected;
    public event Action? HideDockRequested;
    public event Action? ExitRequested;
    public event Action<double, double>? PositionChanged;

    private bool _autoEnterOn;
    private bool _overlayOn;
    private bool _hasSavedPosition;
    private string _configuredLangCode = "auto";
    private string _resolvedLangCode = "en";
    private string _currentChatName = "";
    private string _currentAppName = "";

    public FloatingDockWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Win32Interop.ApplyNoActivateStyle(this, toolWindow: true);
        Loaded += (_, _) => EnsureInsideWorkArea();
        SizeChanged += (_, _) => EnsureInsideWorkArea();
    }

    public void RestorePosition(double savedLeft, double savedTop)
    {
        var work = SystemParameters.WorkArea;
        if (savedLeft >= 0 && savedTop >= 0)
        {
            _hasSavedPosition = true;
            Left = savedLeft;
            Top = savedTop;
        }
        else
        {
            _hasSavedPosition = false;
            Left = work.Right - 340;
            Top = work.Top + 14;
        }
        EnsureInsideWorkArea();
    }

    public void EnsureInsideWorkArea()
    {
        var work = SystemParameters.WorkArea;
        double w = ActualWidth > 0 ? ActualWidth : 320;
        double h = ActualHeight > 0 ? ActualHeight : 38;
        if (!_hasSavedPosition)
        {
            Left = work.Right - w - 14;
            Top = Math.Clamp(Top, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - h - 8));
        }
        else
        {
            Left = Math.Clamp(Left, work.Left + 8, Math.Max(work.Left + 8, work.Right - w - 8));
            Top = Math.Clamp(Top, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - h - 8));
        }
    }

    public void UpdateState(
        string configuredLangCode,
        string resolvedLangCode,
        string chatName,
        string appName,
        bool overlayOn,
        bool autoEnterOn,
        bool enabled,
        bool hasAiKey,
        bool isScanning, int restoredCount, int missingCount, string scanStatus)
    {
        _configuredLangCode = LanguageDetector.NormalizeLangCode(configuredLangCode);
        _resolvedLangCode = string.IsNullOrWhiteSpace(resolvedLangCode) ? "auto" : LanguageDetector.NormalizeLangCode(resolvedLangCode);
        _currentChatName = chatName ?? string.Empty;
        _currentAppName = appName ?? string.Empty;
        _overlayOn = overlayOn;
        _autoEnterOn = autoEnterOn;

        bool isAuto = _configuredLangCode == "auto";
        var resolvedMeta = LanguageDetector.GetTargetLanguage(_resolvedLangCode);

        if (isScanning && !overlayOn)
        {
            LangBadgeText.Text = "Dò...";
        }
        else if (isAuto)
        {
            LangBadgeText.Text = _resolvedLangCode != "auto"
                ? $"AUTO · {resolvedMeta.ShortLabel}"
                : "AUTO";
        }
        else
        {
            LangBadgeText.Text = LanguageDetector.GetTargetLanguage(_configuredLangCode).ShortLabel;
        }

        var dotColor = !enabled
            ? Color.FromRgb(0x64, 0x74, 0x8B)
            : isScanning
                ? Color.FromRgb(0xF5, 0x9E, 0x0B)
                : (hasAiKey ? Color.FromRgb(0x22, 0xC5, 0x5E) : Color.FromRgb(0xF5, 0x9E, 0x0B));
        StatusDot.Fill = new SolidColorBrush(dotColor);

        OverlayBtn.Content = !overlayOn ? "Dịch đè · Tắt"
            : !hasAiKey ? "Cần AI"
            : isScanning ? (missingCount > 0 ? $"Dịch {missingCount} tin…" : "Đang dịch…")
            : scanStatus.Length > 0 ? scanStatus
            : "Dịch đè · Bật";
        string status = !hasAiKey ? "Chọn Groq hoặc Gemini và thêm API Key trong Cài đặt."
            : restoredCount > 0 && overlayOn ? $"Đã hiện lại {restoredCount} bản dịch từ bộ nhớ."
            : "Dịch trực tiếp trên tin nhắn.";
        if (overlayOn && hasAiKey && !isScanning)
            status = scanStatus switch
            {
                "Chưa thấy chữ" => "Dịch đè đang bật. ViSend bỏ qua ảnh và sticker. Thử cuộn để thấy trọn tin.",
                "Không cần dịch" => "Dịch đè đang bật. Chưa tìm thấy tin ngoại ngữ cần dịch.",
                "Lỗi dịch" => "Kiểm tra kết nối, hạn mức và khóa AI.",
                "Còn tin thiếu" => "AI chưa trả đủ bản dịch. Chọn ⋯ → Dịch lại màn hình chat ngay.",
                _ => status
            };
        OverlayBtn.ToolTip = $"{status}\nCtrl+Alt+T để bật hoặc tắt. Chọn ⋯ để dịch lại.";
        OverlayBtn.Foreground = overlayOn
            ? new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8))
            : new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

        AutoEnterBtn.Content = autoEnterOn ? "⚡ Việt→Gửi · Bật" : "⚡ Việt→Gửi · Tắt";
        AutoEnterBtn.Foreground = autoEnterOn
            ? new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80))
            : new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));

        string targetLabel = isAuto
            ? (_resolvedLangCode != "auto" ? $"{resolvedMeta.ViName} (tự nhận diện)" : "Đang chờ nhận diện tự động")
            : LanguageDetector.GetTargetLanguage(_configuredLangCode).ViName;
        string header = string.IsNullOrWhiteSpace(_currentAppName)
            ? targetLabel
            : string.IsNullOrWhiteSpace(_currentChatName)
                ? $"{_currentAppName} → {targetLabel}"
                : $"{_currentAppName} · {_currentChatName} → {targetLabel}";
        DragHandle.ToolTip = $"{header} · Kéo để di chuyển";
        EnsureInsideWorkArea();
    }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try
        {
            DragMove();
            _hasSavedPosition = true;
            EnsureInsideWorkArea();
            PositionChanged?.Invoke(Left, Top);
        }
        catch
        {
            // Ignore drag interruption
        }
    }

    private void CaptureBtn_Click(object sender, RoutedEventArgs e) => CaptureRequested?.Invoke();

    private void OverlayBtn_Click(object sender, RoutedEventArgs e) => ToggleOverlayRequested?.Invoke();

    private void AutoEnterBtn_Click(object sender, RoutedEventArgs e) => ToggleAutoEnterRequested?.Invoke();

    private void StudioBtn_Click(object sender, RoutedEventArgs e) => OpenStudioRequested?.Invoke();

    private void MoreBtn_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = MoreBtn,
            Placement = PlacementMode.Bottom,
            Background = new SolidColorBrush(Color.FromRgb(0x16, 0x1E, 0x27)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2B, 0x39, 0x48))
        };

        var header = new MenuItem
        {
            Header = string.IsNullOrWhiteSpace(_currentAppName)
                ? "ViSend Desktop v1.5.0"
                : string.IsNullOrWhiteSpace(_currentChatName)
                    ? $"App: {_currentAppName}"
                    : $"{_currentAppName} · {_currentChatName}",
            IsEnabled = false
        };
        menu.Items.Add(header);
        menu.Items.Add(new Separator());

        var currentBadge = _configuredLangCode == "auto"
            ? (_resolvedLangCode != "auto" ? $"AUTO · {LanguageDetector.GetTargetLanguage(_resolvedLangCode).ShortLabel}" : "AUTO")
            : LanguageDetector.GetTargetLanguage(_configuredLangCode).ShortLabel;
        var langSub = new MenuItem { Header = $"🌐 Ngôn ngữ đích ({currentBadge})" };
        foreach (var lang in Catalog.TargetLanguages)
        {
            var mi = new MenuItem
            {
                Header = lang.Code == "auto" ? "🤖 AUTO · Tự động theo đoạn chat" : $"{lang.ShortLabel} · {lang.ViName}",
                IsChecked = lang.Code.Equals(_configuredLangCode, StringComparison.OrdinalIgnoreCase)
            };
            var code = lang.Code;
            mi.Click += (_, _) => TargetLangSelected?.Invoke(code);
            langSub.Items.Add(mi);
        }
        menu.Items.Add(langSub);

        var overlayItem = new MenuItem
        {
            Header = "👁 Dịch đè trực tiếp lên tin nhắn (Ctrl+Alt+T)",
            IsChecked = _overlayOn
        };
        overlayItem.Click += (_, _) => ToggleOverlayRequested?.Invoke();
        menu.Items.Add(overlayItem);

        var rescanItem = new MenuItem { Header = "🔄 Dịch lại màn hình chat ngay" };
        rescanItem.Click += (_, _) => RescanChatRequested?.Invoke();
        menu.Items.Add(rescanItem);

        var explainItem = new MenuItem { Header = "💡 Dịch & Giải thích đoạn bôi đen (Ctrl+Shift+Q)" };
        explainItem.Click += (_, _) => ExplainSelectionRequested?.Invoke();
        menu.Items.Add(explainItem);

        var settingsItem = new MenuItem { Header = "⚙ Cài đặt Groq / Gemini Key & Phím tắt" };
        settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke();
        menu.Items.Add(settingsItem);

        menu.Items.Add(new Separator());

        var hideItem = new MenuItem { Header = "Thu gọn xuống khay hệ thống" };
        hideItem.Click += (_, _) => HideDockRequested?.Invoke();
        menu.Items.Add(hideItem);

        var exitItem = new MenuItem { Header = "Thoát ViSend Desktop" };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();
        menu.Items.Add(exitItem);

        menu.IsOpen = true;
    }
}
