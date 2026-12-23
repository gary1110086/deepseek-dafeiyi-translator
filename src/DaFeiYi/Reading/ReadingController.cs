using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace LightTranslate {
 public partial class AppController {
  internal ReadingStore Reading;
  internal ReadingStore SavedReading;
  bool readingFocused;
  CachedResult readingConversation;
  internal bool ReadingIsSaved { get { return Object.ReferenceEquals(Reading,SavedReading); } }
  internal Window ReadingMaterialsWindow;
  internal Func<BitmapSource> ReadingClipboardImage=delegate { return Clipboard.ContainsImage()?Clipboard.GetImage():null; };
  bool readingRetry; string readingQuestion="";
  void InitializeReading(string path) {
   SavedReading=new ReadingStore(path); Reading=new ReadingStore(); Popup.SetReadingSession(null);
   Popup.JoinReadingRequested+=JoinReadingCurrent; Popup.ReadingMaterialsRequested+=OpenReading; Popup.ReadingPictureRequested+=ReadingPictureMenu;
   InitializeReadingImageInput();
   if(SavedReading.IsReadOnly) Popup.SetBusy(false,SavedReading.LoadError);
  }
  void ReadingPictureMenu() {
   var menu=new ContextMenu(); var file=new MenuItem { Header=ProductLanguage.T("图片文件") }; file.Click+=delegate { ChooseReadingFile(); }; menu.Items.Add(file);
   var clipboard=new MenuItem { Header=ProductLanguage.T("剪贴板图片") }; clipboard.Click+=delegate { ImportReadingClipboard(); }; menu.Items.Add(clipboard); menu.PlacementTarget=Popup.ReadingStrip; menu.IsOpen=true;
  }
  internal void ChooseReadingFile() {
   if(ExistingReadingPreview()) return;
   var dialog=new Microsoft.Win32.OpenFileDialog { Filter="Images|*.png;*.jpg;*.jpeg;*.bmp",Multiselect=true,Title=ProductLanguage.T("加入图片") };
   if(dialog.ShowDialog(Popup)==true) PrepareReadingFiles(dialog.FileNames);
  }
  internal void ImportReadingFile(string path) { PrepareReadingFiles(new[]{path}); }
  internal void ImportReadingClipboard() { if(ExistingReadingPreview()) return; try { PrepareReadingBitmap(ReadingClipboardImage()); } catch { ReadingNotice("剪贴板没有可用图片，或图片无法加入。请复制图片后重试。"); } }
  internal void JoinReadingCurrent() {
   if(selectedImage!=null) JoinReadingImage(selectedImage);
   else if(!string.IsNullOrWhiteSpace(selected)) JoinReadingText(selected);
   else { ReadingNotice("请先选中文字，或从图片文件、剪贴板加入材料。"); OpenReading(); }
  }
  void PrepareQuickReading() { if(!readingFocused&&ReadingIsSaved) Reading=new ReadingStore(); readingFocused=true; }
  void LeaveReading() { readingFocused=false; Popup.SetReadingSession(null); }
  internal void JoinReadingText(string text) { ChangeReading(delegate { PrepareQuickReading(); Reading.AddText(text); },"文字已添加 · 输入问题后才发送"); }
  internal void JoinReadingImage(ImageRequest image) { ChangeReading(delegate { PrepareQuickReading(); Reading.AddImage(image); },"图片已添加 · 输入问题后才发送"); }
  internal void RemoveReading(string id) { ChangeReading(delegate { Reading.Remove(id); },"材料已移除 · 原追问历史已清空"); }
  internal void ClearReading() { ChangeReading(Reading.Clear,"材料已清空"); }
  internal void NewReading(string title) { ChangeReading(delegate { Reading=new ReadingStore(); readingFocused=true; if(!string.IsNullOrWhiteSpace(title)) { SavedReading.Create(title); Reading=SavedReading; } },"新的提问 · 不会加入之前的专题"); }
  internal void SwitchReading(string id) { ChangeReading(delegate { SavedReading.Activate(id); Reading=SavedReading; readingFocused=true; },"已打开专题 · 新内容会添加到这个专题"); }
  internal string SuggestedReadingTitle() {
   var active=Reading.Active; string value=active==null?"":active.Turns.Count>0?active.Turns[0].Question:active.Materials.Count>0?active.Materials[0].Text:"";
   value=(value??"").Replace('\r',' ').Replace('\n',' ').Trim(); return value.Length==0?ProductLanguage.T("图片提问"):value.Length>32?value.Substring(0,32):value;
  }
  internal void SaveReading() { RenameReading(SuggestedReadingTitle()); }
  internal void RenameReading(string title) {
   try {
    int before=Reading.Version; var previous=Reading;
    if(!ReadingIsSaved) { SavedReading.Import(Reading.Active,title); Reading=SavedReading; readingFocused=true; }
    else Reading.Rename(title);
    if((before!=Reading.Version||previous!=Reading)&&request!=null) { CancelRequest(); readingRetry=false; ShowReadingAnswer(); Popup.SetBusy(false,"专题已保存 · 进行中的请求已取消，之前提问仍保留"); }
    RefreshReading();
   } catch(Exception e) { ReadingNotice(e.Message); }
  }
  bool ChangeReading(Action change,string message) {
   var previous=Reading; bool previousFocus=readingFocused;
   try {
    int before=Reading.Version; change(); bool changed=before!=Reading.Version||previous!=Reading||(!previousFocus&&readingFocused);
    if(changed) { readingConversation=null; CloseReadingImagePreview(); selectionVersion++; pendingAt=0; CancelRequest(); readingRetry=false; Popup.SetRecovery(false,false); ShowReadingAnswer(); }
    else { Chip.Hide(); ShowPopup(); }
    RefreshReading(); if(request==null) Popup.SetBusy(false,!changed?"内容已添加 · 本次未重复加入":message);
    return true;
   } catch(Exception e) { Reading=previous; readingFocused=previousFocus; ReadingNotice(e.Message); var preview=ReadingImagePreviewWindow as ReadingImagePreviewView; if(preview!=null) preview.SetNotice(e.Message); return false; }
  }
  void RefreshReading() { Popup.SetReadingSession(readingFocused?Reading.Active:null,ReadingIsSaved); var window=ReadingMaterialsWindow as ReadingMaterialsView; if(window!=null) window.Refresh(); }
  void ReadingNotice(string text) {
   Popup.SetBusy(request!=null,text); var window=ReadingMaterialsWindow as ReadingMaterialsView; if(window!=null) window.SetNotice(text); Chip.Hide(); ShowPopup();
  }
  internal void ShowReadingAnswer() {
   if(request!=null) { ShowPopup(); return; }
   readingFocused=true; var active=Reading.Active; string source=ReadingIsSaved&&active!=null?active.Title:ProductLanguage.T("这次提问");
   readingRetry=active!=null&&active.Turns.Count>0; readingQuestion=readingRetry?active.Turns[active.Turns.Count-1].Question:"";
   Popup.SetSource(source); Popup.SetReadingSession(active,ReadingIsSaved); Popup.SelectMode("explain"); Popup.SetRecovery(false,false);
   Popup.SetBusy(false,Reading.IsReadOnly?Reading.LoadError:ProductLanguage.T("加入材料后，在下方提问"));
   Popup.SetAnswer(active!=null&&active.Turns.Count>0?ReadingNames.Transcript(active):ProductLanguage.T("添加要问的文字或图片，然后直接提问。不需要新建或命名对话。"));
   Chip.Hide(); bool place=!Popup.IsVisible; ShowPopup(); if(place) Native.Place(Popup,anchor);
  }
  internal void OpenReading() {
   if(!readingFocused) {
    selectionVersion++; pendingAt=0; CancelRequest(); readingRetry=false; Popup.SetRecovery(false,false);
    Reading=new ReadingStore(); readingConversation=null; readingFocused=true;
   }
   if(ReadingMaterialsWindow!=null) { if(request==null) ShowReadingAnswer(); RefreshReading(); ReadingMaterialsWindow.Activate(); return; }
   if(request==null) ShowReadingAnswer();
   var window=new ReadingMaterialsView(this); ReadingMaterialsWindow=window; window.Closed+=delegate { if(ReadingMaterialsWindow==window) ReadingMaterialsWindow=null; }; window.Show(); window.Activate();
  }
  bool ReadingRequestCurrent(int id,ReadingSnapshot snapshot) { return !disposed&&generation.IsCurrent(id)&&Reading.Version==snapshot.Version; }
  void RecordReadingAnswer(Settings snapshot,string question,string answer) {
   if(readingConversation==null||readingConversation.Turns.Count>=6) {
    var source=new StringBuilder(question); var material=snapshot.ReadingContext;
    foreach(var item in material.Materials) {
     source.Append("\n\n").Append(ReadingNames.Label(material.Materials,item)).Append(": ");
     source.Append(item.Image==null?item.Text:ProductLanguage.T("原图仅在本次提问或已保存专题中保留"));
     if(source.Length>=6000) break;
    }
    string text=source.ToString(); if(text.Length>6000) text=text.Substring(0,6000);
    readingConversation=cache.Store(snapshot,text,"explain",answer);
   } else cache.AppendFollowup(readingConversation,question,answer);
   Popup.SetRecent(cache.Recent);
  }
  internal async Task ReadingAskAsync(string question) {
   question=(question??"").Trim(); var material=Reading.Snapshot();
   if(material==null||material.Materials.Count==0) { ReadingNotice("请先加入阅读材料，再提问。"); return; }
   if(question.Length==0||question.Length>ReadingStore.MaxQuestionChars) { ReadingNotice("问题须为非空且最多 6000 字符。"); return; }
   if(Reading.IsReadOnly) { ReadingNotice(Reading.LoadError); return; }
   selectionVersion++; pendingAt=0; CancelRequest(); readingRetry=true; readingQuestion=question;
   var snapshot=settings.Copy(); snapshot.Image=null; snapshot.ReadingContext=material;
   bool hasImages=material.Materials.Exists(x=>x.Image!=null); if(hasImages&&snapshot.Service!="web") snapshot.Model=snapshot.VisionModel;
   readingFocused=true; Chip.Hide(); Popup.SetReadingSession(Reading.Active,ReadingIsSaved); Popup.SetSource(ReadingIsSaved?material.Title:ProductLanguage.T("这次提问")); Popup.SetProvider(ServiceProfile.Label(snapshot)); Popup.SetRecovery(false,false); Popup.SelectMode("explain");
   Popup.SetAnswer(ProductLanguage.T("正在连接，结果会逐步显示…")); Popup.SetBusy(true,"正在理解阅读材料 · 关闭浮窗可取消"); ShowPopup(); Orb.SetStatus("thinking","正在理解阅读材料",0);
   int id=generation.Next(); var current=new CancellationTokenSource(); request=current; var output=new StringBuilder(); var watch=Stopwatch.StartNew(); long lastRender=-100;
   try {
    Action<string> receive=delegate(string chunk) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate {
     if(!ReadingRequestCurrent(id,material)) return; output.Append(chunk);
     if(watch.ElapsedMilliseconds-lastRender>=90) { Popup.SetAnswer(output.ToString()); lastRender=watch.ElapsedMilliseconds; }
    })); };
    if(snapshot.Service=="web") await WebStreamer(snapshot,question,"reading",null,receive,current.Token);
    else await new ApiClient().StreamAsync(snapshot,question,"reading",null,receive,current.Token);
    await Application.Current.Dispatcher.InvokeAsync(delegate { },DispatcherPriority.Background);
    if(!ReadingRequestCurrent(id,material)) return;
    string answer=output.ToString(); if(string.IsNullOrWhiteSpace(answer)) throw new InvalidOperationException("没有返回完整回答，请重试。");
    Popup.SetAnswer(answer); Popup.SetBusy(false,string.Format("完成 · {0:0.0} 秒",watch.Elapsed.TotalSeconds));
    try { Reading.Complete(question,answer); RecordReadingAnswer(snapshot,question,answer); RefreshReading(); Popup.SetAnswer(ReadingNames.Transcript(Reading.Active)); }
    catch { Popup.RestoreFollowQuestion(question); Popup.SetRecovery(true,false); Popup.SetBusy(false,"回答未保存 · 材料和之前的追问已保留，请重试或复制回答。"); }
    Orb.SetStatus("success","完成，看看结果吧",5000);
   } catch(OperationCanceledException) { if(ReadingRequestCurrent(id,material)) Popup.SetBusy(false,"请求已取消 · 材料仍保留"); }
   catch(Exception e) {
    if(!ReadingRequestCurrent(id,material)) return;
    string message=e is System.Net.Http.HttpRequestException?"无法连接 API，请检查网络、代理和接口地址。":e.Message;
    Popup.RestoreFollowQuestion(question);
    Popup.SetAnswer((output.Length>0?output.ToString()+"\n\n":"")+ProductLanguage.T("请求未完成：")+ProductLanguage.T(message)); Popup.SetBusy(false,"未完成 · 材料仍保留，可重试"); Popup.SetRecovery(true,snapshot.Service=="web"); Orb.SetStatus("error","没有取得完整回答",5000);
   } finally { if(request==current) request=null; current.Dispose(); }
  }
 }
}
