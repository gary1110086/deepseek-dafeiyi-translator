using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Platform;
using DaFeiYi.Storage;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfClipboard = System.Windows.Clipboard;
using WpfColor = System.Windows.Media.Color;
using WpfDataObject = System.Windows.IDataObject;
using WpfDragDropEffects = System.Windows.DragDropEffects;
using WpfImage = System.Windows.Controls.Image;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;
using WpfRichTextBox = System.Windows.Controls.RichTextBox;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace DaFeiYi.Desktop.Views;

internal static class DialogChrome
{
    public static Border Wrap(Window window, UIElement content, double padding = 16)
    {
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.AllowsTransparency = true;
        window.Background = WpfBrushes.Transparent;
        window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Text.Primary");
        window.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "Font.Ui");
        var card = new Border { Margin = new Thickness(10), Padding = new Thickness(padding), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Child = content };
        card.SetResourceReference(Border.BackgroundProperty, "Surface.Canvas");
        card.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");
        card.Effect = new DropShadowEffect { Color = ThemeManager.Color("Color.Shadow"), BlurRadius = 22, ShadowDepth = 5, Opacity = 0.18 };
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (ThemeManager.IsInteractive(e.OriginalSource as DependencyObject, card) || e.LeftButton != MouseButtonState.Pressed) return;
            try { window.DragMove(); Win32Native.Clamp(window); e.Handled = true; } catch (InvalidOperationException) { }
        };
        window.Content = card;
        return card;
    }

    public static DockPanel Header(string title, Action close)
    {
        var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var x = new WpfButton { Content = "×", Style = (Style)System.Windows.Application.Current.FindResource("IconButton"), FontSize = 16 };
        x.Click += (_, _) => close();
        DockPanel.SetDock(x, Dock.Right);
        var tb = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
        dp.Children.Add(x); dp.Children.Add(tb);
        return dp;
    }
}

public sealed class TermPeekWindow : Window
{
    public event Action? BookRequested;
    private bool _closing;

    public TermPeekWindow(TermEntry entry, AppSettings settings)
    {
        Title = "大肥译 · 术语轻卡";
        Width = 360; Height = 360; Topmost = true; ShowInTaskbar = false; ShowActivated = true;
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = DialogChrome.Header(entry.Term, Close);
        Grid.SetRow(head, 0); grid.Children.Add(head);

        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        if (!string.IsNullOrWhiteSpace(entry.PreferredTranslation)) doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("我的常用译法", entry.PreferredTranslation, 300, settings, true));
        doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("收藏解释", entry.Explanation, 300, settings));
        if (!string.IsNullOrWhiteSpace(entry.Note)) doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("个人笔记", entry.Note, 300, settings));
        var rtb = new WpfRichTextBox { IsReadOnly = true, IsDocumentEnabled = true, Document = doc, BorderThickness = new Thickness(0), Background = WpfBrushes.Transparent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(rtb, 1); grid.Children.Add(rtb);

        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var openBook = new WpfButton { Content = "打开术语本", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton") };
        openBook.Click += (_, _) => { BookRequested?.Invoke(); Close(); };
        DockPanel.SetDock(openBook, Dock.Right);
        var hint = new TextBlock { Text = "本地术语 · 零网络请求", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
        foot.Children.Add(openBook); foot.Children.Add(hint);
        Grid.SetRow(foot, 2); grid.Children.Add(foot);

        DialogChrome.Wrap(this, grid, 14);
        Closing += (_, _) => _closing = true;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Deactivated += (_, _) => Dispatcher.BeginInvoke(() => { if (!_closing) Close(); });
    }
}

public sealed class TermEditorWindow : Window
{
    public event Action<TermEntry>? Saved;
    private readonly TermStore _store;
    private readonly string _id;
    private readonly WpfTextBox _term, _pref, _exp, _note, _ctx;
    private readonly TextBlock _feedback;

    public TermEditorWindow(TermStore store, TermEntry entry)
    {
        _store = store; _id = entry.Id;
        Title = "大肥译 · 编辑术语";
        Width = 480; Height = 560; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = DialogChrome.Header(string.IsNullOrEmpty(_id) ? "收藏术语" : "编辑术语", Close);
        Grid.SetRow(head, 0); grid.Children.Add(head);

        _term = Box(entry.Term, false); _term.MaxLength = 200;
        _pref = Box(entry.PreferredTranslation, false); _pref.MaxLength = 300; _pref.Tag = "如：自旋轨道力矩（翻译时参考）";
        _exp = Box(entry.Explanation, true); _exp.Height = 130;
        _note = Box(entry.Note, true); _note.Height = 76;
        _ctx = Box(entry.Context, true); _ctx.Height = 64;

        var form = new StackPanel();
        AddField(form, "术语", _term);
        AddField(form, "我的常用译法（可选）", _pref);
        AddField(form, "解释 / 译文（支持 Markdown 与公式）", _exp);
        AddField(form, "个人笔记", _note);
        form.Children.Add(new Expander { Header = "原文上下文", Content = _ctx, Margin = new Thickness(0, 4, 0, 8) });
        var scroll = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);

        var foot = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var saveBtn = new WpfButton { Content = "保存", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(16, 7, 16, 7) };
        saveBtn.Click += (_, _) => Save();
        DockPanel.SetDock(saveBtn, Dock.Right);
        _feedback = new TextBlock { Text = "本机 DPAPI 加密保存", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        _feedback.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
        foot.Children.Add(saveBtn); foot.Children.Add(_feedback);
        Grid.SetRow(foot, 2); grid.Children.Add(foot);

        DialogChrome.Wrap(this, grid, 16);
        Loaded += (_, _) => _term.Focus();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Save(); e.Handled = true; } };
    }

    private static WpfTextBox Box(string? text, bool multi) =>
        new() { Text = text ?? "", AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden, Margin = new Thickness(0, 0, 0, 10) };

    private static void AddField(StackPanel sp, string label, UIElement field)
    {
        var l = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        l.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
        sp.Children.Add(l); sp.Children.Add(field);
    }

    private void Save()
    {
        try { var saved = _store.SaveTerm(_id, _term.Text, _exp.Text, _ctx.Text, _note.Text, _pref.Text); Saved?.Invoke(saved); Close(); }
        catch (Exception ex) { _feedback.Text = ex.Message; _feedback.Foreground = ThemeManager.Brush("Status.Danger"); }
    }
}

