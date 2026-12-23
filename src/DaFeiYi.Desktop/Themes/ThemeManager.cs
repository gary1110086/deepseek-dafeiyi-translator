using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    public static string EffectiveTheme { get; private set; } = "paper";
    public static bool IsInk => EffectiveTheme == "ink";
    public static event Action? ThemeChanged;

    private static Uri PackUri(string rel) => new($"pack://application:,,,/轻译;component/{rel}", UriKind.Absolute);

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

        var next = new ResourceDictionary { Source = PackUri($"Themes/{(effective == "ink" ? "InkTheme" : "PaperTheme")}.xaml") };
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
    private static bool _portraitLoaded;

    public static BitmapSource? PortraitImage
    {
        get
        {
            if (!_portraitLoaded)
            {
                _portraitLoaded = true;
                try
                {
                    string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Reading", "whale-portrait.png");
                    if (File.Exists(path))
                    {
                        var img = new BitmapImage();
                        img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
                        img.UriSource = new Uri(path);
                        img.EndInit(); img.Freeze();
                        _portrait = img;
                    }
                }
                catch { }
            }
            return _portrait;
        }
    }

    public static BitmapSource? WatermarkImage(string themeKey)
    {
        try
        {
            string file = themeKey == "angry" ? "angry-maid.webp" : "thinking-maid.png";
            string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Reading", file);
            if (!File.Exists(path)) return null;
            var img = new BitmapImage();
            img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
            img.UriSource = new Uri(path);
            img.EndInit(); img.Freeze();
            return img;
        }
        catch { return null; }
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
        bool ink = ThemeManager.IsInk;
        var bg = ink ? Drawing.Color.FromArgb(28, 34, 45) : Drawing.Color.FromArgb(250, 248, 244);
        var fg = ink ? Drawing.Color.FromArgb(236, 232, 224) : Drawing.Color.FromArgb(30, 36, 43);
        var hover = ink ? Drawing.Color.FromArgb(42, 52, 69) : Drawing.Color.FromArgb(234, 228, 217);
        var border = ink ? Drawing.Color.FromArgb(52, 63, 82) : Drawing.Color.FromArgb(218, 211, 199);
        var accent = ink ? Drawing.Color.FromArgb(124, 196, 207) : Drawing.Color.FromArgb(31, 95, 139);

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
    public static void Attach(Window window, Action onResized)
    {
        if (window.Content is not FrameworkElement body) return;
        var host = new Grid();
        window.Content = null;
        host.Children.Add(body);
        window.Content = host;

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
