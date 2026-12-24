using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Platform;
using DaFeiYi.Providers;
using WpfApplication = System.Windows.Application;
using WpfBrushes = System.Windows.Media.Brushes;

namespace DaFeiYi.Desktop.Views;

public partial class SettingsWindow : Window
{
    public event Action? WebLoginRequested;
    public Func<Task<WebsiteState>>? WebChecker;
    public Func<CancellationToken, bool, Task<ReleaseCheckResult>>? UpdateChecker;

    private AppSettings _current;
    private readonly Action<AppSettings> _onApply;
    private readonly WindowsIntegration _sysIntegration;
    private readonly SearchToolkit _searchToolkit = new();
    private readonly ExternalAgentDispatcher _agentDispatcher;
    private readonly Action _onExternalThemeChanged;
    private readonly CancellationTokenSource _cts = new();
    private readonly DispatcherTimer _debounce;
    private string _selectedTheme;
    private string _selectedArtStyle;
    private string _selectedExplainStrategy;
    private string _activeAgentId;
    private List<AgentProfile> _agents;
    private string _releaseUrl = ReleaseChecker.ReleasesPage;
    private ReleaseCheckResult? _lastReleaseResult;
    private bool _busy, _checkingUpdate, _initializing = true, _pendingTextApply;

    public bool AgentTabVisible => PageAgent.Visibility == Visibility.Visible;

    public SettingsWindow(AppSettings current, Action<AppSettings> onApply, WindowsIntegration? integration = null)
    {
        InitializeComponent();
        _current = current.Clone();
        _current.Normalize();
        _onApply = onApply;
        _sysIntegration = integration ?? WindowsIntegration.Default;
        _agentDispatcher = new ExternalAgentDispatcher(new ExplainAgentRunner(_searchToolkit));
        _selectedTheme = _current.UiTheme;
        _selectedArtStyle = !_current.PaperWatermark ? "none" : _current.BackgroundTheme;
        _selectedExplainStrategy = _current.ExplainStrategy;
        _activeAgentId = _current.ActiveAgentId;
        _agents = _current.Agents.Select(a => a.Clone()).ToList();

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            _pendingTextApply = false;
            ApplyNow();
        };

        var portrait = BrandArtwork.PortraitImage;
        if (portrait is not null) BrandPortraitBrush.ImageSource = portrait;

