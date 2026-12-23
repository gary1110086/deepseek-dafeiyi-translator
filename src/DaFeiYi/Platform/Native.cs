using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace LightTranslate {
    internal static class Native {
        [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] internal struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] internal struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint Type; public INPUTUNION Data; }
        [StructLayout(LayoutKind.Explicit)] struct INPUTUNION { [FieldOffset(0)] public KEYBDINPUT Keyboard; [FieldOffset(0)] public MOUSEINPUT Mouse; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort VirtualKey, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int X, Y; public uint MouseData, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint Size, Time; }
        internal delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT point, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] internal static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
        [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWindowsHookEx(int kind, HookProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] internal static extern ulong GetTickCount64();
#if INCLUDE_TESTS
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
#endif
        static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;
        static uint InputStamp() { var info = new LASTINPUTINFO { Size = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) }; return GetLastInputInfo(ref info) ? info.Time : 0; }
        internal static uint InputActivityStamp() { return InputStamp(); }
        internal static bool ModifiersReleased() { return ClipboardCapture.ModifiersClear(Down(0x11), Down(0x12), Down(0x10), Down(0x5B) || Down(0x5C)); }
        public static Point Cursor() { POINT p; GetCursorPos(out p); return new Point(p.X, p.Y); }
        public static IntPtr RootAt(Point p) { return GetAncestor(WindowFromPoint(new POINT { X = (int)p.X, Y = (int)p.Y }), 2); }
        public static bool IsOwnWindow(IntPtr hwnd) { uint pid; GetWindowThreadProcessId(hwnd, out pid); return pid == OwnPid; }
        public static bool Down(int key) { return (GetAsyncKeyState(key) & 0x8000) != 0; }
        public static string ProcessName(IntPtr hwnd) { uint pid; GetWindowThreadProcessId(hwnd, out pid); try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; } }
        static bool SameExecutable(uint first, uint second) {
            if (first == 0 || second == 0) return false; if (first == second) return true;
            try { using (var a = Process.GetProcessById((int)first)) using (var b = Process.GetProcessById((int)second)) return string.Equals(a.MainModule.FileName, b.MainModule.FileName, StringComparison.OrdinalIgnoreCase); } catch { return false; }
        }
        static IntPtr Handle(Window w) { return new WindowInteropHelper(w).Handle; }
        internal static Rect Bounds(Window window) { RECT r; GetWindowRect(Handle(window), out r); return new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }
        internal static void RestoreFloating(Window window) { var h = Handle(window); if (h != IntPtr.Zero && (IsZoomed(h) || IsIconic(h))) ShowWindow(h, 4); }
        internal static void MoveWithoutActivation(Window window, double x, double y) { SetWindowPos(Handle(window), IntPtr.Zero, (int)x, (int)y, 0, 0, 0x0001 | 0x0004 | 0x0010); }
        internal static void MakeNonActivating(Window window) { var h = Handle(window); SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000); }
        internal static void SetBounds(Window window, Rect b) { SetWindowPos(Handle(window), new IntPtr(-1), (int)b.X, (int)b.Y, (int)b.Width, (int)b.Height, 0x0040); }
        internal static void Clamp(Window window) {
            var hwnd = Handle(window); RECT rect; if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out rect)) return;
            if (window.WindowState != WindowState.Normal || IsZoomed(hwnd)) return;
            var monitor = MonitorFromPoint(new POINT { X = (rect.Left + rect.Right) / 2, Y = (rect.Top + rect.Bottom) / 2 }, 2);
            var info = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) }; if (!GetMonitorInfo(monitor, ref info)) return;
            int w = Math.Min(rect.Right - rect.Left, info.Work.Right - info.Work.Left - 24), h = Math.Min(rect.Bottom - rect.Top, info.Work.Bottom - info.Work.Top - 24);
            int x = LocalStore.Clamp(rect.Left, info.Work.Left + 12, info.Work.Right - w - 12), y = LocalStore.Clamp(rect.Top, info.Work.Top + 12, info.Work.Bottom - h - 12);
            if (x != rect.Left || y != rect.Top || w != rect.Right - rect.Left || h != rect.Bottom - rect.Top) SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, 0x0004 | 0x0010);
        }
        public static void Place(Window w, Point p) {
            var monitor = MonitorFromPoint(new POINT { X = (int)p.X, Y = (int)p.Y }, 2);
            var info = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) }; GetMonitorInfo(monitor, ref info);
            uint dx = 96, dy = 96; try { GetDpiForMonitor(monitor, 0, out dx, out dy); } catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            double scale = dx / 96.0;
            int width = (int)Math.Min(w.Width * scale, info.Work.Right - info.Work.Left - 24), height = (int)Math.Min(w.Height * scale, info.Work.Bottom - info.Work.Top - 24);
            var pos = Geometry.Place(p.X, p.Y, width, height, info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
            SetWindowPos(Handle(w), new IntPtr(-1), (int)pos.X, (int)pos.Y, width, height, 0x10 | 0x40);
        }
        static uint CopyKeys(UIntPtr copyTag) {
            uint stamp = unchecked((uint)Environment.TickCount); if (stamp == 0) stamp = 1;
            ushort[] codes = { 0x11, 0x43, 0x43, 0x11 }; var keys = new INPUT[4];
            for (int i = 0; i < 4; i++) keys[i] = new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { VirtualKey = codes[i], Flags = i >= 2 ? 2u : 0u, Time = stamp, Extra = copyTag } } };
            if (SendInput(4, keys, Marshal.SizeOf(typeof(INPUT))) != 4) throw new InvalidOperationException("当前窗口拒绝复制，请手动 Ctrl+C 后按剪贴板快捷键。");
            return stamp;
        }
        internal static string CopyDiagnostic = "";
        public static async Task<string> TryCopySelection(IntPtr target) {
            CopyDiagnostic = "";
            for (int i = 0; i < 20 && !ModifiersReleased(); i++) await Task.Delay(35);
            if (!ModifiersReleased() || GetForegroundWindow() != target) { CopyDiagnostic = "focus or modifiers"; return ""; }
            uint targetPid; GetWindowThreadProcessId(target, out targetPid);
            using (var inputGuard = new CopyInputGuard()) {
                if (!inputGuard.Ready) { CopyDiagnostic = "copy input guard unavailable"; return ""; }
                uint before = GetClipboardSequenceNumber(), inputStamp = CopyKeys(inputGuard.Tag);
                string text = "";
                for (int i = 0; i < 16; i++) {
                    await Task.Delay(35);
                    uint copied = GetClipboardSequenceNumber(), ownerPid; GetWindowThreadProcessId(GetClipboardOwner(), out ownerPid);
                    if (!ClipboardCapture.CanAccept(before, copied, ownerPid, targetPid, GetForegroundWindow() == target, inputGuard.Unchanged, SameExecutable(ownerPid, targetPid))) {
                        if (copied != before || GetForegroundWindow() != target || !inputGuard.Unchanged) { CopyDiagnostic = "seq changed=" + (copied != before) + ", owner=" + ownerPid + ", target=" + targetPid + ", no intervening input=" + inputGuard.Unchanged + ", requested stamp=" + inputStamp + ", observed stamp=" + InputStamp() + ", foreground=" + (GetForegroundWindow() == target); return ""; }
                        continue;
                    }
                    uint ackStamp = InputStamp();
                    try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { return ""; }
                    if (GetClipboardSequenceNumber() != copied || InputStamp() != ackStamp || !inputGuard.Unchanged || GetForegroundWindow() != target) return "";
                    break;
                }
                return text.Trim();
            }
        }
