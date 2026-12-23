using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Platform;
using WpfApplication = System.Windows.Application;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfClipboard = System.Windows.Clipboard;
using WpfColor = System.Windows.Media.Color;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDataObject = System.Windows.IDataObject;
using WpfDragDropEffects = System.Windows.DragDropEffects;
using WpfDragEventArgs = System.Windows.DragEventArgs;

namespace DaFeiYi.Desktop.Views;

public partial class ReaderCardWindow : Window
{
    public event Action<string>? ModeRequested;
    public event Action<string>? TargetLanguageRequested;
    public event Action<string>? PolishStyleRequested;
    public event Action<string>? FollowRequested;
    public event Action<string>? ThemeRequested;
    public event Action<string>? FontFamilyRequested;
    public event Action<int, double>? TypographyChanged;
    public event Action<bool, int, string?>? WatermarkRequested;
    public event Action<string, int>? SpeechPreferencesChanged;
    public event Action<string, string, bool>? ServiceRequested;
    public event Action<string>? TriggerModeRequested;
    public event Action<CachedResult>? RecentRequested;
    public event Action<TermEntry>? TermClicked;
    public event Action<WpfDataObject>? ImagesDropped;
    public event Func<bool>? PasteImageRequested;
    public event Func<bool>? EscapePreviewRequested;
    public event Action? DismissRequested, SettingsRequested, RetryRequested, ScreenRequested, WebsiteRecoveryRequested, ClearHistoryRequested, FavoriteRequested, TermsRequested, JoinTextRequested, ReadingManagerRequested, ExitReadingRequested, AddImageFileRequested, AddImageClipboardRequested;

    private AppSettings _settings = new();
    private TermMatcher _termMatcher = new([]);
    private List<CachedResult> _recent = [];
    private string _sourceText = "";
    private string _answerText = "";
    private string _currentMode = TranslateMode.Translate;
    private string _visualState = "idle";
    private bool _pinned, _expanded, _customSize, _sourceOpen, _busy, _syncingAa;
    private SpeechReader? _speech;
    private ContextMenu? _speechMenu;
    private ReadingSession? _readingSession;
    private ImageBrush? _headerWhaleBrush;
    private Ellipse? _headerWhaleFallback;
    private Ellipse? _statusDot;

    public bool Pinned => _pinned;
    public string CurrentMode => _currentMode;
    public string SourceText => _sourceText;
    public string AnswerText => _answerText;
    public bool SpeechMenuOpen => _speechMenu is { IsOpen: true } || AaPopover.Visibility == Visibility.Visible;
    public string SelectedAnswerText => AnswerBox.Selection.Text.Trim();

