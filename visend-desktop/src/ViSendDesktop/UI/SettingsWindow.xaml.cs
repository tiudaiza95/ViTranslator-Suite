using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViSendDesktop.Core;
using ViSendDesktop.Models;

namespace ViSendDesktop.UI;

public partial class SettingsWindow : Window
{
    public event Action<AppSettings>? SettingsSaved;

    private readonly TranslationEngine _engine;
    private readonly SettingsStore _store;
    private AppSettings _settings;
    private bool _groqVisible;
    private bool _geminiVisible;
    private bool _forceClose;

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    public SettingsWindow(TranslationEngine engine, SettingsStore store, AppSettings settings)
    {
        InitializeComponent();
        MaxHeight = Math.Max(250, SystemParameters.WorkArea.Height - 24);
        SourceInitialized += (_, _) => Native.Win32Interop.SetWindowDisplayAffinity(
            new System.Windows.Interop.WindowInteropHelper(this).Handle, Native.Win32Interop.WDA_EXCLUDEFROMCAPTURE);
        try
        {
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/visend.ico"));
        }
        catch { }
        _engine = engine;
        _store = store;
        _settings = settings;
        PopulateStaticDropdowns();
        LoadFromSettings(settings);
    }

    private void PopulateStaticDropdowns()
    {
        GroqModelCombo.Items.Clear();
        foreach (var m in Catalog.PresetGroqModels) GroqModelCombo.Items.Add(m);

        GeminiModelCombo.Items.Clear();
        foreach (var m in Catalog.PresetGeminiModels) GeminiModelCombo.Items.Add(m);

        DefaultLangCombo.Items.Clear();
        foreach (var l in Catalog.TargetLanguages)
            DefaultLangCombo.Items.Add(new ComboBoxItem { Content = $"{l.ShortLabel} · {l.ViName}", Tag = l.Code });

        DefaultVibeCombo.Items.Clear();
        foreach (var v in Catalog.Vibes)
            DefaultVibeCombo.Items.Add(new ComboBoxItem { Content = v.Label, Tag = v.Id });

        DefaultPronounCombo.Items.Clear();
        foreach (var p in Catalog.Pronouns)
            DefaultPronounCombo.Items.Add(new ComboBoxItem { Content = p.Label, Tag = p.Id });
    }

    public void LoadFromSettings(AppSettings s)
    {
        _settings = s;
        GroqKeyPwd.Password = s.GroqApiKey;
        GroqKeyTxt.Text = s.GroqApiKey;
        GroqModelCombo.Text = string.IsNullOrWhiteSpace(s.GroqModel) ? "qwen/qwen3.8-27b" : s.GroqModel;

        GeminiKeyPwd.Password = s.GeminiApiKey;
        GeminiKeyTxt.Text = s.GeminiApiKey;
        GeminiModelCombo.Text = string.IsNullOrWhiteSpace(s.GeminiModel) ? "gemini-flash-lite-latest" : s.GeminiModel;

        SelectByTag(EngineCombo, s.Engine);
        SelectByTag(DefaultLangCombo, s.DefaultTargetLang);
        SelectByTag(DefaultVibeCombo, s.DefaultVibe);
        SelectByTag(DefaultPronounCombo, s.DefaultPronoun);

        FallbackGoogleCheck.IsChecked = s.FallbackToGoogle;
        LiveOverlayCheck.IsChecked = s.LiveOverlayEnabled;
        AutoDetectChatCheck.IsChecked = s.AutoDetectOnChatSwitch;
        SyncClipboardLangCheck.IsChecked = s.SyncLangFromClipboard;
        AutoSendAltEnterCheck.IsChecked = s.AutoSendOnAltEnter;
        ShowDockCheck.IsChecked = s.ShowFloatingDock;
        StartupCheck.IsChecked = s.StartWithWindows;

        WhitelistBox.Text = string.Join(", ", s.AutoEnterWhitelist);
        GlossaryBox.Text = s.CustomGlossary;
        SaveNoticeText.Text = string.Empty;
    }

    private string GetGroqKeyInput() => _groqVisible ? GroqKeyTxt.Text.Trim() : GroqKeyPwd.Password.Trim();
    private string GetGeminiKeyInput() => _geminiVisible ? GeminiKeyTxt.Text.Trim() : GeminiKeyPwd.Password.Trim();

    private void ToggleGroqVis_Click(object sender, RoutedEventArgs e)
    {
        if (_groqVisible)
        {
            GroqKeyPwd.Password = GroqKeyTxt.Text;
            GroqKeyTxt.Visibility = Visibility.Collapsed;
            GroqKeyPwd.Visibility = Visibility.Visible;
        }
        else
        {
            GroqKeyTxt.Text = GroqKeyPwd.Password;
            GroqKeyPwd.Visibility = Visibility.Collapsed;
            GroqKeyTxt.Visibility = Visibility.Visible;
        }
        _groqVisible = !_groqVisible;
    }

