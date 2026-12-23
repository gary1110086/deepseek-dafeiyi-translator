using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DaFeiYi.Core;
using DaFeiYi.Platform;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfHAlign = System.Windows.HorizontalAlignment;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace DaFeiYi.Desktop.Themes;

public static class ThemeManager
{
    private static ResourceDictionary? _activePalette;
    private static string _preference = "system";

    public static string EffectiveTheme { get; private set; } = "ocean";
    public static bool IsInk => EffectiveTheme == "ink";
    public static event Action? ThemeChanged;

    private static Uri PackUri(string rel) => new($"pack://application:,,,/大肥译;component/{rel}", UriKind.Absolute);

    public static void Initialize(WpfApplication app, string preference)
    {
        _preference = preference;
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = PackUri("Themes/Controls.xaml") });
        Apply(app, preference);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _preference == "system")
                app.Dispatcher.BeginInvoke(() => Apply(app, "system"));
        };
    }

    public static void Apply(WpfApplication app, string preference)
    {
        _preference = preference;
        string effective = SystemTheme.ResolveEffectiveTheme(preference);
        if (_activePalette is not null && EffectiveTheme == effective) return;
        EffectiveTheme = effective;

        string file = effective switch
        {
            "ink" => "InkTheme",
            "paper" => "PaperTheme",
            _ => "OceanTheme"
        };
        var next = new ResourceDictionary { Source = PackUri($"Themes/{file}.xaml") };
        if (_activePalette is not null) app.Resources.MergedDictionaries.Remove(_activePalette);
        app.Resources.MergedDictionaries.Insert(0, next);
        _activePalette = next;
        ThemeChanged?.Invoke();
    }

    public static WpfBrush Brush(string key)
    {
        if (WpfApplication.Current?.TryFindResource(key) is WpfBrush b) return b;
        return WpfBrushes.Gray;
    }

    public static WpfColor Color(string key)
    {
        if (WpfApplication.Current?.TryFindResource(key) is WpfColor c) return c;
        if (WpfApplication.Current?.TryFindResource(key) is SolidColorBrush sb) return sb.Color;
        return Colors.Gray;
    }

    public static bool IsInteractive(DependencyObject? hit, DependencyObject stop)
    {
        for (var el = hit; el is not null && el != stop;
             el = el is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(el) : LogicalTreeHelper.GetParent(el))
            if (el is ButtonBase or TextBoxBase or PasswordBox or System.Windows.Controls.ComboBox or Slider or ScrollBar or ScrollViewer or Hyperlink)
                return true;
        return false;
    }

    public static MenuItem MakeMenuItem(string text, Action? click, bool checkable = false, bool isChecked = false, string? icon = null, string? shortcut = null)
    {
        var m = new MenuItem { Header = text, IsCheckable = checkable, IsChecked = isChecked };
        if (icon is not null) m.Icon = MenuIcons.Create(icon);
        if (!string.IsNullOrEmpty(shortcut)) m.InputGestureText = shortcut;
        if (click is not null) m.Click += (_, _) => click();
        return m;
    }
}

public static class BrandArtwork
{
    private static BitmapSource? _portrait;
    private static BitmapSource? _cutout;
    private static bool _portraitLoaded, _cutoutLoaded, _peekLoaded;
    private static readonly Dictionary<string, BitmapSource?> PeekSprites = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? PortraitImage
    {
        get
        {
            if (!_portraitLoaded) { _portraitLoaded = true; _portrait = LoadScaled("whale-portrait.png", 128); }
            return _portrait;
        }
    }

    public static BitmapSource? CutoutPortrait
    {
        get
        {
            if (!_cutoutLoaded) { _cutoutLoaded = true; _cutout = LoadScaled("whale-portrait.png", 380); }
            return _cutout;
        }
    }

    public static BitmapSource? PeekSprite(string mood)
    {
        EnsurePeekSprites();
        string key = mood is "happy" or "busy" ? mood : "idle";
        return PeekSprites.TryGetValue(key, out var bmp) ? bmp : null;
    }

