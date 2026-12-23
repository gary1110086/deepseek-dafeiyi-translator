using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 // Bounded, explicit input only. Drag-over checks formats without decoding files.
 internal static class ReadingImageData {
  internal static bool IsImageFile(string path) { if(string.IsNullOrEmpty(path)) return false; var ext=Path.GetExtension(path).ToLowerInvariant(); return ext==".png"||ext==".jpg"||ext==".jpeg"||ext==".bmp"; }
  internal static bool HasImages(IDataObject data) { return data!=null&&(data.GetDataPresent(DataFormats.FileDrop)||data.GetDataPresent(DataFormats.Bitmap)); }
  internal static bool Accepts(IDataObject data) {
   try { if(data==null) return false; if(data.GetDataPresent(DataFormats.FileDrop)) { var files=data.GetData(DataFormats.FileDrop) as string[]; return files!=null&&files.Length>0&&files.Length<=ReadingStore.MaxImages&&files.All(IsImageFile); } return data.GetDataPresent(DataFormats.Bitmap); } catch { return false; }
  }
  internal static List<ImageRequest> Decode(IDataObject data) {
   if(!Accepts(data)) throw new ArgumentException("请使用 PNG、JPEG 或 BMP 图片，一次最多 4 张。");
   if(data.GetDataPresent(DataFormats.FileDrop)) return ((string[])data.GetData(DataFormats.FileDrop)).Select(ReadingImageImport.FileImage).ToList();
   var value=data.GetData(DataFormats.Bitmap); var bitmap=value as BitmapSource;
   if(bitmap!=null) return new List<ImageRequest> { ReadingImageImport.BitmapImage(bitmap) };
   var drawing=value as System.Drawing.Bitmap;
   if(drawing!=null) {
    if((long)drawing.Width*drawing.Height>ReadingImageImport.MaxPixels) throw new ArgumentException("剪贴板没有可用图片，或图片超过 3200 万像素。");
    using(var stream=new MemoryStream()) { drawing.Save(stream,System.Drawing.Imaging.ImageFormat.Png); stream.Position=0; var image=new BitmapImage(); image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad; image.StreamSource=stream; image.EndInit(); image.Freeze(); return new List<ImageRequest> { ReadingImageImport.BitmapImage(image) }; }
   }
   throw new ArgumentException("剪贴板没有可用图片，或图片无法加入。请复制图片后重试。");
  }
  internal static void AttachDrop(UIElement element,Action<IDataObject> receive) {
   element.AllowDrop=true;
   element.PreviewDragOver+=delegate(object sender,DragEventArgs e) { e.Effects=(e.AllowedEffects&DragDropEffects.Copy)!=0&&Accepts(e.Data)?DragDropEffects.Copy:DragDropEffects.None; e.Handled=true; };
   element.PreviewDrop+=delegate(object sender,DragEventArgs e) { e.Handled=true; e.Effects=DragDropEffects.None; if((e.AllowedEffects&DragDropEffects.Copy)!=0&&Accepts(e.Data)) { receive(e.Data); e.Effects=DragDropEffects.Copy; } };
  }
 }
 internal sealed class ReadingImagePreviewView:Window {
  internal event Action EscapeCancelled;
  readonly List<ImageRequest> images; readonly StackPanel rows=new StackPanel(); readonly TextBlock notice=Ui.Text("",11,"#AEBFD3"); readonly Button confirm;
  internal ReadingImagePreviewView(List<ImageRequest> images,string target,Action<List<ImageRequest>> join) {
   this.images=images.Select(x=>new ImageRequest(x.Png,x.Width,x.Height,x.Action,x.Question)).ToList();
   Title=ProductLanguage.T("图片预览"); Width=560; Height=620; Topmost=true; ShowInTaskbar=false; WindowStartupLocation=WindowStartupLocation.CenterOwner;
   var grid=new Grid { Margin=new Thickness(20) }; grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto }); grid.RowDefinitions.Add(new RowDefinition { Height=new GridLength(1,GridUnitType.Star) }); grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
   var head=new StackPanel(); var header=new DockPanel(); var close=Ui.Button("×",Close,false); close.Padding=new Thickness(10,4,10,4); DockPanel.SetDock(close,Dock.Right); header.Children.Add(close); header.Children.Add(Ui.Text(ProductLanguage.T("图片预览"),20,"#F4F1E8")); head.Children.Add(header);
   head.Children.Add(Ui.Text(ProductLanguage.T("用于：")+target,12,"#8CD3DF")); var hint=Ui.Text(ProductLanguage.T("添加后再输入问题；现在不会发送图片。重复图片会自动略过。"),11,"#AEBFD3"); hint.Margin=new Thickness(0,8,0,12); head.Children.Add(hint); Ui.Row(grid,head,0);
   Ui.Row(grid,new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=rows },1);
   var bottom=new StackPanel { Margin=new Thickness(0,12,0,0) }; bottom.Children.Add(notice); var buttons=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0) };
   buttons.Children.Add(Ui.Button("取消",Close,false)); confirm=Ui.Button("添加图片",delegate { if(this.images.Count>0) join(this.images.Select(x=>new ImageRequest(x.Png,x.Width,x.Height,x.Action,x.Question)).ToList()); },true); confirm.Margin=new Thickness(8,0,0,0); buttons.Children.Add(confirm); bottom.Children.Add(buttons); Ui.Row(grid,bottom,2);
   Ui.Frame(this,grid,0); PreviewKeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape) { e.Handled=true; if(EscapeCancelled!=null) EscapeCancelled(); Close(); } }; Closed+=delegate { this.images.Clear(); rows.Children.Clear(); }; Refresh();
  }
  void Refresh() {
   rows.Children.Clear(); for(int i=0;i<images.Count;i++) {
    var image=images[i]; int index=i; var stack=new StackPanel(); var head=new DockPanel(); var remove=Ui.Button("移除",delegate { images.RemoveAt(index); Refresh(); },false); remove.Padding=new Thickness(8,4,8,4); DockPanel.SetDock(remove,Dock.Right); head.Children.Add(remove);
    head.Children.Add(Ui.Text(ProductLanguage.T("图片")+" "+(i+1)+" · "+image.Width+" × "+image.Height,12,"#8CD3DF")); stack.Children.Add(head); stack.Children.Add(new Image { Source=ReadingImageImport.Preview(image),MaxHeight=150,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,0) });
    rows.Children.Add(new Border { Child=stack,Background=Ui.Brush("#F7F8FB"),Padding=new Thickness(12),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,0,9) });
   }
   confirm.IsEnabled=images.Count>0; SetNotice(images.Count==0?"没有待加入的图片，可取消后重新选择。":string.Format(ProductLanguage.Interface=="en"?"{0} images · remove any you do not need":"{0} 张待加入图片 · 可以移除不需要的图片",images.Count));
  }
  internal void SetNotice(string text) { notice.Text=ProductLanguage.T(text); }
 }
 public partial class PopupView {
  internal event Action<IDataObject> ReadingImagesDropped;
  internal Func<bool> ReadingPasteImage;
  internal Func<bool> ReadingPreviewEscape;
  void InitializeReadingImageInput() {
   ReadingImageData.AttachDrop(this,data=>{ if(ReadingImagesDropped!=null) ReadingImagesDropped(data); });
   CommandManager.AddPreviewCanExecuteHandler(follow,delegate(object sender,CanExecuteRoutedEventArgs e) { if(e.Command==ApplicationCommands.Paste) { e.CanExecute=true; e.Handled=true; } });
   CommandManager.AddPreviewExecutedHandler(follow,delegate(object sender,ExecutedRoutedEventArgs e) { if(e.Command==ApplicationCommands.Paste&&ReadingPasteImage!=null&&ReadingPasteImage()) e.Handled=true; });
  }
 }
}