public sealed class TermBookWindow : Window
{
    public event Action<TermEntry>? OpenInReaderRequested;
    private readonly TermStore _store;
    private AppSettings _settings;
    private readonly System.Windows.Controls.ListBox _list;
    private readonly WpfTextBox _search;
    private readonly TextBlock _count, _title, _meta, _feedback;
    private readonly WpfRichTextBox _preview;
    private readonly WpfButton _edit, _copy, _open, _del;
    private TermEditorWindow? _editor;
    private string _pendingDeleteId = "";

    public TermBookWindow(TermStore store, AppSettings settings)
    {
        _store = store; _settings = settings.Clone();
        Title = "大肥译 · 术语本";
        Width = 740; Height = 560; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = DialogChrome.Header("术语本", Close);
        Grid.SetRow(head, 0); grid.Children.Add(head);

        var searchRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var addBtn = new WpfButton { Content = "＋ 新建术语", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(8, 0, 0, 0) };
        addBtn.Click += (_, _) => OpenEditor(new TermEntry());
        DockPanel.SetDock(addBtn, Dock.Right);
        _search = new WpfTextBox { Tag = "搜索术语、译法、解释或笔记…" };
        searchRow.Children.Add(addBtn); searchRow.Children.Add(_search);
        Grid.SetRow(searchRow, 1); grid.Children.Add(searchRow);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _list = new System.Windows.Controls.ListBox { Background = WpfBrushes.Transparent, BorderThickness = new Thickness(0), DisplayMemberPath = "Term" };
        _list.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Text.Primary");
        var listCard = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(6), Child = _list };
        listCard.SetResourceReference(Border.BackgroundProperty, "Surface.Subtle");
        listCard.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");
        body.Children.Add(listCard);

        var detail = new Grid { Margin = new Thickness(16, 0, 0, 0) };
        detail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        detail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        detail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        detail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _title = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        _title.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
        _meta = new TextBlock { FontSize = 11, Margin = new Thickness(0, 4, 0, 10) };
        _meta.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
        _preview = new WpfRichTextBox { IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0), Background = WpfBrushes.Transparent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(_title, 0); Grid.SetRow(_meta, 1); Grid.SetRow(_preview, 2);
        detail.Children.Add(_title); detail.Children.Add(_meta); detail.Children.Add(_preview);

        _count = new TextBlock { FontSize = 11 }; _count.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted"); DockPanel.SetDock(_count, Dock.Right);
        _feedback = new TextBlock { Text = "独立于历史记录 · 仅保存在本机", FontSize = 11 }; _feedback.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");

        var acts = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        _edit = new WpfButton { Content = "编辑", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0, 0, 6, 0) };
        _copy = new WpfButton { Content = "复制", Margin = new Thickness(0, 0, 6, 0) };
        _open = new WpfButton { Content = "浮窗查看", Margin = new Thickness(0, 0, 6, 0) };
        _del = new WpfButton { Content = "删除" }; _del.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Status.Danger");
        _edit.Click += (_, _) => { if (_list.SelectedItem is TermEntry e) OpenEditor(e); };
        _copy.Click += (_, _) => { if (_list.SelectedItem is TermEntry e) try { WpfClipboard.SetText($"{e.Term}\n\n{e.Explanation}"); _feedback.Text = "已复制"; } catch { } };
        _open.Click += (_, _) => { if (_list.SelectedItem is TermEntry e) OpenInReaderRequested?.Invoke(e); };
        _del.Click += (_, _) => DeleteSelected();
        acts.Children.Add(_edit); acts.Children.Add(_copy); acts.Children.Add(_open); acts.Children.Add(_del);
        Grid.SetRow(acts, 3); detail.Children.Add(acts);
        Grid.SetColumn(detail, 1); body.Children.Add(detail);
        Grid.SetRow(body, 2); grid.Children.Add(body);

        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        foot.Children.Add(_count); foot.Children.Add(_feedback);
        Grid.SetRow(foot, 3); grid.Children.Add(foot);

        DialogChrome.Wrap(this, grid, 18);
        _search.TextChanged += (_, _) => Refresh(null);
        _list.SelectionChanged += (_, _) => { _pendingDeleteId = ""; _del.Content = "删除"; RenderSelected(); };
        Closed += (_, _) => _editor?.Close();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { _search.Focus(); e.Handled = true; } };
        Refresh(null);
    }

    public void UpdateSettings(AppSettings s) { _settings = s.Clone(); RenderSelected(); }

    public void Refresh(string? selectId)
    {
        string target = selectId ?? (_list.SelectedItem as TermEntry)?.Id ?? "";
        var items = _store.Search(_search.Text);
        _list.ItemsSource = items;
        _count.Text = $"{_store.Count} 条收藏 · {items.Count} 匹配";
        _list.SelectedItem = items.FirstOrDefault(x => x.Id == target) ?? items.FirstOrDefault();
        RenderSelected();
    }

    private void RenderSelected()
    {
        var e = _list.SelectedItem as TermEntry;
        _edit.IsEnabled = _copy.IsEnabled = _open.IsEnabled = _del.IsEnabled = e is not null;
        if (e is null)
        {
            _title.Text = string.IsNullOrWhiteSpace(_search.Text) ? "收藏你的第一条专业术语" : "无匹配术语";
            _meta.Text = "";
            _preview.Document = AcademicMarkdownRenderer.Render("在浮窗点击「收藏」或右上角「＋ 新建术语」，记录专属常用译法与笔记。", 420, _settings);
            return;
        }
        _title.Text = e.Term;
        _meta.Text = DateTime.TryParse(e.UpdatedUtc, out var dt) ? $"更新于 {dt.ToLocalTime():yyyy-MM-dd HH:mm}" : "";
        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        if (!string.IsNullOrWhiteSpace(e.PreferredTranslation)) doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("我的常用译法", e.PreferredTranslation, 440, _settings, true));
        doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("解释 / 译文", e.Explanation, 440, _settings));
        if (!string.IsNullOrWhiteSpace(e.Note)) doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("个人笔记", e.Note, 440, _settings));
        if (!string.IsNullOrWhiteSpace(e.Context)) doc.Blocks.Add(AcademicMarkdownRenderer.BuildCard("原文上下文", e.Context, 440, _settings));
        _preview.Document = doc;
    }

    private void OpenEditor(TermEntry e)
    {
        if (_editor is not null) { _editor.Activate(); return; }
        _editor = new TermEditorWindow(_store, e.Clone()) { Owner = this };
        _editor.Saved += saved => { _search.Clear(); Refresh(saved.Id); _feedback.Text = "已保存 · " + saved.Term; };
        _editor.Closed += (_, _) => _editor = null;
        _editor.Show(); _editor.Activate();
    }

    private void DeleteSelected()
    {
        if (_list.SelectedItem is not TermEntry e) return;
        if (_pendingDeleteId != e.Id) { _pendingDeleteId = e.Id; _del.Content = "确认删除"; _feedback.Text = "再次点击确认删除"; return; }
        _store.Delete(e.Id); Refresh(null); _feedback.Text = "已删除";
    }
}

