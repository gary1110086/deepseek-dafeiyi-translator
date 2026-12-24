using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Companion;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Desktop.Views;
using DaFeiYi.Platform;
using DaFeiYi.Providers;
using DaFeiYi.Storage;
using Forms = System.Windows.Forms;
using WpfApplication = System.Windows.Application;
using WpfClipboard = System.Windows.Clipboard;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDataObject = System.Windows.IDataObject;
using WpfPoint = System.Windows.Point;

namespace DaFeiYi.Desktop;

public sealed class AppOrchestrator : IDisposable
{
    private readonly DeepSeekApiProvider _api = new();
    private readonly SearchToolkit _searchToolkit = new();
    private readonly ExplainAgentRunner _explainRunner;
    private readonly ExternalAgentDispatcher _agentDispatcher;
    private readonly HistoryStore _history;
    private readonly TermStore _terms;
    private readonly ReadingStore _savedReading;
    private ReadingStore _reading = new();

    private readonly SelectionPolicy _selectionPolicy = new();
    private readonly RequestGeneration _generation = new();
    private readonly GestureOrigins _gestures = new();
    private readonly ClipboardWatchPolicy _clipboardWatch = new();
    private readonly ChipLifetime _chipLifetime = new();
    private readonly PopupFocusLifetime _popupLifetime = new();
    private readonly List<Dictionary<string, string>> _conversation = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private AppSettings _settings;
    private string _sessionExplainStrategy;
    private string _sessionAgentId;
    private readonly string _settingsPath;

    public SelectionCapsuleWindow Capsule { get; } = new();
    public ReaderCardWindow Reader { get; } = new();
    public PetOrbWindow Orb { get; } = new();

    private SettingsWindow? _settingsWin;
    private DeepSeekWebHostWindow? _webWin;
    private OcrOverlayWindow? _ocrWin;
    private TermBookWindow? _termBook;
    private TermEditorWindow? _termEditor;
    private TermPeekWindow? _termPeek;
    private ReadingMaterialsWindow? _readingWin;
    private ReadingImagePreviewWindow? _previewWin;
    private InputActionObserver? _inputObserver;
    private HwndSource? _hotkeySource;
    private HotkeyPlan? _hotkeys;
    private DispatcherTimer? _poll;
    private Forms.NotifyIcon? _tray;
    private Icon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayMode, _trayDirection, _trayPause, _trayResident, _trayClipItem, _trayOcrItem;
    private readonly Dictionary<string, Forms.ToolStripMenuItem> _modeItems = [];
    private readonly Dictionary<string, Forms.ToolStripMenuItem> _dirItems = [];

    private CancellationTokenSource? _reqCts, _ocrCts;
    private CachedResult? _activeConv, _readingConv;
    private string _selectedText = "", _rawSelectedText = "", _retryMode = TranslateMode.Translate, _retrySource = "", _readingQuestion = "";
    private string? _retryQuestion;
    private ImagePayload? _selectedImage;
    private WpfPoint _anchor = new(420, 260), _downPt, _lastUpPt, _pendingPt, _pendingDownPt;
    private IntPtr _chipOwner, _pendingHwnd, _hotkeyHwnd, _replaceTargetHwnd;
    private long _chipActionAt, _popupActionAt, _lastUpTime = -1000, _pendingAt;
    private int _selVersion, _pendingVer, _ocrStartVer;
    private bool _disposed, _ocrStarting, _popupOutsidePress, _mouseDown, _shiftDown, _pendingPreferPointer, _readingFocused, _readingRetry, _readingEscHeld, _sourceHealedPdf;

    private bool ReadingIsSaved => ReferenceEquals(_reading, _savedReading);
    private string IdleCaption => _settings.Mode == "companion" ? "陪伴模式" : _settings.Enabled ? "就绪" : "已暂停";

