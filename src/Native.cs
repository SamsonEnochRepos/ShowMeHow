using System;
using System.Runtime.InteropServices;

namespace ShowMeHow;

[StructLayout(LayoutKind.Sequential)]
struct POINT { public int X, Y; }

static class Native
{
    public const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_HOTKEY = 0x312;
    public static readonly IntPtr TopMost = new(-1);

    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr hwnd, int x, int y, int w, int h, bool repaint);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int how);
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint Size, Time; }
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    public static double IdleSeconds()
    {
        var info = new LASTINPUTINFO { Size = 8 };
        GetLastInputInfo(ref info);
        return unchecked((uint)Environment.TickCount - info.Time) / 1000.0;
    }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    /// <summary>Does nothing on versions of Windows without dark title bars.</summary>
    public static void DarkTitleBar(IntPtr hwnd, bool dark) { int on = dark ? 1 : 0; DwmSetWindowAttribute(hwnd, 20, ref on, 4); }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    /// <summary>The window's visible edges, without the invisible resize border Windows adds.</summary>
    public static System.Drawing.Rectangle WindowRect(IntPtr hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, 9, out var r, 16) != 0 && !GetWindowRect(hwnd, out r)) return System.Drawing.Rectangle.Empty;
        return System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }
    /// <summary>False for windows that are hidden, or kept invisible until needed like the Start menu.</summary>
    public static bool IsShown(IntPtr hwnd) => IsWindowVisible(hwnd) && (DwmGetNumber(hwnd, 14, out int cloaked, 4) != 0 || cloaked == 0);
    [DllImport("UIAutomationCore.dll")] public static extern void UiaRegisterProviderCallback(IntPtr callback);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetNumber(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, System.Text.StringBuilder text, int max);
    [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr dialog, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, System.Text.StringBuilder l, uint flags, uint milliseconds, out IntPtr result);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("kernel32.dll")] public static extern bool AttachConsole(int pid);
    public static int ProcessAt(POINT p)
    {
        GetWindowThreadProcessId(WindowFromPoint(p), out int pid);
        return pid;
    }
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
}

/// <summary>Watches left and right clicks system-wide without blocking or changing them. Needs a message loop.</summary>
sealed class MouseWatcher : IDisposable
{
    readonly Native.HookProc _proc; // held so the GC cannot collect the callback
    readonly IntPtr _hook;

    public MouseWatcher(Action<int, POINT> onButton)
    {
        _proc = (code, w, l) =>
        {
            int msg = (int)w;
            if (code >= 0 && msg is Native.WM_LBUTTONDOWN or Native.WM_LBUTTONUP or Native.WM_RBUTTONDOWN or Native.WM_RBUTTONUP)
                onButton(msg, Marshal.PtrToStructure<POINT>(l));
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        _hook = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, _proc, Native.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new InvalidOperationException("Could not watch the mouse.");
    }

    public void Dispose() => Native.UnhookWindowsHookEx(_hook);
}

/// <summary>
/// Notices only the ways people open apps by keyboard: the Windows key, Windows key + S, Q or R, and Enter.
/// For every other key it says only that some key was pressed, never which one. Needs a message loop.
/// </summary>
sealed class KeyWatcher : IDisposable
{
    const int LeftWin = 0x5B, RightWin = 0x5C, EnterKey = 0x0D;
    readonly Native.HookProc _proc; // held so the GC cannot collect the callback
    readonly IntPtr _hook;
    bool _win, _alone, _enter;

    /// <param name="onOpen">Told how a panel was opened, in words for the guide.</param>
    /// <param name="onOther">Told that some other key went down, but not which.</param>
    public KeyWatcher(Action<string> onOpen, Action onEnter, Action? onOther = null)
    {
        _proc = (code, w, l) =>
        {
            if (code >= 0) Handle(Marshal.ReadInt32(l), down: (int)w is 0x100 or 0x104);
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        };

        void Handle(int key, bool down)
        {
            if (key is LeftWin or RightWin)
            {
                if (down) { if (!_win) _alone = true; _win = true; return; }
                _win = false;
                if (_alone) onOpen("Press the Windows key");
                return;
            }
            if (key == EnterKey)
            {
                bool first = down && !_enter; // holding the key down repeats it
                _enter = down;
                if (first && !_win) onEnter();
            }
            else if (down && !_win) onOther?.Invoke();
            if (!down || !_win) return;
            if (_alone && key is ('S' or 'Q' or 'R')) onOpen($"Press Windows key + {(char)key}");
            _alone = false;
        }

        _hook = Native.SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, _proc, Native.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new InvalidOperationException("Could not watch for the Windows key.");
    }

    public void Dispose() => Native.UnhookWindowsHookEx(_hook);
}