    private static void EnsurePeekSprites()
    {
        if (_peekLoaded) return;
        _peekLoaded = true;
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Reading", "edge-reveal.png");
            if (!File.Exists(path)) return;
            var sheet = new BitmapImage();
            sheet.BeginInit();
            sheet.CacheOption = BitmapCacheOption.OnLoad;
            sheet.UriSource = new Uri(path);
            sheet.EndInit();
            sheet.Freeze();

            int cw = sheet.PixelWidth / 4;
            int ch = sheet.PixelHeight / 2;
            if (cw < 32 || ch < 32) return;

            // Tight-crop each peek frame to its exact non-transparent seam so hands grip the card border with 0px gap
            PeekSprites["idle"] = CropTight(sheet, 0, cw, ch);
            PeekSprites["happy"] = CropTight(sheet, 1, cw, ch);
            PeekSprites["busy"] = CropTight(sheet, 2, cw, ch);
        }
        catch { }
    }

    private static BitmapSource? CropTight(BitmapSource sheet, int cellIndex, int cw, int ch)
    {
        int ox = (cellIndex % 4) * cw;
        int oy = (cellIndex / 4) * ch;
        var cell = new CroppedBitmap(sheet, new Int32Rect(ox, oy, cw, ch));
        var bgra = new FormatConvertedBitmap(cell, PixelFormats.Bgra32, null, 0);
        int stride = cw * 4;
        byte[] px = new byte[stride * ch];
        bgra.CopyPixels(px, stride, 0);

        int minX = cw, maxX = -1, minY = ch, maxY = -1;
        for (int y = 0; y < ch; y++)
        {
            int row = y * stride;
            for (int x = 0; x < cw; x++)
            {
                if (px[row + x * 4 + 3] > 20)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX <= minX || maxY <= minY) return null;
        var tight = new CroppedBitmap(sheet, new Int32Rect(ox + minX, oy + minY, maxX - minX + 1, maxY - minY + 1));
        tight.Freeze();
        return tight;
    }

    private static BitmapSource? LoadScaled(string fileName, int decodeWidth)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Reading", fileName);
            if (!File.Exists(path)) return null;
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.DecodePixelWidth = decodeWidth;
            img.UriSource = new Uri(path);
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch { return null; }
    }
}

public sealed record FontChoice(string Id, string Label, System.Windows.Media.FontFamily PreviewFont, bool IsPreset)
{
    public override string ToString() => Label;
}

public static class FontCatalog
{
    private static IReadOnlyList<FontChoice>? _cached;

    public static IReadOnlyList<FontChoice> All()
    {
        if (_cached is not null) return _cached;
        var list = new List<FontChoice>();
        foreach (var p in FontPresets.All)
            list.Add(new FontChoice(p.Id, p.Label, new System.Windows.Media.FontFamily(p.FontStack), true));

        try
        {
            var zh = System.Windows.Markup.XmlLanguage.GetLanguage("zh-cn");
            var en = System.Windows.Markup.XmlLanguage.GetLanguage("en-us");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var systemFonts = new List<(string SortKey, FontChoice Item)>();

            foreach (var ff in Fonts.SystemFontFamilies)
            {
                string canonical = ff.Source?.Trim() ?? "";
                if (canonical.Length == 0 || canonical.StartsWith('@') || !seen.Add(canonical)) continue;
                string? zhName = ff.FamilyNames.TryGetValue(zh, out var z) ? z : null;
                string? enName = ff.FamilyNames.TryGetValue(en, out var e) ? e : null;
                string label = !string.IsNullOrWhiteSpace(zhName) && !zhName.Equals(canonical, StringComparison.OrdinalIgnoreCase)
                    ? $"{zhName} · {canonical}"
                    : (!string.IsNullOrWhiteSpace(enName) ? enName : canonical);
                bool hasCjk = !string.IsNullOrWhiteSpace(zhName) && zhName.Any(ch => ch >= 0x4E00 && ch <= 0x9FFF);
                string sortKey = (hasCjk ? "0_" : "1_") + label;
                systemFonts.Add((sortKey, new FontChoice(canonical, label, new System.Windows.Media.FontFamily($"{canonical}, Microsoft YaHei UI"), false)));
            }

            foreach (var (_, item) in systemFonts.OrderBy(x => x.SortKey, StringComparer.CurrentCultureIgnoreCase))
                list.Add(item);
        }
        catch { }

        _cached = list;
        return _cached;
    }

    public static FontChoice FindOrFallback(string? idOrFont, bool fallbackSerif = true)
    {
        string norm = FontPresets.NormalizeId(idOrFont, fallbackSerif);
        var all = All();
        foreach (var item in all)
            if (item.Id.Equals(norm, StringComparison.OrdinalIgnoreCase)) return item;
        return all[0];
    }
}