    private void ToggleGeminiVis_Click(object sender, RoutedEventArgs e)
    {
        if (_geminiVisible)
        {
            GeminiKeyPwd.Password = GeminiKeyTxt.Text;
            GeminiKeyTxt.Visibility = Visibility.Collapsed;
            GeminiKeyPwd.Visibility = Visibility.Visible;
        }
        else
        {
            GeminiKeyTxt.Text = GeminiKeyPwd.Password;
            GeminiKeyPwd.Visibility = Visibility.Collapsed;
            GeminiKeyTxt.Visibility = Visibility.Visible;
        }
        _geminiVisible = !_geminiVisible;
    }

    private async void TestGroqBtn_Click(object sender, RoutedEventArgs e)
    {
        var key = GetGroqKeyInput();
        TestGroqBtn.IsEnabled = false;
        GroqTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        GroqTestStatus.Text = "Đang kiểm tra...";

        var res = await _engine.TestGroqKeyAsync(key);
        TestGroqBtn.IsEnabled = true;

        if (res.Ok)
        {
            GroqTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
            GroqTestStatus.Text = $"OK! ({res.Models.Count} model · {res.KeyCount} key)";
            var current = GroqModelCombo.Text;
            GroqModelCombo.Items.Clear();
            foreach (var m in Catalog.PresetGroqModels.Concat(res.Models).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                GroqModelCombo.Items.Add(m);
            }
            GroqModelCombo.Text = string.IsNullOrWhiteSpace(current) ? "qwen/qwen3.8-27b" : current;
        }
        else
        {
            GroqTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            GroqTestStatus.Text = res.Error;
        }
    }

    private async void TestGeminiBtn_Click(object sender, RoutedEventArgs e)
    {
        var key = GetGeminiKeyInput();
        TestGeminiBtn.IsEnabled = false;
        GeminiTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
        GeminiTestStatus.Text = "Đang kiểm tra...";

        var res = await _engine.TestGeminiKeyAsync(key);
        TestGeminiBtn.IsEnabled = true;

        if (res.Ok)
        {
            GeminiTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
            GeminiTestStatus.Text = $"OK! ({res.Models.Count} model · {res.KeyCount} key)";
            var current = GeminiModelCombo.Text;
            GeminiModelCombo.Items.Clear();
            foreach (var m in Catalog.PresetGeminiModels.Concat(res.Models).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                GeminiModelCombo.Items.Add(m);
            }
            GeminiModelCombo.Text = string.IsNullOrWhiteSpace(current) ? "gemini-flash-lite-latest" : current;
        }
        else
        {
            GeminiTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            GeminiTestStatus.Text = res.Error;
        }
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.GroqApiKey = GetGroqKeyInput();
        _settings.GroqModel = string.IsNullOrWhiteSpace(GroqModelCombo.Text) ? "qwen/qwen3.8-27b" : GroqModelCombo.Text.Trim();
        _settings.GeminiApiKey = GetGeminiKeyInput();
        _settings.GeminiModel = string.IsNullOrWhiteSpace(GeminiModelCombo.Text) ? "gemini-flash-lite-latest" : GeminiModelCombo.Text.Trim();

        _settings.Engine = (EngineCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";
        _settings.DefaultTargetLang = (DefaultLangCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "en";
        _settings.DefaultVibe = (DefaultVibeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "casual";
        _settings.DefaultPronoun = (DefaultPronounCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "auto";

        _settings.FallbackToGoogle = FallbackGoogleCheck.IsChecked == true;
        _settings.LiveOverlayEnabled = LiveOverlayCheck.IsChecked == true;
        _settings.AutoOverlayOnChatSwitch = LiveOverlayCheck.IsChecked == true;
        _settings.AutoDetectOnChatSwitch = AutoDetectChatCheck.IsChecked == true;
        _settings.SyncLangFromClipboard = SyncClipboardLangCheck.IsChecked == true;
        _settings.AutoSendOnAltEnter = AutoSendAltEnterCheck.IsChecked == true;
        _settings.ShowFloatingDock = ShowDockCheck.IsChecked == true;

        bool wantStartup = StartupCheck.IsChecked == true;
        _settings.StartWithWindows = wantStartup;
        SettingsStore.SetStartupWithWindows(wantStartup);

        _settings.AutoEnterWhitelist = WhitelistBox.Text
            .Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _settings.CustomGlossary = GlossaryBox.Text.Trim();

        _store.Save(_settings);
        SaveNoticeText.Text = "✓ Đã lưu & áp dụng ngay!";
        SettingsSaved?.Invoke(_settings);
    }

    private void CreateShortcutBtn_Click(object sender, RoutedEventArgs e)
    {
        var (ok, info) = Native.ShortcutHelper.CreateDesktopShortcut();
        if (ok)
        {
            SaveNoticeText.Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
            SaveNoticeText.Text = "✓ Đã tạo biểu tượng ViSend Desktop ngoài màn hình chính!";
        }
        else
        {
            SaveNoticeText.Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            SaveNoticeText.Text = $"Lỗi tạo shortcut: {info}";
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Hide();

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_forceClose) return;
        e.Cancel = true;
        Hide();
    }

    private void OpenGroqLink_Click(object sender, RoutedEventArgs e) => OpenUrl("https://console.groq.com/keys");
    private void OpenGeminiLink_Click(object sender, RoutedEventArgs e) => OpenUrl("https://aistudio.google.com/apikey");

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser open failure
        }
    }

    private static void SelectByTag(ComboBox combo, string tag)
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