    public AppOrchestrator(AppSettings settings, string? settingsPath = null, string? historyPath = null, string? termsPath = null, string? readingPath = null)
    {
        _settings = settings;
        _sessionExplainStrategy = ExplainStrategy.Normalize(_settings.ExplainStrategy);
        _sessionAgentId = _settings.ActiveAgentId;
        _settingsPath = settingsPath ?? LocalVault.SettingsPath;
        _explainRunner = new ExplainAgentRunner(_searchToolkit);
        _agentDispatcher = new ExternalAgentDispatcher(_explainRunner, _api);
        _history = new HistoryStore(historyPath ?? LocalVault.HistoryPath);
        _terms = new TermStore(termsPath ?? LocalVault.TermsPath);
        _savedReading = new ReadingStore(readingPath ?? LocalVault.ReadingPath);

        _clipboardWatch.Reset(Win32Native.GetClipboardSequenceNumber());
        WireEvents();
        ApplyUiState();

        _inputObserver = new InputActionObserver(WpfApplication.Current.Dispatcher);
        _inputObserver.Acted += (seq, kind, pt) =>
        {
            if (seq > _chipActionAt) HandleCapsuleAction(kind, pt);
            if (seq > _popupActionAt) HandleReaderAction(kind, pt);
        };

        InstallTray();
        UpdateResident();
        InstallHotkeys();

        _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        _poll.Tick += OnPoll;
        _poll.Start();

        ThemeManager.ThemeChanged += () => WpfApplication.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_tray?.ContextMenuStrip is not null) TrayTheme.Apply(_tray.ContextMenuStrip);
        });

        if (!_settings.OnboardingSeen)
        {
            _settings.OnboardingSeen = true;
            SaveQuietly();
            new DemoGuideWindow(OpenSettings).Show();
        }
        else if (_settings.Mode != "companion" && ((_settings.Service == "api" && _settings.ApiKey.Length == 0) || _settings.LastWarning.Length > 0))
        {
            OpenSettings();
            Orb.SetStatus("waiting", "请先配置连接", 0);
        }
    }

    private void WireEvents()
    {
        Capsule.ActionRequested += m => _ = RequestAsync(m, null);
        Capsule.PolishStyleAndRunRequested += st =>
        {
            _settings.PolishStyle = st;
            Capsule.SetPolishStyle(st);
            Reader.ApplySettings(EffectiveUiSettings());
            SaveQuietly();
            _ = RequestAsync(TranslateMode.Polish, null);
        };
        Capsule.ExplainWithStrategyRequested += (strategy, agentId) => ChangeExplainStrategy(strategy, agentId, forceRun: true);
        Capsule.JoinRequested += JoinReadingCurrent;

        Reader.ModeRequested += m => _ = RequestAsync(m, null);
        Reader.TargetLanguageRequested += ChangeTargetLanguage;
        Reader.PolishStyleRequested += ChangePolishStyle;
        Reader.ExplainStrategyRequested += (strategy, agentId) => ChangeExplainStrategy(strategy, agentId, forceRun: true);
        Reader.AgentSettingsRequested += () => OpenSettingsTab("agent");
        Reader.ThemeRequested += ChangeTheme;
        Reader.FontFamilyRequested += font =>
        {
            _settings.ReadingFontFamily = font;
            _settings.SerifReading = FontPresets.IsSerifPreset(font);
            Reader.ApplySettings(EffectiveUiSettings());
            _termBook?.UpdateSettings(_settings);
            SaveQuietly();
        };
        Reader.TypographyChanged += (sz, sp) =>
        {
            _settings.ReadingFontSize = sz;
            _settings.ReadingLineSpacing = sp;
            Reader.ApplySettings(EffectiveUiSettings());
            _termBook?.UpdateSettings(_settings);
            SaveQuietly();
        };
        Reader.WatermarkRequested += (enabled, opacity, art) =>
        {
            _settings.PaperWatermark = enabled;
            _settings.WatermarkOpacity = opacity;
            if (!string.IsNullOrWhiteSpace(art)) _settings.BackgroundTheme = art;
            Reader.ApplySettings(EffectiveUiSettings());
            SaveQuietly();
        };
        Reader.SpeechPreferencesChanged += (v, r) => { _settings.SpeechVoice = v; _settings.SpeechRate = r; Reader.ApplySettings(EffectiveUiSettings()); SaveQuietly(); };
        Reader.ServiceRequested += ChangeService;
        Reader.FollowRequested += q =>
        {
            if (_readingFocused) _ = ReadingAskAsync(q);
            else if (string.IsNullOrWhiteSpace(_selectedText))
            {
                _replaceTargetHwnd = IntPtr.Zero;
                PrepareSourceText(q, false);
                _selectedImage = null;
                ClearConv();
                _ = RequestAsync(Reader.CurrentMode, null);
            }
            else _ = RequestAsync(TranslateMode.Followup, q);
        };
        Reader.ReplaceRequested += txt => _ = ReplaceSelectionAsync(txt);
        Reader.ToggleRawSourceRequested += ToggleRawSource;
        Reader.DismissRequested += Dismiss;
        Reader.SettingsRequested += OpenSettings;
        Reader.ScreenRequested += () => _ = StartOcrAsync();
        Reader.RetryRequested += () => _ = (_readingRetry ? ReadingAskAsync(_readingQuestion) : RequestAsync(_retrySource == _selectedText ? _retryMode : Reader.CurrentMode, _retrySource == _selectedText ? _retryQuestion : null, true));
        Reader.StopRequested += CancelRequest;
        Reader.WebsiteRecoveryRequested += OpenWebsite;
        Reader.RecentRequested += RestoreRecent;
        Reader.ClearHistoryRequested += () => { _history.Clear(); _activeConv = null; Reader.SetRecent(_history.Recent); Reader.SetBusy(false, "历史已清空"); };
        Reader.FavoriteRequested += CollectTerm;
        Reader.TermsRequested += OpenTerms;
        Reader.TermClicked += ShowTermPeek;
        Reader.JoinTextRequested += JoinReadingCurrent;
        Reader.AddImageFileRequested += ChooseReadingFile;
        Reader.AddImageClipboardRequested += ImportReadingClipboard;
        Reader.ReadingManagerRequested += OpenReadingManager;
        Reader.ExitReadingRequested += () => { LeaveReading(); Reader.SetBusy(false, "已返回普通阅读"); };
        Reader.ImagesDropped += PrepareReadingData;
        Reader.PasteImageRequested += TryPasteReadingImage;
        Reader.EscapePreviewRequested += () => HandlePreviewEscape(true);

        Reader.IsVisibleChanged += (_, _) =>
        {
            if (Reader.IsVisible)
            {
                _popupOutsidePress = false;
                _popupLifetime.Start(Win32Native.GetForegroundWindow());
                _popupActionAt = _inputObserver?.Sequence ?? 0;
            }
        };
        Reader.Activated += (_, _) => UpdateReaderVisibility();
        Reader.Deactivated += (_, _) => { if (!_disposed && WpfApplication.Current?.Dispatcher.HasShutdownStarted == false) WpfApplication.Current.Dispatcher.BeginInvoke(UpdateReaderVisibility); };

        _terms.Changed += RefreshTerms;

        Orb.ScreenRequested += () => _ = StartOcrAsync();
        Orb.ClipboardRequested += () => _ = ClipboardRequestAsync();
        Orb.ResultRequested += OpenReader;
        Orb.SettingsRequested += OpenSettings;
        Orb.DisableRequested += () => SetResident(false);
        Orb.ModeRequested += m => ChangeMode(m);
        Orb.QuickComposeRequested += OpenQuickCompose;
        Orb.TextDropped += text => _ = HandleOrbDroppedTextAsync(text);
        Orb.ImagesDropped += HandleOrbDroppedImages;
        Orb.PositionChanged += () => { var p = Orb.SavedPosition; _settings.OrbX = (int)p.X; _settings.OrbY = (int)p.Y; SaveQuietly(); };
        Orb.PreferencesChanged += () => { _settings.PetSize = Orb.PetSize; _settings.ReducedMotion = Orb.ReducedMotion; _settings.EdgeHide = Orb.EdgeHide; _settings.HideIdleCaption = Orb.HideIdleCaption; SaveQuietly(); };
        Orb.InteractionStarted += () => { _selVersion++; _pendingAt = 0; _selectionPolicy.Clear(); Capsule.Hide(); if (_reqCts is null) Orb.SetStatus("idle", IdleCaption, 0); };
    }

    private AppSettings EffectiveUiSettings()
    {
        var eff = _settings.Clone();
        eff.ExplainStrategy = _sessionExplainStrategy;
        eff.ActiveAgentId = _sessionAgentId;
        eff.Normalize();
        return eff;
    }

    private void ApplyUiState()
    {
        var eff = EffectiveUiSettings();
        Capsule.SetPolishStyle(eff.PolishStyle);
        Capsule.SetExplainAgents(eff.ExplainStrategy, eff.ActiveAgentId, eff.Agents);
        Reader.ApplySettings(eff);
        Reader.SetRecent(_history.Recent);
        RefreshTerms();
    }

    private void RefreshTerms() => Reader.SetTerms(_terms.Search(""));

    private void InstallHotkeys()
    {
        _hotkeySource = new HwndSource(new HwndSourceParameters("LightTranslate.Shortcuts") { Width = 0, Height = 0, WindowStyle = 0 });
        _hotkeyHwnd = _hotkeySource.Handle;
        _hotkeySource.AddHook(OnHotkeyMessage);
        RegisterHotkeys(true);
    }

    private void RegisterHotkeys(bool showFailureToast)
    {
        if (_hotkeySource is null) return;
        if (_hotkeys is not null)
            foreach (int id in _hotkeys.RegisteredIds) Win32Native.UnregisterHotKey(_hotkeyHwnd, id);

        _hotkeys = HotkeyPlanner.Register(
            (id, vk) => Win32Native.RegisterHotKey(_hotkeyHwnd, id, 0x4000 | 0x0002 | 0x0001, vk),
            _settings.SelectionKey, _settings.ClipboardKey, _settings.OcrKey);

        if (_trayClipItem is not null) _trayClipItem.ShortcutKeyDisplayString = _hotkeys.ClipboardLabel;
        if (_trayOcrItem is not null) _trayOcrItem.ShortcutKeyDisplayString = _hotkeys.OcrLabel;

        // Silent auto-fallback: NEVER pop a noisy Windows toast when all 3 shortcuts registered cleanly!
        if (showFailureToast && !_hotkeys.Ready && !_settings.MuteHotkeyNotice && _hotkeys.Notice.Length > 0 && _tray is not null)
            _tray.ShowBalloonTip(5000, "大肥译快捷键提醒", _hotkeys.Notice, Forms.ToolTipIcon.Info);
    }

    private IntPtr OnHotkeyMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312)
        {
            handled = true;
            int id = wParam.ToInt32();
            if (id is 1 or 4 or 5 or 6 or 7) _ = ShortcutSelectionAsync();
            else if (id == 2) _ = ClipboardRequestAsync();
            else if (id == 3) _ = StartOcrAsync();
        }
        return IntPtr.Zero;
    }

    private static Forms.ToolStripMenuItem TrayItem(string text, Action click, string? shortcut = null)
    {
        var m = new Forms.ToolStripMenuItem(text, null, (_, _) => click());
        if (shortcut is not null) m.ShortcutKeyDisplayString = shortcut;
        return m;
    }

    private void InstallTray()
    {
        try { _trayIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location); } catch { }
        _tray = new Forms.NotifyIcon { Icon = _trayIcon ?? SystemIcons.Application, Text = "大肥译 · 学术精读", Visible = true };
        var menu = new Forms.ContextMenuStrip();

        // First-principles minimal tray: 7 crisp top-level rows
        menu.Items.Add(TrayItem("打开阅读浮窗", OpenReader));
        _trayOcrItem = TrayItem("屏幕识字 / 框图", () => _ = StartOcrAsync(), "Ctrl+Alt+" + _settings.OcrKey);
        _trayClipItem = TrayItem("翻译剪贴板", () => _ = ClipboardRequestAsync(), "Ctrl+Alt+" + _settings.ClipboardKey);
        menu.Items.Add(_trayOcrItem);
        menu.Items.Add(_trayClipItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        _trayMode = new Forms.ToolStripMenuItem("模式 · 小胶囊");
        foreach (var (lbl, m) in new[] { ("选中 → 小胶囊", "button"), ("选中 → 自动翻译", "auto"), ("剪贴板自动翻译", "clipboard"), ("仅陪伴 · 关划词", "companion") })
        {
            string mode = m;
            var it = TrayItem(lbl, () => ChangeMode(mode));
            _modeItems[mode] = it;
            _trayMode.DropDownItems.Add(it);
        }
        _trayMode.DropDownItems.Add(new Forms.ToolStripSeparator());
        _trayPause = TrayItem("暂停自动识别", () => { _settings.Enabled = !_settings.Enabled; _clipboardWatch.Reset(Win32Native.GetClipboardSequenceNumber()); Dismiss(); SaveQuietly(); UpdateTray(); Orb.ApplyPreferences(_settings); });
        _trayMode.DropDownItems.Add(_trayPause);
        _trayDirection = new Forms.ToolStripMenuItem("翻译方向");
        foreach (string code in new[] { "auto", "zh-CN", "en", "ja" })
        {
            string c = code;
            var it = TrayItem(LanguageEngine.TargetName(c), () => ChangeTargetLanguage(c));
            _dirItems[c] = it;
            _trayDirection.DropDownItems.Add(it);
        }
        _trayMode.DropDownItems.Add(_trayDirection);
        _trayResident = TrayItem("显示桌面肥鱼", () => SetResident(!_settings.ResidentOrb));
        _trayMode.DropDownItems.Add(_trayResident);
        menu.Items.Add(_trayMode);

        var tools = new Forms.ToolStripMenuItem("工具");
        tools.DropDownItems.Add(TrayItem("多材料图文提问", OpenReadingManager));
        tools.DropDownItems.Add(TrayItem("最近历史", () => { OpenReader(); Reader.ShowHistoryMenu(); }));
        tools.DropDownItems.Add(TrayItem("术语本", OpenTerms));
        menu.Items.Add(tools);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(TrayItem("设置…", OpenSettings));
        menu.Items.Add(TrayItem("退出大肥译", () => _ = ExitAsync()));

        TrayTheme.Apply(menu);
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => OpenReader();
        UpdateTray();
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        foreach (var (k, it) in _modeItems) it.Checked = _settings.Mode == k;
        foreach (var (k, it) in _dirItems) it.Checked = _settings.TargetLanguage == k;
        if (_trayMode is not null) _trayMode.Text = _settings.Enabled
            ? "模式 · " + (_settings.Mode switch { "companion" => "陪伴", "clipboard" => "剪贴板", "auto" => "自动", _ => "小胶囊" })
            : "模式 · 已暂停";
        if (_trayDirection is not null) _trayDirection.Text = "翻译方向 · " + LanguageEngine.TargetShort(_settings.TargetLanguage);
        if (_trayResident is not null) _trayResident.Checked = _settings.ResidentOrb;
        if (_trayPause is not null) { _trayPause.Checked = !_settings.Enabled; _trayPause.Text = _settings.Enabled ? "暂停自动识别" : "恢复自动识别"; }
        _tray.Text = $"大肥译 v{AppMeta.Version} · " + IdleCaption;
    }

    private void SaveQuietly() { try { SettingsStore.Save(_settings, _settingsPath); } catch { } }

    private void UpdateResident()
    {
        if (_disposed) return;
        if ((_settings.ResidentOrb || _settings.Mode == "companion") && _ocrWin is null && !_ocrStarting)
        {
            if (!Orb.IsVisible) Orb.RestorePosition(_settings); else Orb.ApplyPreferences(_settings);
            if (_reqCts is null) Orb.SetStatus("idle", IdleCaption, 0);
        }
        else Orb.Suspend();
    }

    private void SetResident(bool on) { _settings.ResidentOrb = on; if (!on && _settings.Mode == "companion") _settings.Mode = "button"; SaveQuietly(); UpdateResident(); UpdateTray(); }

    private void ChangeMode(string mode, bool dismiss = true)
    {
        _settings.Mode = mode; _settings.Enabled = true;
        if (mode == "companion") _settings.ResidentOrb = true;
        _clipboardWatch.Reset(Win32Native.GetClipboardSequenceNumber());
        if (dismiss) Dismiss();
        SaveQuietly(); UpdateResident(); UpdateTray();
        Orb.SetStatus("idle", IdleCaption, 0);
    }

    private void ChangeTheme(string theme)
    {
        _settings.UiTheme = theme;
        if (WpfApplication.Current is not null) ThemeManager.Apply(WpfApplication.Current, theme);
        Reader.ApplySettings(EffectiveUiSettings());
        _termBook?.UpdateSettings(_settings);
        SaveQuietly(); UpdateTray();
    }

    private void ChangeService(string service, string model, bool thinking)
    {
        _settings.Service = service; _settings.Model = model; _settings.Thinking = thinking;
        Reader.ApplySettings(EffectiveUiSettings()); SaveQuietly(); UpdateTray();
    }

    private void ChangeTargetLanguage(string code)
    {
        _settings.TargetLanguage = code;
        Reader.ApplySettings(EffectiveUiSettings()); SaveQuietly(); UpdateTray();
        if (Reader.IsVisible && !_readingFocused && !string.IsNullOrWhiteSpace(_selectedText) && Reader.CurrentMode != TranslateMode.Polish)
            _ = RequestAsync(Reader.CurrentMode, null);
    }

    private void ChangePolishStyle(string style)
    {
        _settings.PolishStyle = style;
        Capsule.SetPolishStyle(style);
        Reader.ApplySettings(EffectiveUiSettings()); SaveQuietly();
        if (Reader.IsVisible && !_readingFocused && !string.IsNullOrWhiteSpace(_selectedText))
            _ = RequestAsync(TranslateMode.Polish, null);
    }

    private void ChangeExplainStrategy(string strategy, string? agentId, bool forceRun)
    {
        // Persist user's explain mode choice just like TargetLanguage & PolishStyle so restarts never snap back to 直解
        string normalized = ExplainStrategy.Normalize(strategy);
        _sessionExplainStrategy = normalized;
        _settings.ExplainStrategy = normalized;
        if (!string.IsNullOrWhiteSpace(agentId))
        {
            _sessionAgentId = agentId;
            _settings.ActiveAgentId = agentId;
        }
        _settings.Normalize();
        SaveQuietly();
        var eff = EffectiveUiSettings();
        Capsule.SetExplainAgents(eff.ExplainStrategy, eff.ActiveAgentId, eff.Agents);
        Reader.ApplySettings(eff);
        if (forceRun && !_readingFocused && !string.IsNullOrWhiteSpace(_selectedText))
            _ = RequestAsync(TranslateMode.Explain, null, forceRefresh: true);
    }

    private void OpenSettingsTab(string tab)
    {
        OpenSettings();
        if (tab == "agent") _settingsWin?.SelectAgentTab();
        else if (tab == "trig") _settingsWin?.SelectTriggerTab();
    }

    private void OpenReader()
    {
        bool hidden = !Reader.IsVisible;
        ShowReader();
        if (hidden) Win32Native.Place(Reader, _anchor);
        Reader.Activate();
    }

    private void ShowReader()
    {
        bool hidden = !Reader.IsVisible;
        if (hidden && Reader.WindowState != WindowState.Normal) Reader.WindowState = WindowState.Normal;
        _popupOutsidePress = false;
        _popupLifetime.Start(Win32Native.GetForegroundWindow());
        _popupActionAt = _inputObserver?.Sequence ?? 0;
        Reader.Show();
        if (hidden) Win32Native.RestoreFloating(Reader);
    }

    private void OpenSettings()
    {
        if (_settingsWin is not null) { _settingsWin.Activate(); return; }
        _settingsWin = new SettingsWindow(_settings, next =>
        {
            next.OrbX = _settings.OrbX; next.OrbY = _settings.OrbY;
            next.SpeechVoice = _settings.SpeechVoice; next.SpeechRate = _settings.SpeechRate;
            bool keysChanged = next.SelectionKey != _settings.SelectionKey || next.ClipboardKey != _settings.ClipboardKey || next.OcrKey != _settings.OcrKey;
            bool modeChanged = next.Mode != _settings.Mode;
            bool explainDefaultChanged = next.ExplainStrategy != _settings.ExplainStrategy || !string.Equals(next.ActiveAgentId, _settings.ActiveAgentId, StringComparison.OrdinalIgnoreCase);
            SettingsStore.Save(next, _settingsPath);
            _settings = next;
            if (explainDefaultChanged)
            {
                _sessionExplainStrategy = ExplainStrategy.Normalize(_settings.ExplainStrategy);
                _sessionAgentId = _settings.ActiveAgentId;
            }
            if (WpfApplication.Current is not null) ThemeManager.Apply(WpfApplication.Current, _settings.UiTheme);
            ApplyUiState();
            if (modeChanged) _clipboardWatch.Reset(Win32Native.GetClipboardSequenceNumber());
            UpdateResident();
            UpdateTray();
            if (keysChanged)
            {
                RegisterHotkeys(false);
                if (_hotkeys is not null)
                    _settingsWin?.ShowHotkeyStatus(_hotkeys.Notice.Length > 0 ? _hotkeys.Notice : $"● 当前生效：{_hotkeys.SelectionLabel}（取词） / {_hotkeys.ClipboardLabel}（剪贴板） / {_hotkeys.OcrLabel}（识字）");
            }
            _termBook?.UpdateSettings(_settings);
        });
        _settingsWin.WebLoginRequested += OpenWebsite;
        _settingsWin.WebChecker = () => EnsureWeb().CheckConnectionAsync();
        if (_webWin is not null) _settingsWin.ShowWebsiteState(_webWin.Connection);
        if (_hotkeys is not null)
            _settingsWin.ShowHotkeyStatus(_hotkeys.Notice.Length > 0 ? _hotkeys.Notice : $"● 当前生效：{_hotkeys.SelectionLabel}（取词） / {_hotkeys.ClipboardLabel}（剪贴板） / {_hotkeys.OcrLabel}（识字）");
        _settingsWin.Closed += (_, _) => _settingsWin = null;
        _settingsWin.Show(); _settingsWin.Activate();
    }

    private DeepSeekWebHostWindow EnsureWeb()
    {
        if (_webWin is null)
        {
            _webWin = new DeepSeekWebHostWindow();
            _webWin.ConnectionChanged += st => _settingsWin?.ShowWebsiteState(st);
        }
        return _webWin;
    }

    private void OpenWebsite()
    {
        var w = EnsureWeb();
        w.Show(); w.WindowState = WindowState.Normal; w.Activate();
    }

    private void OpenTerms()
    {
        if (_termBook is not null) { _termBook.Refresh(null); _termBook.Activate(); return; }
        _termBook = new TermBookWindow(_terms, _settings);
        _termBook.OpenInReaderRequested += e =>
        {
            LeaveReading(); CancelRequest();
            _selectedText = e.Term; _selectedImage = null; ClearConv();
            Reader.SetSource(e.Term); Reader.SelectMode(TranslateMode.Explain);
            Reader.SetAnswer(e.Explanation); Reader.SetBusy(false, "术语收藏 · 本地");
            OpenReader();
        };
        _termBook.Closed += (_, _) => _termBook = null;
        _termBook.Show(); _termBook.Activate();
    }

    private void CollectTerm()
    {
        if (_termEditor is not null) { _termEditor.Activate(); return; }
        var existing = _terms.Search(_selectedText).FirstOrDefault(e => string.Equals(e.Term, _selectedText.Trim(), StringComparison.OrdinalIgnoreCase));
        var draft = existing ?? new TermEntry { Term = _selectedText.Length > 200 ? "" : _selectedText, Explanation = Reader.AnswerText, Context = _selectedText };
        _termEditor = new TermEditorWindow(_terms, draft);
        _termEditor.Saved += saved => { _termBook?.Refresh(saved.Id); Reader.SetBusy(false, "已收藏术语 · " + saved.Term); };
        _termEditor.Closed += (_, _) => _termEditor = null;
        _termEditor.Show(); _termEditor.Activate();
    }

    private void ShowTermPeek(TermEntry entry)
    {
        _termPeek?.Close();
        _termPeek = new TermPeekWindow(entry, _settings);
        _termPeek.BookRequested += OpenTerms;
        _termPeek.Closed += (_, _) => _termPeek = null;
        _termPeek.Show(); Win32Native.Place(_termPeek, Win32Native.Cursor()); _termPeek.Activate();
    }

    // Polling & Input
    private void OnPoll(object? sender, EventArgs e)
    {
        if (_disposed) return;
        PollClipboard();
        bool anyVisible = Capsule.IsVisible || Reader.IsVisible || _previewWin is not null;
        bool captureActive = _settings.Enabled && _settings.Mode is not ("companion" or "clipboard") && _settingsWin is null && _ocrWin is null && !_ocrStarting && !Orb.Interacting;
        if (!anyVisible && !captureActive) { _pendingAt = 0; _mouseDown = _shiftDown = false; return; }

        bool left = Win32Native.Down(1), shift = Win32Native.Down(0x10);
        var pt = Win32Native.Cursor();
        var fg = Win32Native.GetForegroundWindow();
        bool external = captureActive && !Win32Native.IsOwnWindow(fg) && !Win32Native.IsOwnWindow(Win32Native.RootAt(pt));
        bool mouseRel = _gestures.Mouse(left, fg, external), shiftRel = _gestures.Shift(shift, fg, external);

        UpdateCapsuleVisibility();
        UpdateReaderVisibility();

        bool esc = Win32Native.Down(0x1B);
        bool previewEsc = HandlePreviewEscape(esc);
        if (esc && !previewEsc && (Capsule.IsVisible || Reader.IsVisible)) Dismiss();

        if (!captureActive) { _mouseDown = left; _shiftDown = shift; _pendingAt = 0; return; }
        if (left && !_mouseDown) { _downPt = pt; if (external) { _selVersion++; _pendingAt = 0; if (!Reader.Pinned) HandleReaderAction(2, pt); } }
        if (mouseRel && ((pt - _downPt).Length > 3 || (_clock.ElapsedMilliseconds - _lastUpTime < 500 && (pt - _lastUpPt).Length < 7) || shift)) ScheduleProbe(fg, pt, _downPt, preferPointer: true);
        if (mouseRel) { _lastUpTime = _clock.ElapsedMilliseconds; _lastUpPt = pt; }
        if (shiftRel) ScheduleProbe(fg, pt, pt, preferPointer: false);
        _mouseDown = left; _shiftDown = shift;
        if (_pendingAt > 0 && _clock.ElapsedMilliseconds >= _pendingAt && !left)
        {
            var h = _pendingHwnd; var p = _pendingPt; var down = _pendingDownPt; bool prefPtr = _pendingPreferPointer; int v = _pendingVer; _pendingAt = 0;
            _ = ProbeSelectionAsync(h, p, down, prefPtr, v);
        }
    }

    private void PrepareSourceText(string raw, bool applyPdfHeal)
    {
        _rawSelectedText = (raw ?? "").Trim();
        if (applyPdfHeal && _settings.HealPdfLineBreaks)
        {
            var healed = PdfTextHealer.Heal(_rawSelectedText);
            _selectedText = healed.Text;
            _sourceHealedPdf = healed.WasHealed;
        }
        else
        {
            _selectedText = _rawSelectedText;
            _sourceHealedPdf = false;
        }
    }

    private void ToggleRawSource()
    {
        if (string.IsNullOrWhiteSpace(_rawSelectedText) || _rawSelectedText == _selectedText && !_sourceHealedPdf) return;
        if (_sourceHealedPdf)
        {
            _selectedText = _rawSelectedText;
            _sourceHealedPdf = false;
        }
        else
        {
            var healed = PdfTextHealer.Heal(_rawSelectedText);
            _selectedText = healed.Text;
            _sourceHealedPdf = healed.WasHealed;
        }
        Reader.SetSource(_selectedText, _sourceHealedPdf);
        _ = RequestAsync(Reader.CurrentMode, null);
    }

    private void OpenQuickCompose()
    {
        LeaveReading();
        _selVersion++; _pendingAt = 0; CancelOcr(); CancelRequest(); Capsule.Hide();
        _selectedText = ""; _rawSelectedText = ""; _sourceHealedPdf = false;
        _selectedImage = null; _replaceTargetHwnd = IntPtr.Zero;
        ClearConv();
        _anchor = Win32Native.Cursor();
        Reader.EnterQuickCompose();
        ShowReader();
        Win32Native.Place(Reader, _anchor);
        Reader.Activate();
    }

    private async Task HandleOrbDroppedTextAsync(string text)
    {
        _selVersion++; _pendingAt = 0; CancelOcr(); HideCapsule();
        string trimmed = text.Trim();
        if (trimmed.Length == 0) return;
        if (trimmed.Length > 6000) { ShowNotice("拖入文字超过 6000 字符，请分段拖入。", Win32Native.Cursor()); return; }
        _replaceTargetHwnd = IntPtr.Zero;
        PrepareSourceText(trimmed, true);
        _selectedImage = null;
        _anchor = Win32Native.Cursor();
        ClearConv();
        _selectionPolicy.Clear();
        await RequestAsync(TranslateMode.Translate, null);
    }

    private void HandleOrbDroppedImages(WpfDataObject data)
    {
        try
        {
            var imgs = DecodeImages(data);
            if (imgs.Count == 1) _ = SubmitOcrImageAsync(imgs[0]);
            else if (imgs.Count > 1) ShowImagePreview(imgs);
        }
        catch (Exception e) { ShowNotice("图片解析失败：" + e.Message, Win32Native.Cursor()); }
    }

    private async Task ReplaceSelectionAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var target = _replaceTargetHwnd;
        Reader.Hide();
        bool ok = await Win32Native.ReplaceSelectionInWindowAsync(target, text);
        if (ok)
        {
            Orb.SetStatus("success", "已回写替换", 2600);
        }
        else
        {
            Orb.SetStatus("waiting", "已复制到剪贴板", 3000);
            ShowReader();
            Reader.SetBusy(false, "原窗口未响应回写 · 已复制到剪贴板");
        }
    }

    private void PollClipboard()
    {
        if (_settings.Mode != "clipboard") return;
        uint seq = Win32Native.GetClipboardSequenceNumber();
        bool active = !_disposed && _settings.Enabled && _settingsWin is null && _ocrWin is null && !_ocrStarting && !Orb.Interacting;
        if (!_clipboardWatch.ShouldRead(seq, _clock.ElapsedMilliseconds, active, Win32Native.IsOwnWindow(Win32Native.GetClipboardOwner()))) return;
        string text = "";
        try { if (WpfClipboard.ContainsText()) text = WpfClipboard.GetText(); } catch { return; }
        var action = _clipboardWatch.Accept(text);
        if (action == SelectionAction.TooLong) ShowNotice("剪贴板文字超过 6000 字符，请分段复制。", Win32Native.Cursor());
        else if (action == SelectionAction.Translate) { _replaceTargetHwnd = IntPtr.Zero; PrepareSourceText(text, true); _selectedImage = null; _anchor = Win32Native.Cursor(); ClearConv(); _ = RequestAsync(TranslateMode.Translate, null); }
    }

    private void ScheduleProbe(IntPtr hwnd, WpfPoint pt, WpfPoint downPt, bool preferPointer)
    {
        _pendingHwnd = hwnd; _pendingPt = pt; _pendingDownPt = downPt; _pendingPreferPointer = preferPointer; _pendingVer = ++_selVersion;
        _pendingAt = _clock.ElapsedMilliseconds + (_settings.Mode == "auto" ? _settings.AutoDelay : 160);
    }

    private async Task ProbeSelectionAsync(IntPtr hwnd, WpfPoint pt, WpfPoint downPt, bool preferPointer, int ver)
    {
        var result = await SelectionReader.ReadAsync(hwnd, pt, downPt, preferPointer);
        if (_disposed || ver != _selVersion || Win32Native.GetForegroundWindow() != hwnd) return;
        if (result.Password) { _selectionPolicy.Clear(); HideCapsule(); return; }
        string text = result.Text;
        if (text.Length == 0 && CopyFallbackPolicy.Allows(_settings, Win32Native.ProcessName(hwnd)))
        {
            uint stamp = Win32Native.InputStamp();
            try { text = await Win32Native.TryCopySelectionAsync(hwnd); } catch { return; }
            if (_disposed || ver != _selVersion || Win32Native.GetForegroundWindow() != hwnd || Win32Native.InputStamp() != stamp) return;
        }
        await AcceptSelectionAsync(text, pt, hwnd);
    }

    private async Task AcceptSelectionAsync(string text, WpfPoint pt, IntPtr owner)
    {
        var action = _selectionPolicy.Observe(text, _settings.Mode);
        if (action == SelectionAction.Ignore) return;
        if (action == SelectionAction.TooLong) { ShowNotice("选中文字超过 6000 字符，请缩小选区。", pt); return; }
        _replaceTargetHwnd = owner;
        PrepareSourceText(text, true); _selectedImage = null; _anchor = pt; ClearConv();
        if (action == SelectionAction.Translate) await RequestAsync(TranslateMode.Translate, null);
        else
        {
            _chipOwner = owner;
            _chipLifetime.Start(_clock.ElapsedMilliseconds);
            _chipActionAt = _inputObserver?.Sequence ?? 0;
            Capsule.Show();
            Win32Native.Place(Capsule, pt);
            Orb.SetStatus("waiting", "选好了", 0);
        }
    }

    private async Task ShortcutSelectionAsync()
    {
        int ver = ++_selVersion; _pendingAt = 0;
        var fg = Win32Native.GetForegroundWindow(); var pt = Win32Native.Cursor();
        CancelOcr(); HideCapsule();
        if (Win32Native.IsOwnWindow(fg)) return;
        var res = await SelectionReader.ReadAsync(fg, pt, null, preferPointer: false);
        if (_disposed || ver != _selVersion || Win32Native.GetForegroundWindow() != fg || res.Password) return;
        string text = res.Text;
        if (text.Length == 0) { try { text = await Win32Native.TryCopySelectionAsync(fg); } catch (Exception e) { ShowNotice(e.Message, pt); return; } }
        if (_disposed || ver != _selVersion) return;
        if (text.Length == 0) { ShowNotice("未能读取当前选区，可先 Ctrl+C 后按剪贴板快捷键，或用屏幕识字。", pt); return; }
        _replaceTargetHwnd = fg;
        PrepareSourceText(text, true); _selectedImage = null; _anchor = pt; ClearConv(); _selectionPolicy.Clear();
        await RequestAsync(TranslateMode.Translate, null);
    }

    private async Task ClipboardRequestAsync()
    {
        _selVersion++; _pendingAt = 0; CancelOcr(); HideCapsule();
        string text = "";
        try { if (WpfClipboard.ContainsText()) text = WpfClipboard.GetText().Trim(); } catch { }
        if (text.Length == 0) { ShowNotice("剪贴板中没有文字，请先复制后再按快捷键。", Win32Native.Cursor()); return; }
        if (text.Length > 6000) { ShowNotice("剪贴板文字超过 6000 字符，请分段复制。", Win32Native.Cursor()); return; }
        _replaceTargetHwnd = IntPtr.Zero;
        PrepareSourceText(text, true); _selectedImage = null; _anchor = Win32Native.Cursor(); ClearConv(); _selectionPolicy.Clear();
        await RequestAsync(TranslateMode.Translate, null);
    }

    private void HandleCapsuleAction(int kind, WpfPoint pt) { if (!Capsule.IsVisible) return; if (kind == 2 && Win32Native.Bounds(Capsule).Contains(pt)) return; HideCapsule(); }

    private void HandleReaderAction(int kind, WpfPoint pt)
    {
        if (_disposed || kind != 2 || !Reader.IsVisible || Reader.Pinned || Reader.SpeechMenuOpen || Win32Native.IsOwnWindow(Win32Native.RootAt(pt))) return;
        if (Win32Native.Down(1)) { _popupOutsidePress = true; return; }
        Dismiss();
    }

    private void UpdateCapsuleVisibility()
    {
        if (!Capsule.IsVisible) return;
        if (Capsule.Interacting) { _chipLifetime.Start(_clock.ElapsedMilliseconds); return; }
        var pt = Win32Native.Cursor();
        var b = Capsule.HoverBounds; b.Inflate(8, 8);
        bool near = b.Contains(pt), far = !near && (pt - _anchor).Length > 160;
        if (_chipLifetime.ShouldHide(_clock.ElapsedMilliseconds, near, far, Win32Native.GetForegroundWindow() != _chipOwner, false)) HideCapsule();
    }

    private void UpdateReaderVisibility()
    {
        if (_disposed || !Reader.IsVisible || Reader.SpeechMenuOpen || Win32Native.Down(1)) return;
        var fg = Win32Native.GetForegroundWindow();
        if (_popupOutsidePress) { _popupOutsidePress = false; if (Win32Native.IsOwnWindow(Win32Native.RootAt(Win32Native.Cursor()))) return; if (!Reader.Pinned) { Dismiss(); return; } }
        if (_popupLifetime.ShouldHide(fg, Win32Native.IsOwnWindow(fg), Reader.Pinned)) Dismiss();
    }

    private void HideCapsule() { Capsule.Hide(); _selectionPolicy.Clear(); if (_reqCts is null) Orb.SetStatus("idle", IdleCaption, 0); }

    private void ClearConv() { _conversation.Clear(); _activeConv = null; LeaveReading(); }

    private void SetConversation(CachedResult r)
    {
        ClearConv(); _activeConv = r;
        _conversation.Add(new() { ["role"] = "system", ["content"] = r.SystemPrompt + "\n继续回答用户对选中文字的追问。" });
        _conversation.Add(new() { ["role"] = "user", ["content"] = r.Source });
        _conversation.Add(new() { ["role"] = "assistant", ["content"] = r.Answer });
        foreach (var t in r.Turns) { _conversation.Add(new() { ["role"] = "user", ["content"] = t.Question }); _conversation.Add(new() { ["role"] = "assistant", ["content"] = t.Answer }); }
    }

    private void RestoreRecent(CachedResult r)
    {
        LeaveReading(); _readingRetry = false; Reader.SetRecovery(false, false);
        _selVersion++; _pendingAt = 0; CancelRequest();
        _selectedText = r.Source; _selectedImage = null; SetConversation(r); Capsule.Hide();
        Reader.ClearReasoning();
        Reader.SetSources(r.Sources);
        if (!string.IsNullOrWhiteSpace(r.TraceSummary)) Reader.FinishActivitySummary(r.TraceSummary);
        Reader.SetSource(r.Source); Reader.SelectMode(r.Mode); Reader.SetAnswer(r.Transcript());
        Reader.SetBusy(false, $"本地缓存 · {r.Model}");
        Orb.SetStatus("success", "已打开历史", 2500);
        OpenReader();
    }

    // Core AI Request & Streaming
    private async Task RequestAsync(string mode, string? question, bool forceRefresh = false)
    {
        LeaveReading(); _readingRetry = false;
        if (string.IsNullOrWhiteSpace(_selectedText)) return;
        _retryMode = mode; _retryQuestion = question; _retrySource = _selectedText;
        Reader.SetRecovery(false, false);

        var snap = EffectiveUiSettings();
        snap.TransientImage = _selectedImage?.Clone();
        snap.TransientReading = null;
        if (snap.TransientImage is not null && snap.Service != "web") snap.Model = snap.VisionModel;

        string termRef = mode != TranslateMode.Followup && snap.TransientImage is null && snap.UseTermPreferences
            ? _terms.BuildReference(_selectedText) : "";

        bool hidden = !Reader.IsVisible;
        if (mode != TranslateMode.Followup)
        {
            Reader.ClearReasoning();
            Reader.ClearSources();
            Reader.SelectMode(mode);
            Reader.SetSource(_selectedText, _sourceHealedPdf);
            Reader.SetCanReplace(Win32Native.CanReplaceTarget(_replaceTargetHwnd));
            if (snap.TransientImage is not null) Reader.SetImage(snap.TransientImage);
        }
        Capsule.Hide();

        bool isLiveExplain = mode == TranslateMode.Explain && snap.TransientImage is null
            && ExplainStrategy.Normalize(snap.ExplainStrategy) is ExplainStrategy.Search or ExplainStrategy.Agent;

        if (!forceRefresh && !isLiveExplain && mode != TranslateMode.Followup && _history.TryGet(snap, _selectedText, mode, out var cached, termRef) && cached is not null)
        {
            CancelRequest(); SetConversation(cached);
            Reader.SetSources(cached.Sources);
            if (!string.IsNullOrWhiteSpace(cached.TraceSummary)) Reader.FinishActivitySummary(cached.TraceSummary);
            Reader.SetAnswer(cached.Transcript());
            Reader.SetBusy(false, $"本地缓存 · {LanguageEngine.DirectionMeta(snap, _selectedText, mode)}");
            ShowReader(); if (hidden) Win32Native.Place(Reader, _anchor);
            Orb.SetStatus("success", "已从缓存读取", 2500);
            return;
        }

        string input = mode == TranslateMode.Followup ? (question ?? "") : _selectedText;
        string header = mode == TranslateMode.Followup ? Reader.AnswerText + $"\n\n---\n\n### 追问\n\n{question}\n\n" : "";
        List<Dictionary<string, string>>? histCopy = mode == TranslateMode.Followup
            ? _conversation.Select(m => new Dictionary<string, string>(m)).ToList() : null;

        string busyHint = mode == TranslateMode.Followup
            ? "思考中…"
            : isLiveExplain
                ? (snap.ExplainStrategy == ExplainStrategy.Agent ? $"正在派发给「{snap.ResolveActiveAgent().Name}」…" : "正在联网检索与查证…")
                : "连接中…";
        Reader.SetAnswer(header + busyHint);
        Reader.SetBusy(true, $"{PromptEngine.ProviderCaption(snap)} · {(isLiveExplain ? LanguageEngine.DirectionMeta(snap, _selectedText, mode) : "生成中…")}");
        ShowReader(); if (hidden) Win32Native.Place(Reader, _anchor);
        Orb.SetStatus("thinking", mode == TranslateMode.Polish ? "润色中" : isLiveExplain ? "查证中" : "翻译中", 0);

        var liveSources = new List<SearchSource>();
        int traceCount = 0;

        await StreamToReaderAsync(
            new AiRequest(snap, input, mode, histCopy, termRef, q => _terms.BuildReference(q)),
            id => !_disposed && _generation.IsCurrent(id),
            header,
            liveSources,
            () => traceCount++,
            (answer, sec) =>
            {
                string summary = BuildTraceSummary(snap, mode, traceCount, liveSources.Count, sec);
                if (!string.IsNullOrEmpty(summary)) Reader.FinishActivitySummary(summary);
                Reader.SetAnswer(header + answer);
                string metaTail = liveSources.Count > 0 ? $" · {liveSources.Count} 来源 · {sec:0.0}s" : $" · {sec:0.0}s";
                Reader.SetBusy(false, $"{PromptEngine.ProviderCaption(snap)} · {LanguageEngine.DirectionMeta(snap, _selectedText, mode)}{metaTail}");
                Reader.SetVisualState("success");
                if (mode == TranslateMode.Followup)
                {
                    _conversation.Add(new() { ["role"] = "user", ["content"] = question ?? "" });
                    _conversation.Add(new() { ["role"] = "assistant", ["content"] = answer });
                    _history.AppendFollowup(_activeConv, question ?? "", answer);
                }
                else
                {
                    var stored = _history.Store(snap, _selectedText, mode, answer, termRef, liveSources, summary);
                    if (stored is not null) SetConversation(stored);
                }
                Reader.SetRecent(_history.Recent);
                Orb.SetStatus("success", "已完成", 4000);
            },
            () => { Reader.FinishStoppedActivity("已取消", false); Reader.SetBusy(false, "已取消"); },
            (partial, err) =>
            {
                if (mode == TranslateMode.Followup) Reader.RestoreFollowText(question ?? "");
                Reader.FinishStoppedActivity("未完成", true);
                Reader.SetAnswer(header + (partial.Length > 0 ? partial + "\n\n" : "") + "请求未完成：" + err);
                Reader.SetBusy(false, "未完成 · 可重试");
                Reader.SetRecovery(true, snap.Service == "web");
                Orb.SetStatus("error", "未完成", 4000);
            });
    }

    private static string BuildTraceSummary(AppSettings s, string mode, int traceCount, int sourceCount, double sec)
    {
        if (mode != TranslateMode.Explain || (traceCount == 0 && sourceCount == 0)) return "";
        string strat = ExplainStrategy.Normalize(s.ExplainStrategy);
        string srcPart = sourceCount > 0 ? $" · {sourceCount} 条来源" : "";
        if (strat == ExplainStrategy.Agent)
            return $"{s.ResolveActiveAgent().Name}已完成{srcPart} · {sec:0.0}s";
        if (strat == ExplainStrategy.Search)
            return $"已联网查证{srcPart} · {sec:0.0}s";
        return "";
    }

    private IAsyncEnumerable<AiStreamChunk> ResolveStream(AiRequest req, CancellationToken ct)
    {
        if (req.Mode == TranslateMode.Explain && req.Settings.TransientImage is null && req.Settings.TransientReading is null)
        {
            string strat = ExplainStrategy.Normalize(req.Settings.ExplainStrategy);
            if (strat == ExplainStrategy.Agent)
            {
                var agent = req.Settings.ResolveActiveAgent();
                if (agent.Kind == AgentKind.BuiltIn && req.Settings.Service == "web")
                {
                    var webSnap = req.Settings.Clone();
                    webSnap.ExplainStrategy = ExplainStrategy.Search;
                    if (!string.IsNullOrWhiteSpace(agent.SystemPrompt)) webSnap.ExplainPrompt = agent.SystemPrompt;
                    return EnsureWeb().StreamAsync(req with { Settings = webSnap }, ct);
                }
                return _agentDispatcher.StreamAsync(req, agent, ct);
            }
            if (strat == ExplainStrategy.Search && req.Settings.Service != "web")
                return _explainRunner.StreamAsync(req, null, ct);
        }
        return req.Settings.Service == "web"
            ? EnsureWeb().StreamAsync(req, ct)
            : _api.StreamAsync(req, ct);
    }

    private async Task StreamToReaderAsync(AiRequest req, Func<int, bool> isCurrent, string? prefix, List<SearchSource>? liveSources, Action? onTrace, Action<string, double> onDone, Action onCancel, Action<string, string> onError)
    {
        CancelRequest();
        int id = _generation.Next();
        var cts = new CancellationTokenSource();
        _reqCts = cts;
        var sw = Stopwatch.StartNew();
        var acc = new StringBuilder();
        var pending = new StringBuilder();
        var rPending = new StringBuilder();
        long lastFlush = 0, lastRFlush = 0;
        bool reasoningStarted = false, reasoningCollapsed = false;

        try
        {
            var stream = ResolveStream(req, cts.Token);

            await foreach (AiStreamChunk chunk in stream.ConfigureAwait(true))
            {
                if (!isCurrent(id)) break;
                if (chunk.Kind == StreamKind.Trace && chunk.Trace is not null)
                {
                    reasoningStarted = true;
                    onTrace?.Invoke();
                    Reader.UpsertTraceStep(chunk.Trace, sw.Elapsed.TotalSeconds);
                    if (chunk.Trace.State == "running")
                        Orb.SetStatus("thinking", chunk.Trace.Label.Length > 8 ? chunk.Trace.Label[..8] : chunk.Trace.Label, 0);
                    continue;
                }
                if (chunk.Kind == StreamKind.Source && chunk.Source is not null)
                {
                    if (liveSources is not null && (string.IsNullOrEmpty(chunk.Source.Url) || !liveSources.Any(s => string.Equals(s.Url, chunk.Source.Url, StringComparison.OrdinalIgnoreCase))))
                        liveSources.Add(chunk.Source);
                    Reader.AddSource(chunk.Source);
                    continue;
                }
                if (chunk.Kind == StreamKind.Reasoning)
                {
                    if (!reasoningStarted)
                    {
                        reasoningStarted = true;
                        Orb.SetStatus("thinking", "深度思考中", 0);
                    }
                    rPending.Append(chunk.Delta);
                    if (sw.ElapsedMilliseconds - lastRFlush >= 65)
                    {
                        Reader.AppendReasoning(rPending.ToString(), sw.Elapsed.TotalSeconds);
                        rPending.Clear();
                        lastRFlush = sw.ElapsedMilliseconds;
                    }
                    continue;
                }

                if (rPending.Length > 0)
                {
                    Reader.AppendReasoning(rPending.ToString(), sw.Elapsed.TotalSeconds);
                    rPending.Clear();
                }
                if (reasoningStarted && !reasoningCollapsed)
                {
                    reasoningCollapsed = true;
                    Reader.CollapseReasoning(sw.Elapsed.TotalSeconds);
                }
                if (acc.Length == 0)
                {
                    Reader.SetAnswer(prefix ?? "");
                    Orb.SetStatus("working", req.Mode == TranslateMode.Polish ? "润色中" : "书写中", 0);
                }
                acc.Append(chunk.Delta);
                pending.Append(chunk.Delta);
                if (sw.ElapsedMilliseconds - lastFlush >= 65)
                {
                    Reader.AppendAnswer(pending.ToString());
                    pending.Clear();
                    lastFlush = sw.ElapsedMilliseconds;
                }
            }
            if (!isCurrent(id)) return;
            if (rPending.Length > 0) Reader.AppendReasoning(rPending.ToString(), sw.Elapsed.TotalSeconds);
            if (reasoningStarted && !reasoningCollapsed) Reader.CollapseReasoning(sw.Elapsed.TotalSeconds);
            if (pending.Length > 0) Reader.AppendAnswer(pending.ToString());
            onDone(acc.ToString(), sw.Elapsed.TotalSeconds);
        }
        catch (OperationCanceledException) { if (isCurrent(id)) onCancel(); }
        catch (Exception ex) { if (isCurrent(id)) onError(acc.ToString(), ex is System.Net.Http.HttpRequestException ? "无法连接 API，请检查网络或代理。" : ex.Message); }
        finally { if (_reqCts == cts) _reqCts = null; cts.Dispose(); }
    }

    // Multi-Material Reading
    private void LeaveReading() { _readingFocused = false; Reader.SetReadingSession(null); }
    private void PrepareQuickReading() { if (!_readingFocused && ReadingIsSaved) _reading = new ReadingStore(); _readingFocused = true; }
    private void JoinReadingCurrent() { if (_selectedImage is not null) JoinReadingImage(_selectedImage); else if (!string.IsNullOrWhiteSpace(_selectedText)) JoinReadingText(_selectedText); else OpenReadingManager(); }
    private void JoinReadingText(string text) => MutateReading(() => { PrepareQuickReading(); _reading.AddText(text); }, "已加入文字 · 输入问题后发送");
    private void JoinReadingImage(ImagePayload img) => MutateReading(() => { PrepareQuickReading(); _reading.AddImage(img); }, "已加入图片 · 输入问题后发送");

    private void MutateReading(Action change, string msg)
    {
        var prev = _reading; bool prevF = _readingFocused;
        try
        {
            int before = _reading.Version;
            change();
            bool changed = before != _reading.Version || prev != _reading || (!prevF && _readingFocused);
            if (changed) { _readingConv = null; ClosePreview(); _selVersion++; _pendingAt = 0; CancelRequest(); _readingRetry = false; Reader.SetRecovery(false, false); ShowReadingState(); }
            else { Capsule.Hide(); ShowReader(); }
            RefreshReadingUi();
            if (_reqCts is null) Reader.SetBusy(false, msg);
        }
        catch (Exception e) { _reading = prev; _readingFocused = prevF; Reader.SetBusy(false, e.Message); _previewWin?.SetNotice(e.Message); _readingWin?.SetNotice(e.Message); }
    }

    private void ShowReadingState()
    {
        if (_reqCts is not null) { ShowReader(); return; }
        _readingFocused = true;
        var act = _reading.Active;
        _readingRetry = act is { Turns.Count: > 0 };
        _readingQuestion = _readingRetry ? act!.Turns[^1].Question : "";
        Reader.SetSource(ReadingIsSaved && act is not null ? act.Title : "多材料阅读提问");
        Reader.SetReadingSession(act);
        Reader.SelectMode(TranslateMode.Explain);
        Reader.SetRecovery(false, false);
        Reader.SetAnswer(act is { Turns.Count: > 0 } ? ReadingNames.Transcript(act) : "添加要一起分析的文字或图片，然后在下方直接提问。");
        Reader.SetBusy(false, "多材料模式 · 输入问题后发送");
        Capsule.Hide(); OpenReader();
    }

    private void RefreshReadingUi()
    {
        Reader.SetReadingSession(_readingFocused ? _reading.Active : null);
        if (_readingWin is not null)
        {
            var a = _reading.Active;
            string sug = a is null ? "图文专题" : a.Turns.Count > 0 ? a.Turns[0].Question : a.Materials.FirstOrDefault(m => m.Text is not null)?.Text ?? "图文专题";
            sug = sug.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (sug.Length > 28) sug = sug[..28];
            _readingWin.Bind(a, _savedReading.Sessions, ReadingIsSaved, sug);
        }
    }

    private void OpenReadingManager()
    {
        if (!_readingFocused) { _selVersion++; _pendingAt = 0; CancelRequest(); _reading = new ReadingStore(); _readingConv = null; _readingFocused = true; }
        if (_readingWin is not null) { ShowReadingState(); RefreshReadingUi(); _readingWin.Activate(); return; }
        ShowReadingState();
        _readingWin = new ReadingMaterialsWindow();
        _readingWin.AddTextRequested += JoinReadingCurrent;
        _readingWin.AddFileRequested += ChooseReadingFile;
        _readingWin.AddClipboardRequested += ImportReadingClipboard;
        _readingWin.RemoveMaterialRequested += id => MutateReading(() => _reading.Remove(id), "已移除材料");
        _readingWin.ClearRequested += () => MutateReading(_reading.Clear, "已清空材料");
        _readingWin.NewQuestionRequested += () => MutateReading(() => { _reading = new ReadingStore(); _readingFocused = true; }, "已新建提问");
        _readingWin.SaveTopicRequested += title =>
        {
            try
            {
                if (!ReadingIsSaved) { _savedReading.Import(_reading.Active, title); _reading = _savedReading; _readingFocused = true; }
                else _reading.Rename(title);
                RefreshReadingUi(); _readingWin?.SetNotice("已保存为加密专题。");
            }
            catch (Exception e) { _readingWin?.SetNotice(e.Message); }
        };
        _readingWin.SwitchTopicRequested += id => MutateReading(() => { _savedReading.Activate(id); _reading = _savedReading; _readingFocused = true; }, "已打开专题");
        _readingWin.ReturnReaderRequested += ShowReadingState;
        _readingWin.FilesDropped += PrepareReadingData;
        _readingWin.Closed += (_, _) => _readingWin = null;
        RefreshReadingUi();
        _readingWin.Show(); _readingWin.Activate();
    }

    private void ChooseReadingFile()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp", Multiselect = true, Title = "选择图片" };
        if (d.ShowDialog(Reader) == true) PrepareReadingFiles(d.FileNames);
    }

    private void ImportReadingClipboard()
    {
        try
        {
            if (!WpfClipboard.ContainsImage()) { Reader.SetBusy(false, "剪贴板无图片"); return; }
            var bmp = WpfClipboard.GetImage();
            ShowImagePreview([ImageCodec.Encode(bmp)]);
        }
        catch (Exception e) { Reader.SetBusy(false, e.Message); }
    }

    private bool TryPasteReadingImage()
    {
        try
        {
            var data = WpfClipboard.GetDataObject();
            if (data is null) return false;
            var imgs = DecodeImages(data);
            if (imgs.Count == 0) return false;
            ShowImagePreview(imgs);
            return true;
        }
        catch { return false; }
    }

    private void PrepareReadingFiles(string[] paths)
    {
        try
        {
            if (paths.Length is 0 or > ReadingLimits.MaxImages || !paths.All(ImageCodec.IsImageFile))
                throw new ArgumentException("请选择 1–4 张 PNG/JPG/BMP 图片。");
            ShowImagePreview(paths.Select(ImageCodec.FromFile).ToList());
        }
        catch (Exception e) { Reader.SetBusy(false, e.Message); }
    }

    private void PrepareReadingData(WpfDataObject data)
    {
        try { var imgs = DecodeImages(data); if (imgs.Count > 0) ShowImagePreview(imgs); }
        catch (Exception e) { Reader.SetBusy(false, e.Message); }
    }

    private static List<ImagePayload> DecodeImages(WpfDataObject data)
    {
        if (data.GetDataPresent(WpfDataFormats.FileDrop) && data.GetData(WpfDataFormats.FileDrop) is string[] files && files.Length > 0 && files.All(ImageCodec.IsImageFile))
            return files.Take(ReadingLimits.MaxImages).Select(ImageCodec.FromFile).ToList();
        if (data.GetDataPresent(WpfDataFormats.Bitmap) && data.GetData(WpfDataFormats.Bitmap) is System.Windows.Media.Imaging.BitmapSource bmp)
            return [ImageCodec.Encode(bmp)];
        return [];
    }

    private void ShowImagePreview(List<ImagePayload> images)
    {
        if (_disposed || images.Count == 0) return;
        if (_previewWin is not null) { _previewWin.Activate(); return; }
        bool fresh = !_readingFocused;
        if (!Reader.IsVisible) OpenReader();
        _previewWin = new ReadingImagePreviewWindow(images, fresh || !ReadingIsSaved ? "本次提问" : _reading.Active?.Title ?? "专题", batch =>
        {
            MutateReading(() => { if (fresh) PrepareQuickReading(); _reading.AddImages(batch); }, "图片已加入 · 输入问题后发送");
            ClosePreview();
        })
        { Owner = Reader };
        _previewWin.EscapeCancelled += () => _readingEscHeld = true;
        _previewWin.Closed += (_, _) => _previewWin = null;
        _previewWin.Show(); Win32Native.Clamp(_previewWin); _previewWin.Activate();
    }

    private bool HandlePreviewEscape(bool down) { if (!down) { _readingEscHeld = false; return false; } if (_previewWin is not null) { _readingEscHeld = true; ClosePreview(); } return _readingEscHeld; }
    private void ClosePreview() { var v = _previewWin; _previewWin = null; v?.Close(); }

    private async Task ReadingAskAsync(string question)
    {
        question = question.Trim();
        var mat = _reading.Snapshot();
        if (mat is null || mat.Materials.Count == 0) { Reader.SetBusy(false, "请先加入材料"); return; }
        _selVersion++; _pendingAt = 0; CancelRequest(); _readingRetry = true; _readingQuestion = question;
        var snap = _settings.Clone(); snap.TransientImage = null; snap.TransientReading = mat;
        if (mat.Materials.Exists(x => x.Image is not null) && snap.Service != "web") snap.Model = snap.VisionModel;

        _readingFocused = true; Capsule.Hide();
        Reader.SetSource(ReadingIsSaved ? mat.Title : "多材料阅读提问");
        Reader.SetReadingSession(_reading.Active);
        Reader.SelectMode(TranslateMode.Explain);
        Reader.SetRecovery(false, false);
        Reader.SetAnswer("正在分析材料…");
        Reader.SetBusy(true, $"{PromptEngine.ProviderCaption(snap)} · 阅读材料中…");
        ShowReader();
        Orb.SetStatus("thinking", "分析材料", 0);

        await StreamToReaderAsync(
            new AiRequest(snap, question, TranslateMode.Reading),
            id => !_disposed && _generation.IsCurrent(id) && _reading.Version == mat.Version,
            null,
            null,
            null,
            (answer, sec) =>
            {
                _reading.Complete(question, answer);
                if (_readingConv is null || _readingConv.Turns.Count >= 6) _readingConv = _history.Store(snap, question, TranslateMode.Explain, answer);
                else _history.AppendFollowup(_readingConv, question, answer);
                Reader.SetRecent(_history.Recent);
                RefreshReadingUi();
                Reader.SetAnswer(ReadingNames.Transcript(_reading.Active!));
                Reader.SetBusy(false, $"{PromptEngine.ProviderCaption(snap)} · {sec:0.0}s");
                Orb.SetStatus("success", "已完成", 4000);
            },
            () => Reader.SetBusy(false, "已取消 · 材料仍保留"),
            (partial, err) =>
            {
                Reader.RestoreFollowText(question);
                Reader.SetAnswer((partial.Length > 0 ? partial + "\n\n" : "") + "请求未完成：" + err);
                Reader.SetBusy(false, "未完成 · 可重试");
                Reader.SetRecovery(true, snap.Service == "web");
                Orb.SetStatus("error", "未完成", 4000);
            });
    }

    // OCR
    private async Task StartOcrAsync()
    {
        bool restore = Reader.IsVisible;
        int ver = ++_selVersion; _pendingAt = 0;
        CancelOcr(); CancelRequest(); Capsule.Hide(); Reader.Hide();
        _ocrStarting = true; _ocrStartVer = ver;
        Orb.Suspend();
        OcrOverlayWindow? view = null;
        CancellationTokenSource? cts = null;
        try
        {
            await Task.Delay(140);
            if (_disposed || ver != _selVersion) return;
            var frame = ScreenFrame.CaptureAtCursor();
            cts = new CancellationTokenSource(); _ocrCts = cts;
            view = new OcrOverlayWindow(frame, _settings.Mode == "auto");
            _ocrWin = view; _ocrStarting = false; _ocrStartVer = 0;
            view.TextSubmitted += (t, m) => _ = SubmitOcrTextAsync(t, m);
            view.ImageSubmitted += img => _ = SubmitOcrImageAsync(img);
            view.ReadingTextSubmitted += JoinReadingText;
            view.ReadingImageSubmitted += JoinReadingImage;
            view.Closed += (_, _) =>
            {
                cts.Cancel();
                if (_ocrWin == view) _ocrWin = null;
                if (_ocrCts == cts) _ocrCts = null;
                cts.Dispose();
                UpdateResident();
                if (!view.WasSubmitted && restore && !_disposed && ver == _selVersion) ShowReader();
            };
            view.Show();
            var doc = await WindowsOcrService.RecognizeAsync(frame.Png, cts.Token);
            if (!_disposed && _ocrWin == view && ver == _selVersion) view.SetDocument(doc);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_disposed && ver == _selVersion) { if (view is not null && _ocrWin == view) view.SetError(ex.Message); else ShowNotice("截屏失败：" + ex.Message, Win32Native.Cursor()); } }
        finally { if (_ocrStartVer == ver) { _ocrStarting = false; _ocrStartVer = 0; UpdateResident(); } }
    }

    private async Task SubmitOcrTextAsync(string text, string mode) { _selVersion++; _pendingAt = 0; CancelRequest(); _replaceTargetHwnd = IntPtr.Zero; PrepareSourceText(text, true); _selectedImage = null; _anchor = Win32Native.Cursor(); ClearConv(); _selectionPolicy.Clear(); await RequestAsync(mode, null); }
    private async Task SubmitOcrImageAsync(ImagePayload img) { _selVersion++; _pendingAt = 0; CancelRequest(); _replaceTargetHwnd = IntPtr.Zero; _rawSelectedText = img.Label; _selectedText = img.Label; _sourceHealedPdf = false; _selectedImage = img; _anchor = Win32Native.Cursor(); ClearConv(); _selectionPolicy.Clear(); await RequestAsync(img.Action == "translate" ? TranslateMode.Translate : TranslateMode.Explain, null); }

    private void ShowNotice(string text, WpfPoint pt)
    {
        _readingRetry = false; Reader.SetRecovery(false, false); CancelRequest();
        _selectedText = ""; _selectedImage = null; ClearConv(); Capsule.Hide(); _anchor = pt;
        Reader.SetSource("大肥译"); Reader.SetAnswer(text); Reader.SetBusy(false, "提示");
        ShowReader(); Win32Native.Place(Reader, pt);
    }

    private void CancelRequest() { _generation.Cancel(); if (_reqCts is not null) { _reqCts.Cancel(); _reqCts = null; Reader.FinishStoppedActivity("已取消", false); Reader.SetBusy(false, "已取消"); } Orb.SetStatus("idle", IdleCaption, 0); }
    private void CancelOcr() { _ocrStarting = false; _ocrStartVer = 0; _ocrWin?.Close(); if (_ocrCts is not null) { _ocrCts.Cancel(); _ocrCts.Dispose(); _ocrCts = null; } UpdateResident(); }

    public void Dismiss() { ClosePreview(); _selVersion++; _pendingAt = 0; CancelOcr(); CancelRequest(); Capsule.Hide(); Reader.Hide(); _selectionPolicy.Clear(); }

    public async Task ExitAsync()
    {
        Orb.Suspend();
        if (_webWin is not null) await _webWin.CaptureAuthSessionAsync(true);
        WpfApplication.Current?.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _selVersion++;
        CancelOcr(); CancelRequest();
        _poll?.Stop();
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        _trayIcon?.Dispose();
        _inputObserver?.Dispose();
        _terms.Changed -= RefreshTerms;
        if (_hotkeySource is not null)
        {
            if (_hotkeys is not null) foreach (int id in _hotkeys.RegisteredIds) Win32Native.UnregisterHotKey(_hotkeyHwnd, id);
            _hotkeySource.Dispose();
        }
        Capsule.Hide(); Reader.DisposeSpeech(); Reader.Hide();
        Orb.Suspend(); Orb.Close();
        _settingsWin?.Close(); _webWin?.Shutdown();
        _termBook?.Close(); _termEditor?.Close(); _termPeek?.Close();
        _readingWin?.Close(); ClosePreview();
    }
}
