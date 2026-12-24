using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using CSharpMath.SkiaSharp;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Themes;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using SkiaSharp;
using WpfMath;
using WpfMath.Parsers;
using WpfMath.Rendering;
using XamlMath;
using M = Markdig.Syntax;
using MI = Markdig.Syntax.Inlines;
using MM = Markdig.Extensions.Mathematics;
using MT = Markdig.Extensions.Tables;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfImage = System.Windows.Controls.Image;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;

namespace DaFeiYi.Desktop.Rendering;

internal sealed class DelimitedMathParser : InlineParser
{
    public DelimitedMathParser() => OpeningCharacters = ['\\'];

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        char next = slice.PeekChar(1);
        if (next is not ('(' or '[')) return false;
        int start = slice.Start;
        string close = next == '[' ? @"\]" : @"\)";
        int end = slice.Text.IndexOf(close, start + 2, StringComparison.Ordinal);
        int source = processor.GetSourcePosition(start, out int line, out int column);
        if (end < 0 || end + 1 > slice.End)
        {
            processor.Inline = new MI.LiteralInline { Content = new StringSlice(slice.Text, start, slice.End), Span = new M.SourceSpan(source, source + slice.End - start), Line = line, Column = column };
            slice.Start = slice.End + 1;
            return true;
        }
        processor.Inline = new MM.MathInline
        {
            Delimiter = '\\',
            DelimiterCount = next == '[' ? 2 : 1,
            Content = new StringSlice(slice.Text, start + 2, end - 1),
            Span = new M.SourceSpan(source, processor.GetSourcePosition(end + 1)),
            Line = line,
            Column = column
        };
        slice.Start = end + 2;
        return true;
    }
}

public static class AcademicMarkdownRenderer
{
    private static readonly WpfFontFamily SansFont = new("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
    private static readonly WpfFontFamily MonoFont = new("Cascadia Code, Consolas");
    private static readonly Dictionary<string, WpfFontFamily> FontCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly MarkdownPipeline Pipeline = BuildPipeline();
    private static readonly Dictionary<string, DrawingImage> MathCache = new(StringComparer.Ordinal);
    private static readonly LinkedList<string> RecentMath = new();

    public static WpfFontFamily ResolveReadingFont(AppSettings settings)
    {
        string id = FontPresets.NormalizeId(settings.ReadingFontFamily, settings.SerifReading);
        string stack = FontPresets.ResolveStack(id);
        if (FontCache.TryGetValue(stack, out var cached)) return cached;
        var ff = new WpfFontFamily(stack);
        FontCache[stack] = ff;
        return ff;
    }

    private static MarkdownPipeline BuildPipeline()
    {
        var b = new MarkdownPipelineBuilder().DisableHtml().UsePipeTables().UseEmphasisExtras().UseMathematics().UseAutoLinks();
        b.InlineParsers.Insert(0, new DelimitedMathParser());
        return b.Build();
    }

    public static FlowDocument Render(string? raw, double width, AppSettings settings, Action<string>? onFormulaClick = null)
    {
        var fg = ThemeManager.Brush("Text.Primary");
        double fontSize = Math.Clamp(settings.ReadingFontSize, 12, 24);
        double lineHeight = fontSize * Math.Clamp(settings.ReadingLineSpacing, 1.4, 2.0);
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontSize = fontSize,
            FontFamily = ResolveReadingFont(settings),
            Foreground = fg,
            LineHeight = lineHeight
        };
        try
        {
            AddBlocks(doc.Blocks, Markdown.Parse(raw ?? "", Pipeline), Math.Max(200, width), fontSize, lineHeight, onFormulaClick);
            if (doc.Blocks.LastBlock is { } last) last.Margin = new Thickness(last.Margin.Left, last.Margin.Top, last.Margin.Right, 0);
        }
        catch
        {
            doc.Blocks.Clear();
            doc.Blocks.Add(new Paragraph(new Run(raw ?? "")) { Margin = new Thickness(0) });
        }
        return doc;
    }

