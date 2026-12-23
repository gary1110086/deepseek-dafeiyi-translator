using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace LightTranslate {
    internal sealed class ReadingBackdrop : Grid {
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        static readonly Brush FocusBrush = Freeze(new SolidColorBrush(Color.FromArgb(92, 12, 25, 44)));
        readonly Image art = new Image { IsHitTestVisible = false };
        readonly Border veil = new Border { IsHitTestVisible = false }, edges = new Border { IsHitTestVisible = false }, focus = new Border { IsHitTestVisible = false, Background = FocusBrush, Opacity = 0 };
        double lastW = -1, lastH = -1;
        internal string Theme { get; private set; }
        static Color Ink(byte a) { return Color.FromArgb(a, 18, 32, 53); }
        static Brush Freeze(Brush b) { b.Freeze(); return b; }

        internal ReadingBackdrop(FrameworkElement content) {
            Children.Add(art); Children.Add(veil); Children.Add(edges); Children.Add(focus);
            content.Margin = Ui.Pad(16); Children.Add(content);
            SizeChanged += (s, e) => {
                if (Math.Abs(ActualWidth - lastW) > 0.5 || Math.Abs(ActualHeight - lastH) > 0.5) {
                    lastW = ActualWidth; lastH = ActualHeight;
                    var clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 19, 19); clip.Freeze(); Clip = clip; FitArtwork();
                }
            };
            Apply(new Settings());
        }
        internal static ReadingBackdrop Wrap(FrameworkElement content) { return new ReadingBackdrop(content); }
        internal double FocusOpacity { get { return focus.Opacity; } }
        internal void SetReadingLoad(string text, bool expanded) { focus.Opacity = LocalStore.Clamp(((text ?? "").Length - 220) / 900.0, 0, 1); }
        internal static BitmapSource Load(string path) {
            if (string.IsNullOrWhiteSpace(path)) return null;
            BitmapSource saved; if (cache.TryGetValue(path, out saved)) return saved;
            if (!File.Exists(path) || new FileInfo(path).Length > 20 * 1024 * 1024) throw new IOException("请选择不超过 20 MB 的图片。");
            using (var bmp = SKBitmap.Decode(path)) {
                if (bmp == null || bmp.Width > 10000 || bmp.Height > 10000 || (long)bmp.Width * bmp.Height > 36000000) throw new IOException("图片无法读取或尺寸过大。");
                using (var img = SKImage.FromBitmap(bmp)) using (var data = img.Encode(SKEncodedImageFormat.Png, 100)) {
                    var res = Ui.Bitmap(data.ToArray()); if (cache.Count >= 3) cache.Clear(); return cache[path] = res;
                }
            }
        }
        internal static string Import(string path, string dest = null) {
            var img = Load(path); if (img == null) throw new IOException("请选择图片。");
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img));
            using (var mem = new MemoryStream()) {
                enc.Save(mem); byte[] bytes = mem.ToArray();
                string folder = dest ?? Path.Combine(Path.GetDirectoryName(Settings.DefaultPath), "backgrounds"); Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, LocalStore.Sha256Hex(bytes) + ".png");
                if (!File.Exists(target)) File.WriteAllBytes(target, bytes); return target;
            }
        }
        internal void Apply(Settings s) {
            Theme = s.BackgroundTheme;
            string path = Theme == "custom" ? s.BackgroundPath : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Reading", Theme == "angry" ? "angry-maid.webp" : "thinking-maid.png");
            try { art.Source = Theme == "none" ? null : Load(path); } catch { art.Source = null; }
            bool fitted = Theme == "angry" || Theme == "custom";
            art.Stretch = fitted ? Stretch.Uniform : Stretch.UniformToFill; art.VerticalAlignment = fitted ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
            FitArtwork(); art.Opacity = LocalStore.Clamp(s.BackgroundStrength, 30, 100) / 100.0;
            veil.Background = Grad(new Point(0, 0), new Point(1, 0), Tuple.Create(Ink(fitted ? (byte)224 : (byte)239), 0.0), Tuple.Create(Ink(fitted ? (byte)198 : (byte)206), 0.48), Tuple.Create(Ink(fitted ? (byte)168 : (byte)157), 1.0));
            edges.Background = Grad(new Point(0, 0), new Point(0, 1), Tuple.Create(Ink(236), 0.0), Tuple.Create(Ink(105), 0.25), Tuple.Create(Ink(0), 0.52), Tuple.Create(Ink(fitted ? (byte)20 : (byte)75), 0.80), Tuple.Create(Ink(240), 1.0));
        }
        static Brush Grad(Point a, Point b, params Tuple<Color, double>[] stops) { var g = new LinearGradientBrush { StartPoint = a, EndPoint = b }; foreach (var st in stops) g.GradientStops.Add(new GradientStop(st.Item1, st.Item2)); g.Freeze(); return g; }
        void FitArtwork() { bool f = Theme == "angry" || Theme == "custom"; art.Margin = f ? Ui.Pad(0, Math.Min(16, ActualHeight * 0.06), 0, Math.Min(65, ActualHeight * 0.12)) : Ui.Pad(0); }
    }

    internal static class ReadingTypography {
        internal static FlowDocument Render(string raw, double width, Settings s) { var doc = MarkdownView.Render(raw, width); Apply(doc, s, width); return doc; }
        internal static void Apply(FlowDocument doc, Settings s, double width) {
            double font = LocalStore.Clamp(s.ReadingFontSize, 12, 20), spacing = LocalStore.Clamp(s.ReadingLineSpacing, 1.4, 2.0);
            doc.FontSize = font; doc.LineHeight = font * spacing;
            foreach (var b in doc.Blocks) Scale(b, font / 14.0, spacing / (23.0 / 14.0), width);
        }
        static void Scale(TextElement el, double r, double sp, double w) {
            var font = el.ReadLocalValue(TextElement.FontSizeProperty); if (font != DependencyProperty.UnsetValue) el.FontSize = (double)font * r;
            var block = el as Block;
            if (block != null) { var line = block.ReadLocalValue(Block.LineHeightProperty); if (line != DependencyProperty.UnsetValue && !double.IsNaN((double)line)) block.LineHeight = (double)line * r * sp; var m = block.Margin; block.Margin = Ui.Pad(m.Left, m.Top * r, m.Right, m.Bottom * r); }
            var p = el as Paragraph; if (p != null) { foreach (var i in p.Inlines) Scale(i, r, sp, w); return; }
            var span = el as Span; if (span != null) { foreach (var i in span.Inlines) Scale(i, r, sp, w); return; }
            var sec = el as Section; if (sec != null) { foreach (var b in sec.Blocks) Scale(b, r, sp, w); return; }
            var list = el as List; if (list != null) { foreach (var it in list.ListItems) foreach (var b in it.Blocks) Scale(b, r, sp, w - 22); return; }
            var tbl = el as Table; if (tbl != null) { foreach (var g in tbl.RowGroups) foreach (var row in g.Rows) foreach (var c in row.Cells) foreach (var b in c.Blocks) Scale(b, r, sp, w / Math.Max(1, tbl.Columns.Count)); return; }
            var ui = el as InlineUIContainer; if (ui != null) { var img = ui.Child as Image; if (img != null && Equals(img.Tag, "latex")) { double s = Math.Min(r, w / Math.Max(1, img.Width)); img.Width *= s; img.Height *= s; } return; }
            var disp = el as BlockUIContainer; if (disp != null) { var sv = disp.Child as ScrollViewer; var img = sv == null ? null : sv.Content as Image; if (img != null && Equals(img.Tag, "latex")) { img.Width *= r; img.Height *= r; } }
        }
        internal static Section Card(string label, string raw, double width, Settings s, string kind) {
            var sec = new Section { Margin = Ui.Pad(0, 0, 0, 14), Padding = Ui.Pad(12, 10, 12, 4), Background = Ui.Brush(kind == "note" ? "#213C55" : "#101E32"), BorderBrush = Ui.Brush(kind == "note" ? "#6396A6" : "#344A63"), BorderThickness = Ui.Pad(kind == "note" ? 2 : 1, 0, 0, 0) };
            sec.Blocks.Add(new Paragraph(new Run(label)) { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("#8CD3DF"), Margin = Ui.Pad(0, 0, 0, 8), LineHeight = 18 });
            var parsed = Render(raw, width - 24, s); while (parsed.Blocks.Count > 0) { var b = parsed.Blocks.FirstBlock; parsed.Blocks.Remove(b); sec.Blocks.Add(b); } return sec;
        }
    }

    internal static class ReadingImageData {
        internal static bool IsImageFile(string p) { if (string.IsNullOrEmpty(p)) return false; var e = Path.GetExtension(p).ToLowerInvariant(); return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".bmp"; }
        internal static bool HasImages(IDataObject d) { return d != null && (d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(DataFormats.Bitmap)); }
        internal static bool Accepts(IDataObject d) { try { if (d == null) return false; if (d.GetDataPresent(DataFormats.FileDrop)) { var f = d.GetData(DataFormats.FileDrop) as string[]; return f != null && f.Length > 0 && f.Length <= ReadingStore.MaxImages && f.All(IsImageFile); } return d.GetDataPresent(DataFormats.Bitmap); } catch { return false; } }
        internal static List<ImageRequest> Decode(IDataObject d) {
            if (!Accepts(d)) throw new ArgumentException("请使用 PNG、JPEG 或 BMP 图片，一次最多 4 张。");
            if (d.GetDataPresent(DataFormats.FileDrop)) return ((string[])d.GetData(DataFormats.FileDrop)).Select(ReadingImageImport.FileImage).ToList();
            var v = d.GetData(DataFormats.Bitmap); var bmp = v as BitmapSource;
            if (bmp != null) return new List<ImageRequest> { ReadingImageImport.BitmapImage(bmp) };
            var drw = v as System.Drawing.Bitmap;
            if (drw != null) {
                if ((long)drw.Width * drw.Height > ReadingImageImport.MaxPixels) throw new ArgumentException("剪贴板没有可用图片，或图片超过 3200 万像素。");
                using (var s = new MemoryStream()) { drw.Save(s, System.Drawing.Imaging.ImageFormat.Png); return new List<ImageRequest> { ReadingImageImport.BitmapImage(Ui.Bitmap(s.ToArray())) }; }
            }
            throw new ArgumentException("剪贴板没有可用图片，或图片无法加入。请复制图片后重试。");
        }
        internal static void AttachDrop(UIElement el, Action<IDataObject> receive) {
            el.AllowDrop = true;
            el.PreviewDragOver += (s, e) => { e.Effects = (e.AllowedEffects & DragDropEffects.Copy) != 0 && Accepts(e.Data) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            el.PreviewDrop += (s, e) => { e.Handled = true; e.Effects = DragDropEffects.None; if ((e.AllowedEffects & DragDropEffects.Copy) != 0 && Accepts(e.Data)) { receive(e.Data); e.Effects = DragDropEffects.Copy; } };
        }
    }

    internal sealed class ReadingImagePreviewView : Window {
        internal event Action EscapeCancelled;
        readonly List<ImageRequest> images; readonly StackPanel rows = new StackPanel(); readonly TextBlock notice = Ui.Text("", 11, "#AEBFD3"); readonly Button confirm;
        internal ReadingImagePreviewView(List<ImageRequest> images, string target, Action<List<ImageRequest>> join) {
            this.images = images.Select(x => new ImageRequest(x.Png, x.Width, x.Height, x.Action, x.Question)).ToList();
            Title = Ui.T("图片预览"); Width = 560; Height = 620; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var grid = Ui.Rows(false, true, false); grid.Margin = Ui.Pad(20);
            Ui.Row(grid, Ui.V(Ui.Header("图片预览", Close, 20), Ui.Text(Ui.T("用于：") + target, 12, "#8CD3DF"), Ui.Lbl("添加后再输入问题；现在不会发送图片。重复图片会自动略过。", 11, "#AEBFD3", Ui.Pad(0, 8, 0, 12))), 0);
            Ui.Row(grid, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = rows }, 1);
            confirm = Ui.Button("添加图片", () => { if (this.images.Count > 0) join(this.images.Select(x => new ImageRequest(x.Png, x.Width, x.Height, x.Action, x.Question)).ToList()); }, true); confirm.Margin = Ui.Pad(8, 0, 0, 0);
            var btns = Ui.H(Ui.Button("取消", Close, false), confirm); btns.HorizontalAlignment = HorizontalAlignment.Right; btns.Margin = Ui.Pad(0, 10, 0, 0);
            var bot = Ui.V(notice, btns); bot.Margin = Ui.Pad(0, 12, 0, 0); Ui.Row(grid, bot, 2);
            Ui.Frame(this, grid, 0);
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (EscapeCancelled != null) EscapeCancelled(); Close(); } };
            Closed += (s, e) => { this.images.Clear(); rows.Children.Clear(); }; Refresh();
        }
        void Refresh() {
            rows.Children.Clear();
            for (int i = 0; i < images.Count; i++) {
                var img = images[i]; int idx = i; var rem = Ui.Button("移除", () => { images.RemoveAt(idx); Refresh(); }, false); rem.Padding = Ui.Pad(8, 4); DockPanel.SetDock(rem, Dock.Right);
                var head = new DockPanel(); head.Children.Add(rem); head.Children.Add(Ui.Text(Ui.T("图片") + " " + (i + 1) + " · " + img.Width + " × " + img.Height, 12, "#8CD3DF"));
                var card = Ui.Card(Ui.V(head, new Image { Source = ReadingImageImport.Preview(img), MaxHeight = 150, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = Ui.Pad(0, 8, 0, 0) }));
                card.Margin = Ui.Pad(0, 0, 0, 9); rows.Children.Add(card);
            }
            confirm.IsEnabled = images.Count > 0;
            SetNotice(images.Count == 0 ? "没有待加入的图片，可取消后重新选择。" : string.Format(ProductLanguage.Interface == "en" ? "{0} images · remove any you do not need" : "{0} 张待加入图片 · 可以移除不需要的图片", images.Count));
        }
        internal void SetNotice(string text) { notice.Text = Ui.T(text); }
    }

    public partial class PopupView {
        internal FrameworkElement ReadingStrip { get; private set; }
        TextBlock readingCaption; Button readingMaterials;
        internal event Action JoinReadingRequested, ReadingMaterialsRequested, ReadingPictureRequested;
        internal event Action<IDataObject> ReadingImagesDropped;
        internal Func<bool> ReadingPasteImage, ReadingPreviewEscape;
        void InitializeReadingStrip(Grid grid) {
            readingCaption = Ui.Lbl("本次内容", 10, "#8CD3DF"); readingCaption.TextTrimming = TextTrimming.CharacterEllipsis; readingCaption.VerticalAlignment = VerticalAlignment.Center;
            readingMaterials = Ui.Button("本次内容", () => { if (ReadingMaterialsRequested != null) ReadingMaterialsRequested(); }, false);
            readingMaterials.Content = readingCaption; readingMaterials.Padding = Ui.Pad(7, 5); readingMaterials.Background = Brushes.Transparent; readingMaterials.HorizontalContentAlignment = HorizontalAlignment.Left;
            var add = Ui.Button("添加文字", () => { if (JoinReadingRequested != null) JoinReadingRequested(); }, false); add.ToolTip = Ui.T("把选中的文字用于这次提问");
            var pic = Ui.Button("图片 +", () => { if (ReadingPictureRequested != null) ReadingPictureRequested(); }, false); pic.ToolTip = Ui.T("选择、拖入或粘贴图片，检查后再添加");
            foreach (var b in new[] { add, pic }) { b.Padding = Ui.Pad(8, 4); b.FontSize = 10; b.Margin = Ui.Pad(4, 0, 0, 0); }
            var strip = Ui.Cols(readingMaterials, Ui.H(add, pic)); strip.Margin = Ui.Pad(0, 0, 0, 8); ReadingStrip = strip; Ui.Row(grid, strip, 5);
        }
        void InitializeReadingImageInput() {
            ReadingImageData.AttachDrop(this, data => { if (ReadingImagesDropped != null) ReadingImagesDropped(data); });
            CommandManager.AddPreviewCanExecuteHandler(follow, (s, e) => { if (e.Command == ApplicationCommands.Paste) { e.CanExecute = true; e.Handled = true; } });
            CommandManager.AddPreviewExecutedHandler(follow, (s, e) => { if (e.Command == ApplicationCommands.Paste && ReadingPasteImage != null && ReadingPasteImage()) e.Handled = true; });
        }
        internal void SetReadingSession(ReadingSession session, bool saved = false) {
            bool has = session != null && session.Materials.Count > 0;
            readingCaption.Text = has ? (saved ? session.Title : Ui.T("这次提问")) + " · " + session.Materials.Count + Ui.T(" 项内容") : Ui.T("本次内容");
            readingMaterials.ToolTip = Ui.T("查看这次提问的文字和图片；保存为专题是可选的");
            follow.Tag = Ui.T(has ? "问问这些内容…  Enter 发送" : "问问这段…  Enter 发送");
            follow.ToolTip = Ui.T(has ? "会发送这里添加的文字和图片" : "继续追问当前内容，Enter 发送");
        }
    }

    internal sealed class ReadingMaterialsView : Window {
        readonly AppController controller; readonly StackPanel materialRows = new StackPanel(); readonly ComboBox sessions = new ComboBox { Margin = Ui.Pad(0, 0, 0, 10) }; readonly TextBox title = new TextBox { MaxLength = ReadingStore.MaxTitleChars };
        readonly TextBlock notice = Ui.Text("", 11, "#AEBFD3"), heading = Ui.Text("", 19, "#F4F1E8"), hint = Ui.Text("", 11, "#AEBFD3");
        readonly Button save; readonly FrameworkElement renameRow, chooseRow; bool refreshing;

        internal ReadingMaterialsView(AppController c) {
            controller = c; Title = Ui.T("这次提问"); Width = 540; Height = 480; MinWidth = 430; MinHeight = 360; Topmost = true; ShowInTaskbar = false;
            ReadingImageData.AttachDrop(this, c.PrepareReadingData);
            var grid = Ui.Rows(false, false, true, false); grid.Margin = Ui.Pad(20);
            var close = Ui.Button("×", Close, false); close.Padding = Ui.Pad(10, 4); DockPanel.SetDock(close, Dock.Right);
            var header = new DockPanel { Margin = Ui.Pad(0, 0, 0, 14) }; header.Children.Add(close); header.Children.Add(heading); Ui.Row(grid, header, 0);
            var actions = new WrapPanel(); var img = Ui.Button("添加图片", c.ChooseReadingFile, false); img.Margin = Ui.Pad(7, 0, 0, 0); var clip = Ui.Button("粘贴图片", c.ImportReadingClipboard, false); clip.Margin = Ui.Pad(7, 0, 0, 0);
            actions.Children.Add(Ui.Button("添加选中文字", c.JoinReadingCurrent, false)); actions.Children.Add(img); actions.Children.Add(clip);
            hint.Margin = Ui.Pad(0, 10); chooseRow = sessions;
            sessions.SelectionChanged += (s, e) => { if (!refreshing) { var item = sessions.SelectedItem as ComboBoxItem; if (item != null && item.Tag is string) c.SwitchReading((string)item.Tag); } };
            Grid rename = null; var rSave = Ui.Button("保存名称", () => { c.RenameReading(title.Text); rename.Visibility = Visibility.Collapsed; }, true); rSave.Margin = Ui.Pad(8, 0, 0, 0);
            rename = Ui.Cols(title, rSave); rename.Margin = Ui.Pad(0, 0, 0, 10); rename.Visibility = Visibility.Collapsed; renameRow = rename;
            Ui.Row(grid, Ui.V(actions, hint, sessions, rename), 1);
            Ui.Row(grid, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = materialRows }, 2);
            save = Ui.Button("保存为专题", () => { if (c.ReadingIsSaved) renameRow.Visibility = renameRow.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; else c.SaveReading(); }, false); save.Margin = Ui.Pad(8, 0, 0, 0);
            var fresh = Ui.Button("新问题", () => c.NewReading(""), false); fresh.Margin = Ui.Pad(8, 0, 0, 0);
            var controls = new WrapPanel { Margin = Ui.Pad(0, 10, 0, 0) }; controls.Children.Add(Ui.Button("回到提问", () => { c.ShowReadingAnswer(); Close(); }, true)); controls.Children.Add(save); controls.Children.Add(fresh);
            var bot = Ui.V(notice, controls); bot.Margin = Ui.Pad(0, 10, 0, 0); Ui.Row(grid, bot, 3);
            Ui.Frame(this, grid, 0); Loaded += (s, e) => Native.Clamp(this); Refresh();
        }
        internal void SetNotice(string text) { notice.Text = Ui.T(text); }
        internal void Refresh() {
            refreshing = true; var active = controller.Reading.Active; bool saved = controller.ReadingIsSaved;
            heading.Text = saved && active != null ? active.Title : Ui.T("这次提问"); Title = heading.Text;
            hint.Text = Ui.T(saved ? "正在使用已保存的专题。新增内容会保留在这里。" : "问答自动进入历史；想保留原图和全部材料，可保存为专题。");
            sessions.Items.Clear(); sessions.Items.Add(new ComboBoxItem { Content = Ui.T("打开已保存的专题…") }); sessions.SelectedIndex = 0;
            foreach (var s in controller.SavedReading.Sessions) { var it = new ComboBoxItem { Content = s.Title, Tag = s.Id }; sessions.Items.Add(it); if (saved && active != null && active.Id == s.Id) sessions.SelectedItem = it; }
            chooseRow.Visibility = controller.SavedReading.Sessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            title.Text = active == null ? "" : active.Title; save.Content = Ui.T(saved ? "改名" : "保存为专题"); save.IsEnabled = active != null && active.Materials.Count > 0; if (!saved) renameRow.Visibility = Visibility.Collapsed; refreshing = false;
            materialRows.Children.Clear();
            if (active == null || active.Materials.Count == 0) materialRows.Children.Add(Ui.Lbl("还没有添加内容。\n选中文字，或拖入、粘贴一张图片，然后回到浮窗提问。", 13, "#AEBFD3", Ui.Pad(4, 20)));
            if (active != null) foreach (var m in active.Materials) {
                string id = m.Id; var rem = Ui.Button("移除", () => controller.RemoveReading(id), false); rem.FontSize = 10; rem.Padding = Ui.Pad(8, 4); DockPanel.SetDock(rem, Dock.Right);
                var head = new DockPanel(); head.Children.Add(rem); head.Children.Add(Ui.Text(ReadingNames.Label(active.Materials, m), 12, "#8CD3DF"));
                UIElement body;
                if (m.Image == null) { var prev = Ui.Text(m.Text.Length > 160 ? m.Text.Substring(0, 160) + "…" : m.Text, 12, "#F4F1E8"); prev.Margin = Ui.Pad(0, 7, 0, 0); body = prev; }
                else { try { body = new Image { Source = ReadingImageImport.Preview(m.Image), MaxHeight = 125, Stretch = Stretch.Uniform, Margin = Ui.Pad(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left }; } catch { body = Ui.Lbl("图片预览不可用，请移除后重新添加。", 11, "#AEBFD3"); } }
                var card = Ui.Card(Ui.V(head, body), "#17263E", "#294760", 11); card.Margin = Ui.Pad(0, 0, 0, 8); materialRows.Children.Add(card);
            }
            int cnt = active == null ? 0 : active.Materials.Count, turns = active == null ? 0 : active.Turns.Count;
            notice.Text = controller.Reading.IsReadOnly ? Ui.T(controller.Reading.LoadError) : string.Format(ProductLanguage.Interface == "en" ? "{0} items · {1} questions · {2}" : "{0} 项内容 · {1} 次提问 · {2}", cnt, turns, Ui.T(saved ? "已保存为专题" : "本次内容未保存为专题"));
        }
    }
}
