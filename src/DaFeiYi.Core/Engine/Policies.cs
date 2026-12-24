using System.Text.RegularExpressions;

namespace DaFeiYi.Core;

public enum SelectionAction { Ignore, Button, Translate, TooLong }

public static class ClipboardCapture
{
    public static bool ModifiersClear(bool ctrl, bool alt, bool shift, bool win) => !ctrl && !alt && !shift && !win;
    public static bool CanAccept(uint before, uint after, uint owner, uint target, bool fg, bool input, bool sameExe = false) =>
        before != after && owner != 0 && (owner == target || sameExe) && fg && input;
}

public sealed class ClipboardWatchPolicy
{
    private uint _seq;
    private long _due;
    private string _last = "";

    public void Reset(uint current) { _seq = current; _due = 0; }

    public bool ShouldRead(uint current, long now, bool enabled, bool own)
    {
        if (!enabled || own || current == 0) { Reset(current); return false; }
        if (current != _seq) { _seq = current; _due = now + 300; }
        return _due > 0 && now >= _due;
    }

    public SelectionAction Accept(string? text)
    {
        _due = 0;
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0 || trimmed == _last) return SelectionAction.Ignore;
        _last = trimmed;
        return trimmed.Length > 6000 ? SelectionAction.TooLong : SelectionAction.Translate;
    }
}

public sealed class SelectionPolicy
{
    private string _last = "";

    public SelectionAction Observe(string? text, string mode)
    {
        string trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) { Clear(); return SelectionAction.Ignore; }
        if (trimmed.Length > 6000) return SelectionAction.TooLong;
        if (trimmed == _last) return SelectionAction.Ignore;
        _last = trimmed;
        return mode == "auto" ? SelectionAction.Translate : SelectionAction.Button;
    }

    public void Clear() => _last = "";
}

public sealed class GestureOrigins
{
    private bool _lastMouse, _lastShift;
    private IntPtr _mouseOrigin, _shiftOrigin;

    private static bool Track(bool pressed, IntPtr window, bool external, ref bool last, ref IntPtr origin)
    {
        if (pressed && !last) origin = external ? window : IntPtr.Zero;
        if (!external) origin = IntPtr.Zero;
        bool release = last && !pressed && external && origin != IntPtr.Zero && origin == window;
        last = pressed;
        if (!pressed) origin = IntPtr.Zero;
        return release;
    }

    public bool Mouse(bool pressed, IntPtr window, bool external) => Track(pressed, window, external, ref _lastMouse, ref _mouseOrigin);
    public bool Shift(bool pressed, IntPtr window, bool external) => Track(pressed, window, external, ref _lastShift, ref _shiftOrigin);
}

public sealed class RequestGeneration
{
    private int _gen;
    public int Next() => Interlocked.Increment(ref _gen);
    public void Cancel() => Interlocked.Increment(ref _gen);
    public bool IsCurrent(int id) => id == Volatile.Read(ref _gen);
}

public sealed class ChipLifetime
{
    private long _created, _lastNear, _farSince = -1;
    private bool _approached;

    public void Start(long now) { _created = _lastNear = now; _farSince = -1; _approached = false; }

    public bool ShouldHide(long now, bool near, bool far, bool focusChanged, bool action)
    {
        if (focusChanged || action) return true;
        if (near) { _lastNear = now; _farSince = -1; _approached = true; return false; }
        if (far)
        {
            if (_farSince < 0) _farSince = now;
            if (now - _farSince >= 220) return true;
        }
        else _farSince = -1;
        return _approached ? now - _lastNear >= 550 : now - _created >= 2300;
    }
}

public sealed class PopupFocusLifetime
{
    private IntPtr _origin;
    private bool _activated;

    public void Start(IntPtr origin) { _origin = origin; _activated = false; }

    public bool ShouldHide(IntPtr foreground, bool own, bool pinned)
    {
        if (pinned) return false;
        if (own) { _activated = true; return false; }
        return _activated || (_origin != IntPtr.Zero && foreground != IntPtr.Zero && foreground != _origin);
    }
}

