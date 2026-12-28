using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ViSendDesktop.Native;

public static class ClipboardBridge
{
    public sealed record CapturedInput(string Text, string? PreviousClipboardText);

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

    public static async Task<CapturedInput> CaptureTextFromFocusedInputAsync(bool selectAll)
    {
        await ReleaseStuckModifiersAsync();

        string? previousClip = SafeGetClipboardText();
        uint seqBefore = Win32Interop.GetClipboardSequenceNumber();

        // Set sentinel so even copying identical text to previousClip changes sequence number
        SafeSetClipboardText(string.Empty);
        seqBefore = Win32Interop.GetClipboardSequenceNumber();

        if (selectAll)
        {
            SendCtrlCombo(Win32Interop.VK_A);
            await Task.Delay(40);
        }

        SendCtrlCombo(Win32Interop.VK_C);

        bool changed = await WaitForClipboardChangeAsync(seqBefore, 320);
        string copied = changed ? (SafeGetClipboardText() ?? string.Empty) : string.Empty;

        if (selectAll && string.IsNullOrEmpty(copied))
        {
            // Retry once in case UniKey/EVKey or the target chat app delayed focus/selection
            await Task.Delay(45);
            SafeSetClipboardText(string.Empty);
            seqBefore = Win32Interop.GetClipboardSequenceNumber();
            SendCtrlCombo(Win32Interop.VK_A);
            await Task.Delay(45);
            SendCtrlCombo(Win32Interop.VK_C);
            changed = await WaitForClipboardChangeAsync(seqBefore, 280);
            copied = changed ? (SafeGetClipboardText() ?? string.Empty) : string.Empty;
        }

        if (string.IsNullOrEmpty(copied) && !string.IsNullOrEmpty(previousClip))
        {
            // Restore immediately if nothing was copied
            SafeSetClipboardText(previousClip);
        }

        return new CapturedInput(copied, previousClip);
    }

    public static Task<CapturedInput> CaptureSelectionAsync() =>
        CaptureTextFromFocusedInputAsync(selectAll: false);

    public static async Task PasteTextAsync(string text, bool pressEnterAfter, string? previousClipboardText)
    {
        await ReleaseStuckModifiersAsync();

        if (!SafeSetClipboardText(text))
        {
            return;
        }

        await Task.Delay(25);
        SendCtrlCombo(Win32Interop.VK_V);
        await Task.Delay(55);

        if (pressEnterAfter)
        {
            SendRawEnter();
        }

        if (previousClipboardText != null)
        {
            _ = RestoreClipboardDelayedAsync(text, previousClipboardText);
        }
    }

    public static void SendRawEnter()
    {
        Win32Interop.SendKeyInputs(
            Win32Interop.MakeKeyInput(Win32Interop.VK_RETURN, keyUp: false),
            Win32Interop.MakeKeyInput(Win32Interop.VK_RETURN, keyUp: true)
        );
    }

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

    private static void SendCtrlCombo(ushort keyVk)
    {
        Win32Interop.SendKeyInputs(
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
