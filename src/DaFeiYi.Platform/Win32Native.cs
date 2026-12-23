using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DaFeiYi.Core;
using Microsoft.Win32;
using WpfClipboard = System.Windows.Clipboard;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace DaFeiYi.Platform;

public static class SystemTheme
{
    public static bool IsWindowsLightMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return true; }
    }

    public static string ResolveEffectiveTheme(string preference) => preference switch
    {
        "ocean" => "ocean",
        "paper" => "paper",
        "ink" => "ink",
        _ => IsWindowsLightMode() ? "ocean" : "ink"
    };
}

public static class BrowserLauncher
{
    public static void OpenOfficialChat()
    {
        string? chrome = null;
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe");
            if (key?.GetValue(null) is string path && !string.IsNullOrEmpty(path) && File.Exists(path)) { chrome = path; break; }
        }
        if (chrome is null)
        {
            foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                string p = Path.Combine(root, @"Google\Chrome\Application\chrome.exe");
                if (File.Exists(p)) { chrome = p; break; }
            }
        }
        var psi = chrome is null
            ? new ProcessStartInfo("https://chat.deepseek.com/") { UseShellExecute = true }
            : new ProcessStartInfo(chrome, "https://chat.deepseek.com/") { UseShellExecute = true };
        Process.Start(psi);
    }
}

