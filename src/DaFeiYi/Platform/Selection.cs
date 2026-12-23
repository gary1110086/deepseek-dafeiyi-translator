using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;

namespace LightTranslate {
    public class ChipLifetime {
        long created, lastNear, farSince = -1; bool approached;
        public void Start(long now) { created = lastNear = now; farSince = -1; approached = false; }
        public bool ShouldHide(long now, bool near, bool far, bool focusChanged, bool action) {
            if (focusChanged || action) return true;
            if (near) { lastNear = now; farSince = -1; approached = true; return false; }
            if (far) { if (farSince < 0) farSince = now; if (now - farSince >= 220) return true; } else farSince = -1;
            return approached ? now - lastNear >= 550 : now - created >= 2300;
        }
    }

    internal sealed class CopyInputGuard : IDisposable {
        internal readonly UIntPtr Tag = new UIntPtr(BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0));
        readonly Native.HookProc mouseCb, keyCb; IntPtr mouseHook, keyHook; long changes;
        internal bool Ready { get { return mouseHook != IntPtr.Zero && keyHook != IntPtr.Zero; } }
        internal bool Unchanged { get { return Interlocked.Read(ref changes) == 0; } }
        internal CopyInputGuard() {
            mouseCb = Mouse; keyCb = Keyboard; var mod = Native.GetModuleHandle(null);
            mouseHook = Native.SetWindowsHookEx(14, mouseCb, mod, 0); keyHook = Native.SetWindowsHookEx(13, keyCb, mod, 0);
        }
        IntPtr Mouse(int code, IntPtr msg, IntPtr data) { if (code >= 0) Interlocked.Increment(ref changes); return Native.CallNextHookEx(mouseHook, code, msg, data); }
        IntPtr Keyboard(int code, IntPtr msg, IntPtr data) {
            if (code >= 0) { uint flags = unchecked((uint)Marshal.ReadInt32(data, 8)); ulong tag = unchecked((ulong)Marshal.ReadInt64(data, 16)); if ((flags & 0x10) == 0 || tag != Tag.ToUInt64()) Interlocked.Increment(ref changes); }
            return Native.CallNextHookEx(keyHook, code, msg, data);
        }
        public void Dispose() { if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook); if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook); mouseHook = keyHook = IntPtr.Zero; }
    }

    internal sealed class InputActionObserver : IDisposable {
        readonly Native.HookProc mouseCb, keyCb; readonly Dispatcher dispatcher; IntPtr mouseHook, keyHook; bool disposed;
        public long Sequence { get; private set; }
        public event Action<long, int, Point> Acted;
        public bool Ready { get { return mouseHook != IntPtr.Zero && keyHook != IntPtr.Zero; } }
        public InputActionObserver(Dispatcher ui) {
            dispatcher = ui; mouseCb = Mouse; keyCb = Keyboard; var mod = Native.GetModuleHandle(null);
            mouseHook = Native.SetWindowsHookEx(14, mouseCb, mod, 0); keyHook = Native.SetWindowsHookEx(13, keyCb, mod, 0);
        }
        void Notify(int kind, Point pt) { long seq = ++Sequence; if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(new Action(delegate { if (!disposed && Acted != null) Acted(seq, kind, pt); })); }
        IntPtr Mouse(int code, IntPtr msg, IntPtr data) {
            if (code >= 0) { int m = msg.ToInt32(); if (m == 0x20A || m == 0x20E) Notify(1, Native.Cursor()); else if (m == 0x201 || m == 0x204 || m == 0x207 || m == 0x20B) Notify(2, Native.Cursor()); }
            return Native.CallNextHookEx(mouseHook, code, msg, data);
        }
        IntPtr Keyboard(int code, IntPtr msg, IntPtr data) {
            if (code >= 0 && (msg.ToInt32() == 0x100 || msg.ToInt32() == 0x104)) { int k = Marshal.ReadInt32(data); if (k != 0x10 && k != 0x11 && k != 0x12 && k != 0x5B && k != 0x5C && (k < 0xA0 || k > 0xA5)) Notify(1, Native.Cursor()); }
            return Native.CallNextHookEx(keyHook, code, msg, data);
        }
        public void Dispose() { if (disposed) return; disposed = true; if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook); if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook); mouseHook = keyHook = IntPtr.Zero; Acted = null; }
    }

    public static class CopyFallbackPolicy {
        static string Name(string name) { name = (name ?? "").Trim(); return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name; }
        public static bool Allows(Settings settings, string process) {
            if (!settings.CopyFallbackEnabled || string.IsNullOrWhiteSpace(process)) return false;
            return (settings.CopyApplications ?? "").Split(new[] { ',', ';', '\r', '\n', '，' }, StringSplitOptions.RemoveEmptyEntries).Any(item => string.Equals(Name(item), Name(process), StringComparison.OrdinalIgnoreCase));
        }
    }

    public class RecognizedWord { public string Text; public Rect Bounds; public int Line; }
    public class OcrDocument {
        public List<RecognizedWord> Words = new List<RecognizedWord>();
        public static OcrDocument TestDocument() {
            return new OcrDocument { Words = new List<RecognizedWord> {
                new RecognizedWord { Text = "Spin", Bounds = new Rect(0, 10, 40, 20), Line = 0 }, new RecognizedWord { Text = "orbit", Bounds = new Rect(55, 10, 40, 20), Line = 0 },
                new RecognizedWord { Text = "torque", Bounds = new Rect(105, 10, 60, 20), Line = 0 }, new RecognizedWord { Text = "Switching", Bounds = new Rect(0, 50, 48, 20), Line = 1 },
                new RecognizedWord { Text = "dynamics", Bounds = new Rect(60, 50, 70, 20), Line = 1 } } };
        }
        int At(Point point) {
            int best = -1; double distance = 12;
            for (int i = 0; i < Words.Count; i++) {
                var box = Words[i].Bounds; double dx = Math.Max(Math.Max(box.Left - point.X, point.X - box.Right), 0), dy = Math.Max(Math.Max(box.Top - point.Y, point.Y - box.Bottom), 0);
                double d = Math.Sqrt(dx * dx + dy * dy); if (d <= distance) { best = i; distance = d; if (d == 0) break; }
            }
            return best;
        }
        public IList<int> Indices(Point first, Point last, bool rectangle) {
            var found = new List<int>();
            if (rectangle) {
                var region = new Rect(first, last);
                for (int i = 0; i < Words.Count; i++) { var b = Words[i].Bounds; if (region.Contains(new Point(b.Left + b.Width / 2, b.Top + b.Height / 2))) found.Add(i); }
            } else {
                int s = At(first), e = At(last); if (s < 0 || e < 0) return found;
                for (int i = Math.Min(s, e); i <= Math.Max(s, e); i++) found.Add(i);
            }
            return found;
        }
        static bool Han(char c) { return c >= 0x3400 && c <= 0x9fff; }
        public string Text(IEnumerable<int> indices) {
            var text = new StringBuilder(); int lastLine = -1;
            foreach (int i in indices) {
                var w = Words[i]; if (string.IsNullOrEmpty(w.Text)) continue;
                if (text.Length > 0) { if (lastLine != w.Line) text.Append('\n'); else if (!(Han(text[text.Length - 1]) && Han(w.Text[0]))) text.Append(' '); }
                text.Append(w.Text); lastLine = w.Line;
            }
            return text.ToString();
        }
        public string Select(Point first, Point last, bool rectangle) { return Text(Indices(first, last, rectangle)); }
    }

    public class SelectionResult { public string Text = ""; public bool Password; }
    public class SelectionService {
        static int busy;
        public static async Task<SelectionResult> ReadAsync(IntPtr hwnd, Point point) {
            if (hwnd == IntPtr.Zero || Native.IsOwnWindow(hwnd) || Interlocked.CompareExchange(ref busy, 1, 0) != 0) return new SelectionResult();
            var tcs = new TaskCompletionSource<SelectionResult>();
            var thread = new Thread(delegate () {
                try { tcs.TrySetResult(Read(hwnd, point)); }
                catch (Exception) { tcs.TrySetResult(new SelectionResult()); }
                finally { Interlocked.Exchange(ref busy, 0); }
            }) { IsBackground = true, Name = "LightTranslate UIA" };
            thread.SetApartmentState(ApartmentState.STA); thread.Start();
            return await Task.WhenAny(tcs.Task, Task.Delay(1000)) == tcs.Task ? await tcs.Task : new SelectionResult();
        }
        static SelectionResult Read(IntPtr hwnd, Point point) {
            var root = AutomationElement.FromHandle(hwnd); if (root == null) return new SelectionResult();
            var candidates = new List<AutomationElement>();
            try { var f = AutomationElement.FocusedElement; if (f != null && f.Current.ProcessId == root.Current.ProcessId) candidates.Add(f); } catch { }
            try { var h = AutomationElement.FromPoint(point); for (int i = 0; i < 7 && h != null && h.Current.ProcessId == root.Current.ProcessId; i++) { candidates.Add(h); h = TreeWalker.ControlViewWalker.GetParent(h); } } catch { }
            foreach (var c in candidates) { if (c.Current.IsPassword) return new SelectionResult { Password = true }; var f = Selected(c); if (f.Text.Length > 0) return f; }
            var q = new Queue<AutomationElement>(); q.Enqueue(root); int visited = 0;
            while (q.Count > 0 && visited++ < 220) {
                var e = q.Dequeue(); if (e.Current.IsPassword) continue;
                var f = Selected(e); if (f.Text.Length > 0) return f;
                var child = TreeWalker.ControlViewWalker.GetFirstChild(e); int siblings = 0;
                while (child != null && siblings++ < 35 && q.Count < 220) { q.Enqueue(child); child = TreeWalker.ControlViewWalker.GetNextSibling(child); }
            }
            return new SelectionResult();
        }
        static SelectionResult Selected(AutomationElement e) {
            object obj; if (!e.TryGetCurrentPattern(TextPattern.Pattern, out obj)) return new SelectionResult();
            var text = new StringBuilder();
            foreach (var range in ((TextPattern)obj).GetSelection()) {
                string part = range.GetText(6001);
                if (!string.IsNullOrWhiteSpace(part)) { if (text.Length > 0) text.AppendLine(); text.Append(part); }
                if (text.Length > 6000) break;
            }
            return new SelectionResult { Text = text.ToString().Trim() };
        }
    }
}