public sealed class ReadingImagePreviewWindow : Window
{
    public event Action? EscapeCancelled;
    private readonly List<ImagePayload> _items;
    private readonly StackPanel _list = new();
    private readonly TextBlock _notice;
    private readonly WpfButton _confirm;
    private readonly Action<List<ImagePayload>> _onConfirm;

    public ReadingImagePreviewWindow(List<ImagePayload> images, string targetName, Action<List<ImagePayload>> onConfirm)
    {
        _items = images.Select(i => i.Clone()).ToList();
        _onConfirm = onConfirm;
        Title = "大肥译 · 图片预览";
        Width = 440; Height = 460; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = DialogChrome.Header($"添加图片至「{targetName}」", Close);
        Grid.SetRow(head, 0); grid.Children.Add(head);

        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);

        _notice = new TextBlock { Text = "确认后仅添加到材料列表，输入问题后才发送。", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        _notice.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
        Grid.SetRow(_notice, 2); grid.Children.Add(_notice);

        var foot = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancel = new WpfButton { Content = "取消", Margin = new Thickness(0, 0, 8, 0) }; cancel.Click += (_, _) => Close();
        _confirm = new WpfButton { Content = "添加图片", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton") };
        _confirm.Click += (_, _) => { if (_items.Count > 0) _onConfirm(_items.Select(i => i.Clone()).ToList()); };
        foot.Children.Add(cancel); foot.Children.Add(_confirm);
        Grid.SetRow(foot, 3); grid.Children.Add(foot);

        DialogChrome.Wrap(this, grid, 16);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { EscapeCancelled?.Invoke(); Close(); e.Handled = true; } };
        Rebuild();
    }

    public void SetNotice(string text) { _notice.Text = text; _notice.Foreground = ThemeManager.Brush("Status.Danger"); }

    private void Rebuild()
    {
        _list.Children.Clear();
        _confirm.IsEnabled = _items.Count > 0;
        for (int i = 0; i < _items.Count; i++)
        {
            var img = _items[i];
            var card = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8) };
            card.SetResourceReference(Border.BackgroundProperty, "Surface.Subtle");
            card.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");
            var row = new DockPanel();
            var rem = new WpfButton { Content = "移除", Style = (Style)System.Windows.Application.Current.FindResource("GhostButton"), VerticalAlignment = VerticalAlignment.Center };
            rem.Click += (_, _) => { _items.Remove(img); Rebuild(); };
            DockPanel.SetDock(rem, Dock.Right);
            var thumb = new WpfImage { Source = ImageCodec.ToBitmap(img.Png, 160), Height = 64, MaxWidth = 100, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 10, 0) };
            DockPanel.SetDock(thumb, Dock.Left);
            var meta = new TextBlock { Text = $"图片 {i + 1}\n{img.Width} × {img.Height} px · {Math.Max(1, img.Png.Length / 1024)} KB", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            meta.SetResourceReference(TextBlock.ForegroundProperty, "Text.Secondary");
            row.Children.Add(rem); row.Children.Add(thumb); row.Children.Add(meta);
            card.Child = row;
            _list.Children.Add(card);
        }
    }
}

public sealed class ReadingMaterialsWindow : Window
{
    public event Action<string>? RemoveMaterialRequested, SwitchTopicRequested, SaveTopicRequested;
    public event Action? AddTextRequested, AddFileRequested, AddClipboardRequested, ClearRequested, NewQuestionRequested, ReturnReaderRequested;
    public event Action<WpfDataObject>? FilesDropped;

    private readonly StackPanel _list = new();
    private readonly WpfTextBox _titleBox = new() { MinWidth = 160 };
    private readonly System.Windows.Controls.ComboBox _topics = new() { MinWidth = 140 };
    private readonly TextBlock _notice;
    private bool _syncing;

