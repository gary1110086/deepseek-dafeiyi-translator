using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LightTranslate {
    public class OcrOverlay : Window {
        static readonly Brush VeilBrush = Freeze(new SolidColorBrush(Color.FromArgb(16, 15, 23, 42)));
        static readonly Brush RegionFill = Freeze(new SolidColorBrush(Color.FromArgb(35, 140, 211, 223)));
        static readonly Brush SelectFill = Freeze(new SolidColorBrush(Color.FromArgb(65, 140, 211, 223)));
        static Brush Freeze(Brush b) { b.Freeze(); return b; }

        public string SelectedText { get { return preview.Text.Trim(); } }
        public event Action<string, string> Submitted;
        internal event Action<ImageRequest> ImageSubmitted, ReadingImageSubmitted;
        internal event Action<string> ReadingTextSubmitted;
        internal bool ImageMode; public bool WasSubmitted; public bool Ready { get { return document != null; } }
        Rect imageArea = Rect.Empty; Image imagePreview; TextBlock previewLabel; Rectangle regionBox; Button translateButton, polishButton;
        readonly ScreenFrame frame; OcrDocument document; readonly bool automatic; bool dragging, rectangle; Point start;
        readonly Canvas surface; readonly TextBox preview; readonly TextBlock hint; readonly Border card; readonly List<Rectangle> boxes = new List<Rectangle>();

        public OcrOverlay(ScreenFrame capture, OcrDocument doc, bool auto) {
            frame = capture; automatic = auto; Title = Ui.T("大肥译 · 屏幕识字"); Width = capture.Bounds.Width; Height = capture.Bounds.Height;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Background = Brushes.Black;
            var root = new Grid(); root.Children.Add(new Image { Source = frame.Image, Stretch = Stretch.Fill }); root.Children.Add(new Border { Background = VeilBrush, IsHitTestVisible = false });
            surface = new Canvas { Background = Brushes.Transparent, Cursor = Cursors.IBeam, ClipToBounds = true }; root.Children.Add(surface);

            hint = Ui.Lbl("正在本机识字…  Esc 退出", 11, "#AEBFD3", Ui.Pad(0, 4, 0, 0));
            var imgModeBtn = Ui.Button("框图 / 公式", () => SetImageMode(true), true); imgModeBtn.Margin = Ui.Pad(8, 0, 0, 0);
            var kinds = Ui.H(Ui.Button("文字识别", () => SetImageMode(false), false), imgModeBtn); kinds.Margin = Ui.Pad(0, 8, 0, 0);
            var close = Ui.Button("×", Close, false); close.Background = Brushes.Transparent; close.FontSize = 20; close.Padding = Ui.Pad(8, 0);
            var toolbar = Ui.Card(Ui.Cols(Ui.V(Ui.Lbl("屏幕识字", 14, "#F4F1E8"), hint, kinds), close), "#17263E", "#42607D", 12);
            toolbar.Padding = Ui.Pad(16, 10, 10, 10); toolbar.Margin = Ui.Pad(18); toolbar.HorizontalAlignment = HorizontalAlignment.Center; toolbar.VerticalAlignment = VerticalAlignment.Top; toolbar.MaxWidth = 590;
            root.Children.Add(toolbar);

            previewLabel = Ui.Lbl("选中的原文 · 可以直接修正", 11, "#AEBFD3");
            imagePreview = new Image { Height = 125, Stretch = Stretch.Uniform, Margin = Ui.Pad(0, 8, 0, 4), Visibility = Visibility.Collapsed };
            preview = new TextBox { TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, Height = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = Ui.Pad(0, 8, 0, 10), Padding = Ui.Pad(9, 7) };
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            var join = Ui.Button("用于提问", JoinReading, false); join.Margin = Ui.Pad(0, 0, 7, 5);
            var reset = Ui.Button("重新选择", ClearSelection, false); reset.Background = Brushes.Transparent;
            polishButton = Ui.Button("润色", () => Submit("polish"), false); polishButton.Margin = Ui.Pad(6, 0, 0, 0);
            var explain = Ui.Button("解释", () => Submit("explain"), false); explain.Margin = Ui.Pad(6, 0, 0, 0);
            var formula = Ui.Button("解释公式", () => SubmitImage("formula"), false); formula.Margin = Ui.Pad(6, 0, 0, 0); formula.Visibility = Visibility.Collapsed;
            var chart = Ui.Button("分析图表", () => SubmitImage("chart"), false); chart.Margin = Ui.Pad(6, 0, 0, 0); chart.Visibility = Visibility.Collapsed;
            translateButton = Ui.Button("翻译", () => Submit("translate"), true); translateButton.Margin = Ui.Pad(6, 0, 0, 0);
            foreach (var b in new[] { join, reset, polishButton, explain, formula, chart, translateButton }) actions.Children.Add(b);
            var imgNotice = Ui.Lbl("仅发送框选区域给当前连接。官网失败不会自动切换 API；API 图片理解使用 Flash。", 10, "#AEBFD3", Ui.Pad(0, 7, 0, 0)); imgNotice.Visibility = Visibility.Collapsed;
            imagePreview.IsVisibleChanged += (s, e) => { formula.Visibility = chart.Visibility = imgNotice.Visibility = ImageMode ? Visibility.Visible : Visibility.Collapsed; polishButton.Visibility = ImageMode ? Visibility.Collapsed : Visibility.Visible; };
            card = Ui.Card(Ui.V(previewLabel, imagePreview, preview, actions, imgNotice), "#17263E", "#42607D", 14, 14);
            card.Margin = Ui.Pad(18); card.HorizontalAlignment = HorizontalAlignment.Center; card.VerticalAlignment = VerticalAlignment.Bottom; card.Width = 500; card.Visibility = Visibility.Collapsed;
            root.Children.Add(card); Content = root;

            Loaded += (s, e) => { Native.SetBounds(this, frame.Bounds); Activate(); DrawWords(); };
            SizeChanged += (s, e) => { toolbar.MaxWidth = Math.Max(150, ActualWidth - 36); card.Width = Math.Max(170, Math.Min(500, ActualWidth - 36)); DrawWords(); DrawRegion(); };
            surface.MouseLeftButtonDown += (s, e) => { if (document == null && !ImageMode) return; start = ToImage(e.GetPosition(surface)); rectangle = ImageMode || (Keyboard.Modifiers & ModifierKeys.Shift) != 0; dragging = true; surface.CaptureMouse(); UpdateSelection(start, start, rectangle); e.Handled = true; };
            surface.MouseMove += (s, e) => { if (dragging) UpdateSelection(start, ToImage(e.GetPosition(surface)), rectangle); };
            surface.MouseLeftButtonUp += (s, e) => { if (!dragging) return; dragging = false; surface.ReleaseMouseCapture(); UpdateSelection(start, ToImage(e.GetPosition(surface)), rectangle); if (!ImageMode && automatic && SelectedText.Length > 0) Submit("translate"); e.Handled = true; };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Submit("translate"); e.Handled = true; } };
            SetDocument(doc);
        }
        Point ToImage(Point p) { return new Point(p.X * frame.Image.PixelWidth / Math.Max(1, surface.ActualWidth), p.Y * frame.Image.PixelHeight / Math.Max(1, surface.ActualHeight)); }
        internal Point ImageToScreen(Point p) { return surface.PointToScreen(new Point(p.X * surface.ActualWidth / frame.Image.PixelWidth, p.Y * surface.ActualHeight / frame.Image.PixelHeight)); }
        public void SetDocument(OcrDocument doc) {
            document = doc; if (ImageMode) { DrawWords(); DrawRegion(); return; }
            string h = doc == null ? "正在本机识字… 可切换「框图 / 公式」 · Esc 退出" : doc.Words.Count == 0 ? "未识别到文字，可切换「框图 / 公式」理解图片。" : "拖选文字；Shift + 拖动框选区域 · Esc 退出";
            if (doc != null && automatic && doc.Words.Count > 0) h += " · 松开后自动翻译";
            hint.Text = Ui.T(h); DrawWords();
        }
        public void SetError(string msg) { if (!ImageMode) hint.Text = msg + " · 仍可切换「框图 / 公式」"; }
        internal void SetImageMode(bool v) {
            ImageMode = v; ClearSelection(); surface.Cursor = v ? Cursors.Cross : Cursors.IBeam; imagePreview.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
            previewLabel.Text = Ui.T(v ? "截图问题 · 可补充你想问的内容" : "选中的原文 · 可以直接修正");
            preview.Tag = Ui.T(v ? "例如：这一步为什么成立？" : ""); translateButton.Content = Ui.T(v ? "识别并翻译" : "翻译");
            hint.Text = Ui.T(v ? "拖动框选公式、曲线或示意图，预览后点击处理；不会自动上传整屏。" : "拖选文字；Shift + 拖动框选区域 · Esc 退出"); DrawWords();
        }
        void DrawRegion() {
            if (regionBox != null) surface.Children.Remove(regionBox); regionBox = null; if (!ImageMode || imageArea.IsEmpty) return;
            double sx = surface.ActualWidth / frame.Image.PixelWidth, sy = surface.ActualHeight / frame.Image.PixelHeight;
            regionBox = new Rectangle { Width = imageArea.Width * sx, Height = imageArea.Height * sy, Stroke = Ui.Brush("#8CD3DF"), StrokeThickness = 2, Fill = RegionFill, IsHitTestVisible = false };
            Canvas.SetLeft(regionBox, imageArea.X * sx); Canvas.SetTop(regionBox, imageArea.Y * sy); surface.Children.Add(regionBox);
        }
        void DrawWords() {
            if (surface == null) return; surface.Children.Clear(); boxes.Clear(); if (document == null || ImageMode) return;
            double sx = surface.ActualWidth / frame.Image.PixelWidth, sy = surface.ActualHeight / frame.Image.PixelHeight; var stroke = Ui.Brush("#94CDDD");
            foreach (var w in document.Words) {
                var box = new Rectangle { Width = w.Bounds.Width * sx, Height = w.Bounds.Height * sy, Stroke = stroke, StrokeThickness = 0.6, Opacity = 0.65, IsHitTestVisible = false, RadiusX = 2, RadiusY = 2 };
                Canvas.SetLeft(box, w.Bounds.X * sx); Canvas.SetTop(box, w.Bounds.Y * sy); surface.Children.Add(box); boxes.Add(box);
            }
        }
        void UpdateSelection(Point first, Point last, bool rect) {
            if (ImageMode) {
                imageArea = Rect.Intersect(new Rect(first, last), new Rect(0, 0, frame.Image.PixelWidth, frame.Image.PixelHeight)); DrawRegion();
                bool ok = !imageArea.IsEmpty && imageArea.Width >= 8 && imageArea.Height >= 8; card.Visibility = !dragging && ok ? Visibility.Visible : Visibility.Collapsed;
                if (!dragging && ok) { var crop = ImageRequest.Crop(frame, imageArea, "explain", ""); imagePreview.Source = Ui.Bitmap(crop.Png); hint.Text = "已框选 " + crop.Width + "×" + crop.Height + "；点击后仅发送这块图片。"; }
                return;
            }
            if (document == null) return; var idx = document.Indices(first, last, rect); var sel = new HashSet<int>(idx); preview.Text = document.Text(idx);
            card.Visibility = !dragging && SelectedText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < boxes.Count; i++) { bool on = sel.Contains(i); boxes[i].Fill = on ? SelectFill : Brushes.Transparent; boxes[i].Opacity = on ? 1 : 0.65; }
        }
        void ClearSelection() { preview.Clear(); imageArea = Rect.Empty; imagePreview.Source = null; if (regionBox != null) surface.Children.Remove(regionBox); regionBox = null; card.Visibility = Visibility.Collapsed; foreach (var b in boxes) b.Fill = Brushes.Transparent; }
        void Submit(string mode) { if (ImageMode) { SubmitImage(mode); return; } string t = SelectedText; if (t.Length == 0) return; if (t.Length > 6000) { hint.Text = "选中文字超过 6000 字符，请缩小选区或修改原文。"; return; } WasSubmitted = true; Close(); if (Submitted != null) Submitted(t, mode); }
        void SubmitImage(string act) { if (!ImageMode || imageArea.IsEmpty) return; try { if (preview.Text.Length > 3000) throw new ArgumentException("补充问题超过 3000 字符，请缩短。"); var img = ImageRequest.Crop(frame, imageArea, act, preview.Text); WasSubmitted = true; Close(); if (ImageSubmitted != null) ImageSubmitted(img); } catch (Exception e) { hint.Text = e.Message; } }
        void JoinReading() {
            try {
                if (ImageMode) { if (imageArea.IsEmpty) return; var img = ImageRequest.Crop(frame, imageArea, "explain", preview.Text); WasSubmitted = true; Close(); if (ReadingImageSubmitted != null) ReadingImageSubmitted(img); }
                else { string t = SelectedText; if (t.Length == 0) return; if (t.Length > ReadingStore.MaxTextChars) throw new ArgumentException("阅读文字合计最多 24000 字符。"); WasSubmitted = true; Close(); if (ReadingTextSubmitted != null) ReadingTextSubmitted(t); }
            } catch (Exception e) { hint.Text = e.Message; }
        }
        internal void SelectForTest(Point a, Point b, bool r) { UpdateSelection(a, b, r); }
        internal void EditForTest(string t) { preview.Text = t; }
        internal void SubmitForTest(string m) { Submit(m); }
    }
}
