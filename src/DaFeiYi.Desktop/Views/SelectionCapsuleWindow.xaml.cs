using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Platform;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace DaFeiYi.Desktop.Views;

public partial class SelectionCapsuleWindow : Window
{
    public event Action<string>? ActionRequested;
    public event Action<string>? PolishStyleAndRunRequested;
    public event Action<string, string?>? ExplainWithStrategyRequested;
    public event Action? JoinRequested;

    private bool _pressed;
    private WpfPoint _origin;
    private WpfRect _initial;
    private string _currentPolishStyle = "academic";
    private string _currentExplainStrategy = ExplainStrategy.Fast;
    private string _activeAgentId = AgentPresets.ScholarId;
    private List<AgentProfile> _agents = AgentPresets.CreateDefaults();

    public bool Interacting => _pressed;
    public WpfRect HoverBounds
    {
        get
        {
            var p = Surface.PointToScreen(new WpfPoint());
            var dpi = VisualTreeHelper.GetDpi(this);
            return new WpfRect(p.X, p.Y, Surface.ActualWidth * dpi.DpiScaleX, Surface.ActualHeight * dpi.DpiScaleY);
        }
    }

    public SelectionCapsuleWindow()
    {
        InitializeComponent();
        var portrait = BrandArtwork.PortraitImage;
        if (portrait is not null) WhaleAvatarBrush.ImageSource = portrait;
        else WhaleFallbackDot.Visibility = Visibility.Visible;

        SourceInitialized += (_, _) => Win32Native.MakeNonActivating(this);
        Grip.MouseLeftButtonDown += (_, e) => { _origin = Win32Native.Cursor(); _initial = Win32Native.Bounds(this); _pressed = true; Grip.CaptureMouse(); e.Handled = true; };
        Grip.MouseMove += (_, e) => { if (!_pressed) return; var d = Win32Native.Cursor() - _origin; Win32Native.MoveWithoutActivation(this, _initial.X + d.X, _initial.Y + d.Y); e.Handled = true; };
        Grip.MouseLeftButtonUp += (_, e) => { _pressed = false; Grip.ReleaseMouseCapture(); Win32Native.Clamp(this); e.Handled = true; };
        Grip.LostMouseCapture += (_, _) => _pressed = false;
        IsVisibleChanged += (_, _) => { if (!IsVisible && _pressed) { _pressed = false; Grip.ReleaseMouseCapture(); } };
    }

    public void SetPolishStyle(string style) => _currentPolishStyle = style;

    public void SetExplainAgents(string strategy, string activeAgentId, IReadOnlyList<AgentProfile>? agents)
    {
        _currentExplainStrategy = ExplainStrategy.Normalize(strategy);
        _activeAgentId = activeAgentId ?? AgentPresets.ScholarId;
        _agents = (agents ?? []).Where(a => a.Enabled).Select(a => a.Clone()).ToList();
        if (_agents.Count == 0) _agents = AgentPresets.CreateDefaults();
    }

    private void OnTranslate(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(TranslateMode.Translate);
    private void OnExplain(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(TranslateMode.Explain);
    private void OnPolish(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(TranslateMode.Polish);
    private void OnJoin(object sender, RoutedEventArgs e) => JoinRequested?.Invoke();

    private void OnExplainRightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BtnExplain, Placement = PlacementMode.Bottom };
        var fastItem = ThemeManager.MakeMenuItem("直解",
            () => ExplainWithStrategyRequested?.Invoke(ExplainStrategy.Fast, null), true, _currentExplainStrategy == ExplainStrategy.Fast);
        fastItem.ToolTip = "不联网，直接解释";
        menu.Items.Add(fastItem);

        var searchItem = ThemeManager.MakeMenuItem("联网",
            () => ExplainWithStrategyRequested?.Invoke(ExplainStrategy.Search, null), true, _currentExplainStrategy == ExplainStrategy.Search);
        searchItem.ToolTip = "网页 + 学术论文查证";
        menu.Items.Add(searchItem);

        menu.Items.Add(new Separator());
        foreach (var a in _agents)
        {
            string id = a.Id;
            bool on = _currentExplainStrategy == ExplainStrategy.Agent && string.Equals(_activeAgentId, id, StringComparison.OrdinalIgnoreCase);
            var item = ThemeManager.MakeMenuItem(a.Name,
                () => ExplainWithStrategyRequested?.Invoke(ExplainStrategy.Agent, id), true, on);
            item.ToolTip = !string.IsNullOrWhiteSpace(a.Description) ? a.Description : a.KindLabel;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void OnPolishRightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BtnPolish, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "选择润色风格并执行", IsEnabled = false });
        foreach (string st in new[] { "academic", "natural", "concise", "polite" })
        {
            string chosen = st;
            menu.Items.Add(ThemeManager.MakeMenuItem(LanguageEngine.PolishStyleName(st), () => PolishStyleAndRunRequested?.Invoke(chosen), true, _currentPolishStyle == st));
        }
        menu.IsOpen = true;
        e.Handled = true;
    }
}