    public ReadingMaterialsWindow()
    {
        Title = "大肥译 · 多材料阅读";
        Width = 540; Height = 520; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen; AllowDrop = true;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = DialogChrome.Header("本次提问材料（文字与图片）", Close);
        Grid.SetRow(head, 0); grid.Children.Add(head);

        var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        WpfButton Btn(string t, Action a, bool primary = false)
        {
            var b = new WpfButton { Content = t, Margin = new Thickness(0, 0, 6, 6) };
            if (primary) b.Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton");
            b.Click += (_, _) => a();
            return b;
        }
        tools.Children.Add(Btn("＋ 选中文字", () => AddTextRequested?.Invoke(), true));
        tools.Children.Add(Btn("＋ 图片文件", () => AddFileRequested?.Invoke()));
        tools.Children.Add(Btn("＋ 剪贴板图", () => AddClipboardRequested?.Invoke()));
        tools.Children.Add(Btn("清空", () => ClearRequested?.Invoke()));
        tools.Children.Add(Btn("新问题", () => NewQuestionRequested?.Invoke()));
        Grid.SetRow(tools, 1); grid.Children.Add(tools);

        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 2); grid.Children.Add(scroll);

        var foot = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var topicRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        topicRow.Children.Add(_titleBox);
        topicRow.Children.Add(Btn("保存为专题", () => SaveTopicRequested?.Invoke(_titleBox.Text)));
        topicRow.Children.Add(_topics);
        topicRow.Children.Add(Btn("回到浮窗提问", () => { ReturnReaderRequested?.Invoke(); Close(); }, true));
        _notice = new TextBlock { Text = "可拖入 PNG/JPG 图片；问答自动进入历史，保存专题可保留原图。", FontSize = 11, TextWrapping = TextWrapping.Wrap };
        _notice.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
        foot.Children.Add(topicRow); foot.Children.Add(_notice);
        Grid.SetRow(foot, 3); grid.Children.Add(foot);

        DialogChrome.Wrap(this, grid, 16);
        _topics.SelectionChanged += (_, _) => { if (!_syncing && _topics.SelectedItem is ComboBoxItem ci && ci.Tag is string id) SwitchTopicRequested?.Invoke(id); };
        PreviewDragOver += (_, e) => { e.Effects = WpfDragDropEffects.Copy; e.Handled = true; };
        PreviewDrop += (_, e) => { e.Handled = true; FilesDropped?.Invoke(e.Data); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    public void SetNotice(string text) => _notice.Text = text;

    public void Bind(ReadingSession? active, IReadOnlyList<ReadingSession> savedTopics, bool isSaved, string suggestedTitle)
    {
        _syncing = true;
        _titleBox.Text = isSaved && active is not null ? active.Title : suggestedTitle;
        _topics.Items.Clear();
        _topics.Items.Add(new ComboBoxItem { Content = "打开已保存专题…", IsEnabled = false });
        foreach (var t in savedTopics)
            _topics.Items.Add(new ComboBoxItem { Content = $"{t.Title} ({t.Materials.Count})", Tag = t.Id });
        _topics.SelectedIndex = 0;
        _syncing = false;

        _list.Children.Clear();
        if (active is null || active.Materials.Count == 0)
        {
            var empty = new TextBlock { Text = "暂无材料。点击上方按钮或直接把图片拖到这里。", FontSize = 12, Margin = new Thickness(4, 16, 4, 16) };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
            _list.Children.Add(empty);
            return;
        }
        foreach (var m in active.Materials)
        {
            string id = m.Id;
            var card = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8) };
            card.SetResourceReference(Border.BackgroundProperty, "Surface.Subtle");
            card.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");
            var row = new DockPanel();
            var rem = new WpfButton { Content = "移除", Style = (Style)System.Windows.Application.Current.FindResource("GhostButton"), VerticalAlignment = VerticalAlignment.Top };
            rem.Click += (_, _) => RemoveMaterialRequested?.Invoke(id);
            DockPanel.SetDock(rem, Dock.Right);
            row.Children.Add(rem);

            var content = new StackPanel();
            var lbl = new TextBlock { Text = ReadingNames.Label(active.Materials, m), FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "Accent.Primary");
            content.Children.Add(lbl);
            if (m.Image is not null) content.Children.Add(new WpfImage { Source = ImageCodec.ToBitmap(m.Image.Png, 240), Height = 72, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Stretch = Stretch.Uniform });
            else
            {
                var txt = new TextBlock { Text = m.Text, FontSize = 12, MaxHeight = 60, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
                txt.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
                content.Children.Add(txt);
            }
            row.Children.Add(content);
            card.Child = row;
            _list.Children.Add(card);
        }
    }
}

public sealed class OcrOverlayWindow : Window
{
    private static readonly SolidColorBrush Veil = Freeze(new SolidColorBrush(WpfColor.FromArgb(20, 18, 22, 28)));
    private static readonly SolidColorBrush RegionFill = Freeze(new SolidColorBrush(WpfColor.FromArgb(40, 31, 95, 139)));
    private static readonly SolidColorBrush SelectFill = Freeze(new SolidColorBrush(WpfColor.FromArgb(72, 31, 95, 139)));
    private static SolidColorBrush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

    public event Action<string, string>? TextSubmitted;
    public event Action<ImagePayload>? ImageSubmitted, ReadingImageSubmitted;
    public event Action<string>? ReadingTextSubmitted;
    public bool WasSubmitted { get; private set; }

    private readonly ScreenFrame _frame;
    private OcrDocument? _doc;
    private readonly bool _autoTranslate;
    private bool _imageMode, _dragging, _rectangle;
    private WpfPoint _start;
    private WpfRect _imageArea = WpfRect.Empty;
    private readonly Canvas _surface;
    private readonly WpfTextBox _preview;
    private readonly WpfImage _imgPreview;
    private readonly TextBlock _hint, _previewLabel;
    private readonly Border _card;
    private readonly WpfButton _btnTranslate, _btnPolish, _btnFormula, _btnChart;
    private readonly List<System.Windows.Shapes.Rectangle> _boxes = [];
    private System.Windows.Shapes.Rectangle? _regionBox;

