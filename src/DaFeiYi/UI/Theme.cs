using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace LightTranslate {
    internal static class Ui {
        internal static readonly FontFamily Font = new FontFamily("Microsoft YaHei UI, Segoe UI");
        static readonly Dictionary<string, Brush> BrushesCache = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);
        static readonly BrushConverter Converter = new BrushConverter();

        internal static string T(string s) { return ProductLanguage.T(s); }
        internal static Thickness Pad(double a) { return new Thickness(a); }
        internal static Thickness Pad(double h, double v) { return new Thickness(h, v, h, v); }
        internal static Thickness Pad(double l, double t, double r, double b) { return new Thickness(l, t, r, b); }

        public static Brush Brush(string hex) {
            Brush b;
            lock (BrushesCache) {
                if (BrushesCache.TryGetValue(hex, out b)) return b;
                b = (Brush)Converter.ConvertFromString(hex);
                if (b.CanFreeze) b.Freeze();
                return BrushesCache[hex] = b;
            }
        }
        public static void Initialize(Application app) {
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='Window'><Setter Property='FontFamily' Value='Microsoft YaHei UI, Segoe UI'/><Setter Property='Foreground' Value='#F4F1E8'/><Setter Property='FontSize' Value='13'/></Style>
<Style TargetType='Button'><Setter Property='Background' Value='#21344F'/><Setter Property='Foreground' Value='#CAD7E8'/><Setter Property='Padding' Value='13,8'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FontSize' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='Body' Background='{TemplateBinding Background}' CornerRadius='9' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Body' Property='Opacity' Value='0.78'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='Body' Property='Opacity' Value='0.58'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='Body' Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='TextBox'><Setter Property='Foreground' Value='#F4F1E8'/><Setter Property='CaretBrush' Value='#8CD3DF'/><Setter Property='SelectionBrush' Value='#406982'/><Setter Property='SelectionTextBrush' Value='#FFFFFF'/><Setter Property='SelectionOpacity' Value='0.85'/><Setter Property='Background' Value='#101E32'/><Setter Property='BorderBrush' Value='#344A63'/><Setter Property='BorderThickness' Value='1'/><Setter Property='Padding' Value='11,9'/><Setter Property='FontSize' Value='13'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='9'><Grid><ScrollViewer x:Name='PART_ContentHost' Margin='0'/><TextBlock x:Name='Placeholder' Text='{TemplateBinding Tag}' Foreground='#92A8C2' Margin='{TemplateBinding Padding}' IsHitTestVisible='False' Visibility='Collapsed'/></Grid></Border><ControlTemplate.Triggers><MultiTrigger><MultiTrigger.Conditions><Condition Property='Text' Value=''/><Condition Property='IsKeyboardFocused' Value='False'/></MultiTrigger.Conditions><Setter TargetName='Placeholder' Property='Visibility' Value='Visible'/></MultiTrigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='PasswordBox'><Setter Property='Foreground' Value='#DEE8F4'/><Setter Property='CaretBrush' Value='#8CD3DF'/><Setter Property='SelectionBrush' Value='#406982'/></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='#DEE8F4'/></Style>
<Style TargetType='RadioButton'><Setter Property='Foreground' Value='#DEE8F4'/></Style>
<Style TargetType='Expander'><Setter Property='Foreground' Value='#DEE8F4'/></Style>
<Style TargetType='ScrollBar'><Setter Property='MinWidth' Value='0'/><Setter Property='MaxWidth' Value='7'/><Setter Property='Width' Value='7'/><Setter Property='Background' Value='Transparent'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='{TemplateBinding Orientation}'><Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' IsTabStop='False'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#344A63' CornerRadius='3' Margin='1,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' IsTabStop='False'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter><Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='MinWidth' Value='0'/><Setter Property='MaxWidth' Value='Infinity'/><Setter Property='Width' Value='Auto'/><Setter Property='MinHeight' Value='0'/><Setter Property='MaxHeight' Value='7'/><Setter Property='Height' Value='7'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='False' Orientation='Horizontal'><Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Opacity='0' IsTabStop='False'/></Track.DecreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#344A63' CornerRadius='3' Margin='0,1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Opacity='0' IsTabStop='False'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers></Style>
<Style TargetType='ContextMenu'><Setter Property='Background' Value='#17263E'/><Setter Property='Foreground' Value='#DEE8F4'/><Setter Property='FontSize' Value='12'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'><Border Background='#17263E' BorderBrush='#46617E' BorderThickness='1' CornerRadius='13' Padding='5'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='MenuItem'><Setter Property='Foreground' Value='#DEE8F4'/><Setter Property='Padding' Value='10,7'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'><Grid><Border x:Name='Body' CornerRadius='7' Padding='{TemplateBinding Padding}' Background='Transparent'><Grid><Grid.ColumnDefinitions><ColumnDefinition Width='24'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='14'/></Grid.ColumnDefinitions><ContentPresenter x:Name='MenuIcon' ContentSource='Icon' VerticalAlignment='Center'/><TextBlock x:Name='Check' Text='✓' Visibility='Hidden' Foreground='#8CD3DF'/><ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center' Margin='0,0,20,0'/><TextBlock Grid.Column='2' Text='{TemplateBinding InputGestureText}' Foreground='#91A7C0' FontSize='10' VerticalAlignment='Center'/><TextBlock x:Name='Arrow' Grid.Column='3' Text='›' Foreground='#91A7C0' Visibility='Hidden' HorizontalAlignment='Right'/></Grid></Border><Popup x:Name='PART_Popup' Placement='Right' IsOpen='{TemplateBinding IsSubmenuOpen}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'><Border Background='#17263E' BorderBrush='#46617E' BorderThickness='1' CornerRadius='12' Padding='5'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></Popup></Grid><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Body' Property='Background' Value='#294760'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='Check' Property='Visibility' Value='Visible'/><Setter TargetName='MenuIcon' Property='Visibility' Value='Hidden'/></Trigger><Trigger Property='HasItems' Value='True'><Setter TargetName='Arrow' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Separator'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Background='#344A63' Margin='9,5'/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Background' Value='#17263E'/><Setter Property='Foreground' Value='#DEE8F4'/><Setter Property='BorderBrush' Value='#46617E'/><Setter Property='Padding' Value='10,7'/></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='#DEE8F4'/><Setter Property='Background' Value='#101E32'/><Setter Property='MinHeight' Value='34'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid><Border Background='{TemplateBinding Background}' BorderBrush='#344A63' BorderThickness='1' CornerRadius='9'/><Grid Margin='10,5'><Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='22'/></Grid.ColumnDefinitions><ContentPresenter x:Name='Selection' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' VerticalAlignment='Center'/><TextBox x:Name='PART_EditableTextBox' Style='{x:Null}' Background='Transparent' Foreground='#DEE8F4' CaretBrush='#8CD3DF' BorderThickness='0' Padding='0' Visibility='Hidden' VerticalAlignment='Center' IsReadOnly='{TemplateBinding IsReadOnly}'/><ToggleButton Grid.Column='1' IsChecked='{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}' Focusable='False' ClickMode='Press'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'><TextBlock Text='⌄' Foreground='#91A7C0' FontSize='16' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton></Grid><Popup x:Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False'><Border Background='#17263E' BorderBrush='#46617E' BorderThickness='1' CornerRadius='9' Padding='4' MinWidth='{TemplateBinding ActualWidth}'><ScrollViewer MaxHeight='240'><ItemsPresenter/></ScrollViewer></Border></Popup></Grid><ControlTemplate.Triggers><Trigger Property='IsEditable' Value='True'><Setter TargetName='Selection' Property='Visibility' Value='Hidden'/><Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#DEE8F4'/><Setter Property='Padding' Value='8,7'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='Body' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Body' Property='Background' Value='#294760'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>"));
        }
        public static TextBlock Text(string text, double size, string color) { return new TextBlock { Text = text, FontSize = size, Foreground = Brush(color), TextWrapping = TextWrapping.Wrap }; }
        internal static TextBlock Lbl(string text, double size, string color, Thickness? margin = null) { var tb = Text(T(text), size, color); if (margin.HasValue) tb.Margin = margin.Value; return tb; }
        public static Button Button(string text, Action action, bool primary) {
            var b = new Button { Content = T(text), Background = Brush(primary ? "#8CD3DF" : "#21344F"), Foreground = Brush(primary ? "#101C30" : "#CAD7E8") };
            if (action != null) b.Click += (s, e) => action();
            return b;
        }
        internal static CheckBox Check(string text, bool isChecked, Thickness? margin = null) {
            var c = new CheckBox { Content = T(text), IsChecked = isChecked };
            if (margin.HasValue) c.Margin = margin.Value;
            return c;
        }
        internal static ComboBox Combo(int selectedIndex, params string[] items) {
            var c = new ComboBox();
            foreach (var it in items) c.Items.Add(T(it));
            if (selectedIndex >= 0 && selectedIndex < c.Items.Count) c.SelectedIndex = selectedIndex;
            return c;
        }
        internal static StackPanel V(params UIElement[] children) { var s = new StackPanel(); foreach (var c in children) s.Children.Add(c); return s; }
        internal static StackPanel H(params UIElement[] children) { var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var c in children) s.Children.Add(c); return s; }
        internal static Border Card(UIElement child, string bg = "#101E32", string border = null, double radius = 12, double pad = 12) {
            var b = new Border { Child = child, Background = Brush(bg), CornerRadius = new CornerRadius(radius), Padding = Pad(pad) };
            if (border != null) { b.BorderBrush = Brush(border); b.BorderThickness = Pad(1); }
            return b;
        }
        public static Border Frame(Window window, UIElement child, int padding) {
            window.WindowStyle = WindowStyle.None; window.ResizeMode = ResizeMode.NoResize; window.AllowsTransparency = true; window.Background = Brushes.Transparent;
            var border = new Border {
                Background = Brush("#17263E"), BorderBrush = Brush("#344A63"), BorderThickness = Pad(1), CornerRadius = new CornerRadius(20),
                Margin = Pad(12), Padding = Pad(padding), Child = child,
                Effect = new DropShadowEffect { Color = Color.FromRgb(35, 43, 74), BlurRadius = 22, ShadowDepth = 4, Opacity = 0.15 }
            };
            border.PreviewMouseLeftButtonDown += (s, e) => {
                if (Interactive(e.OriginalSource as DependencyObject, border) || e.LeftButton != MouseButtonState.Pressed) return;
                try { window.DragMove(); Native.Clamp(window); e.Handled = true; } catch (InvalidOperationException) { }
            };
            window.Content = border; return border;
        }
        internal static bool Interactive(DependencyObject hit, DependencyObject stop) {
            for (var el = hit; el != null && el != stop; el = el is Visual || el is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(el) : LogicalTreeHelper.GetParent(el))
                if (el is ButtonBase || el is TextBoxBase || el is PasswordBox || el is ComboBox || el is Slider || el is ScrollBar || el is ScrollViewer || el is Hyperlink) return true;
            return false;
        }
        public static void Row(Grid grid, UIElement el, int row) { Grid.SetRow(el, row); grid.Children.Add(el); }
        internal static Grid Rows(params bool[] stars) {
            var g = new Grid(); foreach (bool s in stars) g.RowDefinitions.Add(new RowDefinition { Height = s ? new GridLength(1, GridUnitType.Star) : GridLength.Auto }); return g;
        }
        internal static Grid Cols(UIElement left = null, UIElement right = null) {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (left != null) g.Children.Add(left);
            if (right != null) { Grid.SetColumn(right, 1); g.Children.Add(right); }
            return g;
        }
        internal static DockPanel Header(string title, Action close, double size = 20) {
            var head = new DockPanel(); var x = Button("×", close, false); x.Padding = Pad(10, 4); DockPanel.SetDock(x, Dock.Right);
            head.Children.Add(x); head.Children.Add(Lbl(title, size, "#F4F1E8")); return head;
        }
        internal static MenuItem Item(string text, Action click, bool checkable = false, bool isChecked = false, string icon = null, string shortcut = null) {
            var m = new MenuItem { Header = T(text), IsCheckable = checkable, IsChecked = isChecked };
            if (icon != null) m.Icon = MenuIcons.Create(icon);
            if (!string.IsNullOrEmpty(shortcut)) m.InputGestureText = shortcut;
            if (click != null) m.Click += (s, e) => click();
            return m;
        }
        internal static BitmapImage Bitmap(byte[] png) {
            using (var s = new MemoryStream(png)) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = s; b.EndInit(); b.Freeze(); return b; }
        }
        public static FrameworkElement Labelled(string title, UIElement field, string hint) {
            var stack = new StackPanel { Margin = Pad(0, 0, 0, 14) };
            stack.Children.Add(new TextBlock { Text = T(title), Foreground = Brush("#DEE8F4"), FontWeight = FontWeights.SemiBold, Margin = Pad(0, 0, 0, 7) });
            stack.Children.Add(field);
            if (!string.IsNullOrEmpty(hint)) stack.Children.Add(Lbl(hint, 11, "#9DAFC7", Pad(0, 6, 0, 0)));
            return stack;
        }
    }

    internal static class WhaleTheme {
        static BitmapSource portraitImage; static bool portraitLoaded;
        internal static BitmapSource PortraitImage {
            get {
                if (!portraitLoaded) {
                    portraitLoaded = true;
                    try {
                        var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
                        img.UriSource = new Uri(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Reading", "whale-portrait.png"));
                        img.EndInit(); img.Freeze(); portraitImage = img;
                    } catch (IOException) { } catch (NotSupportedException) { }
                }
                return portraitImage;
            }
        }
        internal static FrameworkElement Portrait(double size) {
            BitmapSource face = PortraitImage;
            var frame = face == null ? PetAssets.Shared.Image("idle", 0) : null;
            if (frame != null) { face = new CroppedBitmap(frame, new Int32Rect((int)(frame.PixelWidth * 0.27), (int)(frame.PixelHeight * 0.18), (int)(frame.PixelWidth * 0.50), (int)(frame.PixelHeight * 0.52))); face.Freeze(); }
            return new Border { Width = size, Height = size, Background = Ui.Brush("#101E32"), CornerRadius = new CornerRadius(size / 2), Margin = Ui.Pad(0, 0, 8, 0), Child = new Image { Source = face, Stretch = Stretch.Uniform }, IsHitTestVisible = false };
        }
    }

    internal static class MenuIcons {
        static readonly Dictionary<string, string> Paths = new Dictionary<string, string> {
            {"screen", "M1,5V1H5 M11,1H15V5 M15,11V15H11 M5,15H1V11 M4,5H12 M4,8H12 M4,11H9"},
            {"clipboard", "M5,3H2V15H14V3H11 M5,1H11V5H5Z M5,8H11 M5,11H9"},
            {"result", "M2,2H14V12H8L4,15V12H2Z M5,5H11 M5,8H9"},
            {"history", "M2,5A6,6 0 1 1 2,10 M1,1V5H5 M8,4V8L11,10"},
            {"bookmark", "M4,1H12V15L8,11L4,15Z"},
            {"settings", "M8,1V3 M8,13V15 M1,8H3 M13,8H15 M3,3L4,4 M12,12L13,13 M3,13L4,12 M12,4L13,3 M8,4A4,4 0 1 1 7.99,4 M8,6A2,2 0 1 1 7.99,6"},
            {"companion", "M12,1A6,6 0 1 0 15,11A7,7 0 0 1 12,1Z"},
            {"heart", "M8,14L2,8C-1,3 4,-1 8,4C12,-1 17,3 14,8Z"},
            {"food", "M2,6H14L12,13H4Z M6,1V3 M10,1V3 M2,15H14"},
            {"actions", "M4,1L14,8L4,15Z"},
            {"size", "M1,6V1H6 M10,15H15V10 M1,1L6,6 M15,15L10,10"},
            {"motion", "M2,5C5,1 7,9 10,5S14,5 15,3 M2,11C5,7 7,15 10,11S14,11 15,9"},
            {"edge", "M1,1V15 M4,5H14V11H4 M7,3L4,8L7,13"},
            {"label", "M2,2H14V11H8L4,15V11H2Z"}
        };
        internal static FrameworkElement Create(string name) {
            string data; if (!Paths.TryGetValue(name ?? "", out data)) data = "M2,2H14V14H2Z M5,8H11";
            return new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse(data), Stroke = Ui.Brush("#AEBFD3"), StrokeThickness = 1.35, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 16, Height = 16, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        }
    }

    internal static class TrayTheme {
        static readonly Drawing.Color Bg = Drawing.Color.FromArgb(23, 38, 62), Fg = Drawing.Color.FromArgb(222, 232, 244), Hover = Drawing.Color.FromArgb(41, 71, 96), Border = Drawing.Color.FromArgb(66, 96, 125);
        internal static void Apply(Forms.ContextMenuStrip menu) {
            menu.Renderer = new Renderer(); menu.BackColor = Bg; menu.ForeColor = Fg;
            menu.Font = new Drawing.Font("Microsoft YaHei UI", 9); menu.Padding = new Forms.Padding(6); menu.ShowImageMargin = false; menu.ShowCheckMargin = true;
            menu.Opening += (s, e) => Style(menu.Items);
        }
        static void Style(Forms.ToolStripItemCollection items) {
            foreach (Forms.ToolStripItem item in items) {
                item.Text = Ui.T(item.Text); item.ForeColor = Fg; item.Padding = new Forms.Padding(8, 6, 8, 6);
                var sub = item as Forms.ToolStripMenuItem; if (sub != null) { sub.DropDown.BackColor = Bg; sub.DropDown.ForeColor = Fg; Style(sub.DropDownItems); }
            }
        }
        sealed class Renderer : Forms.ToolStripProfessionalRenderer {
            internal Renderer() : base(new Palette()) { }
            protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e) { e.ArrowColor = Drawing.Color.FromArgb(140, 211, 223); base.OnRenderArrow(e); }
        }
        sealed class Palette : Forms.ProfessionalColorTable {
            public override Drawing.Color ToolStripDropDownBackground { get { return Bg; } }
            public override Drawing.Color ImageMarginGradientBegin { get { return Bg; } }
            public override Drawing.Color ImageMarginGradientMiddle { get { return Bg; } }
            public override Drawing.Color ImageMarginGradientEnd { get { return Bg; } }
            public override Drawing.Color MenuItemSelected { get { return Hover; } }
            public override Drawing.Color MenuItemBorder { get { return Hover; } }
            public override Drawing.Color MenuItemSelectedGradientBegin { get { return Hover; } }
            public override Drawing.Color MenuItemSelectedGradientEnd { get { return Hover; } }
            public override Drawing.Color MenuItemPressedGradientBegin { get { return Hover; } }
            public override Drawing.Color MenuItemPressedGradientMiddle { get { return Hover; } }
            public override Drawing.Color MenuItemPressedGradientEnd { get { return Hover; } }
            public override Drawing.Color MenuBorder { get { return Border; } }
            public override Drawing.Color SeparatorDark { get { return Border; } }
            public override Drawing.Color SeparatorLight { get { return Bg; } }
            public override Drawing.Color CheckBackground { get { return Hover; } }
            public override Drawing.Color CheckSelectedBackground { get { return Hover; } }
            public override Drawing.Color CheckPressedBackground { get { return Hover; } }
        }
    }

    internal static class PopupResize {
        internal static Rect Calculate(Rect bounds, Rect work, int sides, Vector delta, double minWidth, double minHeight) {
            double minW = Math.Min(minWidth, work.Width), minH = Math.Min(minHeight, work.Height);
            double l = bounds.Left, r = bounds.Right, t = bounds.Top, b = bounds.Bottom;
            if ((sides & 1) != 0) l = LocalStore.Clamp(l + delta.X, work.Left, r - minW);
            if ((sides & 2) != 0) r = LocalStore.Clamp(r + delta.X, l + minW, work.Right);
            if ((sides & 4) != 0) t = LocalStore.Clamp(t + delta.Y, work.Top, b - minH);
            if ((sides & 8) != 0) b = LocalStore.Clamp(b + delta.Y, t + minH, work.Bottom);
            return new Rect(l, t, Math.Max(1, r - l), Math.Max(1, b - t));
        }
        internal static void Attach(Window window, Action manualResize) {
            window.ResizeMode = ResizeMode.CanResize; window.MinWidth = 360; window.MinHeight = 330;
            var frame = (UIElement)window.Content; window.Content = null; var overlay = new Grid(); overlay.Children.Add(frame); window.Content = overlay;
            var tpl = new ControlTemplate(typeof(Thumb)); var sf = new FrameworkElementFactory(typeof(Border)); sf.SetValue(Border.BackgroundProperty, Brushes.Transparent); tpl.VisualTree = sf;
            foreach (int side in new[] { 1, 2, 4, 8, 5, 6, 9, 10 }) {
                int flags = side; bool h = side == 4 || side == 8, v = side == 1 || side == 2;
                var grip = new Thumb {
                    Tag = "resize:" + side, Width = v ? 8 : h ? double.NaN : 18, Height = h ? 8 : v ? double.NaN : 18,
                    Margin = Ui.Pad(h ? 30 : 8, v ? 30 : 8),
                    HorizontalAlignment = h ? HorizontalAlignment.Stretch : (side & 1) != 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                    VerticalAlignment = v ? VerticalAlignment.Stretch : (side & 4) != 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                    Cursor = h ? Cursors.SizeNS : v ? Cursors.SizeWE : side == 5 || side == 10 ? Cursors.SizeNWSE : Cursors.SizeNESW,
                    ToolTip = "拖动调整窗口大小", Focusable = false, Template = tpl
                };
                grip.DragDelta += (s, e) => {
                    if (e.HorizontalChange == 0 && e.VerticalChange == 0) return; manualResize();
                    var dpi = VisualTreeHelper.GetDpi(window); var bounds = Native.Bounds(window);
                    var area = Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(window).Handle).WorkingArea;
                    var work = new Rect(area.Left + 12, area.Top + 12, Math.Max(1, area.Width - 24), Math.Max(1, area.Height - 24));
                    Native.SetBounds(window, Calculate(bounds, work, flags, new Vector(e.HorizontalChange * dpi.DpiScaleX, e.VerticalChange * dpi.DpiScaleY), window.MinWidth * dpi.DpiScaleX, window.MinHeight * dpi.DpiScaleY));
                    e.Handled = true;
                };
                overlay.Children.Add(grip);
            }
            overlay.Children.Add(new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse("M 0,8 L 8,0 M 5,9 L 9,5"), Stroke = Ui.Brush("#6396A6"), StrokeThickness = 1.1, Width = 10, Height = 10, Margin = Ui.Pad(0, 0, 18, 18), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Opacity = 0.65 });
        }
    }

    internal sealed class PopupFocusLifetime {
        IntPtr origin; bool visited;
        internal void Start(IntPtr foreground) { origin = foreground; visited = false; }
        internal bool ShouldHide(IntPtr foreground, bool related, bool pinned) {
            if (related) { visited = true; return false; }
            if (pinned || foreground == IntPtr.Zero) return false;
            return visited || foreground != origin;
        }
    }
}
