using System;
using System.IO;

namespace ViSendDesktop.Native;

public static class ShortcutHelper
{
    public const string ShortcutFileName = "ViSend Desktop.lnk";

    public static string GetDesktopShortcutPath()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Path.Combine(desktop, ShortcutFileName);
    }

    public static bool DesktopShortcutExists() => File.Exists(GetDesktopShortcutPath());

    public static (bool Ok, string PathOrError) CreateDesktopShortcut(string? targetExePath = null)
    {
        try
        {
            var exePath = string.IsNullOrWhiteSpace(targetExePath)
                ? Environment.ProcessPath
                : targetExePath;

            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return (false, "Không tìm thấy file ViSendDesktop.exe.");
            }

            var lnkPath = GetDesktopShortcutPath();
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return (false, "Không khởi tạo được WScript.Shell.");
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = exePath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty;
            shortcut.Description = "ViSend Desktop - Gõ tiếng Việt tự dịch & gửi mọi ứng dụng Windows";
            shortcut.IconLocation = $"{exePath},0";
            shortcut.Save();

            return (true, lnkPath);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
