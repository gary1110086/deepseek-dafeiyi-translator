using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 internal static class ReadingImageImport {
  internal const int MaxFileBytes=16*1024*1024; internal const long MaxPixels=32000000;
  internal static ImageRequest FileImage(string path) {
   try {
    string ext=Path.GetExtension(path).ToLowerInvariant();
    if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg"&&ext!=".bmp") throw new ArgumentException();
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
     if(stream.Length==0||stream.Length>MaxFileBytes) throw new ArgumentException();
     var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand);
     if(!(decoder is PngBitmapDecoder)&&!(decoder is JpegBitmapDecoder)&&!(decoder is BmpBitmapDecoder)) throw new ArgumentException();
     return BitmapImage(decoder.Frames[0]);
    }
   } catch { throw new ArgumentException("无法加入图片。请使用有效的 PNG、JPEG 或 BMP，文件不超过 16 MiB、像素不超过 3200 万。"); }
  }
  internal static ImageRequest BitmapImage(BitmapSource source) {
   if(source==null||source.PixelWidth<1||source.PixelHeight<1||(long)source.PixelWidth*source.PixelHeight>MaxPixels) throw new ArgumentException("剪贴板没有可用图片，或图片超过 3200 万像素。");
   double scale=Math.Min(1,ReadingStore.MaxImageSide/(double)Math.Max(source.PixelWidth,source.PixelHeight));
   BitmapSource bitmap=scale<1?new TransformedBitmap(source,new ScaleTransform(scale,scale)):source;
   var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
   using(var stream=new MemoryStream()) {
    encoder.Save(stream); if(stream.Length>ReadingStore.MaxImageBytes) throw new ArgumentException("处理后的图片超过 6 MiB，请裁小后再加入。");
    return new ImageRequest(stream.ToArray(),bitmap.PixelWidth,bitmap.PixelHeight,"explain","");
   }
  }
  internal static BitmapSource Preview(ImageRequest image) {
   using(var stream=new MemoryStream(image.Png)) {
    var bitmap=new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption=BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth=Math.Min(420,image.Width); bitmap.StreamSource=stream; bitmap.EndInit(); bitmap.Freeze(); return bitmap;
   }
  }
 }
}