    public ReaderCardWindow()
    {
        InitializeComponent();

        BtnBrandAvatar.ApplyTemplate();
        _headerWhaleBrush = BtnBrandAvatar.Template.FindName("HeaderWhaleBrush", BtnBrandAvatar) as ImageBrush;
        _headerWhaleFallback = BtnBrandAvatar.Template.FindName("HeaderWhaleFallback", BtnBrandAvatar) as Ellipse;
        _statusDot = BtnBrandAvatar.Template.FindName("StatusDot", BtnBrandAvatar) as Ellipse;
        var portrait = BrandArtwork.PortraitImage;
        if (_headerWhaleBrush is not null && portrait is not null) _headerWhaleBrush.ImageSource = portrait;
        else if (_headerWhaleFallback is not null) _headerWhaleFallback.Visibility = Visibility.Visible;

        CmbQuickFont.ItemsSource = FontCatalog.All();

        HeaderBar.MouseLeftButtonDown += (_, e) =>
        {
            if (ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, HeaderBar) || e.LeftButton != MouseButtonState.Pressed) return;
            try { DragMove(); Win32Native.Clamp(this); e.Handled = true; } catch (InvalidOperationException) { }
        };
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged && _answerText.Length > 0) RenderAnswer(AnswerBox.VerticalOffset);
            if (IsVisible) Win32Native.Clamp(this);
        };
        Closing += (_, e) =>
        {
            DisposeSpeech();
            if (WpfApplication.Current?.Dispatcher.HasShutdownStarted == false)
            {
                e.Cancel = true;
                if (DismissRequested is not null) DismissRequested(); else Hide();
            }
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { CloseAaPopover(); DisposeSpeech(); }
        };
        KeyDown += OnWindowKeyDown;

        PreviewDragOver += OnPreviewDragOver;
        PreviewDrop += OnPreviewDrop;
        CommandManager.AddPreviewExecutedHandler(FollowInput, OnFollowPasteExecuted);

        ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(() =>
        {
            UpdateModeVisuals();
            UpdatePinVisual();
            UpdateStatusDot();
            SyncAaPopover();
            RenderSource();
            RenderAnswer(AnswerBox.VerticalOffset);
        });

        WindowResizeHelper.Attach(this, () => _customSize = true);
        UpdateModeVisuals();
        UpdateStatusDot();
        SyncAaPopover();
        SetAnswer("选中任意段落即可翻译、解释或润色。");
    }

    public void ApplySettings(AppSettings s)
    {
        _settings = s.Clone();
        _settings.Normalize();
        bool showWm = _settings.PaperWatermark && _settings.WatermarkOpacity > 0 && _settings.BackgroundTheme != "none";
        WatermarkImg.Source = showWm ? BrandArtwork.WatermarkImage(_settings.BackgroundTheme) : null;
        WatermarkImg.Opacity = Math.Clamp(_settings.WatermarkOpacity, 0, 35) / 100.0;
        WatermarkImg.Visibility = showWm && WatermarkImg.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        UpdateContextPill();
        SyncAaPopover();
        RenderSource();
        RenderAnswer(AnswerBox.VerticalOffset);
    }

    public void SetTerms(IEnumerable<TermEntry> terms)
    {
        _termMatcher = new TermMatcher(terms);
        RenderSource();
        RenderAnswer(AnswerBox.VerticalOffset);
    }

    public void SetRecent(IReadOnlyList<CachedResult> items) => _recent = items.ToList();

    public void SetSource(string? text)
    {
        SetImage(null);
        if (_sourceText != text) { _sourceOpen = false; SourceScroll.MaxHeight = 22; SourceChevron.Text = "▾"; }
        _sourceText = text ?? "";
        RenderSource();
    }

    public void SetImage(ImagePayload? img)
    {
        StopSpeech();
        if (img is null) { SourceImagePreview.Source = null; SourceImagePreview.Visibility = Visibility.Collapsed; }
        else { SourceImagePreview.Source = ImageCodec.ToBitmap(img.Png, 360); SourceImagePreview.Visibility = Visibility.Visible; }
    }

    public void SelectMode(string mode)
    {
        _currentMode = mode is TranslateMode.Explain or TranslateMode.Polish ? mode : TranslateMode.Translate;
        UpdateModeVisuals();
        UpdateContextPill();
    }

    public void SetAnswer(string text)
    {
        _answerText = text ?? "";
        RenderAnswer(0);
        if (!_busy && _answerText.Length > 0) FitContentHeight();
    }

    public void AppendAnswer(string delta)
    {
        bool atBottom = AnswerBox.VerticalOffset + AnswerBox.ViewportHeight >= AnswerBox.ExtentHeight - 24;
        double offset = AnswerBox.VerticalOffset;
        _answerText += delta;
        RenderAnswer(atBottom ? double.MaxValue : offset);
    }

    public void SetBusy(bool busy, string status)
    {
        _busy = busy;
        BtnSend.IsEnabled = !busy;
        BtnCopy.IsEnabled = !busy;
        BtnSaveTerm.IsEnabled = !busy;
        MetaStatusText.Text = status;
        _visualState = busy ? "busy" : status.Contains("未完成") || status.Contains("失败") ? "error" : "idle";
        UpdateStatusDot();
        if (!busy) FitContentHeight();
    }

    public void SetVisualState(string state)
    {
        _visualState = state;
        UpdateStatusDot();
    }

    private void UpdateStatusDot()
    {
        if (_statusDot is null) return;
        _statusDot.Fill = _visualState switch
        {
            "busy" => new SolidColorBrush(WpfColor.FromRgb(230, 159, 45)),
            "error" => ThemeManager.Brush("Status.Danger"),
            "success" => ThemeManager.Brush("Status.Success"),
            _ => ThemeManager.Brush("Accent.Primary")
        };
    }

    public void SetRecovery(bool visible, bool showWebsiteBtn)
    {
        RecoveryRow.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        BtnRecoverWeb.Visibility = showWebsiteBtn ? Visibility.Visible : Visibility.Collapsed;
    }

    public void SetReadingSession(ReadingSession? session)
    {
        _readingSession = session;
        ReadingMaterialPills.Children.Clear();
        if (session is null)
        {
            ReadingStrip.Visibility = Visibility.Collapsed;
            FollowInput.Tag = "继续追问这段…  Enter 发送";
            return;
        }
        ReadingStrip.Visibility = Visibility.Visible;
        FollowInput.Tag = "针对已添加材料提问…  Enter 发送";
        if (session.Materials.Count == 0)
        {
            ReadingMaterialPills.Children.Add(new TextBlock { Text = "尚未添加材料，点击 📎 或拖入图片", FontSize = 11, Foreground = ThemeManager.Brush("Accent.Primary") });
        }
        else
        {
            foreach (var m in session.Materials)
            {
                string label = (m.Image is not null ? "🖼 " : "") + ReadingNames.Label(session.Materials, m);
                var pill = new Border { Background = ThemeManager.Brush("Surface.Elevated"), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 5, 2) };
                pill.Child = new TextBlock { Text = label, FontSize = 11, Foreground = ThemeManager.Brush("Text.Primary") };
                ReadingMaterialPills.Children.Add(pill);
            }
        }
    }

    public void RestoreFollowText(string q) { if (string.IsNullOrWhiteSpace(FollowInput.Text) && !string.IsNullOrWhiteSpace(q)) FollowInput.Text = q; }

    public void ToggleExpanded()
    {
        _customSize = false;
        _expanded = !_expanded;
        Width = _expanded ? 580 : 448;
        Height = _expanded ? 660 : 492;
        BtnExpand.Content = _expanded ? "↙" : "↗";
        BtnExpand.ToolTip = _expanded ? "收回紧凑浮窗 · Ctrl+E" : "展开沉浸阅读 · Ctrl+E";
        if (!_busy) FitContentHeight();
    }

    public void ToggleAaPopover()
    {
        bool open = AaPopover.Visibility != Visibility.Visible;
        AaBackdrop.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        AaPopover.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        BtnAa.Background = open ? ThemeManager.Brush("Accent.Soft") : WpfBrushes.Transparent;
        BtnAa.Foreground = open ? ThemeManager.Brush("Accent.Primary") : ThemeManager.Brush("Text.Secondary");
        if (open) SyncAaPopover();
    }

    public void CloseAaPopover()
    {
        if (AaPopover.Visibility != Visibility.Visible) return;
        AaBackdrop.Visibility = Visibility.Collapsed;
        AaPopover.Visibility = Visibility.Collapsed;
        BtnAa.Background = WpfBrushes.Transparent;
        BtnAa.Foreground = ThemeManager.Brush("Text.Secondary");
    }

    private void SyncAaPopover()
    {
        _syncingAa = true;
        try
        {
            var active = ThemeManager.Brush("Accent.Primary");
            var soft = ThemeManager.Brush("Accent.Soft");
            var normalBorder = ThemeManager.Brush("Border.Hairline");
            var normalBg = ThemeManager.Brush("Surface.Subtle");
            var fg = ThemeManager.Brush("Text.Primary");

            void StyleSwatch(Border b, bool on)
            {
                b.BorderBrush = on ? active : normalBorder;
                b.Background = on ? soft : normalBg;
            }
            StyleSwatch(SwOcean, _settings.UiTheme == "ocean");
            StyleSwatch(SwPaper, _settings.UiTheme == "paper");
            StyleSwatch(SwInk, _settings.UiTheme == "ink");
            StyleSwatch(SwSystem, _settings.UiTheme == "system");

            CmbQuickFont.SelectedItem = FontCatalog.FindOrFallback(_settings.ReadingFontFamily, _settings.SerifReading);
            TxtQuickFontSize.Text = $"{_settings.ReadingFontSize} px";
            BtnFontDown.IsEnabled = _settings.ReadingFontSize > 12;
            BtnFontUp.IsEnabled = _settings.ReadingFontSize < 24;

            void StyleChip(System.Windows.Controls.Button b, bool on)
            {
                b.Background = on ? soft : normalBg;
                b.Foreground = on ? active : fg;
                b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            }
            StyleChip(BtnSpaceTight, _settings.ReadingLineSpacing < 1.56);
            StyleChip(BtnSpaceNormal, _settings.ReadingLineSpacing is >= 1.56 and <= 1.82);
            StyleChip(BtnSpaceLoose, _settings.ReadingLineSpacing > 1.82);

            int wm = _settings.PaperWatermark ? _settings.WatermarkOpacity : 0;
            StyleChip(BtnWmOff, wm <= 0);
            StyleChip(BtnWmLight, wm is > 0 and <= 14);
            StyleChip(BtnWmMed, wm is > 14 and <= 21);
            StyleChip(BtnWmRich, wm > 21);
        }
        finally { _syncingAa = false; }
    }

    private void UpdateModeVisuals()
    {
        var activeBg = ThemeManager.Brush("Accent.Primary");
        var activeFg = ThemeManager.Brush("Accent.Foreground");
        var idleFg = ThemeManager.Brush("Text.Secondary");

        void StyleBtn(System.Windows.Controls.Button btn, bool on)
        {
            btn.Background = on ? activeBg : WpfBrushes.Transparent;
            btn.Foreground = on ? activeFg : idleFg;
            btn.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }
        StyleBtn(BtnModeTranslate, _currentMode == TranslateMode.Translate);
        StyleBtn(BtnModeExplain, _currentMode == TranslateMode.Explain);
        StyleBtn(BtnModePolish, _currentMode == TranslateMode.Polish);
    }

    private void UpdateContextPill()
    {
        if (_currentMode == TranslateMode.Polish)
        {
            BtnContextPill.Content = $"风格：{LanguageEngine.PolishStyleShort(_settings.PolishStyle)} ▾";
            BtnContextPill.ToolTip = "左键循环润色风格 · 右键选择全部风格";
        }
        else
        {
            BtnContextPill.Content = $"{LanguageEngine.TargetShort(_settings.TargetLanguage)} ▾";
            BtnContextPill.ToolTip = "左键切换翻译方向（Ctrl+D）· 右键选择全部语言";
        }
    }

    private void UpdatePinVisual()
    {
        PinIcon.Stroke = ThemeManager.Brush(_pinned ? "Accent.Primary" : "Text.Secondary");
        PinIcon.Fill = _pinned ? ThemeManager.Brush("Accent.Soft") : WpfBrushes.Transparent;
        BtnPin.Background = _pinned ? ThemeManager.Brush("Accent.Soft") : WpfBrushes.Transparent;
        BtnPin.ToolTip = _pinned ? "取消固定 · Ctrl+P" : "固定浮窗 · Ctrl+P";
    }

    private void RenderSource()
    {
        SourceBlock.Inlines.Clear();
        SourceBlock.Text = string.IsNullOrEmpty(_sourceText) ? "选中任意段落即可翻译、解释或润色。" : _sourceText;
        var matches = _termMatcher.Find(_sourceText);
        if (matches.Count > 0)
        {
            AcademicMarkdownRenderer.DecorateInlines(SourceBlock.Inlines, _termMatcher, e => TermClicked?.Invoke(e));
            TermCountText.Text = $"{matches.Select(m => m.Entry.Id).Distinct().Count()} 术语";
            TermCountBadge.Visibility = Visibility.Visible;
        }
        else TermCountBadge.Visibility = Visibility.Collapsed;
    }

    private void RenderAnswer(double scrollOffset)
    {
        var doc = AcademicMarkdownRenderer.Render(_answerText, Math.Max(220, Width - 74), _settings);
        AcademicMarkdownRenderer.DecorateTerms(doc, _termMatcher, e => TermClicked?.Invoke(e));
        AnswerBox.Document = doc;
        AnswerBox.UpdateLayout();
        if (scrollOffset == double.MaxValue) AnswerBox.ScrollToEnd();
        else AnswerBox.ScrollToVerticalOffset(scrollOffset);
    }

    private void FitContentHeight()
    {
        if (_expanded || _customSize || _busy) return;
        var ft = new FormattedText(_answerText, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface(AcademicMarkdownRenderer.ResolveReadingFont(_settings), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            _settings.ReadingFontSize, WpfBrushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(240, Width - 76),
            LineHeight = _settings.ReadingFontSize * _settings.ReadingLineSpacing
        };
        Height = Math.Clamp(ft.Height + 252, 360, 540);
    }

    private void OnWindowKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (AaPopover.Visibility == Visibility.Visible) { CloseAaPopover(); return; }
            if (EscapePreviewRequested?.Invoke() != true) DismissRequested?.Invoke();
            return;
        }
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        switch (e.Key)
        {
            case Key.D1: ModeRequested?.Invoke(TranslateMode.Translate); e.Handled = true; break;
            case Key.D2: ModeRequested?.Invoke(TranslateMode.Explain); e.Handled = true; break;
            case Key.D3: ModeRequested?.Invoke(TranslateMode.Polish); e.Handled = true; break;
            case Key.D: CycleTargetLanguage(); e.Handled = true; break;
            case Key.P: _pinned = !_pinned; UpdatePinVisual(); e.Handled = true; break;
            case Key.E: ToggleExpanded(); e.Handled = true; break;
            case Key.R: RetryRequested?.Invoke(); e.Handled = true; break;
            case Key.S when !_busy: FavoriteRequested?.Invoke(); e.Handled = true; break;
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Shift) != 0: CopyText(true); e.Handled = true; break;
        }
    }

    private void CycleTargetLanguage()
    {
        string next = _settings.TargetLanguage switch { "auto" => "en", "en" => "zh-CN", _ => "auto" };
        TargetLanguageRequested?.Invoke(next);
    }

    private void CyclePolishStyle()
    {
        string next = _settings.PolishStyle switch { "academic" => "natural", "natural" => "concise", "concise" => "polite", _ => "academic" };
        PolishStyleRequested?.Invoke(next);
    }

    // Aa Quick Popover Handlers
    private void OnAaClick(object sender, RoutedEventArgs e) => ToggleAaPopover();
    private void OnAaCloseClick(object sender, RoutedEventArgs e) => CloseAaPopover();
    private void OnAaBackdropClick(object sender, MouseButtonEventArgs e) { CloseAaPopover(); e.Handled = true; }
    private void OnSwatchOcean(object sender, MouseButtonEventArgs e) => ThemeRequested?.Invoke("ocean");
    private void OnSwatchPaper(object sender, MouseButtonEventArgs e) => ThemeRequested?.Invoke("paper");
    private void OnSwatchInk(object sender, MouseButtonEventArgs e) => ThemeRequested?.Invoke("ink");
    private void OnSwatchSystem(object sender, MouseButtonEventArgs e) => ThemeRequested?.Invoke("system");

    private void OnQuickFontChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingAa || CmbQuickFont.SelectedItem is not FontChoice choice) return;
        FontFamilyRequested?.Invoke(choice.Id);
    }

    private void OnFontSizeDown(object sender, RoutedEventArgs e) => TypographyChanged?.Invoke(Math.Clamp(_settings.ReadingFontSize - 1, 12, 24), _settings.ReadingLineSpacing);
    private void OnFontSizeUp(object sender, RoutedEventArgs e) => TypographyChanged?.Invoke(Math.Clamp(_settings.ReadingFontSize + 1, 12, 24), _settings.ReadingLineSpacing);
    private void OnSpaceTight(object sender, RoutedEventArgs e) => TypographyChanged?.Invoke(_settings.ReadingFontSize, 1.48);
    private void OnSpaceNormal(object sender, RoutedEventArgs e) => TypographyChanged?.Invoke(_settings.ReadingFontSize, 1.72);
    private void OnSpaceLoose(object sender, RoutedEventArgs e) => TypographyChanged?.Invoke(_settings.ReadingFontSize, 1.92);
    private void OnWmOff(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(false, 0, null);
    private void OnWmLight(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(true, 12, _settings.BackgroundTheme == "none" ? "thinking" : null);
    private void OnWmMed(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(true, 18, _settings.BackgroundTheme == "none" ? "thinking" : null);
    private void OnWmRich(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(true, 26, _settings.BackgroundTheme == "none" ? "thinking" : null);

    private void OnBrandAvatarClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BtnBrandAvatar, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = $"大肥译 v{AppMeta.Version} · {PromptEngine.ProviderCaption(_settings)}", IsEnabled = false });
        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("打开字体与皮肤面板 (Aa)", ToggleAaPopover, icon: "theme"));
        menu.Items.Add(ThemeManager.MakeMenuItem("切换 · 思考大肥鱼立绘", () => WatermarkRequested?.Invoke(true, Math.Max(14, _settings.WatermarkOpacity), "thinking"), true, _settings.PaperWatermark && _settings.BackgroundTheme == "thinking"));
        menu.Items.Add(ThemeManager.MakeMenuItem("切换 · 气鼓鼓肥鱼立绘", () => WatermarkRequested?.Invoke(true, Math.Max(14, _settings.WatermarkOpacity), "angry"), true, _settings.PaperWatermark && _settings.BackgroundTheme == "angry"));
        menu.Items.Add(ThemeManager.MakeMenuItem("切换 · 大肥鱼头像水印", () => WatermarkRequested?.Invoke(true, Math.Max(14, _settings.WatermarkOpacity), "portrait"), true, _settings.PaperWatermark && _settings.BackgroundTheme == "portrait"));
        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("打开设置中心…", () => SettingsRequested?.Invoke(), icon: "settings"));
        menu.IsOpen = true;
    }

    private void OnModeTranslate(object sender, RoutedEventArgs e) => ModeRequested?.Invoke(TranslateMode.Translate);
    private void OnModeExplain(object sender, RoutedEventArgs e) => ModeRequested?.Invoke(TranslateMode.Explain);
    private void OnModePolish(object sender, RoutedEventArgs e) => ModeRequested?.Invoke(TranslateMode.Polish);
    private void OnPinClick(object sender, RoutedEventArgs e) { _pinned = !_pinned; UpdatePinVisual(); }
    private void OnExpandClick(object sender, RoutedEventArgs e) => ToggleExpanded();
    private void OnCloseClick(object sender, RoutedEventArgs e) => DismissRequested?.Invoke();
    private void OnRetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();
    private void OnRecoverWebClick(object sender, RoutedEventArgs e) => WebsiteRecoveryRequested?.Invoke();
    private void OnFavoriteClick(object sender, RoutedEventArgs e) => FavoriteRequested?.Invoke();
    private void OnTermsRightClick(object sender, MouseButtonEventArgs e) { TermsRequested?.Invoke(); e.Handled = true; }
    private void OnOpenReadingManager(object sender, RoutedEventArgs e) => ReadingManagerRequested?.Invoke();
    private void OnExitReadingMode(object sender, RoutedEventArgs e) => ExitReadingRequested?.Invoke();

    private void OnToggleSource(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Documents.Run) return;
        _sourceOpen = !_sourceOpen;
        SourceScroll.MaxHeight = _sourceOpen ? 120 : 22;
        SourceChevron.Text = _sourceOpen ? "▴" : "▾";
    }

    private void OnContextPillClick(object sender, RoutedEventArgs e)
    {
        if (_currentMode == TranslateMode.Polish) CyclePolishStyle();
        else CycleTargetLanguage();
    }

    private void OnContextPillRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_currentMode == TranslateMode.Polish) ShowPolishStyleMenu(BtnContextPill);
        else ShowTargetMenu(BtnContextPill);
        e.Handled = true;
    }

    private void OnPolishStyleRightClick(object sender, MouseButtonEventArgs e)
    {
        ShowPolishStyleMenu(BtnModePolish);
        e.Handled = true;
    }

    private void ShowTargetMenu(UIElement target)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "翻译目标方向", IsEnabled = false });
        foreach (string code in new[] { "auto", "zh-CN", "en", "ja" })
        {
            string c = code;
            menu.Items.Add(ThemeManager.MakeMenuItem(LanguageEngine.TargetName(c), () => TargetLanguageRequested?.Invoke(c), true, _settings.TargetLanguage == c));
        }
        menu.IsOpen = true;
    }

    private void ShowPolishStyleMenu(UIElement target)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "润色风格（保持原语言）", IsEnabled = false });
        foreach (string st in new[] { "academic", "natural", "concise", "polite" })
        {
            string s = st;
            menu.Items.Add(ThemeManager.MakeMenuItem(LanguageEngine.PolishStyleName(s), () => PolishStyleRequested?.Invoke(s), true, _settings.PolishStyle == s));
        }
        menu.IsOpen = true;
    }

    public void ShowHistoryMenu()
    {
        var menu = new ContextMenu { PlacementTarget = BtnMore, Placement = PlacementMode.Bottom, MaxWidth = 420 };
        menu.Items.Add(new MenuItem { Header = _recent.Count == 0 ? "暂无历史记录" : $"最近 {_recent.Count} 条 · 点击重看", IsEnabled = false });
        foreach (var r in _recent)
        {
            var saved = r;
            string preview = saved.Source.Replace('\r', ' ').Replace('\n', ' ');
            if (preview.Length > 26) preview = preview[..26] + "…";
            string stamp = DateTime.TryParse(saved.UpdatedUtc ?? saved.CreatedUtc, null, DateTimeStyles.RoundtripKind, out var dt) ? dt.ToLocalTime().ToString("MM-dd HH:mm") + "  " : "";
            string tag = saved.Mode == TranslateMode.Polish ? "润" : saved.Mode == TranslateMode.Explain ? "解" : "译";
            var item = new MenuItem { Header = new TextBlock { Text = $"{stamp}[{tag}] {preview}", MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis } };
            item.Click += (_, _) => RecentRequested?.Invoke(saved);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var clear = ThemeManager.MakeMenuItem("清空历史记录", () => ClearHistoryRequested?.Invoke());
        clear.IsEnabled = _recent.Count > 0;
        menu.Items.Add(clear);
        menu.IsOpen = true;
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BtnMore, Placement = PlacementMode.Bottom };

        var themeSub = new MenuItem { Header = "大肥鱼皮肤", Icon = MenuIcons.Create("theme") };
        themeSub.Items.Add(ThemeManager.MakeMenuItem("海盐肥鱼 Ocean（推荐）", () => ThemeRequested?.Invoke("ocean"), true, _settings.UiTheme == "ocean"));
        themeSub.Items.Add(ThemeManager.MakeMenuItem("晨汐宣纸 Paper（暖白）", () => ThemeRequested?.Invoke("paper"), true, _settings.UiTheme == "paper"));
        themeSub.Items.Add(ThemeManager.MakeMenuItem("深海墨夜 Ink（夜读）", () => ThemeRequested?.Invoke("ink"), true, _settings.UiTheme == "ink"));
        themeSub.Items.Add(ThemeManager.MakeMenuItem("跟随 Windows 明暗", () => ThemeRequested?.Invoke("system"), true, _settings.UiTheme == "system"));
        menu.Items.Add(themeSub);

        var fontSub = new MenuItem { Header = $"阅读字体 · {FontPresets.DisplayName(_settings.ReadingFontFamily)}", Icon = MenuIcons.Create("size") };
        foreach (var preset in FontPresets.All)
        {
            string id = preset.Id;
            fontSub.Items.Add(ThemeManager.MakeMenuItem(preset.Label, () => FontFamilyRequested?.Invoke(id), true,
                string.Equals(_settings.ReadingFontFamily, id, StringComparison.OrdinalIgnoreCase)));
        }
        fontSub.Items.Add(new Separator());
        fontSub.Items.Add(ThemeManager.MakeMenuItem("更多系统字体与细调 (Aa)…", ToggleAaPopover));
        menu.Items.Add(fontSub);

        var modelSub = new MenuItem { Header = $"模型 · {PromptEngine.ProviderCaption(_settings)}", Icon = MenuIcons.Create("actions") };
        foreach (string m in new[] { "deepseek-flash", "deepseek-v4-pro" })
        {
            string model = m;
            modelSub.Items.Add(ThemeManager.MakeMenuItem(m == "deepseek-flash" ? "API · Flash（日常高速）" : "API · Pro（复杂推理）",
                () => ServiceRequested?.Invoke("api", model, _settings.Thinking), true, _settings.Service == "api" && _settings.Model == model));
        }
        modelSub.Items.Add(ThemeManager.MakeMenuItem("DeepSeek 官网账号", () => ServiceRequested?.Invoke("web", _settings.Model, _settings.Thinking), true, _settings.Service == "web"));
        modelSub.Items.Add(new Separator());
        var thinkItem = ThemeManager.MakeMenuItem("深度思考", () => ServiceRequested?.Invoke(_settings.Service, _settings.Model, !_settings.Thinking), true, _settings.Thinking);
        thinkItem.IsEnabled = _settings.Service == "web" || PromptEngine.SupportsThinking(_settings.Model);
        modelSub.Items.Add(thinkItem);
        menu.Items.Add(modelSub);

        var modeSub = new MenuItem { Header = "划词模式", Icon = MenuIcons.Create("label") };
        foreach (var (lbl, m) in new[] { ("选中 → 小胶囊", "button"), ("选中 → 自动翻译", "auto"), ("剪贴板自动翻译", "clipboard"), ("仅陪伴（关划词）", "companion") })
        {
            string mode = m;
            modeSub.Items.Add(ThemeManager.MakeMenuItem(lbl, () => TriggerModeRequested?.Invoke(mode), true, _settings.Mode == mode));
        }
        menu.Items.Add(modeSub);

        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("最近 30 条历史", ShowHistoryMenu, icon: "history"));
        menu.Items.Add(ThemeManager.MakeMenuItem("打开术语本", () => TermsRequested?.Invoke(), icon: "bookmark"));
        menu.Items.Add(ThemeManager.MakeMenuItem("屏幕识字 / 框图公式", () => ScreenRequested?.Invoke(), icon: "screen", shortcut: $"Ctrl+Alt+{_settings.OcrKey}"));
        menu.Items.Add(ThemeManager.MakeMenuItem("多材料图文提问", () => ReadingManagerRequested?.Invoke(), icon: "result"));
        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("设置…", () => SettingsRequested?.Invoke(), icon: "settings"));
        menu.IsOpen = true;
    }

    private void OnAttachClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BtnAttach, Placement = PlacementMode.Top };
        menu.Items.Add(ThemeManager.MakeMenuItem("加入当前选中文字", () => JoinTextRequested?.Invoke(), icon: "label"));
        menu.Items.Add(ThemeManager.MakeMenuItem("从文件选择图片…", () => AddImageFileRequested?.Invoke(), icon: "screen"));
        menu.Items.Add(ThemeManager.MakeMenuItem("粘贴剪贴板图片", () => AddImageClipboardRequested?.Invoke(), icon: "clipboard"));
        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("打开材料与专题管理", () => ReadingManagerRequested?.Invoke(), icon: "result"));
        menu.IsOpen = true;
    }

    private void CopyText(bool bilingual)
    {
        if (_busy || string.IsNullOrWhiteSpace(_answerText)) return;
        try { WpfClipboard.SetText(bilingual ? _sourceText + "\n\n" + _answerText : _answerText); MetaStatusText.Text = bilingual ? "已复制双语" : "已复制译文"; }
        catch { MetaStatusText.Text = "剪贴板忙，请重试"; }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e) => CopyText(false);
    private void OnCopyRightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BtnCopy, Placement = PlacementMode.Top };
        menu.Items.Add(ThemeManager.MakeMenuItem("复制结果", () => CopyText(false)));
        menu.Items.Add(ThemeManager.MakeMenuItem("复制双语", () => CopyText(true), shortcut: "Ctrl+Shift+C"));
        menu.Items.Add(ThemeManager.MakeMenuItem("复制原文", () => { try { WpfClipboard.SetText(_sourceText); MetaStatusText.Text = "已复制原文"; } catch { } }));
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void OnFollowKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.IsKeyDown(Key.LeftShift)) { SubmitFollow(); e.Handled = true; }
    }

    private void OnSendFollow(object sender, RoutedEventArgs e) => SubmitFollow();

    private void SubmitFollow()
    {
        if (!BtnSend.IsEnabled || string.IsNullOrWhiteSpace(FollowInput.Text)) return;
        string q = FollowInput.Text.Trim();
        FollowRequested?.Invoke(q);
        if (_busy && FollowInput.Text.Trim() == q) FollowInput.Clear();
    }

    private void OnPreviewDragOver(object sender, WpfDragEventArgs e)
    {
        bool ok = HasDroppedImages(e.Data);
        e.Effects = ok ? WpfDragDropEffects.Copy : WpfDragDropEffects.None;
        e.Handled = true;
    }

    private void OnPreviewDrop(object sender, WpfDragEventArgs e)
    {
        if (!HasDroppedImages(e.Data)) return;
        e.Handled = true;
        ImagesDropped?.Invoke(e.Data);
    }

    private void OnFollowPasteExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command == ApplicationCommands.Paste && PasteImageRequested?.Invoke() == true) e.Handled = true;
    }

    private static bool HasDroppedImages(WpfDataObject? data)
    {
        if (data is null) return false;
        if (data.GetDataPresent(WpfDataFormats.Bitmap)) return true;
        if (data.GetDataPresent(WpfDataFormats.FileDrop) && data.GetData(WpfDataFormats.FileDrop) is string[] files)
            return files.Length > 0 && files.All(ImageCodec.IsImageFile);
        return false;
    }

    // Speech
    private SpeechReader EnsureSpeech()
    {
        if (_speech is null)
        {
            _speech = new SpeechReader(() => new WindowsSpeechEngine(), action =>
            {
                if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
                    Dispatcher.BeginInvoke(action);
            });
            _speech.Changed += RefreshSpeechUi;
        }
        return _speech;
    }

    private void RefreshSpeechUi()
    {
        bool speaking = _speech is { IsSpeaking: true };
        BtnSpeak.Content = speaking ? "停止" : "朗读";
        string err = _speech?.ErrorCode ?? "";
        string msg = err switch
        {
            "empty-text" => "无有效文字可朗读（公式与链接已跳过）。",
            "missing-chinese-voice" => "未检测到中文语音包。",
            "missing-english-voice" => "未检测到英文语音包。",
            "missing-voice" => "所选语音不可用，请右键重新选择。",
            "" => "",
            _ => "本机朗读暂不可用。"
        };
        SpeechNoticeText.Text = msg;
        SpeechNoticeText.Visibility = msg.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    public void StopSpeech() => _speech?.Stop();

    public void DisposeSpeech()
    {
        if (_speechMenu is not null) _speechMenu.IsOpen = false;
        if (_speech is not null) { _speech.Changed -= RefreshSpeechUi; _speech.Dispose(); _speech = null; }
        RefreshSpeechUi();
    }

    private void ReadSpeech(string kind)
    {
        var reader = EnsureSpeech();
        if (kind == "stop" || (kind == "default" && reader.IsSpeaking)) { reader.Stop(); return; }
        string sel = SelectedAnswerText;
        if (kind == "default") kind = !_busy && sel.Length > 0 ? "selection" : "source";
        if (kind is "answer" or "selection" && _busy) return;
        string text = kind == "answer" ? _answerText : kind == "selection" ? sel : _sourceText;
        reader.Read(text, kind is "answer" or "selection", _settings.SpeechVoice, _settings.SpeechRate);
    }

    private void OnSpeakClick(object sender, RoutedEventArgs e) => ReadSpeech("default");

    private void OnSpeakRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_speechMenu is not null) _speechMenu.IsOpen = false;
        var menu = new ContextMenu { PlacementTarget = BtnSpeak, Placement = PlacementMode.Top };
        _speechMenu = menu;
        string sel = SelectedAnswerText;
        var src = ThemeManager.MakeMenuItem("朗读原文", () => ReadSpeech("source")); src.IsEnabled = !string.IsNullOrWhiteSpace(_sourceText); menu.Items.Add(src);
        var ans = ThemeManager.MakeMenuItem("朗读回答", () => ReadSpeech("answer")); ans.IsEnabled = !_busy && !string.IsNullOrWhiteSpace(_answerText); menu.Items.Add(ans);
        var part = ThemeManager.MakeMenuItem("朗读选中部分", () => ReadSpeech("selection")); part.IsEnabled = !_busy && sel.Length > 0; menu.Items.Add(part);
        var stop = ThemeManager.MakeMenuItem("停止朗读", () => ReadSpeech("stop")); stop.IsEnabled = _speech is { IsSpeaking: true }; menu.Items.Add(stop);
        menu.Items.Add(new Separator());
        var voices = new MenuItem { Header = "语音" };
        voices.Items.Add(ThemeManager.MakeMenuItem("自动按语言", () => SpeechPreferencesChanged?.Invoke("", _settings.SpeechRate), true, string.IsNullOrEmpty(_settings.SpeechVoice)));
        foreach (var v in EnsureSpeech().Voices)
        {
            string name = v.Name;
            voices.Items.Add(ThemeManager.MakeMenuItem($"{v.Name} · {v.Language}", () => SpeechPreferencesChanged?.Invoke(name, _settings.SpeechRate), true, _settings.SpeechVoice == name));
        }
        menu.Items.Add(voices);
        var rates = new MenuItem { Header = "语速" };
        foreach (var (lbl, r) in new[] { ("慢速", -3), ("正常", 0), ("快速", 3) })
        {
            int rate = r;
            rates.Items.Add(ThemeManager.MakeMenuItem(lbl, () => SpeechPreferencesChanged?.Invoke(_settings.SpeechVoice, rate), true, _settings.SpeechRate == rate));
        }
        menu.Items.Add(rates);
        menu.IsOpen = true;
        e.Handled = true;
    }
}
