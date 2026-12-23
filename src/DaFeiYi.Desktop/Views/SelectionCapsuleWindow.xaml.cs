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
    public event Action? JoinRequested;

    private bool _pressed;
    private WpfPoint _origin;
    private WpfRect _initial;
    private string _currentPolishStyle = "academic";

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

    private void OnTranslate(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(TranslateMode.Translate);
    private void OnExplain(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(TranslateMode.Explain);
    private void OnPolish(object sender, RoutedEventArgs e) => ActionRequested?.Invoke(TranslateMode.Polish);
    private void OnJoin(object sender, RoutedEventArgs e) => JoinRequested?.Invoke();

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
