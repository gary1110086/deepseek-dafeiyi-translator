using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LightTranslate {
    public static class Program {
        [STAThread] public static int Main(string[] args) {
            bool normalStart = args.Length == 0 || (args.Length == 2 && args[0] == "--startup-receipt");
#if INCLUDE_TESTS
            normalStart = normalStart || TestDispatch.IsLiveCheck(args);
            int testCode; if (TestDispatch.TryRunBeforeApp(args, out testCode)) return testCode;
#endif
            if (args.Length == 2 && args[0] == "--startup-receipt") StartupReceipt.Path = args[1];
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            if (normalStart) ProductLanguage.Interface = Settings.Load(Settings.DefaultPath).InterfaceLanguage;
            AppController.RequireIsolatedProfile = !normalStart;
            Ui.Initialize(app);
#if INCLUDE_TESTS
            if (TestDispatch.TryRunWithApp(args, app, out testCode)) return testCode;
#endif
            bool created;
            using (var singleton = new Mutex(true, "Local\\LightTranslate.Desktop.v1", out created)) {
                if (!created) { MessageBox.Show("大肥译已经在运行。请在任务栏右下角托盘中右键肥鱼图标打开设置。", "大肥译"); return 0; }
                AppController controller = null;
                app.DispatcherUnhandledException += (s, e) => { e.Handled = true; MessageBox.Show("操作未完成，请重试。\n" + e.Exception.Message, "大肥译", MessageBoxButton.OK, MessageBoxImage.Information); };
                try {
                    var diag = new WebsiteSessionDiagnostics(DeepSeekWebView.ProfilePath); diag.Record("app-start", null, null, "");
                    app.SessionEnding += (s, e) => { diag.Record(e.ReasonSessionEnding == ReasonSessionEnding.Logoff ? "system-logoff" : "system-shutdown", null, null, ""); if (controller != null) controller.Dispose(); };
                    controller = new AppController(Settings.Load(Settings.DefaultPath), false, SessionCache.DefaultPath);
                    StartupReceipt.Write(null);
                    if (!string.IsNullOrEmpty(StartupReceipt.Path)) controller.WebPresenter("");
                    app.Exit += (s, e) => { diag.Record("app-exit", null, null, ""); if (controller != null) controller.Dispose(); };
                    app.Run(); return 0;
                } catch (Exception e) { MessageBox.Show("大肥译启动失败：" + e.Message, "大肥译"); if (controller != null) controller.Dispose(); return 1; }
            }
        }
    }

    public partial class AppController : IDisposable {
        public ChipView Chip = new ChipView(); public PopupView Popup = new PopupView(); public ResidentOrb Orb = new ResidentOrb();
        public bool ShortcutsReady;
        internal static bool RequireIsolatedProfile;
        internal string SettingsSavePath;
        internal Func<IntPtr> Foreground = Native.GetForegroundWindow;
        internal Func<bool> PopupPointerDown = () => Native.Down(1);
        internal Func<IntPtr, System.Windows.Point, Task<SelectionResult>> Reader = SelectionService.ReadAsync;
        internal Func<IntPtr, Task<string>> Copier = Native.TryCopySelection;
        internal Func<IntPtr, string> WindowProcessName = Native.ProcessName;
        internal Func<uint> InputActivity = Native.InputActivityStamp;
        internal Func<ScreenFrame> CaptureScreen = ScreenFrame.Capture;
        internal Func<byte[], CancellationToken, Task<OcrDocument>> Recognizer = OcrService.RecognizeAsync;
        internal OcrOverlay OcrWindow;
        internal Action<string> WebPresenter;
        internal Func<Settings, string, string, List<Dictionary<string, string>>, Action<string>, CancellationToken, Task> WebStreamer;
        internal IList<CachedResult> RecentResults { get { return cache.Recent; } }
        internal Task ProbeForTest(IntPtr hwnd, System.Windows.Point point) { return Probe(hwnd, point, ++selectionVersion); }

        static readonly ApiClient SharedApi = new ApiClient();
        Settings settings; bool testing, disposed, ocrStarting, popupOutsidePress, mouseDown, shiftDown;
        SettingsView settingsWindow; DeepSeekWebView webWindow;
        string retryMode = "translate", retryQuestion = null, retrySource = "", selectionText = "";
        string selected { get { return selectionText; } set { selectionText = value; selectedImage = null; } }
        ImageRequest selectedImage;
        readonly SelectionPolicy policy = new SelectionPolicy(); readonly RequestGeneration generation = new RequestGeneration();
        readonly GestureOrigins gestureOrigins = new GestureOrigins(); readonly ClipboardWatchPolicy clipboardWatch = new ClipboardWatchPolicy();
        readonly ChipLifetime chipLifetime = new ChipLifetime(); readonly PopupFocusLifetime popupLifetime = new PopupFocusLifetime();
        readonly List<Dictionary<string, string>> history = new List<Dictionary<string, string>>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly SessionCache cache; readonly TermStore terms;
        TermBook termBook; TermEditor termEditor; TermPeek termPeek; InputActionObserver inputActions;
        CancellationTokenSource request, ocrRequest; CachedResult activeConversation;
        System.Windows.Point anchor = new System.Windows.Point(400, 250), downPoint, lastUpPoint, pendingPoint;
        IntPtr chipOwner, pendingWindow, hotkeyHandle;
        long chipActionAt, popupActionAt, lastUpTime = -1000, pendingAt, chipAt;
        int selectionVersion, pendingVersion, ocrStartupVersion;
        Forms.NotifyIcon tray; Icon trayIcon; DispatcherTimer poll; HwndSource hotkeySource; HotkeyRegistration hotkeys;
        Forms.ToolStripMenuItem buttonItem, autoItem, clipboardItem, companionItem, pauseItem, residentItem, trayMode, trayService, trayDirection, trayClipboardItem, trayOcrItem;
        readonly Dictionary<string, Forms.ToolStripMenuItem> directionItems = new Dictionary<string, Forms.ToolStripMenuItem>();
        string IdleCaption { get { return settings.Mode == "companion" ? "陪伴模式 · 划词已关闭" : settings.Enabled ? "阅读就绪" : "自动识别已暂停"; } }
        static Dictionary<string, string> Msg(string role, string content) { return new Dictionary<string, string> { {"role", role}, {"content", content} }; }
        static void Ignore(Task task) { }

        public AppController(Settings s, bool isTesting, string historyPath = null, string termsPath = null, string settingsPath = null, string readingPath = null) {
            if (!isTesting && RequireIsolatedProfile && settingsPath == null) throw new InvalidOperationException("Verification requires an isolated settings path before startup.");
            SettingsSavePath = settingsPath ?? (isTesting ? Path.Combine(Path.GetTempPath(), "DaFeiYi-verification", Guid.NewGuid().ToString("N"), "settings.json") : Settings.DefaultPath);
            settings = s; testing = isTesting; clipboardWatch.Reset(Native.GetClipboardSequenceNumber());
            WebPresenter = OpenWeb; WebStreamer = StreamWeb;
            cache = new SessionCache(historyPath);
            terms = new TermStore(termsPath ?? (isTesting || historyPath == null ? null : TermStore.DefaultPath));
            InitializeReading(readingPath ?? (isTesting || RequireIsolatedProfile ? null : ReadingStore.DefaultPath));
            Popup.SetAppearance(settings); Popup.SetService(settings); Popup.ServiceRequested += ChangeService;
            Popup.TargetLanguageRequested += ChangeTargetLanguage; Popup.PolishStyleRequested += ChangePolishStyle;
            RefreshTermLinks(); terms.Changed += RefreshTermLinks; Popup.TermClicked += ShowTerm;
            Popup.ReadingChanged += (font, sp) => { settings.ReadingFontSize = font; settings.ReadingLineSpacing = sp; if (termBook != null) termBook.SetReadingStyle(settings); SaveQuietly(); };
            Popup.SpeechPreferencesChanged += (v, r) => { settings.SpeechVoice = v; settings.SpeechRate = r; SaveQuietly(); };
            Popup.IsVisibleChanged += (o, e) => { if (Popup.IsVisible) { popupOutsidePress = false; popupLifetime.Start(Foreground()); popupActionAt = inputActions == null ? 0 : inputActions.Sequence; } };
            Popup.Activated += (o, e) => UpdatePopupVisibility();
            Popup.Deactivated += (o, e) => { if (!disposed && !Application.Current.Dispatcher.HasShutdownStarted) Application.Current.Dispatcher.BeginInvoke(new Action(UpdatePopupVisibility)); };
            Chip.Requested += m => Ignore(RequestAsync(m, null)); Chip.JoinRequested += JoinReadingCurrent;
            Popup.ModeRequested += m => Ignore(RequestAsync(m, null));
            Popup.FollowRequested += t => Ignore(readingFocused ? ReadingAskAsync(t) : RequestAsync("followup", t));
            Popup.DismissRequested += Dismiss; Popup.SettingsRequested += OpenSettings; Popup.ScreenRequested += () => Ignore(StartOcr());
            Popup.RetryRequested += () => Ignore(readingRetry ? ReadingAskAsync(readingQuestion) : RequestAsync(retrySource == selected ? retryMode : Popup.CurrentMode, retrySource == selected ? retryQuestion : null, true));
            Popup.WebsiteRecoveryRequested += () => WebPresenter("");
            Popup.TriggerModeRequested += () => ChangeMode(settings.Mode == "button" ? "auto" : settings.Mode == "auto" ? "clipboard" : settings.Mode == "clipboard" ? "companion" : "button", false);
            Popup.RecentRequested += RestoreRecent; Popup.SetRecent(cache.Recent); Popup.SetTriggerMode(settings.Mode);
            Popup.ClearHistoryRequested += () => { cache.Clear(); activeConversation = null; Popup.SetRecent(cache.Recent); Popup.SetBusy(request != null, cache.LastError.Length > 0 ? cache.LastError : "历史记录已清空"); };
            Popup.FavoriteRequested += CollectTerm; Popup.TermsRequested += OpenTerms;
            Orb.ScreenRequested += () => Ignore(StartOcr()); Orb.ClipboardRequested += () => Ignore(ClipboardRequest());
            Orb.ResultRequested += OpenResult; Orb.ReadingRequested += OpenReading;
            Orb.HistoryRequested += () => { OpenResult(); Popup.ShowRecent(); }; Orb.TermsRequested += OpenTerms;
            Orb.SettingsRequested += OpenSettings; Orb.DisableRequested += () => SetResident(false);
            Orb.ModeRequested += m => ChangeMode(m); Orb.PositionChanged += RememberOrbPosition;
            Orb.PreferencesChanged += () => { settings.PetSize = Orb.PetSize; settings.ReducedMotion = Orb.ReducedMotion; settings.EdgeHide = Orb.EdgeHide; settings.HideIdleCaption = Orb.HideIdleCaption; SaveQuietly(); };
            Orb.InteractionStarted += () => { selectionVersion++; pendingAt = 0; policy.Clear(); Chip.Hide(); if (request == null) Orb.SetStatus("idle", IdleCaption, 0); };
            if (testing) return;
            inputActions = new InputActionObserver(Application.Current.Dispatcher);
            inputActions.Acted += (seq, kind, pt) => { if (seq > chipActionAt) HandleChipAction(kind, pt); if (seq > popupActionAt) HandlePopupAction(kind, pt); };
            InstallTray(); UpdateResident();
            hotkeySource = new HwndSource(new HwndSourceParameters("LightTranslate.Shortcuts") { Width = 0, Height = 0, WindowStyle = 0 });
            hotkeyHandle = hotkeySource.Handle; hotkeySource.AddHook(HotkeyHook);
            RegisterHotkeys(true);
            poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) }; poll.Tick += Poll; poll.Start();
            if (!settings.OnboardingSeen) { settings.OnboardingSeen = true; SaveQuietly(); new WelcomeView(OpenSettings, () => ChangeMode("companion")).Show(); }
            else if (settings.Mode != "companion" && ((settings.Service == "api" && settings.ApiKey.Length == 0) || settings.LastWarning.Length > 0)) { OpenSettings(); Orb.SetStatus("waiting", "先在设置中选择连接方式", 0); }
        }

        void RegisterHotkeys(bool showNotice) {
            if (hotkeySource == null) return;
            if (hotkeys != null) foreach (int id in hotkeys.RegisteredIds) Native.UnregisterHotKey(hotkeyHandle, id);
            hotkeys = HotkeyRegistration.RegisterCustom((id, key) => Native.RegisterHotKey(hotkeyHandle, id, 0x4000 | 0x0002 | 0x0001, key), settings.SelectionKey, settings.ClipboardKey, settings.OcrKey);
            ShortcutsReady = hotkeys.Ready;
            if (trayClipboardItem != null) trayClipboardItem.ShortcutKeyDisplayString = hotkeys.ClipboardLabel;
            if (trayOcrItem != null) trayOcrItem.ShortcutKeyDisplayString = hotkeys.OcrLabel;
            if (showNotice && !hotkeys.Ready && !settings.MuteHotkeyNotice && hotkeys.Notice.Length > 0 && tray != null) tray.ShowBalloonTip(6000, "大肥译快捷键冲突", hotkeys.Notice, Forms.ToolTipIcon.Info);
        }

        static Forms.ToolStripMenuItem TrayItem(string text, Action click, string shortcut = null) {
            var m = new Forms.ToolStripMenuItem(text, null, (s, e) => click()); if (shortcut != null) m.ShortcutKeyDisplayString = shortcut; return m;
        }
        void InstallTray() {
            trayIcon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "大肥译 · 点击划词按钮", Visible = true };
            var menu = new Forms.ContextMenuStrip();
            buttonItem = TrayItem("选中 → 小按钮", () => ChangeMode("button"));
            autoItem = TrayItem("选中 → 自动翻译", () => ChangeMode("auto"));
            clipboardItem = TrayItem("剪贴板 → 自动翻译", () => ChangeMode("clipboard"));
            companionItem = TrayItem("仅陪伴 · 关闭划词", () => ChangeMode("companion"));
            trayMode = new Forms.ToolStripMenuItem("识别模式"); trayMode.DropDownItems.AddRange(new Forms.ToolStripItem[] { buttonItem, autoItem, clipboardItem, companionItem }); menu.Items.Add(trayMode);
            trayDirection = new Forms.ToolStripMenuItem("翻译方向"); directionItems.Clear();
            foreach (string code in new[] { "auto", "zh-CN", "en", "ja" }) { string c = code; var item = TrayItem(ProductLanguage.TargetName(c), () => ChangeTargetLanguage(c)); directionItems[c] = item; trayDirection.DropDownItems.Add(item); }
            menu.Items.Add(trayDirection);
            pauseItem = TrayItem("暂停自动识别", () => { settings.Enabled = !settings.Enabled; clipboardWatch.Reset(Native.GetClipboardSequenceNumber()); Dismiss(); SaveQuietly(); UpdateTray(); Orb.ApplyPreferences(settings); }); menu.Items.Add(pauseItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(TrayItem("打开结果窗口", OpenResult)); menu.Items.Add(TrayItem("文字与图片", OpenReading));
            trayClipboardItem = TrayItem("翻译剪贴板", () => Ignore(ClipboardRequest()), "Ctrl+Alt+" + settings.ClipboardKey); menu.Items.Add(trayClipboardItem);
            trayOcrItem = TrayItem("屏幕识字", () => Ignore(StartOcr()), "Ctrl+Alt+" + settings.OcrKey); menu.Items.Add(trayOcrItem);
            var records = new Forms.ToolStripMenuItem("记录与收藏"); records.DropDownItems.Add(TrayItem("历史记录 · 最近 30 条", () => { OpenResult(); Popup.ShowRecent(); })); records.DropDownItems.Add(TrayItem("术语收藏", OpenTerms)); menu.Items.Add(records);
            menu.Items.Add(new Forms.ToolStripSeparator());
            trayService = new Forms.ToolStripMenuItem("连接与模型");
            trayService.DropDownItems.Add(TrayItem("DeepSeek API", () => ChangeService("api", settings.Model, settings.Thinking)));
            trayService.DropDownItems.Add(TrayItem("DeepSeek 官网 · 登录账号", () => ChangeService("web", settings.Model, settings.Thinking)));
            trayService.DropDownItems.Add(TrayItem("连接设置…", OpenSettings)); menu.Items.Add(trayService);
            residentItem = TrayItem("显示桌面肥鱼", () => SetResident(!settings.ResidentOrb)); menu.Items.Add(residentItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(TrayItem("设置…", OpenSettings)); menu.Items.Add(TrayItem("退出大肥译", () => Ignore(ExitAsync())));
            TrayTheme.Apply(menu); tray.ContextMenuStrip = menu; tray.DoubleClick += (s, e) => OpenResult(); UpdateTray();
        }
        void UpdateTray() {
            if (tray == null) return;
            buttonItem.Checked = settings.Mode == "button"; autoItem.Checked = settings.Mode == "auto"; clipboardItem.Checked = settings.Mode == "clipboard"; companionItem.Checked = settings.Mode == "companion";
            trayMode.Text = Ui.T("识别模式") + " · " + Ui.T(settings.Mode == "companion" ? "仅陪伴" : settings.Mode == "clipboard" ? "剪贴板" : settings.Mode == "auto" ? "自动" : "点击");
            if (trayDirection != null) { trayDirection.Text = Ui.T("翻译方向") + " · " + ProductLanguage.TargetShort(settings.TargetLanguage); foreach (var kv in directionItems) kv.Value.Checked = settings.TargetLanguage == kv.Key; }
            trayService.Text = Ui.T("连接") + " · " + (settings.Service == "web" ? Ui.T("官网账号") : "DeepSeek API");
            residentItem.Checked = settings.ResidentOrb; pauseItem.Checked = !settings.Enabled; pauseItem.Text = Ui.T(settings.Enabled ? "暂停自动识别" : "恢复自动识别");
            tray.Text = "大肥译 · " + (settings.Mode == "companion" ? "仅陪伴 · 划词已关闭" : !settings.Enabled ? "已暂停" : settings.Mode == "clipboard" ? "剪贴板自动翻译" : settings.Mode == "auto" ? "自动翻译" : "点击划词按钮");
        }
        void SaveQuietly() { if (testing) return; try { settings.Save(SettingsSavePath); } catch (Exception e) { if (tray != null) tray.ShowBalloonTip(3000, "设置未保存", e.Message, Forms.ToolTipIcon.Warning); } }

        internal void ChangeService(string service, string model, bool thinking) {
            selectionVersion++; pendingAt = 0; CancelRequest(); settings.Service = service == "web" ? "web" : "api"; settings.Model = model; settings.Thinking = thinking;
            Popup.SetService(settings); SaveQuietly(); UpdateTray(); Popup.SetBusy(false, "已切换 · 下一次翻译使用 " + ServiceProfile.Label(settings));
        }
        internal void ChangeTargetLanguage(string target) {
            settings.TargetLanguage = target == "en" || target == "ja" || target == "zh-CN" ? target : "auto";
            Popup.SetService(settings); SaveQuietly(); UpdateTray();
            if (Popup.IsVisible && request == null && !readingFocused && selected.Length > 0 && Popup.CurrentMode != "polish") Ignore(RequestAsync(Popup.CurrentMode, null));
            else Popup.SetBusy(request != null, "翻译方向：" + ProductLanguage.TargetName(settings.TargetLanguage));
        }
        internal void ChangePolishStyle(string style) {
            settings.PolishStyle = style == "academic" || style == "concise" || style == "polite" ? style : "natural";
            Popup.SetService(settings); SaveQuietly();
            if (Popup.IsVisible && request == null && !readingFocused && selected.Length > 0) Ignore(RequestAsync("polish", null));
            else Popup.SetBusy(request != null, "润色风格：" + ProductLanguage.PolishStyleName(settings.PolishStyle));
        }
        DeepSeekWebView Website() { if (webWindow == null) { webWindow = new DeepSeekWebView(); webWindow.ConnectionChanged += st => { if (settingsWindow != null) settingsWindow.ShowWebsiteState(st); }; webWindow.Closed += (s, e) => webWindow = null; } return webWindow; }
        Task StreamWeb(Settings snapshot, string input, string mode, List<Dictionary<string, string>> conv, Action<string> chunk, CancellationToken ct) { return Website().StreamAsync(snapshot, input, mode, conv, chunk, ct); }
        void OpenWeb(string draft) { CancelRequest(); Website(); webWindow.Prepare(draft); if (!webWindow.IsVisible) webWindow.Show(); if (webWindow.WindowState == WindowState.Minimized) webWindow.WindowState = WindowState.Normal; webWindow.Activate(); }
        internal void SetResident(bool enabled) { settings.ResidentOrb = enabled; UpdateResident(); SaveQuietly(); UpdateTray(); }
        void UpdateResident() { if (disposed || !settings.ResidentOrb || ocrStarting || OcrWindow != null) { Orb.Suspend(); return; } Orb.ApplyPreferences(settings); if (!Orb.IsVisible) Orb.RestorePosition(settings); if (settings.Mode == "companion" && request == null) Orb.SetStatus("idle", IdleCaption, 0); }
        void RememberOrbPosition() { var p = Orb.SavedPosition; settings.OrbX = (int)p.X; settings.OrbY = (int)p.Y; SaveQuietly(); }
        void RefreshTermLinks() { Popup.SetTerms(terms.Search("")); if (termPeek != null) termPeek.Close(); }
        internal void ShowTerm(TermEntry entry) {
            if (termPeek != null) termPeek.Close(); termPeek = new TermPeek(entry, settings);
            termPeek.BookRequested += () => { OpenTerms(); if (termBook != null) termBook.Reveal(entry.Id); };
            termPeek.Closed += (s, e) => termPeek = null; termPeek.Show(); Native.Place(termPeek, Native.Cursor());
        }
        internal void CollectTerm() {
            if (request != null) return; if (termEditor != null) { termEditor.Activate(); return; }
            selectionVersion++; pendingAt = 0; Chip.Hide(); policy.Clear();
            string cand = Popup.SelectedAnswerText; if (cand.Length == 0) cand = Popup.SourceText; if (cand.Length > 200) cand = "";
            TermEntry old = null; foreach (var e in terms.Search("")) if (string.Equals(e.Term, cand.Trim(), StringComparison.OrdinalIgnoreCase)) { old = e; break; }
            termEditor = new TermEditor(terms, old == null ? new TermEntry { Term = cand, Explanation = Popup.AnswerText, Context = Popup.SourceText } : old.Copy());
            termEditor.Saved += e => { Popup.SetBusy(false, "已收藏 · " + e.Term); if (termBook != null) termBook.Refresh(e.Id); };
            termEditor.Closed += (s, e) => termEditor = null; termEditor.Show(); termEditor.Activate();
        }
        internal void OpenTerms() {
            if (termBook != null) { termBook.Activate(); return; }
            selectionVersion++; pendingAt = 0; Chip.Hide(); policy.Clear();
            termBook = new TermBook(terms, settings);
            termBook.OpenRequested += e => {
                readingRetry = false; Popup.SetRecovery(false, false); selectionVersion++; pendingAt = 0; CancelRequest();
                selected = e.Context.Length == 0 ? e.Term : e.Context; ClearConversation();
                history.Add(Msg("system", settings.ExplainPrompt)); history.Add(Msg("user", selected)); history.Add(Msg("assistant", e.Explanation));
                Popup.SetSource(selected); Popup.SelectMode("explain"); Popup.SetAnswer(e.Explanation + (string.IsNullOrWhiteSpace(e.Note) ? "" : "\n\n### 我的笔记\n" + e.Note));
                Popup.SetBusy(false, "术语收藏 · 本次未请求 API"); ShowPopup(); Native.Place(Popup, Native.Cursor());
            };
            termBook.Closed += (s, e) => termBook = null; termBook.Show(); termBook.Activate();
        }
        void OpenResult() {
            if (OcrWindow != null || ocrStarting) return;
            if (!Popup.IsVisible && cache.Recent.Count > 0) { anchor = Native.Cursor(); RestoreRecent(cache.Recent[0]); return; }
            if (Popup.AnswerText.Length == 0) { Popup.SetAnswer("选中文字后点「翻译 / 解释 / 润色」。\n\n也可以点击常驻浮球，选择屏幕识字或翻译剪贴板。"); Popup.SetBusy(false, "大肥译已就绪"); }
            bool vis = Popup.IsVisible; ShowPopup(); if (!vis) { var b = Native.Bounds(Orb); Native.Place(Popup, new System.Windows.Point(b.X - 420, b.Y)); }
        }
        internal void ChangeMode(string mode, bool dismiss = true) {
            settings.Mode = mode; settings.Enabled = true; clipboardWatch.Reset(Native.GetClipboardSequenceNumber());
            if (mode == "companion") { settings.ResidentOrb = true; CancelRequest(); }
            if (dismiss) Dismiss(); else { selectionVersion++; pendingAt = 0; policy.Clear(); Chip.Hide(); }
            UpdateResident(); SaveQuietly(); UpdateTray(); Popup.SetTriggerMode(settings.Mode);
        }
        void OpenSettings() {
            if (settingsWindow != null) { settingsWindow.Activate(); return; }
            Dismiss(); var opened = settings.Copy();
            settingsWindow = new SettingsView(settings, next => {
                next.OrbX = settings.OrbX; next.OrbY = settings.OrbY;
                if (next.PetSize == opened.PetSize) next.PetSize = settings.PetSize;
                if (next.ReducedMotion == opened.ReducedMotion) next.ReducedMotion = settings.ReducedMotion;
                if (next.EdgeHide == opened.EdgeHide) next.EdgeHide = settings.EdgeHide;
                if (next.HideIdleCaption == opened.HideIdleCaption) next.HideIdleCaption = settings.HideIdleCaption;
                if (next.ReadingFontSize == opened.ReadingFontSize) next.ReadingFontSize = settings.ReadingFontSize;
                if (next.ReadingLineSpacing == opened.ReadingLineSpacing) next.ReadingLineSpacing = settings.ReadingLineSpacing;
                if (next.SpeechVoice == opened.SpeechVoice) next.SpeechVoice = settings.SpeechVoice;
                if (next.SpeechRate == opened.SpeechRate) next.SpeechRate = settings.SpeechRate;
                bool keysChanged = next.SelectionKey != settings.SelectionKey || next.ClipboardKey != settings.ClipboardKey || next.OcrKey != settings.OcrKey;
                next.Save(SettingsSavePath); settings = next;
                Popup.SetAppearance(settings); Popup.SetService(settings); clipboardWatch.Reset(Native.GetClipboardSequenceNumber());
                Dismiss(); UpdateResident(); UpdateTray(); Popup.SetTriggerMode(settings.Mode);
                if (keysChanged) RegisterHotkeys(true);
                if (termBook != null) termBook.SetReadingStyle(settings);
            });
            settingsWindow.WebRequested += () => WebPresenter("");
            settingsWindow.WebChecker = () => Website().CheckConnectionAsync();
            if (webWindow != null) settingsWindow.ShowWebsiteState(webWindow.Connection);
            if (hotkeys != null && hotkeys.Notice.Length > 0) settingsWindow.ShowHotkeyStatus(hotkeys.Notice);
            settingsWindow.Closed += (s, e) => settingsWindow = null; settingsWindow.Show(); settingsWindow.Activate();
        }
        IntPtr HotkeyHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) {
            if (message == 0x0312) {
                handled = true; int id = wParam.ToInt32();
                if (id == 1 || id == 4 || id == 5 || id == 6) Ignore(ShortcutSelection());
                else if (id == 2) Ignore(ClipboardRequest());
                else if (id == 3) Ignore(StartOcr());
            }
            return IntPtr.Zero;
        }
        void Poll(object sender, EventArgs args) {
            if (disposed) return;
            PollClipboard();
            bool anyVisible = Chip.IsVisible || Popup.IsVisible || ReadingImagePreviewWindow != null;
            bool captureActive = settings.Enabled && settings.Mode != "companion" && settings.Mode != "clipboard" && settingsWindow == null && OcrWindow == null && !ocrStarting && !Orb.Interacting;
            if (!anyVisible && !captureActive) { pendingAt = 0; mouseDown = shiftDown = false; return; }
            bool left = PopupPointerDown(), shift = Native.Down(0x10); var point = Native.Cursor(); var window = Native.GetForegroundWindow();
            bool external = captureActive && !Native.IsOwnWindow(window) && !Native.IsOwnWindow(Native.RootAt(point));
            bool mouseRelease = gestureOrigins.Mouse(left, window, external), shiftRelease = gestureOrigins.Shift(shift, window, external);
            UpdateChipVisibility(); UpdatePopupVisibility();
            bool escape = Native.Down(0x1B), previewEscape = HandleReadingPreviewEscape(escape);
            if (escape && !previewEscape && (Chip.IsVisible || Popup.IsVisible)) Dismiss();
            if (!captureActive) { mouseDown = left; shiftDown = shift; pendingAt = 0; return; }
            if (left && !mouseDown) { downPoint = point; if (external) { selectionVersion++; pendingAt = 0; if (!Popup.Pinned) HandlePopupAction(2, point); } }
            if (mouseRelease) {
                if ((point - downPoint).Length > 3 || (clock.ElapsedMilliseconds - lastUpTime < 500 && (point - lastUpPoint).Length < 7) || shift) ScheduleProbe(window, point);
                lastUpTime = clock.ElapsedMilliseconds; lastUpPoint = point;
            }
            if (shiftRelease) ScheduleProbe(window, point);
            mouseDown = left; shiftDown = shift;
            if (pendingAt > 0 && clock.ElapsedMilliseconds >= pendingAt && !left) { var h = pendingWindow; var p = pendingPoint; int v = pendingVersion; pendingAt = 0; Ignore(Probe(h, p, v)); }
        }
        internal void HandleChipAction(int kind, System.Windows.Point pt) { if (!Chip.IsVisible) return; if (kind == 2 && Native.Bounds(Chip).Contains(pt)) return; HideChip(); }
        internal void HandlePopupAction(int kind, System.Windows.Point pt) {
            if (disposed || kind != 2 || !Popup.IsVisible || Popup.Pinned || Popup.SpeechMenuOpen || Native.IsOwnWindow(Native.RootAt(pt))) return;
            if (PopupPointerDown()) { popupOutsidePress = true; return; }
            Dismiss();
        }
        internal void UpdatePopupVisibility() {
            if (disposed || !Popup.IsVisible || Popup.SpeechMenuOpen || PopupPointerDown()) return;
            IntPtr fg = Foreground();
            if (popupOutsidePress) { popupOutsidePress = false; if (Native.IsOwnWindow(Native.RootAt(Native.Cursor()))) return; if (!Popup.Pinned) { Dismiss(); return; } }
            if (popupLifetime.ShouldHide(fg, Native.IsOwnWindow(fg), Popup.Pinned)) Dismiss();
        }
        void ShowPopup() {
            bool hidden = !Popup.IsVisible; if (hidden && Popup.WindowState != WindowState.Normal) Popup.WindowState = WindowState.Normal;
            popupOutsidePress = false; popupLifetime.Start(Foreground()); popupActionAt = inputActions == null ? 0 : inputActions.Sequence;
            Popup.Show(); if (hidden) Native.RestoreFloating(Popup);
        }
        void HideChip() { Chip.Hide(); policy.Clear(); if (request == null) Orb.SetStatus("idle", IdleCaption, 0); }
        internal void UpdateChipVisibility() {
            if (!Chip.IsVisible) return; if (Chip.Interacting) { chipLifetime.Start(clock.ElapsedMilliseconds); return; }
            var pt = Native.Cursor(); var b = Chip.HoverBounds; b.Inflate(8, 8);
            bool near = b.Contains(pt), far = !near && (pt - anchor).Length > 160;
            if (chipLifetime.ShouldHide(clock.ElapsedMilliseconds, near, far, Foreground() != chipOwner, false)) HideChip();
        }
        internal void PollClipboard() {
            if (settings.Mode != "clipboard") return;
            uint seq = Native.GetClipboardSequenceNumber();
            bool enabled = !disposed && settings.Enabled && settingsWindow == null && OcrWindow == null && !ocrStarting && !Orb.Interacting;
            if (!clipboardWatch.ShouldRead(seq, clock.ElapsedMilliseconds, enabled, Native.IsOwnWindow(Native.GetClipboardOwner()))) return;
            try {
                string text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                if (seq != Native.GetClipboardSequenceNumber()) return;
                var action = clipboardWatch.Accept(text);
                if (action == SelectionAction.TooLong) { ShowNotice("剪贴板文字超过 6000 字符，请复制较短的一段。", Native.Cursor()); return; }
                if (action != SelectionAction.Translate) return;
                selectionVersion++; pendingAt = 0; selected = text; anchor = Native.Cursor(); ClearConversation(); Ignore(RequestAsync("translate", null));
            } catch (System.Runtime.InteropServices.ExternalException) { }
        }
        void ScheduleProbe(IntPtr hwnd, System.Windows.Point pt) { pendingWindow = hwnd; pendingPoint = pt; pendingAt = clock.ElapsedMilliseconds + 130; pendingVersion = ++selectionVersion; }
        async Task Probe(IntPtr hwnd, System.Windows.Point point, int version) {
            uint stamp = InputActivity(); if (request == null) Orb.SetStatus("waiting", "正在读取选区", 0);
            var res = await Reader(hwnd, point);
            if (disposed || version != selectionVersion || Foreground() != hwnd || !settings.Enabled) return;
            if (res.Password) { if (request == null) Orb.SetStatus("idle", "阅读就绪", 0); return; }
            if (res.Text.Length == 0 && CopyFallbackPolicy.Allows(settings, WindowProcessName(hwnd))) {
                if (stamp == 0 || InputActivity() != stamp || !Native.ModifiersReleased()) return;
                try { res.Text = await Copier(hwnd); } catch { res.Text = ""; }
                if (disposed || version != selectionVersion || Foreground() != hwnd || !settings.Enabled) return;
            }
            if (res.Text.Length > 0) await AcceptSelection(res.Text, point);
            else { policy.Clear(); if (request == null) Orb.SetStatus("idle", "阅读就绪", 0); }
        }
        internal async Task ShortcutSelection() {
            if (OcrWindow != null || ocrStarting) return;
            int version = ++selectionVersion; pendingAt = 0; IntPtr hwnd = Foreground();
            try {
                var point = Native.Cursor();
                if (Native.IsOwnWindow(hwnd)) { if (selected.Length > 0) await RequestAsync("translate", null); return; }
                var res = await Reader(hwnd, point);
                if (disposed || version != selectionVersion || Foreground() != hwnd || res.Password) return;
                string text = res.Text.Length > 0 ? res.Text : await Copier(hwnd);
                if (disposed || version != selectionVersion || Foreground() != hwnd) return;
                if (text.Length == 0) { ShowNotice("没有读到选中文字。\n可以手动 Ctrl+C，再按 " + (hotkeys == null ? "Ctrl+Alt+V" : hotkeys.ClipboardLabel) + " 翻译。", point); return; }
                if (text.Length > 6000) { ShowNotice("选中文字超过 6000 字符，请缩小选区。", point); return; }
                clipboardWatch.Reset(Native.GetClipboardSequenceNumber()); selected = text; anchor = point; ClearConversation(); await RequestAsync("translate", null);
            } catch (Exception e) { if (!disposed && version == selectionVersion && Foreground() == hwnd) ShowNotice("取词失败：" + e.Message, Native.Cursor()); }
        }
        async Task ClipboardRequest() {
            clipboardWatch.Reset(Native.GetClipboardSequenceNumber()); selectionVersion++; pendingAt = 0; CancelOcr();
            try {
                var text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                if (text.Length == 0) { ShowNotice("剪贴板没有文字，请先复制需要翻译的内容。", Native.Cursor()); return; }
                if (text.Length > 6000) { ShowNotice("剪贴板文字超过 6000 字符，请复制较短的一段。", Native.Cursor()); return; }
                selected = text; anchor = Native.Cursor(); ClearConversation(); await RequestAsync("translate", null);
            } catch { ShowNotice("剪贴板暂时不可用，请稍后重试。", Native.Cursor()); }
        }
        public async Task AcceptSelection(string text, System.Windows.Point point) {
            if (settings.Mode == "clipboard" || settings.Mode == "companion") return;
            var action = policy.Observe(text, settings.Mode, clock.ElapsedMilliseconds);
            if (action == SelectionAction.Ignore) return;
            if (action == SelectionAction.TooLong) { ShowNotice("选中文字超过 6000 字符，请缩小选区。", point); return; }
            int ver = ++selectionVersion; CancelRequest(); selected = text.Trim(); anchor = point; ClearConversation();
            if (action == SelectionAction.Button) {
                Orb.SetStatus("waiting", "选好了，点译、解或润色", 0); if (!Popup.Pinned) Popup.Hide(); Chip.Show(); Native.Place(Chip, anchor);
                chipAt = clock.ElapsedMilliseconds; chipLifetime.Start(chipAt); chipOwner = Foreground(); chipActionAt = inputActions == null ? 0 : inputActions.Sequence;
            } else {
                Orb.SetStatus("waiting", "稍等，就开始翻译", 0); await Task.Delay(settings.AutoDelay);
                if (disposed || ver != selectionVersion) return;
                await RequestAsync("translate", null);
            }
        }

        async Task StreamToPopupAsync(Settings snapshot, string input, string mode, List<Dictionary<string, string>> conv, Func<int, bool> isCurrent, Action onFirstChunk, Action<string, double> onComplete, Action onCancel, Action<string, string> onError) {
            int id = generation.Next(); var current = new CancellationTokenSource(); request = current;
            var output = new StringBuilder(); var elapsed = Stopwatch.StartNew(); long lastRender = -100;
            try {
                Action<string> receive = chunk => Application.Current.Dispatcher.BeginInvoke(new Action(() => {
                    if (!isCurrent(id)) return;
                    if (output.Length == 0 && onFirstChunk != null) onFirstChunk();
                    output.Append(chunk);
                    if (elapsed.ElapsedMilliseconds - lastRender >= 90) { Popup.SetAnswer(output.ToString()); lastRender = elapsed.ElapsedMilliseconds; }
                }));
                if (snapshot.Service == "web") await WebStreamer(snapshot, input, mode, conv, receive, current.Token);
                else await SharedApi.StreamAsync(snapshot, input, mode, conv, receive, current.Token);
                await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                if (!isCurrent(id)) return;
                string answer = output.ToString();
                if (string.IsNullOrWhiteSpace(answer)) throw new InvalidOperationException("没有返回完整回答，请重试。");
                if (answer.Length > 200000) throw new InvalidOperationException("回答超出历史记录长度上限，请缩小问题范围。");
                onComplete(answer, elapsed.Elapsed.TotalSeconds);
            } catch (OperationCanceledException) { if (onCancel != null && isCurrent(id)) onCancel(); }
            catch (Exception e) {
                if (!isCurrent(id)) return;
                onError(output.ToString(), e is System.Net.Http.HttpRequestException ? "无法连接 API，请检查网络、代理和接口地址。" : e.Message);
            } finally { if (request == current) request = null; current.Dispose(); }
        }

        public async Task RequestAsync(string mode, string question, bool force = false) {
            if (mode != "followup") LeaveReading();
            readingRetry = false; selectionVersion++; pendingAt = 0; CancelRequest();
            string input = mode == "followup" ? question : selectedImage != null ? selectedImage.Prompt : selected;
            if (string.IsNullOrWhiteSpace(input)) return;
            if (mode == "followup" && (history.Count == 0 || history[history.Count - 1]["role"] != "assistant")) { Popup.SetBusy(false, "先完成一次翻译、解释或润色，再继续追问。"); return; }
            if (mode == "followup" && history.Count >= 15) { Popup.SetBusy(false, "本次对话已达 7 轮，请重新开始新对话。"); return; }
            if (mode == "followup" && input.Length > 6000) { Popup.SetBusy(false, "追问最多 6000 字符。"); return; }
            retryMode = mode; retryQuestion = question; retrySource = selected; Popup.SetRecovery(false, false);
            bool shouldPlace = !Popup.IsVisible || (!Popup.Pinned && Popup.SourceText != selected);
            Chip.Hide(); Popup.SetSource(selected); Popup.SetImage(selectedImage); if (mode != "followup") Popup.SelectMode(mode);
            var snapshot = settings.Copy(); snapshot.Image = selectedImage; if (selectedImage != null && snapshot.Service != "web") snapshot.Model = snapshot.VisionModel;
            if (selectedImage != null) snapshot.TranslatePrompt = snapshot.ExplainPrompt = selectedImage.Prompt;
            if (mode != "followup" && mode != "polish" && settings.UseTermPreferences && selectedImage == null) { string r = terms.BuildReference(selected); snapshot.TranslatePrompt += r; snapshot.ExplainPrompt += r; }
            CachedResult cached;
            if (!force && mode != "followup" && cache.TryGet(snapshot, selected, mode, out cached)) {
                Popup.SetAnswer(cached.Transcript()); Popup.SetBusy(false, "已复用 · 本次未请求模型"); Popup.SetProvider(cached.Model); Popup.SetRecent(cache.Recent);
                Orb.SetStatus("success", "已复用，不用再请求", 3500); SetConversation(cached); ShowPopup(); if (shouldPlace) Native.Place(Popup, anchor); return;
            }
            string act = mode == "polish" ? "润色（" + ProductLanguage.PolishStyleName(snapshot.PolishStyle) + "）" : mode == "explain" ? "解释" : "翻译";
            Popup.SetProvider(ServiceProfile.Label(snapshot)); Popup.SetAnswer("正在连接，结果会逐步显示…");
            Popup.SetBusy(true, (snapshot.Service == "web" ? "官网" : "正在") + act + " · 关闭浮窗可取消");
            Orb.SetStatus("thinking", "准备" + act + "这段内容", 0);
            ShowPopup(); if (shouldPlace) Native.Place(Popup, anchor);
            await StreamToPopupAsync(
                snapshot, input, mode, mode == "followup" ? new List<Dictionary<string, string>>(history) : null,
                id => !disposed && generation.IsCurrent(id),
                () => Orb.SetStatus("working", "正在" + act, 0),
                (answer, seconds) => {
                    Popup.SetAnswer(answer); Popup.SetBusy(false, string.Format("完成 · {0:0.0} 秒", seconds)); Orb.SetStatus("success", "完成，看看结果吧", 5000);
                    if (mode != "followup") { ClearConversation(); history.Add(Msg("system", ServiceProfile.SystemPrompt(snapshot, selected, mode) + "\n继续回答用户对选中文字的追问。")); }
                    history.Add(Msg("user", input)); history.Add(Msg("assistant", answer));
                    if (mode != "followup") activeConversation = cache.Store(snapshot, selected, mode, answer);
                    else if (activeConversation != null && activeConversation.Source == selected) { cache.AppendFollowup(activeConversation, input, answer); Popup.SetAnswer(activeConversation.Transcript()); }
                    Popup.SetRecent(cache.Recent); if (cache.LastError.Length > 0) Popup.SetBusy(false, cache.LastError);
                }, null,
                (partial, msg) => {
                    if (mode == "followup") Popup.RestoreFollowQuestion(question);
                    Popup.SetAnswer((partial.Length > 0 ? partial + "\n\n" : "") + msg); Popup.SetBusy(false, "未完成 · 点击按钮可重试");
                    Popup.SetRecovery(true, snapshot.Service == "web"); Orb.SetStatus("error", "这次没完成，可以重试", 0);
                }
            );
        }
        void ClearConversation() { history.Clear(); activeConversation = null; LeaveReading(); }
        void SetConversation(CachedResult r) {
            ClearConversation(); activeConversation = r;
            history.Add(Msg("system", r.SystemPrompt + "\n继续回答用户对选中文字的追问。")); history.Add(Msg("user", r.Source)); history.Add(Msg("assistant", r.Answer));
            if (r.Turns != null) foreach (var t in r.Turns) { history.Add(Msg("user", t.Question)); history.Add(Msg("assistant", t.Answer)); }
        }
        internal void RestoreRecent(CachedResult r) {
            LeaveReading(); readingRetry = false; Popup.SetRecovery(false, false); selectionVersion++; pendingAt = 0; CancelRequest();
            selected = r.Source; SetConversation(r); Chip.Hide();
            Popup.SetSource(r.Source); Popup.SelectMode(r.Mode); Popup.SetProvider(r.Model); Popup.SetAnswer(r.Transcript());
            Popup.SetBusy(false, "历史记录 · 本次未请求模型"); Orb.SetStatus("success", "已打开最近结果", 3500);
            bool vis = Popup.IsVisible; ShowPopup(); if (!vis) Native.Place(Popup, anchor);
        }
        void CancelRequest() { generation.Cancel(); if (request != null) { request.Cancel(); request = null; Popup.SetBusy(false, "请求已取消"); } Orb.SetStatus("idle", IdleCaption, 0); }
        void CancelOcr() { ocrStarting = false; ocrStartupVersion = 0; if (OcrWindow != null) OcrWindow.Close(); if (ocrRequest != null) { ocrRequest.Cancel(); ocrRequest.Dispose(); ocrRequest = null; } UpdateResident(); }
        internal async Task StartOcr() {
            bool restore = Popup.IsVisible; int ver = ++selectionVersion; pendingAt = 0; CancelOcr(); CancelRequest(); Chip.Hide(); Popup.Hide();
            ocrStarting = true; ocrStartupVersion = ver; Orb.Suspend(); Orb.SetStatus("working_search", "正在识别屏幕文字", 0);
            OcrOverlay view = null; CancellationTokenSource current = null;
            try {
                await Task.Delay(150); if (disposed || ver != selectionVersion) return;
                var frame = CaptureScreen(); current = new CancellationTokenSource(); ocrRequest = current;
                view = new OcrOverlay(frame, null, settings.Mode == "auto"); OcrWindow = view; ocrStarting = false; ocrStartupVersion = 0;
                view.Submitted += (t, m) => Ignore(SubmitOcr(t, m)); view.ImageSubmitted += img => Ignore(SubmitImage(img));
                view.ReadingTextSubmitted += JoinReadingText; view.ReadingImageSubmitted += JoinReadingImage;
                view.Closed += (s, e) => {
                    current.Cancel(); if (OcrWindow == view) OcrWindow = null; if (ocrRequest == current) ocrRequest = null; current.Dispose();
                    if (!view.WasSubmitted) Orb.SetStatus("idle", "阅读就绪", 0); UpdateResident();
                    if (!view.WasSubmitted && restore && !disposed && ver == selectionVersion) { Popup.SetBusy(false, "已退出屏幕识字"); ShowPopup(); }
                };
                view.Show(); var doc = await Recognizer(frame.Png, current.Token);
                if (!disposed && OcrWindow == view && ver == selectionVersion) { view.SetDocument(doc); Orb.SetStatus("waiting", "拖选要理解的文字", 0); }
            } catch (OperationCanceledException) { }
            catch (Exception e) { if (!disposed && ver == selectionVersion) { if (view != null && OcrWindow == view) view.SetError("识字失败：" + e.Message); else ShowNotice("无法截取屏幕：" + e.Message, Native.Cursor()); Orb.SetStatus("error", "屏幕识字没有完成", 0); } }
            finally { if (ocrStartupVersion == ver) { ocrStarting = false; ocrStartupVersion = 0; UpdateResident(); } }
        }
        async Task SubmitOcr(string text, string mode) { selectionVersion++; pendingAt = 0; CancelRequest(); selected = text.Trim(); anchor = Native.Cursor(); ClearConversation(); policy.Clear(); await RequestAsync(mode, null); }
        internal async Task SubmitImage(ImageRequest img) { selectionVersion++; pendingAt = 0; CancelRequest(); selected = img.Label; selectedImage = img; anchor = Native.Cursor(); ClearConversation(); policy.Clear(); await RequestAsync(img.Action == "translate" ? "translate" : "explain", null); }
        void ShowNotice(string text, System.Windows.Point pt) { readingRetry = false; Popup.SetRecovery(false, false); CancelRequest(); selected = ""; ClearConversation(); Chip.Hide(); anchor = pt; Popup.SetSource("大肥译"); Popup.SetAnswer(text); Popup.SetBusy(false, "可在右上角打开设置"); ShowPopup(); Native.Place(Popup, pt); }
        internal async Task ExitAsync() { Orb.Suspend(); if (webWindow != null) await webWindow.CaptureAuthSessionAsync(true); Application.Current.Shutdown(); }
        public void Dismiss() { CloseReadingImagePreview(); selectionVersion++; pendingAt = 0; CancelOcr(); CancelRequest(); Chip.Hide(); Popup.Hide(); policy.Clear(); }
        public void SetConversationForTest(string original, string answer) { selected = original; ClearConversation(); history.Add(Msg("system", "test")); history.Add(Msg("user", original)); history.Add(Msg("assistant", answer)); }
        public void Dispose() {
            if (disposed) return; disposed = true; selectionVersion++; CancelOcr(); CancelRequest();
            if (poll != null) poll.Stop(); if (tray != null) { tray.Visible = false; tray.Dispose(); } if (trayIcon != null) trayIcon.Dispose();
            if (inputActions != null) inputActions.Dispose(); terms.Changed -= RefreshTermLinks;
            if (hotkeySource != null) { if (hotkeys != null) foreach (int id in hotkeys.RegisteredIds) Native.UnregisterHotKey(hotkeyHandle, id); hotkeySource.Dispose(); }
            Chip.Hide(); Popup.DisposeSpeech(); Popup.Hide(); Orb.Suspend(); Orb.Close();
            if (settingsWindow != null) settingsWindow.Close(); if (webWindow != null) webWindow.Shutdown();
            if (termBook != null) termBook.Close(); if (termEditor != null) termEditor.Close(); if (termPeek != null) termPeek.Close();
            if (ReadingMaterialsWindow != null) ReadingMaterialsWindow.Close(); CloseReadingImagePreview();
        }
    }
}
