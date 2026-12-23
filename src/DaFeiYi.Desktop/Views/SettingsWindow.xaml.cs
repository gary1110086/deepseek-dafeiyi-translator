using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private AppSettings _original;
    private readonly Action<AppSettings> _onSave;
    private readonly CancellationTokenSource _cts = new();
    private string _selectedTheme;
    private bool _busy, _initializing = true;

    public SettingsWindow(AppSettings current, Action<AppSettings> onSave)
    {
        InitializeComponent();
        _original = current.Clone();
        _original.Normalize();
        _onSave = onSave;
        _selectedTheme = _original.UiTheme;

        var portrait = BrandArtwork.PortraitImage;
        if (portrait is not null) BrandPortraitBrush.ImageSource = portrait;

        TopDrag.MouseLeftButtonDown += (_, e) => { if (!ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, TopDrag) && e.LeftButton == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        LeftRail.MouseLeftButtonDown += (_, e) => { if (!ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, LeftRail) && e.LeftButton == MouseButtonState.Pressed) try { DragMove(); } catch { } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) OnClose(this, new RoutedEventArgs()); };
        Closed += (_, _) => { _cts.Cancel(); _cts.Dispose(); };

        PopulateControls();
        _initializing = false;
        SelectTab("read");
        UpdateThemeCards();
        UpdateTypographyPreview();
        UpdateServicePanels();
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
        CmbFontFamily.SelectedItem = FontCatalog.FindOrFallback(_original.ReadingFontFamily, _original.SerifReading);

        SldFontSize.Value = Math.Clamp(_original.ReadingFontSize, 12, 24);
        TxtFontSizeVal.Text = $"{(int)SldFontSize.Value} px";

        CmbLineSpacing.ItemsSource = new[] { "紧凑 (1.48)", "学术舒适 (1.72)", "宽松 (1.92)" };
        CmbLineSpacing.SelectedIndex = _original.ReadingLineSpacing < 1.56 ? 0 : _original.ReadingLineSpacing > 1.82 ? 2 : 1;

        CmbWatermarkArt.ItemsSource = new[] { "思考大肥鱼", "气鼓鼓大肥鱼", "大肥鱼头像", "纯净无图" };
        CmbWatermarkArt.SelectedIndex = !_original.PaperWatermark || _original.BackgroundTheme == "none"
            ? 3
            : _original.BackgroundTheme switch { "angry" => 1, "portrait" => 2, _ => 0 };

        SldWatermarkOpacity.Value = _original.PaperWatermark ? Math.Clamp(_original.WatermarkOpacity, 0, 35) : 0;
        TxtWatermarkVal.Text = $"{(int)SldWatermarkOpacity.Value}%";

        CmbTargetLang.ItemsSource = new[] { "中↔英 智能互译", "简体中文 (→中)", "English (→英)", "日本語 (→日)" };
        CmbTargetLang.SelectedIndex = _original.TargetLanguage switch { "zh-CN" => 1, "en" => 2, "ja" => 3, _ => 0 };

        CmbPolishStyle.ItemsSource = new[] { "学术专业", "自然流畅", "简洁精炼", "礼貌得体" };
        CmbPolishStyle.SelectedIndex = _original.PolishStyle switch { "natural" => 1, "concise" => 2, "polite" => 3, _ => 0 };

        ChkTerms.IsChecked = _original.UseTermPreferences;
        TxtTranslatePrompt.Text = _original.TranslatePrompt;
        TxtExplainPrompt.Text = _original.ExplainPrompt;
        TxtPolishPrompt.Text = _original.PolishPrompt;

        RadApi.IsChecked = _original.Service != "web";
        RadWeb.IsChecked = _original.Service == "web";
        PwdApiKey.Password = _original.ApiKey;
        TxtBaseUrl.Text = _original.BaseUrl;
        CmbModel.ItemsSource = new[] { "deepseek-flash", "deepseek-v4-pro", "deepseek-chat" };
        CmbModel.Text = _original.Model;
        CmbVisionModel.ItemsSource = new[] { "deepseek-flash" };
        CmbVisionModel.Text = _original.VisionModel;
        ChkThinking.IsChecked = _original.Thinking;

        RadBtn.IsChecked = _original.Mode == "button";
        RadAuto.IsChecked = _original.Mode == "auto";
        RadClip.IsChecked = _original.Mode == "clipboard";
        RadComp.IsChecked = _original.Mode == "companion";
        SldDelay.Value = _original.AutoDelay;
        TxtDelayMs.Text = $"{_original.AutoDelay} ms";
        SldDelay.ValueChanged += (_, _) => TxtDelayMs.Text = $"{(int)SldDelay.Value} ms";

        var letters = Enumerable.Range('A', 26).Select(c => ((char)c).ToString()).ToArray();
        CmbKeySel.ItemsSource = letters; CmbKeySel.SelectedItem = _original.SelectionKey;
        CmbKeyClip.ItemsSource = letters; CmbKeyClip.SelectedItem = _original.ClipboardKey;
        CmbKeyOcr.ItemsSource = letters; CmbKeyOcr.SelectedItem = _original.OcrKey;

        ChkCopyFallback.IsChecked = _original.CopyFallbackEnabled;
        TxtCopyApps.Text = _original.CopyApplications;
        ChkResident.IsChecked = _original.ResidentOrb;
        CmbPetSize.ItemsSource = new[] { "小巧 (144)", "标准 (176)", "大一点 (208)" };
        CmbPetSize.SelectedIndex = _original.PetSize < 160 ? 0 : _original.PetSize > 192 ? 2 : 1;
        ChkReduced.IsChecked = _original.ReducedMotion;
        ChkEdgeHide.IsChecked = _original.EdgeHide;
        ChkHideCaption.IsChecked = _original.HideIdleCaption;
    }

    private string SelectedFontId => (CmbFontFamily.SelectedItem as FontChoice)?.Id ?? FontPresets.DefaultId;

    private string SelectedWatermarkArt => CmbWatermarkArt.SelectedIndex switch
    {
        1 => "angry",
        2 => "portrait",
        3 => "none",
        _ => "thinking"
    };

    private double SelectedLineSpacing => CmbLineSpacing.SelectedIndex switch { 0 => 1.48, 2 => 1.92, _ => 1.72 };

    private void UpdateTypographyPreview()
    {
        if (_initializing || PreviewDocBox is null) return;
        int fontSize = (int)Math.Round(SldFontSize.Value);
        int wmOpacity = SelectedWatermarkArt == "none" ? 0 : (int)Math.Round(SldWatermarkOpacity.Value);
        string fontId = SelectedFontId;

        TxtFontSizeVal.Text = $"{fontSize} px";
        TxtWatermarkVal.Text = $"{wmOpacity}%";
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
            "自旋轨道力矩 (**Spin–Orbit Torque**) 满足 $E = mc^2$，支持自由切换中英字体与大肥鱼海盐皮肤。",
            460, sample);

        bool showWm = SelectedWatermarkArt != "none" && wmOpacity > 0;
        PreviewWatermark.Source = showWm ? BrandArtwork.WatermarkImage(SelectedWatermarkArt) : null;
        PreviewWatermark.Opacity = wmOpacity / 100.0;
        PreviewWatermark.Visibility = showWm && PreviewWatermark.Source is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SelectTab(string tab)
    {
        PageRead.Visibility = tab == "read" ? Visibility.Visible : Visibility.Collapsed;
        PageConn.Visibility = tab == "conn" ? Visibility.Visible : Visibility.Collapsed;
        PageTrig.Visibility = tab == "trig" ? Visibility.Visible : Visibility.Collapsed;

        void StyleNav(System.Windows.Controls.Button b, bool on)
        {
            b.Background = on ? ThemeManager.Brush("Accent.Soft") : WpfBrushes.Transparent;
            b.Foreground = on ? ThemeManager.Brush("Accent.Primary") : ThemeManager.Brush("Text.Secondary");
            b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
        StyleNav(NavRead, tab == "read");
        StyleNav(NavConn, tab == "conn");
        StyleNav(NavTrig, tab == "trig");

        (PageTitle.Text, PageSubtitle.Text) = tab switch
        {
            "conn" => ("连接与模型", "DeepSeek API 或应用内官网账号，随时切换"),
            "trig" => ("触发与陪伴", "划词方式、全局快捷键与桌面肥鱼"),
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
        UpdateTypographyPreview();
        SelectTab("read");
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
        var s = _original.Clone();
        s.UiTheme = _selectedTheme;
        s.ReadingFontFamily = SelectedFontId;
        s.SerifReading = FontPresets.IsSerifPreset(s.ReadingFontFamily);
        s.ReadingFontSize = (int)Math.Round(SldFontSize.Value);
        s.ReadingLineSpacing = SelectedLineSpacing;
        s.BackgroundTheme = SelectedWatermarkArt;
        s.WatermarkOpacity = SelectedWatermarkArt == "none" ? 0 : (int)Math.Round(SldWatermarkOpacity.Value);
        s.PaperWatermark = SelectedWatermarkArt != "none" && s.WatermarkOpacity > 0;

        s.TargetLanguage = CmbTargetLang.SelectedIndex switch { 1 => "zh-CN", 2 => "en", 3 => "ja", _ => "auto" };
        s.PolishStyle = CmbPolishStyle.SelectedIndex switch { 1 => "natural", 2 => "concise", 3 => "polite", _ => "academic" };
        s.UseTermPreferences = ChkTerms.IsChecked == true;
        s.TranslatePrompt = TxtTranslatePrompt.Text.Trim();
        s.ExplainPrompt = TxtExplainPrompt.Text.Trim();
        s.PolishPrompt = TxtPolishPrompt.Text.Trim();

        s.Service = RadWeb.IsChecked == true ? "web" : "api";
        s.ApiKey = PwdApiKey.Password.Trim();
        s.BaseUrl = TxtBaseUrl.Text.Trim();
        s.Model = CmbModel.Text.Trim();
        s.VisionModel = string.IsNullOrWhiteSpace(CmbVisionModel.Text) ? "deepseek-flash" : CmbVisionModel.Text.Trim();
        s.Thinking = ChkThinking.IsChecked == true;

        s.Mode = RadComp.IsChecked == true ? "companion" : RadClip.IsChecked == true ? "clipboard" : RadAuto.IsChecked == true ? "auto" : "button";
        s.AutoDelay = (int)SldDelay.Value;
        s.SelectionKey = Convert.ToString(CmbKeySel.SelectedItem) ?? "D";
        s.ClipboardKey = Convert.ToString(CmbKeyClip.SelectedItem) ?? "V";
        s.OcrKey = Convert.ToString(CmbKeyOcr.SelectedItem) ?? "S";
        if (s.SelectionKey == s.ClipboardKey || s.SelectionKey == s.OcrKey || s.ClipboardKey == s.OcrKey)
            throw new ArgumentException("三个全局快捷键不能设置成同一个字母。");

        s.CopyFallbackEnabled = ChkCopyFallback.IsChecked == true;
        s.CopyApplications = TxtCopyApps.Text.Trim();
        s.ResidentOrb = ChkResident.IsChecked == true || s.Mode == "companion";
        s.PetSize = CmbPetSize.SelectedIndex switch { 0 => 144, 2 => 208, _ => 176 };
        s.ReducedMotion = ChkReduced.IsChecked == true;
        s.EdgeHide = ChkEdgeHide.IsChecked == true;
        s.HideIdleCaption = ChkHideCaption.IsChecked == true;

        PromptEngine.ValidateEndpoint(s.BaseUrl);
        if (string.IsNullOrWhiteSpace(s.Model)) throw new ArgumentException("请填写模型名称。");
        s.Normalize();
        return s;
    }

    private void OnNavRead(object sender, RoutedEventArgs e) => SelectTab("read");
    private void OnNavConn(object sender, RoutedEventArgs e) => SelectTab("conn");
    private void OnNavTrig(object sender, RoutedEventArgs e) => SelectTab("trig");
    private void OnThemeOcean(object sender, MouseButtonEventArgs e) => PreviewTheme("ocean");
    private void OnThemePaper(object sender, MouseButtonEventArgs e) => PreviewTheme("paper");
    private void OnThemeInk(object sender, MouseButtonEventArgs e) => PreviewTheme("ink");
    private void OnThemeSystem(object sender, MouseButtonEventArgs e) => PreviewTheme("system");
    private void OnTypographyControlChanged(object sender, SelectionChangedEventArgs e) => UpdateTypographyPreview();
    private void OnFontSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateTypographyPreview();
    private void OnWatermarkSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_initializing && SldWatermarkOpacity.Value > 0 && CmbWatermarkArt.SelectedIndex == 3)
            CmbWatermarkArt.SelectedIndex = 0;
        UpdateTypographyPreview();
    }
    private void OnServiceToggle(object sender, RoutedEventArgs e) => UpdateServicePanels();
    private void OnClose(object sender, RoutedEventArgs e) { if (WpfApplication.Current is not null) ThemeManager.Apply(WpfApplication.Current, _original.UiTheme); Close(); }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            var next = BuildDraft();
            _onSave(next);
            _original = next.Clone();
            Close();
        }
        catch (Exception ex) { SetFeedback(ex.Message, true); }
    }

    private void OnOpenWebLogin(object sender, RoutedEventArgs e)
    {
        try { var c = _original.Clone(); c.Service = "web"; c.Thinking = ChkThinking.IsChecked == true; _onSave(c); _original = c; WebLoginRequested?.Invoke(); }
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
        SetFeedback("正在获取可用模型列表…", false);
        try
        {
            var draft = BuildDraft();
            var list = await new DeepSeekApiProvider().ListModelsAsync(draft, _cts.Token);
            if (list.Length > 0) { CmbModel.ItemsSource = list; CmbModel.Text = list.Contains(draft.Model) ? draft.Model : list[0]; }
            SetFeedback($"已加载 {list.Length} 个模型。", false);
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
                SetFeedback("正在检测官网连接状态…", false);
                var st = await WebChecker();
                TxtWebStatus.Text = st.Message;
                SetFeedback(st.Message, !st.Ready);
            }
            else
            {
                SetFeedback("正在验证 API 连接…", false);
                string reply = "";
                await foreach (string chunk in new DeepSeekApiProvider().StreamAsync(new AiRequest(draft, "hello", TranslateMode.Translate), _cts.Token))
                    reply += chunk;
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

    private async void OnCheckUpdate(object sender, RoutedEventArgs e)
    {
        BtnUpdateCheck.IsEnabled = false;
        UpdateNote.Visibility = Visibility.Visible;
        UpdateNote.Text = "正在检查 GitHub 发行版…";
        try
        {
            var info = await ReleaseChecker.CheckLatestAsync(_cts.Token);
            if (ReleaseChecker.IsNewer(AppMeta.Version, info.Version))
            {
                UpdateNote.Text = $"发现新版 v{info.Version}（点击打开下载页）";
                UpdateNote.Cursor = System.Windows.Input.Cursors.Hand;
                UpdateNote.MouseLeftButtonUp += (_, _) => { try { Process.Start(new ProcessStartInfo(info.PageUrl) { UseShellExecute = true }); } catch { } };
            }
            else UpdateNote.Text = $"当前已是最新 v{AppMeta.Version}";
        }
        catch { UpdateNote.Text = "暂无法连接 GitHub，稍后再试。"; }
        finally { BtnUpdateCheck.IsEnabled = true; }
    }

    private void SetFeedback(string text, bool isError)
    {
        TxtFeedback.Text = text;
        TxtFeedback.Foreground = ThemeManager.Brush(isError ? "Status.Danger" : "Text.Secondary");
    }
}
