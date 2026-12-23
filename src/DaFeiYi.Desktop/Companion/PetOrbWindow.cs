using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Platform;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDataObject = System.Windows.IDataObject;
using WpfDragDropEffects = System.Windows.DragDropEffects;
using WpfDragEventArgs = System.Windows.DragEventArgs;
using WpfImage = System.Windows.Controls.Image;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace DaFeiYi.Desktop.Companion;

public sealed class PetAssets
{
    public static readonly PetAssets Shared = new();
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Whale");
    private readonly Dictionary<string, BitmapSource> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapSource> _frameCache = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _recent = new();
    private readonly PetManifest _manifest;

    public bool Available { get; }
    public Dictionary<string, PetClip> Clips => _manifest.clips;

    private PetAssets()
    {
        try
        {
            string json = File.ReadAllText(Path.Combine(_folder, "manifest.json"));
            var parsed = JsonSerializer.Deserialize<PetManifest>(json);
            if (parsed is null || parsed.width < 1 || parsed.height < 1 || parsed.columns < 1 || parsed.clips.Count != 16)
                throw new IOException("Invalid whale manifest");
            _manifest = parsed;
            Available = true;
        }
        catch
        {
            _manifest = new PetManifest();
            _manifest.clips["idle"] = new PetClip();
            Available = false;
        }
    }

    public BitmapSource? Image(string action, int index)
    {
        if (!Available || !Clips.TryGetValue(action, out var clip) || clip.frames.Count == 0) return null;
        var frame = clip.frames[Math.Clamp(index, 0, clip.frames.Count - 1)];
        string key = $"{frame.sheet}:{frame.cell}";
        if (_frameCache.TryGetValue(key, out var cached) && _sheets.ContainsKey(frame.sheet))
        {
            _recent.Remove(frame.sheet);
            _recent.AddFirst(frame.sheet);
            return cached;
        }
        try
        {
            if (!_sheets.TryGetValue(frame.sheet, out var sheet))
            {
                string path = Path.GetFullPath(Path.Combine(_folder, frame.sheet));
                if (!path.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
                using var s = File.OpenRead(path);
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = s; bmp.EndInit(); bmp.Freeze();
                sheet = bmp;
                _sheets[frame.sheet] = sheet;
            }
            _recent.Remove(frame.sheet);
            _recent.AddFirst(frame.sheet);
            while (_recent.Count > 4)
            {
                string last = _recent.Last!.Value;
                _recent.RemoveLast();
                _sheets.Remove(last);
                foreach (string k in _frameCache.Keys.Where(k => k.StartsWith(last + ":", StringComparison.Ordinal)).ToList())
                    _frameCache.Remove(k);
            }
            var crop = new CroppedBitmap(sheet, new Int32Rect((frame.cell % _manifest.columns) * _manifest.width, (frame.cell / _manifest.columns) * _manifest.height, _manifest.width, _manifest.height));
            crop.Freeze();
            _frameCache[key] = crop;
            return crop;
        }
        catch { return null; }
    }
}

public static class EdgeArt
{
    private static BitmapSource?[]? _frames;

    public static BitmapSource? Frame(int index)
    {
        if (_frames is null)
        {
            _frames = new BitmapSource?[8];
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Reading", "edge-reveal.png");
                if (File.Exists(path))
                {
                    var sheet = new BitmapImage();
                    sheet.BeginInit(); sheet.CacheOption = BitmapCacheOption.OnLoad; sheet.UriSource = new Uri(path); sheet.EndInit(); sheet.Freeze();
                    int w = sheet.PixelWidth / 4, h = sheet.PixelHeight / 2;
                    for (int i = 0; i < 8; i++)
                    {
                        var cell = new CroppedBitmap(sheet, new Int32Rect((i % 4) * w, (i / 4) * h, w, h));
                        cell.Freeze();
                        _frames[i] = cell;
                    }
                }
            }
            catch { }
        }
        return _frames[Math.Clamp(index, 0, 7)];
    }
}

public sealed class PetOrbWindow : Window
{
    public event Action? ScreenRequested, ClipboardRequested, ResultRequested, SettingsRequested, DisableRequested, PositionChanged, InteractionStarted, PreferencesChanged, QuickComposeRequested;
    public event Action<string>? ModeRequested, TextDropped;
    public event Action<WpfDataObject>? ImagesDropped;

