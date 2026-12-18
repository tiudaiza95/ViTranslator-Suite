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
    public event Action? ToggleAutoEnterRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ExplainSelectionRequested;
    public event Action<string>? TargetLangSelected;
    public event Action? HideDockRequested;
    public event Action? ExitRequested;
    public event Action<double, double>? PositionChanged;

    private bool _autoEnterOn;
    private string _currentLangCode = "en";
    private string _currentAppName = "";

    public FloatingDockWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Win32Interop.ApplyNoActivateStyle(this, toolWindow: true);
    }

    public void RestorePosition(double savedLeft, double savedTop)
    {
        var work = SystemParameters.WorkArea;
        if (savedLeft >= 0 && savedTop >= 0)
        {
            Left = Math.Clamp(savedLeft, work.Left + 8, Math.Max(work.Left + 8, work.Right - 270));
            Top = Math.Clamp(savedTop, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - 48));
        }
        else
        {
            Left = work.Right - 290;
            Top = work.Top + 18;
        }
    }

    public void UpdateState(string targetLangCode, string appName, bool autoEnterOn, bool enabled, bool hasAiKey)
    {
        _currentLangCode = targetLangCode;
        _currentAppName = appName;
        _autoEnterOn = autoEnterOn;

        var meta = LanguageDetector.GetTargetLanguage(targetLangCode);
        LangBadgeText.Text = meta.ShortLabel;

        var dotColor = !enabled
            ? Color.FromRgb(0x64, 0x74, 0x8B)
            : (hasAiKey ? Color.FromRgb(0x22, 0xC5, 0x5E) : Color.FromRgb(0xF5, 0x9E, 0x0B));
        StatusDot.Fill = new SolidColorBrush(dotColor);

        AutoEnterBtn.Content = autoEnterOn ? "⚡ Việt→Gửi: ON" : "⚡ Việt→Gửi";
        AutoEnterBtn.Foreground = autoEnterOn
            ? new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80))
            : new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));

        DragHandle.ToolTip = string.IsNullOrWhiteSpace(appName)
            ? $"Ngôn ngữ đích: {meta.ViName} ({meta.ShortLabel}) · Kéo để di chuyển"
            : $"{appName} → {meta.ViName} ({meta.ShortLabel}) · Kéo để di chuyển";
    }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try
        {
            DragMove();
            var work = SystemParameters.WorkArea;
            Left = Math.Clamp(Left, work.Left + 4, Math.Max(work.Left + 4, work.Right - ActualWidth - 4));
            Top = Math.Clamp(Top, work.Top + 4, Math.Max(work.Top + 4, work.Bottom - ActualHeight - 4));
            PositionChanged?.Invoke(Left, Top);
        }
        catch
        {
            // Ignore drag interruption
        }
    }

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
                ? "ViSend Desktop v1.0"
                : $"App đang focus: {_currentAppName}",
            IsEnabled = false
        };
        menu.Items.Add(header);
        menu.Items.Add(new Separator());

        var langSub = new MenuItem { Header = $"🌐 Ngôn ngữ đích ({LanguageDetector.GetTargetLanguage(_currentLangCode).ShortLabel})" };
        foreach (var lang in Catalog.TargetLanguages)
        {
            var mi = new MenuItem
            {
                Header = $"{lang.ShortLabel} · {lang.ViName}",
                IsChecked = lang.Code.Equals(_currentLangCode, StringComparison.OrdinalIgnoreCase)
            };
            var code = lang.Code;
            mi.Click += (_, _) => TargetLangSelected?.Invoke(code);
            langSub.Items.Add(mi);
        }
        menu.Items.Add(langSub);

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
