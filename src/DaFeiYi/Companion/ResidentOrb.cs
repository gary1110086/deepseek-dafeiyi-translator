using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LightTranslate {
    public class ResidentOrb : Window {
        public event Action ScreenRequested, ClipboardRequested, ResultRequested, SettingsRequested, DisableRequested, PositionChanged, InteractionStarted, PreferencesChanged;
        public event Action CompanionRequested, HistoryRequested, TermsRequested, ReadingRequested;
        public event Action<string> ModeRequested;
        readonly MenuItem companion = new MenuItem { Header = ProductLanguage.T("仅陪伴 · 关闭划词"), IsCheckable = true, Tag = "companion", Icon = MenuIcons.Create("companion") };
        readonly MenuItem modeHeading = new MenuItem { IsEnabled = false, Icon = MenuIcons.Create("actions") };
        readonly ContextMenu menu = new ContextMenu();
        readonly Border ball, pill;
        readonly Image portrait = new Image { Stretch = Stretch.Uniform, IsHitTestVisible = false };
        readonly TextBlock fallback = Ui.Text(ProductLanguage.T("译"), 32, "#8CD3DF");
        readonly TextBlock caption = Ui.Text(ProductLanguage.T("阅读就绪"), 10, "#AEBFD3");
        readonly Canvas edgeCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left };
        readonly Image edgeImage = new Image { IsHitTestVisible = false, Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.5, 0.5) };
        readonly Image edgeIdleImage = new Image { IsHitTestVisible = false, Stretch = Stretch.Uniform };
        readonly EdgeReveal edge = new EdgeReveal();
        string dockSide = "", statusText = "阅读就绪", shownClip = "";
        System.Drawing.Rectangle dockWork; double dockY, lastEdge = -1;
        readonly PetAnimation animation = new PetAnimation();
        readonly DispatcherTimer animationTimer = new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch clock = Stopwatch.StartNew();
        long lastTick, statusDeadline, captionDeadline, nextMicro = 30000, chainDeadline;
        int chain = -1, shownIndex = -1; bool previewing, pressed, dragged;
        Point origin; Rect initialBounds;

        public bool EdgeHide { get; private set; }
        public bool HideIdleCaption { get; private set; }
        internal string DockSide { get { return dockSide; } }
        internal double EdgeProgress { get { return edge.Progress; } }
        public Point SavedPosition { get { var b = Native.Bounds(this); return dockSide.Length == 0 ? new Point(b.X, b.Y) : new Point(dockSide == "left" ? dockWork.Left : dockWork.Right - PetSize * VisualTreeHelper.GetDpi(this).DpiScaleX, dockY); } }
        public string CurrentAnimation { get { return animation.ActiveClip; } }
        public string CurrentState { get { return animation.BaseClip; } }
        public int PetSize { get; private set; }
        public bool ReducedMotion { get { return animation.ReducedMotion; } }
        internal Point DragPoint { get { return ball.PointToScreen(new Point(ball.ActualWidth * 0.53, ball.ActualHeight * 0.67)); } }
        internal string Caption { get { return caption.Text; } }
        internal Point TouchPoint(string part) { return ball.PointToScreen(new Point(ball.ActualWidth * (part == "tail" ? 0.78 : 0.53), ball.ActualHeight * (part == "head" ? 0.38 : 0.74))); }
        internal bool AnimationRunning { get { return animationTimer.IsEnabled; } }
        internal bool VisibleFallback { get { return ball.Child == fallback; } }
        public bool MenuOpen { get { return menu.IsOpen; } }
        internal bool Interacting { get { return pressed || menu.IsOpen; } }
        internal ContextMenu Menu { get { return menu; } }

        public ResidentOrb() {
            Title = ProductLanguage.T("大肥译 · 大肥鱼娘"); Width = 176; Height = 177; Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            ball = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = portrait, ToolTip = ProductLanguage.T("单击肥鱼：切换模式与打开功能\n按住拖动：放置肥鱼 · 右键：同一菜单") };
            fallback.HorizontalAlignment = HorizontalAlignment.Center; fallback.VerticalAlignment = VerticalAlignment.Center;
            fallback.ToolTip = ProductLanguage.T("角色素材暂不可用，右键仍可使用翻译功能");
            caption.TextWrapping = TextWrapping.NoWrap; caption.TextTrimming = TextTrimming.CharacterEllipsis;
            pill = new Border { Background = Ui.Brush("#101E32"), BorderBrush = Ui.Brush("#344A63"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 4, 9, 4), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 170, Child = caption };
            edgeCanvas.Children.Add(edgeImage); edgeCanvas.Children.Add(edgeIdleImage);
            var root = new StackPanel { ClipToBounds = true }; root.Children.Add(ball); root.Children.Add(pill); Content = root;
            pill.MouseLeftButtonUp += delegate { OpenMenu(); }; pill.MouseRightButtonUp += delegate { OpenMenu(); };
            pill.MouseLeftButtonDown += delegate { if (InteractionStarted != null) InteractionStarted(); };
            pill.MouseRightButtonDown += delegate { if (InteractionStarted != null) InteractionStarted(); };
            SourceInitialized += delegate { Native.MakeNonActivating(this); };

            menu.Items.Add(modeHeading);
            AddMode("选中 → 小按钮", "button", "label"); AddMode("选中 → 自动翻译", "auto", "actions"); AddMode("剪贴板 → 自动翻译", "clipboard", "clipboard");
            companion.Click += delegate { if (ModeRequested != null) ModeRequested("companion"); else if (CompanionRequested != null) CompanionRequested(); }; menu.Items.Add(companion);
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = ProductLanguage.T("阅读工具"), IsEnabled = false, Icon = MenuIcons.Create("result") });
            Add("屏幕识字", delegate { if (ScreenRequested != null) ScreenRequested(); }, "Ctrl+Alt+S", "screen");
            Add("翻译剪贴板", delegate { if (ClipboardRequested != null) ClipboardRequested(); }, "Ctrl+Alt+V", "clipboard");
            Add("打开结果窗口", delegate { if (ResultRequested != null) ResultRequested(); }, null, "result");
            Add("文字与图片", delegate { if (ReadingRequested != null) ReadingRequested(); }, null, "result");
            var records = new MenuItem { Header = ProductLanguage.T("记录与收藏"), Icon = MenuIcons.Create("bookmark") };
            records.Items.Add(Ui.Item("历史记录 · 最近 30 条", delegate { if (HistoryRequested != null) HistoryRequested(); }, icon: "history"));
            records.Items.Add(Ui.Item("术语收藏", delegate { if (TermsRequested != null) TermsRequested(); }, icon: "bookmark")); menu.Items.Add(records);
            menu.Items.Add(new Separator());
            Add("设置", delegate { if (SettingsRequested != null) SettingsRequested(); }, null, "settings");
            var play = new MenuItem { Header = ProductLanguage.T("和肥鱼玩"), Icon = MenuIcons.Create("heart") };
            play.Items.Add(Ui.Item("摸摸头", delegate { PlayInteraction("head_pat"); }, icon: "heart"));
            play.Items.Add(Ui.Item("喂一口 token · 本地互动", delegate { PlayInteraction("eat_token"); }, icon: "food"));
            var previews = new MenuItem { Header = ProductLanguage.T("动作预览"), Icon = MenuIcons.Create("actions") };
            string[] names = { "idle", "waiting", "thinking", "working", "working_search", "working_command", "success", "error", "dragging", "dragging_release", "dragging_dizzy", "dragging_protest", "head_pat", "poke", "tail", "eat_token" };
            string[] labels = { "待机", "等待", "思考", "书写", "查找", "执行", "完成", "遇到问题", "抱起", "落地", "晕乎乎", "抗议", "摸摸头", "戳戳", "摆尾", "吃 token" };
            for (int i = 0; i < names.Length; i++) { string a = names[i], l = labels[i]; previews.Items.Add(Ui.Item(l, delegate { Preview(a, l); })); }
            play.Items.Add(new Separator()); play.Items.Add(previews); menu.Items.Add(play);
            var display = new MenuItem { Header = ProductLanguage.T("显示与收起"), Icon = MenuIcons.Create("edge") };
            var sizes = new MenuItem { Header = ProductLanguage.T("大小"), Icon = MenuIcons.Create("size") };
            foreach (int size in new[] { 144, 176, 208 }) {
                int sel = size;
                var item = Ui.Item(size == 144 ? "小巧" : size == 176 ? "标准" : "大一点", delegate { Undock(); ApplySize(sel); Native.Clamp(this); TryDock(); if (PositionChanged != null) PositionChanged(); if (PreferencesChanged != null) PreferencesChanged(); }, true);
                menu.Opened += delegate { item.IsChecked = PetSize == sel; }; sizes.Items.Add(item);
            }
            display.Items.Add(sizes);
            var reduce = Ui.Item("减少动态", null, true, icon: "motion"); reduce.Click += delegate { ApplyMotion(reduce.IsChecked); if (PreferencesChanged != null) PreferencesChanged(); };
            var edgeOpt = Ui.Item("贴边探头", null, true, icon: "edge"); edgeOpt.Click += delegate { EdgeHide = edgeOpt.IsChecked; if (!EdgeHide) Undock(); else TryDock(); if (PreferencesChanged != null) PreferencesChanged(); };
            var capOpt = Ui.Item("空闲时隐藏状态文字", null, true, icon: "label"); capOpt.Click += delegate { HideIdleCaption = capOpt.IsChecked; if (PreferencesChanged != null) PreferencesChanged(); };
            menu.Opened += delegate { reduce.IsChecked = ReducedMotion; edgeOpt.IsChecked = EdgeHide; capOpt.IsChecked = HideIdleCaption; };
            display.Items.Add(reduce); display.Items.Add(edgeOpt); display.Items.Add(capOpt); menu.Items.Add(display);
            Add("收起桌面鱼娘", delegate { if (DisableRequested != null) DisableRequested(); }, null, "hide");
            menu.PlacementTarget = ball; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Left;

            ball.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) {
                if (InteractionStarted != null) InteractionStarted();
                if (menu.IsOpen) menu.IsOpen = false;
                Undock(); origin = Native.Cursor(); initialBounds = Native.Bounds(this); pressed = true; dragged = false; ball.CaptureMouse(); e.Handled = true;
            };
            ball.MouseMove += delegate (object s, MouseEventArgs e) {
                if (!pressed) return; Point cur = Native.Cursor(); Vector delta = cur - origin;
                if (!dragged && delta.Length < 4) return;
                if (!dragged) { chain = -1; previewing = false; animation.Play("dragging", int.MaxValue); RenderFrame(); }
                dragged = true; Native.MoveWithoutActivation(this, initialBounds.X + delta.X, initialBounds.Y + delta.Y); e.Handled = true;
            };
            ball.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e) {
                if (!pressed) return; pressed = false; ball.ReleaseMouseCapture();
                if (dragged) { Native.Clamp(this); TryDock(); if (PositionChanged != null) PositionChanged(); StartRelease(); }
                else { var pos = e.GetPosition(ball); PlayInteraction(pos.Y < ball.ActualHeight * 0.48 ? "head_pat" : pos.X > ball.ActualWidth * 0.72 ? "tail" : "poke"); OpenMenu(); TryDock(); }
                e.Handled = true;
            };
            ball.LostMouseCapture += delegate { if (pressed && dragged) { Native.Clamp(this); TryDock(); if (PositionChanged != null) PositionChanged(); StartRelease(); } pressed = false; };
            ball.MouseRightButtonDown += delegate { if (InteractionStarted != null) InteractionStarted(); };
            ball.MouseRightButtonUp += delegate (object s, MouseButtonEventArgs e) { OpenMenu(); e.Handled = true; };
            KeyDown += delegate (object s, KeyEventArgs e) { if (e.Key == Key.Escape) { menu.IsOpen = false; e.Handled = true; } };
            animationTimer.Interval = TimeSpan.FromMilliseconds(42); animationTimer.Tick += delegate { Animate(); };
            IsVisibleChanged += delegate { if (IsVisible) { lastTick = clock.ElapsedMilliseconds; Animate(); animationTimer.Start(); } else animationTimer.Stop(); };
            Closed += delegate { animationTimer.Stop(); CloseMenu(); };
            ApplySize(176); RenderFrame();
        }
        public void SetStatus(string state, string text, int durationMs) {
            animation.SetBase(state); statusText = ProductLanguage.T(text); statusDeadline = durationMs > 0 ? clock.ElapsedMilliseconds + durationMs : 0;
            if (!previewing && captionDeadline == 0) caption.Text = text; caption.ToolTip = text; RenderFrame();
        }
        public void PlayInteraction(string action) {
            chain = -1; previewing = false; animation.Play(action, 0);
            caption.Text = action == "head_pat" ? "摸摸头，继续陪你读" : action == "tail" ? "尾巴也想伸个懒腰" : action == "eat_token" ? "补充一点阅读能量" : "需要读哪一段？";
            captionDeadline = clock.ElapsedMilliseconds + 2200; RenderFrame();
        }
        internal void Preview(string action, string label) { PetClip c; if (!PetAssets.Shared.Clips.TryGetValue(action, out c)) { caption.Text = "角色素材缺失，仍可划词"; return; } chain = -1; previewing = true; animation.Play(action, c.loop ? 3500 : 0); caption.Text = "动作预览 · " + label; captionDeadline = 0; RenderFrame(); }
        internal void ApplyPreferences(Settings s) {
            foreach (object e in menu.Items) { var m = e as MenuItem; if (m != null && m.Tag is string) m.IsChecked = Equals(m.Tag, s.Mode); }
            modeHeading.Header = ProductLanguage.T("使用模式") + (s.Enabled ? "" : " · " + ProductLanguage.T("已暂停"));
            EdgeHide = s.EdgeHide; HideIdleCaption = s.HideIdleCaption; if (!EdgeHide) Undock();
            if (PetSize != s.PetSize) { Undock(); ApplySize(s.PetSize); }
            if (ReducedMotion != s.ReducedMotion) ApplyMotion(s.ReducedMotion);
        }
        internal void SetReducedMotionForTest(bool reduced) { ApplyMotion(reduced); }
        void ApplySize(int size) { PetSize = LocalStore.Clamp(size, 144, 208); Width = PetSize; ball.Width = PetSize; ball.Height = PetSize * 344.0 / 412.0; Height = ball.Height + 30; }
        void ApplyMotion(bool reduced) { animation.ReducedMotion = reduced; animationTimer.Interval = TimeSpan.FromMilliseconds(reduced ? 250 : 42); if (reduced) { chain = -1; animation.ClearOverlay(); previewing = false; } shownIndex = -1; RenderFrame(); }
        void StartRelease() { if (ReducedMotion) { animation.ClearOverlay(); RenderFrame(); return; } chain = 0; animation.Play("dragging_release", 0); chainDeadline = clock.ElapsedMilliseconds + 2058; RenderFrame(); }
        void Animate() {
            long now = clock.ElapsedMilliseconds; int elapsed = (int)Math.Min(1000, Math.Max(0, now - lastTick)); lastTick = now;
            animation.Tick(elapsed);
            if (chain >= 0 && now >= chainDeadline) {
                if (chain == 0) { chain = 1; animation.Play("dragging_dizzy", 840); chainDeadline = now + 840; }
                else if (chain == 1) { chain = 2; animation.Play("dragging_protest", 0); chainDeadline = now + 4032; }
                else { chain = -1; animation.ClearOverlay(); }
            }
            if (statusDeadline > 0 && now >= statusDeadline) { statusDeadline = 0; animation.SetBase("idle"); statusText = companion.IsChecked ? "陪伴模式 · 划词已关闭" : "阅读就绪"; }
            if (previewing && !animation.HasOverlay) { previewing = false; caption.Text = statusText; }
            if (captionDeadline > 0 && now >= captionDeadline) { captionDeadline = 0; if (!previewing) caption.Text = statusText; }
            if (captionDeadline == 0 && !previewing && caption.Text != statusText) caption.Text = statusText;
            if (!ReducedMotion && animation.BaseClip == "idle" && animation.ActiveClip == "idle" && now >= nextMicro && !Interacting && (dockSide.Length == 0 || edge.Progress == 1)) { animation.Play("eat_token", 0); nextMicro = now + 45000; }
            if (dockSide.Length == 0 || edge.Progress > 0) RenderFrame();
            AnimateEdge(elapsed);
            var vis = dockSide.Length > 0 && edge.Progress < 1 ? Visibility.Collapsed : HideIdleCaption && animation.BaseClip == "idle" && !IsMouseOver && !Interacting && captionDeadline == 0 && !previewing ? Visibility.Hidden : Visibility.Visible;
            if (pill.Visibility != vis) pill.Visibility = vis;
        }
        void RenderFrame() {
            if (shownIndex == animation.Index && shownClip == animation.ActiveClip) return;
            var frame = PetAssets.Shared.Image(animation.ActiveClip, animation.Index);
            if (frame != null) { portrait.Source = frame; if (dockSide.Length == 0 || edge.Progress == 1) ball.Child = portrait; } else if (dockSide.Length == 0 || edge.Progress == 1) ball.Child = fallback;
            shownIndex = animation.Index; shownClip = animation.ActiveClip;
        }
        void Add(string text, Action action, string shortcut, string icon) { var m = Ui.Item(text, action, icon: icon, shortcut: shortcut); m.Padding = new Thickness(10, 7, 10, 7); menu.Items.Add(m); }
        void AddMode(string text, string mode, string icon) { var m = Ui.Item(text, delegate { if (ModeRequested != null) ModeRequested(mode); }, true, icon: icon); m.Tag = mode; m.Padding = new Thickness(10, 5, 10, 5); menu.Items.Add(m); }
        void CloseMenu() {
            if (!menu.IsOpen) return;
            menu.IsOpen = false;
            var d = Dispatcher;
            if (d != null && !d.HasShutdownStarted && !d.HasShutdownFinished) try { d.Invoke(DispatcherPriority.Background, new Action(delegate { })); } catch (InvalidOperationException) { }
        }
        internal void OpenMenu() { if (InteractionStarted != null) InteractionStarted(); menu.IsOpen = true; }
        internal void Suspend() { animationTimer.Stop(); CloseMenu(); Hide(); }
        internal void RestorePosition(Settings s) {
            ApplyPreferences(s); Show(); var b = Native.Bounds(this);
            if (s.OrbX == int.MinValue || s.OrbY == int.MinValue) {
                var w = Forms.Screen.FromPoint(new System.Drawing.Point((int)Native.Cursor().X, (int)Native.Cursor().Y)).WorkingArea;
                Native.MoveWithoutActivation(this, w.Right - b.Width - 24, w.Top + w.Height * 0.45);
            } else Native.MoveWithoutActivation(this, s.OrbX, s.OrbY);
            Native.Clamp(this); UpdateLayout(); TryDock();
        }
        internal void TryDock() {
            if (!EdgeHide || !IsVisible) return;
            var b = Native.Bounds(this); var w = Forms.Screen.FromPoint(new System.Drawing.Point((int)(b.X + b.Width / 2), (int)(b.Y + b.Height / 2))).WorkingArea;
            if (b.X - w.Left <= 20) dockSide = "left"; else if (w.Right - b.Right <= 20) dockSide = "right"; else { dockSide = ""; return; }
            dockWork = w; dockY = b.Y; edge.Open(); lastEdge = -1;
        }
        void Undock() {
            if (dockSide.Length == 0) return; var pos = SavedPosition; dockSide = ""; Width = PetSize; UpdateLayout();
            Native.MoveWithoutActivation(this, pos.X, pos.Y); ball.Child = portrait; shownIndex = -1; lastEdge = -1; RenderFrame();
        }
        void AnimateEdge(int elapsed) {
            if (dockSide.Length == 0) return;
            var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)SavedPosition.X, (int)dockY)).WorkingArea;
            if (screen != dockWork) { Undock(); Native.Clamp(this); TryDock(); if (dockSide.Length == 0) return; }
            var bounds = Native.Bounds(this); var hit = bounds; hit.Inflate(12, 12);
            bool busy = animation.BaseClip != "idle" || animation.HasOverlay || chain >= 0 || previewing;
            edge.Tick(elapsed, hit.Contains(Native.Cursor()), Interacting || busy, ReducedMotion);
            double progress = edge.Progress;
            if (progress == lastEdge) { if (progress == 1 && ball.Child != portrait) { ball.Child = portrait; shownIndex = -1; RenderFrame(); } return; }
            lastEdge = progress;
            double eased = progress * progress * (3 - 2 * progress); Width = PetSize * (0.33 + 0.67 * eased); UpdateLayout();
            bounds = Native.Bounds(this); Native.MoveWithoutActivation(this, dockSide == "left" ? dockWork.Left : dockWork.Right - bounds.Width, dockY);
            if (progress < 1) {
                var frame = EdgeArt.Frame((int)Math.Round(progress * 7)); if (frame == null) { ball.Child = portrait; return; }
                edgeImage.Source = frame; double size = PetSize * 0.68; edgeImage.Width = edgeImage.Height = size;
                double left = -size * 0.25 + (PetSize * 0.25 + size * 0.25) * eased;
                Canvas.SetLeft(edgeImage, dockSide == "left" ? left : Width - left - size); Canvas.SetTop(edgeImage, PetSize * 0.08);
                edgeImage.RenderTransform = new ScaleTransform(dockSide == "left" ? 1 : -1, 1); edgeCanvas.Width = Width; edgeCanvas.Height = ball.Height; ball.Child = edgeCanvas;
                double fade = LocalStore.Clamp((progress - 0.8) / 0.2, 0, 1); edgeImage.Opacity = 1 - fade; edgeIdleImage.Opacity = fade; edgeIdleImage.Source = portrait.Source; edgeIdleImage.Width = PetSize; edgeIdleImage.Height = ball.Height;
                Canvas.SetLeft(edgeIdleImage, dockSide == "left" ? 0 : Width - PetSize); Canvas.SetTop(edgeIdleImage, 0);
            } else { ball.Child = portrait; shownIndex = -1; RenderFrame(); }
        }
    }
}
