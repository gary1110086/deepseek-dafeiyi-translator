using System.Diagnostics;
using System.Globalization;
using System.Text;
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
    public event Action<string, string?>? ExplainStrategyRequested;
    public event Action? AgentSettingsRequested;
    public event Action<string>? FollowRequested;
    public event Action<string>? ThemeRequested;
    public event Action<string>? FontFamilyRequested;
    public event Action<int, double>? TypographyChanged;
    public event Action<bool, int, string?>? WatermarkRequested;
    public event Action<string, int>? SpeechPreferencesChanged;
    public event Action<string, string, bool>? ServiceRequested;
    public event Action<CachedResult>? RecentRequested;
    public event Action<TermEntry>? TermClicked;
    public event Action<WpfDataObject>? ImagesDropped;
    public event Func<bool>? PasteImageRequested;
    public event Func<bool>? EscapePreviewRequested;
    public event Action<string>? ReplaceRequested;
    public event Action? ToggleRawSourceRequested;
    public event Action? DismissRequested, SettingsRequested, RetryRequested, StopRequested, ScreenRequested, WebsiteRecoveryRequested, ClearHistoryRequested, FavoriteRequested, TermsRequested, JoinTextRequested, ReadingManagerRequested, ExitReadingRequested, AddImageFileRequested, AddImageClipboardRequested;

    private AppSettings _settings = new();
    private TermMatcher _termMatcher = new([]);
    private List<CachedResult> _recent = [];
    private readonly List<AgentTraceEvent> _traceSteps = [];
    private readonly List<SearchSource> _sources = [];
    private string _sourceText = "";
    private string _answerText = "";
    private string _reasoningText = "";
    private string _currentMode = TranslateMode.Translate;
    private string _visualState = "idle";
    private bool _pinned, _expanded, _customSize, _sourceOpen, _busy, _syncingAa, _peekHover, _diffMode, _canReplace, _reasoningExpanded = true, _reasoningManual, _sourcesExpanded = true;
    private SpeechReader? _speech;
    private ContextMenu? _speechMenu;
    private ReadingSession? _readingSession;
    private ImageBrush? _headerWhaleBrush;
    private Ellipse? _headerWhaleFallback;
    private Ellipse? _statusDot;
    private readonly Action _onThemeChanged;

    public bool Pinned => _pinned;
    public string CurrentMode => _currentMode;
    public string SourceText => _sourceText;
    public string AnswerText => _answerText;
    public string ReasoningContent => _reasoningText;
    public bool ReasoningVisible => ReasoningCard.Visibility == Visibility.Visible;
    public bool ReasoningExpanded => ReasoningScroll.Visibility == Visibility.Visible;
    public int TraceStepsCount => _traceSteps.Count;
    public int SourcesCount => _sources.Count;
    public bool SourcesVisible => SourcesTray.Visibility == Visibility.Visible;
    public bool DiffModeActive => _diffMode;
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

        _onThemeChanged = () => Dispatcher.BeginInvoke(() =>
        {
            UpdateModeVisuals();
            UpdatePinVisual();
            UpdateStatusDot();
            UpdateActionButtons();
            ApplyArtworkDecoration();
            SyncAaPopover();
            RenderTraceSteps();
            RenderSources();
            RenderSource();
            RenderAnswer(AnswerBox.VerticalOffset);
        });
        ThemeManager.ThemeChanged += _onThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= _onThemeChanged;

        WindowResizeHelper.Attach(this, () => _customSize = true, CardHost);
        UpdateModeVisuals();
        UpdateStatusDot();
        ApplyArtworkDecoration();
        SyncAaPopover();
        SetAnswer("选中任意段落即可翻译、解释或润色。");
    }

    public void ApplySettings(AppSettings s)
    {
        _settings = s.Clone();
        _settings.Normalize();
        ApplyArtworkDecoration();
        UpdateContextPill();
        SyncAaPopover();
        RenderSource();
        RenderAnswer(AnswerBox.VerticalOffset);
    }

    private string EffectiveDecorStyle =>
        !_settings.PaperWatermark ? "none" : _settings.BackgroundTheme;

    private void ApplyArtworkDecoration()
    {
        string style = EffectiveDecorStyle;
        bool wasPeek = PeekWing.Visibility == Visibility.Visible;
        bool isPeek = style == "peek" && BrandArtwork.PeekSprite("idle") is not null;

        PeekWing.Visibility = isPeek ? Visibility.Visible : Visibility.Collapsed;
        CutoutLayer.Visibility = style == "cutout" ? Visibility.Visible : Visibility.Collapsed;
        WaveLayer.Visibility = style == "wave" ? Visibility.Visible : Visibility.Collapsed;

        if (style == "cutout")
        {
            CutoutImg.Source = BrandArtwork.CutoutPortrait;
            CutoutImg.Opacity = ThemeManager.IsInk ? 0.14 : 0.19;
        }
        UpdatePeekSprite();

        if (wasPeek != isPeek && !_customSize)
            Width = (_expanded ? 580 : 448) + (isPeek ? 64 : 0);
    }

    private void UpdatePeekSprite()
    {
        if (PeekWing.Visibility != Visibility.Visible) return;
        string mood = _peekHover || _visualState == "success" ? "happy" : _visualState == "busy" ? "busy" : "idle";
        PeekImg.Source = BrandArtwork.PeekSprite(mood);
    }

    public void SetTerms(IEnumerable<TermEntry> terms)
    {
        _termMatcher = new TermMatcher(terms);
        RenderSource();
        RenderAnswer(AnswerBox.VerticalOffset);
    }

    public void SetRecent(IReadOnlyList<CachedResult> items) => _recent = items.ToList();

    public void SetSource(string? text, bool healedPdf = false)
    {
        SetImage(null);
        if (_sourceText != text) { _sourceOpen = false; SourceBlock.TextWrapping = TextWrapping.NoWrap; SourceScroll.MaxHeight = 20; SourceChevron.Text = "▾"; }
        _sourceText = text ?? "";
        HealedBadge.Visibility = healedPdf ? Visibility.Visible : Visibility.Collapsed;
        RenderSource();
    }

    public void SetCanReplace(bool canReplace)
    {
        _canReplace = canReplace;
        UpdateActionButtons();
    }

    public void ClearReasoning()
    {
        _reasoningText = "";
        _traceSteps.Clear();
        _reasoningManual = false;
        _reasoningExpanded = true;
        TraceItemsPanel.Children.Clear();
        ReasoningText.Text = "";
        ReasoningText.Visibility = Visibility.Collapsed;
        ReasoningDot.Fill = ThemeManager.Brush("Accent.Primary");
        ReasoningTitle.Foreground = ThemeManager.Brush("Accent.Primary");
        ReasoningCard.Visibility = Visibility.Collapsed;
        ReasoningScroll.Visibility = Visibility.Visible;
        ReasoningChevron.Text = "▴";
    }

    public void ClearSources()
    {
        _sources.Clear();
        SourcesPanel.Children.Clear();
        SourcesTray.Visibility = Visibility.Collapsed;
        _sourcesExpanded = true;
        SourcesScroll.Visibility = Visibility.Visible;
        BtnToggleSources.Content = "收起 ▴";
    }

    public void UpsertTraceStep(AgentTraceEvent trace, double elapsedSec)
    {
        if (trace is null) return;
        int idx = _traceSteps.FindIndex(t => string.Equals(t.StepId, trace.StepId, StringComparison.Ordinal));
        if (idx >= 0) _traceSteps[idx] = trace;
        else _traceSteps.Add(trace);

        RenderTraceSteps();
        ReasoningDot.Fill = ThemeManager.Brush("Accent.Primary");
        ReasoningTitle.Foreground = ThemeManager.Brush("Accent.Primary");
        ReasoningTitle.Text = $"{trace.Icon} {trace.Label} · {elapsedSec:0.0}s";
        if (ReasoningCard.Visibility != Visibility.Visible)
        {
            ReasoningCard.Visibility = Visibility.Visible;
            if (!_reasoningManual) SetReasoningExpanded(true);
        }
        if (_reasoningExpanded) ReasoningScroll.ScrollToEnd();
    }

    public void AddSource(SearchSource source)
    {
        if (source is null) return;
        if (!string.IsNullOrEmpty(source.Url) && _sources.Any(s => string.Equals(s.Url, source.Url, StringComparison.OrdinalIgnoreCase)))
            return;
        _sources.Add(source);
        RenderSources();
    }

    public void SetSources(IReadOnlyList<SearchSource>? sources)
    {
        ClearSources();
        if (sources is null || sources.Count == 0) return;
        foreach (var s in sources) AddSource(s);
    }

    public void FinishActivitySummary(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary)) return;
        bool hasBody = _traceSteps.Count > 0 || _reasoningText.Length > 0;
        ReasoningDot.Fill = ThemeManager.Brush("Status.Success");
        ReasoningTitle.Foreground = ThemeManager.Brush("Accent.Primary");
        ReasoningTitle.Text = hasBody ? summary + "（点击展开）" : summary;
        ReasoningCard.Visibility = Visibility.Visible;
        if (!_reasoningManual) SetReasoningExpanded(false);
    }

    public void FinishStoppedActivity(string statusLabel, bool isError)
    {
        if (ReasoningCard.Visibility != Visibility.Visible) return;
        for (int i = 0; i < _traceSteps.Count; i++)
        {
            if (_traceSteps[i].State == "running")
                _traceSteps[i] = _traceSteps[i] with { State = isError ? "warn" : "stopped" };
        }
        RenderTraceSteps();
        string srcPart = _sources.Count > 0 ? $" · {_sources.Count} 条来源" : "";
        ReasoningDot.Fill = ThemeManager.Brush(isError ? "Status.Danger" : "Text.Muted");
        ReasoningTitle.Foreground = ThemeManager.Brush(isError ? "Status.Danger" : "Text.Secondary");
        ReasoningTitle.Text = $"{statusLabel}{srcPart}";
    }

    public void AppendReasoning(string delta, double elapsedSec)
    {
        if (string.IsNullOrEmpty(delta)) return;
        _reasoningText += delta;
        ReasoningText.Text = _reasoningText;
        ReasoningText.Visibility = Visibility.Visible;
        ReasoningText.Margin = _traceSteps.Count > 0 ? new Thickness(0, 5, 0, 0) : new Thickness(0);
        if (_traceSteps.Count == 0) ReasoningTitle.Text = $"深度思考中 · {elapsedSec:0.0}s";
        if (ReasoningCard.Visibility != Visibility.Visible)
        {
            ReasoningCard.Visibility = Visibility.Visible;
            if (!_reasoningManual) SetReasoningExpanded(true);
        }
        if (_reasoningExpanded) ReasoningScroll.ScrollToEnd();
    }

    public void CollapseReasoning(double elapsedSec)
    {
        if (ReasoningCard.Visibility != Visibility.Visible) return;
        if (_traceSteps.Count > 0)
        {
            string srcNote = _sources.Count > 0 ? $" · {_sources.Count} 条来源" : "";
            ReasoningTitle.Text = $"已完成 · {_traceSteps.Count} 步轨迹{srcNote} · {elapsedSec:0.0}s（点击展开）";
        }
        else
        {
            ReasoningTitle.Text = $"思考过程 · {elapsedSec:0.0}s（点击展开）";
        }
        if (!_reasoningManual) SetReasoningExpanded(false);
    }

    private void RenderTraceSteps()
    {
        TraceItemsPanel.Children.Clear();
        foreach (var step in _traceSteps)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1.5, 0, 1.5) };
            var badgeText = step.State switch { "done" => "✓", "warn" => "!", "stopped" => "○", _ => "●" };
            var badgeBrush = step.State switch
            {
                "done" => ThemeManager.Brush("Status.Success"),
                "warn" => ThemeManager.Brush("Status.Danger"),
                "stopped" => ThemeManager.Brush("Text.Muted"),
                _ => new SolidColorBrush(ThemeManager.IsInk ? WpfColor.FromRgb(235, 174, 62) : WpfColor.FromRgb(186, 114, 16))
            };

            var dot = new TextBlock
            {
                Text = badgeText,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = badgeBrush,
                Width = 15,
                VerticalAlignment = VerticalAlignment.Top
            };
            DockPanel.SetDock(dot, Dock.Left);
            row.Children.Add(dot);

            var line = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 16.5 };
            line.Inlines.Add(new System.Windows.Documents.Run($"{step.Icon} {step.Label}")
            {
                FontWeight = FontWeights.SemiBold,
                Foreground = ThemeManager.Brush("Text.Primary")
            });
            if (!string.IsNullOrWhiteSpace(step.Detail))
            {
                line.Inlines.Add(new System.Windows.Documents.Run("  " + step.Detail)
                {
                    Foreground = ThemeManager.Brush("Text.Secondary")
                });
            }
            row.Children.Add(line);
            TraceItemsPanel.Children.Add(row);
        }
        ReasoningText.Margin = _traceSteps.Count > 0 && _reasoningText.Length > 0 ? new Thickness(0, 5, 0, 0) : new Thickness(0);
    }

    private void RenderSources()
    {
        SourcesPanel.Children.Clear();
        if (_sources.Count == 0)
        {
            SourcesTray.Visibility = Visibility.Collapsed;
            return;
        }
        SourcesTray.Visibility = Visibility.Visible;
        SourcesHeaderText.Text = $"来源 ({_sources.Count})";

        foreach (var src in _sources)
        {
            var captured = src;
            var chip = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 3.5, 7, 3.5),
                Margin = new Thickness(0, 0, 5, 4),
                Background = ThemeManager.Brush("Surface.Elevated"),
                BorderBrush = ThemeManager.Brush("Border.Hairline"),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = BuildSourceTooltip(captured)
            };

            var stack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var numBadge = new Border
            {
                CornerRadius = new CornerRadius(4.5),
                Padding = new Thickness(4, 0.5, 4, 0.5),
                Margin = new Thickness(0, 0, 4.5, 0),
                Background = ThemeManager.Brush("Accent.Soft"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = captured.Index.ToString(CultureInfo.InvariantCulture),
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Brush("Accent.Primary")
                }
            };
            stack.Children.Add(numBadge);

            if (captured.Kind is "paper" or "wiki")
            {
                stack.Children.Add(new TextBlock
                {
                    Text = captured.KindLabel,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeManager.Brush("Accent.Primary"),
                    Margin = new Thickness(0, 0, 3.5, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            stack.Children.Add(new TextBlock
            {
                Text = captured.Title,
                FontSize = 10.5,
                Foreground = ThemeManager.Brush("Text.Primary"),
                MaxWidth = 116,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            string sub = !string.IsNullOrWhiteSpace(captured.Meta) ? captured.Meta : captured.Domain;
            if (!string.IsNullOrWhiteSpace(sub))
            {
                if (sub.Length > 14) sub = sub[..14] + "…";
                stack.Children.Add(new TextBlock
                {
                    Text = " · " + sub,
                    FontSize = 9.5,
                    Foreground = ThemeManager.Brush("Text.Muted"),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            chip.Child = stack;
            chip.MouseEnter += (_, _) =>
            {
                chip.Background = ThemeManager.Brush("Surface.Hover");
                chip.BorderBrush = ThemeManager.Brush("Border.Accent");
            };
            chip.MouseLeave += (_, _) =>
            {
                chip.Background = ThemeManager.Brush("Surface.Elevated");
                chip.BorderBrush = ThemeManager.Brush("Border.Hairline");
            };
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenSourceUrl(captured); };
            chip.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowSourceContextMenu(chip, captured); };
            SourcesPanel.Children.Add(chip);
        }
    }

    private static string BuildSourceTooltip(SearchSource s)
    {
        var sb = new StringBuilder();
        sb.Append($"[{s.Index}] {s.Title}");
        if (!string.IsNullOrWhiteSpace(s.Meta)) sb.Append($"\n{s.Meta}");
        if (!string.IsNullOrWhiteSpace(s.Domain)) sb.Append($"\n{s.Domain}");
        if (!string.IsNullOrWhiteSpace(s.Snippet))
        {
            string snip = s.Snippet.Length > 180 ? s.Snippet[..180] + "…" : s.Snippet;
            sb.Append("\n\n").Append(snip);
        }
        sb.Append("\n\n单击在浏览器打开 · 右键复制链接或 Markdown 引用");
        return sb.ToString();
    }

    private void OpenSourceUrl(SearchSource src)
    {
        if (!UrlSafetyPolicy.TryValidateExternalHttps(src.Url, out var safe) || safe is null)
        {
            MetaStatusText.Text = "该来源不含可打开的公网 HTTPS 链接";
            return;
        }
        try { Process.Start(new ProcessStartInfo(safe.AbsoluteUri) { UseShellExecute = true }); }
        catch { MetaStatusText.Text = "无法打开默认浏览器"; }
    }

    private void ShowSourceContextMenu(UIElement target, SearchSource src)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Top };
        if (UrlSafetyPolicy.TryValidateExternalHttps(src.Url, out _))
        {
            menu.Items.Add(ThemeManager.MakeMenuItem("在浏览器打开", () => OpenSourceUrl(src)));
            menu.Items.Add(ThemeManager.MakeMenuItem("复制链接", () => CopyRaw(src.Url, "已复制来源链接")));
            menu.Items.Add(ThemeManager.MakeMenuItem("复制 Markdown 引用", () => CopyRaw($"[{src.Title}]({src.Url})", "已复制 Markdown 引用")));
        }
        menu.IsOpen = true;
    }

    private void CopyRaw(string text, string okMsg)
    {
        try { WpfClipboard.SetText(text); MetaStatusText.Text = okMsg; }
        catch { MetaStatusText.Text = "剪贴板忙，请重试"; }
    }

    private void OnToggleSourcesClick(object sender, RoutedEventArgs e)
    {
        _sourcesExpanded = !_sourcesExpanded;
        SourcesScroll.Visibility = _sourcesExpanded ? Visibility.Visible : Visibility.Collapsed;
        BtnToggleSources.Content = _sourcesExpanded ? "收起 ▴" : "展开 ▾";
    }

    private void OnCopySourcesClick(object sender, RoutedEventArgs e)
    {
        if (_sources.Count == 0) return;
        string md = string.Join("\n", _sources.Select(s =>
            string.IsNullOrWhiteSpace(s.Url) ? $"{s.Index}. {s.Title}" : $"{s.Index}. [{s.Title}]({s.Url})"));
        CopyRaw(md, "已复制全部参考来源");
    }

    private void SetReasoningExpanded(bool expanded)
    {
        _reasoningExpanded = expanded;
        ReasoningScroll.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        ReasoningChevron.Text = expanded ? "▴" : "▾";
    }

    public void EnterQuickCompose()
    {
        _diffMode = false;
        _canReplace = false;
        ClearReasoning();
        ClearSources();
        SetReadingSession(null);
        SetImage(null);
        _sourceText = "";
        HealedBadge.Visibility = Visibility.Collapsed;
        TermCountBadge.Visibility = Visibility.Collapsed;
        SourceBlock.Text = "速写 / 速译 · 在下方直接输入中英文内容";
        SetAnswer("输入中文秒出地道英文，输入英文译成中文；顶部可随时切换「译 / 解 / 润」。");
        FollowInput.Tag = "输入文字直接翻译、润色或提问…  Enter 发送";
        FollowInput.Clear();
        SetBusy(false, "速写模式 · Enter 发送");
        Dispatcher.BeginInvoke(() => FollowInput.Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    public void ToggleDiff()
    {
        if (_currentMode != TranslateMode.Polish || _busy || string.IsNullOrWhiteSpace(_answerText)) return;
        _diffMode = !_diffMode;
        UpdateActionButtons();
        RenderAnswer(0);
    }

    private void UpdateActionButtons()
    {
        bool showDiff = _currentMode == TranslateMode.Polish && !_busy && !string.IsNullOrWhiteSpace(_sourceText) && !string.IsNullOrWhiteSpace(_answerText) && _readingSession is null;
        if (!showDiff) _diffMode = false;
        BtnDiff.Visibility = showDiff ? Visibility.Visible : Visibility.Collapsed;
        BtnDiff.Background = _diffMode ? ThemeManager.Brush("Accent.Soft") : WpfBrushes.Transparent;
        BtnDiff.Foreground = _diffMode ? ThemeManager.Brush("Accent.Primary") : ThemeManager.Brush("Text.Secondary");
        BtnDiff.FontWeight = _diffMode ? FontWeights.SemiBold : FontWeights.Normal;

        bool showReplace = _canReplace && !_busy && _readingSession is null && !string.IsNullOrWhiteSpace(_answerText);
        BtnReplace.Visibility = showReplace ? Visibility.Visible : Visibility.Collapsed;
        BtnReplace.Background = ThemeManager.Brush("Accent.Soft");
        BtnReplace.Foreground = ThemeManager.Brush("Accent.Primary");

        bool showQuickUpgrade = _currentMode == TranslateMode.Explain && !_busy && _readingSession is null && !string.IsNullOrWhiteSpace(_sourceText);
        BtnQuickUpgrade.Visibility = showQuickUpgrade ? Visibility.Visible : Visibility.Collapsed;
        if (showQuickUpgrade)
        {
            bool isFast = ExplainStrategy.Normalize(_settings.ExplainStrategy) == ExplainStrategy.Fast;
            BtnQuickUpgrade.Content = isFast ? "联网查" : "切换 ▾";
            BtnQuickUpgrade.Background = ThemeManager.Brush("Accent.Soft");
            BtnQuickUpgrade.Foreground = ThemeManager.Brush("Accent.Primary");
            BtnQuickUpgrade.ToolTip = isFast ? "一键联网查证 · Ctrl+Shift+S" : "切换其他解释方式或助手 · Ctrl+Shift+A";
        }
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
        if (_currentMode != TranslateMode.Polish) _diffMode = false;
        UpdateModeVisuals();
        UpdateContextPill();
        UpdateActionButtons();
    }

    public void SetAnswer(string text)
    {
        _answerText = text ?? "";
        if (_busy) _diffMode = false;
        UpdateActionButtons();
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
        BtnRetry.Content = busy ? "停止" : "重试";
        BtnRetry.Foreground = busy ? ThemeManager.Brush("Status.Danger") : ThemeManager.Brush("Text.Secondary");
        BtnRetry.ToolTip = busy ? "立即停止当前检索或生成" : "重新生成 · Ctrl+R";
        MetaStatusText.Text = status;
        _visualState = busy ? "busy" : status.Contains("未完成") || status.Contains("失败") ? "error" : "idle";
        UpdateStatusDot();
        UpdateActionButtons();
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
        UpdatePeekSprite();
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
        int wing = PeekWing.Visibility == Visibility.Visible ? 64 : 0;
        Width = (_expanded ? 580 : 448) + wing;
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

            string style = EffectiveDecorStyle;
            StyleChip(BtnArtPeek, style == "peek");
            StyleChip(BtnArtCutout, style == "cutout");
            StyleChip(BtnArtWave, style == "wave");
            StyleChip(BtnArtNone, style == "none");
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
        else if (_currentMode == TranslateMode.Explain)
        {
            BtnContextPill.Content = $"{LanguageEngine.ExplainStrategyShort(_settings)} ▾";
            BtnContextPill.ToolTip = "点击切换解释方式（直解 / 联网 / 助手）与答复语言";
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

    private double CardContentWidth =>
        Math.Max(220, (CardHost.ActualWidth > 120 ? CardHost.ActualWidth : Width - (PeekWing.Visibility == Visibility.Visible ? 64 : 0)) - 74);

    private void RenderAnswer(double scrollOffset)
    {
        var doc = _diffMode && _currentMode == TranslateMode.Polish
            ? AcademicMarkdownRenderer.RenderDiff(_sourceText, _answerText, _settings)
            : AcademicMarkdownRenderer.Render(_answerText, CardContentWidth, _settings, OnFormulaClicked);
        if (!_diffMode) AcademicMarkdownRenderer.DecorateTerms(doc, _termMatcher, e => TermClicked?.Invoke(e));
        AnswerBox.Document = doc;
        AnswerBox.UpdateLayout();
        if (scrollOffset == double.MaxValue) AnswerBox.ScrollToEnd();
        else AnswerBox.ScrollToVerticalOffset(scrollOffset);
    }

    private void OnFormulaClicked(string latex)
    {
        if (string.IsNullOrWhiteSpace(latex)) return;
        try
        {
            WpfClipboard.SetText(latex);
            MetaStatusText.Text = "已复制 LaTeX 公式";
            SetVisualState("success");
        }
        catch { MetaStatusText.Text = "剪贴板忙，请重试"; }
    }

    private void FitContentHeight()
    {
        if (_expanded || _customSize || _busy) return;
        var ft = new FormattedText(_answerText, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface(AcademicMarkdownRenderer.ResolveReadingFont(_settings), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            _settings.ReadingFontSize, WpfBrushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(240, CardContentWidth),
            LineHeight = _settings.ReadingFontSize * _settings.ReadingLineSpacing
        };
        double extra = (_sources.Count > 0 ? 74 : 0) + (ReasoningCard.Visibility == Visibility.Visible ? 36 : 0);
        Height = Math.Clamp(ft.Height + 252 + extra, 360, _sources.Count > 0 ? 590 : 540);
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
            case Key.D:
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) ToggleDiff();
                else CycleTargetLanguage();
                e.Handled = true;
                break;
            case Key.Enter when _canReplace && !_busy && !string.IsNullOrWhiteSpace(_answerText) && string.IsNullOrWhiteSpace(FollowInput.Text):
                ReplaceRequested?.Invoke(_answerText);
                e.Handled = true;
                break;
            case Key.P: _pinned = !_pinned; UpdatePinVisual(); e.Handled = true; break;
            case Key.E: ToggleExpanded(); e.Handled = true; break;
            case Key.R: RetryRequested?.Invoke(); e.Handled = true; break;
            case Key.A when (Keyboard.Modifiers & ModifierKeys.Shift) != 0 && !_busy:
                ExplainStrategyRequested?.Invoke(ExplainStrategy.Agent, _settings.ActiveAgentId);
                e.Handled = true;
                break;
            case Key.S when (Keyboard.Modifiers & ModifierKeys.Shift) != 0 && !_busy:
                ExplainStrategyRequested?.Invoke(ExplainStrategy.Search, null);
                e.Handled = true;
                break;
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
    private void OnArtPeek(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(true, 18, "peek");
    private void OnArtCutout(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(true, 18, "cutout");
    private void OnArtWave(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(true, 18, "wave");
    private void OnArtNone(object sender, RoutedEventArgs e) => WatermarkRequested?.Invoke(false, 0, "none");

    private void OnPeekEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _peekHover = true;
        PeekShift.X = 3;
        UpdatePeekSprite();
    }

    private void OnPeekLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _peekHover = false;
        PeekShift.X = 0;
        UpdatePeekSprite();
    }

    private void OnPeekClick(object sender, MouseButtonEventArgs e)
    {
        ToggleAaPopover();
        e.Handled = true;
    }

    private void OnBrandAvatarClick(object sender, RoutedEventArgs e)
    {
        string style = EffectiveDecorStyle;
        var menu = new ContextMenu { PlacementTarget = BtnBrandAvatar, Placement = PlacementMode.Bottom };
        menu.Items.Add(ThemeManager.MakeMenuItem("字体与皮肤 (Aa)", ToggleAaPopover, icon: "theme"));
        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("扒窗探头（推荐）", () => WatermarkRequested?.Invoke(true, 18, "peek"), true, style == "peek"));
        menu.Items.Add(ThemeManager.MakeMenuItem("透明立绘书签", () => WatermarkRequested?.Invoke(true, 18, "cutout"), true, style == "cutout"));
        menu.Items.Add(ThemeManager.MakeMenuItem("海汐极简纹样", () => WatermarkRequested?.Invoke(true, 18, "wave"), true, style == "wave"));
        menu.Items.Add(ThemeManager.MakeMenuItem("纯净无装饰", () => WatermarkRequested?.Invoke(false, 0, "none"), true, style == "none"));
        menu.Items.Add(new Separator());
        menu.Items.Add(ThemeManager.MakeMenuItem("设置…", () => SettingsRequested?.Invoke(), icon: "settings"));
        menu.IsOpen = true;
    }

    private void OnModeTranslate(object sender, RoutedEventArgs e) => ModeRequested?.Invoke(TranslateMode.Translate);
    private void OnModeExplain(object sender, RoutedEventArgs e) => ModeRequested?.Invoke(TranslateMode.Explain);
    private void OnModePolish(object sender, RoutedEventArgs e) => ModeRequested?.Invoke(TranslateMode.Polish);
    private void OnPinClick(object sender, RoutedEventArgs e) { _pinned = !_pinned; UpdatePinVisual(); }
    private void OnExpandClick(object sender, RoutedEventArgs e) => ToggleExpanded();
    private void OnCloseClick(object sender, RoutedEventArgs e) => DismissRequested?.Invoke();
    private void OnRetryClick(object sender, RoutedEventArgs e)
    {
        if (_busy) StopRequested?.Invoke();
        else RetryRequested?.Invoke();
    }
    private void OnRecoverWebClick(object sender, RoutedEventArgs e) => WebsiteRecoveryRequested?.Invoke();
    private void OnFavoriteClick(object sender, RoutedEventArgs e) => FavoriteRequested?.Invoke();
    private void OnTermsRightClick(object sender, MouseButtonEventArgs e) { TermsRequested?.Invoke(); e.Handled = true; }
    private void OnOpenReadingManager(object sender, RoutedEventArgs e) => ReadingManagerRequested?.Invoke();
    private void OnExitReadingMode(object sender, RoutedEventArgs e) => ExitReadingRequested?.Invoke();

    private void OnDiffToggle(object sender, RoutedEventArgs e) => ToggleDiff();
    private void OnReplaceClick(object sender, RoutedEventArgs e) { if (!_busy && !string.IsNullOrWhiteSpace(_answerText)) ReplaceRequested?.Invoke(_answerText); }
    private void OnToggleReasoning(object sender, MouseButtonEventArgs e) { _reasoningManual = true; SetReasoningExpanded(!_reasoningExpanded); e.Handled = true; }
    private void OnToggleRawSource(object sender, MouseButtonEventArgs e) { ToggleRawSourceRequested?.Invoke(); e.Handled = true; }

    private void OnToggleSource(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Documents.Run || ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, SourceCard)) return;
        if (HealedBadge.IsMouseOver) return;
        _sourceOpen = !_sourceOpen;
        SourceBlock.TextWrapping = _sourceOpen ? TextWrapping.Wrap : TextWrapping.NoWrap;
        SourceScroll.MaxHeight = _sourceOpen ? 120 : 20;
        SourceChevron.Text = _sourceOpen ? "▴" : "▾";
    }

    private void OnContextPillClick(object sender, RoutedEventArgs e)
    {
        if (_currentMode == TranslateMode.Polish) CyclePolishStyle();
        else if (_currentMode == TranslateMode.Explain) ShowExplainStrategyMenu(BtnContextPill);
        else CycleTargetLanguage();
    }

    private void OnContextPillRightClick(object sender, MouseButtonEventArgs e)
    {
        if (_currentMode == TranslateMode.Polish) ShowPolishStyleMenu(BtnContextPill);
        else if (_currentMode == TranslateMode.Explain) ShowExplainStrategyMenu(BtnContextPill);
        else ShowTargetMenu(BtnContextPill);
        e.Handled = true;
    }

    private void OnExplainModeRightClick(object sender, MouseButtonEventArgs e)
    {
        ShowExplainStrategyMenu(BtnModeExplain);
        e.Handled = true;
    }

    private void OnQuickUpgradeClick(object sender, RoutedEventArgs e)
    {
        if (ExplainStrategy.Normalize(_settings.ExplainStrategy) == ExplainStrategy.Fast)
            ExplainStrategyRequested?.Invoke(ExplainStrategy.Search, null);
        else
            ShowExplainStrategyMenu(BtnQuickUpgrade, PlacementMode.Top);
    }

    private void ShowExplainStrategyMenu(UIElement target, PlacementMode placement = PlacementMode.Bottom)
    {
        var menu = BuildExplainStrategyMenu(target, placement);
        menu.IsOpen = true;
    }

    public ContextMenu BuildExplainStrategyMenu(UIElement target, PlacementMode placement = PlacementMode.Bottom)
    {
        string strat = ExplainStrategy.Normalize(_settings.ExplainStrategy);
        var menu = new ContextMenu { PlacementTarget = target, Placement = placement };

        var fastItem = ThemeManager.MakeMenuItem("直解",
            () => ExplainStrategyRequested?.Invoke(ExplainStrategy.Fast, null), true, strat == ExplainStrategy.Fast);
        fastItem.ToolTip = "不联网，直接解释";
        menu.Items.Add(fastItem);

        var searchItem = ThemeManager.MakeMenuItem("联网",
            () => ExplainStrategyRequested?.Invoke(ExplainStrategy.Search, null), true, strat == ExplainStrategy.Search);
        searchItem.ToolTip = "网页 + 学术论文查证（Ctrl+Shift+S）";
        menu.Items.Add(searchItem);

        menu.Items.Add(new Separator());

        var enabledAgents = (_settings.Agents ?? []).Where(a => a.Enabled).ToList();
        if (enabledAgents.Count == 0) enabledAgents = AgentPresets.CreateDefaults();
        foreach (var a in enabledAgents)
        {
            string id = a.Id;
            bool active = strat == ExplainStrategy.Agent && string.Equals(_settings.ActiveAgentId, id, StringComparison.OrdinalIgnoreCase);
            var item = ThemeManager.MakeMenuItem(a.Name,
                () => ExplainStrategyRequested?.Invoke(ExplainStrategy.Agent, id), true, active);
            item.ToolTip = !string.IsNullOrWhiteSpace(a.Description) ? a.Description : a.KindLabel;
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var langSub = new MenuItem { Header = $"答复语言 · {LanguageEngine.TargetShort(_settings.TargetLanguage)}" };
        foreach (string code in new[] { "auto", "zh-CN", "en", "ja" })
        {
            string c = code;
            langSub.Items.Add(ThemeManager.MakeMenuItem(LanguageEngine.TargetName(c), () => TargetLanguageRequested?.Invoke(c), true, _settings.TargetLanguage == c));
        }
        menu.Items.Add(langSub);
        menu.Items.Add(ThemeManager.MakeMenuItem("联网与 Agent…", () => (AgentSettingsRequested ?? SettingsRequested)?.Invoke(), icon: "settings"));
        return menu;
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
        // First-principles minimal menu: zero duplication with Aa (skin/font/size)
        var menu = new ContextMenu { PlacementTarget = BtnMore, Placement = PlacementMode.Bottom };
        menu.Items.Add(ThemeManager.MakeMenuItem("最近历史", ShowHistoryMenu, icon: "history"));
        menu.Items.Add(ThemeManager.MakeMenuItem("术语本", () => TermsRequested?.Invoke(), icon: "bookmark"));
        menu.Items.Add(ThemeManager.MakeMenuItem("多材料图文提问", () => ReadingManagerRequested?.Invoke(), icon: "result"));
        menu.Items.Add(ThemeManager.MakeMenuItem("屏幕识字 / 框图", () => ScreenRequested?.Invoke(), icon: "screen", shortcut: $"Ctrl+Alt+{_settings.OcrKey}"));
        menu.Items.Add(new Separator());

        var modelSub = new MenuItem { Header = $"模型 · {PromptEngine.ProviderCaption(_settings)}", Icon = MenuIcons.Create("actions") };
        foreach (string m in new[] { "deepseek-flash", "deepseek-v4-pro" })
        {
            string model = m;
            modelSub.Items.Add(ThemeManager.MakeMenuItem(m == "deepseek-flash" ? "API · Flash（高速）" : "API · Pro（推理）",
                () => ServiceRequested?.Invoke("api", model, _settings.Thinking), true, _settings.Service == "api" && _settings.Model == model));
        }
        modelSub.Items.Add(ThemeManager.MakeMenuItem("DeepSeek 官网账号", () => ServiceRequested?.Invoke("web", _settings.Model, _settings.Thinking), true, _settings.Service == "web"));
        modelSub.Items.Add(new Separator());
        var thinkItem = ThemeManager.MakeMenuItem("深度思考", () => ServiceRequested?.Invoke(_settings.Service, _settings.Model, !_settings.Thinking), true, _settings.Thinking);
        thinkItem.IsEnabled = _settings.Service == "web" || PromptEngine.SupportsThinking(_settings.Model);
        modelSub.Items.Add(thinkItem);
        menu.Items.Add(modelSub);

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
        if (_sources.Count > 0)
        {
            menu.Items.Add(ThemeManager.MakeMenuItem("复制结果与参考来源", () =>
            {
                string refs = string.Join("\n", _sources.Select(s => string.IsNullOrWhiteSpace(s.Url) ? $"{s.Index}. {s.Title}" : $"{s.Index}. [{s.Title}]({s.Url})"));
                CopyRaw(_answerText + "\n\n## 参考来源\n" + refs, "已复制结果与参考来源");
            }));
        }
        menu.Items.Add(ThemeManager.MakeMenuItem("复制双语", () => CopyText(true), shortcut: "Ctrl+Shift+C"));
        menu.Items.Add(ThemeManager.MakeMenuItem("复制原文", () => CopyRaw(_sourceText, "已复制原文")));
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