    private readonly ContextMenu _menu = new();
    private readonly MenuItem _modeMenu;
    private readonly List<MenuItem> _modeItems = [];
    private readonly Border _ball, _pill;
    private readonly WpfImage _portrait = new() { Stretch = Stretch.Uniform, IsHitTestVisible = false };
    private readonly TextBlock _fallback = new() { Text = "译", FontSize = 30, FontWeight = FontWeights.SemiBold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _caption = new() { Text = "就绪", FontSize = 10, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Canvas _edgeCanvas = new() { IsHitTestVisible = false, ClipToBounds = true, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
    private readonly WpfImage _edgeImage = new() { IsHitTestVisible = false, Stretch = Stretch.Fill, RenderTransformOrigin = new WpfPoint(0.5, 0.5) };
    private readonly WpfImage _edgeIdleImage = new() { IsHitTestVisible = false, Stretch = Stretch.Uniform };

    private readonly EdgeReveal _edge = new();
    private readonly PetAnimation _animation = new(PetAssets.Shared.Clips);
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly DispatcherTimer _clickTimer = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private string _dockSide = "", _statusText = "就绪", _shownClip = "", _pendingClickAction = "poke";
    private Drawing.Rectangle _dockWork;
    private double _dockY, _lastEdge = -1;
    private long _lastTick, _statusDeadline, _captionDeadline, _nextMicro = 30000, _chainDeadline;
    private int _chain = -1, _shownIndex = -1;
    private bool _previewing, _pressed, _dragged, _isCompanion, _dropHover;
    private WpfPoint _origin;
    private WpfRect _initialBounds;

    public bool EdgeHide { get; private set; }
    public bool HideIdleCaption { get; private set; }
    public int PetSize { get; private set; }
    public int TopLevelMenuCount => _menu.Items.OfType<MenuItem>().Count();
    public bool ReducedMotion => _animation.ReducedMotion;
    public bool Interacting => _pressed || _menu.IsOpen;
    public WpfPoint SavedPosition
    {
        get
        {
            var b = Win32Native.Bounds(this);
            return _dockSide.Length == 0
                ? new WpfPoint(b.X, b.Y)
                : new WpfPoint(_dockSide == "left" ? _dockWork.Left : _dockWork.Right - PetSize * VisualTreeHelper.GetDpi(this).DpiScaleX, _dockY);
        }
    }

    public PetOrbWindow()
    {
        Title = "大肥译 · 大肥鱼娘";
        Width = 176; Height = 177; Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; AllowDrop = true;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = WpfBrushes.Transparent;

        _fallback.SetResourceReference(TextBlock.ForegroundProperty, "Accent.Primary");
        _caption.SetResourceReference(TextBlock.ForegroundProperty, "Text.Secondary");

        _ball = new Border
        {
            Background = WpfBrushes.Transparent,
            BorderBrush = WpfBrushes.Transparent,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(24),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = _portrait,
            ToolTip = "单击：快捷菜单 · 双击：速写/速译 · 拖入文字/图片：直接解析 · 按住拖动：移动"
        };
        _pill = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 3), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, MaxWidth = 166, Child = _caption };
        _pill.SetResourceReference(Border.BackgroundProperty, "Surface.Elevated");
        _pill.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");

        _edgeCanvas.Children.Add(_edgeImage);
        _edgeCanvas.Children.Add(_edgeIdleImage);

        var root = new StackPanel { ClipToBounds = true };
        root.Children.Add(_ball);
        root.Children.Add(_pill);
        Content = root;

        _pill.MouseLeftButtonUp += (_, _) => OpenMenu();
        _pill.MouseRightButtonUp += (_, _) => OpenMenu();
        _pill.MouseLeftButtonDown += (_, _) => InteractionStarted?.Invoke();
        _pill.MouseRightButtonDown += (_, _) => InteractionStarted?.Invoke();
        SourceInitialized += (_, _) => Win32Native.MakeNonActivating(this);

        _modeMenu = new MenuItem { Header = "模式 · 小胶囊", Icon = MenuIcons.Create("actions") };

        BuildMenu();

        _clickTimer.Tick += (_, _) =>
        {
            _clickTimer.Stop();
            PlayInteraction(_pendingClickAction);
            OpenMenu();
            TryDock();
        };

        _ball.MouseLeftButtonDown += (_, e) =>
        {
            InteractionStarted?.Invoke();
            CloseMenu();
            Undock();
            if (e.ClickCount >= 2)
            {
                _clickTimer.Stop();
                _pressed = false; _dragged = false;
                PlayInteraction("head_pat");
                _caption.Text = "速写模式";
                _captionDeadline = _clock.ElapsedMilliseconds + 1800;
                QuickComposeRequested?.Invoke();
                e.Handled = true;
                return;
            }
            _origin = Win32Native.Cursor();
            _initialBounds = Win32Native.Bounds(this);
            _pressed = true; _dragged = false;
            _ball.CaptureMouse();
            e.Handled = true;
        };
        _ball.MouseMove += (_, e) =>
        {
            if (!_pressed) return;
            var cur = Win32Native.Cursor();
            var delta = cur - _origin;
            if (!_dragged && delta.Length < 4) return;
            if (!_dragged) { _clickTimer.Stop(); _chain = -1; _previewing = false; _animation.Play("dragging", int.MaxValue); RenderFrame(); }
            _dragged = true;
            Win32Native.MoveWithoutActivation(this, _initialBounds.X + delta.X, _initialBounds.Y + delta.Y);
            e.Handled = true;
        };
        _ball.MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            _ball.ReleaseMouseCapture();
            if (_dragged) { Win32Native.Clamp(this); TryDock(); PositionChanged?.Invoke(); StartRelease(); }
            else
            {
                var pos = e.GetPosition(_ball);
                _pendingClickAction = pos.Y < _ball.ActualHeight * 0.48 ? "head_pat" : pos.X > _ball.ActualWidth * 0.72 ? "tail" : "poke";
                _clickTimer.Stop();
                _clickTimer.Start();
            }
            e.Handled = true;
        };
        _ball.LostMouseCapture += (_, _) => { if (_pressed && _dragged) { Win32Native.Clamp(this); TryDock(); PositionChanged?.Invoke(); StartRelease(); } _pressed = false; };
        _ball.MouseRightButtonDown += (_, _) => { _clickTimer.Stop(); InteractionStarted?.Invoke(); };
        _ball.MouseRightButtonUp += (_, e) => { OpenMenu(); e.Handled = true; };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { CloseMenu(); e.Handled = true; } };