    public OcrOverlayWindow(ScreenFrame frame, bool autoTranslate)
    {
        _frame = frame; _autoTranslate = autoTranslate;
        Title = "大肥译 · 屏幕识字";
        Width = frame.Bounds.Width; Height = frame.Bounds.Height;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; Background = WpfBrushes.Black;

        var root = new Grid();
        root.Children.Add(new WpfImage { Source = frame.Image, Stretch = Stretch.Fill });
        root.Children.Add(new Border { Background = Veil, IsHitTestVisible = false });
        _surface = new Canvas { Background = WpfBrushes.Transparent, Cursor = System.Windows.Input.Cursors.IBeam, ClipToBounds = true };
        root.Children.Add(_surface);

        _hint = new TextBlock { Text = "正在本机 OCR 识字… 可切换「框图 / 公式」 · Esc 退出", FontSize = 11, Margin = new Thickness(0, 3, 0, 0) };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Text.Secondary");

        var btnTextMode = new WpfButton { Content = "文字识字", Margin = new Thickness(0, 0, 6, 0) }; btnTextMode.Click += (_, _) => SetImageMode(false);
        var btnImgMode = new WpfButton { Content = "框图 / 公式", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton") }; btnImgMode.Click += (_, _) => SetImageMode(true);
        var btnClose = new WpfButton { Content = "×", Style = (Style)System.Windows.Application.Current.FindResource("IconButton"), FontSize = 16 }; btnClose.Click += (_, _) => Close();
        DockPanel.SetDock(btnClose, Dock.Right);

        var modeRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
        modeRow.Children.Add(btnTextMode); modeRow.Children.Add(btnImgMode);
        var barInner = new DockPanel();
        barInner.Children.Add(btnClose);
        var barText = new StackPanel();
        var barTitle = new TextBlock { Text = "屏幕识字与框图", FontSize = 13, FontWeight = FontWeights.SemiBold };
        barTitle.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
        barText.Children.Add(barTitle); barText.Children.Add(_hint); barText.Children.Add(modeRow);
        barInner.Children.Add(barText);
        var toolbar = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 10, 10), Margin = new Thickness(16), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Child = barInner };
        toolbar.SetResourceReference(Border.BackgroundProperty, "Surface.Canvas");
        toolbar.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");
        root.Children.Add(toolbar);

