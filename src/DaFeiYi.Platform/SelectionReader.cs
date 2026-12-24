using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using DaFeiYi.Core;
using WpfPoint = System.Windows.Point;

namespace DaFeiYi.Platform;

public sealed record SelectionResult(string Text, bool Password);

public static class SelectionReader
{
    private const int MaxAncestorDepth = 48;
    private static int _busy;

    public static async Task<SelectionResult> ReadAsync(IntPtr hwnd, WpfPoint point, WpfPoint? dragStart = null, bool preferPointer = true)
    {
        if (hwnd == IntPtr.Zero || Win32Native.IsOwnWindow(hwnd) || Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return new SelectionResult("", false);

        var tcs = new TaskCompletionSource<SelectionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.TrySetResult(Read(hwnd, point, dragStart ?? point, preferPointer)); }
            catch { tcs.TrySetResult(new SelectionResult("", false)); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        })
        { IsBackground = true, Name = "DaFeiYi UIA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var winner = await Task.WhenAny(tcs.Task, Task.Delay(1000)).ConfigureAwait(false);
        return winner == tcs.Task ? await tcs.Task.ConfigureAwait(false) : new SelectionResult("", false);
    }

    private static SelectionResult Read(IntPtr hwnd, WpfPoint point, WpfPoint dragStart, bool preferPointer)
    {
        var root = AutomationElement.FromHandle(hwnd);
        if (root is null) return new SelectionResult("", false);
        int rootPid = SafePid(root);
        UiRect? dragBox = preferPointer
            ? SelectionSpatialFilter.BuildDragBox(dragStart.X, dragStart.Y, point.X, point.Y)
            : null;

        var seen = new List<AutomationElement>();

        if (preferPointer)
        {
            // 1. Pointer-first deep ancestor walk (midpoint + mouse-up) reaches Chromium/Electron Document nodes (15–35 levels deep)
            //    and works across cross-process embedded WebView2/Electron frames hosted inside hwnd.
            var mid = new WpfPoint((dragStart.X + point.X) * 0.5, (dragStart.Y + point.Y) * 0.5);
            var fromMid = ProbePointAncestors(hwnd, root, mid, dragBox, seen);
            if (fromMid.Password || fromMid.Text.Length > 0) return fromMid;

            if ((mid - point).Length > 2)
            {
                var fromUp = ProbePointAncestors(hwnd, root, point, dragBox, seen);
                if (fromUp.Password || fromUp.Text.Length > 0) return fromUp;
            }

            // 2. Focused element + ancestors, strictly filtered to the dragged region so stale panes cannot hijack selection
            var fromFocus = ProbeFocusedAncestors(root, rootPid, dragBox, seen);
            if (fromFocus.Password || fromFocus.Text.Length > 0) return fromFocus;
        }
        else
        {
            // Keyboard / shortcut trigger: prefer FocusedElement + ancestors first, then pointer
            var fromFocus = ProbeFocusedAncestors(root, rootPid, null, seen);
            if (fromFocus.Password || fromFocus.Text.Length > 0) return fromFocus;

            var fromUp = ProbePointAncestors(hwnd, root, point, null, seen);
            if (fromUp.Password || fromUp.Text.Length > 0) return fromUp;
        }

        // 3. Spatially-pruned BFS fallback from window root (skips unrelated panes outside dragBox)
        var q = new Queue<AutomationElement>();
        q.Enqueue(root);
        int visited = 0;
        while (q.Count > 0 && visited++ < 260)
        {
            var e = q.Dequeue();
            if (SafeIsPassword(e)) continue;
            if (!AlreadySeen(seen, e))
            {
                seen.Add(e);
                var found = ReadTextPattern(e, dragBox);
                if (found.Text.Length > 0) return found;
            }

            AutomationElement? child;
            try { child = TreeWalker.ControlViewWalker.GetFirstChild(e); } catch { child = null; }
            int siblings = 0;
            while (child is not null && siblings++ < 45 && q.Count < 260)
            {
                if (dragBox is not UiRect box || SelectionSpatialFilter.ShouldDescend(box, SafeBounds(child)))
                    q.Enqueue(child);
                try { child = TreeWalker.ControlViewWalker.GetNextSibling(child); } catch { child = null; }
            }
        }
        return new SelectionResult("", false);
    }