        TopDrag.MouseLeftButtonDown += (_, e) => { if (!ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, TopDrag) && e.LeftButton == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        LeftRail.MouseLeftButtonDown += (_, e) => { if (!ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, LeftRail) && e.LeftButton == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        _onExternalThemeChanged = () =>
        {
            if (Dispatcher.HasShutdownStarted) return;
            void Refresh()
            {
                UpdateThemeCards();
                UpdateArtCards();
                UpdateExplainStrategyCards();
                RebuildAgentCards();
                UpdateTypographyPreview();
                if (_lastReleaseResult is not null) ApplyReleaseResult(_lastReleaseResult);
            }
            if (Dispatcher.CheckAccess()) Refresh();
            else Dispatcher.BeginInvoke(Refresh);
        };
        ThemeManager.ThemeChanged += _onExternalThemeChanged;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closing += (_, _) => FlushPending();
        Closed += (_, _) => { ThemeManager.ThemeChanged -= _onExternalThemeChanged; _debounce.Stop(); _cts.Cancel(); _cts.Dispose(); };

        PopulateControls();
        WireLiveAutoApply();
        _initializing = false;
        SelectTab("read");
        UpdateThemeCards();
        UpdateArtCards();
        UpdateExplainStrategyCards();
        UpdateSearchPanels();
        RebuildAgentCards();
        UpdateTypographyPreview();
        UpdateServicePanels();

        TxtHeroBadge.Text = "v" + AppMeta.ShortVersion;
        TxtCurrentVer.Text = "v" + AppMeta.Version;
        RailUpdateSub.Text = "当前 v" + AppMeta.Version;
        if (ReleaseChecker.CachedResult is { } cached) ApplyReleaseResult(cached);
        else if (!_current.AutoCheckUpdates) ShowUpdateIdle();
        Loaded += (_, _) => { if (_current.AutoCheckUpdates) _ = CheckForUpdatesAsync(false); };
    }

    public void ShowHotkeyStatus(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { HotkeyStatusPill.Visibility = Visibility.Collapsed; return; }
        TxtHotkeyStatus.Text = text;
        HotkeyStatusPill.Visibility = Visibility.Visible;
    }

    public void ShowWebsiteState(WebsiteState state) => TxtWebStatus.Text = state.Message;

    private void PopulateControls()
    {
        CmbFontFamily.ItemsSource = FontCatalog.All();
        CmbFontFamily.SelectedItem = FontCatalog.FindOrFallback(_current.ReadingFontFamily, _current.SerifReading);

        SldFontSize.Value = Math.Clamp(_current.ReadingFontSize, 12, 24);
        TxtFontSizeVal.Text = $"{(int)SldFontSize.Value} px";

        CmbLineSpacing.ItemsSource = new[] { "紧凑 (1.48)", "学术舒适 (1.72)", "宽松 (1.92)" };
        CmbLineSpacing.SelectedIndex = _current.ReadingLineSpacing < 1.56 ? 0 : _current.ReadingLineSpacing > 1.82 ? 2 : 1;

        CmbTargetLang.ItemsSource = new[] { "中↔英 智能互译", "简体中文 (→中)", "English (→英)", "日本語 (→日)" };
        CmbTargetLang.SelectedIndex = _current.TargetLanguage switch { "zh-CN" => 1, "en" => 2, "ja" => 3, _ => 0 };

        CmbPolishStyle.ItemsSource = new[] { "学术专业", "自然流畅", "简洁精炼", "礼貌得体" };
        CmbPolishStyle.SelectedIndex = _current.PolishStyle switch { "natural" => 1, "concise" => 2, "polite" => 3, _ => 0 };

        ChkTerms.IsChecked = _current.UseTermPreferences;
        ChkHealPdf.IsChecked = _current.HealPdfLineBreaks;
        TxtTranslatePrompt.Text = _current.TranslatePrompt;
        TxtExplainPrompt.Text = _current.ExplainPrompt;
        TxtPolishPrompt.Text = _current.PolishPrompt;

        RadApi.IsChecked = _current.Service != "web";
        RadWeb.IsChecked = _current.Service == "web";
        PwdApiKey.Password = _current.ApiKey;
        TxtBaseUrl.Text = _current.BaseUrl;
        CmbModel.ItemsSource = new[] { "deepseek-flash", "deepseek-v4-pro", "deepseek-chat" };
        CmbModel.Text = _current.Model;
        CmbVisionModel.ItemsSource = new[] { "deepseek-flash" };
        CmbVisionModel.Text = _current.VisionModel;
        ChkThinking.IsChecked = _current.Thinking;

        CmbSearchEngine.ItemsSource = new[]
        {
            SearchEngineKind.DisplayName(SearchEngineKind.Auto),
            SearchEngineKind.DisplayName(SearchEngineKind.Tavily),
            SearchEngineKind.DisplayName(SearchEngineKind.Brave),
            SearchEngineKind.DisplayName(SearchEngineKind.Searxng)
        };
        CmbSearchEngine.SelectedIndex = _current.SearchEngine switch
        {
            SearchEngineKind.Tavily => 1,
            SearchEngineKind.Brave => 2,
            SearchEngineKind.Searxng => 3,
            _ => 0
        };
        PwdSearchApiKey.Password = _current.SearchApiKey;
        TxtSearchBaseUrl.Text = _current.SearchBaseUrl;
        ChkSearchAcademic.IsChecked = _current.SearchIncludeAcademic;
        ChkSearchPageRead.IsChecked = _current.SearchAllowPageRead;

        RadBtn.IsChecked = _current.Mode == "button";
        RadAuto.IsChecked = _current.Mode == "auto";
        RadClip.IsChecked = _current.Mode == "clipboard";
        RadComp.IsChecked = _current.Mode == "companion";
        SldDelay.Value = _current.AutoDelay;
        TxtDelayMs.Text = $"{_current.AutoDelay} ms";

        var letters = Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).ToArray();
        CmbKeySel.ItemsSource = letters; CmbKeySel.SelectedItem = _current.SelectionKey;
        CmbKeyClip.ItemsSource = letters; CmbKeyClip.SelectedItem = _current.ClipboardKey;
        CmbKeyOcr.ItemsSource = letters; CmbKeyOcr.SelectedItem = _current.OcrKey;

        ChkCopyFallback.IsChecked = _current.CopyFallbackEnabled;
        TxtCopyApps.Text = _current.CopyApplications;
        ChkResident.IsChecked = _current.ResidentOrb;
        CmbPetSize.ItemsSource = new[] { "小巧 (144)", "标准 (176)", "大一点 (208)" };
        CmbPetSize.SelectedIndex = _current.PetSize < 160 ? 0 : _current.PetSize > 192 ? 2 : 1;
        ChkReduced.IsChecked = _current.ReducedMotion;
        ChkEdgeHide.IsChecked = _current.EdgeHide;
        ChkHideCaption.IsChecked = _current.HideIdleCaption;
        ChkAutoCheckUpdates.IsChecked = _current.AutoCheckUpdates;

        var sysState = _sysIntegration.ReadState();
        ChkAutoStart.IsChecked = sysState.AutoStart;
        ChkDesktopShortcut.IsChecked = sysState.DesktopShortcut;
        ChkStartMenuShortcut.IsChecked = sysState.StartMenuShortcut;
    }