        _previewLabel = new TextBlock { Text = "识别原文（可直接修改）", FontSize = 11 };
        _previewLabel.SetResourceReference(TextBlock.ForegroundProperty, "Text.Secondary");
        _imgPreview = new WpfImage { Height = 120, Stretch = Stretch.Uniform, Margin = new Thickness(0, 8, 0, 4), Visibility = Visibility.Collapsed };
        _preview = new WpfTextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 76, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 10) };

        var acts = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var btnJoin = new WpfButton { Content = "用于提问", Margin = new Thickness(0, 0, 6, 0) }; btnJoin.Click += (_, _) => JoinReading();
        var btnReset = new WpfButton { Content = "重选", Style = (Style)System.Windows.Application.Current.FindResource("GhostButton"), Margin = new Thickness(0, 0, 6, 0) }; btnReset.Click += (_, _) => ClearSelection();
        _btnPolish = new WpfButton { Content = "润色", Margin = new Thickness(0, 0, 6, 0) }; _btnPolish.Click += (_, _) => Submit(TranslateMode.Polish);
        var btnExplain = new WpfButton { Content = "解释", Margin = new Thickness(0, 0, 6, 0) }; btnExplain.Click += (_, _) => Submit(TranslateMode.Explain);
        _btnFormula = new WpfButton { Content = "解释公式", Margin = new Thickness(0, 0, 6, 0), Visibility = Visibility.Collapsed }; _btnFormula.Click += (_, _) => SubmitImage("formula");
        _btnChart = new WpfButton { Content = "分析图表", Margin = new Thickness(0, 0, 6, 0), Visibility = Visibility.Collapsed }; _btnChart.Click += (_, _) => SubmitImage("chart");
        _btnTranslate = new WpfButton { Content = "翻译", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton") }; _btnTranslate.Click += (_, _) => Submit(TranslateMode.Translate);
        foreach (var b in new[] { btnJoin, btnReset, _btnPolish, btnExplain, _btnFormula, _btnChart, _btnTranslate }) acts.Children.Add(b);

        var cardInner = new StackPanel();
        cardInner.Children.Add(_previewLabel); cardInner.Children.Add(_imgPreview); cardInner.Children.Add(_preview); cardInner.Children.Add(acts);
        _card = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(14), Margin = new Thickness(16), Width = 500, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed, Child = cardInner };
        _card.SetResourceReference(Border.BackgroundProperty, "Surface.Canvas");
        _card.SetResourceReference(Border.BorderBrushProperty, "Border.Hairline");
        root.Children.Add(_card);
        Content = root;

        Loaded += (_, _) => { Win32Native.SetBounds(this, _frame.Bounds); Activate(); DrawWords(); };
        SizeChanged += (_, _) => { DrawWords(); DrawRegion(); };
        _surface.MouseLeftButtonDown += (_, e) => { if (_doc is null && !_imageMode) return; _start = ToImage(e.GetPosition(_surface)); _rectangle = _imageMode || (Keyboard.Modifiers & ModifierKeys.Shift) != 0; _dragging = true; _surface.CaptureMouse(); UpdateSelection(_start, _start, _rectangle); e.Handled = true; };
        _surface.MouseMove += (_, e) => { if (_dragging) UpdateSelection(_start, ToImage(e.GetPosition(_surface)), _rectangle); };
        _surface.MouseLeftButtonUp += (_, e) => { if (!_dragging) return; _dragging = false; _surface.ReleaseMouseCapture(); UpdateSelection(_start, ToImage(e.GetPosition(_surface)), _rectangle); if (!_imageMode && _autoTranslate && _preview.Text.Trim().Length > 0) Submit(TranslateMode.Translate); e.Handled = true; };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Submit(TranslateMode.Translate); e.Handled = true; } };
    }

    public void SetDocument(OcrDocument doc)
    {
        _doc = doc;
        if (!_imageMode) _hint.Text = doc.Words.Count == 0 ? "未识别到文字，请切换「框图 / 公式」。" : "拖选文字（Shift+拖动矩形框选）· Esc 退出";
        DrawWords();
    }

    public void SetError(string msg) { if (!_imageMode) _hint.Text = msg + " · 可切换「框图 / 公式」"; }

    private void SetImageMode(bool on)
    {
        _imageMode = on;
        ClearSelection();
        _surface.Cursor = on ? System.Windows.Input.Cursors.Cross : System.Windows.Input.Cursors.IBeam;
        _imgPreview.Visibility = _btnFormula.Visibility = _btnChart.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        _btnPolish.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        _previewLabel.Text = on ? "补充问题（可选）" : "识别原文（可直接修改）";
        _btnTranslate.Content = on ? "识别并翻译" : "翻译";
        _hint.Text = on ? "拖动框选公式或图表区域，仅发送裁剪区域 · Esc 退出" : "拖选文字（Shift+拖动矩形框选）· Esc 退出";
        DrawWords();
    }

    private WpfPoint ToImage(WpfPoint p) => new(p.X * _frame.Image.PixelWidth / Math.Max(1, _surface.ActualWidth), p.Y * _frame.Image.PixelHeight / Math.Max(1, _surface.ActualHeight));

    private void DrawWords()
    {
        _surface.Children.Clear(); _boxes.Clear();
        if (_doc is null || _imageMode) return;
        double sx = _surface.ActualWidth / _frame.Image.PixelWidth, sy = _surface.ActualHeight / _frame.Image.PixelHeight;
        var stroke = ThemeManager.Brush("Accent.Primary");
        foreach (var w in _doc.Words)
        {
            var r = new System.Windows.Shapes.Rectangle { Width = w.Bounds.Width * sx, Height = w.Bounds.Height * sy, Stroke = stroke, StrokeThickness = 0.7, Opacity = 0.65, RadiusX = 2, RadiusY = 2, IsHitTestVisible = false };
            Canvas.SetLeft(r, w.Bounds.X * sx); Canvas.SetTop(r, w.Bounds.Y * sy);
            _surface.Children.Add(r); _boxes.Add(r);
        }
    }

    private void DrawRegion()
    {
        if (_regionBox is not null) _surface.Children.Remove(_regionBox);
        _regionBox = null;
        if (!_imageMode || _imageArea.IsEmpty) return;
        double sx = _surface.ActualWidth / _frame.Image.PixelWidth, sy = _surface.ActualHeight / _frame.Image.PixelHeight;
        _regionBox = new System.Windows.Shapes.Rectangle { Width = _imageArea.Width * sx, Height = _imageArea.Height * sy, Stroke = ThemeManager.Brush("Accent.Primary"), StrokeThickness = 2, Fill = RegionFill, IsHitTestVisible = false };
        Canvas.SetLeft(_regionBox, _imageArea.X * sx); Canvas.SetTop(_regionBox, _imageArea.Y * sy);
        _surface.Children.Add(_regionBox);
    }

    private void UpdateSelection(WpfPoint a, WpfPoint b, bool rect)
    {
        if (_imageMode)
        {
            _imageArea = WpfRect.Intersect(new WpfRect(a, b), new WpfRect(0, 0, _frame.Image.PixelWidth, _frame.Image.PixelHeight));
            DrawRegion();
            bool ok = !_imageArea.IsEmpty && _imageArea.Width >= 8 && _imageArea.Height >= 8;
            _card.Visibility = !_dragging && ok ? Visibility.Visible : Visibility.Collapsed;
            if (!_dragging && ok) { var crop = ImageCodec.Crop(_frame, _imageArea, "explain", ""); _imgPreview.Source = ImageCodec.ToBitmap(crop.Png, 320); }
            return;
        }
        if (_doc is null) return;
        var idx = _doc.Indices(a.X, a.Y, b.X, b.Y, rect);
        var set = new HashSet<int>(idx);
        _preview.Text = _doc.Text(idx);
        _card.Visibility = !_dragging && _preview.Text.Trim().Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < _boxes.Count; i++) { _boxes[i].Fill = set.Contains(i) ? SelectFill : WpfBrushes.Transparent; _boxes[i].Opacity = set.Contains(i) ? 1 : 0.65; }
    }

    private void ClearSelection() { _preview.Clear(); _imageArea = WpfRect.Empty; _imgPreview.Source = null; DrawRegion(); _card.Visibility = Visibility.Collapsed; foreach (var b in _boxes) b.Fill = WpfBrushes.Transparent; }

    private void Submit(string mode)
    {
        if (_imageMode) { SubmitImage(mode); return; }
        string text = _preview.Text.Trim();
        if (text.Length is 0 or > 6000) return;
        WasSubmitted = true; Close(); TextSubmitted?.Invoke(text, mode);
    }

    private void SubmitImage(string action)
    {
        if (!_imageMode || _imageArea.IsEmpty) return;
        try { var img = ImageCodec.Crop(_frame, _imageArea, action, _preview.Text); WasSubmitted = true; Close(); ImageSubmitted?.Invoke(img); }
        catch (Exception e) { _hint.Text = e.Message; }
    }

    private void JoinReading()
    {
        try
        {
            if (_imageMode) { if (_imageArea.IsEmpty) return; var img = ImageCodec.Crop(_frame, _imageArea, "explain", _preview.Text); WasSubmitted = true; Close(); ReadingImageSubmitted?.Invoke(img); }
            else { string t = _preview.Text.Trim(); if (t.Length == 0) return; WasSubmitted = true; Close(); ReadingTextSubmitted?.Invoke(t); }
        }
        catch (Exception e) { _hint.Text = e.Message; }
    }
}

