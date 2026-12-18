using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace ViSendDesktop.Native;

public sealed class AutoEnterHook : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Action _onWhitelistedEnter;
    private readonly Win32Interop.LowLevelKeyboardProc _proc;

    private IntPtr _hookId = IntPtr.Zero;
    private volatile string[] _whitelist = Array.Empty<string>();
    private volatile bool _busy;

    public AutoEnterHook(Dispatcher dispatcher, Action onWhitelistedEnter)
    {
        _dispatcher = dispatcher;
        _onWhitelistedEnter = onWhitelistedEnter;
        _proc = HookCallback;
    }

    public bool IsInstalled => _hookId != IntPtr.Zero;

    public void SetWhitelist(IEnumerable<string> processNames)
    {
        _whitelist = (processNames ?? Array.Empty<string>())
            .Select(x => x.Trim())
            .Where(x => !string.IsNullOrEmpty(x))
            .ToArray();
    }

    public void SetBusy(bool busy) => _busy = busy;

    public void Install()
    {
        if (_hookId != IntPtr.Zero) return;
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        var modHandle = curModule != null
            ? Win32Interop.GetModuleHandle(curModule.ModuleName)
            : IntPtr.Zero;

        _hookId = Win32Interop.SetWindowsHookEx(Win32Interop.WH_KEYBOARD_LL, _proc, modHandle, 0);
    }

    public void Uninstall()
    {
        if (_hookId != IntPtr.Zero)
        {
            Win32Interop.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_busy &&
            wParam == (IntPtr)Win32Interop.WM_KEYDOWN)
        {
            var hookStruct = Marshal.PtrToStructure<Win32Interop.KBDLLHOOKSTRUCT>(lParam);

            // Only intercept physical plain Enter presses (not injected, not ours, no modifiers held)
            if (hookStruct.vkCode == Win32Interop.VK_RETURN &&
                (hookStruct.flags & 0x10) == 0 &&
                hookStruct.dwExtraInfo != Win32Interop.VISEND_EXTRA_INFO &&
                !Win32Interop.IsKeyDown(Win32Interop.VK_SHIFT) &&
                !Win32Interop.IsKeyDown(Win32Interop.VK_CONTROL) &&
                !Win32Interop.IsKeyDown(Win32Interop.VK_MENU))
            {
                if (IsForegroundWhitelisted())
                {
                    _dispatcher.BeginInvoke(_onWhitelistedEnter);
                    return new IntPtr(1); // Swallow Enter until translation/pass-through runs
                }
            }
        }

        return Win32Interop.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private bool IsForegroundWhitelisted()
    {
        var list = _whitelist;
        if (list.Length == 0) return false;

        var hwnd = Win32Interop.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;

        _ = Win32Interop.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return false;

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            var name = proc.ProcessName;
            foreach (var item in list)
            {
                if (name.Contains(item, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch
        {
            return false;
        }
        return false;
    }

    public void Dispose() => Uninstall();
}
