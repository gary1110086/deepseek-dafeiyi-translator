using System.Text;
using System.Windows.Automation;
using WpfPoint = System.Windows.Point;

namespace DaFeiYi.Platform;

public sealed record SelectionResult(string Text, bool Password);

public static class SelectionReader
{
    private static int _busy;

    public static async Task<SelectionResult> ReadAsync(IntPtr hwnd, WpfPoint point)
    {
        if (hwnd == IntPtr.Zero || Win32Native.IsOwnWindow(hwnd) || Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return new SelectionResult("", false);

        var tcs = new TaskCompletionSource<SelectionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.TrySetResult(Read(hwnd, point)); }
            catch { tcs.TrySetResult(new SelectionResult("", false)); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        })
        { IsBackground = true, Name = "DaFeiYi UIA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var winner = await Task.WhenAny(tcs.Task, Task.Delay(1000)).ConfigureAwait(false);
        return winner == tcs.Task ? await tcs.Task.ConfigureAwait(false) : new SelectionResult("", false);
    }

    private static SelectionResult Read(IntPtr hwnd, WpfPoint point)
    {
        var root = AutomationElement.FromHandle(hwnd);
        if (root is null) return new SelectionResult("", false);

        var candidates = new List<AutomationElement>();
        try { var f = AutomationElement.FocusedElement; if (f is not null && f.Current.ProcessId == root.Current.ProcessId) candidates.Add(f); } catch { }
        try
        {
            var h = AutomationElement.FromPoint(point);
            for (int i = 0; i < 7 && h is not null && h.Current.ProcessId == root.Current.ProcessId; i++)
            {
                candidates.Add(h);
                h = TreeWalker.ControlViewWalker.GetParent(h);
            }
        }
        catch { }

        foreach (var c in candidates)
        {
            if (c.Current.IsPassword) return new SelectionResult("", true);
            var found = ReadTextPattern(c);
            if (found.Text.Length > 0) return found;
        }

        var q = new Queue<AutomationElement>();
        q.Enqueue(root);
        int visited = 0;
        while (q.Count > 0 && visited++ < 220)
        {
            var e = q.Dequeue();
            if (e.Current.IsPassword) continue;
            var found = ReadTextPattern(e);
            if (found.Text.Length > 0) return found;
            var child = TreeWalker.ControlViewWalker.GetFirstChild(e);
            int siblings = 0;
            while (child is not null && siblings++ < 35 && q.Count < 220)
            {
                q.Enqueue(child);
                child = TreeWalker.ControlViewWalker.GetNextSibling(child);
            }
        }
        return new SelectionResult("", false);
    }

    private static SelectionResult ReadTextPattern(AutomationElement e)
    {
        if (!e.TryGetCurrentPattern(TextPattern.Pattern, out object? obj) || obj is not TextPattern tp)
            return new SelectionResult("", false);
        var sb = new StringBuilder();
        foreach (var range in tp.GetSelection())
        {
            string part = range.GetText(6001);
            if (!string.IsNullOrWhiteSpace(part))
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append(part);
            }
            if (sb.Length > 6000) break;
        }
        return new SelectionResult(sb.ToString().Trim(), false);
    }
}
