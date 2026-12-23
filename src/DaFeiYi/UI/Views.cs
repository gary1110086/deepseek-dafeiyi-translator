using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace LightTranslate {
    public partial class PopupView : Window {
        public string AnswerText = "";
        public bool Pinned; public string CurrentMode = "translate";
        string sourceValue = "";
        public string SourceText { get { return sourceValue; } }
        public int HistoryCount { get { return recentItems.Count; } }
        internal ContextMenu HistoryMenu { get; private set; }
        public bool IsExpanded; bool customSize, sourceExpanded, busy;
        ReadingBackdrop readingBackground;
        internal string BackgroundTheme { get { return readingBackground.Theme; } }
        Settings readingSettings = new Settings(), serviceSettings = new Settings();
        TermLookup lookup = new TermLookup(new List<TermEntry>());
        internal int ReadingFontSize { get { return readingSettings.ReadingFontSize; } }
        internal double ReadingLineSpacing { get { return readingSettings.ReadingLineSpacing; } }
        internal double ReadingShade { get { return readingBackground.FocusOpacity; } }
        internal bool RecoveryVisible { get { return recovery != null && recovery.Visibility == Visibility.Visible; } }
        public string SelectedAnswerText { get { return answer.Selection.Text.Trim(); } }

        public event Action<int, double> ReadingChanged;
        public event Action<TermEntry> TermClicked;
        public event Action<string> ModeRequested, FollowRequested, TargetLanguageRequested, PolishStyleRequested;
        public event Action DismissRequested, SettingsRequested, RetryRequested, TriggerModeRequested, ScreenRequested, WebsiteRecoveryRequested, ClearHistoryRequested, FavoriteRequested, TermsRequested;
        public event Action<string, string, bool> ServiceRequested;
        public event Action<CachedResult> RecentRequested;

        StackPanel recovery; Button recoverWebsite, serviceButton, translate, explain, polish, langButton, pin, send, copy, expand, recent, trigger, favorite;
        TextBlock source, status, provider, termHint; RichTextBox answer; TextBox follow;
        Image sourcePreview; ScrollViewer sourceScroll;
        List<CachedResult> recentItems = new List<CachedResult>();

        public void SetAppearance(Settings s) { readingSettings = s.Copy(); readingBackground.Apply(s); RenderSource(); RenderAnswer(answer.VerticalOffset); }
        public void SetTerms(IList<TermEntry> entries) { lookup = new TermLookup(entries); RenderSource(); RenderAnswer(answer.VerticalOffset); }
        public void ToggleExpanded() { customSize = false; IsExpanded = !IsExpanded; Width = IsExpanded ? 500 : 400; Height = IsExpanded ? 590 : 440; expand.Content = IsExpanded ? "↙" : "↗"; expand.ToolTip = Ui.T(IsExpanded ? "收回紧凑窗口" : "展开阅读 · Ctrl+E"); if (!busy) FitContent(); }

        public PopupView() {
            bool en = ProductLanguage.Interface == "en";
            Title = Ui.T("大肥译 · 选中即理解"); Width = 400; Height = 440; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
            var grid = Ui.Rows(false, false, false, true, false, false, false);

            provider = Ui.Lbl("大肥译", 14, "#F4F1E8"); provider.VerticalAlignment = VerticalAlignment.Center;
            serviceButton = Ui.Button("", ShowServiceMenu, false); serviceButton.Content = provider; serviceButton.Padding = Ui.Pad(4); serviceButton.Background = Brushes.Transparent;
            var brand = Ui.H(WhaleTheme.Portrait(36), serviceButton); brand.VerticalAlignment = VerticalAlignment.Center;
            pin = Ui.Button("", TogglePin, false); UpdatePin();
            expand = Ui.Button("↗", ToggleExpanded, false); expand.ToolTip = Ui.T("展开阅读 · Ctrl+E");
            var settings = Ui.Button("⚙", () => { if (SettingsRequested != null) SettingsRequested(); }, false); settings.ToolTip = Ui.T("设置");
            var screen = Ui.Button("▣", () => { if (ScreenRequested != null) ScreenRequested(); }, false); screen.ToolTip = Ui.T("屏幕识字 / 截图翻译 · Ctrl+Alt+S");
            var typo = Ui.Button("Aa", null, false); typo.ToolTip = Ui.T("阅读排版 · 字号与行距"); typo.Click += (s, e) => ShowReadingMenu(typo);
            var close = Ui.Button("×", () => { if (DismissRequested != null) DismissRequested(); }, false); close.ToolTip = Ui.T("关闭 · Esc");
            var tools = Ui.H(pin, expand, typo, screen, settings, close);
            foreach (Button b in tools.Children) { b.Width = b.Height = 27; b.Padding = Ui.Pad(0); b.FontSize = b == typo ? 12 : 16; b.Margin = Ui.Pad(2, 0, 0, 0); b.Background = Brushes.Transparent; }
            var head = Ui.Cols(brand, tools); head.Background = Brushes.Transparent; head.Margin = Ui.Pad(0, 0, 0, 12); Ui.Row(grid, head, 0);

            source = Ui.Lbl("选中一段文字，开始理解。", 11, "#AEBFD3");
            sourceScroll = new ScrollViewer { MaxHeight = 42, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = source };
            var srcToggle = Ui.Button("⌄", () => { sourceExpanded = !sourceExpanded; sourceScroll.MaxHeight = sourceExpanded ? 120 : 42; }, false);
            srcToggle.ToolTip = Ui.T("展开 / 收起原文"); srcToggle.Padding = Ui.Pad(3, 0); srcToggle.Background = Brushes.Transparent; srcToggle.Height = 16; DockPanel.SetDock(srcToggle, Dock.Right);
            termHint = Ui.Lbl("选中原文", 10, "#8CD3DF"); termHint.VerticalAlignment = VerticalAlignment.Center;
            var srcHead = new DockPanel { Margin = Ui.Pad(0, 0, 0, 4) }; srcHead.Children.Add(srcToggle); srcHead.Children.Add(termHint);
            sourcePreview = new Image { Height = 74, Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed, Margin = Ui.Pad(0, 6, 0, 0) };
            var srcBox = Ui.Card(Ui.V(srcHead, sourceScroll, sourcePreview), radius: 9); srcBox.Padding = Ui.Pad(10, 7, 10, 8); srcBox.Margin = Ui.Pad(0, 0, 0, 10); Ui.Row(grid, srcBox, 1);

            translate = Ui.Button("翻译", () => { if (ModeRequested != null) ModeRequested("translate"); }, true);
            explain = Ui.Button("解释", () => { if (ModeRequested != null) ModeRequested("explain"); }, false);
            polish = Ui.Button("润色", () => { if (ModeRequested != null) ModeRequested("polish"); }, false);
            polish.ToolTip = Ui.T("优化选中文字 · Ctrl+3；右键切换风格"); polish.PreviewMouseRightButtonUp += (s, e) => { ShowPolishMenu(); e.Handled = true; };
            langButton = Ui.Button("中↔英", CycleTargetLanguage, false);
            langButton.ToolTip = Ui.T("左键切换翻译方向；右键选择全部语言"); langButton.PreviewMouseRightButtonUp += (s, e) => { ShowTargetMenu(); e.Handled = true; };
            foreach (var b in new[] { translate, explain, polish }) { b.Padding = en ? Ui.Pad(5) : Ui.Pad(8, 5); b.FontSize = en ? 11 : 12; if (b != translate) b.Margin = Ui.Pad(3, 0, 0, 0); }
            langButton.Padding = Ui.Pad(6, 5); langButton.FontSize = 10; langButton.Margin = Ui.Pad(4, 0, 0, 0); langButton.Background = Ui.Brush("#101E32"); langButton.Foreground = Ui.Brush("#8CD3DF");

            copy = Ui.Button("复制", () => CopyText(false), false); copy.ToolTip = Ui.T("复制译文；右键可复制原文 / 双语"); copy.Background = Brushes.Transparent; copy.Padding = en ? Ui.Pad(4, 5) : Ui.Pad(6, 5);
            var copyMenu = new ContextMenu();
            copyMenu.Items.Add(Ui.Item("复制译文", () => CopyText(false))); copyMenu.Items.Add(Ui.Item("复制原文", CopySource));
            copyMenu.Items.Add(Ui.Item("复制双语 · Ctrl+Shift+C", () => CopyText(true))); copyMenu.Items.Add(new Separator());
            copyMenu.Items.Add(Ui.Item("重新生成 · Ctrl+R", () => { if (RetryRequested != null) RetryRequested(); }));
            copy.ContextMenu = copyMenu;
            recent = Ui.Button("历史", ShowRecent, false); recent.ToolTip = Ui.T("最近 30 条历史记录 · 关闭后仍保留"); recent.Background = Brushes.Transparent; recent.Padding = en ? Ui.Pad(4, 5) : Ui.Pad(6, 5);
            favorite = Ui.Button("", () => { if (FavoriteRequested != null) FavoriteRequested(); }, false); favorite.Content = MenuIcons.Create("bookmark"); favorite.ToolTip = Ui.T("收藏术语 · Ctrl+S；右键打开术语本"); favorite.Padding = Ui.Pad(5); favorite.Background = Brushes.Transparent;
            var favMenu = new ContextMenu(); favMenu.Items.Add(Ui.Item("打开术语收藏", () => { if (TermsRequested != null) TermsRequested(); }, icon: "bookmark")); favorite.ContextMenu = favMenu;
            var resultTools = Ui.H(favorite, recent, copy);
            var modes = Ui.Cols(Ui.H(translate, explain, polish, langButton), resultTools); modes.Margin = Ui.Pad(0, 0, 0, 10); Ui.Row(grid, modes, 2);

            answer = new RichTextBox { IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = Ui.Pad(0), Background = Brushes.Transparent, Padding = Ui.Pad(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = Ui.Font, FontSize = 14, Foreground = Ui.Brush("#DEE8F4") };
            Ui.Row(grid, answer, 3);

            status = Ui.Lbl("由你的 DeepSeek API 提供", 10, "#9DAFC7"); status.VerticalAlignment = VerticalAlignment.Center;
            recoverWebsite = Ui.Button("检查官网 / 登录", () => { if (WebsiteRecoveryRequested != null) WebsiteRecoveryRequested(); }, false); recoverWebsite.FontSize = 11;
            var retryBtn = Ui.Button("重试这次请求", () => { if (RetryRequested != null) RetryRequested(); }, true); retryBtn.FontSize = 11; retryBtn.Margin = Ui.Pad(7, 0, 0, 0);
            recovery = Ui.H(recoverWebsite, retryBtn); recovery.Visibility = Visibility.Collapsed; recovery.Margin = Ui.Pad(0, 7, 0, 0);
            var statusContent = Ui.V(status, recovery);
            InitializeSpeech(resultTools, statusContent);
            trigger = Ui.Button("点击模式", () => { if (TriggerModeRequested != null) TriggerModeRequested(); }, false); trigger.Padding = Ui.Pad(7, 3); trigger.FontSize = 10; trigger.ToolTip = Ui.T("点击切换：小按钮 / 自动翻译 / 剪贴板 / 仅陪伴");
            var statusRow = Ui.Cols(statusContent, trigger); statusRow.Margin = Ui.Pad(0, 8, 0, 9); Ui.Row(grid, statusRow, 4);

            follow = new TextBox { ToolTip = Ui.T("继续追问当前内容，Enter 发送"), MinHeight = 33, Padding = Ui.Pad(9, 7), Text = "", Tag = Ui.T("问问这段…  Enter 发送") };
            InitializeReadingImageInput();
            send = Ui.Button("↑", SubmitFollow, true); send.Width = 34; send.Padding = Ui.Pad(0); send.FontSize = 17; send.ToolTip = Ui.T("追问 · Enter"); send.Margin = Ui.Pad(7, 0, 0, 0);
            Ui.Row(grid, Ui.Cols(follow, send), 6);
            InitializeReadingStrip(grid);

            follow.KeyDown += (s, e) => { if (e.Key == Key.Enter && !Keyboard.IsKeyDown(Key.LeftShift)) { SubmitFollow(); e.Handled = true; } };
            KeyDown += (s, e) => {
                if (e.Key == Key.Escape) { e.Handled = true; if ((ReadingPreviewEscape == null || !ReadingPreviewEscape()) && DismissRequested != null) DismissRequested(); }
                if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                if (e.Key == Key.P) { TogglePin(); e.Handled = true; }
                else if (e.Key == Key.E) { ToggleExpanded(); e.Handled = true; }
                else if (e.Key == Key.R && RetryRequested != null) { RetryRequested(); e.Handled = true; }
                else if (e.Key == Key.S && !busy && FavoriteRequested != null) { FavoriteRequested(); e.Handled = true; }
                else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) { CopyText(true); e.Handled = true; }
                else if (e.Key == Key.D1 && ModeRequested != null) { ModeRequested("translate"); e.Handled = true; }
                else if (e.Key == Key.D2 && ModeRequested != null) { ModeRequested("explain"); e.Handled = true; }
                else if (e.Key == Key.D3 && ModeRequested != null) { ModeRequested("polish"); e.Handled = true; }
            };
            Closing += (s, e) => { if (!Application.Current.Dispatcher.HasShutdownStarted) { e.Cancel = true; if (DismissRequested != null) DismissRequested(); else Hide(); } };
            readingBackground = ReadingBackdrop.Wrap(grid); Ui.Frame(this, readingBackground, 0);
            SizeChanged += (s, e) => { if (e.WidthChanged && answer != null && AnswerText.Length > 0) RenderAnswer(answer.VerticalOffset); if (IsVisible) Native.Clamp(this); };
            SetAnswer(en ? "Ready.\nSelect text, then click Translate, Explain or Polish." : "准备好了。\n选中文字后点击「翻译」「解释」或「润色」，即可开始。");
            PopupResize.Attach(this, () => { customSize = true; });
        }

        void CycleTargetLanguage() { string c = serviceSettings.TargetLanguage; if (TargetLanguageRequested != null) TargetLanguageRequested(c == "auto" ? "en" : c == "en" ? "zh-CN" : "auto"); }
        void ShowTargetMenu() {
            var menu = new ContextMenu { PlacementTarget = langButton, Placement = PlacementMode.Bottom };
            foreach (string code in new[] { "auto", "zh-CN", "en", "ja" }) { string c = code; menu.Items.Add(Ui.Item(ProductLanguage.TargetName(c), () => { if (TargetLanguageRequested != null) TargetLanguageRequested(c); }, true, serviceSettings.TargetLanguage == c)); }
            menu.IsOpen = true;
        }
        void ShowPolishMenu() {
            var menu = new ContextMenu { PlacementTarget = polish, Placement = PlacementMode.Bottom };
            menu.Items.Add(new MenuItem { Header = Ui.T("优化与润色风格"), IsEnabled = false });
            foreach (string st in new[] { "natural", "academic", "concise", "polite" }) { string s = st; menu.Items.Add(Ui.Item(ProductLanguage.PolishStyleName(s), () => { if (PolishStyleRequested != null) PolishStyleRequested(s); }, true, serviceSettings.PolishStyle == s)); }
            menu.IsOpen = true;
        }
        void TogglePin() { Pinned = !Pinned; UpdatePin(); }
        void UpdatePin() {
            pin.Content = new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse("M 3,2 L 11,2 L 10,6 L 13,10 L 1,10 L 4,6 Z M 7,10 L 7,15"), Stroke = Ui.Brush(Pinned ? "#8CD3DF" : "#AEBFD3"), StrokeThickness = 1.2, Fill = Pinned ? Ui.Brush("#274860") : Brushes.Transparent, Width = 14, Height = 16, Stretch = Stretch.Uniform };
            pin.ToolTip = Ui.T(Pinned ? "取消固定 · Ctrl+P" : "固定浮窗 · Ctrl+P");
        }
        public void CopyText(bool bilingual) { if (busy || string.IsNullOrWhiteSpace(AnswerText)) return; try { Clipboard.SetText(bilingual ? sourceValue + "\n\n" + AnswerText : AnswerText); status.Text = Ui.T(bilingual ? "已复制双语" : "已复制译文"); } catch { status.Text = Ui.T("剪贴板忙，请稍后再试"); } }
        void CopySource() { try { Clipboard.SetText(sourceValue); status.Text = Ui.T("已复制原文"); } catch { status.Text = Ui.T("剪贴板忙，请稍后再试"); } }
        public void SetRecent(IList<CachedResult> entries) { recentItems = new List<CachedResult>(entries); }
        public void ShowRecent() {
            var menu = new ContextMenu { MaxHeight = 430, MaxWidth = 440, PlacementTarget = recent, Placement = PlacementMode.Bottom }; HistoryMenu = menu;
            menu.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'><Border Background='#17263E' BorderBrush='#46617E' BorderThickness='1' CornerRadius='13' Padding='5'><ScrollViewer MaxHeight='410' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer></Border></ControlTemplate>");
            menu.Items.Add(new MenuItem { Header = recentItems.Count == 0 ? "还没有历史记录" : "最近 " + recentItems.Count + " 条 · 点选即可重看", IsEnabled = false });
            foreach (var r in recentItems) {
                var saved = r; string text = saved.Source.Replace('\n', ' ').Replace('\r', ' '); if (text.Length > 28) text = text.Substring(0, 28) + "…";
                DateTime t; string stamp = DateTime.TryParse(saved.UpdatedUtc ?? saved.CreatedUtc, null, DateTimeStyles.RoundtripKind, out t) ? t.ToLocalTime().ToString("MM-dd HH:mm") + "  " : "";
                if (saved.Turns != null && saved.Turns.Count > 0) text = (ProductLanguage.Interface == "en" ? "Follow-ups " : "追问 ") + saved.Turns.Count + " · " + text;
                var item = new MenuItem { Header = new TextBlock { Text = stamp + (saved.Mode == "polish" ? "润色  " : saved.Mode == "explain" ? "解释  " : "翻译  ") + text, MaxWidth = 355, TextTrimming = TextTrimming.CharacterEllipsis }, ToolTip = new TextBlock { Text = saved.Source, MaxWidth = 350, MaxHeight = 240, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis } };
                item.Click += (s, e) => { if (RecentRequested != null) RecentRequested(saved); }; menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var clear = Ui.Item("清空历史记录", () => { if (ClearHistoryRequested != null) ClearHistoryRequested(); }); clear.IsEnabled = recentItems.Count > 0; menu.Items.Add(clear);
            menu.IsOpen = true;
        }
        public void SetTriggerMode(string mode) { trigger.Content = Ui.T(mode == "companion" ? "陪伴模式" : mode == "clipboard" ? "剪贴板模式" : mode == "auto" ? "自动模式" : "点击模式"); trigger.Foreground = Ui.Brush(mode != "button" ? "#8CD3DF" : "#AEBFD3"); }
        void FitContent() {
            if (IsExpanded || customSize || busy) return;
            var f = new FormattedText(AnswerText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(answer.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), ReadingFontSize, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(250, Width - 62), LineHeight = ReadingFontSize * ReadingLineSpacing };
            Height = LocalStore.Clamp(f.Height + 264, 360, 470);
        }
        void SubmitFollow() { if (!send.IsEnabled || string.IsNullOrWhiteSpace(follow.Text) || FollowRequested == null) return; string d = follow.Text; FollowRequested(d.Trim()); if (busy && follow.Text == d) follow.Clear(); }
        internal void RestoreFollowQuestion(string q) { if (string.IsNullOrWhiteSpace(follow.Text) && !string.IsNullOrWhiteSpace(q)) follow.Text = q; }
        internal void SetImage(ImageRequest img) { StopSpeech(); sourcePreview.Visibility = img == null ? Visibility.Collapsed : Visibility.Visible; sourcePreview.Source = img == null ? null : Ui.Bitmap(img.Png); }
        public void SetSource(string text) { SetImage(null); if (sourceValue != text) { sourceExpanded = false; sourceScroll.MaxHeight = 42; } sourceValue = text ?? ""; RenderSource(); }
        void RenderSource() { source.Text = sourceValue; source.FontSize = Math.Max(11, ReadingFontSize - 2); lookup.Decorate(source.Inlines, OnTerm); termHint.Text = Ui.T(lookup.Find(sourceValue).Count > 0 ? "选中原文 · 下划线可看收藏" : "选中原文"); }
        void OnTerm(TermEntry entry) { if (TermClicked != null) TermClicked(entry); }
        internal void SetReadingStyle(int font, double spacing) { readingSettings.ReadingFontSize = LocalStore.Clamp(font, 12, 20); readingSettings.ReadingLineSpacing = LocalStore.Clamp(spacing, 1.4, 2.0); RenderSource(); RenderAnswer(answer.VerticalOffset); FitContent(); if (ReadingChanged != null) ReadingChanged(ReadingFontSize, ReadingLineSpacing); }
        void ShowReadingMenu(Button anchor) {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom }; menu.Items.Add(new MenuItem { Header = Ui.T("阅读排版 · 自动保存"), IsEnabled = false });
            var fonts = new MenuItem { Header = Ui.T("字号") }; foreach (int v in new[] { 12, 14, 16, 18, 20 }) { int sz = v; fonts.Items.Add(Ui.Item(sz + " px", () => SetReadingStyle(sz, ReadingLineSpacing), true, sz == ReadingFontSize)); }
            var lines = new MenuItem { Header = Ui.T("行距") }; double[] vals = { 1.45, 23.0 / 14.0, 1.9 }; string[] labs = { "紧凑", "舒适", "宽松" };
            for (int i = 0; i < vals.Length; i++) { double sp = vals[i]; lines.Items.Add(Ui.Item(labs[i], () => SetReadingStyle(ReadingFontSize, sp), true, Math.Abs(sp - ReadingLineSpacing) < 0.06)); }
            menu.Items.Add(fonts); menu.Items.Add(lines); menu.Items.Add(new Separator()); menu.Items.Add(Ui.Item("恢复默认排版", () => SetReadingStyle(14, 23.0 / 14.0))); menu.IsOpen = true;
        }
        public void SetProvider(string text) { provider.ToolTip = text; }
        public void SetService(Settings s) {
            serviceSettings = s.Copy();
            provider.Text = s.Service == "web" ? Ui.T("官网账号 ⌄") : s.Model == "deepseek-flash" ? "Flash ⌄" : s.Model == "deepseek-v4-pro" ? "Pro ⌄" : "DeepSeek ⌄";
            serviceButton.ToolTip = ServiceProfile.Label(s) + " · 点击切换";
            langButton.Content = ProductLanguage.TargetShort(s.TargetLanguage);
            langButton.ToolTip = ProductLanguage.TargetName(s.TargetLanguage) + "\n" + Ui.T("左键切换翻译方向；右键选择全部语言");
            polish.ToolTip = Ui.T("优化选中文字 · Ctrl+3；右键切换风格") + "（" + ProductLanguage.PolishStyleName(s.PolishStyle) + "）";
        }
        void ShowServiceMenu() {
            var menu = new ContextMenu { PlacementTarget = serviceButton };
            menu.Items.Add(new MenuItem { Header = Ui.T("下一次请求使用"), IsEnabled = false }); menu.Items.Add(new MenuItem { Header = Ui.T("API 模型 · 使用 API Key"), IsEnabled = false });
            var seen = new HashSet<string>();
            foreach (string name in new[] { "deepseek-flash", "deepseek-v4-pro", serviceSettings.Model }) {
                if (!seen.Add(name)) continue; string m = name;
                var ch = Ui.Item(name == "deepseek-flash" ? "Flash · 日常阅读" : name == "deepseek-v4-pro" ? "Pro · 复杂解释" : name, () => { if (ServiceRequested != null) ServiceRequested("api", m, serviceSettings.Thinking); }, true, serviceSettings.Service == "api" && serviceSettings.Model == name);
                ch.Tag = name; menu.Items.Add(ch);
            }
            menu.Items.Add(new Separator());
            foreach (bool th in new[] { false, true }) { bool v = th; var it = Ui.Item(th ? "深度思考" : "标准 · 快速回答", () => { if (ServiceRequested != null) ServiceRequested(serviceSettings.Service, serviceSettings.Model, v); }, true, serviceSettings.Thinking == th); it.IsEnabled = serviceSettings.Service == "web" || ServiceProfile.SupportsThinking(serviceSettings.Model); menu.Items.Add(it); }
            menu.Items.Add(new Separator());
            menu.Items.Add(Ui.Item("DeepSeek 官网 · 登录账号", () => { if (ServiceRequested != null) ServiceRequested("web", serviceSettings.Model, serviceSettings.Thinking); }, true, serviceSettings.Service == "web"));
            menu.Items.Add(Ui.Item("管理连接…", () => { if (SettingsRequested != null) SettingsRequested(); }, icon: "settings"));
            menu.IsOpen = true;
        }
        public void SetBusy(bool isBusy, string msg) { if (isBusy) StopSpeech(); busy = isBusy; status.Text = Ui.T(msg); send.IsEnabled = copy.IsEnabled = favorite.IsEnabled = !busy; if (busy && !IsExpanded) Height = Math.Max(360, Height); if (!busy) FitContent(); }
        internal void SetRecovery(bool visible, bool web) { recovery.Visibility = visible ? Visibility.Visible : Visibility.Collapsed; recoverWebsite.Visibility = web ? Visibility.Visible : Visibility.Collapsed; }
        public void SelectMode(string mode) { CurrentMode = mode; StyleTab(translate, mode == "translate"); StyleTab(explain, mode == "explain"); StyleTab(polish, mode == "polish"); }
        static void StyleTab(Button b, bool on) { b.Background = Ui.Brush(on ? "#8CD3DF" : "#21344F"); b.Foreground = Ui.Brush(on ? "#101C30" : "#CAD7E8"); }
        public void SetAnswer(string text) { string next = text ?? ""; double off = busy && AnswerText.Length > 0 && next.StartsWith(AnswerText, StringComparison.Ordinal) ? answer.VerticalOffset : 0; if (readingAnswer && AnswerText != next) StopSpeech(); AnswerText = next; RenderAnswer(off); if (!busy) FitContent(); }
        void RenderAnswer(double offset) { answer.Document = ReadingTypography.Render(AnswerText, Width - 70, readingSettings); lookup.Decorate(answer.Document, OnTerm); readingBackground.SetReadingLoad(AnswerText, IsExpanded); answer.UpdateLayout(); answer.ScrollToVerticalOffset(offset); }
    }

    public class ChipView : Window {
        public event Action<string> Requested;
        public event Action JoinRequested;
        Border surface, grip; bool pressed; Point origin; Rect initial;
        internal bool Interacting { get { return pressed; } }
        internal Point DragPoint { get { return grip.PointToScreen(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2)); } }
        internal Rect HoverBounds { get { var p = surface.PointToScreen(new Point()); var dpi = VisualTreeHelper.GetDpi(this); return new Rect(p.X, p.Y, surface.ActualWidth * dpi.DpiScaleX, surface.ActualHeight * dpi.DpiScaleY); } }

        public ChipView() {
            Width = 248; Height = 62; ShowInTaskbar = false; Topmost = true; ShowActivated = false; Title = Ui.T("大肥译 · 划词");
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            SourceInitialized += (s, e) => Native.MakeNonActivating(this);
            grip = new Border { Width = 24, Height = 34, Cursor = Cursors.SizeAll, Background = Brushes.Transparent, ToolTip = Ui.T("按住这里移动 · Esc 收起"), Child = new TextBlock { Text = "⠿", FontSize = 18, Foreground = Ui.Brush("#9DAFC7"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false } };
            var t = Ui.Button("翻译", () => { if (Requested != null) Requested("translate"); }, true); t.ToolTip = Ui.T("翻译选中文字");
            var ex = Ui.Button("解释", () => { if (Requested != null) Requested("explain"); }, false); ex.ToolTip = Ui.T("解释选中文字");
            var po = Ui.Button("润色", () => { if (Requested != null) Requested("polish"); }, false); po.ToolTip = Ui.T("优化选中文字 · 保持原语言");
            var join = Ui.Button("加入", () => { if (JoinRequested != null) JoinRequested(); }, false); join.ToolTip = Ui.T("加入阅读对话；不会立即发送");
            foreach (var b in new[] { t, ex, po, join }) { b.Width = 44; b.Height = 32; b.Padding = Ui.Pad(0); b.FontSize = 12; b.VerticalAlignment = VerticalAlignment.Center; if (b != t) b.Margin = Ui.Pad(3, 0, 0, 0); }
            surface = new Border { Background = Ui.Brush("#17263E"), BorderBrush = Ui.Brush("#42607D"), BorderThickness = Ui.Pad(1), CornerRadius = new CornerRadius(13), Margin = Ui.Pad(10), Padding = Ui.Pad(4, 3, 5, 3), Child = Ui.H(grip, t, ex, po, join), Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.2 } };
            Content = surface;
            grip.MouseLeftButtonDown += (s, e) => { origin = Native.Cursor(); initial = Native.Bounds(this); pressed = true; grip.CaptureMouse(); e.Handled = true; };
            grip.MouseMove += (s, e) => { if (!pressed) return; var d = Native.Cursor() - origin; Native.MoveWithoutActivation(this, initial.X + d.X, initial.Y + d.Y); e.Handled = true; };
            grip.MouseLeftButtonUp += (s, e) => { pressed = false; grip.ReleaseMouseCapture(); Native.Clamp(this); e.Handled = true; };
            grip.LostMouseCapture += (s, e) => pressed = false;
            IsVisibleChanged += (s, e) => { if (!IsVisible && pressed) { pressed = false; grip.ReleaseMouseCapture(); } };
        }
    }

    public class SettingsView : Window {
        readonly Dictionary<string, ScrollViewer> sections = new Dictionary<string, ScrollViewer>();
        readonly Dictionary<string, Button> navigation = new Dictionary<string, Button>();
        RadioButton apiMode, webMode, buttonMode, autoMode, clipboardMode, companionMode;
        CheckBox thinking, copyEnabled, resident, reduced, edgeHide, hideCaption, termPreferences, muteHotkeyNotice;
        StackPanel apiPage; Border webInfo; TextBlock sectionTitle, sectionHint, connectionSummary, websiteStatus, feedback, shortcutGuide, hotkeyStatus;
        bool connectionBusy; Button testConnection, loadModels;
        ComboBox interfaceLanguage, targetLanguage, polishStyle, backgroundChoice, visionModel, model, petSize, readingFont, readingSpacing, selKeyBox, clipKeyBox, ocrKeyBox;
        Slider backgroundStrength, delay; ReadingBackdrop backgroundPreview; string customBackground;
        PasswordBox key; TextBox url, translation, explanation, polishPromptBox, copyApps;
        Settings original; readonly Action<Settings> save; readonly CancellationTokenSource network = new CancellationTokenSource();

        public event Action WebRequested;
        internal Action BrowserOpener = WebsiteBrowser.Open;
        internal Func<Task<WebsiteState>> WebChecker;
        internal string CurrentSection { get; private set; }
        public bool HasRequiredFields { get { return key != null && url != null && model != null && buttonMode != null && autoMode != null; } }

        internal void SelectSection(string name) {
            if (!sections.ContainsKey(name)) return; CurrentSection = name;
            foreach (var p in sections) p.Value.Visibility = p.Key == name ? Visibility.Visible : Visibility.Collapsed;
            foreach (var b in navigation) { b.Value.Background = Ui.Brush(b.Key == name ? "#294760" : "#17263E"); b.Value.Foreground = Ui.Brush(b.Key == name ? "#8CD3DF" : "#AEBFD3"); }
            sectionTitle.Text = Ui.T(name);
            sectionHint.Text = Ui.T(name == "使用指南" ? "从第一次划词，到顺手阅读。" : name == "连接与模型" ? "选择官网账号或 API，随时切换。" : name == "划词与快捷键" ? "决定什么时候出现、什么时候翻译。" : name == "阅读外观" ? "让内容清楚，让肥鱼柔和地陪你。" : name == "更新与关于" ? "更新程序，保留你的阅读积累。" : "大小、动作和贴边探头，都在这里。");
            UpdateConnection();
        }
        void OpenDemo() { var d = new WelcomeView(() => { SelectSection("连接与模型"); Activate(); }, () => { companionMode.IsChecked = true; SelectSection("划词与快捷键"); Activate(); }); d.Owner = this; d.Show(); }
        static ComboBox KeyCombo(string cur) { var c = new ComboBox { Width = 72 }; for (char ch = 'A'; ch <= 'Z'; ch++) c.Items.Add(ch.ToString()); c.SelectedItem = (cur ?? "D").ToUpperInvariant(); if (c.SelectedIndex < 0) c.SelectedIndex = 3; return c; }
        static RadioButton ModeRadio(string group, bool on, string t, string sub, Thickness m) { return new RadioButton { GroupName = group, IsChecked = on, Margin = m, Content = Ui.V(Ui.Lbl(t, 14, "#DEE8F4"), Ui.Lbl(sub, 11, "#9DAFC7")) }; }
        static TextBox PromptBox(string text, double h) { return new TextBox { Text = text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = h, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; }

        public SettingsView(Settings settings, Action<Settings> onSave) {
            original = settings.Copy(); save = onSave; Title = Ui.T("大肥译设置"); Width = 730; Height = 700; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var grid = Ui.Rows(false, true, false);
            var close = Ui.Button("×", Close, false); close.FontSize = 19; close.Background = Brushes.Transparent; close.VerticalAlignment = VerticalAlignment.Top;
            var heading = Ui.Cols(Ui.H(WhaleTheme.Portrait(42), Ui.V(Ui.Lbl("大肥译", 22, "#F4F1E8"), Ui.Lbl("读懂一点，陪你久一点", 11, "#9DAFC7", Ui.Pad(0, 3, 0, 0)))), close);
            heading.Background = Brushes.Transparent; heading.Margin = Ui.Pad(0, 0, 0, 16); Ui.Row(grid, heading, 0);

            // Reading page
            customBackground = original.BackgroundPath;
            backgroundChoice = Ui.Combo(original.BackgroundTheme == "angry" ? 1 : original.BackgroundTheme == "custom" ? 2 : original.BackgroundTheme == "none" ? 3 : 0, "正在思考 · 原来的肥鱼", "气鼓鼓 · 举手肥鱼", "自选图片", "纯色 · 专注阅读"); backgroundChoice.MinWidth = 200;
            backgroundStrength = new Slider { Minimum = 30, Maximum = 100, Value = original.BackgroundStrength, Width = 200, TickFrequency = 5, IsSnapToTickEnabled = true, Margin = Ui.Pad(14, 0, 0, 0) };
            var pTxt = Ui.Lbl("先看懂，\n再往下读。", 16, "#DEE8F4"); pTxt.VerticalAlignment = VerticalAlignment.Center; pTxt.FontWeight = FontWeights.SemiBold;
            var pGrid = new Grid(); pGrid.Children.Add(pTxt);
            backgroundPreview = new ReadingBackdrop(pGrid) { Height = 145, Margin = Ui.Pad(0, 9, 0, 8), Background = Ui.Brush("#17263E") };
            var chooseImg = Ui.Button("选择图片…", ChooseBackground, false); chooseImg.Margin = Ui.Pad(8, 0, 0, 0);
            backgroundChoice.SelectionChanged += (s, e) => UpdateBackgroundPreview(); backgroundStrength.ValueChanged += (s, e) => UpdateBackgroundPreview(); UpdateBackgroundPreview();
            readingFont = Ui.Combo(LocalStore.Clamp((original.ReadingFontSize - 12) / 2, 0, 4), "12 px", "14 px", "16 px", "18 px", "20 px"); readingFont.Width = 110; readingFont.Margin = Ui.Pad(0, 0, 12, 0);
            readingSpacing = Ui.Combo(original.ReadingLineSpacing < 1.55 ? 0 : original.ReadingLineSpacing > 1.8 ? 2 : 1, "紧凑行距", "舒适行距", "宽松行距"); readingSpacing.Width = 120;
            termPreferences = Ui.Check("翻译时参考我保存的常用译法", original.UseTermPreferences, Ui.Pad(0, 0, 0, 8));
            interfaceLanguage = Ui.Combo(original.InterfaceLanguage == "en" ? 1 : 0, "简体中文", "English");
            targetLanguage = Ui.Combo(original.TargetLanguage == "zh-CN" ? 1 : original.TargetLanguage == "en" ? 2 : original.TargetLanguage == "ja" ? 3 : 0, "中↔英 智能互译", "简体中文", "English", "日本語");
            polishStyle = Ui.Combo(original.PolishStyle == "academic" ? 1 : original.PolishStyle == "concise" ? 2 : original.PolishStyle == "polite" ? 3 : 0, "自然流畅", "学术专业", "简洁精炼", "礼貌得体");
            translation = PromptBox(original.TranslatePrompt, 82); explanation = PromptBox(original.ExplainPrompt, 92); polishPromptBox = PromptBox(original.PolishPrompt, 82);
            var readingPage = Ui.V(
                new Expander { Header = Ui.T("阅读背景 · 点击展开更换"), Content = Ui.V(Ui.H(backgroundChoice, chooseImg), backgroundPreview, Ui.H(Ui.Lbl("背景浓度", 11, "#9DAFC7"), backgroundStrength)), Margin = Ui.Pad(0, 0, 0, 15) },
                new Expander { Header = Ui.T("阅读排版与术语助手"), Content = Ui.V(Ui.Labelled("字号与行距", Ui.H(readingFont, readingSpacing), "结果窗口 Aa 也能直接调整；长文自动加强文字遮罩。"), termPreferences, Ui.Lbl("只附加本段匹配的术语与常用译法；收藏解释和个人笔记保持本地。", 11, "#AEBFD3")), Margin = Ui.Pad(0, 0, 0, 15) },
                new Expander { Header = Ui.T("语言与首次体验"), IsExpanded = true, Margin = Ui.Pad(0, 0, 0, 15), Content = Ui.V(Ui.Labelled("界面语言", interfaceLanguage, "保存后重启应用生效；回答语言独立设置。"), Ui.Labelled("翻译与回答语言", targetLanguage, "也可在浮窗顶部按钮一键切换中↔英、译为中文或英文。"), Ui.Labelled("优化与润色风格", polishStyle, "划词或浮窗点击「润色」时默认使用的风格，右键「润色」可随时切换。"), Ui.Button("体验划词示例", OpenDemo, false)) },
                new Expander { Header = Ui.T("定制翻译与解释风格"), Margin = Ui.Pad(0, 0, 0, 15), Content = Ui.V(Ui.Labelled("翻译提示词", translation, null), Ui.Labelled("解释提示词", explanation, null), Ui.Labelled("润色提示词", polishPromptBox, null)) }
            );

            // Trigger & Hotkeys page
            var modeGrid = new Grid(); modeGrid.ColumnDefinitions.Add(new ColumnDefinition()); modeGrid.ColumnDefinitions.Add(new ColumnDefinition());
            buttonMode = ModeRadio("trigger", original.Mode == "button", "点击小按钮", "选中后出现「译 / 解 / 润」，点击才请求", Ui.Pad(0, 4, 10, 9));
            autoMode = ModeRadio("trigger", original.Mode == "auto", "自动显示结果", "选中后稍作停顿，自动开始翻译", Ui.Pad(0, 4, 0, 9)); Grid.SetColumn(autoMode, 1);
            modeGrid.Children.Add(buttonMode); modeGrid.Children.Add(autoMode);
            clipboardMode = ModeRadio("trigger", original.Mode == "clipboard", "剪贴板自动翻译", "复制新文字后自动显示译文；忽略本工具复制的内容", Ui.Pad(0, 4, 0, 9));
            companionMode = new RadioButton { GroupName = "trigger", IsChecked = original.Mode == "companion", Content = Ui.T("仅陪伴 · 关闭划词与剪贴板自动翻译"), Margin = Ui.Pad(0, 4, 0, 9) };
            copyEnabled = Ui.Check("对指定软件启用复制取词", original.CopyFallbackEnabled, Ui.Pad(0, 4, 0, 10));
            copyApps = new TextBox { Text = original.CopyApplications, Tag = "Obsidian, Acrobat, msedge", ToolTip = Ui.T("填写进程名称，逗号分隔，可带 .exe") };
            delay = new Slider { Minimum = 200, Maximum = 1500, Value = original.AutoDelay, TickFrequency = 50, IsSnapToTickEnabled = true, Width = 230, HorizontalAlignment = HorizontalAlignment.Left };
            var ms = Ui.Text(original.AutoDelay + " ms", 11, "#9DAFC7"); ms.Margin = Ui.Pad(13, 0, 0, 0); delay.ValueChanged += (s, e) => ms.Text = ((int)delay.Value) + " ms";
            selKeyBox = KeyCombo(original.SelectionKey); clipKeyBox = KeyCombo(original.ClipboardKey); ocrKeyBox = KeyCombo(original.OcrKey);
            var keysRow = new WrapPanel { Margin = Ui.Pad(0, 0, 0, 8) };
            Action<string, ComboBox> addKey = (lbl, box) => { var t = Ui.Text(lbl + " Ctrl+Alt+", 11, "#AEBFD3"); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = Ui.Pad(0, 0, 5, 0); var sp = Ui.H(t, box); sp.Margin = Ui.Pad(0, 0, 14, 6); keysRow.Children.Add(sp); };
            addKey("取词", selKeyBox); addKey("剪贴板", clipKeyBox); addKey("识字", ocrKeyBox);
            muteHotkeyNotice = Ui.Check("快捷键注册失败时也不弹系统通知", original.MuteHotkeyNotice, Ui.Pad(0, 2, 0, 6));
            hotkeyStatus = Ui.Text("", 11, "#8CD3DF"); hotkeyStatus.Visibility = Visibility.Collapsed; hotkeyStatus.Margin = Ui.Pad(0, 0, 0, 6);
            shortcutGuide = Ui.Text("", 11, "#AEBFD3");
            Action updGuide = () => shortcutGuide.Text = string.Format("Ctrl + Alt + {0}  读取选区；不支持时尝试复制\nCtrl + Alt + {1}  翻译你已复制的文字\nCtrl + Alt + {2}  屏幕识字 / 截图翻译\nCtrl + 1 / 2 / 3  切换 翻译 / 解释 / 润色    ·    Esc  收起浮窗", selKeyBox.SelectedItem, clipKeyBox.SelectedItem, ocrKeyBox.SelectedItem);
            selKeyBox.SelectionChanged += (s, e) => updGuide(); clipKeyBox.SelectionChanged += (s, e) => updGuide(); ocrKeyBox.SelectionChanged += (s, e) => updGuide(); updGuide();
            var triggerPage = Ui.V(
                Ui.Labelled("触发方式", Ui.V(modeGrid, clipboardMode, companionMode), "点击才翻译，或选择自动模式；官网和 API 都在肥鱼浮窗显示回答。"),
                new Expander { Header = Ui.T("取词兼容与屏幕识字"), Margin = Ui.Pad(0, 0, 0, 15), Content = Ui.V(copyEnabled, Ui.Labelled("软件进程名称", copyApps, "直接读不到选区时尝试 Ctrl+C，会更新剪贴板。只对这里列出的软件启用。"), Ui.Text(Ui.T("屏幕识字：可拖选图片中的文字，Shift+拖动框选。识别原文可修改；仅把选中文字交给所选模型。\n本机 OCR 语言：") + OcrService.LanguageSummary(), 11, "#9DAFC7")) },
                Ui.Labelled("自动模式等待时间", Ui.H(delay, ms), null),
                Ui.Labelled("自定义快捷键", Ui.V(keysRow, hotkeyStatus, muteHotkeyNotice), "保存后立即生效；若取词快捷键被其他软件占用，会静默顺延到可用按键，不再弹系统提示。"),
                Ui.Card(shortcutGuide, radius: 10)
            );

            // Pet page
            resident = Ui.Check("桌面常驻大肥鱼娘", original.ResidentOrb, Ui.Pad(0, 4, 0, 2));
            petSize = Ui.Combo(original.PetSize < 160 ? 0 : original.PetSize > 192 ? 2 : 1, "小巧", "标准", "大一点"); petSize.Width = 140; petSize.HorizontalAlignment = HorizontalAlignment.Left;
            reduced = Ui.Check("减少动态", original.ReducedMotion, Ui.Pad(16, 0, 0, 0)); reduced.VerticalAlignment = VerticalAlignment.Center;
            edgeHide = Ui.Check("贴边探头：拖到左右屏幕边缘后自动收起，鼠标靠近出来", original.EdgeHide, Ui.Pad(0, 0, 0, 7));
            hideCaption = Ui.Check("空闲时隐藏状态文字，鼠标靠近或工作时再显示", original.HideIdleCaption, Ui.Pad(0, 0, 0, 14));
            var petPage = Ui.V(
                Ui.Labelled("桌面伴侣", resident, "单击任何部位或右键打开模式与功能；按住拖动放置。互动动作也可从菜单中选择。"),
                Ui.Labelled("大小与动态", Ui.H(petSize, reduced), "减少动态会保留状态表情，并停止连续动画和空闲小动作。"),
                edgeHide, hideCaption
            );

            // Service page
            connectionSummary = Ui.Text("", 12, "#AEBFD3");
            var sumCard = Ui.Card(connectionSummary, "#20364D", pad: 14); sumCard.Margin = Ui.Pad(0, 0, 0, 14);
            apiMode = new RadioButton { GroupName = "service", Content = Ui.T("API · 使用你的 API Key"), IsChecked = original.Service != "web", Margin = Ui.Pad(0, 9, 0, 12) };
            webMode = new RadioButton { GroupName = "service", Content = Ui.T("官网账号 · 回答仍显示在肥鱼浮窗"), IsChecked = original.Service == "web", Margin = Ui.Pad(0, 0, 0, 16) };
            key = new PasswordBox { Password = original.ApiKey, Padding = Ui.Pad(11, 9), FontSize = 13, Background = Ui.Brush("#101E32"), BorderBrush = Ui.Brush("#344A63"), BorderThickness = Ui.Pad(1) };
            url = new TextBox { Text = original.BaseUrl };
            model = Ui.Combo(-1, "deepseek-flash", "deepseek-v4-pro", "deepseek-chat"); model.IsEditable = true; model.Text = original.Model; model.Padding = Ui.Pad(9, 7); model.MinHeight = 36;
            loadModels = Ui.Button("读取模型", async () => await LoadModels(), false); loadModels.Margin = Ui.Pad(9, 0, 0, 0);
            thinking = Ui.Check("深度思考 · 适合复杂问题，等待可能更久", original.Thinking, Ui.Pad(0, 0, 0, 14));
            model.SelectionChanged += (s, e) => thinking.IsEnabled = ServiceProfile.SupportsThinking(model.Text); thinking.IsEnabled = ServiceProfile.SupportsThinking(model.Text);
            visionModel = Ui.Combo(-1, "deepseek-flash"); visionModel.IsEditable = true; visionModel.Text = original.VisionModel; visionModel.MinHeight = 36;
            apiPage = Ui.V(
                Ui.Labelled("API Key", key, "凭证由 Windows 加密，只保存到这台电脑的当前用户账户。"),
                Ui.Labelled("接口地址", url, "官方：https://api.deepseek.com，也支持兼容服务的 /v1 地址。"),
                Ui.Labelled("模型", Ui.Cols(model, loadModels), "Flash 适合日常阅读；Pro 可用于复杂解释。也可填写兼容服务模型。"),
                thinking,
                Ui.Labelled("图片理解模型", visionModel, "框图与公式使用此模型。DeepSeek 官方 Flash 支持图片；Pro 不支持。图片请求使用当前 API Key 并按个人账号计费。")
            );
            var webThinking = Ui.Check("深度思考 · 适合复杂解释", original.Thinking, Ui.Pad(0, 0, 0, 14));
            webThinking.Checked += (s, e) => thinking.IsChecked = true; webThinking.Unchecked += (s, e) => thinking.IsChecked = false;
            thinking.Checked += (s, e) => webThinking.IsChecked = true; thinking.Unchecked += (s, e) => webThinking.IsChecked = false;
            websiteStatus = Ui.Lbl("尚未检查 · 使用应用内的官网窗口登录，外部浏览器登录不会同步到这里。", 11, "#AEBFD3", Ui.Pad(0, 0, 0, 12));
            var login = Ui.Button("使用官网账号 / 登录", () => { var c = original.Copy(); c.Service = "web"; c.Thinking = thinking.IsChecked == true; try { save(c); original = c; if (WebRequested != null) WebRequested(); } catch (Exception e) { feedback.Text = e.Message; } }, true); login.HorizontalAlignment = HorizontalAlignment.Left;
            var browserBtn = Ui.Button("在 Chrome / 浏览器打开官网", () => { try { BrowserOpener(); feedback.Text = Ui.T("已请求打开浏览器；浮窗翻译仍需在应用内登录。"); } catch { feedback.Text = Ui.T("浏览器未能打开，可手动访问 https://chat.deepseek.com/"); } }, false); browserBtn.HorizontalAlignment = HorizontalAlignment.Left; browserBtn.Margin = Ui.Pad(0, 8);
            var outside = new Border { BorderBrush = Ui.Brush("#344A63"), BorderThickness = Ui.Pad(0, 1, 0, 0), Padding = Ui.Pad(0, 12, 0, 0), Child = Ui.V(Ui.Lbl("浏览器辅助 · 独立使用", 12, "#DEE8F4"), browserBtn, Ui.Lbl("优先打开 Chrome，未安装时使用默认浏览器。这里的登录不会同步到大肥译，适合检查官网是否能正常打开或在浏览器中直接聊天。", 11, "#AEBFD3")) };
            webInfo = Ui.Card(Ui.V(Ui.Lbl("浮窗翻译 · 应用内登录", 16, "#8CD3DF"), Ui.Lbl("在应用内官网登录并返回浮窗，即可划词翻译。账号过期或需要验证时，再打开登录窗口。", 12, "#AEBFD3", Ui.Pad(0, 10, 0, 15)), webThinking, websiteStatus, login, Ui.Lbl("浮窗翻译：在上面的应用内窗口登录 → 检查连接 → 完成登录并返回。关闭账号窗口后登录会保留。", 11, "#AEBFD3", Ui.Pad(0, 10, 0, 12)), outside), pad: 16);
            var servicePage = Ui.V(sumCard, apiMode, webMode, apiPage, webInfo);
            apiMode.Checked += (s, e) => UpdateConnection(); webMode.Checked += (s, e) => UpdateConnection();

            // Nav & Layout
            var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(144) }); body.ColumnDefinitions.Add(new ColumnDefinition());
            var nav = new StackPanel { Margin = Ui.Pad(0, 0, 16, 0) }; body.Children.Add(nav);
            var pageFrame = Ui.Rows(false, true); pageFrame.Margin = Ui.Pad(4, 0, 0, 0); Grid.SetColumn(pageFrame, 1); body.Children.Add(pageFrame);
            sectionTitle = Ui.Text("", 18, "#F4F1E8"); sectionTitle.FontWeight = FontWeights.SemiBold;
            sectionHint = Ui.Text("", 11, "#AEBFD3"); sectionHint.Margin = Ui.Pad(0, 6, 0, 0);
            var ph = Ui.V(sectionTitle, sectionHint); ph.Margin = Ui.Pad(0, 0, 0, 20); Ui.Row(pageFrame, ph, 0);
            var updates = new UpdatePanel(() => save(Draft()));
            AddSection(pageFrame, "阅读外观", readingPage); AddSection(pageFrame, "划词与快捷键", triggerPage);
            AddSection(pageFrame, "桌面肥鱼", petPage); AddSection(pageFrame, "连接与模型", servicePage);
            AddSection(pageFrame, "更新与关于", updates); AddSection(pageFrame, "使用指南", new GettingStartedPanel(OpenDemo, SelectSection));
            foreach (string title in new[] { "连接与模型", "划词与快捷键", "阅读外观", "桌面肥鱼", "使用指南", "更新与关于" }) {
                string sec = title; var btn = Ui.Button(title, () => SelectSection(sec), false);
                btn.HorizontalContentAlignment = HorizontalAlignment.Left; btn.Padding = Ui.Pad(12); btn.Margin = Ui.Pad(0, 0, 0, 6);
                navigation[title] = btn; nav.Children.Add(btn);
            }
            nav.Children.Add(Ui.Lbl("你的设置保存在本机", 10, "#9DAFC7", Ui.Pad(8, 18, 0, 0)));
            Ui.Row(grid, body, 1);

            feedback = Ui.Text(original.LastWarning, 11, "#9DAFC7"); feedback.Margin = Ui.Pad(0, 0, 0, 10);
            testConnection = Ui.Button("测试 API 连接", async () => await TestConnection(), false); testConnection.HorizontalAlignment = HorizontalAlignment.Left;
            var footer = Ui.V(feedback, Ui.Cols(testConnection, Ui.Button("保存并开始使用", Save, true))); footer.Margin = Ui.Pad(0, 15, 0, 0);
            Ui.Row(grid, footer, 2); Ui.Frame(this, grid, 23);
            SelectSection("连接与模型");
            Loaded += (s, e) => { double a = SystemParameters.WorkArea.Height - 35; if (Height > a) Height = a; };
            Closed += (s, e) => { updates.Cancel(); network.Cancel(); network.Dispose(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }
        void AddSection(Grid frame, string title, StackPanel content) { var sv = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = Ui.Pad(0, 0, 9, 0), Visibility = Visibility.Collapsed }; sections[title] = sv; Ui.Row(frame, sv, 1); }
        internal void ShowHotkeyStatus(string text) { if (hotkeyStatus != null) { hotkeyStatus.Text = text ?? ""; hotkeyStatus.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible; } }
        internal void ShowWebsiteState(WebsiteState v) { if (websiteStatus != null) { websiteStatus.Text = Ui.T(v.Message); websiteStatus.Foreground = Ui.Brush(v.Ready ? "#8CD3DF" : "#AEBFD3"); } }
        void UpdateConnection() {
            bool web = webMode != null && webMode.IsChecked == true;
            if (apiPage != null) apiPage.Visibility = web ? Visibility.Collapsed : Visibility.Visible;
            if (webInfo != null) webInfo.Visibility = web ? Visibility.Visible : Visibility.Collapsed;
            if (testConnection != null) { testConnection.Visibility = CurrentSection == "连接与模型" ? Visibility.Visible : Visibility.Collapsed; testConnection.Content = Ui.T(web ? "检查官网连接" : "测试 API 连接"); }
            if (connectionSummary == null) return;
            bool en = ProductLanguage.Interface == "en";
            string m = original.Mode == "companion" ? (en ? "陪伴模式" : "仅陪伴") : original.Mode == "auto" ? (en ? "自动模式" : "自动翻译") : original.Mode == "clipboard" ? (en ? "剪贴板模式" : "剪贴板翻译") : (en ? "点击模式" : "点击小按钮");
            connectionSummary.Text = en ? (web ? "Connection: DeepSeek website · no API key" : "Connection: DeepSeek API · your key") + "\nMode: " + Ui.T(m) + (web ? "" : " · API usage is billed to your account.")
                : (web ? "连接：DeepSeek 官网账号 · 无需 API Key" : "连接：DeepSeek API · 使用自己的 Key") + "\n当前模式：" + m + (web ? "" : " · API 费用按个人账号计费。");
        }
        Settings Draft() {
            var s = original.Copy(); s.Service = webMode.IsChecked == true ? "web" : "api"; s.Thinking = thinking.IsChecked == true;
            s.ApiKey = key.Password.Trim(); s.BaseUrl = url.Text.Trim(); s.Model = model.Text.Trim();
            s.Mode = companionMode.IsChecked == true ? "companion" : clipboardMode.IsChecked == true ? "clipboard" : autoMode.IsChecked == true ? "auto" : "button";
            s.AutoDelay = (int)delay.Value; s.InterfaceLanguage = interfaceLanguage.SelectedIndex == 1 ? "en" : "zh-CN";
            s.TargetLanguage = targetLanguage.SelectedIndex == 1 ? "zh-CN" : targetLanguage.SelectedIndex == 2 ? "en" : targetLanguage.SelectedIndex == 3 ? "ja" : "auto";
            s.PolishStyle = polishStyle.SelectedIndex == 1 ? "academic" : polishStyle.SelectedIndex == 2 ? "concise" : polishStyle.SelectedIndex == 3 ? "polite" : "natural";
            s.VisionModel = visionModel.Text.Trim(); if (s.VisionModel.Length == 0) s.VisionModel = "deepseek-flash";
            SetBackgroundDraft(s); if (s.BackgroundTheme == "custom" && string.IsNullOrEmpty(s.BackgroundPath)) throw new ArgumentException("请先选择一张背景图片。");
            s.CopyFallbackEnabled = copyEnabled.IsChecked == true; s.CopyApplications = copyApps.Text.Trim();
            s.ResidentOrb = resident.IsChecked == true || s.Mode == "companion";
            s.PetSize = petSize.SelectedIndex == 0 ? 144 : petSize.SelectedIndex == 2 ? 208 : 176;
            s.ReducedMotion = reduced.IsChecked == true; s.EdgeHide = edgeHide.IsChecked == true; s.HideIdleCaption = hideCaption.IsChecked == true;
            int oFont = LocalStore.Clamp((original.ReadingFontSize - 12) / 2, 0, 4), oSp = original.ReadingLineSpacing < 1.55 ? 0 : original.ReadingLineSpacing > 1.8 ? 2 : 1;
            s.ReadingFontSize = readingFont.SelectedIndex == oFont ? original.ReadingFontSize : 12 + readingFont.SelectedIndex * 2;
            s.ReadingLineSpacing = readingSpacing.SelectedIndex == oSp ? original.ReadingLineSpacing : readingSpacing.SelectedIndex == 0 ? 1.45 : readingSpacing.SelectedIndex == 2 ? 1.9 : 23.0 / 14.0;
            s.UseTermPreferences = termPreferences.IsChecked == true;
            s.TranslatePrompt = translation.Text.Trim(); s.ExplainPrompt = explanation.Text.Trim(); s.PolishPrompt = polishPromptBox.Text.Trim();
            s.SelectionKey = Convert.ToString(selKeyBox.SelectedItem); s.ClipboardKey = Convert.ToString(clipKeyBox.SelectedItem); s.OcrKey = Convert.ToString(ocrKeyBox.SelectedItem);
            s.MuteHotkeyNotice = muteHotkeyNotice.IsChecked == true;
            if (s.SelectionKey == s.ClipboardKey || s.SelectionKey == s.OcrKey || s.ClipboardKey == s.OcrKey) throw new ArgumentException("三个全局快捷键不能设置成同一个字母。");
            ApiClient.Endpoint(s.BaseUrl);
            if (s.Model.Length == 0) throw new ArgumentException("请填写模型名称。");
            if (s.TranslatePrompt.Length == 0 || s.ExplainPrompt.Length == 0 || s.PolishPrompt.Length == 0) throw new ArgumentException("翻译、解释和润色提示词不能为空。");
            return s;
        }
        void SetBackgroundDraft(Settings s) { s.BackgroundTheme = backgroundChoice.SelectedIndex == 1 ? "angry" : backgroundChoice.SelectedIndex == 2 ? "custom" : backgroundChoice.SelectedIndex == 3 ? "none" : "thinking"; s.BackgroundPath = customBackground; s.BackgroundStrength = (int)backgroundStrength.Value; }
        void UpdateBackgroundPreview() { var s = original.Copy(); SetBackgroundDraft(s); backgroundPreview.Apply(s); }
        void ChooseBackground() { var d = new Microsoft.Win32.OpenFileDialog { Title = Ui.T("选择阅读背景"), Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp", CheckFileExists = true }; if (d.ShowDialog(this) != true) return; try { customBackground = ReadingBackdrop.Import(d.FileName); backgroundChoice.SelectedIndex = 2; UpdateBackgroundPreview(); } catch (Exception e) { feedback.Text = "图片未能导入：" + e.Message; } }
        void Save() { try { save(Draft()); Close(); } catch (Exception e) { feedback.Text = e.Message; feedback.Foreground = Ui.Brush("#FFB5AE"); } }
        async Task RunConnectionOp(Func<Task> op) {
            if (connectionBusy) return; connectionBusy = true; loadModels.IsEnabled = testConnection.IsEnabled = false;
            try { await op(); } catch (OperationCanceledException) { } catch (Exception e) { feedback.Text = "操作失败：" + e.Message; } finally { connectionBusy = false; loadModels.IsEnabled = testConnection.IsEnabled = true; }
        }
        Task LoadModels() {
            return RunConnectionOp(async () => {
                var s = Draft(); if (s.ApiKey.Length == 0) throw new ArgumentException("先填写 API Key，再读取模型。"); feedback.Text = "正在读取可用模型…";
                var list = await new ApiClient().ModelsAsync(s, network.Token); string sel = model.Text; model.Items.Clear(); foreach (var item in list) model.Items.Add(item); model.Text = sel;
                feedback.Text = "读取到 " + list.Length + " 个模型；选择后保存。";
            });
        }
        Task TestConnection() {
            return RunConnectionOp(async () => {
                if (webMode.IsChecked == true) { feedback.Text = "正在检查官网页面，不发送问题…"; var st = WebChecker == null ? new WebsiteState("unknown", "请打开官网登录，然后检查连接。") : await WebChecker(); ShowWebsiteState(st); feedback.Text = st.Message; return; }
                var s = Draft(); if (s.ApiKey.Length == 0) throw new ArgumentException("先填写 API Key。"); feedback.Text = "正在检查 API 认证和模型列表…";
                var list = await new ApiClient().ModelsAsync(s, network.Token);
                feedback.Text = Array.IndexOf(list, s.Model) >= 0 ? "连接成功，所选模型可用。保存后即可翻译。" : "连接成功，但模型列表未包含当前名称，请核对后保存。";
            });
        }
    }
}
