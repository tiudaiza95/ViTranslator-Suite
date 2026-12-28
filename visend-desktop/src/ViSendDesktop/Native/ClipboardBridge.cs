using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ViSendDesktop.Native;

public static class ClipboardBridge
{
    public sealed record CapturedInput(string Text);

    public static bool SameTarget(IntPtr expected, IntPtr foreground, ulong expectedHeader, ulong currentHeader) =>
        expected != IntPtr.Zero && expected == foreground &&
        (expectedHeader == 0 || (currentHeader != 0 && ScreenChatCapture.HammingDistance(expectedHeader, currentHeader) <= 5));

    public static bool IsCurrentTarget(IntPtr hwnd, ulong header = 0)
    {
        if (hwnd == IntPtr.Zero || hwnd != Win32Interop.GetForegroundWindow()) return false;
        ulong current = 0;
        if (header != 0 && !ScreenChatCapture.TryCaptureHeaderHash(hwnd, out current)) return false;
        return SameTarget(hwnd, Win32Interop.GetForegroundWindow(), header, current);
    }

    public static async Task ReleaseStuckModifiersAsync()
    {
        ushort[] modifiers =
        {
            Win32Interop.VK_MENU, Win32Interop.VK_LMENU, Win32Interop.VK_RMENU,
            Win32Interop.VK_CONTROL, Win32Interop.VK_LCONTROL, Win32Interop.VK_RCONTROL,
            Win32Interop.VK_SHIFT, Win32Interop.VK_LSHIFT, Win32Interop.VK_RSHIFT,
            Win32Interop.VK_LWIN, Win32Interop.VK_RWIN
        };

        var releases = new List<Win32Interop.INPUT>();
        foreach (var vk in modifiers)
        {
            if (Win32Interop.IsKeyDown(vk))
            {
                releases.Add(Win32Interop.MakeKeyInput(vk, keyUp: true));
            }
        }
        if (releases.Count > 0)
        {
            Win32Interop.SendKeyInputs(releases.ToArray());
            await Task.Delay(35);
        }
    }

    public static async Task<CapturedInput> CaptureTextFromFocusedInputAsync(IntPtr hwnd, bool selectAll)
    {
        if (!IsCurrentTarget(hwnd)) return new("");
        await ReleaseStuckModifiersAsync();
        for (int attempt = 0; attempt < (selectAll ? 2 : 1); attempt++)
        {
            if (!IsCurrentTarget(hwnd)) break;
            if (selectAll)
            {
                if (!SendCtrlCombo(Win32Interop.VK_A)) break;
                await Task.Delay(40);
            }
            if (!IsCurrentTarget(hwnd)) break;
            string? previous = SafeGetClipboardText();
            uint seq = Win32Interop.GetClipboardSequenceNumber();
            if (!IsCurrentTarget(hwnd) || !SendCtrlCombo(Win32Interop.VK_C)) break;
            if (await WaitForClipboardChangeAsync(seq, 320))
            {
                string? copied = SafeGetClipboardText();
                if (!string.IsNullOrEmpty(copied))
                {
                    if (!IsCurrentTarget(hwnd)) break;
                    if (previous != null && previous != copied) SafeSetClipboardText(previous);
                    return new(copied);
                }
            }
            if (selectAll && attempt == 0) await Task.Delay(45);
        }
        return new("");
    }

    public static async Task<bool> PasteTextAsync(string text, bool pressEnterAfter, IntPtr hwnd, ulong header = 0)
    {
        if (!IsCurrentTarget(hwnd, header)) return false;
        await ReleaseStuckModifiersAsync();
        var previous = SafeGetClipboardText();
        if (!IsCurrentTarget(hwnd, header) || !SafeSetClipboardText(text)) return false;
        try
        {
            await Task.Delay(25);
            if (!IsCurrentTarget(hwnd, header) || SafeGetClipboardText() != text ||
                !IsCurrentTarget(hwnd) || !SendCtrlCombo(Win32Interop.VK_V)) return false;
            if (!pressEnterAfter) return true;
            await Task.Delay(55);
            return SendRawEnter(hwnd, header);
        }
        finally
        {
            if (previous != null) _ = RestoreClipboardDelayedAsync(text, previous);
        }
    }

    public static bool SendRawEnter(IntPtr hwnd, ulong header = 0) =>
        IsCurrentTarget(hwnd, header) && Win32Interop.SendKeyInputs(
            Win32Interop.MakeKeyInput(Win32Interop.VK_RETURN, keyUp: false),
            Win32Interop.MakeKeyInput(Win32Interop.VK_RETURN, keyUp: true));

    public static bool SafeSetClipboardText(string text)
    {
        for (int i = 0; i < 6; i++)
        {
            try
            {
                System.Windows.Clipboard.SetDataObject(text, copy: false);
                return true;
            }
            catch (COMException)
            {
                System.Threading.Thread.Sleep(20);
            }
            catch
            {
                return false;
            }
        }
        return false;
    }

    public static string? SafeGetClipboardText()
    {
        for (int i = 0; i < 6; i++)
        {
            try
            {
                if (System.Windows.Clipboard.ContainsText())
                {
                    return System.Windows.Clipboard.GetText();
                }
                return null;
            }
            catch (COMException)
            {
                System.Threading.Thread.Sleep(20);
            }
            catch
            {
                return null;
            }
        }
        return null;
    }

    private static bool SendCtrlCombo(ushort keyVk)
    {
        return Win32Interop.SendKeyInputs(
            Win32Interop.MakeKeyInput(Win32Interop.VK_CONTROL, keyUp: false),
            Win32Interop.MakeKeyInput(keyVk, keyUp: false),
            Win32Interop.MakeKeyInput(keyVk, keyUp: true),
            Win32Interop.MakeKeyInput(Win32Interop.VK_CONTROL, keyUp: true)
        );
    }

    private static async Task<bool> WaitForClipboardChangeAsync(uint seqBefore, int timeoutMs)
    {
        int elapsed = 0;
        while (elapsed < timeoutMs)
        {
            if (Win32Interop.GetClipboardSequenceNumber() != seqBefore)
            {
                return true;
            }
            await Task.Delay(15);
            elapsed += 15;
        }
        return Win32Interop.GetClipboardSequenceNumber() != seqBefore;
    }

    private static async Task RestoreClipboardDelayedAsync(string pastedText, string previousClipboardText)
    {
        await Task.Delay(400);
        try
        {
            var current = SafeGetClipboardText();
            if (current == pastedText)
            {
                SafeSetClipboardText(previousClipboardText);
            }
        }
        catch
        {
            // Ignore late clipboard errors
        }
    }
}