public static class CopyFallbackPolicy
{
    private static string Clean(string name)
    {
        name = (name ?? "").Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public static bool Allows(AppSettings settings, string? process)
    {
        if (!settings.CopyFallbackEnabled || string.IsNullOrWhiteSpace(process)) return false;
        return (settings.CopyApplications ?? "")
            .Split([',', ';', '\r', '\n', '，'], StringSplitOptions.RemoveEmptyEntries)
            .Any(item => string.Equals(Clean(item), Clean(process), StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class EdgeReveal
{
    public double Progress { get; private set; }
    private int _quiet;

    public void Tick(int milliseconds, bool near, bool locked, bool reduced)
    {
        int elapsed = Math.Max(0, milliseconds);
        bool visible = near || locked;
        _quiet = visible ? 0 : Math.Min(10000, _quiet + elapsed);
        bool reveal = visible || _quiet < 1800;
        if (!visible && Progress == 0) return;
        if (reduced) { Progress = reveal ? 1 : 0; return; }
        double step = Math.Min(1, elapsed / 640.0);
        Progress = Math.Clamp(Progress + (reveal ? step : -step), 0, 1);
    }

    public void Open() { Progress = 1; _quiet = 0; }
    public void Reset() { Progress = 0; _quiet = 1800; }
}

public sealed class PetFrame { public string sheet { get; set; } = ""; public int cell { get; set; } }
public sealed class PetClip { public int frameMs { get; set; } = 42; public bool loop { get; set; } = true; public List<PetFrame> frames { get; set; } = []; }
public sealed class PetManifest { public int width { get; set; } public int height { get; set; } public int columns { get; set; } public int rows { get; set; } public Dictionary<string, PetClip> clips { get; set; } = []; }

public sealed class PetAnimation
{
    private readonly Dictionary<string, PetClip> _clips;
    private string _basis = "idle";
    private string? _overlay;
    private int _elapsed, _remaining;
    private bool _reduced;

    public string ActiveClip => _overlay ?? _basis;
    public string BaseClip => _basis;
    public bool HasOverlay => _overlay is not null;
    public int Index { get; private set; }
    public bool ReducedMotion { get => _reduced; set { _reduced = value; if (value) Index = 0; } }

    public PetAnimation(Dictionary<string, PetClip> clips) => _clips = clips;

    public void SetBase(string clip)
    {
        if (!_clips.ContainsKey(clip)) clip = "idle";
        if (_basis == clip) return;
        _basis = clip;
        if (_overlay is null) Reset();
    }

    public void Play(string clip, int holdMs)
    {
        if (!_clips.TryGetValue(clip, out var a)) return;
        _overlay = clip;
        _remaining = holdMs > 0 ? holdMs : a.frameMs * Math.Max(1, a.frames.Count);
        Reset();
    }

    public void ClearOverlay() { if (_overlay is null) return; _overlay = null; _remaining = 0; Reset(); }
    private void Reset() { _elapsed = 0; Index = 0; }

    public void Tick(int deltaMs)
    {
        if (deltaMs < 0) return;
        if (_overlay is not null && _remaining != int.MaxValue)
        {
            _remaining -= deltaMs;
            if (_remaining <= 0) { ClearOverlay(); return; }
        }
        if (_reduced || !_clips.TryGetValue(ActiveClip, out var clip) || clip.frames.Count == 0) { Index = 0; return; }
        int count = clip.frames.Count;
        _elapsed = (int)Math.Min(int.MaxValue, (long)_elapsed + deltaMs);
        int idx = _elapsed / Math.Max(1, clip.frameMs);
        Index = clip.loop ? idx % count : Math.Min(count - 1, idx);
        if (clip.loop && _elapsed > clip.frameMs * count) _elapsed %= clip.frameMs * count;
    }
}

public sealed class TermMatcher
{
    private readonly Regex? _pattern;
    private readonly Dictionary<string, TermEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    private static bool IsLatin(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_';

    public TermMatcher(IEnumerable<TermEntry> terms)
    {
        foreach (var t in terms)
            if (!string.IsNullOrWhiteSpace(t.Term) && !_entries.ContainsKey(t.Term))
                _entries.Add(t.Term, t.Clone());
        if (_entries.Count == 0) return;
        var pieces = _entries.Keys
            .OrderByDescending(t => t.Length)
            .ThenBy(t => t, StringComparer.Ordinal)
            .Select(t => (IsLatin(t[0]) ? @"(?<![A-Za-z0-9_])" : "") + Regex.Escape(t) + (IsLatin(t[^1]) ? @"(?![A-Za-z0-9_])" : ""));
        _pattern = new Regex(string.Join("|", pieces), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(70));
    }

    public List<TermMatch> Find(string? text)
    {
        var res = new List<TermMatch>();
        if (_pattern is null || string.IsNullOrEmpty(text)) return res;
        try
        {
            foreach (Match m in _pattern.Matches(text))
            {
                res.Add(new TermMatch(m.Index, m.Length, _entries[m.Value].Clone()));
                if (res.Count == 200) break;
            }
        }
        catch (RegexMatchTimeoutException) { res.Clear(); }
        return res;
    }
}

public static class SpeechText
{
    public static bool HasLetters(string? text) => text is not null && text.Any(char.IsLetter);
    public static bool HasChinese(string text) => text.Any(c => c is (>= '\u3400' and <= '\u9fff') or (>= '\uf900' and <= '\ufaff'));

    public static string Prepare(string? text, bool markdown)
    {
        if (!markdown || string.IsNullOrEmpty(text)) return text ?? "";
        text = Regex.Replace(text, @"\$\$[\s\S]*?\$\$|\\\[[\s\S]*?\\\]|\\\([\s\S]*?\\\)|(?<!\\)\$[^\$\r\n]+\$", " ");
        text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)|!\[[^\]]*\]\[[^\]]*\]", " ");
        text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)|\[([^\]]+)\]\[[^\]]*\]", "$1$2");
        text = Regex.Replace(text, @"(?m)^\s*\[[^\]]+\]:\s*\S+.*$", " ");
        text = Regex.Replace(text, @"https?://[^\s<>]+|www\.[^\s<>]+", " ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"(?m)^\s*(`{3,}|~{3,})[^\r\n]*$|(?m)^\s*(?:[-*_]\s*){3,}$", " ");
        text = Regex.Replace(text, @"(?m)^\s*(?:#{1,6}\s+|>\s*|[-+*]\s+|\d+[.)]\s+)+", "");
        text = Regex.Replace(text, @"(`+)(.*?)\1", "$2");
        text = Regex.Replace(text, @"(\*{1,3}|_{1,3}|~~)(\S(?:[\s\S]*?\S)?)\1", "$2");
        return Regex.Replace(text, @"[ \t]+", " ").Trim();
    }
}

public readonly record struct UiRect(double X, double Y, double Width, double Height)
{
    public static readonly UiRect Empty = new(double.NaN, double.NaN, 0, 0);

    public bool IsValid =>
        double.IsFinite(X) && double.IsFinite(Y)
        && double.IsFinite(Width) && double.IsFinite(Height)
        && Width > 0 && Height > 0;

    public double Right => X + Width;
    public double Bottom => Y + Height;

    public bool Intersects(UiRect other) =>
        IsValid && other.IsValid
        && X <= other.Right && Right >= other.X
        && Y <= other.Bottom && Bottom >= other.Y;
}

public static class SelectionSpatialFilter
{
    public static UiRect BuildDragBox(double downX, double downY, double upX, double upY, double padX = 64, double padY = 48)
    {
        double left = Math.Min(downX, upX) - padX;
        double top = Math.Min(downY, upY) - padY;
        double right = Math.Max(downX, upX) + padX;
        double bottom = Math.Max(downY, upY) + padY;
        return new UiRect(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    public static bool IsRangeNearDrag(UiRect dragBox, UiRect rangeRect) =>
        dragBox.IsValid && rangeRect.IsValid && dragBox.Intersects(rangeRect);

    public static bool IsSelectionNearDrag(UiRect dragBox, IReadOnlyList<UiRect> rangeRects, UiRect elementRect)
    {
        if (!dragBox.IsValid) return true;
        bool hasValidRangeRect = false;
        for (int i = 0; i < rangeRects.Count; i++)
        {
            if (!rangeRects[i].IsValid) continue;
            hasValidRangeRect = true;
            if (dragBox.Intersects(rangeRects[i])) return true;
        }
        if (hasValidRangeRect) return false;
        return elementRect.IsValid && dragBox.Intersects(elementRect);
    }

    public static bool ShouldDescend(UiRect dragBox, UiRect containerRect) =>
        !dragBox.IsValid || !containerRect.IsValid || dragBox.Intersects(containerRect);
}

public static class WindowPlacement
{
    public static (double X, double Y) PlaceNear(double x, double y, double w, double h, double left, double top, double areaW, double areaH)
    {
        double right = left + areaW, bottom = top + areaH;
        y = y + 18 + h > bottom - 12 ? y - h - 12 : y + 18;
        return (Math.Clamp(x + 12, left + 12, Math.Max(left + 12, right - w - 12)),
                Math.Clamp(y, top + 12, Math.Max(top + 12, bottom - h - 12)));
    }
}