#if INCLUDE_TESTS
        static void SendKeys(params ushort[] codes) {
            int half = codes.Length / 2; var keys = new INPUT[codes.Length];
            for (int i = 0; i < codes.Length; i++) keys[i] = new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBDINPUT { VirtualKey = codes[i], Flags = i >= half ? 2u : 0u } } };
            SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(INPUT)));
        }
        static void SendMouse(uint flags, uint data = 0) { var i = new INPUT { Type = 0, Data = new INPUTUNION { Mouse = new MOUSEINPUT { Flags = flags, MouseData = data } } }; SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }
        internal static async Task TestClick(Point p) { SetCursorPos((int)p.X, (int)p.Y); await Task.Delay(80); SendMouse(2); await Task.Delay(100); SendMouse(4); }
        internal static async Task TestDrag(IntPtr hwnd, Point from, Point to) {
            if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd); await Task.Delay(200); SetCursorPos((int)from.X, (int)from.Y); SendMouse(2); await Task.Delay(120);
            for (int i = 1; i <= 10; i++) { SetCursorPos((int)(from.X + (to.X - from.X) * i / 10), (int)(from.Y + (to.Y - from.Y) * i / 10)); await Task.Delay(30); }
            SendMouse(4);
        }
        internal static void TestHotkeyD() { SendKeys(0x11, 0x12, 0x44, 0x44, 0x12, 0x11); }
        internal static void TestHotkeyS() { SendKeys(0x11, 0x12, 0x53, 0x53, 0x12, 0x11); }
        internal static void TestRestoreCursor(Point p) { SetCursorPos((int)p.X, (int)p.Y); }
        internal static void TestKey(ushort key) { SendKeys(key, key); }
        internal static void TestSelectAll() { SendKeys(0x11, 0x41, 0x41, 0x11); }
        internal static void TestWheel() { var i = new INPUT { Type = 0, Data = new INPUTUNION { Mouse = new MOUSEINPUT { Flags = 0x0800, MouseData = 120 } } }; if (SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))) != 1) throw new InvalidOperationException("Test wheel input rejected"); }
        internal static void TestFocus(IntPtr hwnd) { SetForegroundWindow(hwnd); }
#endif
    }
}