public static class MenuIcons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["screen"] = "M1,5V1H5 M11,1H15V5 M15,11V15H11 M5,15H1V11 M4,5H12 M4,8H12 M4,11H9",
        ["clipboard"] = "M5,3H2V15H14V3H11 M5,1H11V5H5Z M5,8H11 M5,11H9",
        ["result"] = "M2,2H14V12H8L4,15V12H2Z M5,5H11 M5,8H9",
        ["history"] = "M2,5A6,6 0 1 1 2,10 M1,1V5H5 M8,4V8L11,10",
        ["bookmark"] = "M4,1H12V15L8,11L4,15Z",
        ["settings"] = "M8,1V3 M8,13V15 M1,8H3 M13,8H15 M3,3L4,4 M12,12L13,13 M3,13L4,12 M12,4L13,3 M8,4A4,4 0 1 1 7.99,4",
        ["companion"] = "M12,1A6,6 0 1 0 15,11A7,7 0 0 1 12,1Z",
        ["heart"] = "M8,14L2,8C-1,3 4,-1 8,4C12,-1 17,3 14,8Z",
        ["food"] = "M2,6H14L12,13H4Z M6,1V3 M10,1V3 M2,15H14",
        ["actions"] = "M4,1L14,8L4,15Z",
        ["size"] = "M1,6V1H6 M10,15H15V10 M1,1L6,6 M15,15L10,10",
        ["motion"] = "M2,5C5,1 7,9 10,5S14,5 15,3 M2,11C5,7 7,15 10,11S14,11 15,9",
        ["edge"] = "M1,1V15 M4,5H14V11H4 M7,3L4,8L7,13",
        ["label"] = "M2,2H14V11H8L4,15V11H2Z",
        ["theme"] = "M8,2A6,6 0 1 0 14,8A4.5,4.5 0 0 1 8,2Z"
    };

    public static FrameworkElement Create(string? name)
    {
        if (!Paths.TryGetValue(name ?? "", out string? data)) data = "M2,2H14V14H2Z M5,8H11";
        var path = new System.Windows.Shapes.Path
        {
            Data = System.Windows.Media.Geometry.Parse(data),
            StrokeThickness = 1.35,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false
        };
        path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text.Secondary");
        return path;
    }
}

public static class TrayTheme
{
    public static void Apply(Forms.ContextMenuStrip menu)
    {
        string effective = ThemeManager.EffectiveTheme;
        var (bg, fg, hover, border, accent) = effective switch
        {
            "ink" => (Drawing.Color.FromArgb(22, 31, 44), Drawing.Color.FromArgb(238, 241, 246), Drawing.Color.FromArgb(38, 53, 74), Drawing.Color.FromArgb(47, 74, 99), Drawing.Color.FromArgb(107, 210, 227)),
            "paper" => (Drawing.Color.FromArgb(250, 248, 244), Drawing.Color.FromArgb(30, 37, 45), Drawing.Color.FromArgb(234, 227, 215), Drawing.Color.FromArgb(218, 211, 199), Drawing.Color.FromArgb(29, 99, 138)),
            _ => (Drawing.Color.FromArgb(242, 248, 252), Drawing.Color.FromArgb(19, 38, 56), Drawing.Color.FromArgb(215, 236, 247), Drawing.Color.FromArgb(191, 220, 236), Drawing.Color.FromArgb(21, 127, 164))
        };

        menu.Renderer = new AdaptiveRenderer(bg, fg, hover, border, accent);
        menu.BackColor = bg;
        menu.ForeColor = fg;
        menu.Font = new Drawing.Font("Microsoft YaHei UI", 9);
        menu.Padding = new Forms.Padding(5);
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;
        foreach (Forms.ToolStripItem item in menu.Items) StyleItem(item, bg, fg);
    }

    private static void StyleItem(Forms.ToolStripItem item, Drawing.Color bg, Drawing.Color fg)
    {
        item.BackColor = bg;
        item.ForeColor = fg;
        if (item is Forms.ToolStripMenuItem sub && sub.HasDropDownItems)
        {
            sub.DropDown.BackColor = bg;
            sub.DropDown.ForeColor = fg;
            sub.DropDown.Padding = new Forms.Padding(5);
            if (sub.DropDown is Forms.ToolStripDropDownMenu d) { d.ShowImageMargin = false; d.ShowCheckMargin = true; }
            foreach (Forms.ToolStripItem child in sub.DropDownItems) StyleItem(child, bg, fg);
        }
    }

    private sealed class AdaptiveRenderer(Drawing.Color bg, Drawing.Color fg, Drawing.Color hover, Drawing.Color border, Drawing.Color accent)
        : Forms.ToolStripProfessionalRenderer(new Palette(bg, hover, border))
    {
        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e)
        { using var b = new Drawing.SolidBrush(bg); e.Graphics.FillRectangle(b, e.AffectedBounds); }
        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        { using var p = new Drawing.Pen(border); e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1); }
        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            using var b = new Drawing.SolidBrush(hover);
            e.Graphics.FillRectangle(b, new Drawing.Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2));
        }
        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        { e.TextColor = e.Item.Enabled ? fg : Drawing.Color.Gray; base.OnRenderItemText(e); }
        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            using var p = new Drawing.Pen(accent, 1.8f);
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(p, new Drawing.Point[] { new(r.Left + 3, r.Top + r.Height / 2), new(r.Left + r.Width / 2 - 1, r.Bottom - 4), new(r.Right - 3, r.Top + 4) });
        }
        protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e) { e.ArrowColor = fg; base.OnRenderArrow(e); }
        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        { using var p = new Drawing.Pen(border); e.Graphics.DrawLine(p, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2); }
    }

    private sealed class Palette(Drawing.Color bg, Drawing.Color hover, Drawing.Color border) : Forms.ProfessionalColorTable
    {
        public override Drawing.Color MenuBorder => border;
        public override Drawing.Color MenuItemBorder => hover;
        public override Drawing.Color MenuItemSelected => hover;
        public override Drawing.Color ToolStripDropDownBackground => bg;
        public override Drawing.Color ImageMarginGradientBegin => bg;
        public override Drawing.Color ImageMarginGradientMiddle => bg;
        public override Drawing.Color ImageMarginGradientEnd => bg;
    }
}