public sealed class DemoGuideWindow : Window
{
    public DemoGuideWindow(Action openConnection)
    {
        Title = "大肥译 · 划词示例";
        Width = 480; Height = 360; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var sample = new WpfTextBox { Text = "Spin–orbit torque enables deterministic, current-induced magnetization switching.", IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = 58, Margin = new Thickness(0, 8, 0, 10) };
        var result = new TextBlock { Text = "选中上方英文，点击「模拟译 / 润」即可本地体验（不消耗 API）。", FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
        result.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");

        var btnTr = new WpfButton { Content = "模拟翻译", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0, 0, 8, 0) };
        btnTr.Click += (_, _) => result.Text = string.IsNullOrWhiteSpace(sample.SelectedText) ? "请先拖动选中上方一段文字。" : "自旋轨道力矩实现了由电流驱动的确定性磁化翻转。（本地示例 · 零请求）";
        var btnPol = new WpfButton { Content = "模拟学术润色", Margin = new Thickness(0, 0, 8, 0) };
        btnPol.Click += (_, _) => result.Text = string.IsNullOrWhiteSpace(sample.SelectedText) ? "请先拖动选中上方一段文字。" : "Spin–orbit torque mediates deterministic, current-driven magnetization switching with high efficiency.";
        var btnConn = new WpfButton { Content = "前往连接设置" };
        btnConn.Click += (_, _) => { Close(); openConnection(); };

        var acts = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        acts.Children.Add(btnTr); acts.Children.Add(btnPol); acts.Children.Add(btnConn);

        var sp = new StackPanel();
        sp.Children.Add(DialogChrome.Header("一分钟体验划词与润色", Close));
        sp.Children.Add(sample); sp.Children.Add(result); sp.Children.Add(acts);
        DialogChrome.Wrap(this, sp, 18);
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}

public sealed class AgentEditorWindow : Window
{
    private readonly AgentProfile _draft;
    private readonly Action<AgentProfile> _onSave;
    private readonly System.Windows.Controls.ComboBox _kindBox;
    private readonly WpfTextBox _name, _desc, _cmd, _args, _workDir, _endpoint, _model, _prompt, _timeout;
    private readonly System.Windows.Controls.PasswordBox _apiKey;
    private readonly System.Windows.Controls.CheckBox _useStdin;
    private readonly StackPanel _cliPanel, _httpPanel, _presetsRow;
    private readonly TextBlock _feedback;

