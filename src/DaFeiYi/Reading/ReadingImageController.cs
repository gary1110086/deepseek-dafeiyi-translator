using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 public partial class AppController {
  internal Window ReadingImagePreviewWindow;
  bool readingEscapeHeld;
  internal Func<IDataObject> ReadingClipboardData=delegate { return Clipboard.GetDataObject(); };
  void InitializeReadingImageInput() { Popup.ReadingImagesDropped+=PrepareReadingData; Popup.ReadingPasteImage=TryPasteReadingImage; Popup.ReadingPreviewEscape=delegate { return HandleReadingPreviewEscape(true); }; }
  bool TryPasteReadingImage() {
   try { var data=ReadingClipboardData(); if(!ReadingImageData.HasImages(data)) return false; PrepareReadingData(data); return true; }
   catch { ReadingNotice("剪贴板没有可用图片，或图片无法加入。请复制图片后重试。"); return true; }
  }
  bool ExistingReadingPreview() { if(disposed) return true; if(ReadingImagePreviewWindow==null) return false; ReadingImagePreviewWindow.Activate(); return true; }
  internal void PrepareReadingFiles(string[] paths) {
   if(ExistingReadingPreview()) return;
   try { if(paths==null||paths.Length==0||paths.Length>ReadingStore.MaxImages||!paths.All(ReadingImageData.IsImageFile)) throw new ArgumentException("请使用 PNG、JPEG 或 BMP 图片，一次最多 4 张。"); ShowReadingImagePreview(paths.Select(ReadingImageImport.FileImage).ToList()); }
   catch(Exception e) { ReadingNotice(e.Message); }
  }
  internal void PrepareReadingBitmap(BitmapSource bitmap) { if(ExistingReadingPreview()) return; try { ShowReadingImagePreview(new List<ImageRequest> { ReadingImageImport.BitmapImage(bitmap) }); } catch(Exception e) { ReadingNotice(e.Message); } }
  internal void PrepareReadingData(IDataObject data) { if(ExistingReadingPreview()) return; try { ShowReadingImagePreview(ReadingImageData.Decode(data)); } catch(Exception e) { ReadingNotice(e.Message); } }
  void ShowReadingImagePreview(List<ImageRequest> images) {
   if(disposed||images.Count==0) return;
   if(Reading.IsReadOnly) { ReadingNotice(Reading.LoadError); return; }
   bool fresh=!readingFocused; var targetStore=Reading; var active=Reading.Active; string targetId=active==null?null:active.Id;
   if(!Popup.IsVisible) ShowPopup();
   ReadingImagePreviewView view=null;
   view=new ReadingImagePreviewView(images,fresh||!ReadingIsSaved?ProductLanguage.T("这次提问"):ProductLanguage.T(active.Title),batch=>{
    if(disposed||ReadingImagePreviewWindow!=view) return;
    var current=Reading.Active;
    if(Reading!=targetStore||(current==null?null:current.Id)!=targetId) { CloseReadingImagePreview(); ReadingNotice("提问已切换，请重新选择要添加的图片。"); return; }
    if(ChangeReading(delegate { if(fresh) PrepareQuickReading(); Reading.AddImages(batch); },"图片已添加 · 输入问题后才发送")) CloseReadingImagePreview();
   });
   ReadingImagePreviewWindow=view; view.Owner=Popup; view.EscapeCancelled+=delegate { readingEscapeHeld=true; }; view.Closed+=delegate { if(ReadingImagePreviewWindow==view) ReadingImagePreviewWindow=null; }; view.Show(); Native.Clamp(view); view.Activate();
  }
  internal bool HandleReadingPreviewEscape(bool down) { if(!down) { readingEscapeHeld=false; return false; } if(ReadingImagePreviewWindow!=null) { readingEscapeHeld=true; CloseReadingImagePreview(); } return readingEscapeHeld; }
  void CloseReadingImagePreview() { var view=ReadingImagePreviewWindow; ReadingImagePreviewWindow=null; if(view!=null) view.Close(); }
 }
}