public static class WindowResizeHelper
{
    public static void Attach(Window window, Action onResized, Grid? targetHost = null)
    {
        Grid host;
        if (targetHost is not null)
        {
            host = targetHost;
        }
        else
        {
            if (window.Content is not FrameworkElement body) return;
            host = new Grid();
            window.Content = null;
            host.Children.Add(body);
            window.Content = host;
        }

        AddEdge(host, window, onResized, WpfHAlign.Left, VerticalAlignment.Stretch, 10, double.NaN, Cursors.SizeWE, -1, 0);
        AddEdge(host, window, onResized, WpfHAlign.Right, VerticalAlignment.Stretch, 10, double.NaN, Cursors.SizeWE, 1, 0);
        AddEdge(host, window, onResized, WpfHAlign.Stretch, VerticalAlignment.Top, double.NaN, 10, Cursors.SizeNS, 0, -1);
        AddEdge(host, window, onResized, WpfHAlign.Stretch, VerticalAlignment.Bottom, double.NaN, 10, Cursors.SizeNS, 0, 1);
        AddEdge(host, window, onResized, WpfHAlign.Left, VerticalAlignment.Top, 14, 14, Cursors.SizeNWSE, -1, -1);
        AddEdge(host, window, onResized, WpfHAlign.Right, VerticalAlignment.Top, 14, 14, Cursors.SizeNESW, 1, -1);
        AddEdge(host, window, onResized, WpfHAlign.Left, VerticalAlignment.Bottom, 14, 14, Cursors.SizeNESW, -1, 1);
        AddEdge(host, window, onResized, WpfHAlign.Right, VerticalAlignment.Bottom, 14, 14, Cursors.SizeNWSE, 1, 1);
    }

    private static void AddEdge(Grid host, Window window, Action onResized, WpfHAlign ha, VerticalAlignment va, double w, double h, System.Windows.Input.Cursor cur, int dx, int dy)
    {
        var grip = new Border { Background = WpfBrushes.Transparent, HorizontalAlignment = ha, VerticalAlignment = va, Cursor = cur };
        if (!double.IsNaN(w)) grip.Width = w;
        if (!double.IsNaN(h)) grip.Height = h;
        bool active = false; WpfPoint start = default; WpfRect box = default;
        grip.MouseLeftButtonDown += (_, e) => { active = true; start = Win32Native.Cursor(); box = Win32Native.Bounds(window); grip.CaptureMouse(); e.Handled = true; };
        grip.MouseMove += (_, e) =>
        {
            if (!active) return;
            var d = Win32Native.Cursor() - start;
            var dpi = VisualTreeHelper.GetDpi(window);
            var work = Forms.Screen.FromPoint(new Drawing.Point((int)(box.X + box.Width / 2), (int)(box.Y + box.Height / 2))).WorkingArea;
            double minW = 360 * dpi.DpiScaleX, minH = 340 * dpi.DpiScaleY, left = box.Left, top = box.Top, right = box.Right, bottom = box.Bottom;
            if (dx < 0) left = Math.Clamp(box.Left + d.X, work.Left + 8, right - minW);
            if (dx > 0) right = Math.Clamp(box.Right + d.X, left + minW, work.Right - 8);
            if (dy < 0) top = Math.Clamp(box.Top + d.Y, work.Top + 8, bottom - minH);
            if (dy > 0) bottom = Math.Clamp(box.Bottom + d.Y, top + minH, work.Bottom - 8);
            Win32Native.SetBounds(window, new WpfRect(left, top, right - left, bottom - top));
            window.Width = (right - left) / dpi.DpiScaleX;
            window.Height = (bottom - top) / dpi.DpiScaleY;
            onResized();
            e.Handled = true;
        };
        grip.MouseLeftButtonUp += (_, e) => { if (!active) return; active = false; grip.ReleaseMouseCapture(); e.Handled = true; };
        grip.LostMouseCapture += (_, _) => active = false;
        host.Children.Add(grip);
    }
}
