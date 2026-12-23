using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Xml;
using CSharpMath.SkiaSharp;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using M = Markdig.Syntax;
using MI = Markdig.Syntax.Inlines;
using MT = Markdig.Extensions.Tables;
using MM = Markdig.Extensions.Mathematics;
using SkiaSharp;
using WpfMath;
using WpfMath.Parsers;
using WpfMath.Rendering;
using XamlMath;

namespace LightTranslate {
    internal sealed class DelimitedMathParser : InlineParser {
        internal DelimitedMathParser() { OpeningCharacters = new[] { '\\' }; }
        public override bool Match(InlineProcessor processor, ref StringSlice slice) {
            char next = slice.PeekChar(1); if (next != '(' && next != '[') return false;
            int start = slice.Start; string close = next == '[' ? @"\]" : @"\)";
            int end = slice.Text.IndexOf(close, start + 2, StringComparison.Ordinal);
            int line, column; int source = processor.GetSourcePosition(start, out line, out column);
            if (end < 0 || end + 1 > slice.End) {
                processor.Inline = new LiteralInline { Content = new StringSlice(slice.Text, start, slice.End), Span = new M.SourceSpan(source, source + slice.End - start), Line = line, Column = column };
                slice.Start = slice.End + 1; return true;
            }
            processor.Inline = new MM.MathInline { Delimiter = '\\', DelimiterCount = next == '[' ? 2 : 1, Content = new StringSlice(slice.Text, start + 2, end - 1), Span = new M.SourceSpan(source, processor.GetSourcePosition(end + 1)), Line = line, Column = column };
            slice.Start = end + 2; return true;
        }
    }

    internal static class ExtendedMath {
        internal static DrawingImage Render(string latex, bool display) {
            latex = Regex.Replace(latex, @"\\boldsymbol\b", @"\mathbfit");
            var color = ((SolidColorBrush)Ui.Brush("#DEE8F4")).Color;
            var painter = new MathPainter { LaTeX = latex, FontSize = 18, TextColor = new SKColor(color.R, color.G, color.B), DisplayErrorInline = false, LineStyle = display ? CSharpMath.Atom.LineStyle.Display : CSharpMath.Atom.LineStyle.Text };
            if (painter.ErrorMessage != null) throw new InvalidOperationException(painter.ErrorMessage);
            var size = painter.Measure();
            if (size.Width <= 0 || size.Height <= 0 || size.Width > 20000 || size.Height > 5000) throw new InvalidOperationException("Invalid formula size");
            using (var stream = new SKDynamicMemoryWStream()) {
                using (var canvas = SKSvgCanvas.Create(new SKRect(0, 0, size.Width + 4, size.Height + 4), stream)) painter.Draw(canvas, 2, 2 - size.Y);
                using (var data = stream.DetachAsData()) {
                    var doc = new XmlDocument { XmlResolver = null };
                    using (var reader = XmlReader.Create(new StringReader(System.Text.Encoding.UTF8.GetString(data.ToArray())), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) doc.Load(reader);
                    var drawing = Read(doc.DocumentElement, Ui.Brush("#DEE8F4"));
                    if (drawing.Bounds.IsEmpty) throw new InvalidOperationException("Empty vector formula");
                    var image = new DrawingImage(drawing); image.Freeze(); return image;
                }
            }
        }
        static double Num(string v, double fallback) { double n; return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out n) ? n : fallback; }
        static string Attr(XmlElement el, string name) {
            if (el.HasAttribute(name)) return el.GetAttribute(name);
            var m = Regex.Match(el.GetAttribute("style"), @"(?:^|;)\s*" + Regex.Escape(name) + @"\s*:\s*([^;]+)");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }
        static Brush Paint(string v, Brush inherited) {
            if (v == "none") return null; if (v == "" || v == "currentColor") return inherited;
            if (!Regex.IsMatch(v, @"^#[0-9a-fA-F]{3,8}$")) throw new InvalidOperationException("Unsupported vector paint");
            return Ui.Brush(v);
        }
        static DrawingGroup Read(XmlElement el, Brush inherited) {
            var group = new DrawingGroup(); Brush fill = Paint(Attr(el, "fill"), inherited);
            var tf = Attr(el, "transform"); if (tf != "") group.Transform = ParseTransform(tf);
            System.Windows.Media.Geometry geo = null;
            if (el.LocalName == "path") geo = System.Windows.Media.Geometry.Parse("F1 " + el.GetAttribute("d"));
            else if (el.LocalName == "rect") geo = new RectangleGeometry(new Rect(Num(Attr(el, "x"), 0), Num(Attr(el, "y"), 0), Num(Attr(el, "width"), 0), Num(Attr(el, "height"), 0)));
            else if (el.LocalName == "line") geo = new LineGeometry(new Point(Num(Attr(el, "x1"), 0), Num(Attr(el, "y1"), 0)), new Point(Num(Attr(el, "x2"), 0), Num(Attr(el, "y2"), 0)));
            if (geo != null) {
                string stroke = Attr(el, "stroke"); Pen pen = stroke == "" || stroke == "none" ? null : new Pen(Paint(stroke, inherited), Num(Attr(el, "stroke-width"), 1));
                group.Children.Add(new GeometryDrawing(fill, pen, geo));
            }
            foreach (XmlNode child in el.ChildNodes) { var next = child as XmlElement; if (next != null && next.LocalName != "defs") group.Children.Add(Read(next, fill)); }
            return group;
        }
        static Transform ParseTransform(string source) {
            var group = new TransformGroup();
            foreach (Match item in Regex.Matches(source, @"(matrix|translate|scale|rotate)\s*\(([^)]+)\)")) {
                var v = Array.ConvertAll(Regex.Split(item.Groups[2].Value.Trim(), @"[\s,]+"), p => Num(p, 0)); Transform t;
                switch (item.Groups[1].Value) {
                    case "matrix": if (v.Length != 6) throw new InvalidOperationException("Invalid vector matrix"); t = new MatrixTransform(v[0], v[1], v[2], v[3], v[4], v[5]); break;
                    case "translate": t = new TranslateTransform(v[0], v.Length > 1 ? v[1] : 0); break;
                    case "scale": t = new ScaleTransform(v[0], v.Length > 1 ? v[1] : v[0]); break;
                    default: t = new RotateTransform(v[0], v.Length > 2 ? v[1] : 0, v.Length > 2 ? v[2] : 0); break;
                }
                group.Children.Insert(0, t);
            }
            return group;
        }
    }