public static class Win32Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public INPUTUNION Data; }
    [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public KEYBDINPUT Keyboard; [FieldOffset(0)] public MOUSEINPUT Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort VirtualKey, Scan; public uint Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint MouseData, Flags, Time; public UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint Size, Time; }

    public delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int kind, HookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string? name);

    private static readonly uint OwnPid = (uint)Environment.ProcessId;

    public static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
    public static WpfPoint Cursor() { GetCursorPos(out var p); return new WpfPoint(p.X, p.Y); }
    public static IntPtr RootAt(WpfPoint p) => GetAncestor(WindowFromPoint(new POINT { X = (int)p.X, Y = (int)p.Y }), 2);
    public static bool IsOwnWindow(IntPtr hwnd) { GetWindowThreadProcessId(hwnd, out uint pid); return pid == OwnPid; }
    public static bool CanReplaceTarget(IntPtr hwnd) => hwnd != IntPtr.Zero && IsWindow(hwnd) && IsWindowVisible(hwnd) && !IsOwnWindow(hwnd);
    public static uint InputStamp() { var i = new LASTINPUTINFO { Size = (uint)Marshal.SizeOf<LASTINPUTINFO>() }; return GetLastInputInfo(ref i) ? i.Time : 0; }
    public static bool ModifiersReleased() => ClipboardCapture.ModifiersClear(Down(0x11), Down(0x12), Down(0x10), Down(0x5B) || Down(0x5C));

    public static string ProcessName(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return ""; }
    }

    private static bool SameExecutable(uint first, uint second)
    {
        if (first == 0 || second == 0) return false;
        if (first == second) return true;
        try
        {
            using var a = Process.GetProcessById((int)first);
            using var b = Process.GetProcessById((int)second);
            return string.Equals(a.MainModule?.FileName, b.MainModule?.FileName, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static IntPtr Handle(Window w) => new WindowInteropHelper(w).Handle;
    public static WpfRect Bounds(Window w) { GetWindowRect(Handle(w), out var r); return new WpfRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }
    public static void RestoreFloating(Window w) { var h = Handle(w); if (h != IntPtr.Zero && (IsZoomed(h) || IsIconic(h))) ShowWindow(h, 4); }
    public static void MoveWithoutActivation(Window w, double x, double y) => SetWindowPos(Handle(w), IntPtr.Zero, (int)x, (int)y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    public static void MakeNonActivating(Window w) { var h = Handle(w); SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000); }
    public static void SetBounds(Window w, WpfRect b) => SetWindowPos(Handle(w), new IntPtr(-1), (int)b.X, (int)b.Y, (int)b.Width, (int)b.Height, 0x0040);

    public static void Clamp(Window window)
    {
        var hwnd = Handle(window);
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return;
        if (window.WindowState != WindowState.Normal || IsZoomed(hwnd)) return;
        var monitor = MonitorFromPoint(new POINT { X = (rect.Left + rect.Right) / 2, Y = (rect.Top + rect.Bottom) / 2 }, 2);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        int w = Math.Min(rect.Right - rect.Left, info.Work.Right - info.Work.Left - 24);
        int h = Math.Min(rect.Bottom - rect.Top, info.Work.Bottom - info.Work.Top - 24);
        int x = Math.Clamp(rect.Left, info.Work.Left + 12, Math.Max(info.Work.Left + 12, info.Work.Right - w - 12));
        int y = Math.Clamp(rect.Top, info.Work.Top + 12, Math.Max(info.Work.Top + 12, info.Work.Bottom - h - 12));
        if (x != rect.Left || y != rect.Top || w != rect.Right - rect.Left || h != rect.Bottom - rect.Top)
            SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, 0x0004 | 0x0010);
    }

    public static void Place(Window w, WpfPoint p)
    {
        var monitor = MonitorFromPoint(new POINT { X = (int)p.X, Y = (int)p.Y }, 2);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(monitor, ref info);
        uint dx = 96, dy = 96;
        try { GetDpiForMonitor(monitor, 0, out dx, out dy); } catch { }
        double scale = dx / 96.0;
        int width = (int)Math.Min(w.Width * scale, info.Work.Right - info.Work.Left - 24);
        int height = (int)Math.Min(w.Height * scale, info.Work.Bottom - info.Work.Top - 24);
        var (nx, ny) = WindowPlacement.PlaceNear(p.X, p.Y, width, height, info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
        SetWindowPos(Handle(w), new IntPtr(-1), (int)nx, (int)ny, width, height, 0x10 | 0x40);
    }

    private static uint SendCopyKeys(UIntPtr copyTag)
    {
        uint stamp = unchecked((uint)Environment.TickCount);
        if (stamp == 0) stamp = 1;
        ushort[] codes = [0x11, 0x43, 0x43, 0x11];
        var keys = new INPUT[4];
        for (int i = 0; i < 4; i++)
            keys[i] = new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { VirtualKey = codes[i], Flags = i >= 2 ? 2u : 0u, Time = stamp, Extra = copyTag } } };
        if (SendInput(4, keys, Marshal.SizeOf<INPUT>()) != 4)
            throw new InvalidOperationException("当前窗口拒绝复制，请手动 Ctrl+C 后按剪贴板快捷键。");
        return stamp;
    }

    public static async Task<string> TryCopySelectionAsync(IntPtr target)
    {
        for (int i = 0; i < 20 && !ModifiersReleased(); i++) await Task.Delay(35);
        if (!ModifiersReleased() || GetForegroundWindow() != target) return "";
        GetWindowThreadProcessId(target, out uint targetPid);
        using var guard = new CopyInputGuard();
        if (!guard.Ready) return "";
        uint before = GetClipboardSequenceNumber();
        SendCopyKeys(guard.Tag);
        string text = "";
        for (int i = 0; i < 16; i++)
        {
            await Task.Delay(35);
            uint copied = GetClipboardSequenceNumber();
            GetWindowThreadProcessId(GetClipboardOwner(), out uint ownerPid);
            if (!ClipboardCapture.CanAccept(before, copied, ownerPid, targetPid, GetForegroundWindow() == target, guard.Unchanged, SameExecutable(ownerPid, targetPid)))
            {
                if (copied != before || GetForegroundWindow() != target || !guard.Unchanged) return "";
                continue;
            }
            uint ack = InputStamp();
            try { if (WpfClipboard.ContainsText()) text = WpfClipboard.GetText(); } catch { return ""; }
            if (GetClipboardSequenceNumber() != copied || InputStamp() != ack || !guard.Unchanged || GetForegroundWindow() != target) return "";
            break;
        }
        return text.Trim();
    }

    private static bool SendPasteKeys()
    {
        ushort[] codes = [0x11, 0x56, 0x56, 0x11]; // Ctrl down, V down, V up, Ctrl up
        var keys = new INPUT[4];
        for (int i = 0; i < 4; i++)
            keys[i] = new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { VirtualKey = codes[i], Flags = i >= 2 ? 2u : 0u } } };
        return SendInput(4, keys, Marshal.SizeOf<INPUT>()) == 4;
    }

    public static async Task<bool> ReplaceSelectionInWindowAsync(IntPtr target, string replacement)
    {
        if (string.IsNullOrEmpty(replacement)) return false;

        string? backupText = null;
        bool hasBackup = false;
        try
        {
            if (WpfClipboard.ContainsText()) { backupText = WpfClipboard.GetText(); hasBackup = true; }
            WpfClipboard.SetText(replacement);
        }
        catch { return false; }

        uint pasteSeq = GetClipboardSequenceNumber();
        if (!CanReplaceTarget(target)) return false;

        // Wait briefly so Ctrl+Enter shortcut keys are released before sending Ctrl+V
        for (int i = 0; i < 18 && !ModifiersReleased(); i++) await Task.Delay(25);
        if (!CanReplaceTarget(target)) return false;

        SetForegroundWindow(target);
        bool focused = false;
        for (int i = 0; i < 12; i++)
        {
            if (GetForegroundWindow() == target) { focused = true; break; }
            await Task.Delay(20);
        }
        if (!focused) return false;

        if (!SendPasteKeys()) return false;

        // Allow target editor to consume WM_PASTE, then silently restore user's previous clipboard
        if (hasBackup && backupText is not null)
        {
            await Task.Delay(170);
            if (GetClipboardSequenceNumber() == pasteSeq)
            {
                try { WpfClipboard.SetText(backupText); } catch { }
            }
        }
        return true;
    }
}

