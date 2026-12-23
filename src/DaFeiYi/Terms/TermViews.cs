using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace LightTranslate {
    public class TermPeek : Window {
        public event Action BookRequested; bool closing;
        public TermPeek(TermEntry entry, Settings settings) {
            Title = "大肥译 · 已收藏术语"; Width = 370; Height = 420; Topmost = true; ShowInTaskbar = false; ShowActivated = true;
            var root = Ui.Rows(false, true, false);
            var close = Ui.Button("×", Close, false); close.Width = 28; close.Padding = Ui.Pad(0); DockPanel.SetDock(close, Dock.Right);
            var term = Ui.Text(entry.Term, 18, "#F4F1E8"); term.MaxHeight = 70; term.Margin = Ui.Pad(0, 4, 0, 0);
            var head = new DockPanel { Margin = Ui.Pad(0, 0, 0, 12) }; head.Children.Add(close); head.Children.Add(Ui.V(Ui.Text("已收藏术语", 10, "#8CD3DF"), term)); Ui.Row(root, head, 0);
            var doc = new FlowDocument { FontSize = settings.ReadingFontSize, LineHeight = settings.ReadingFontSize * settings.ReadingLineSpacing, PagePadding = Ui.Pad(0), Foreground = Ui.Brush("#DEE8F4"), FontFamily = Ui.Font };
            if (!string.IsNullOrWhiteSpace(entry.PreferredTranslation)) doc.Blocks.Add(ReadingTypography.Card("我的常用译法", entry.PreferredTranslation, 320, settings, "note"));
            doc.Blocks.Add(ReadingTypography.Card("收藏解释", entry.Explanation, 320, settings, "answer"));
            if (!string.IsNullOrWhiteSpace(entry.Note)) doc.Blocks.Add(ReadingTypography.Card("我的笔记", entry.Note, 320, settings, "note"));
            Ui.Row(root, new RichTextBox { IsReadOnly = true, IsDocumentEnabled = true, Document = doc, BorderThickness = Ui.Pad(0), Background = Brushes.Transparent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = Ui.Pad(0) }, 1);
            var book = Ui.Button("打开术语本", () => { if (BookRequested != null) BookRequested(); Close(); }, true); DockPanel.SetDock(book, Dock.Right);
            var hint = Ui.Text("本地收藏 · 未请求 API", 10, "#AEBFD3"); hint.VerticalAlignment = VerticalAlignment.Center;
            var footer = new DockPanel { Margin = Ui.Pad(0, 12, 0, 0) }; footer.Children.Add(book); footer.Children.Add(hint); Ui.Row(root, footer, 2); Ui.Frame(this, root, 14);
            Closing += (s, e) => closing = true;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
            Deactivated += (s, e) => Dispatcher.BeginInvoke(new Action(() => { if (!closing) Close(); }));
        }
    }

    public class TermEditor : Window {
        readonly TextBox term, explanation, context, note, preferred; readonly TextBlock feedback;
        readonly TermStore store; readonly string id;
        public event Action<TermEntry> Saved;
        public TermEditor(TermStore collection, TermEntry entry) {
            store = collection; id = entry.Id; Title = Ui.T("大肥译 · 收藏术语"); Width = 490; Height = 620; MinWidth = 420; MinHeight = 420; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var root = Ui.Rows(false, true, false);
            var head = Ui.Header(string.IsNullOrEmpty(id) ? "收藏一个术语" : "编辑术语", Close, 20); head.Margin = Ui.Pad(0, 0, 0, 16); Ui.Row(root, head, 0);
            term = Box(entry.Term, false); term.MaxLength = 200; explanation = Box(entry.Explanation, true); explanation.MinHeight = 150; explanation.MaxHeight = 220;
            context = Box(entry.Context, true); context.MaxLength = 6000; context.MinHeight = 70; note = Box(entry.Note, true); note.MaxLength = 6000; note.MinHeight = 80;
            preferred = Box(entry.PreferredTranslation, false); preferred.MaxLength = 300; preferred.Tag = Ui.T("例如：点阵 / 自旋轨道力矩（可选）");
            var form = Ui.V(
                Ui.Labelled("术语", term, "可以收藏一个词，也可以收藏短句，最多 200 字。"),
                Ui.Labelled("我的常用译法", preferred, "本段匹配时作为翻译参考；解释和个人笔记不会附加到请求。"),
                Ui.Labelled("解释 / 译文", explanation, "保留 Markdown 与数学公式，在术语本中自动渲染。"),
                Ui.Labelled("我的笔记", note, "例如：和 basis 的区别；老师使用的含义。"),
                new Expander { Header = Ui.T("原文上下文"), Content = context, Margin = Ui.Pad(0, 0, 0, 10) }
            );
            Ui.Row(root, new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }, 1);
            feedback = Ui.Lbl("仅保存在本机 · Windows 加密", 11, "#AEBFD3"); feedback.VerticalAlignment = VerticalAlignment.Center; feedback.MaxWidth = 290;
            var footer = Ui.Cols(feedback, Ui.Button("保存收藏", Save, true)); footer.Margin = Ui.Pad(0, 14, 0, 0); Ui.Row(root, footer, 2); Ui.Frame(this, root, 18);
            Loaded += (s, e) => { term.Focus(); if (string.IsNullOrWhiteSpace(term.Text)) feedback.Text = "先为这段内容填写一个术语或短标题"; };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Save(); e.Handled = true; } };
        }
        static TextBox Box(string text, bool m) { return new TextBox { Text = text ?? "", AcceptsReturn = m, TextWrapping = m ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalScrollBarVisibility = m ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden, Padding = Ui.Pad(10, 8), FontSize = 13 }; }
        internal void Save() { try { var saved = store.SaveTermWithPreference(id, term.Text, explanation.Text, context.Text, note.Text, preferred.Text); if (Saved != null) Saved(saved); Close(); } catch (Exception e) { feedback.Text = e.Message; feedback.Foreground = Ui.Brush("#FFB5AE"); } }
    }

    public class TermBook : Window {
        readonly TermStore store; readonly ListBox list; readonly TextBox search; readonly TextBlock count, title, meta, feedback; readonly RichTextBox preview; readonly Button edit, copy, remove, open;
        TermEditor editor; string deleteId = ""; Settings readingSettings;
        public event Action<TermEntry> OpenRequested;
        internal int VisibleCount { get { return list.Items.Count; } }
        internal TermEntry Selection { get { return list.SelectedItem as TermEntry; } }

        public TermBook(TermStore collection, Settings style = null) {
            readingSettings = (style ?? new Settings()).Copy(); store = collection;
            Title = Ui.T("大肥译 · 术语收藏"); Width = 770; Height = 590; MinWidth = 650; MinHeight = 440; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var root = Ui.Rows(false, false, true, false);
            var close = Ui.Button("×", Close, false); DockPanel.SetDock(close, Dock.Right); count = Ui.Text("", 11, "#AEBFD3");
            var head = new DockPanel { Margin = Ui.Pad(0, 0, 0, 14) }; head.Children.Add(close); head.Children.Add(Ui.H(WhaleTheme.Portrait(40), Ui.V(Ui.Lbl("术语收藏", 21, "#F4F1E8"), count))); Ui.Row(root, head, 0);
            search = new TextBox { Tag = Ui.T("搜索术语、解释或笔记…"), Padding = Ui.Pad(11, 8) }; var add = Ui.Button("＋ 新术语", () => Edit(new TermEntry()), true); add.Margin = Ui.Pad(9, 0, 0, 0);
            var searchRow = Ui.Cols(search, add); searchRow.Margin = Ui.Pad(0, 0, 0, 16); Ui.Row(root, searchRow, 1);
            var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) }); body.ColumnDefinitions.Add(new ColumnDefinition());
            list = new ListBox { Background = Brushes.Transparent, Foreground = Ui.Brush("#DEE8F4"), BorderThickness = Ui.Pad(0), Padding = Ui.Pad(5) };
            list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            list.ItemTemplate = (DataTemplate)XamlReader.Parse("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><StackPanel MaxWidth='158' Margin='6,9'><TextBlock Text='{Binding Term}' TextWrapping='Wrap' FontSize='13' FontWeight='SemiBold' Foreground='#DEE8F4'/><TextBlock Text='{Binding Preview}' TextWrapping='Wrap' MaxHeight='36' LineHeight='17' TextTrimming='CharacterEllipsis' FontSize='10' Foreground='#AEBFD3' Margin='0,5,0,0'/></StackPanel></DataTemplate>");
            list.ItemContainerStyle = (Style)XamlReader.Parse("<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Border x:Name='Body' Background='Transparent' CornerRadius='8' Margin='0,2'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsSelected' Value='True'><Setter TargetName='Body' Property='Background' Value='#294760'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Body' Property='Background' Value='#213C55'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
            body.Children.Add(Ui.Card(list, "#101E32", "#344A63", 11, 3));
            var detail = Ui.Rows(false, false, true, false); detail.Margin = Ui.Pad(20, 0, 0, 0);
            title = Ui.Lbl("收藏以后，理解就留在这里。", 19, "#F4F1E8"); title.MaxHeight = 75; Ui.Row(detail, title, 0);
            meta = Ui.Text("", 10, "#AEBFD3"); meta.Margin = Ui.Pad(0, 7, 0, 12); Ui.Row(detail, meta, 1);
            preview = new RichTextBox { IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = Ui.Pad(0), Background = Brushes.Transparent, Padding = Ui.Pad(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Ui.Row(detail, preview, 2);
            edit = Ui.Button("编辑", () => { if (Selection != null) Edit(Selection); }, true); copy = Ui.Button("复制", Copy, false);
            open = Ui.Button("结果窗", () => { if (Selection != null && OpenRequested != null) OpenRequested(Selection); }, false);
            remove = Ui.Button("删除", Delete, false); remove.Foreground = Ui.Brush("#FFB5AE");
            var acts = Ui.H(edit, copy, open, remove); acts.Margin = Ui.Pad(0, 12, 0, 0);
            foreach (Button b in acts.Children) { b.Padding = Ui.Pad(10, 6); b.Margin = Ui.Pad(0, 0, 6, 0); }
            Ui.Row(detail, acts, 3); Grid.SetColumn(detail, 1); body.Children.Add(detail); Ui.Row(root, body, 2);
            feedback = Ui.Lbl("收藏独立保存 · 解释与笔记留在本机", 11, "#AEBFD3", Ui.Pad(0, 15, 0, 0)); Ui.Row(root, feedback, 3); Ui.Frame(this, root, 20);
            search.TextChanged += (s, e) => Refresh(null); list.SelectionChanged += (s, e) => { deleteId = ""; remove.Content = Ui.T("删除"); Render(); };
            SizeChanged += (s, e) => { if (preview != null) Render(); }; Closed += (s, e) => { if (editor != null) editor.Close(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { search.Focus(); e.Handled = true; } };
            Refresh(null);
        }
        internal void Refresh(string id) { string sel = id ?? (Selection == null ? "" : Selection.Id); var items = store.Search(search.Text); list.ItemsSource = items; count.Text = store.Count + " 个术语 · " + items.Count + " 个匹配"; list.SelectedItem = items.FirstOrDefault(e => e.Id == sel) ?? items.FirstOrDefault(); if (store.LastError.Length > 0) feedback.Text = store.LastError; Render(); }
        internal void SetReadingStyle(Settings s) { readingSettings = s.Copy(); Render(); }
        internal void Reveal(string id) { search.Clear(); Refresh(id); }
        void Render() {
            var e = Selection; foreach (var b in new[] { edit, copy, remove, open }) b.IsEnabled = e != null;
            bool noMatch = e == null && !string.IsNullOrWhiteSpace(search.Text);
            title.Text = e == null ? (noMatch ? "没有匹配的术语" : "收藏以后，理解就留在这里。") : e.Term;
            DateTime t; meta.Text = e == null ? (noMatch ? "尝试缩短搜索词，或清空搜索查看全部收藏。" : "从译文窗口点击书签，收藏第一次理解。") : DateTime.TryParse(e.UpdatedUtc, out t) ? "更新于 " + t.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "";
            double w = Math.Max(240, Width - 280);
            if (e == null) { preview.Document = ReadingTypography.Render(noMatch ? "搜索会检查术语、解释、原文上下文和个人笔记。\n\n也可以点击右上角 **＋ 新术语**，记下新的理解。" : "## 留下真正想记住的词\n\n收藏解释，补上自己的理解，下次遇到就能找到。\n\n支持搜索术语、解释、上下文与笔记。", w, readingSettings); return; }
            var doc = new FlowDocument { FontSize = readingSettings.ReadingFontSize, LineHeight = readingSettings.ReadingFontSize * readingSettings.ReadingLineSpacing, PagePadding = Ui.Pad(0), Foreground = Ui.Brush("#DEE8F4"), FontFamily = Ui.Font };
            if (!string.IsNullOrWhiteSpace(e.PreferredTranslation)) doc.Blocks.Add(ReadingTypography.Card("我的常用译法", e.PreferredTranslation, w, readingSettings, "note"));
            doc.Blocks.Add(ReadingTypography.Card("收藏解释", e.Explanation, w, readingSettings, "answer"));
            if (!string.IsNullOrWhiteSpace(e.Note)) doc.Blocks.Add(ReadingTypography.Card("我的笔记", e.Note, w, readingSettings, "note"));
            if (!string.IsNullOrWhiteSpace(e.Context)) doc.Blocks.Add(ReadingTypography.Card("原文上下文", e.Context, w, readingSettings, "context"));
            preview.Document = doc;
        }
        void Edit(TermEntry e) { if (editor != null) { editor.Activate(); return; } editor = new TermEditor(store, e.Copy()); editor.Owner = this; editor.Saved += saved => { search.Clear(); Refresh(saved.Id); feedback.Text = "已保存 · " + saved.Term; }; editor.Closed += (s, a) => editor = null; editor.Show(); editor.Activate(); }
        void Copy() { if (Selection == null) return; try { Clipboard.SetText(Selection.Term + "\n\n" + Selection.Explanation + (string.IsNullOrWhiteSpace(Selection.Note) ? "" : "\n\n我的笔记：\n" + Selection.Note)); feedback.Text = "已复制术语与解释"; } catch { feedback.Text = "剪贴板忙，请稍后再试"; } }
        void Delete() { if (Selection == null) return; if (deleteId != Selection.Id) { deleteId = Selection.Id; remove.Content = Ui.T("确认删除"); feedback.Text = "再次点击确认删除；选择其他术语可取消。"; return; } try { store.Delete(deleteId); Refresh(null); feedback.Text = "已删除收藏"; } catch (Exception ex) { feedback.Text = ex.Message; } }
    }
}
