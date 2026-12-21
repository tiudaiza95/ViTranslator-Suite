using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using ViSendDesktop.Models;

namespace ViSendDesktop.Core;

public sealed class SettingsStore
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRunName = "ViSendDesktop";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string FilePath { get; }

    public SettingsStore(string? customFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(customFilePath))
        {
            FilePath = customFilePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            FilePath = Path.Combine(appData, "ViSendDesktop", "settings.json");
        }
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                int diskSchemaVersion = 1;
                using (var doc = JsonDocument.Parse(json))
                {
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            if (prop.Name.Equals(nameof(AppSettings.SettingsSchemaVersion), StringComparison.OrdinalIgnoreCase) &&
                                prop.Value.ValueKind == JsonValueKind.Number &&
                                prop.Value.TryGetInt32(out var v))
                            {
                                diskSchemaVersion = v;
                                break;
                            }
                        }
                    }
                }

                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
                if (loaded != null)
                {
                    loaded.AppProfiles = new Dictionary<string, AppProfile>(
                        loaded.AppProfiles ?? new(), StringComparer.OrdinalIgnoreCase);
                    loaded.AutoEnterWhitelist ??= new List<string>();
                    loaded.RecentHistory ??= new List<HistoryItem>();
                    loaded.Snippets ??= new List<string>();
                    if (diskSchemaVersion < 2)
                    {
                        if (string.Equals(loaded.DefaultTargetLang, "en", StringComparison.OrdinalIgnoreCase) &&
                            loaded.AppProfiles.Count == 0)
                        {
                            loaded.DefaultTargetLang = "auto";
                        }
                        loaded.AutoDetectOnChatSwitch = true;
                        loaded.SyncLangFromClipboard = true;
                    }
                    if (diskSchemaVersion < 3)
                    {
                        loaded.LiveOverlayEnabled = true;
                        loaded.AutoOverlayOnChatSwitch = true;
                        loaded.SettingsSchemaVersion = 3;
                    }
                    if (loaded.GeminiModel is "gemini-2.5-flash" or "gemini-2.5-flash-lite" or "gemini-2.0-flash" ||
                        string.IsNullOrWhiteSpace(loaded.GeminiModel))
                    {
                        loaded.GeminiModel = "gemini-flash-lite-latest";
                    }
                    return loaded;
                }
            }
        }
        catch
        {
            // Return fresh defaults if corrupt
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = FilePath + ".tmp";
        var json = JsonSerializer.Serialize(settings, JsonOpts);
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, FilePath, overwrite: true);
    }

    public static string GetEffectiveTargetLang(AppSettings settings, string? processName)
    {
        if (!string.IsNullOrWhiteSpace(processName) &&
            settings.AppProfiles.TryGetValue(processName.Trim(), out var profile) &&
            !string.IsNullOrWhiteSpace(profile.TargetLang))
        {
            return LanguageDetector.NormalizeLangCode(profile.TargetLang);
        }
        return LanguageDetector.NormalizeLangCode(settings.DefaultTargetLang);
    }

    public static void SetAppTargetLang(AppSettings settings, string? processName, string langCode)
    {
        var norm = LanguageDetector.NormalizeLangCode(langCode);
        if (string.IsNullOrWhiteSpace(processName))
        {
            settings.DefaultTargetLang = norm;
            return;
        }

        var key = processName.Trim();
        if (!settings.AppProfiles.TryGetValue(key, out var profile))
        {
            profile = new AppProfile
            {
                ProcessName = key,
                Vibe = settings.DefaultVibe,
                PronounMode = settings.DefaultPronoun
            };
            settings.AppProfiles[key] = profile;
        }
        profile.TargetLang = norm;
    }

    public static string GetEffectivePronoun(AppSettings settings, string? processName)
    {
        if (!string.IsNullOrWhiteSpace(processName) &&
            settings.AppProfiles.TryGetValue(processName.Trim(), out var profile) &&
            !string.IsNullOrWhiteSpace(profile.PronounMode))
        {
            return profile.PronounMode;
        }
        return settings.DefaultPronoun;
    }

    public static void SetAppPronoun(AppSettings settings, string? processName, string pronounMode)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            settings.DefaultPronoun = pronounMode;
            return;
        }
        var key = processName.Trim();
        if (!settings.AppProfiles.TryGetValue(key, out var profile))
        {
            profile = new AppProfile
            {
                ProcessName = key,
                TargetLang = settings.DefaultTargetLang,
                Vibe = settings.DefaultVibe
            };
            settings.AppProfiles[key] = profile;
        }
        profile.PronounMode = pronounMode;
    }

    public static void RecordHistory(AppSettings settings, string vi, string foreign, string backVi, string targetCode)
    {
        if (string.IsNullOrWhiteSpace(vi) || string.IsNullOrWhiteSpace(foreign)) return;
        settings.RecentHistory.RemoveAll(h => string.Equals(h.Vi, vi.Trim(), StringComparison.OrdinalIgnoreCase));
        settings.RecentHistory.Insert(0, new HistoryItem
        {
            Vi = vi.Trim(),
            Foreign = foreign.Trim(),
            BackVi = backVi?.Trim() ?? string.Empty,
            TargetCode = targetCode,
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });
        if (settings.RecentHistory.Count > 15)
        {
            settings.RecentHistory.RemoveRange(15, settings.RecentHistory.Count - 15);
        }
    }

    public static bool SetStartupWithWindows(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key == null) return false;
            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath)) return false;
                key.SetValue(AppRunName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(AppRunName, throwOnMissingValue: false);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