    private void WireLiveAutoApply()
    {
        // Immediate apply for discrete controls
        CmbTargetLang.SelectionChanged += (_, _) => ApplyNow();
        CmbPolishStyle.SelectionChanged += (_, _) => ApplyNow();
        ChkTerms.Click += (_, _) => ApplyNow();
        ChkHealPdf.Click += (_, _) => ApplyNow();
        ChkThinking.Click += (_, _) => ApplyNow();
        ChkSearchAcademic.Click += (_, _) => ApplyNow();
        ChkSearchPageRead.Click += (_, _) => ApplyNow();

        RadBtn.Checked += (_, _) => ApplyNow();
        RadAuto.Checked += (_, _) => ApplyNow();
        RadClip.Checked += (_, _) => ApplyNow();
        RadComp.Checked += (_, _) =>
        {
            if (!_initializing && ChkResident.IsChecked != true) ChkResident.IsChecked = true;
            ApplyNow();
        };

        SldDelay.ValueChanged += (_, _) =>
        {
            TxtDelayMs.Text = $"{(int)SldDelay.Value} ms";
            ScheduleApply();
        };

        CmbKeySel.SelectionChanged += (_, _) => ApplyNow();
        CmbKeyClip.SelectionChanged += (_, _) => ApplyNow();
        CmbKeyOcr.SelectionChanged += (_, _) => ApplyNow();

        ChkCopyFallback.Click += (_, _) => ApplyNow();
        ChkResident.Click += (_, _) =>
        {
            if (!_initializing && ChkResident.IsChecked != true && RadComp.IsChecked == true)
                RadBtn.IsChecked = true;
            ApplyNow();
        };
        CmbPetSize.SelectionChanged += (_, _) => ApplyNow();
        ChkReduced.Click += (_, _) => ApplyNow();
        ChkEdgeHide.Click += (_, _) => ApplyNow();
        ChkHideCaption.Click += (_, _) => ApplyNow();
        ChkAutoCheckUpdates.Click += (_, _) =>
        {
            ApplyNow();
            if (ChkAutoCheckUpdates.IsChecked == true && ReleaseChecker.CachedResult is null)
                _ = CheckForUpdatesAsync(false);
        };

        // Debounced live apply for free-text / password inputs (+ immediate flush on LostFocus)
        void WireText(System.Windows.Controls.TextBox tb)
        {
            tb.TextChanged += (_, _) => ScheduleApply();
            tb.LostFocus += (_, _) => FlushPending();
        }
        WireText(TxtBaseUrl);
        WireText(TxtSearchBaseUrl);
        WireText(TxtCopyApps);
        WireText(TxtTranslatePrompt);
        WireText(TxtExplainPrompt);
        WireText(TxtPolishPrompt);

        PwdApiKey.PasswordChanged += (_, _) => ScheduleApply();
        PwdApiKey.LostFocus += (_, _) => FlushPending();
        PwdSearchApiKey.PasswordChanged += (_, _) => ScheduleApply();
        PwdSearchApiKey.LostFocus += (_, _) => FlushPending();

        CmbModel.SelectionChanged += (_, _) => ScheduleApply();
        CmbModel.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => ScheduleApply()));
        CmbModel.LostFocus += (_, _) => FlushPending();

        CmbVisionModel.SelectionChanged += (_, _) => ScheduleApply();
        CmbVisionModel.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => ScheduleApply()));
        CmbVisionModel.LostFocus += (_, _) => FlushPending();
    }

    private void ScheduleApply()
    {
        if (_initializing) return;
        _pendingTextApply = true;
        _debounce.Stop();
        _debounce.Start();
        SetFeedback("正在实时应用…", false, pending: true);
    }

    public void FlushPending()
    {
        if (_initializing || !_pendingTextApply) return;
        _debounce.Stop();
        _pendingTextApply = false;
        ApplyNow();
    }

    public bool ApplyNow()
    {
        if (_initializing) return false;
        try
        {
            var next = BuildDraft();
            _onApply(next);
            _current = next.Clone();
            SetFeedback($"已实时生效并保存 · {DateTime.Now:HH:mm:ss}", false);
            return true;
        }
        catch (Exception ex)
        {
            SetFeedback(ex.Message, true);
            return false;
        }
    }

    private string SelectedFontId => (CmbFontFamily.SelectedItem as FontChoice)?.Id ?? FontPresets.DefaultId;

    private double SelectedLineSpacing => CmbLineSpacing.SelectedIndex switch { 0 => 1.48, 2 => 1.92, _ => 1.72 };

    private void UpdateTypographyPreview()
    {
        if (_initializing || PreviewDocBox is null) return;
        int fontSize = (int)Math.Round(SldFontSize.Value);
        string fontId = SelectedFontId;

        TxtFontSizeVal.Text = $"{fontSize} px";
        TxtPreviewMeta.Text = $"{FontPresets.DisplayName(fontId)} · {fontSize} px";

        var sample = new AppSettings
        {
            UiTheme = _selectedTheme,
            ReadingFontFamily = fontId,
            ReadingFontSize = fontSize,
            ReadingLineSpacing = SelectedLineSpacing
        };
        sample.Normalize();

        PreviewDocBox.Document = AcademicMarkdownRenderer.Render(
            "自旋轨道力矩 (**Spin–Orbit Torque**) 满足 $E = mc^2$，支持自由切换中英字体与大肥鱼外观。",
            420, sample);

        PreviewPeekImg.Source = _selectedArtStyle == "peek" ? BrandArtwork.PeekSprite("happy") : null;
        PreviewPeekImg.Visibility = _selectedArtStyle == "peek" && PreviewPeekImg.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        PreviewCutoutImg.Source = _selectedArtStyle == "cutout" ? BrandArtwork.CutoutPortrait : null;
        PreviewCutoutLayer.Visibility = _selectedArtStyle == "cutout" && PreviewCutoutImg.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        PreviewWaveLayer.Visibility = _selectedArtStyle == "wave" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateArtCards()
    {
        var active = ThemeManager.Brush("Accent.Primary");
        var soft = ThemeManager.Brush("Accent.Soft");
        var normal = ThemeManager.Brush("Border.Hairline");
        var idleBg = ThemeManager.Brush("Surface.Subtle");

        void StyleCard(Border card, bool on)
        {
            card.BorderBrush = on ? active : normal;
            card.Background = on ? soft : idleBg;
        }
        StyleCard(CardArtPeek, _selectedArtStyle == "peek");
        StyleCard(CardArtCutout, _selectedArtStyle == "cutout");
        StyleCard(CardArtWave, _selectedArtStyle == "wave");
        StyleCard(CardArtNone, _selectedArtStyle == "none");
    }

    private void SelectArtStyle(string style)
    {
        _selectedArtStyle = style;
        UpdateArtCards();
        UpdateTypographyPreview();
        ApplyNow();
    }

    private void SelectTab(string tab)
    {
        PageRead.Visibility = tab == "read" ? Visibility.Visible : Visibility.Collapsed;
        PageConn.Visibility = tab == "conn" ? Visibility.Visible : Visibility.Collapsed;
        PageAgent.Visibility = tab == "agent" ? Visibility.Visible : Visibility.Collapsed;
        PageTrig.Visibility = tab == "trig" ? Visibility.Visible : Visibility.Collapsed;

        void StyleNav(System.Windows.Controls.Button b, bool on)
        {
            b.Background = on ? ThemeManager.Brush("Accent.Soft") : WpfBrushes.Transparent;
            b.Foreground = on ? ThemeManager.Brush("Accent.Primary") : ThemeManager.Brush("Text.Secondary");
            b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
        StyleNav(NavRead, tab == "read");
        StyleNav(NavConn, tab == "conn");
        StyleNav(NavAgent, tab == "agent");
        StyleNav(NavTrig, tab == "trig");

        (PageTitle.Text, PageSubtitle.Text) = tab switch
        {
            "conn" => ("连接与模型", "DeepSeek API 或应用内官网账号，修改即生效"),
            "agent" => ("搜索与 Agent", "配置「解」模式联网查证引擎、专题与本机 CLI / HTTP Agent 调度"),
            "trig" => ("触发与陪伴", "划词方式、全局快捷键与桌面肥鱼，修改即生效"),
            _ => ("阅读与外观", "大肥鱼专属皮肤、自由字体排印与实时效果预览")
        };
    }

    private void UpdateThemeCards()
    {
        var active = ThemeManager.Brush("Accent.Primary");
        var soft = ThemeManager.Brush("Accent.Soft");
        var normal = ThemeManager.Brush("Border.Hairline");
        var idleBg = ThemeManager.Brush("Surface.Subtle");

        void StyleCard(Border card, bool on)
        {
            card.BorderBrush = on ? active : normal;
            card.Background = on ? soft : idleBg;
        }
        StyleCard(CardOcean, _selectedTheme == "ocean");
        StyleCard(CardPaper, _selectedTheme == "paper");
        StyleCard(CardInk, _selectedTheme == "ink");
        StyleCard(CardSystem, _selectedTheme == "system");
    }

    private void PreviewTheme(string pref)
    {
        _selectedTheme = pref;
        if (WpfApplication.Current is not null) ThemeManager.Apply(WpfApplication.Current, pref);
        UpdateThemeCards();
        UpdateArtCards();
        UpdateExplainStrategyCards();
        RebuildAgentCards();
        UpdateTypographyPreview();
        if (_lastReleaseResult is not null) ApplyReleaseResult(_lastReleaseResult);
        SelectTab("read");
        ApplyNow();
    }

    private void UpdateServicePanels()
    {
        if (PanelApi is null || PanelWeb is null) return;
        bool web = RadWeb.IsChecked == true;
        PanelApi.Visibility = web ? Visibility.Collapsed : Visibility.Visible;
        PanelWeb.Visibility = web ? Visibility.Visible : Visibility.Collapsed;
        BtnTestConn.Content = web ? "检查官网连接" : "测试 API 连接";
    }

    private AppSettings BuildDraft()
    {
        var s = _current.Clone();
        s.UiTheme = _selectedTheme;
        s.ReadingFontFamily = SelectedFontId;
        s.SerifReading = FontPresets.IsSerifPreset(s.ReadingFontFamily);
        s.ReadingFontSize = (int)Math.Round(SldFontSize.Value);
        s.ReadingLineSpacing = SelectedLineSpacing;
        s.BackgroundTheme = _selectedArtStyle;
        s.PaperWatermark = _selectedArtStyle != "none";
        s.WatermarkOpacity = _selectedArtStyle == "none" ? 0 : 18;

        s.TargetLanguage = CmbTargetLang.SelectedIndex switch { 1 => "zh-CN", 2 => "en", 3 => "ja", _ => "auto" };
        s.PolishStyle = CmbPolishStyle.SelectedIndex switch { 1 => "natural", 2 => "concise", 3 => "polite", _ => "academic" };
        s.UseTermPreferences = ChkTerms.IsChecked == true;
        s.HealPdfLineBreaks = ChkHealPdf.IsChecked == true;
        s.TranslatePrompt = TxtTranslatePrompt.Text.Trim();
        s.ExplainPrompt = TxtExplainPrompt.Text.Trim();
        s.PolishPrompt = TxtPolishPrompt.Text.Trim();

        s.Service = RadWeb.IsChecked == true ? "web" : "api";
        s.ApiKey = PwdApiKey.Password.Trim();
        s.BaseUrl = TxtBaseUrl.Text.Trim();
        s.Model = CmbModel.Text.Trim();
        s.VisionModel = string.IsNullOrWhiteSpace(CmbVisionModel.Text) ? "deepseek-flash" : CmbVisionModel.Text.Trim();
        s.Thinking = ChkThinking.IsChecked == true;

        s.ExplainStrategy = _selectedExplainStrategy;
        s.SearchEngine = CmbSearchEngine.SelectedIndex switch
        {
            1 => SearchEngineKind.Tavily,
            2 => SearchEngineKind.Brave,
            3 => SearchEngineKind.Searxng,
            _ => SearchEngineKind.Auto
        };
        s.SearchApiKey = PwdSearchApiKey.Password.Trim();
        s.SearchBaseUrl = TxtSearchBaseUrl.Text.Trim();
        if (s.SearchEngine == SearchEngineKind.Searxng)
        {
            if (string.IsNullOrWhiteSpace(s.SearchBaseUrl))
                throw new ArgumentException("使用 SearXNG 时请填写实例地址（HTTPS 或本机 localhost）。");
            DaFeiYi.Storage.SettingsStore.ValidateBaseUrl(s.SearchBaseUrl);
        }
        s.SearchIncludeAcademic = ChkSearchAcademic.IsChecked == true;
        s.SearchAllowPageRead = ChkSearchPageRead.IsChecked == true;
        s.ActiveAgentId = _activeAgentId;
        s.Agents = _agents.Select(a => a.Clone()).ToList();

        s.Mode = RadComp.IsChecked == true ? "companion" : RadClip.IsChecked == true ? "clipboard" : RadAuto.IsChecked == true ? "auto" : "button";
        s.AutoDelay = (int)SldDelay.Value;
        s.SelectionKey = Convert.ToString(CmbKeySel.SelectedItem) ?? "D";
        s.ClipboardKey = Convert.ToString(CmbKeyClip.SelectedItem) ?? "V";
        s.OcrKey = Convert.ToString(CmbKeyOcr.SelectedItem) ?? "S";
        if (s.SelectionKey == s.ClipboardKey || s.SelectionKey == s.OcrKey || s.ClipboardKey == s.OcrKey)
            throw new ArgumentException("三个全局快捷键不能设置成同一个字母，请改选其他字母。");

        s.CopyFallbackEnabled = ChkCopyFallback.IsChecked == true;
        s.CopyApplications = TxtCopyApps.Text.Trim();
        s.ResidentOrb = ChkResident.IsChecked == true || s.Mode == "companion";
        s.PetSize = CmbPetSize.SelectedIndex switch { 0 => 144, 2 => 208, _ => 176 };
        s.ReducedMotion = ChkReduced.IsChecked == true;
        s.EdgeHide = ChkEdgeHide.IsChecked == true;
        s.HideIdleCaption = ChkHideCaption.IsChecked == true;
        s.AutoCheckUpdates = ChkAutoCheckUpdates.IsChecked == true;

        PromptEngine.ValidateEndpoint(s.BaseUrl);
        if (string.IsNullOrWhiteSpace(s.Model)) throw new ArgumentException("请填写模型名称。");
        s.Normalize();
        return s;
    }

    private void OnNavRead(object sender, RoutedEventArgs e) => SelectTab("read");
    private void OnNavConn(object sender, RoutedEventArgs e) => SelectTab("conn");
    private void OnNavAgent(object sender, RoutedEventArgs e) => SelectTab("agent");
    private void OnNavTrig(object sender, RoutedEventArgs e) => SelectTab("trig");

    public void SelectAgentTab() => SelectTab("agent");
    public void SelectTriggerTab() => SelectTab("trig");

    private void OnExpFast(object sender, MouseButtonEventArgs e) => SelectExplainStrategy(ExplainStrategy.Fast);
    private void OnExpSearch(object sender, MouseButtonEventArgs e) => SelectExplainStrategy(ExplainStrategy.Search);
    private void OnExpAgent(object sender, MouseButtonEventArgs e) => SelectExplainStrategy(ExplainStrategy.Agent);

    private void SelectExplainStrategy(string strat)
    {
        _selectedExplainStrategy = ExplainStrategy.Normalize(strat);
        UpdateExplainStrategyCards();
        ApplyNow();
    }

    private void UpdateExplainStrategyCards()
    {
        if (CardExpFast is null) return;
        var active = ThemeManager.Brush("Accent.Primary");
        var soft = ThemeManager.Brush("Accent.Soft");
        var normal = ThemeManager.Brush("Border.Hairline");
        var idleBg = ThemeManager.Brush("Surface.Subtle");
        void StyleCard(Border card, bool on)
        {
            card.BorderBrush = on ? active : normal;
            card.Background = on ? soft : idleBg;
        }
        StyleCard(CardExpFast, _selectedExplainStrategy == ExplainStrategy.Fast);
        StyleCard(CardExpSearch, _selectedExplainStrategy == ExplainStrategy.Search);
        StyleCard(CardExpAgent, _selectedExplainStrategy == ExplainStrategy.Agent);
    }

    private void OnSearchEngineChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateSearchPanels();
        ApplyNow();
    }

    private void UpdateSearchPanels()
    {
        if (PanelSearchKey is null || PanelSearchUrl is null) return;
        int idx = CmbSearchEngine.SelectedIndex;
        PanelSearchKey.Visibility = idx is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelSearchUrl.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RebuildAgentCards()
    {
        if (AgentCardsPanel is null) return;
        AgentCardsPanel.Children.Clear();
        foreach (var agent in _agents)
        {
            var a = agent;
            bool isActive = string.Equals(_activeAgentId, a.Id, StringComparison.OrdinalIgnoreCase);
            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 7),
                Background = ThemeManager.Brush(isActive ? "Accent.Soft" : "Surface.Subtle"),
                BorderBrush = ThemeManager.Brush(isActive ? "Accent.Primary" : "Border.Hairline"),
                BorderThickness = new Thickness(isActive ? 1.3 : 1)
            };

            var row = new DockPanel();
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);

            if (!isActive && a.Enabled)
            {
                var btnDef = new System.Windows.Controls.Button { Content = "设为默认", Style = (Style)FindResource("GhostButton"), FontSize = 11, Padding = new Thickness(7, 3, 7, 3) };
                btnDef.Click += (_, _) => { _activeAgentId = a.Id; RebuildAgentCards(); ApplyNow(); };
                actions.Children.Add(btnDef);
            }
            var btnTest = new System.Windows.Controls.Button { Content = "测试", Style = (Style)FindResource("GhostButton"), FontSize = 11, Padding = new Thickness(7, 3, 7, 3) };
            btnTest.Click += async (_, _) => await TestAgentAsync(a);
            actions.Children.Add(btnTest);

            var btnEdit = new System.Windows.Controls.Button { Content = "编辑", Style = (Style)FindResource("GhostButton"), FontSize = 11, Padding = new Thickness(7, 3, 7, 3) };
            btnEdit.Click += (_, _) => OpenAgentEditor(a, isNew: false);
            actions.Children.Add(btnEdit);

            if (a.Kind != AgentKind.BuiltIn)
            {
                var btnDel = new System.Windows.Controls.Button { Content = "删除", Style = (Style)FindResource("GhostButton"), FontSize = 11, Padding = new Thickness(7, 3, 7, 3), Foreground = ThemeManager.Brush("Status.Danger") };
                btnDel.Click += (_, _) =>
                {
                    _agents.RemoveAll(x => string.Equals(x.Id, a.Id, StringComparison.OrdinalIgnoreCase));
                    if (string.Equals(_activeAgentId, a.Id, StringComparison.OrdinalIgnoreCase))
                        _activeAgentId = _agents.FirstOrDefault(x => x.Enabled)?.Id ?? AgentPresets.ScholarId;
                    RebuildAgentCards();
                    ApplyNow();
                };
                actions.Children.Add(btnDel);
            }
            row.Children.Add(actions);

            var chk = new System.Windows.Controls.CheckBox { IsChecked = a.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            chk.Click += (_, _) =>
            {
                a.Enabled = chk.IsChecked == true;
                if (!a.Enabled && string.Equals(_activeAgentId, a.Id, StringComparison.OrdinalIgnoreCase))
                    _activeAgentId = _agents.FirstOrDefault(x => x.Enabled)?.Id ?? AgentPresets.ScholarId;
                RebuildAgentCards();
                ApplyNow();
            };
            DockPanel.SetDock(chk, Dock.Left);
            row.Children.Add(chk);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock { Text = a.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush("Text.Primary"), VerticalAlignment = VerticalAlignment.Center });

            var kindPill = new Border
            {
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(6, 1, 6, 1),
                CornerRadius = new CornerRadius(5),
                Background = ThemeManager.Brush("Surface.Elevated"),
                BorderBrush = ThemeManager.Brush("Border.Hairline"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = a.KindLabel, FontSize = 9.5, Foreground = ThemeManager.Brush("Text.Secondary") }
            };
            titleRow.Children.Add(kindPill);

            if (isActive)
            {
                var defPill = new Border
                {
                    Margin = new Thickness(5, 0, 0, 0),
                    Padding = new Thickness(6, 1, 6, 1),
                    CornerRadius = new CornerRadius(5),
                    Background = ThemeManager.Brush("Accent.Primary"),
                    Child = new TextBlock { Text = "默认", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush("Accent.Foreground") }
                };
                titleRow.Children.Add(defPill);
            }
            info.Children.Add(titleRow);

            string sub = !string.IsNullOrWhiteSpace(a.Description)
                ? a.Description
                : a.Kind == AgentKind.Cli ? $"命令：{a.Command} {a.Arguments}".Trim() : $"{a.Model} · {a.Endpoint}";
            info.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = ThemeManager.Brush("Text.Secondary"), Margin = new Thickness(0, 2, 6, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(info);

            card.Child = row;
            AgentCardsPanel.Children.Add(card);
        }
    }

    private void OnAddAgent(object sender, RoutedEventArgs e)
    {
        var fresh = new AgentProfile
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Kind = AgentKind.Cli,
            Enabled = true,
            UseStdin = true,
            TimeoutSeconds = 90
        };
        OpenAgentEditor(fresh, isNew: true);
    }

    private void OnDetectCliAgents(object sender, RoutedEventArgs e)
    {
        var found = ExternalAgentDispatcher.DetectInstalledCliAgents();
        if (found.Count == 0)
        {
            SetFeedback("未在系统 PATH 中发现 codex / claude / gemini / agy，可点击「＋ 添加 Agent」手动配置。", false);
            return;
        }
        int added = 0;
        foreach (var item in found)
        {
            if (_agents.Any(x => string.Equals(x.Id, item.Id, StringComparison.OrdinalIgnoreCase)
                || (x.Kind == AgentKind.Cli && string.Equals(x.Command, item.Command, StringComparison.OrdinalIgnoreCase))))
                continue;
            _agents.Add(item);
            added++;
        }
        RebuildAgentCards();
        ApplyNow();
        SetFeedback(added > 0
            ? $"已探测并添加 {added} 个本机 CLI Agent（共发现 {found.Count} 个）。"
            : $"已发现 {found.Count} 个本机 CLI Agent，均已在调度列表中。", false);
    }

    private void OpenAgentEditor(AgentProfile draft, bool isNew)
    {
        var dlg = new AgentEditorWindow(draft, saved =>
        {
            if (isNew) _agents.Add(saved);
            else
            {
                int idx = _agents.FindIndex(x => string.Equals(x.Id, saved.Id, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) _agents[idx] = saved;
                else _agents.Add(saved);
            }
            RebuildAgentCards();
            ApplyNow();
            SetFeedback($"已保存 Agent「{saved.Name}」并实时生效。", false);
        }) { Owner = this };
        dlg.ShowDialog();
    }

    private async void OnTestSearch(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true; BtnTestSearch.IsEnabled = false;
        SetFeedback("正在测试网页与学术搜索连通性…", false, pending: true);
        try
        {
            var draft = BuildDraft();
            var web = await _searchToolkit.SearchWebAsync("Spin-orbit torque", draft, _cts.Token, 3);
            var papers = draft.SearchIncludeAcademic ? await _searchToolkit.SearchAcademicAsync("Spin-orbit torque", _cts.Token, 2) : [];
            if (web.Count == 0 && papers.Count == 0)
                SetFeedback("未能检索到结果，请检查网络连接或切换 Tavily / Brave / SearXNG 搜索引擎。", true);
            else
                SetFeedback($"搜索正常：网页命中 {web.Count} 条" + (draft.SearchIncludeAcademic ? $"，学术论文命中 {papers.Count} 篇。" : "。"), false);
        }
        catch (Exception ex) { SetFeedback(ex.Message, true); }
        finally { _busy = false; BtnTestSearch.IsEnabled = true; }
    }

    private async Task TestAgentAsync(AgentProfile agent)
    {
        if (_busy) return;
        _busy = true;
        SetFeedback($"正在测试 Agent「{agent.Name}」…", false, pending: true);
        try
        {
            var draft = BuildDraft();
            string reply = "";
            await foreach (var chunk in _agentDispatcher.StreamAsync(new AiRequest(draft, "用一句话解释什么是量子隧穿效应", TranslateMode.Explain), agent, _cts.Token))
                if (chunk.Kind == StreamKind.Content) { reply += chunk.Delta; if (reply.Length >= 40) break; }
            string preview = reply.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (preview.Length > 30) preview = preview[..30] + "…";
            SetFeedback($"Agent「{agent.Name}」连通正常：{preview}", false);
        }
        catch (Exception ex) { SetFeedback($"Agent 测试失败：{ex.Message}", true); }
        finally { _busy = false; }
    }

    private void OnAutoStartClick(object sender, RoutedEventArgs e) =>
        ApplySystemToggle(ChkAutoStart, on => _sysIntegration.SetAutoStart(on), "已开启开机自动启动", "已关闭开机自动启动");

    private void OnDesktopShortcutClick(object sender, RoutedEventArgs e) =>
        ApplySystemToggle(ChkDesktopShortcut, on => _sysIntegration.SetDesktopShortcut(on), "已在桌面创建「大肥译」快捷方式", "已移除桌面快捷方式");

    private void OnStartMenuShortcutClick(object sender, RoutedEventArgs e) =>
        ApplySystemToggle(ChkStartMenuShortcut, on => _sysIntegration.SetStartMenuShortcut(on), "已添加到开始菜单", "已从开始菜单移除");

    private void ApplySystemToggle(System.Windows.Controls.CheckBox box, Action<bool> action, string onMsg, string offMsg)
    {
        if (_initializing) return;
        bool want = box.IsChecked == true;
        try
        {
            action(want);
            SetFeedback(want ? onMsg : offMsg, false);
        }
        catch (Exception ex)
        {
            _initializing = true;
            box.IsChecked = !want;
            _initializing = false;
            SetFeedback(ex.Message, true);
        }
    }
    private void OnThemeOcean(object sender, MouseButtonEventArgs e) => PreviewTheme("ocean");
    private void OnThemePaper(object sender, MouseButtonEventArgs e) => PreviewTheme("paper");
    private void OnThemeInk(object sender, MouseButtonEventArgs e) => PreviewTheme("ink");
    private void OnThemeSystem(object sender, MouseButtonEventArgs e) => PreviewTheme("system");

    private void OnTypographyControlChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateTypographyPreview();
        ApplyNow();
    }

    private void OnFontSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateTypographyPreview();
        ScheduleApply();
    }

    private void OnArtPeek(object sender, MouseButtonEventArgs e) => SelectArtStyle("peek");
    private void OnArtCutout(object sender, MouseButtonEventArgs e) => SelectArtStyle("cutout");
    private void OnArtWave(object sender, MouseButtonEventArgs e) => SelectArtStyle("wave");
    private void OnArtNone(object sender, MouseButtonEventArgs e) => SelectArtStyle("none");

    private void OnServiceToggle(object sender, RoutedEventArgs e)
    {
        UpdateServicePanels();
        ApplyNow();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnOpenWebLogin(object sender, RoutedEventArgs e)
    {
        try { var c = _current.Clone(); c.Service = "web"; c.Thinking = ChkThinking.IsChecked == true; _onApply(c); _current = c; WebLoginRequested?.Invoke(); }
        catch (Exception ex) { SetFeedback(ex.Message, true); }
    }

    private void OnOpenExternalBrowser(object sender, RoutedEventArgs e)
    {
        try { BrowserLauncher.OpenOfficialChat(); SetFeedback("已在外部浏览器打开官网。", false); }
        catch { SetFeedback("未能启动浏览器，可手动访问 https://chat.deepseek.com/", true); }
    }

    private async void OnLoadModels(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true; BtnLoadModels.IsEnabled = false;
        SetFeedback("正在获取可用模型列表…", false, pending: true);
        try
        {
            var draft = BuildDraft();
            var list = await new DeepSeekApiProvider().ListModelsAsync(draft, _cts.Token);
            if (list.Length > 0) { CmbModel.ItemsSource = list; CmbModel.Text = list.Contains(draft.Model) ? draft.Model : list[0]; ApplyNow(); }
            SetFeedback($"已加载 {list.Length} 个模型并实时应用。", false);
        }
        catch (Exception ex) { SetFeedback(ex.Message, true); }
        finally { _busy = false; BtnLoadModels.IsEnabled = true; }
    }

    private async void OnTestConnection(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true; BtnTestConn.IsEnabled = false;
        try
        {
            var draft = BuildDraft();
            if (draft.Service == "web")
            {
                if (WebChecker is null) { SetFeedback("请先打开官网登录窗口。", true); return; }
                SetFeedback("正在检测官网连接状态…", false, pending: true);
                var st = await WebChecker();
                TxtWebStatus.Text = st.Message;
                SetFeedback(st.Message, !st.Ready);
            }
            else
            {
                SetFeedback("正在验证 API 连接…", false, pending: true);
                string reply = "";
                await foreach (AiStreamChunk chunk in new DeepSeekApiProvider().StreamAsync(new AiRequest(draft, "hello", TranslateMode.Translate), _cts.Token))
                    if (chunk.Kind == StreamKind.Content) reply += chunk.Delta;
                SetFeedback($"连接成功（{draft.Model}）：{(reply.Length > 28 ? reply[..28] + "…" : reply).Replace('\n', ' ')}", false);
            }
        }
        catch (Exception ex) { SetFeedback(ex.Message, true); }
        finally { _busy = false; BtnTestConn.IsEnabled = true; }
    }

    private void OnOpenDemo(object sender, RoutedEventArgs e)
    {
        var demo = new DemoGuideWindow(() => { SelectTab("conn"); Activate(); });
        demo.Owner = this;
        demo.Show();
    }

    private void OnCheckUpdate(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        _ = CheckForUpdatesAsync(true);
    }

    private void OnRailUpdateCardClick(object sender, MouseButtonEventArgs e)
    {
        if (ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, RailUpdateCard)) return;
        if (_lastReleaseResult is { Status: ReleaseCheckStatus.UpdateAvailable })
        {
            OpenReleasePage();
            return;
        }
        SelectTab("trig");
        PageTrig.ScrollToEnd();
    }

    private void OnOpenReleasePage(object sender, RoutedEventArgs e) => OpenReleasePage();

    private void OpenReleasePage()
    {
        try { Process.Start(new ProcessStartInfo(_releaseUrl) { UseShellExecute = true }); }
        catch { SetFeedback("未能打开浏览器，请手动访问 GitHub Releases 页面。", true); }
    }

    private void ShowUpdateIdle()
    {
        RailUpdateDot.Fill = ThemeManager.Brush("Text.Muted");
        RailUpdateStatus.Text = "点击检查更新";
        RailUpdateSub.Text = $"当前 v{AppMeta.Version} · 自动检查已关";
        TxtUpdatePill.Text = "未检查";
        TxtUpdatePill.Foreground = ThemeManager.Brush("Text.Secondary");
        UpdateStatusPill.Background = ThemeManager.Brush("Surface.Elevated");
        TxtUpdateDetail.Text = "自动检查已关闭，点击下方按钮可随时核对是否为最新版本。";
        BtnOpenRelease.Content = "打开发行页";
        BtnOpenRelease.Style = (Style)FindResource("GhostButton");
    }

    public async Task CheckForUpdatesAsync(bool forceRefresh)
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        BtnUpdateCheck.IsEnabled = false;
        BtnRailRefresh.IsEnabled = false;
        RailUpdateDot.Fill = ThemeManager.Brush("Accent.Primary");
        RailUpdateStatus.Text = "正在检查更新…";
        RailUpdateSub.Text = $"当前 v{AppMeta.Version}";
        TxtUpdatePill.Text = "检查中…";
        TxtUpdatePill.Foreground = ThemeManager.Brush("Accent.Primary");
        UpdateStatusPill.Background = ThemeManager.Brush("Accent.Soft");
        TxtUpdateDetail.Text = "正在连接 GitHub 核对最新发行版本…";

        try
        {
            var fetcher = UpdateChecker ?? ((ct, force) => ReleaseChecker.CheckStatusAsync(ct, force));
            var result = await fetcher(_cts.Token, forceRefresh);
            ApplyReleaseResult(result);
        }
        catch (OperationCanceledException) { }
        catch
        {
            ApplyReleaseResult(new ReleaseCheckResult(ReleaseCheckStatus.Error, AppMeta.Version, null, "暂无法连接 GitHub（点击重试）", DateTime.Now));
        }
        finally
        {
            _checkingUpdate = false;
            BtnUpdateCheck.IsEnabled = true;
            BtnRailRefresh.IsEnabled = true;
        }
    }

    public void ApplyReleaseResult(ReleaseCheckResult result)
    {
        _lastReleaseResult = result;
        _releaseUrl = result.Remote?.PageUrl ?? ReleaseChecker.ReleasesPage;
        string checkedTime = result.CheckedAtLocal.ToString("HH:mm");

        switch (result.Status)
        {
            case ReleaseCheckStatus.UpdateAvailable when result.Remote is not null:
                RailUpdateDot.Fill = ThemeManager.Brush("Accent.Primary");
                RailUpdateStatus.Text = $"发现新版 v{result.Remote.Version}";
                RailUpdateSub.Text = $"当前 v{result.CurrentVersion} · 点击前往下载 →";
                RailUpdateCard.BorderBrush = ThemeManager.Brush("Accent.Primary");
                TxtUpdatePill.Text = $"⬆ 有新版 v{result.Remote.Version}";
                TxtUpdatePill.Foreground = ThemeManager.Brush("Accent.Foreground");
                UpdateStatusPill.Background = ThemeManager.Brush("Accent.Primary");
                TxtUpdateDetail.Text = $"检测到更新版本 v{result.Remote.Version}（当前 v{result.CurrentVersion}），检查于 {checkedTime}。";
                BtnOpenRelease.Content = $"前往下载 v{result.Remote.Version}";
                BtnOpenRelease.Style = (Style)FindResource("PrimaryButton");
                break;

            case ReleaseCheckStatus.UpToDate:
            case ReleaseCheckStatus.NoReleasePublished:
                RailUpdateDot.Fill = ThemeManager.Brush("Status.Success");
                RailUpdateStatus.Text = "已是最新版本";
                RailUpdateSub.Text = result.Remote is not null
                    ? $"当前 v{result.CurrentVersion} · 线上 v{result.Remote.Version}"
                    : $"当前 v{result.CurrentVersion} · 最新";
                RailUpdateCard.BorderBrush = ThemeManager.Brush("Border.Hairline");
                TxtUpdatePill.Text = "✓ 已是最新版本";
                TxtUpdatePill.Foreground = ThemeManager.Brush("Status.Success");
                UpdateStatusPill.Background = ThemeManager.Brush("Surface.Elevated");
                TxtUpdateDetail.Text = result.Remote is not null
                    ? $"当前已安装最新可用版本 v{result.CurrentVersion}（GitHub 公开版 v{result.Remote.Version}），检查于 {checkedTime}。"
                    : $"当前已安装最新版本 v{result.CurrentVersion}（线上暂未发布更高版本），检查于 {checkedTime}。";
                BtnOpenRelease.Content = "打开发行页";
                BtnOpenRelease.Style = (Style)FindResource("GhostButton");
                break;

            default:
                RailUpdateDot.Fill = ThemeManager.Brush("Status.Danger");
                RailUpdateStatus.Text = "检查失败 · 点 ↻ 重试";
                RailUpdateSub.Text = $"当前 v{result.CurrentVersion} · 未连上 GitHub";
                RailUpdateCard.BorderBrush = ThemeManager.Brush("Border.Hairline");
                TxtUpdatePill.Text = "暂未连上";
                TxtUpdatePill.Foreground = ThemeManager.Brush("Status.Danger");
                UpdateStatusPill.Background = ThemeManager.Brush("Surface.Elevated");
                TxtUpdateDetail.Text = $"暂时无法连接 GitHub 核对版本（检查于 {checkedTime}），当前本地版本为 v{result.CurrentVersion}，可稍后点击重试或直接打开发行页。";
                BtnOpenRelease.Content = "打开发行页";
                BtnOpenRelease.Style = (Style)FindResource("GhostButton");
                break;
        }
    }

    private void SetFeedback(string text, bool isError, bool pending = false)
    {
        TxtFeedback.Text = text;
        TxtFeedback.Foreground = ThemeManager.Brush(isError ? "Status.Danger" : "Text.Secondary");
        SaveStateDot.Fill = ThemeManager.Brush(isError ? "Status.Danger" : pending ? "Accent.Primary" : "Status.Success");
    }
}
