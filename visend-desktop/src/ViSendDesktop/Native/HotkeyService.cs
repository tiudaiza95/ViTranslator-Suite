using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace ViSendDesktop.Native;

public sealed class HotkeyService : IDisposable
{
    public const int HOTKEY_TRANSLATE_SEND = 1;       // Alt + Enter
    public const int HOTKEY_TRANSLATE_INSERT = 2;     // Ctrl + Shift + Enter
    public const int HOTKEY_TOGGLE_STUDIO = 3;        // Ctrl + Shift + Y
    public const int HOTKEY_EXPLAIN_SELECTION = 4;    // Ctrl + Shift + Q
    public const int HOTKEY_TOGGLE_AUTO_ENTER = 5;    // Ctrl + Alt + V
    public const int HOTKEY_TOGGLE_OVERLAY = 6;       // Ctrl + Alt + T

    public const int HOTKEY_CAPTURE_CHAT = 7;         // Ctrl + Alt + S

    private HwndSource? _source;
    private readonly HashSet<int> _registeredIds = new();

    public event Action<int>? HotkeyPressed;
    public IReadOnlyCollection<int> RegisteredIds => _registeredIds;

    public void Initialize()
    {
        if (_source != null) return;

        var p = new HwndSourceParameters("ViSendHotkeySink")
        {
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);

        TryRegister(HOTKEY_TRANSLATE_SEND, Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT, Win32Interop.VK_RETURN);
        TryRegister(HOTKEY_TRANSLATE_INSERT, Win32Interop.MOD_CONTROL | Win32Interop.MOD_SHIFT | Win32Interop.MOD_NOREPEAT, Win32Interop.VK_RETURN);
        TryRegister(HOTKEY_TOGGLE_STUDIO, Win32Interop.MOD_CONTROL | Win32Interop.MOD_SHIFT | Win32Interop.MOD_NOREPEAT, (uint)'Y');
        TryRegister(HOTKEY_EXPLAIN_SELECTION, Win32Interop.MOD_CONTROL | Win32Interop.MOD_SHIFT | Win32Interop.MOD_NOREPEAT, (uint)'Q');
        TryRegister(HOTKEY_TOGGLE_AUTO_ENTER, Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT, (uint)'V');
        TryRegister(HOTKEY_CAPTURE_CHAT, Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT, (uint)'S');
        TryRegister(HOTKEY_TOGGLE_OVERLAY, Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT, (uint)'T');
    }

    private void TryRegister(int id, uint modifiers, uint vk)
    {
        if (_source == null) return;
        if (Win32Interop.RegisterHotKey(_source.Handle, id, modifiers, vk))
        {
            _registeredIds.Add(id);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            handled = true;
            HotkeyPressed?.Invoke(id);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_source != null)
        {
            foreach (var id in _registeredIds)
            {
                Win32Interop.UnregisterHotKey(_source.Handle, id);
            }
            _registeredIds.Clear();
            _source.RemoveHook(WndProc);
            _source.Dispose();
            _source = null;
        }
    }
}