    private static SelectionResult ProbePointAncestors(IntPtr hwnd, AutomationElement root, WpfPoint pt, UiRect? dragBox, List<AutomationElement> seen)
    {
        try
        {
            // Verify cursor point belongs to the target top-level window (supports cross-process child WebViews)
            if (Win32Native.RootAt(pt) != hwnd) return new SelectionResult("", false);
            var h = AutomationElement.FromPoint(pt);
            for (int i = 0; i < MaxAncestorDepth && h is not null; i++)
            {
                if (Automation.Compare(h, AutomationElement.RootElement)) break;
                if (SafeIsPassword(h)) return new SelectionResult("", true);
                if (!AlreadySeen(seen, h))
                {
                    seen.Add(h);
                    var found = ReadTextPattern(h, dragBox);
                    if (found.Text.Length > 0) return found;
                }
                if (Automation.Compare(h, root)) break;
                h = TreeWalker.ControlViewWalker.GetParent(h);
            }
        }
        catch { }
        return new SelectionResult("", false);
    }

    private static SelectionResult ProbeFocusedAncestors(AutomationElement root, int rootPid, UiRect? dragBox, List<AutomationElement> seen)
    {
        try
        {
            var f = AutomationElement.FocusedElement;
            if (f is null) return new SelectionResult("", false);
            if (rootPid != 0 && SafePid(f) != rootPid && !BelongsToRoot(f, root)) return new SelectionResult("", false);
            for (int i = 0; i < MaxAncestorDepth && f is not null; i++)
            {
                if (Automation.Compare(f, AutomationElement.RootElement)) break;
                if (SafeIsPassword(f)) return new SelectionResult("", true);
                if (!AlreadySeen(seen, f))
                {
                    seen.Add(f);
                    var found = ReadTextPattern(f, dragBox);
                    if (found.Text.Length > 0) return found;
                }
                if (Automation.Compare(f, root)) break;
                f = TreeWalker.ControlViewWalker.GetParent(f);
            }
        }
        catch { }
        return new SelectionResult("", false);
    }

    private static bool BelongsToRoot(AutomationElement el, AutomationElement root)
    {
        try
        {
            var cur = el;
            for (int i = 0; i < MaxAncestorDepth && cur is not null; i++)
            {
                if (Automation.Compare(cur, root)) return true;
                if (Automation.Compare(cur, AutomationElement.RootElement)) return false;
                cur = TreeWalker.ControlViewWalker.GetParent(cur);
            }
        }
        catch { }
        return false;
    }

    private static bool AlreadySeen(List<AutomationElement> seen, AutomationElement candidate)
    {
        foreach (var s in seen)
        {
            try { if (Automation.Compare(s, candidate)) return true; } catch { }
        }
        return false;
    }

    private static SelectionResult ReadTextPattern(AutomationElement e, UiRect? dragBox)
    {
        if (!e.TryGetCurrentPattern(TextPattern.Pattern, out object? obj) || obj is not TextPattern tp)
            return new SelectionResult("", false);

        TextPatternRange[] ranges;
        try { ranges = tp.GetSelection(); }
        catch { return new SelectionResult("", false); }
        if (ranges is null || ranges.Length == 0) return new SelectionResult("", false);

        UiRect elemRect = dragBox.HasValue ? SafeBounds(e) : UiRect.Empty;
        var sb = new StringBuilder();
        foreach (var range in ranges)
        {
            if (dragBox is UiRect box)
            {
                var rangeRects = SafeRangeBounds(range);
                if (!SelectionSpatialFilter.IsSelectionNearDrag(box, rangeRects, elemRect))
                    continue;
            }
            string part;
            try { part = range.GetText(6001); } catch { continue; }
            if (!string.IsNullOrWhiteSpace(part))
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append(part);
            }
            if (sb.Length > 6000) break;
        }
        return new SelectionResult(sb.ToString().Trim(), false);
    }

    private static int SafePid(AutomationElement e) { try { return e.Current.ProcessId; } catch { return 0; } }
    private static bool SafeIsPassword(AutomationElement e) { try { return e.Current.IsPassword; } catch { return false; } }

    private static UiRect SafeBounds(AutomationElement e)
    {
        try
        {
            Rect r = e.Current.BoundingRectangle;
            return r.IsEmpty ? UiRect.Empty : new UiRect(r.X, r.Y, r.Width, r.Height);
        }
        catch { return UiRect.Empty; }
    }

    private static List<UiRect> SafeRangeBounds(TextPatternRange range)
    {
        var list = new List<UiRect>();
        try
        {
            foreach (Rect r in range.GetBoundingRectangles())
                if (!r.IsEmpty) list.Add(new UiRect(r.X, r.Y, r.Width, r.Height));
        }
        catch { }
        return list;
    }
}