    internal static class MarkdownView {
        static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        static readonly FontFamily MonoFont = new FontFamily("Consolas");
        static readonly MarkdownPipeline pipeline = BuildPipeline();
        static MarkdownPipeline BuildPipeline() {
            var b = new MarkdownPipelineBuilder().DisableHtml().UsePipeTables().UseEmphasisExtras().UseMathematics().UseAutoLinks();
            b.InlineParsers.Insert(0, new DelimitedMathParser()); return b.Build();
        }
        static readonly Dictionary<string, DrawingImage> mathCache = new Dictionary<string, DrawingImage>();
        static readonly LinkedList<string> recentMath = new LinkedList<string>();
        internal static int MathCacheCount { get { return mathCache.Count; } }

        internal static FlowDocument Render(string raw, double width) {
            var doc = new FlowDocument { PagePadding = new Thickness(0), FontSize = 14, FontFamily = UiFont, Foreground = Ui.Brush("#DEE8F4"), LineHeight = 23 };
            try { AddBlocks(doc.Blocks, Markdown.Parse(raw ?? "", pipeline), Math.Max(200, width)); }
            catch { doc.Blocks.Clear(); doc.Blocks.Add(new Paragraph(new Run(raw ?? ""))); }
            return doc;
        }
        static Paragraph Para() { return new Paragraph { Margin = new Thickness(0, 0, 0, 9) }; }
        static void AddBlocks(BlockCollection target, M.ContainerBlock blocks, double width) {
            foreach (var block in blocks) {
                var math = block as MM.MathBlock; if (math != null) { AddDisplayMath(target, math.Lines.ToString(), width); continue; }
                var table = block as MT.Table; if (table != null) { AddTable(target, table, width); continue; }
                var list = block as M.ListBlock;
                if (list != null) {
                    int start; if (!int.TryParse(list.OrderedStart, out start) || start < 1) start = 1;
                    var view = new System.Windows.Documents.List { MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, StartIndex = start, Margin = new Thickness(0, 2, 0, 10), Padding = new Thickness(20, 0, 0, 0) };
                    foreach (var child in list) { var item = new ListItem(); AddBlocks(item.Blocks, (M.ContainerBlock)child, width - 22); view.ListItems.Add(item); }
                    target.Add(view); continue;
                }
                var quote = block as M.QuoteBlock;
                if (quote != null) { var sec = new Section { BorderBrush = Ui.Brush("#8CD3DF"), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(10, 6, 8, 0), Margin = new Thickness(0, 2, 0, 12), Background = Ui.Brush("#101E32") }; AddBlocks(sec.Blocks, quote, width - 24); target.Add(sec); continue; }
                var code = block as M.CodeBlock;
                if (code != null) { var p = Para(); p.FontFamily = MonoFont; p.FontSize = 12; p.LineHeight = 19; p.Background = Ui.Brush("#101E32"); p.Padding = new Thickness(9, 8, 9, 8); p.Inlines.Add(new Run(code.Lines.ToString())); target.Add(p); continue; }
                var leaf = block as M.LeafBlock;
                if (leaf != null && leaf.Inline != null) {
                    var p = Para(); var h = block as M.HeadingBlock;
                    if (h != null) { p.FontWeight = FontWeights.SemiBold; p.FontSize = h.Level <= 2 ? 18 : 16; p.LineHeight = p.FontSize + 9; p.Margin = new Thickness(0, 9, 0, 10); }
                    for (var inline = leaf.Inline.FirstChild; inline != null; inline = inline.NextSibling) {
                        var disp = inline as MM.MathInline;
                        if (disp != null && disp.DelimiterCount == 2) {
                            if (p.Inlines.Count > 0) target.Add(p);
                            AddDisplayMath(target, disp.Content.ToString(), width, disp.Delimiter == '\\' ? @"\[" : "$$", disp.Delimiter == '\\' ? @"\]" : "$$");
                            p = Para();
                        } else AddInlines(p.Inlines, leaf.Inline, width, inline);
                    }
                    if (p.Inlines.Count > 0) target.Add(p); continue;
                }
                if (block is M.ThematicBreakBlock) { target.Add(new Paragraph { BorderBrush = Ui.Brush("#344A63"), BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 6, 0, 12), FontSize = 1, LineHeight = 1 }); continue; }
                var container = block as M.ContainerBlock; if (container != null) AddBlocks(target, container, width);
            }
        }
        static void AddTable(BlockCollection target, MT.Table source, double width) {
            var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 14), FontSize = 12, LineHeight = 20 };
            int count = source.ColumnDefinitions.Count;
            for (int i = 0; i < count; i++) table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
            var group = new TableRowGroup(); table.RowGroups.Add(group); int rowIndex = 0;
            foreach (MT.TableRow row in source) {
                var output = new TableRow { Background = Ui.Brush(rowIndex == 0 ? "#21344F" : rowIndex % 2 == 0 ? "#101E32" : "#17263E") };
                if (row.IsHeader) output.FontWeight = FontWeights.SemiBold;
                foreach (MT.TableCell cell in row) {
                    var view = new TableCell { BorderBrush = Ui.Brush("#344A63"), BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(7, 6, 7, 6), ColumnSpan = cell.ColumnSpan, RowSpan = cell.RowSpan };
                    AddBlocks(view.Blocks, cell, Math.Max(60, (width / count) - 16));
                    foreach (var item in view.Blocks) item.Margin = new Thickness(0);
                    int idx = cell.ColumnIndex;
                    if (idx >= 0 && idx < count && source.ColumnDefinitions[idx].Alignment.HasValue) {
                        var a = source.ColumnDefinitions[idx].Alignment.Value;
                        view.TextAlignment = a == MT.TableColumnAlign.Center ? TextAlignment.Center : a == MT.TableColumnAlign.Right ? TextAlignment.Right : TextAlignment.Left;
                    }
                    output.Cells.Add(view);
                }
                group.Rows.Add(output); rowIndex++;
            }
            target.Add(table);
        }
        static void AddInlines(InlineCollection target, MI.ContainerInline container, double width, MI.Inline only = null) {
            for (var inline = only ?? container.FirstChild; inline != null; inline = only == null ? inline.NextSibling : null) {
                var math = inline as MM.MathInline; if (math != null) { AddInlineMath(target, math.Content.ToString(), width, math.Delimiter == '\\' ? @"\(" : "$", math.Delimiter == '\\' ? @"\)" : "$"); continue; }
                var lit = inline as MI.LiteralInline; if (lit != null) { target.Add(new Run(lit.Content.ToString())); continue; }
                var code = inline as MI.CodeInline; if (code != null) { target.Add(new Run(code.Content) { FontFamily = MonoFont, FontSize = 12, Background = Ui.Brush("#101E32") }); continue; }
                var emp = inline as MI.EmphasisInline;
                if (emp != null) {
                    var span = new Span(); if (emp.DelimiterChar == '~') span.TextDecorations = TextDecorations.Strikethrough; else if (emp.DelimiterCount >= 2) span.FontWeight = FontWeights.SemiBold; else span.FontStyle = FontStyles.Italic;
                    AddInlines(span.Inlines, emp, width); target.Add(span); continue;
                }
                if (inline is MI.LineBreakInline) { target.Add(new LineBreak()); continue; }
                var link = inline as MI.LinkInline;
                if (link != null) {
                    Uri uri;
                    if (!link.IsImage && Uri.TryCreate(link.Url, UriKind.Absolute, out uri) && (uri.Scheme == "https" || uri.Scheme == "http")) {
                        var hyper = new Hyperlink { NavigateUri = new Uri(link.Url), Foreground = Ui.Brush("#8CD3DF"), ToolTip = link.Url };
                        AddInlines(hyper.Inlines, link, width);
                        hyper.RequestNavigate += delegate (object s, System.Windows.Navigation.RequestNavigateEventArgs e) { e.Handled = true; try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { } };
                        target.Add(hyper);
                    } else { if (link.IsImage) target.Add(new Run("图片：")); AddInlines(target, link, width); }
                    continue;
                }
                var auto = inline as MI.AutolinkInline; if (auto != null) { target.Add(new Run(auto.Url)); continue; }
                var nested = inline as MI.ContainerInline; if (nested != null) AddInlines(target, nested, width);
            }
        }
        static DrawingImage Formula(string latex, bool display) {
            if (string.IsNullOrWhiteSpace(latex) || latex.Length > 2500) throw new InvalidOperationException("Formula too long");
            string key = (display ? "D" : "I") + latex; DrawingImage image;
            if (mathCache.TryGetValue(key, out image)) { recentMath.Remove(key); recentMath.AddFirst(key); return image; }
            try {
                var formula = WpfTeXFormulaParser.Instance.Parse(latex);
                var fg = Ui.Brush("#DEE8F4");
                var env = WpfTeXEnvironment.Create(display ? TexStyle.Display : TexStyle.Text, 18, "Cambria", fg, Brushes.Transparent);
                var geo = formula.RenderToGeometry(env, 18); var b = geo.Bounds;
                if (b.IsEmpty || b.Width > 20000 || b.Height > 5000) throw new InvalidOperationException("Formula dimensions invalid");
                var d = new DrawingGroup(); d.Children.Add(new GeometryDrawing(fg, null, geo)); d.Transform = new TranslateTransform(-b.X, -b.Y);
                image = new DrawingImage(d); image.Freeze();
            } catch { image = ExtendedMath.Render(latex, display); }
            mathCache[key] = image; recentMath.AddFirst(key);
            while (recentMath.Count > 64) { string oldest = recentMath.Last.Value; recentMath.RemoveLast(); mathCache.Remove(oldest); }
            return image;
        }
        static Image MathImage(string latex, bool display, double width) {
            var src = Formula(latex, display);
            var img = new Image { Source = src, Tag = "latex", Stretch = Stretch.Uniform, Width = src.Width, Height = src.Height, ToolTip = latex, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2) };
            if (!display && src.Width > width) { img.Width = width; img.Height = src.Height * width / src.Width; }
            System.Windows.Automation.AutomationProperties.SetName(img, latex); return img;
        }
        static void AddInlineMath(InlineCollection target, string latex, double width, string open, string close) {
            try { target.Add(new InlineUIContainer(MathImage(latex, false, width)) { BaselineAlignment = BaselineAlignment.Center }); }
            catch { target.Add(new Run(open + latex + close) { FontFamily = MonoFont, ToolTip = "公式尚未完整或包含暂不支持的语法，保留原文" }); }
        }
        static void AddDisplayMath(BlockCollection target, string latex, double width, string open = "$$", string close = "$$") {
            try {
                var scroll = new ScrollViewer { Content = MathImage(latex, true, width), MaxWidth = width, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 12) };
                target.Add(new BlockUIContainer(scroll));
            } catch { var p = Para(); p.FontFamily = MonoFont; p.FontSize = 12; p.Inlines.Add(new Run(open + "\n" + latex + "\n" + close) { ToolTip = "公式尚未完整或包含暂不支持的语法，保留原文" }); target.Add(p); }
        }
    }
}
