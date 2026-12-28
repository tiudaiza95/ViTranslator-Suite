using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ViSendDesktop.Core;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.UI;

public partial class StudioWindow : Window
{
    public event Action? SettingsUpdated;
    public event Action? PronounChanged;
    public event Action<string, string?, bool>? ToastRequested;

    private readonly TranslationEngine _engine;
    private readonly SettingsStore _store;
    private AppSettings _settings;

    private IntPtr _targetHwnd = IntPtr.Zero;
    private ulong _targetHeader;
    private string? _chatPreview;
    private long _previewAt;
    private bool _dispatching;
    private string _targetProcessName = string.Empty;
    private string _currentVibe = "casual";
    private string _currentTargetCode = "auto";
    private string _resolvedTargetCode = "en";
    private string _currentChatName = string.Empty;
    private string _currentPronoun = "auto";
    private string _replyContext = string.Empty;
    private OutgoingResult? _lastResult;
    private int _selectedVariant = 1;
    private bool _isLoading;
    private bool _suppressComboEvents;
    private bool _forceClose;
    private CancellationTokenSource? _cts;

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    public StudioWindow(TranslationEngine engine, SettingsStore store, AppSettings settings)
    {
        InitializeComponent();
        _engine = engine;
        _store = store;
        _settings = settings;
        try
        {
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/visend.ico"));
        }
        catch { }

        SourceInitialized += (_, _) => Win32Interop.SetWindowDisplayAffinity(
            new System.Windows.Interop.WindowInteropHelper(this).Handle, Win32Interop.WDA_EXCLUDEFROMCAPTURE);
        SizeChanged += (_, _) =>
        {
            var work = SystemParameters.WorkArea;
            if (Top + ActualHeight > work.Bottom - 10)
                Top = Math.Max(work.Top + 10, work.Bottom - ActualHeight - 10);
        };
        ViInputBox.TextChanged += (_, _) => ResetTranslation();
        ForeignOutBox.TextChanged += (_, _) =>
        {
            // A back-translation is only valid for the exact variant it describes.
            BackViRun.Text = "";
            BackViStrip.Visibility = Visibility.Collapsed;
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                _cts?.Cancel();
                _chatPreview = null;
            }
        };
        InitCombos();
        SyncFromSettings(settings);
    }

    private void InitCombos()
    {
        _suppressComboEvents = true;
        TargetLangCombo.Items.Clear();
        foreach (var l in Catalog.TargetLanguages)
        {
            TargetLangCombo.Items.Add(new ComboBoxItem { Content = l.Code == "auto" ? "AUTO · Theo đoạn chat" : $"{l.ShortLabel} · {l.ViName}", Tag = l.Code });
        }

        PronounCombo.Items.Clear();
        foreach (var p in Catalog.Pronouns)
        {
            PronounCombo.Items.Add(new ComboBoxItem { Content = p.Label, Tag = p.Id });
        }
        _suppressComboEvents = false;
    }

    public void SyncFromSettings(AppSettings settings)
    {
        _settings = settings;
        _currentVibe = settings.DefaultVibe;
        AutoSendAltEnterCheck.IsChecked = settings.AutoSendOnAltEnter;
        UpdateVibeButtons();
        UpdatePinVisual();
        UpdateEngineBadge();
        RefreshHistoryAndSnippets();
    }

    public void PrepareForTargetWindow(
        ActiveWindowInfo info,
        string? replyContext = null,
        CachedChatContext? detectedContext = null)
    {
        _cts?.Cancel();
        var previousTarget = _targetHwnd;
        var previousHeader = _targetHeader;
        _targetHwnd = info.Hwnd;
        _targetProcessName = info.ProcessName;
        _targetHeader = 0;
        bool inFront = ClipboardBridge.IsCurrentTarget(_targetHwnd);
        if (inFront) ScreenChatCapture.TryCaptureHeaderHash(_targetHwnd, out _targetHeader);
        if (previousTarget != _targetHwnd || ScreenChatCapture.HammingDistance(_targetHeader, previousHeader) > 5)
            ResetTranslation();

        _currentTargetCode = SettingsStore.GetEffectiveTargetLang(_settings, _targetProcessName);
        _currentPronoun = SettingsStore.GetEffectivePronoun(_settings, _targetProcessName);

        if (_currentTargetCode == "auto" && detectedContext != null && detectedContext.Lang != "auto")
        {
            _resolvedTargetCode = detectedContext.Lang;
            _currentChatName = detectedContext.ChatName;
        }
        else if (_currentTargetCode != "auto")
        {
            _resolvedTargetCode = _currentTargetCode;
            _currentChatName = detectedContext?.ChatName ?? string.Empty;
        }
        else
        {
            _resolvedTargetCode = "en";
            _currentChatName = string.Empty;
        }

        _suppressComboEvents = true;
        SelectComboByTag(TargetLangCombo, _currentTargetCode);
        SelectComboByTag(PronounCombo, _currentPronoun);
        _suppressComboEvents = false;

        UpdateTargetAppBadge();
        UpdateEngineBadge();

        var effectiveReply = !string.IsNullOrWhiteSpace(replyContext)
            ? replyContext
            : (detectedContext?.RecentReply(_currentTargetCode) ?? string.Empty);

        _replyContext = string.Empty;
        ReplyContextBox.Visibility = Visibility.Collapsed;
        // Capture only while the intended window is in front, before Studio can obscure it.
        _previewAt = Environment.TickCount64;
        _chatPreview = inFront && _settings.AutoEnterWhitelist.Any(name =>
            !string.IsNullOrWhiteSpace(name) && info.ProcessName.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            _currentTargetCode == "auto" && string.IsNullOrWhiteSpace(effectiveReply) &&
            _settings.Engine != "google" && (!string.IsNullOrWhiteSpace(_settings.GroqApiKey) || !string.IsNullOrWhiteSpace(_settings.GeminiApiKey))
            ? ScreenChatCapture.CaptureChatPaneJpegBase64(_targetHwnd) : null;
        if (!string.IsNullOrWhiteSpace(effectiveReply))
        {
            _replyContext = effectiveReply.Trim();
            ReplyContextText.Text = !string.IsNullOrWhiteSpace(replyContext)
                ? $"↩ Trả lời: \"{_replyContext}\""
                : $"💬 Ngữ cảnh tự dò: \"{_replyContext}\"";
            ReplyContextBox.Visibility = Visibility.Visible;
        }
    }

    private void UpdateTargetAppBadge()
    {
        var appLabel = string.IsNullOrWhiteSpace(_targetProcessName) ? "Desktop" : _targetProcessName;
        var resolvedMeta = LanguageDetector.GetTargetLanguage(_resolvedTargetCode);
        var langLabel = _currentTargetCode == "auto" ? $"AUTO · {resolvedMeta.ShortLabel}" : resolvedMeta.ShortLabel;
        TargetAppBadge.Text = string.IsNullOrWhiteSpace(_currentChatName)
            ? $"{appLabel} · {langLabel}"
            : $"{appLabel} · {_currentChatName} · {resolvedMeta.ShortLabel}";
    }

    public void OpenAndFocus(
        ActiveWindowInfo info,
        string? replyContext = null,
        CachedChatContext? detectedContext = null)
    {
        PrepareForTargetWindow(info, replyContext, detectedContext);

        if (!IsVisible)
        {
            var work = SystemParameters.WorkArea;
            MaxHeight = Math.Max(200, work.Height - 20);
            if (double.IsNaN(Left) || double.IsNaN(Top) || (Left <= 0 && Top <= 0))
            {
                Left = work.Right - Width - 24;
                Top = Math.Max(work.Top + 10, work.Bottom - 490);
            }
            Show();
        }
        Activate();
        ViInputBox.Focus();
    }

    private void UpdateEngineBadge()
    {
        bool hasGroq = TranslationEngine.ParseApiKeys(_settings.GroqApiKey).Count > 0;
        bool hasGemini = TranslationEngine.ParseApiKeys(_settings.GeminiApiKey).Count > 0;
        if (_settings.Engine == "google") EngineBadge.Text = "Google";
        else if (hasGroq && hasGemini) EngineBadge.Text = "Groq + Gemini";
        else if (hasGemini) EngineBadge.Text = "Gemini AI";
        else if (hasGroq) EngineBadge.Text = "Groq AI";
        else EngineBadge.Text = "Google Free";
    }

    private void UpdateVibeButtons()
    {
        foreach (var child in VibePanel.Children.OfType<Button>())
        {
            bool active = string.Equals(child.Tag as string, _currentVibe, StringComparison.OrdinalIgnoreCase);
            child.BorderBrush = active
                ? new SolidColorBrush(Color.FromRgb(0x1D, 0x9B, 0xF0))
                : new SolidColorBrush(Color.FromRgb(0x2B, 0x39, 0x48));
            child.Foreground = active
                ? new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC))
                : new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
        }
    }

    private void UpdatePinVisual()
    {
        PinBtn.Foreground = _settings.StudioPinned
            ? new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E))
            : new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        PinBtn.ToolTip = _settings.StudioPinned
            ? "Đang ghim (giữ mở sau khi chèn/gửi)"
            : "Chưa ghim (tự ẩn sau khi chèn/gửi)";
    }

    private void RefreshHistoryAndSnippets()
    {
        HistoryList.ItemsSource = null;
        HistoryList.ItemsSource = _settings.RecentHistory.Take(8).ToList();

        SnippetsPanel.Children.Clear();
        foreach (var snip in _settings.Snippets.Take(6))
        {
            var btn = new Button
            {
                Content = snip.Length > 34 ? snip.Substring(0, 34) + "..." : snip,
                Tag = snip,
                Style = (Style)FindResource("ChipBtn"),
                Margin = new Thickness(0, 0, 4, 4),
                ToolTip = snip
            };
            btn.Click += (_, _) =>
            {
                ViInputBox.Text = snip;
                _ = TranslateCurrentAsync();
            };
            SnippetsPanel.Children.Add(btn);
        }
    }

    private async Task<OutgoingResult?> TranslateCurrentAsync()
    {
        var text = ViInputBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return null;

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        SetBusy(true, "Đang dịch...");
        try
        {
            OutgoingResult res;
            if (_currentTargetCode == "auto" && _targetHwnd != IntPtr.Zero && string.IsNullOrWhiteSpace(_replyContext))
            {
                var jpeg = Environment.TickCount64 - _previewAt < 60000 ? _chatPreview : null;
                if (!string.IsNullOrWhiteSpace(jpeg))
                {
                    res = await _engine.TranslateOutgoingWithVisionAsync(
                        _settings, text, jpeg, _currentVibe, _currentPronoun, ct);
                    if (ct.IsCancellationRequested) return null;
                    if (res.Ok && !string.IsNullOrWhiteSpace(res.TargetCode) && res.TargetCode != "auto")
                    {
                        _resolvedTargetCode = res.TargetCode;
                        UpdateTargetAppBadge();
                    }
                }
                else
                {
                    res = await _engine.TranslateOutgoingAsync(
                        _settings, text, _resolvedTargetCode, _currentVibe, _currentPronoun, _replyContext, ct);
                }
            }
            else
            {
                var langToUse = _currentTargetCode == "auto" ? _resolvedTargetCode : _currentTargetCode;
                res = await _engine.TranslateOutgoingAsync(
                    _settings, text, langToUse, _currentVibe, _currentPronoun, _replyContext, ct);
            }

            if (ct.IsCancellationRequested) return null;
            DisplayResult(res);
            return res;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (_cts?.Token == ct) SetBusy(false, "Dịch");
        }
    }

    private void ResetTranslation()
    {
        _cts?.Cancel();
        _lastResult = null;
        ForeignOutBox.Clear();
        BackViRun.Text = "";
        BackViStrip.Visibility = WarningStrip.Visibility = NoteText.Visibility = Variant2Btn.Visibility = Visibility.Collapsed;
        ModelUsedText.Text = "";
    }

    private void DisplayResult(OutgoingResult res)
    {
        if (!res.Ok)
        {
            NoteText.Text = $"⚠️ {res.Error}";
            NoteText.Visibility = Visibility.Visible;
            return;
        }

        _lastResult = res;
        _selectedVariant = 1;
        Variant2Btn.Visibility = string.IsNullOrWhiteSpace(res.Alt) ? Visibility.Collapsed : Visibility.Visible;
        ApplySelectedVariant();

        ModelUsedText.Text = res.Engine switch
        {
            "gemini" => $"Gemini · {res.ModelUsed}",
            "groq" => $"Groq · {res.ModelUsed}",
            _ => "Google Dịch"
        };

        if (!string.IsNullOrWhiteSpace(res.Warning))
        {
            WarningText.Text = $"⚠ {res.Warning}";
            WarningStrip.Visibility = Visibility.Visible;
        }
        else
        {
            WarningStrip.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrWhiteSpace(res.Note))
        {
            NoteText.Text = res.Note;
            NoteText.Visibility = Visibility.Visible;
        }
        else
        {
            NoteText.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplySelectedVariant()
    {
        if (_lastResult == null) return;
        bool useAlt = _selectedVariant == 2 && !string.IsNullOrWhiteSpace(_lastResult.Alt);
        ForeignOutBox.Text = useAlt ? _lastResult.Alt : _lastResult.Best;

        var back = useAlt ? _lastResult.AltBackVi : _lastResult.BackVi;
        BackViRun.Text = back;

        if (!string.IsNullOrWhiteSpace(back))
        {
            BackViRun.Text = back;
            BackViStrip.Visibility = Visibility.Visible;
        }
        else
        {
            BackViStrip.Visibility = Visibility.Collapsed;
        }

        Variant1Btn.BorderBrush = !useAlt
            ? new SolidColorBrush(Color.FromRgb(0x1D, 0x9B, 0xF0))
            : new SolidColorBrush(Color.FromRgb(0x2B, 0x39, 0x48));
        Variant2Btn.BorderBrush = useAlt
            ? new SolidColorBrush(Color.FromRgb(0x1D, 0x9B, 0xF0))
            : new SolidColorBrush(Color.FromRgb(0x2B, 0x39, 0x48));
    }

    private async Task DispatchToTargetAppAsync(bool pressEnterAfter)
    {
        if (_dispatching || _isLoading) return;
        _dispatching = true;
        try { await DispatchOnceAsync(pressEnterAfter); }
        finally { _dispatching = false; }
    }

    private async Task DispatchOnceAsync(bool pressEnterAfter)
    {
        var target = _targetHwnd;
        var header = _targetHeader;
        var outText = ForeignOutBox.Text.Trim();
        if (string.IsNullOrEmpty(outText) && !string.IsNullOrWhiteSpace(ViInputBox.Text))
        {
            var res = await TranslateCurrentAsync();
            if (res == null || !res.Ok || res.RequiresReview) return;
            outText = ForeignOutBox.Text.Trim();
        }
        if (string.IsNullOrEmpty(outText)) return;
        if (pressEnterAfter && !string.IsNullOrWhiteSpace(ViInputBox.Text) &&
            !TranslationQuality.PreservesDetails(ViInputBox.Text, outText, _currentTargetCode == "auto" ? _resolvedTargetCode : _currentTargetCode))
        {
            WarningText.Text = "Kiểm tra số, giờ, mã và liên kết. Bạn có thể dùng Chèn vào app để xem lại.";
            WarningStrip.Visibility = Visibility.Visible;
            return;
        }

        var effectiveCode = _currentTargetCode == "auto" ? _resolvedTargetCode : _currentTargetCode;
        if (target == IntPtr.Zero || target != _targetHwnd || !IsActive)
        {
            ToastRequested?.Invoke("Chưa chèn bản dịch", "Mở lại Soạn & Dịch từ cửa sổ đích.", true);
            return;
        }
        if (!_settings.StudioPinned) Hide();
        Win32Interop.ActivateWindow(target);
        await Task.Delay(90);
        if (target != _targetHwnd || !await ClipboardBridge.PasteTextAsync(outText, pressEnterAfter, target, header))
        {
            if (!IsVisible) Show();
            ToastRequested?.Invoke("Đã dừng thao tác", "Kiểm tra cửa sổ đích và nội dung ô nhập trước khi thử lại.", true);
            return;
        }
        SettingsStore.RecordHistory(
            _settings,
            ViInputBox.Text.Trim(),
            outText,
            BackViRun.Text,
            effectiveCode);
        _store.Save(_settings);
        RefreshHistoryAndSnippets();

        ToastRequested?.Invoke(
            pressEnterAfter ? $"✓ Đã dịch & gửi ({LanguageDetector.GetTargetLanguage(effectiveCode).ShortLabel})" : "✓ Đã chèn bản dịch vào app",
            string.IsNullOrWhiteSpace(BackViRun.Text) ? null : $"🔍 Nghĩa thật: {BackViRun.Text}",
            false);
    }

    private void SetBusy(bool busy, string btnLabel)
    {
        _isLoading = busy;
        TranslateBtn.IsEnabled = !busy;
        TranslateBtn.Content = btnLabel;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.StudioPinned = !_settings.StudioPinned;
        _store.Save(_settings);
        UpdatePinVisual();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Hide();

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_forceClose) return;
        e.Cancel = true;
        Hide();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
        }
    }

    private void VibeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string vibe })
        {
            _currentVibe = vibe;
            _settings.DefaultVibe = vibe;
            _store.Save(_settings);
            UpdateVibeButtons();
            if (!string.IsNullOrWhiteSpace(ViInputBox.Text) && !_isLoading)
            {
                _ = TranslateCurrentAsync();
            }
        }
    }

    private void ViInputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                _ = TranslateAndSendDirectAsync();
            }
            else if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                _ = TranslateCurrentAsync();
            }
        }
    }

    private async Task TranslateAndSendDirectAsync()
    {
        var res = await TranslateCurrentAsync();
        if (res != null && res.Ok && !res.RequiresReview)
        {
            await DispatchToTargetAppAsync(pressEnterAfter: true);
        }
    }

    private void TranslateBtn_Click(object sender, RoutedEventArgs e) => _ = TranslateCurrentAsync();

    private void ClearInputBtn_Click(object sender, RoutedEventArgs e)
    {
        ViInputBox.Clear();
        ResetTranslation();
        ViInputBox.Focus();
    }

    private void ClearReplyContext_Click(object sender, RoutedEventArgs e)
    {
        _replyContext = string.Empty;
        ResetTranslation();
        ReplyContextBox.Visibility = Visibility.Collapsed;
    }

    private void Variant1Btn_Click(object sender, RoutedEventArgs e)
    {
        _selectedVariant = 1;
        ApplySelectedVariant();
    }

    private void Variant2Btn_Click(object sender, RoutedEventArgs e)
    {
        _selectedVariant = 2;
        ApplySelectedVariant();
    }

    private void CopyOutBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ForeignOutBox.Text))
        {
            ClipboardBridge.SafeSetClipboardText(ForeignOutBox.Text.Trim());
            ToastRequested?.Invoke("✓ Đã copy bản dịch!", null, false);
        }
    }

    private async void RefineBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoading || string.IsNullOrWhiteSpace(ForeignOutBox.Text)) return;
        if (sender is not Button { Tag: string instruction }) return;

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy(true, "Đang chỉnh...");
        try
        {
            var effectiveCode = _currentTargetCode == "auto" ? _resolvedTargetCode : _currentTargetCode;
            var res = await _engine.RefineOutgoingAsync(
                _settings,
                ForeignOutBox.Text.Trim(),
                ViInputBox.Text.Trim(),
                instruction,
                effectiveCode,
                _currentVibe, ct, _currentPronoun, _replyContext);
            if (!ct.IsCancellationRequested) DisplayResult(res);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            if (_cts?.Token == ct) SetBusy(false, "Dịch");
        }
    }

    private void InsertBtn_Click(object sender, RoutedEventArgs e) => _ = DispatchToTargetAppAsync(pressEnterAfter: false);

    private void SendNowBtn_Click(object sender, RoutedEventArgs e) => _ = DispatchToTargetAppAsync(pressEnterAfter: true);

    private void MoreToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        bool show = MorePanel.Visibility != Visibility.Visible;
        MorePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        MoreToggleBtn.Content = show
            ? "⚙ Tùy chọn · Lịch sử · Mẫu câu ▾"
            : "⚙ Tùy chọn · Lịch sử · Mẫu câu ▸";
    }

    private void TargetLangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvents) return;
        if (TargetLangCombo.SelectedItem is ComboBoxItem { Tag: string code })
        {
            ResetTranslation();
            _currentTargetCode = code;
            if (code != "auto") _resolvedTargetCode = code;
            SettingsStore.SetAppTargetLang(_settings, _targetProcessName, code);
            _store.Save(_settings);

            UpdateTargetAppBadge();
            SettingsUpdated?.Invoke();
        }
    }

    private void PronounCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvents) return;
        if (PronounCombo.SelectedItem is ComboBoxItem { Tag: string mode })
        {
            ResetTranslation();
            _currentPronoun = mode;
            SettingsStore.SetAppPronoun(_settings, _targetProcessName, mode);
            _store.Save(_settings);
            PronounChanged?.Invoke();
        }
    }

    private void AutoSendCheck_Changed(object sender, RoutedEventArgs e)
    {
        _settings.AutoSendOnAltEnter = AutoSendAltEnterCheck.IsChecked == true;
        _store.Save(_settings);
    }

    private void HistoryItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryItem item })
        {
            ResetTranslation();
            ViInputBox.Text = item.Vi;
            ForeignOutBox.Text = item.Foreign;
            BackViRun.Text = item.BackVi;
            BackViStrip.Visibility = string.IsNullOrWhiteSpace(item.BackVi) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }
}