    public static FlowDocument RenderDiff(string? original, string? revised, AppSettings settings)
    {
        var fg = ThemeManager.Brush("Text.Primary");
        double fontSize = Math.Clamp(settings.ReadingFontSize, 12, 24);
        double lineHeight = fontSize * Math.Clamp(settings.ReadingLineSpacing, 1.4, 2.0);
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontSize = fontSize,
            FontFamily = ResolveReadingFont(settings),
            Foreground = fg,
            LineHeight = lineHeight
        };

        var summary = InlineDiffEngine.Compare(original, revised);
        var banner = new Paragraph
        {
            FontFamily = SansFont,
            FontSize = 11,
            LineHeight = 16,
            Foreground = ThemeManager.Brush("Text.Secondary"),
            Background = ThemeManager.Brush("Surface.Subtle"),
            BorderBrush = ThemeManager.Brush("Border.Hairline"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 5, 9, 5),
            Margin = new Thickness(0, 0, 0, 10)
        };
        if (summary.HasChanges)
        {
            banner.Inlines.Add(new Run("逐词对照 · ") { FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush("Accent.Primary") });
            banner.Inlines.Add(new Run($"删改 {summary.Deletions} 处") { Foreground = ThemeManager.Brush("Diff.DeleteFg") });
            banner.Inlines.Add(new Run("  /  "));
            banner.Inlines.Add(new Run($"优化 {summary.Insertions} 处") { Foreground = ThemeManager.Brush("Diff.InsertFg"), FontWeight = FontWeights.SemiBold });
        }
        else
        {
            banner.Inlines.Add(new Run("逐词对照 · 原文与润色结果一致") { FontWeight = FontWeights.SemiBold, Foreground = ThemeManager.Brush("Accent.Primary") });
        }
        doc.Blocks.Add(banner);

        var delBg = ThemeManager.Brush("Diff.DeleteBg");
        var delFg = ThemeManager.Brush("Diff.DeleteFg");
        var insBg = ThemeManager.Brush("Diff.InsertBg");
        var insFg = ThemeManager.Brush("Diff.InsertFg");