public sealed class CopyInputGuard : IDisposable
{
    public UIntPtr Tag { get; } = new(BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0));
    private readonly Win32Native.HookProc _mouseCb, _keyCb;
    private IntPtr _mouseHook, _keyHook;
    private long _changes;

    public bool Ready => _mouseHook != IntPtr.Zero && _keyHook != IntPtr.Zero;
    public bool Unchanged => Interlocked.Read(ref _changes) == 0;

    public CopyInputGuard()
    {
        _mouseCb = OnMouse;
        _keyCb = OnKey;
        var mod = Win32Native.GetModuleHandle(null);
        _mouseHook = Win32Native.SetWindowsHookEx(14, _mouseCb, mod, 0);
        _keyHook = Win32Native.SetWindowsHookEx(13, _keyCb, mod, 0);
    }

    private IntPtr OnMouse(int code, IntPtr msg, IntPtr data) { if (code >= 0) Interlocked.Increment(ref _changes); return Win32Native.CallNextHookEx(_mouseHook, code, msg, data); }
    private IntPtr OnKey(int code, IntPtr msg, IntPtr data)
    {
        if (code >= 0)
        {
            uint flags = unchecked((uint)Marshal.ReadInt32(data, 8));
            ulong tag = unchecked((ulong)Marshal.ReadInt64(data, 16));
            if ((flags & 0x10) == 0 || tag != Tag.ToUInt64()) Interlocked.Increment(ref _changes);
        }
        return Win32Native.CallNextHookEx(_keyHook, code, msg, data);
    }

    public void Dispose()
    {
        if (_mouseHook != IntPtr.Zero) Win32Native.UnhookWindowsHookEx(_mouseHook);
        if (_keyHook != IntPtr.Zero) Win32Native.UnhookWindowsHookEx(_keyHook);
        _mouseHook = _keyHook = IntPtr.Zero;
    }
}

public sealed class InputActionObserver : IDisposable
{
    private readonly Win32Native.HookProc _mouseCb, _keyCb;
    private readonly Dispatcher _dispatcher;
    private IntPtr _mouseHook, _keyHook;
    private bool _disposed;

    public long Sequence { get; private set; }
    public event Action<long, int, WpfPoint>? Acted;

    public InputActionObserver(Dispatcher ui)
    {
        _dispatcher = ui;
        _mouseCb = OnMouse;
        _keyCb = OnKey;
        var mod = Win32Native.GetModuleHandle(null);
        _mouseHook = Win32Native.SetWindowsHookEx(14, _mouseCb, mod, 0);
        _keyHook = Win32Native.SetWindowsHookEx(13, _keyCb, mod, 0);
    }

    private void Notify(int kind, WpfPoint pt)
    {
        long seq = ++Sequence;
        if (!_disposed && !_dispatcher.HasShutdownStarted)
            _dispatcher.BeginInvoke(() => { if (!_disposed) Acted?.Invoke(seq, kind, pt); });
    }

    private IntPtr OnMouse(int code, IntPtr msg, IntPtr data)
    {
        if (code >= 0)
        {
            int m = msg.ToInt32();
            if (m is 0x20A or 0x20E) Notify(1, Win32Native.Cursor());
            else if (m is 0x201 or 0x204 or 0x207 or 0x20B) Notify(2, Win32Native.Cursor());
        }
        return Win32Native.CallNextHookEx(_mouseHook, code, msg, data);
    }

    private IntPtr OnKey(int code, IntPtr msg, IntPtr data)
    {
        if (code >= 0 && msg.ToInt32() is 0x100 or 0x104)
        {
            int k = Marshal.ReadInt32(data);
            if (k is not (0x10 or 0x11 or 0x12 or 0x5B or 0x5C) && (k < 0xA0 || k > 0xA5)) Notify(1, Win32Native.Cursor());
        }
        return Win32Native.CallNextHookEx(_keyHook, code, msg, data);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_mouseHook != IntPtr.Zero) Win32Native.UnhookWindowsHookEx(_mouseHook);
        if (_keyHook != IntPtr.Zero) Win32Native.UnhookWindowsHookEx(_keyHook);
        _mouseHook = _keyHook = IntPtr.Zero;
        Acted = null;
    }
}