        PreviewDragOver += OnPreviewDragOver;
        PreviewDragLeave += OnPreviewDragLeave;
        PreviewDrop += OnPreviewDrop;

        _timer.Interval = TimeSpan.FromMilliseconds(42);
        _timer.Tick += (_, _) => Animate();
        IsVisibleChanged += (_, _) => { if (IsVisible) { _lastTick = _clock.ElapsedMilliseconds; Animate(); _timer.Start(); } else { _timer.Stop(); _clickTimer.Stop(); } };
        Closed += (_, _) => { _timer.Stop(); _clickTimer.Stop(); CloseMenu(); };

        ApplySize(176);
        RenderFrame();
    }

    private void BuildMenu()
    {
        // First-principles minimal menu: 6 crisp top-level rows
        _menu.Items.Add(ThemeManager.MakeMenuItem("打开阅读浮窗", () => ResultRequested?.Invoke(), icon: "result"));
        _menu.Items.Add(ThemeManager.MakeMenuItem("屏幕识字 / 框图", () => ScreenRequested?.Invoke(), icon: "screen"));
        _menu.Items.Add(ThemeManager.MakeMenuItem("翻译剪贴板", () => ClipboardRequested?.Invoke(), icon: "clipboard"));
        _menu.Items.Add(new Separator());

        AddMode("选中 → 小胶囊", "button", "label");
        AddMode("选中 → 自动翻译", "auto", "actions");
        AddMode("剪贴板 → 自动翻译", "clipboard", "clipboard");
        AddMode("仅陪伴 · 关闭划词", "companion", "companion");
        _menu.Items.Add(_modeMenu);

        var petMenu = new MenuItem { Header = "大肥鱼", Icon = MenuIcons.Create("heart") };
        petMenu.Items.Add(ThemeManager.MakeMenuItem("摸摸头", () => PlayInteraction("head_pat"), icon: "heart"));
        petMenu.Items.Add(ThemeManager.MakeMenuItem("喂一口 token", () => PlayInteraction("eat_token"), icon: "food"));
        var previews = new MenuItem { Header = "动作预览", Icon = MenuIcons.Create("actions") };
        (string Key, string Label)[] actions =
        [
            ("idle", "待机"), ("waiting", "等待"), ("thinking", "思考"), ("working", "书写"),
            ("working_search", "查找"), ("working_command", "执行"), ("success", "完成"), ("error", "遇到问题"),
            ("dragging", "抱起"), ("dragging_release", "落地"), ("dragging_dizzy", "晕乎乎"), ("dragging_protest", "抗议"),
            ("head_pat", "摸摸头"), ("poke", "戳戳"), ("tail", "摆尾"), ("eat_token", "吃 token")
        ];
        foreach (var (k, l) in actions) previews.Items.Add(ThemeManager.MakeMenuItem(l, () => Preview(k, l)));
        petMenu.Items.Add(previews);
        petMenu.Items.Add(new Separator());

        var sizes = new MenuItem { Header = "大小", Icon = MenuIcons.Create("size") };
        foreach (int sz in new[] { 144, 176, 208 })
        {
            int chosen = sz;
            var item = ThemeManager.MakeMenuItem(sz == 144 ? "小巧" : sz == 176 ? "标准" : "大一点", () =>
            {
                Undock(); ApplySize(chosen); Win32Native.Clamp(this); TryDock();
                PositionChanged?.Invoke(); PreferencesChanged?.Invoke();
            }, true);
            _menu.Opened += (_, _) => item.IsChecked = PetSize == chosen;
            sizes.Items.Add(item);
        }
        petMenu.Items.Add(sizes);

        var reduce = ThemeManager.MakeMenuItem("减少动态", null, true, icon: "motion");
        reduce.Click += (_, _) => { ApplyMotion(reduce.IsChecked); PreferencesChanged?.Invoke(); };
        var edgeOpt = ThemeManager.MakeMenuItem("贴边探头", null, true, icon: "edge");
        edgeOpt.Click += (_, _) => { EdgeHide = edgeOpt.IsChecked; if (!EdgeHide) Undock(); else TryDock(); PreferencesChanged?.Invoke(); };
        var capOpt = ThemeManager.MakeMenuItem("空闲时隐藏文字", null, true, icon: "label");
        capOpt.Click += (_, _) => { HideIdleCaption = capOpt.IsChecked; PreferencesChanged?.Invoke(); };
        _menu.Opened += (_, _) => { reduce.IsChecked = ReducedMotion; edgeOpt.IsChecked = EdgeHide; capOpt.IsChecked = HideIdleCaption; };
        petMenu.Items.Add(reduce);
        petMenu.Items.Add(edgeOpt);
        petMenu.Items.Add(capOpt);
        petMenu.Items.Add(new Separator());
        petMenu.Items.Add(ThemeManager.MakeMenuItem("收起桌面肥鱼", () => DisableRequested?.Invoke(), icon: "companion"));
        _menu.Items.Add(petMenu);

        _menu.Items.Add(new Separator());
        _menu.Items.Add(ThemeManager.MakeMenuItem("设置…", () => SettingsRequested?.Invoke(), icon: "settings"));
        _menu.PlacementTarget = _ball;
        _menu.Placement = PlacementMode.Left;
    }

    private void AddMode(string text, string mode, string icon)
    {
        var item = ThemeManager.MakeMenuItem(text, () => ModeRequested?.Invoke(mode), true, icon: icon);
        item.Tag = mode;
        _modeItems.Add(item);
        _modeMenu.Items.Add(item);
    }

    public void SetStatus(string state, string text, int durationMs)
    {
        _animation.SetBase(state);
        _statusText = text;
        _statusDeadline = durationMs > 0 ? _clock.ElapsedMilliseconds + durationMs : 0;
        if (!_previewing && _captionDeadline == 0) _caption.Text = text;
        _caption.ToolTip = text;
        RenderFrame();
    }

    public void PlayInteraction(string action)
    {
        _chain = -1; _previewing = false;
        _animation.Play(action, 0);
        _caption.Text = action switch { "head_pat" => "继续陪你读", "tail" => "伸个懒腰", "eat_token" => "补充能量", _ => "要看哪一段？" };
        _captionDeadline = _clock.ElapsedMilliseconds + 2200;
        RenderFrame();
    }

    private void Preview(string action, string label)
    {
        if (!PetAssets.Shared.Clips.TryGetValue(action, out var c)) return;
        _chain = -1; _previewing = true;
        _animation.Play(action, c.loop ? 3500 : 0);
        _caption.Text = "预览 · " + label;
        _captionDeadline = 0;
        RenderFrame();
    }

    public void ApplyPreferences(AppSettings s)
    {
        foreach (var e in _modeItems)
            if (e.Tag is string m) e.IsChecked = m == s.Mode;
        _isCompanion = s.Mode == "companion";
        string modeLabel = s.Mode switch { "auto" => "自动翻译", "clipboard" => "剪贴板", "companion" => "仅陪伴", _ => "小胶囊" };
        _modeMenu.Header = s.Enabled ? $"模式 · {modeLabel}" : "模式 · 已暂停";
        EdgeHide = s.EdgeHide;
        HideIdleCaption = s.HideIdleCaption;
        if (!EdgeHide) Undock();
        if (PetSize != s.PetSize) { Undock(); ApplySize(s.PetSize); }
        if (ReducedMotion != s.ReducedMotion) ApplyMotion(s.ReducedMotion);
    }

    private void ApplySize(int size)
    {
        PetSize = Math.Clamp(size, 144, 208);
        Width = PetSize; _ball.Width = PetSize; _ball.Height = PetSize * 344.0 / 412.0; Height = _ball.Height + 28;
    }

    private void ApplyMotion(bool reduced)
    {
        _animation.ReducedMotion = reduced;
        _timer.Interval = TimeSpan.FromMilliseconds(reduced ? 250 : 42);
        if (reduced) { _chain = -1; _animation.ClearOverlay(); _previewing = false; }
        _shownIndex = -1;
        RenderFrame();
    }

    private void StartRelease()
    {
        if (ReducedMotion) { _animation.ClearOverlay(); RenderFrame(); return; }
        _chain = 0; _animation.Play("dragging_release", 0); _chainDeadline = _clock.ElapsedMilliseconds + 2058; RenderFrame();
    }

    private void Animate()
    {
        long now = _clock.ElapsedMilliseconds;
        int elapsed = (int)Math.Clamp(now - _lastTick, 0, 1000);
        _lastTick = now;
        _animation.Tick(elapsed);
        if (_chain >= 0 && now >= _chainDeadline)
        {
            if (_chain == 0) { _chain = 1; _animation.Play("dragging_dizzy", 840); _chainDeadline = now + 840; }
            else if (_chain == 1) { _chain = 2; _animation.Play("dragging_protest", 0); _chainDeadline = now + 4032; }
            else { _chain = -1; _animation.ClearOverlay(); }
        }
        if (_statusDeadline > 0 && now >= _statusDeadline) { _statusDeadline = 0; _animation.SetBase("idle"); _statusText = _isCompanion ? "陪伴模式" : "就绪"; }
        if (_previewing && !_animation.HasOverlay) { _previewing = false; _caption.Text = _statusText; }
        if (_captionDeadline > 0 && now >= _captionDeadline) { _captionDeadline = 0; if (!_previewing) _caption.Text = _statusText; }
        if (_captionDeadline == 0 && !_previewing && _caption.Text != _statusText) _caption.Text = _statusText;
        if (!ReducedMotion && _animation.BaseClip == "idle" && _animation.ActiveClip == "idle" && now >= _nextMicro && !Interacting && (_dockSide.Length == 0 || _edge.Progress == 1))
        { _animation.Play("eat_token", 0); _nextMicro = now + 45000; }
        if (_dockSide.Length == 0 || _edge.Progress > 0) RenderFrame();
        AnimateEdge(elapsed);
        var vis = _dockSide.Length > 0 && _edge.Progress < 1
            ? Visibility.Collapsed
            : HideIdleCaption && _animation.BaseClip == "idle" && !IsMouseOver && !Interacting && _captionDeadline == 0 && !_previewing
                ? Visibility.Hidden : Visibility.Visible;
        if (_pill.Visibility != vis) _pill.Visibility = vis;
    }

    private void RenderFrame()
    {
        if (_shownIndex == _animation.Index && _shownClip == _animation.ActiveClip) return;
        var frame = PetAssets.Shared.Image(_animation.ActiveClip, _animation.Index);
        if (frame is not null) { _portrait.Source = frame; if (_dockSide.Length == 0 || _edge.Progress == 1) _ball.Child = _portrait; }
        else if (_dockSide.Length == 0 || _edge.Progress == 1) _ball.Child = _fallback;
        _shownIndex = _animation.Index;
        _shownClip = _animation.ActiveClip;
    }

    public void OpenMenu()
    {
        InteractionStarted?.Invoke();
        _menu.Opacity = Opacity <= 0.01 ? 0 : 1;
        _menu.IsOpen = true;
    }

    public void CloseMenu()
    {
        if (!_menu.IsOpen) return;
        _menu.IsOpen = false;
        if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            try { Dispatcher.Invoke(DispatcherPriority.Background, () => { }); } catch (InvalidOperationException) { }
    }

    public void Suspend() { _timer.Stop(); _clickTimer.Stop(); SetDropGlow(false); CloseMenu(); Hide(); }

    public static bool CanAcceptDrop(WpfDataObject? data)
    {
        if (data is null) return false;
        if (HasImageDrop(data)) return true;
        if (data.GetDataPresent(WpfDataFormats.UnicodeText) || data.GetDataPresent(WpfDataFormats.Text))
            return !string.IsNullOrWhiteSpace(data.GetData(WpfDataFormats.UnicodeText) as string ?? data.GetData(WpfDataFormats.Text) as string);
        return false;
    }

    private static bool HasImageDrop(WpfDataObject data)
    {
        if (data.GetDataPresent(WpfDataFormats.Bitmap)) return true;
        if (data.GetDataPresent(WpfDataFormats.FileDrop) && data.GetData(WpfDataFormats.FileDrop) is string[] files)
            return files.Length > 0 && files.All(ImageCodec.IsImageFile);
        return false;
    }

    private void SetDropGlow(bool active)
    {
        _dropHover = active;
        if (active)
        {
            _ball.BorderBrush = ThemeManager.Brush("Accent.Primary");
            _ball.Background = ThemeManager.Brush("Accent.Soft");
        }
        else
        {
            _ball.BorderBrush = WpfBrushes.Transparent;
            _ball.Background = WpfBrushes.Transparent;
        }
    }

    private void OnPreviewDragOver(object sender, WpfDragEventArgs e)
    {
        bool ok = CanAcceptDrop(e.Data);
        e.Effects = ok ? WpfDragDropEffects.Copy : WpfDragDropEffects.None;
        if (ok && !_dropHover)
        {
            Undock();
            SetDropGlow(true);
            _animation.Play("waiting", 1600);
            _caption.Text = "松手喂给大肥鱼";
            _captionDeadline = _clock.ElapsedMilliseconds + 1600;
            RenderFrame();
        }
        e.Handled = true;
    }

    private void OnPreviewDragLeave(object sender, WpfDragEventArgs e)
    {
        if (!_dropHover) return;
        SetDropGlow(false);
        _captionDeadline = 0;
        _caption.Text = _statusText;
    }

    private void OnPreviewDrop(object sender, WpfDragEventArgs e)
    {
        SetDropGlow(false);
        if (!CanAcceptDrop(e.Data)) return;
        e.Handled = true;
        PlayInteraction("eat_token");
        if (HasImageDrop(e.Data))
        {
            _caption.Text = "收到图片，马上解析";
            _captionDeadline = _clock.ElapsedMilliseconds + 2200;
            ImagesDropped?.Invoke(e.Data);
            return;
        }
        string? text = e.Data.GetData(WpfDataFormats.UnicodeText) as string ?? e.Data.GetData(WpfDataFormats.Text) as string;
        if (!string.IsNullOrWhiteSpace(text))
        {
            _caption.Text = "收到文字，马上处理";
            _captionDeadline = _clock.ElapsedMilliseconds + 2200;
            TextDropped?.Invoke(text.Trim());
        }
    }

    public void RestorePosition(AppSettings s)
    {
        ApplyPreferences(s);
        Show();
        var b = Win32Native.Bounds(this);
        if (s.OrbX == int.MinValue || s.OrbY == int.MinValue)
        {
            var cur = Win32Native.Cursor();
            var w = Forms.Screen.FromPoint(new Drawing.Point((int)cur.X, (int)cur.Y)).WorkingArea;
            Win32Native.MoveWithoutActivation(this, w.Right - b.Width - 24, w.Top + w.Height * 0.45);
        }
        else Win32Native.MoveWithoutActivation(this, s.OrbX, s.OrbY);
        Win32Native.Clamp(this);
        UpdateLayout();
        TryDock();
    }

    private void TryDock()
    {
        if (!EdgeHide || !IsVisible) return;
        var b = Win32Native.Bounds(this);
        var w = Forms.Screen.FromPoint(new Drawing.Point((int)(b.X + b.Width / 2), (int)(b.Y + b.Height / 2))).WorkingArea;
        if (b.X - w.Left <= 20) _dockSide = "left";
        else if (w.Right - b.Right <= 20) _dockSide = "right";
        else { _dockSide = ""; return; }
        _dockWork = w; _dockY = b.Y; _edge.Open(); _lastEdge = -1;
    }

    private void Undock()
    {
        if (_dockSide.Length == 0) return;
        var pos = SavedPosition; _dockSide = ""; Width = PetSize; UpdateLayout();
        Win32Native.MoveWithoutActivation(this, pos.X, pos.Y);
        _ball.Child = _portrait; _shownIndex = -1; _lastEdge = -1; RenderFrame();
    }

    private void AnimateEdge(int elapsed)
    {
        if (_dockSide.Length == 0) return;
        var screen = Forms.Screen.FromPoint(new Drawing.Point((int)SavedPosition.X, (int)_dockY)).WorkingArea;
        if (screen != _dockWork) { Undock(); Win32Native.Clamp(this); TryDock(); if (_dockSide.Length == 0) return; }
        var bounds = Win32Native.Bounds(this);
        var hit = bounds; hit.Inflate(12, 12);
        bool busy = _animation.BaseClip != "idle" || _animation.HasOverlay || _chain >= 0 || _previewing;
        _edge.Tick(elapsed, hit.Contains(Win32Native.Cursor()), Interacting || busy, ReducedMotion);
        double progress = _edge.Progress;
        if (progress == _lastEdge) { if (progress == 1 && _ball.Child != _portrait) { _ball.Child = _portrait; _shownIndex = -1; RenderFrame(); } return; }
        _lastEdge = progress;
        double eased = progress * progress * (3 - 2 * progress);
        Width = PetSize * (0.33 + 0.67 * eased);
        UpdateLayout();
        bounds = Win32Native.Bounds(this);
        Win32Native.MoveWithoutActivation(this, _dockSide == "left" ? _dockWork.Left : _dockWork.Right - bounds.Width, _dockY);
        if (progress < 1)
        {
            var frame = EdgeArt.Frame((int)Math.Round(progress * 7));
            if (frame is null) { _ball.Child = _portrait; return; }
            _edgeImage.Source = frame;
            double size = PetSize * 0.68;
            _edgeImage.Width = _edgeImage.Height = size;
            double left = -size * 0.25 + (PetSize * 0.25 + size * 0.25) * eased;
            Canvas.SetLeft(_edgeImage, _dockSide == "left" ? left : Width - left - size);
            Canvas.SetTop(_edgeImage, PetSize * 0.08);
            _edgeImage.RenderTransform = new ScaleTransform(_dockSide == "left" ? 1 : -1, 1);
            _edgeCanvas.Width = Width; _edgeCanvas.Height = _ball.Height; _ball.Child = _edgeCanvas;
            double fade = Math.Clamp((progress - 0.8) / 0.2, 0, 1);
            _edgeImage.Opacity = 1 - fade; _edgeIdleImage.Opacity = fade; _edgeIdleImage.Source = _portrait.Source;
            _edgeIdleImage.Width = PetSize; _edgeIdleImage.Height = _ball.Height;
            Canvas.SetLeft(_edgeIdleImage, _dockSide == "left" ? 0 : Width - PetSize);
            Canvas.SetTop(_edgeIdleImage, 0);
        }
        else { _ball.Child = _portrait; _shownIndex = -1; RenderFrame(); }
    }
}
