using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DaFeiYi.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;
using WpfRect = System.Windows.Rect;

namespace DaFeiYi.Platform;

public sealed class ScreenFrame
{
    public required byte[] Png { get; init; }
    public required WpfRect Bounds { get; init; }
    public required BitmapImage Image { get; init; }

    public static ScreenFrame CaptureAtCursor()
    {
        var cur = Win32Native.Cursor();
        var bounds = Forms.Screen.FromPoint(new System.Drawing.Point((int)cur.X, (int)cur.Y)).Bounds;
        using var bmp = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        using var mem = new MemoryStream();
        g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, System.Drawing.CopyPixelOperation.SourceCopy);
        bmp.Save(mem, System.Drawing.Imaging.ImageFormat.Png);
        return FromPng(mem.ToArray(), new WpfRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height));
    }

    public static ScreenFrame FromPng(byte[] png, WpfRect bounds)
    {
        var image = new BitmapImage();
        using (var mem = new MemoryStream(png))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = mem;
            image.EndInit();
            image.Freeze();
        }
        return new ScreenFrame { Png = png, Bounds = bounds, Image = image };
    }
}

public static class ImageCodec
{
    private const int MaxFileBytes = 16 * 1024 * 1024;
    private const long MaxPixels = 32_000_000;

    public static bool IsImageFile(string? path)
    {
        string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".bmp";
    }

    public static ImagePayload Crop(ScreenFrame frame, WpfRect bounds, string action, string question)
    {
        var area = WpfRect.Intersect(new WpfRect(0, 0, frame.Image.PixelWidth, frame.Image.PixelHeight), bounds);
        int x = (int)Math.Floor(area.X), y = (int)Math.Floor(area.Y);
        int w = (int)Math.Ceiling(area.Right) - x, h = (int)Math.Ceiling(area.Bottom) - y;
        if (area.IsEmpty || w < 8 || h < 8) throw new ArgumentException("请框选至少 8×8 像素的区域。");
        BitmapSource bmp = new CroppedBitmap(frame.Image, new Int32Rect(x, y, Math.Min(w, frame.Image.PixelWidth - x), Math.Min(h, frame.Image.PixelHeight - y)));
        return Encode(bmp, action, question);
    }

    public static ImagePayload FromFile(string path)
    {
        try
        {
            if (!IsImageFile(path)) throw new ArgumentException();
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (s.Length is 0 or > MaxFileBytes) throw new ArgumentException();
            var d = System.Windows.Media.Imaging.BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
            if (d is not (PngBitmapDecoder or JpegBitmapDecoder or BmpBitmapDecoder)) throw new ArgumentException();
            return Encode(d.Frames[0], "explain", "");
        }
        catch { throw new ArgumentException("请使用有效的 PNG、JPEG 或 BMP 图片（≤ 16 MiB、≤ 3200 万像素）。"); }
    }

    public static ImagePayload Encode(BitmapSource? source, string action = "explain", string question = "")
    {
        if (source is null || source.PixelWidth < 1 || source.PixelHeight < 1 || (long)source.PixelWidth * source.PixelHeight > MaxPixels)
            throw new ArgumentException("图片无效或超过 3200 万像素。");
        double scale = Math.Min(1, ReadingLimits.MaxImageSide / (double)Math.Max(source.PixelWidth, source.PixelHeight));
        BitmapSource bmp = scale < 1 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source;
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var mem = new MemoryStream();
        enc.Save(mem);
        if (mem.Length > ReadingLimits.MaxImageBytes) throw new ArgumentException("处理后的图片超过 6 MiB，请裁小后再加入。");
        return new ImagePayload(mem.ToArray(), bmp.PixelWidth, bmp.PixelHeight, action, question);
    }

    public static BitmapImage ToBitmap(byte[] png, int decodeWidth = 0)
    {
        using var mem = new MemoryStream(png);
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        if (decodeWidth > 0) b.DecodePixelWidth = decodeWidth;
        b.StreamSource = mem;
        b.EndInit();
        b.Freeze();
        return b;
    }
}

public static class WindowsOcrService
{
    public static string LanguageSummary()
    {
        try { return string.Join(" / ", OcrEngine.AvailableRecognizerLanguages.Select(x => x.LanguageTag)); }
        catch { return "无法读取系统识字语言"; }
    }

    public static async Task<OcrDocument> RecognizeAsync(byte[] png, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var langs = OcrEngine.AvailableRecognizerLanguages;
        var lang = langs.FirstOrDefault(x => x.LanguageTag.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase))
                ?? langs.FirstOrDefault(x => x.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                ?? langs.FirstOrDefault();
        if (lang is null)
            throw new InvalidOperationException("系统未安装可用的 OCR 语言包，请在 Windows 设置 → 时间和语言中添加中/英文语言包。");

        var engine = OcrEngine.TryCreateFromLanguage(lang)
            ?? throw new InvalidOperationException("无法启动 Windows OCR 引擎。");

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(png);
            await writer.StoreAsync().AsTask(ct).ConfigureAwait(false);
            writer.DetachStream();
        }
        stream.Seek(0);

        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream).AsTask(ct).ConfigureAwait(false);
        double ratio = Math.Max(1, Math.Max(decoder.PixelWidth, decoder.PixelHeight) / (double)OcrEngine.MaxImageDimension);
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, decoder.PixelWidth / ratio),
            ScaledHeight = (uint)Math.Max(1, decoder.PixelHeight / ratio)
        };
        using var bmp = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(ct).ConfigureAwait(false);

        var result = await engine.RecognizeAsync(bmp).AsTask(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        var doc = new OcrDocument();
        int line = 0;
        foreach (var row in result.Lines)
        {
            foreach (var word in row.Words)
            {
                var r = word.BoundingRect;
                doc.Words.Add(new RecognizedWord
                {
                    Text = word.Text,
                    Line = line,
                    Bounds = new RectBox(r.X * ratio, r.Y * ratio, r.Width * ratio, r.Height * ratio)
                });
            }
            line++;
        }
        return doc;
    }
}