        var p = Para(fontSize, lineHeight);
        for (int idx = 0; idx < summary.Segments.Count; idx++)
        {
            var seg = summary.Segments[idx];
            // Add subtle breathing gap when a visual Delete is directly followed by an Insert
            if (idx > 0 && seg.Op == DiffOp.Insert && summary.Segments[idx - 1].Op == DiffOp.Delete
                && !string.IsNullOrWhiteSpace(summary.Segments[idx - 1].Text)
                && !string.IsNullOrWhiteSpace(seg.Text)
                && p.Inlines.Count > 0)
            {
                p.Inlines.Add(new Run(" ") { FontSize = Math.Max(7, fontSize * 0.45) });
            }

            string[] pieces = seg.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Length > 0)
                {
                    var run = new Run(pieces[i]);
                    if (seg.Op == DiffOp.Delete)
                    {
                        if (string.IsNullOrWhiteSpace(pieces[i])) continue;
                        run.Background = delBg;
                        run.Foreground = delFg;
                        run.TextDecorations = TextDecorations.Strikethrough;
                    }
                    else if (seg.Op == DiffOp.Insert)
                    {
                        run.Background = insBg;
                        run.Foreground = insFg;
                        run.FontWeight = FontWeights.Medium;
                    }
                    p.Inlines.Add(run);
                }
                if (i < pieces.Length - 1)
                {
                    doc.Blocks.Add(p);
                    p = Para(fontSize, lineHeight);
                }
            }
        }
        if (p.Inlines.Count > 0 || doc.Blocks.Count == 1) doc.Blocks.Add(p);
        if (doc.Blocks.LastBlock is { } lastBlk) lastBlk.Margin = new Thickness(lastBlk.Margin.Left, lastBlk.Margin.Top, lastBlk.Margin.Right, 0);
        return doc;
    }

    public static Section BuildCard(string heading, string body, double width, AppSettings settings, bool accent = false)
    {
        var sec = new Section
        {
            Background = ThemeManager.Brush("Surface.Subtle"),
            BorderBrush = ThemeManager.Brush(accent ? "Accent.Primary" : "Border.Hairline"),
            BorderThickness = accent ? new Thickness(2.5, 0, 0, 0) : new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 10)
        };
        sec.Blocks.Add(new Paragraph(new Run(heading))
        {
            FontFamily = SansFont,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Brush(accent ? "Accent.Primary" : "Text.Secondary"),
            Margin = new Thickness(0, 0, 0, 5)
        });
        var inner = Render(body, Math.Max(180, width - 26), settings);
        foreach (var b in inner.Blocks.ToList()) { inner.Blocks.Remove(b); sec.Blocks.Add(b); }
        return sec;
    }

    public static void DecorateTerms(FlowDocument doc, TermMatcher matcher, Action<TermEntry> onClick)
    {
        foreach (var b in doc.Blocks.ToList()) DecorateBlock(b, matcher, onClick);
    }

    private static void DecorateBlock(Block block, TermMatcher matcher, Action<TermEntry> onClick)
    {
        if (block is Paragraph p) { if (!p.FontFamily.Source.Contains("Consolas")) DecorateInlines(p.Inlines, matcher, onClick); return; }
        if (block is Section s) { foreach (var b in s.Blocks.ToList()) DecorateBlock(b, matcher, onClick); return; }
        if (block is List l) { foreach (var li in l.ListItems.ToList()) foreach (var b in li.Blocks.ToList()) DecorateBlock(b, matcher, onClick); return; }
        if (block is Table t) foreach (var g in t.RowGroups.ToList()) foreach (var r in g.Rows.ToList()) foreach (var c in r.Cells.ToList()) foreach (var b in c.Blocks.ToList()) DecorateBlock(b, matcher, onClick);
    }

    public static void DecorateInlines(InlineCollection inlines, TermMatcher matcher, Action<TermEntry> onClick)
    {
        var linkBrush = ThemeManager.Brush("Accent.Link");
        var pen = new WpfPen(linkBrush, 0.9) { DashStyle = DashStyles.Dot };
        pen.Freeze();
        var dec = new TextDecorationCollection { new TextDecoration { Location = TextDecorationLocation.Underline, Pen = pen, PenOffset = 2.5, PenOffsetUnit = TextDecorationUnit.Pixel, PenThicknessUnit = TextDecorationUnit.Pixel } };
        dec.Freeze();

        foreach (var inline in inlines.ToList())
        {
            if (inline is Hyperlink) continue;
            if (inline is Run run)
            {
                if (run.FontFamily.Source.Contains("Consolas")) continue;
                var matches = matcher.Find(run.Text);
                if (matches.Count == 0) continue;
                int at = 0;
                var span = new Span();
                foreach (var m in matches)
                {
                    if (m.Start > at) span.Inlines.Add(new Run(run.Text[at..m.Start]));
                    var entry = m.Entry;
                    var link = new Hyperlink(new Run(run.Text.Substring(m.Start, m.Length)))
                    {
                        Foreground = linkBrush,
                        Cursor = System.Windows.Input.Cursors.Hand,
                        Tag = entry,
                        ToolTip = $"已收藏术语 · {entry.Term}\n点击查看常用译法与笔记",
                        TextDecorations = dec
                    };
                    link.Click += (_, e) => { e.Handled = true; onClick(entry); };
                    span.Inlines.Add(link);
                    at = m.Start + m.Length;
                }
                if (at < run.Text.Length) span.Inlines.Add(new Run(run.Text[at..]));
                inlines.InsertBefore(run, span);
                inlines.Remove(run);
            }
            else if (inline is Span nested) DecorateInlines(nested.Inlines, matcher, onClick);
        }
    }

    private static Paragraph Para(double fontSize, double lineHeight) =>
        new() { Margin = new Thickness(0, 0, 0, 10), FontSize = fontSize, LineHeight = lineHeight };

    private static void AddBlocks(BlockCollection target, M.ContainerBlock blocks, double width, double fontSize, double lineHeight, Action<string>? onFormulaClick)
    {
        foreach (var block in blocks)
        {
            if (block is MM.MathBlock math) { AddDisplayMath(target, math.Lines.ToString(), width, fontSize, onFormulaClick); continue; }
            if (block is MT.Table table) { AddTable(target, table, width, fontSize, onFormulaClick); continue; }
            if (block is M.ListBlock list)
            {
                if (!int.TryParse(list.OrderedStart, out int start) || start < 1) start = 1;
                var view = new List { MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, StartIndex = start, Margin = new Thickness(0, 2, 0, 10), Padding = new Thickness(20, 0, 0, 0) };
                foreach (var child in list) { var item = new ListItem(); AddBlocks(item.Blocks, (M.ContainerBlock)child, width - 22, fontSize, lineHeight, onFormulaClick); view.ListItems.Add(item); }
                target.Add(view);
                continue;
            }
            if (block is M.QuoteBlock quote)
            {
                var sec = new Section
                {
                    BorderBrush = ThemeManager.Brush("Accent.Primary"),
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 2, 0, 12),
                    Background = ThemeManager.Brush("Reasoning.Surface")
                };
                AddBlocks(sec.Blocks, quote, width - 28, fontSize, lineHeight, onFormulaClick);
                if (sec.Blocks.LastBlock is { } lastQ)
                    lastQ.Margin = new Thickness(lastQ.Margin.Left, lastQ.Margin.Top, lastQ.Margin.Right, 0);
                target.Add(sec);
                continue;
            }
            if (block is M.CodeBlock code)
            {
                var p = new Paragraph
                {
                    FontFamily = MonoFont,
                    FontSize = Math.Max(11.5, fontSize - 2),
                    LineHeight = Math.Max(18, fontSize * 1.32),
                    Background = ThemeManager.Brush("Surface.Subtle"),
                    BorderBrush = ThemeManager.Brush("Border.Hairline"),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 2, 0, 10)
                };
                p.Inlines.Add(new Run(code.Lines.ToString().TrimEnd()));
                target.Add(p);
                continue;
            }
            if (block is M.LeafBlock leaf && leaf.Inline is not null)
            {
                var p = Para(fontSize, lineHeight);
                if (block is M.HeadingBlock h)
                {
                    p.FontFamily = SansFont;
                    p.FontWeight = FontWeights.SemiBold;
                    p.FontSize = h.Level <= 2 ? fontSize + 3 : fontSize + 1.5;
                    p.LineHeight = p.FontSize + 8;
                    p.Margin = new Thickness(0, 8, 0, 8);
                }
                for (var inline = leaf.Inline.FirstChild; inline is not null; inline = inline.NextSibling)
                {
                    if (inline is MM.MathInline disp && disp.DelimiterCount == 2)
                    {
                        if (p.Inlines.Count > 0) target.Add(p);
                        AddDisplayMath(target, disp.Content.ToString(), width, fontSize, onFormulaClick, disp.Delimiter == '\\' ? @"\[" : "$$", disp.Delimiter == '\\' ? @"\]" : "$$");
                        p = Para(fontSize, lineHeight);
                    }
                    else AddInlines(p.Inlines, leaf.Inline, width, fontSize, onFormulaClick, inline);
                }
                if (p.Inlines.Count > 0) target.Add(p);
                continue;
            }
            if (block is M.ThematicBreakBlock)
            {
                target.Add(new Paragraph { BorderBrush = ThemeManager.Brush("Border.Hairline"), BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 6, 0, 11), FontSize = 1, LineHeight = 1 });
                continue;
            }
            if (block is M.ContainerBlock container) AddBlocks(target, container, width, fontSize, lineHeight, onFormulaClick);
        }
    }

    private static void AddTable(BlockCollection target, MT.Table source, double width, double fontSize, Action<string>? onFormulaClick)
    {
        double tblSize = Math.Max(11.5, fontSize - 1.5);
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 12), FontFamily = SansFont, FontSize = tblSize, LineHeight = tblSize * 1.55 };
        int count = source.ColumnDefinitions.Count;
        for (int i = 0; i < count; i++) table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        int rowIndex = 0;
        var borderBrush = ThemeManager.Brush("Border.Hairline");
        foreach (MT.TableRow row in source)
        {
            var output = new TableRow { Background = rowIndex == 0 ? ThemeManager.Brush("Surface.Subtle") : rowIndex % 2 == 0 ? ThemeManager.Brush("Surface.Subtle") : WpfBrushes.Transparent };
            if (row.IsHeader) output.FontWeight = FontWeights.SemiBold;
            foreach (MT.TableCell cell in row)
            {
                var view = new TableCell { BorderBrush = borderBrush, BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(8, 6, 8, 6), ColumnSpan = cell.ColumnSpan, RowSpan = cell.RowSpan };
                AddBlocks(view.Blocks, cell, Math.Max(60, (width / Math.Max(1, count)) - 16), tblSize, tblSize * 1.5, onFormulaClick);
                foreach (var item in view.Blocks) item.Margin = new Thickness(0);
                int idx = cell.ColumnIndex;
                if (idx >= 0 && idx < count && source.ColumnDefinitions[idx].Alignment is { } align)
                    view.TextAlignment = align == MT.TableColumnAlign.Center ? TextAlignment.Center : align == MT.TableColumnAlign.Right ? TextAlignment.Right : TextAlignment.Left;
                output.Cells.Add(view);
            }
            group.Rows.Add(output);
            rowIndex++;
        }
        target.Add(table);
    }

    private static void AddInlines(InlineCollection target, MI.ContainerInline container, double width, double fontSize, Action<string>? onFormulaClick, MI.Inline? only = null)
    {
        for (var inline = only ?? container.FirstChild; inline is not null; inline = only is null ? inline.NextSibling : null)
        {
            if (inline is MM.MathInline math) { AddInlineMath(target, math.Content.ToString(), width, fontSize, onFormulaClick, math.Delimiter == '\\' ? @"\(" : "$", math.Delimiter == '\\' ? @"\)" : "$"); continue; }
            if (inline is MI.LiteralInline lit) { AddTextWithCitations(target, lit.Content.ToString(), fontSize); continue; }
            if (inline is MI.CodeInline code) { target.Add(new Run(" " + code.Content + " ") { FontFamily = MonoFont, FontSize = Math.Max(11, fontSize - 1.5), Background = ThemeManager.Brush("Surface.Subtle") }); continue; }
            if (inline is MI.EmphasisInline emp)
            {
                var span = new Span();
                if (emp.DelimiterChar == '~') span.TextDecorations = TextDecorations.Strikethrough;
                else if (emp.DelimiterCount >= 2) span.FontWeight = FontWeights.SemiBold;
                else span.FontStyle = FontStyles.Italic;
                AddInlines(span.Inlines, emp, width, fontSize, onFormulaClick);
                target.Add(span);
                continue;
            }
            if (inline is MI.LineBreakInline) { target.Add(new LineBreak()); continue; }
            if (inline is MI.LinkInline link)
            {
                if (!link.IsImage && Uri.TryCreate(link.Url, UriKind.Absolute, out Uri? uri) && uri.Scheme is "https" or "http")
                {
                    var hyper = new Hyperlink { NavigateUri = uri, Foreground = ThemeManager.Brush("Accent.Link"), ToolTip = link.Url };
                    AddInlines(hyper.Inlines, link, width, fontSize, onFormulaClick);
                    hyper.RequestNavigate += (_, e) => { e.Handled = true; try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { } };
                    target.Add(hyper);
                }
                else { if (link.IsImage) target.Add(new Run("图片：")); AddInlines(target, link, width, fontSize, onFormulaClick); }
                continue;
            }
            if (inline is MI.AutolinkInline auto) { target.Add(new Run(auto.Url)); continue; }
            if (inline is MI.DelimiterInline delim)
            {
                string rawDelim = ExtractDelimiterText(delim);
                if (Regex.IsMatch(rawDelim, @"^\[\d{1,2}\]$"))
                {
                    target.Add(MakeCitationRun(rawDelim, fontSize));
                }
                else
                {
                    AddTextWithCitations(target, delim.ToLiteral(), fontSize);
                    AddInlines(target, delim, width, fontSize, onFormulaClick);
                }
                continue;
            }
            if (inline is MI.ContainerInline nested) AddInlines(target, nested, width, fontSize, onFormulaClick);
        }
    }

    private static string ExtractDelimiterText(MI.DelimiterInline delim)
    {
        var sb = new System.Text.StringBuilder(delim.ToLiteral());
        for (var child = delim.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is MI.LiteralInline lit) sb.Append(lit.Content.ToString());
            else return "";
        }
        return sb.ToString();
    }

    private static Run MakeCitationRun(string text, double fontSize) => new(text)
    {
        FontFamily = SansFont,
        FontSize = Math.Max(10.5, fontSize - 2.5),
        FontWeight = FontWeights.SemiBold,
        Foreground = ThemeManager.Brush("Accent.Primary")
    };

    private static void AddTextWithCitations(InlineCollection target, string text, double fontSize)
    {
        if (string.IsNullOrEmpty(text)) return;
        int at = 0;
        foreach (Match m in Regex.Matches(text, @"\[\d{1,2}\]"))
        {
            if (m.Index > at) target.Add(new Run(text[at..m.Index]));
            target.Add(MakeCitationRun(m.Value, fontSize));
            at = m.Index + m.Length;
        }
        if (at < text.Length) target.Add(new Run(text[at..]));
    }

    private static DrawingImage RenderFormula(string latex, bool display, double fontSize)
    {
        if (string.IsNullOrWhiteSpace(latex) || latex.Length > 2500) throw new InvalidOperationException("Formula too long");
        double mathScale = Math.Clamp(fontSize * 1.18, 15, 26);
        string key = $"{ThemeManager.EffectiveTheme}|{(display ? 'D' : 'I')}|{(int)mathScale}|{latex}";
        if (MathCache.TryGetValue(key, out var cached)) { RecentMath.Remove(key); RecentMath.AddFirst(key); return cached; }

        var fg = ThemeManager.Brush("Text.Primary");
        DrawingImage image;
        try
        {
            var formula = WpfTeXFormulaParser.Instance.Parse(latex);
            var env = WpfTeXEnvironment.Create(display ? TexStyle.Display : TexStyle.Text, mathScale, "Cambria", fg, WpfBrushes.Transparent);
            var geo = formula.RenderToGeometry(env, mathScale);
            var b = geo.Bounds;
            if (b.IsEmpty || b.Width > 20000 || b.Height > 5000) throw new InvalidOperationException("Formula dimensions invalid");
            var d = new DrawingGroup();
            d.Children.Add(new GeometryDrawing(fg, null, geo));
            d.Transform = new TranslateTransform(-b.X, -b.Y);
            image = new DrawingImage(d);
            image.Freeze();
        }
        catch
        {
            image = RenderExtendedMath(latex, display, (float)mathScale, fg);
        }

        MathCache[key] = image;
        RecentMath.AddFirst(key);
        while (RecentMath.Count > 80) { string oldest = RecentMath.Last!.Value; RecentMath.RemoveLast(); MathCache.Remove(oldest); }
        return image;
    }

    private static DrawingImage RenderExtendedMath(string latex, bool display, float scale, WpfBrush fg)
    {
        latex = Regex.Replace(latex, @"\\boldsymbol\b", @"\mathbfit");
        var color = (fg as SolidColorBrush)?.Color ?? Colors.Black;
        var painter = new MathPainter { LaTeX = latex, FontSize = scale, TextColor = new SKColor(color.R, color.G, color.B), DisplayErrorInline = false, LineStyle = display ? CSharpMath.Atom.LineStyle.Display : CSharpMath.Atom.LineStyle.Text };
        if (painter.ErrorMessage is not null) throw new InvalidOperationException(painter.ErrorMessage);
        var size = painter.Measure();
        if (size.Width <= 0 || size.Height <= 0 || size.Width > 20000 || size.Height > 5000) throw new InvalidOperationException("Invalid formula size");
        using var stream = new SKDynamicMemoryWStream();
        using (var canvas = SKSvgCanvas.Create(new SKRect(0, 0, size.Width + 4, size.Height + 4), stream)) painter.Draw(canvas, 2, 2 - size.Y);
        using var data = stream.DetachAsData();
        var doc = new XmlDocument { XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(System.Text.Encoding.UTF8.GetString(data.ToArray())), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        doc.Load(reader);
        var drawing = ReadSvg(doc.DocumentElement!, fg);
        if (drawing.Bounds.IsEmpty) throw new InvalidOperationException("Empty vector formula");
        var img = new DrawingImage(drawing);
        img.Freeze();
        return img;
    }

    private static double Num(string v, double fb) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? n : fb;
    private static string Attr(XmlElement el, string name)
    {
        if (el.HasAttribute(name)) return el.GetAttribute(name);
        var m = Regex.Match(el.GetAttribute("style"), $@"(?:^|;)\s*{Regex.Escape(name)}\s*:\s*([^;]+)");
        return m.Success ? m.Groups[1].Value.Trim() : "";
    }
    private static WpfBrush? Paint(string v, WpfBrush? inherited)
    {
        if (v == "none") return null;
        if (v is "" or "currentColor") return inherited;
        if (!Regex.IsMatch(v, @"^#[0-9a-fA-F]{3,8}$")) return inherited;
        var b = (WpfBrush)new BrushConverter().ConvertFromString(v)!;
        if (b.CanFreeze) b.Freeze();
        return b;
    }
    private static DrawingGroup ReadSvg(XmlElement el, WpfBrush? inherited)
    {
        var group = new DrawingGroup();
        var fill = Paint(Attr(el, "fill"), inherited);
        string tf = Attr(el, "transform");
        if (tf != "") group.Transform = ParseTransform(tf);
        System.Windows.Media.Geometry? geo = el.LocalName switch
        {
            "path" => System.Windows.Media.Geometry.Parse("F1 " + el.GetAttribute("d")),
            "rect" => new RectangleGeometry(new WpfRect(Num(Attr(el, "x"), 0), Num(Attr(el, "y"), 0), Num(Attr(el, "width"), 0), Num(Attr(el, "height"), 0))),
            "line" => new LineGeometry(new WpfPoint(Num(Attr(el, "x1"), 0), Num(Attr(el, "y1"), 0)), new WpfPoint(Num(Attr(el, "x2"), 0), Num(Attr(el, "y2"), 0))),
            _ => null
        };
        if (geo is not null)
        {
            string stroke = Attr(el, "stroke");
            WpfPen? pen = stroke is "" or "none" ? null : new WpfPen(Paint(stroke, inherited), Num(Attr(el, "stroke-width"), 1));
            group.Children.Add(new GeometryDrawing(fill, pen, geo));
        }
        foreach (XmlNode child in el.ChildNodes)
            if (child is XmlElement next && next.LocalName != "defs") group.Children.Add(ReadSvg(next, fill));
        return group;
    }
    private static Transform ParseTransform(string source)
    {
        var group = new TransformGroup();
        foreach (Match item in Regex.Matches(source, @"(matrix|translate|scale|rotate)\s*\(([^)]+)\)"))
        {
            var v = Array.ConvertAll(Regex.Split(item.Groups[2].Value.Trim(), @"[\s,]+"), p => Num(p, 0));
            Transform t = item.Groups[1].Value switch
            {
                "matrix" when v.Length == 6 => new MatrixTransform(v[0], v[1], v[2], v[3], v[4], v[5]),
                "translate" => new TranslateTransform(v[0], v.Length > 1 ? v[1] : 0),
                "scale" => new ScaleTransform(v[0], v.Length > 1 ? v[1] : v[0]),
                _ => new RotateTransform(v[0], v.Length > 2 ? v[1] : 0, v.Length > 2 ? v[2] : 0)
            };
            group.Children.Insert(0, t);
        }
        return group;
    }

    private static WpfImage MakeMathImage(string latex, bool display, double width, double fontSize, Action<string>? onFormulaClick)
    {
        var src = RenderFormula(latex, display, fontSize);
        string trimmed = latex.Trim();
        var img = new WpfImage
        {
            Source = src,
            Tag = "latex",
            Stretch = Stretch.Uniform,
            Width = src.Width,
            Height = src.Height,
            ToolTip = onFormulaClick is not null ? $"单击复制 LaTeX 源码\n{trimmed}" : trimmed,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 2, 0)
        };
        if (onFormulaClick is not null)
        {
            img.Cursor = System.Windows.Input.Cursors.Hand;
            string payload = display ? $"$$\n{trimmed}\n$$" : $"${trimmed}$";
            img.MouseLeftButtonUp += (_, e) => { e.Handled = true; onFormulaClick(payload); };
        }
        if (!display && src.Width > width) { img.Width = width; img.Height = src.Height * width / src.Width; }
        System.Windows.Automation.AutomationProperties.SetName(img, latex);
        return img;
    }

    private static void AddInlineMath(InlineCollection target, string latex, double width, double fontSize, Action<string>? onFormulaClick, string open, string close)
    {
        try { target.Add(new InlineUIContainer(MakeMathImage(latex, false, width, fontSize, onFormulaClick)) { BaselineAlignment = BaselineAlignment.Center }); }
        catch { target.Add(new Run(open + latex + close) { FontFamily = MonoFont, ToolTip = "公式保留原文" }); }
    }

    private static void AddDisplayMath(BlockCollection target, string latex, double width, double fontSize, Action<string>? onFormulaClick, string open = "$$", string close = "$$")
    {
        try
        {
            string trimmed = latex.Trim();
            var scroll = new ScrollViewer { Content = MakeMathImage(latex, true, width - 24, fontSize, onFormulaClick), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalContentAlignment = HorizontalAlignment.Center };
            var card = new Border
            {
                Background = ThemeManager.Brush("Surface.Subtle"),
                BorderBrush = ThemeManager.Brush("Border.Hairline"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 4, 0, 12),
                Child = scroll,
                MaxWidth = width,
                ToolTip = onFormulaClick is not null ? $"单击复制 LaTeX 公式\n{trimmed}" : trimmed
            };
            if (onFormulaClick is not null)
            {
                card.Cursor = System.Windows.Input.Cursors.Hand;
                string payload = $"$$\n{trimmed}\n$$";
                card.MouseLeftButtonUp += (_, e) => { e.Handled = true; onFormulaClick(payload); };
            }
            target.Add(new BlockUIContainer(card));
        }
        catch
        {
            var p = new Paragraph { FontFamily = MonoFont, FontSize = Math.Max(11.5, fontSize - 2), Margin = new Thickness(0, 4, 0, 10) };
            p.Inlines.Add(new Run($"{open}\n{latex}\n{close}"));
            target.Add(p);
        }
    }
}