    public AgentEditorWindow(AgentProfile draft, Action<AgentProfile> onSave)
    {
        _draft = draft.Clone();
        _draft.Normalize();
        _onSave = onSave;

        bool isBuiltIn = _draft.Kind == AgentKind.BuiltIn;
        Title = isBuiltIn ? $"大肥译 · 编辑专题 Agent（{_draft.Name}）" : "大肥译 · 配置外部 Agent";
        Width = 520; Height = 610; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = DialogChrome.Header(isBuiltIn ? $"编辑专题 Agent · {_draft.Name}" : "添加 / 编辑外部 Agent", Close);
        Grid.SetRow(head, 0); grid.Children.Add(head);

        var form = new StackPanel { Margin = new Thickness(0, 0, 6, 4) };

        _presetsRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        if (!isBuiltIn)
        {
            var pLbl = new TextBlock { Text = "快速模板：", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            pLbl.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
            _presetsRow.Children.Add(pLbl);
            _presetsRow.Children.Add(PresetBtn("Codex CLI", () => ApplyTemplate(AgentKind.Cli, "Codex CLI", "调用本机 Codex CLI 深度分析", "codex", "exec -", true, "", "")));
            _presetsRow.Children.Add(PresetBtn("Claude Code", () => ApplyTemplate(AgentKind.Cli, "Claude Code", "调用本机 Claude Code CLI 解释与排障", "claude", "-p --output-format text", true, "", "")));
            _presetsRow.Children.Add(PresetBtn("Ollama 本地", () => ApplyTemplate(AgentKind.Http, "Ollama 本地模型", "连接本机 Ollama OpenAI 兼容接口", "", "", true, "http://127.0.0.1:11434/v1", "qwen2.5:14b")));
            form.Children.Add(_presetsRow);
        }

        _kindBox = new System.Windows.Controls.ComboBox { Margin = new Thickness(0, 0, 0, 10), IsEnabled = !isBuiltIn };
        _kindBox.ItemsSource = isBuiltIn
            ? new[] { "内置专题 Agent（复用主模型 + 联网工具链）" }
            : new[] { "本机 CLI Agent（通过安全参数 / Stdin 调用）", "外部 HTTP Agent（OpenAI 兼容接口）" };
        _kindBox.SelectedIndex = isBuiltIn ? 0 : (_draft.Kind == AgentKind.Http ? 1 : 0);
        AddField(form, "Agent 类型", _kindBox);

        _name = Box(_draft.Name, false, "例如：Codex CLI / Perplexity / 论文审稿助手");
        _desc = Box(_draft.Description, false, "一句话说明它擅长什么（显示在切换菜单中）");
        AddField(form, "名称", _name);
        AddField(form, "简短说明", _desc);

        // CLI section
        _cliPanel = new StackPanel();
        _cmd = Box(_draft.Command, false, "例如：codex / claude / gemini / agy 或可执行文件绝对路径");
        _args = Box(_draft.Arguments, false, "安全参数模板（可用 {{prompt}} / {{text}} / {{lang}}），例如：exec -");
        _useStdin = new System.Windows.Controls.CheckBox { Content = "通过 UTF-8 标准输入（stdin）投递内容（推荐，支持长文本与多行公式）", IsChecked = _draft.UseStdin, Margin = new Thickness(0, 0, 0, 10) };
        _workDir = Box(_draft.WorkingDirectory, false, "工作目录（可选，留空使用当前目录）");
        AddField(_cliPanel, "可执行命令", _cmd);
        AddField(_cliPanel, "参数模板（不经 cmd /c 拼接，防注入）", _args);
        _cliPanel.Children.Add(_useStdin);
        AddField(_cliPanel, "工作目录（可选）", _workDir);
        form.Children.Add(_cliPanel);

        // HTTP section
        _httpPanel = new StackPanel();
        _endpoint = Box(_draft.Endpoint, false, "https://api.example.com/v1 或 http://127.0.0.1:11434/v1");
        _model = Box(_draft.Model, false, "例如：sonar-pro / deepseek-reasoner / qwen2.5:14b");
        _apiKey = new System.Windows.Controls.PasswordBox { Password = _draft.ApiKey, Margin = new Thickness(0, 0, 0, 10) };
        AddField(_httpPanel, "接口地址（HTTPS 或本机 localhost）", _endpoint);
        AddField(_httpPanel, "模型名称", _model);
        AddField(_httpPanel, "API Key（Windows DPAPI 本机加密；本机 Ollama 可留空）", _apiKey);
        form.Children.Add(_httpPanel);

        _prompt = Box(_draft.SystemPrompt, true, "可选：设定该 Agent 的专属角色与输出排版要求");
        _prompt.Height = 76;
        AddField(form, "专属提示词（可选）", _prompt);

        _timeout = Box(_draft.TimeoutSeconds.ToString(), false, "15 – 300 秒");
        _timeout.Width = 120;
        _timeout.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        AddField(form, "超时时间（秒）", _timeout);

        var scroll = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);

        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var btnSave = new WpfButton { Content = "保存 Agent", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(16, 7, 16, 7) };
        btnSave.Click += (_, _) => Save();
        var btnCancel = new WpfButton { Content = "取消", Margin = new Thickness(0, 0, 8, 0) };
        btnCancel.Click += (_, _) => Close();
        DockPanel.SetDock(btnSave, Dock.Right);
        DockPanel.SetDock(btnCancel, Dock.Right);
        _feedback = new TextBlock { Text = "所有配置与密钥仅保存在本机", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _feedback.SetResourceReference(TextBlock.ForegroundProperty, "Text.Muted");
        foot.Children.Add(btnSave); foot.Children.Add(btnCancel); foot.Children.Add(_feedback);
        Grid.SetRow(foot, 2); grid.Children.Add(foot);

        DialogChrome.Wrap(this, grid, 16);
        _kindBox.SelectionChanged += (_, _) => SyncPanels();
        SyncPanels();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private WpfButton PresetBtn(string text, Action onClick)
    {
        var b = new WpfButton { Content = text, Style = (Style)System.Windows.Application.Current.FindResource("MiniChipButton"), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 0) };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void ApplyTemplate(string kind, string name, string desc, string cmd, string args, bool stdin, string ep, string model)
    {
        _kindBox.SelectedIndex = kind == AgentKind.Http ? 1 : 0;
        _name.Text = name;
        _desc.Text = desc;
        _cmd.Text = cmd;
        _args.Text = args;
        _useStdin.IsChecked = stdin;
        _endpoint.Text = ep;
        _model.Text = model;
        if (string.IsNullOrWhiteSpace(_prompt.Text))
            _prompt.Text = "请先用 `> **核心结论**：...` 一句话总结，再用清晰的要点与规范 LaTeX 解释关键原理。";
        SyncPanels();
    }

    private void SyncPanels()
    {
        bool isBuiltIn = _draft.Kind == AgentKind.BuiltIn;
        bool isHttp = !isBuiltIn && _kindBox.SelectedIndex == 1;
        bool isCli = !isBuiltIn && !isHttp;
        _cliPanel.Visibility = isCli ? Visibility.Visible : Visibility.Collapsed;
        _httpPanel.Visibility = isHttp ? Visibility.Visible : Visibility.Collapsed;
    }

    private static WpfTextBox Box(string? text, bool multi, string placeholder) =>
        new() { Text = text ?? "", Tag = placeholder, AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden, Margin = new Thickness(0, 0, 0, 9) };

    private static void AddField(StackPanel sp, string label, UIElement field)
    {
        var l = new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        l.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
        sp.Children.Add(l); sp.Children.Add(field);
    }

    private void Save()
    {
        try
        {
            var next = _draft.Clone();
            if (next.Kind != AgentKind.BuiltIn)
                next.Kind = _kindBox.SelectedIndex == 1 ? AgentKind.Http : AgentKind.Cli;
            next.Name = _name.Text.Trim();
            next.Description = _desc.Text.Trim();
            next.SystemPrompt = _prompt.Text.Trim();
            next.TimeoutSeconds = int.TryParse(_timeout.Text.Trim(), out int sec) ? sec : 90;

            if (string.IsNullOrWhiteSpace(next.Name))
                throw new ArgumentException("请填写 Agent 名称。");

            if (next.Kind == AgentKind.Cli)
            {
                next.Command = _cmd.Text.Trim();
                next.Arguments = _args.Text.Trim();
                next.UseStdin = _useStdin.IsChecked == true;
                next.WorkingDirectory = _workDir.Text.Trim();
                if (string.IsNullOrWhiteSpace(next.Command))
                    throw new ArgumentException("请填写本机 CLI 可执行命令（例如 codex / claude）。");
            }
            else if (next.Kind == AgentKind.Http)
            {
                next.Endpoint = _endpoint.Text.Trim();
                next.Model = _model.Text.Trim();
                next.ApiKey = _apiKey.Password.Trim();
                PromptEngine.ValidateEndpoint(next.Endpoint);
                if (string.IsNullOrWhiteSpace(next.Model))
                    throw new ArgumentException("请填写外部 HTTP Agent 使用的模型名称。");
            }

            next.Normalize();
            _onSave(next);
            Close();
        }
        catch (Exception ex)
        {
            _feedback.Text = ex.Message;
            _feedback.Foreground = ThemeManager.Brush("Status.Danger");
        }
    }
}
