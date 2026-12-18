using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.UI;

public partial class QuickPopupWindow : Window
{
    public event Action<string>? ReplyWithStudioRequested;

    private readonly DispatcherTimer _autoHideTimer;
    private string _originalForeignText = string.Empty;
    private string _translatedViText = string.Empty;

    public QuickPopupWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Win32Interop.ApplyNoActivateStyle(this, toolWindow: true);
        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            Hide();
        };
    }

    public void ShowToast(string title, string? subtitle = null, bool isError = false, int autoHideMs = 2600)
    {
        _autoHideTimer.Stop();
        ExplainPanel.Visibility = Visibility.Collapsed;
        ToastPanel.Visibility = Visibility.Visible;

        ToastTitleText.Text = title;
        ToastTitleText.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5))
            : new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC));

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            ToastSubText.Text = subtitle;
            ToastSubText.Visibility = Visibility.Visible;
        }
        else
        {
            ToastSubText.Visibility = Visibility.Collapsed;
        }

        if (!IsVisible) Show();
        UpdateLayout();

        var work = SystemParameters.WorkArea;
        Left = work.Right - Math.Max(ActualWidth, 260) - 18;
        Top = work.Bottom - Math.Max(ActualHeight, 56) - 18;

        if (autoHideMs > 0)
        {
            _autoHideTimer.Interval = TimeSpan.FromMilliseconds(autoHideMs);
            _autoHideTimer.Start();
        }
    }

    public void ShowExplainResult(string originalForeign, ExplainResult res)
    {
        _autoHideTimer.Stop();
        _originalForeignText = originalForeign;
        _translatedViText = res.TranslatedVi;

        ToastPanel.Visibility = Visibility.Collapsed;
        ExplainPanel.Visibility = Visibility.Visible;

        ExplainLangBadge.Text = res.DetectedLang.ToUpperInvariant();
        ExplainEngineText.Text = res.Engine switch
        {
            "gemini" => "Gemini AI",
            "groq" => "Groq AI",
            _ => "Google Dịch"
        };
        ExplainTranslatedText.Text = res.TranslatedVi;
        ExplainSummaryText.Text = res.Summary;
        ExplainSummaryText.Visibility = string.IsNullOrWhiteSpace(res.Summary) ? Visibility.Collapsed : Visibility.Visible;

        ExplainSlangList.ItemsSource = res.Slang;
        ExplainSlangList.Visibility = res.Slang.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        ExplainTipText.Text = string.IsNullOrWhiteSpace(res.Tip) ? string.Empty : $"💡 Mẹo trả lời: {res.Tip}";
        ExplainTipText.Visibility = string.IsNullOrWhiteSpace(res.Tip) ? Visibility.Collapsed : Visibility.Visible;

        var cursor = Win32Interop.GetCursorPointDip();
        if (!IsVisible) Show();
        UpdateLayout();

        var work = SystemParameters.WorkArea;
        double w = Math.Max(ActualWidth, 384);
        double h = Math.Max(ActualHeight, 220);
        Left = Math.Clamp(cursor.X + 12, work.Left + 8, Math.Max(work.Left + 8, work.Right - w - 8));
        Top = Math.Clamp(cursor.Y + 14, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - h - 8));
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _autoHideTimer.Stop();
            Hide();
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        _autoHideTimer.Stop();
        Hide();
    }

    private void CopyExplainBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_translatedViText))
        {
            ClipboardBridge.SafeSetClipboardText(_translatedViText);
            ShowToast("✓ Đã copy bản dịch tiếng Việt!", autoHideMs: 1400);
        }
    }

    private void ReplyExplainBtn_Click(object sender, RoutedEventArgs e)
    {
        _autoHideTimer.Stop();
        Hide();
        ReplyWithStudioRequested?.Invoke(_originalForeignText);
    }
}
