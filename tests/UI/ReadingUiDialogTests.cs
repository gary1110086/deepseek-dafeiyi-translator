using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 internal static class ReadingUiDialogTests {
  static int pass,fail; static StringBuilder report=new StringBuilder(); static string reportPath;
  const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
  static void Assert(bool ok,string reason) { if(!ok) throw new Exception(reason); }
  static object Get(object value,string name) { var f=value.GetType().GetField(name,Flags); if(f!=null) return f.GetValue(value); var p=value.GetType().GetProperty(name,Flags); Assert(p!=null,"Missing "+name); return p.GetValue(value,null); }
  static object Call(object value,string name,params object[] args) { var m=value.GetType().GetMethod(name,Flags); Assert(m!=null,"Missing "+name); return m.Invoke(value,args); }
  static ReadingStore Store(AppController c) { return (ReadingStore)Get(c,"Reading"); }
  static async Task Check(string name,Func<Task> action) { try { await action(); pass++; report.AppendLine("PASS "+name); } catch(Exception e) { fail++; report.AppendLine("FAIL "+name+": "+e.GetBaseException().Message); } File.WriteAllText(reportPath,report.ToString(),new UTF8Encoding(true)); }
  static IEnumerable<DependencyObject> Nodes(DependencyObject root) { yield return root; foreach(object child in LogicalTreeHelper.GetChildren(root)) { var d=child as DependencyObject; if(d!=null) foreach(var next in Nodes(d)) yield return next; } }
  static BitmapSource Bitmap(Color color) { var v=new DrawingVisual(); using(var d=v.RenderOpen()) d.DrawRectangle(new SolidColorBrush(color),null,new Rect(0,0,80,60)); var bitmap=new RenderTargetBitmap(80,60,96,96,PixelFormats.Pbgra32); bitmap.Render(v); return bitmap; }
  static ImageRequest Image(Color color) { var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(Bitmap(color))); using(var stream=new MemoryStream()) { encoder.Save(stream); return new ImageRequest(stream.ToArray(),80,60,"chart",""); } }
  static AppController Controller() { return new AppController(new Settings { ResidentOrb=false,Service="web" },true); }
  static Task Ask(AppController c,string question) { return (Task)Call(c,"ReadingAskAsync",question); }
  static void Join(AppController c,string text) { Call(c,"JoinReadingText",text); }
  static async Task Tick() { await Task.Delay(45); }
  internal static int Run(string folder,Application app) {
   Directory.CreateDirectory(folder); reportPath=Path.Combine(folder,"reading-dialog-test.txt"); app.Dispatcher.BeginInvoke(new Action(async delegate {
    try {
     await Check("rejected and failed questions remain editable without overwriting a new draft",async delegate {
      var c=Controller(); try {
       Call(c,"OpenReading"); var input=(TextBox)Get(c.Popup,"follow"); input.Text="Keep this question"; Call(c.Popup,"SubmitFollow");
       Assert(input.Text=="Keep this question","empty-material rejection erased the question");
       Join(c,"Material"); var started=new TaskCompletionSource<bool>(); var release=new TaskCompletionSource<bool>();
       c.WebStreamer=async delegate(Settings s,string q,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { started.SetResult(true); await release.Task; throw new InvalidOperationException("Fixture failure"); };
       input.Text="Failed question"; Call(c.Popup,"SubmitFollow"); await started.Task; Assert(input.Text=="","accepted question was not cleared"); release.SetResult(true); await Task.Delay(100);
       Assert(input.Text=="Failed question","network failure erased the editable question");
       started=new TaskCompletionSource<bool>(); release=new TaskCompletionSource<bool>(); Call(c.Popup,"SubmitFollow"); await started.Task; input.Text="Next draft"; release.SetResult(true); await Task.Delay(100);
       Assert(input.Text=="Next draft","failure overwrote the next question draft");
      } finally { c.Dispose(); }
     });
     await Check("opening materials cancels an ordinary request and rejects its late answer",async delegate {
      var c=Controller(); var started=new TaskCompletionSource<bool>(); var release=new TaskCompletionSource<bool>(); CancellationToken captured=CancellationToken.None;
      c.WebStreamer=async delegate(Settings s,string q,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { captured=token; started.SetResult(true); await release.Task; receive("STALE ORDINARY ANSWER"); };
      try {
       await c.AcceptSelection("Ordinary source",new Point(420,240)); var pending=c.RequestAsync("translate",null); await started.Task; Call(c,"OpenReading"); release.SetResult(true); await pending; await Tick();
       Assert(captured.IsCancellationRequested&&!c.Popup.AnswerText.Contains("STALE ORDINARY ANSWER")&&(bool)Get(c,"readingFocused"),"normal request crossed into the material question");
       Assert(!(bool)Get(c.Popup,"busy"),"opening materials left send disabled");
      } finally { release.TrySetResult(true); c.Dispose(); }
     });
     await Check("startup and quick questions never attach to a saved topic",async delegate {
      string path=Path.Combine(folder,"quick-vs-saved.dat"); if(File.Exists(path)) File.Delete(path);
      var seed=new ReadingStore(path); seed.Create("Existing saved topic"); seed.AddText("OLD TOPIC CONTENT");
      var c=new AppController(new Settings { ResidentOrb=false,Service="web" },true,null,null,null,path);
      try {
       Assert(Store(c).Active==null,"startup automatically reopened the old topic");
       Join(c,"Fresh quick text"); Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Materials[0].Text=="Fresh quick text","new material appended to old topic");
       Assert(new ReadingStore(path).Sessions.Count==1&&new ReadingStore(path).Active.Materials[0].Text=="OLD TOPIC CONTENT","quick add created or changed a saved topic");
       Call(c,"OpenReading"); await Tick(); var window=(Window)Get(c,"ReadingMaterialsWindow");
       Assert(!Nodes(window).OfType<TextBlock>().Any(x=>x.Text.Contains("M1"))&&Nodes(window).OfType<TextBlock>().Any(x=>x.Text.Contains("文字 1")),"internal IDs still exposed");
       Assert(Nodes(window).OfType<Button>().Any(x=>Convert.ToString(x.Content)=="保存为专题"),"saving is not an optional action");
       int normalCalls=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { Assert(s.ReadingContext==null,"ordinary followup used unrelated materials"); normalCalls++; receive("Ordinary answer"); return Task.FromResult(0); };
       c.SetConversationForTest("Normal source","Normal answer"); await c.RequestAsync("translate",null,true);
       var follow=(Action<string>)typeof(PopupView).GetField("FollowRequested",Flags).GetValue(c.Popup); follow("Normal followup"); await Task.Delay(100); Assert(normalCalls==2,"normal followup was routed away from its selection");
      } finally { c.Dispose(); if(File.Exists(path)) File.Delete(path); }
     });
     await Check("quick history survives restart and optional topic save preserves originals",async delegate {
      string hp=Path.Combine(folder,"quick-history.dat"),rp=Path.Combine(folder,"optional-topic.dat"); if(File.Exists(hp)) File.Delete(hp); if(File.Exists(rp)) File.Delete(rp);
      var c=new AppController(new Settings { ResidentOrb=false,Service="web" },true,hp,null,null,rp);
      try {
       c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { receive("Answer to "+input); return Task.FromResult(0); };
       Join(c,"Quick original text"); Call(c,"JoinReadingImage",Image(Colors.Blue)); await Ask(c,"Explain the relationship"); await Ask(c,"Why is that?");
       Assert(!File.Exists(rp),"quick question created a saved topic"); var disk=new SessionCache(hp); Assert(disk.Recent.Count==1&&disk.Recent[0].Turns.Count==1&&disk.Recent[0].Transcript().Contains("Why is that?"),"restart lost quick history");
       Call(c,"SaveReading"); var library=new ReadingStore(rp); Assert(library.Sessions.Count==1&&library.Active.Title=="Explain the relationship"&&library.Active.Materials.Count==2&&library.Active.Turns.Count==2,"optional save lost title originals or answers");
       Call(c,"NewReading",""); Assert(Store(c).Active==null&&new ReadingStore(rp).Sessions.Count==1,"new question overwrote saved topic");
       c.RestoreRecent(disk.Recent[0]); Assert(c.Popup.AnswerText.Contains("Answer to Explain the relationship")&&c.Popup.AnswerText.Contains("Why is that?"),"quick history restore lost transcript"); await Tick();
      } finally { c.Dispose(); if(File.Exists(hp)) File.Delete(hp); if(File.Exists(rp)) File.Delete(rp); }
     });
     await Check("multiple deliberate text additions accumulate but ordinary followups stay separate",async delegate {
      var c=Controller(); try {
       await c.AcceptSelection("First selected passage",new Point(420,240)); Call(c,"JoinReadingCurrent"); await c.AcceptSelection("Second selected passage",new Point(420,240)); Call(c,"JoinReadingCurrent");
       Assert(Store(c).Active.Materials.Count==2&&Store(c).Active.Materials[0].Text=="First selected passage","explicit add replaced earlier quick text");
       Call(c,"RenameReading","Saved lesson"); await c.AcceptSelection("Unrelated next passage",new Point(420,240)); Call(c,"JoinReadingCurrent");
       Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Materials[0].Text=="Unrelated next passage"&&((ReadingStore)Get(c,"SavedReading")).Active.Materials.Count==2,"unrelated selection appended to saved topic"); await Tick();
      } finally { c.Dispose(); }
     });
     await Check("fresh empty inputs cannot send an old selection and long quick histories remain recorded",async delegate {
      var c=Controller(); int calls=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { calls++; receive("answer "+input); return Task.FromResult(0); };
      try {
       c.SetConversationForTest("Old selection","Old answer"); Call(c,"OpenReading"); var follow=(Action<string>)typeof(PopupView).GetField("FollowRequested",Flags).GetValue(c.Popup); follow("Empty quick question"); await Tick(); Assert(calls==0,"empty quick question sent old selection");
       Join(c,"New context"); for(int i=0;i<9;i++) await Ask(c,"question "+i); var recent=((SessionCache)Get(c,"cache")).Recent; Assert(recent.Count==2&&recent[0].Transcript().Contains("question 8")&&recent[1].Transcript().Contains("question 0"),"long quick conversation stopped recording");
       var clear=(Action)typeof(PopupView).GetField("ClearHistoryRequested",Flags).GetValue(c.Popup); clear(); await Ask(c,"after clear"); Assert(((SessionCache)Get(c,"cache")).Recent.Count==0,"followup resurrected cleared history");
      } finally { c.Dispose(); }
     });
     await Check("joining selected text is deliberate and causes no model request",async delegate {
      var c=Controller(); int calls=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { calls++; return Task.FromResult(0); };
      try { await c.AcceptSelection("Empirical potential",new Point(420,240)); Assert(Store(c).Active==null,"selection automatically created reading materials"); Call(c,"JoinReadingCurrent"); Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Materials[0].Text=="Empirical potential"&&calls==0,"join sent data or lost selected text"); Assert(!c.Chip.IsVisible&&c.Popup.IsVisible,"join did not open reading popup"); } finally { c.Dispose(); }
     });
     await Check("two real images and text appear as separate numbered preview materials",async delegate {
      var c=Controller(); try { Join(c,"Potential equation context"); Call(c,"JoinReadingImage",Image(Colors.Red)); Call(c,"JoinReadingImage",Image(Colors.Blue)); var material=Store(c).Active.Materials; Assert(material.Count==3&&material[0].Id=="M1"&&material[2].Id=="M3","material IDs not stable"); Assert(material[1].Image.Hash!=material[2].Image.Hash,"different image pixels collapsed"); Call(c,"OpenReading"); var window=(Window)Get(c,"ReadingMaterialsWindow"); await Tick(); Assert(Nodes(window).OfType<System.Windows.Controls.Image>().Count(x=>x.Source!=null)==2,"image thumbnails missing"); Assert(Nodes(window).OfType<TextBlock>().Any(x=>x.Text.Contains("图片 2")),"readable image labels missing"); UiTests.Capture(window,Path.Combine(folder,"reading-materials-zh.png")); } finally { c.Dispose(); }
     });
     await Check("first material question works without prior translation and preserves followup context",async delegate {
      var c=Controller(); int calls=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { calls++; var snapshot=(ReadingSnapshot)Get(s,"ReadingContext"); Assert(snapshot.Materials.Count==2,"request lacks both materials"); Assert(snapshot.Turns.Count==calls-1,"completed reading history missing"); receive("文字 1 和图片 1 展示了这个关系。"); return Task.FromResult(0); };
      try { Join(c,"First passage"); Call(c,"JoinReadingImage",Image(Colors.Blue)); await Ask(c,"What is their relationship?"); await Ask(c,"Why?"); Assert(calls==2&&Store(c).Active.Turns.Count==2&&c.Popup.AnswerText.Contains("What is their relationship?")&&c.Popup.AnswerText.Contains("Why?"),"first question/followup transcript failed"); Assert(c.Popup.HistoryCount==1,"quick question missing from history"); var recent=((SessionCache)Get(c,"cache")).Recent[0]; Assert(recent.Source.Contains("What is their relationship?")&&recent.Source.Contains("First passage")&&recent.Turns.Count==1&&recent.Turns[0].Question=="Why?","history lost original question or followup"); UiTests.Capture(c.Popup,Path.Combine(folder,"reading-question-popup.png")); } finally { c.Dispose(); }
     });
     await Check("API request sends all image pixels with materials and keeps ordinary translation separate",async delegate {
      var s=new Settings { ResidentOrb=false,Service="api",ApiKey="isolated-reading-key" }; var c=new AppController(s,true); var a=Image(Colors.Red); var b=Image(Colors.Blue);
      try { using(var server=new MockServer("200 OK","data: {\"choices\":[{\"delta\":{\"content\":\"M1, M2 and M3.\"}}]}\n\ndata: [DONE]\n\n",false,"text/event-stream",false,2)) {
       s.BaseUrl=server.Url; Join(c,"Distinct material text"); Call(c,"JoinReadingImage",a); Call(c,"JoinReadingImage",b); await Ask(c,"Compare these materials"); Assert(server.RequestCount==1&&server.Request.Contains(Convert.ToBase64String(a.Png))&&server.Request.Contains(Convert.ToBase64String(b.Png))&&server.Request.Contains("Distinct material text"),"two-image request lost pixels/text");
       await c.AcceptSelection("Ordinary selected text",new Point(450,240)); await c.RequestAsync("translate",null); Assert(server.RequestCount==2&&!server.Request.Contains(Convert.ToBase64String(a.Png))&&!server.Request.Contains("Distinct material text"),"ordinary translation leaked reading materials"); Assert(Store(c).Active.Materials.Count==3,"ordinary selection erased reading materials");
      } } finally { c.Dispose(); }
     });
     await Check("remove clears affected turns and later request excludes removed material",async delegate {
      var c=Controller(); c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { var snapshot=(ReadingSnapshot)Get(s,"ReadingContext"); Assert(!snapshot.Materials.Any(x=>x.Text=="Remove this"),"removed material sent"); Assert(snapshot.Turns.Count==0,"old affected history sent"); receive("Only remaining material M2."); return Task.FromResult(0); };
      try { Join(c,"Remove this"); Join(c,"Keep this"); Store(c).Complete("old question","old answer"); Call(c,"RemoveReading","M1"); await Ask(c,"What remains?"); Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Materials[0].Id=="M2","remove renumbered remaining material"); } finally { c.Dispose(); }
     });
     await Check("switch during request cancels and late chunks cannot overwrite new dialog",async delegate {
      var c=Controller(); var started=new TaskCompletionSource<bool>(); var release=new TaskCompletionSource<bool>(); CancellationToken captured=CancellationToken.None;
      c.WebStreamer=async delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { captured=token; started.SetResult(true); await release.Task; receive("STALE ANSWER"); };
      try { Join(c,"Old material"); var pending=Ask(c,"Old question"); await started.Task; Call(c,"NewReading","New course"); Join(c,"New material"); release.SetResult(true); await pending; await Tick(); Assert(captured.IsCancellationRequested&&!c.Popup.AnswerText.Contains("STALE ANSWER")&&Store(c).Active.Turns.Count==0,"late answer crossed reading sessions"); } finally { release.TrySetResult(true); c.Dispose(); }
     });
     await Check("rename during request cancels cleanly and retains completed turns",async delegate {
      var c=Controller(); var started=new TaskCompletionSource<bool>(); var release=new TaskCompletionSource<bool>(); CancellationToken captured=CancellationToken.None;
      c.WebStreamer=async delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { captured=token; started.SetResult(true); await release.Task; receive("LATE RENAMED ANSWER"); };
      try { Join(c,"Material"); Store(c).Complete("saved question","saved answer"); var pending=Ask(c,"pending question"); await started.Task; Call(c,"RenameReading","New title"); release.SetResult(true); await pending; await Tick(); Assert(captured.IsCancellationRequested&&Store(c).Active.Turns.Count==1&&!c.Popup.AnswerText.Contains("LATE RENAMED ANSWER")&&!(bool)Get(c.Popup,"busy"),"rename left busy or lost saved turns"); } finally { release.TrySetResult(true); c.Dispose(); }
     });
     await Check("failed request retains question materials and stores no incomplete turn",async delegate {
      var c=Controller(); c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { receive("partial"); throw new InvalidOperationException("Fixture network failure"); };
      try { Join(c,"Keep after failure"); await Ask(c,"Try again later"); Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Turns.Count==0&&c.Popup.RecoveryVisible,"failure lost material or saved phantom turn"); } finally { c.Dispose(); }
     });
     await Check("file import validates input and clipboard import is explicit without sending",async delegate {
      var c=Controller(); int calls=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { calls++; return Task.FromResult(0); };
      try { string path=Path.Combine(folder,"image-import.png"); File.WriteAllBytes(path,Image(Colors.Green).Png); Call(c,"ImportReadingFile",path); Assert(Store(c).Active==null,"file import skipped preview"); var preview=(Window)Get(c,"ReadingImagePreviewWindow"); Nodes(preview).OfType<Button>().First(x=>Convert.ToString(x.Content)=="添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Active.Materials.Count==1,"file import missing"); var f=c.GetType().GetField("ReadingClipboardImage",Flags); Assert(f!=null,"missing clipboard injection"); f.SetValue(c,new Func<BitmapSource>(delegate { return Bitmap(Colors.Red); })); Call(c,"ImportReadingClipboard"); Assert(Store(c).Active.Materials.Count==1,"clipboard skipped preview"); preview=(Window)Get(c,"ReadingImagePreviewWindow"); Nodes(preview).OfType<Button>().First(x=>Convert.ToString(x.Content)=="添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Active.Materials.Count==2&&calls==0,"clipboard import sent automatically"); File.WriteAllText(path,"not an image"); Call(c,"ImportReadingFile",path); Assert(Store(c).Active.Materials.Count==2,"invalid image became material"); File.Delete(path); await Tick(); } finally { c.Dispose(); }
     });
     await Check("clear removes materials but subsequent join keeps monotonically increasing ID",async delegate {
      var c=Controller(); try { Join(c,"First"); Call(c,"ClearReading"); Assert(Store(c).Active.Materials.Count==0&&Store(c).Active.Turns.Count==0,"clear failed"); Join(c,"After clear"); Assert(Store(c).Active.Materials[0].Id=="M2","clear reused prior ID"); } finally { c.Dispose(); } await Tick();
     });
     await Check("encrypted reopen restores title images and completed questions through controller",async delegate {
      var constructor=typeof(AppController).GetConstructors().FirstOrDefault(x=>x.GetParameters().Length==6); Assert(constructor!=null,"missing reading-path isolation"); string path=Path.Combine(folder,"reading-encrypted.dat");
      Func<AppController> make=delegate { return (AppController)constructor.Invoke(new object[]{new Settings { ResidentOrb=false },true,null,null,null,path}); };
      var c=make(); try { Join(c,"Private fixture text"); Call(c,"JoinReadingImage",Image(Colors.Blue)); Call(c,"RenameReading","Solid Physics Lecture 4"); Store(c).Complete("fixture question","fixture answer"); } finally { c.Dispose(); }
      var reopened=make(); try { Assert(Store(reopened).Active==null,"restart attached to a saved topic"); var library=(ReadingStore)Get(reopened,"SavedReading"); Assert(library.Sessions.Count==1,"saved topic missing"); Call(reopened,"SwitchReading",library.Sessions[0].Id); Assert(Store(reopened).Active.Title=="Solid Physics Lecture 4"&&Store(reopened).Active.Materials.Count==2&&Store(reopened).Active.Turns.Count==1,"explicitly reopened topic lost contents"); Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("Private fixture text"),"plaintext dialog persisted"); Call(reopened,"OpenReading"); await Tick(); } finally { reopened.Dispose(); File.Delete(path); }
     });
     await Check("completed answer remains visible when storage commit fails",async delegate {
      var c=Controller();
      // In-memory stores don't persist, so use a temporary persisted store, then lock its path.
      string path=Path.Combine(folder,"save-failure.dat"); var store=new ReadingStore(path); store.AddText("Fixture material"); typeof(AppController).GetField("Reading",Flags).SetValue(c,store);
      c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { receive("Complete visible answer."); return Task.FromResult(0); };
      try { using(var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None)) {
       Call(c,"ShowReadingAnswer"); var input=(TextBox)Get(c.Popup,"follow"); input.Text="question"; Call(c.Popup,"SubmitFollow"); await Task.Delay(100);
       Assert(c.Popup.AnswerText.Contains("Complete visible answer")&&Store(c).Active.Turns.Count==0,"save failure hid result or committed history"); Assert(Nodes(c.Popup).OfType<TextBlock>().Any(x=>x.Text.Contains("未保存")),"save failure not disclosed");
       Assert(input.Text=="question"&&c.Popup.RecoveryVisible,"save failure lost editable question or retry");
      } } finally { c.Dispose(); File.Delete(path); }
     });
     await Check("session picker displays titles and normal conversation remains independent",async delegate {
      var c=Controller(); try { c.SetConversationForTest("normal source","normal answer"); Join(c,"reading material"); Call(c,"RenameReading","Lecture 4"); Call(c,"OpenReading"); await Tick(); var window=(Window)Get(c,"ReadingMaterialsWindow"); Assert(Nodes(window).OfType<ComboBox>().Any(x=>x.Items.Cast<object>().Any(y=>y is ComboBoxItem&&Convert.ToString(((ComboBoxItem)y).Content)=="Lecture 4")),"picker shows internal type instead of title"); Call(c,"ClearReading"); var normal=(List<Dictionary<string,string>>)Get(c,"history"); Assert(normal.Count==3&&normal[2]["content"]=="normal answer","reading change erased normal conversation"); } finally { c.Dispose(); }
     });
     await Check("restoring an ordinary result retries that result instead of the previous reading question",async delegate {
      var c=Controller(); int normal=0,reading=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { if((ReadingSnapshot)Get(s,"ReadingContext")!=null) { reading++; receive("Material answer."); } else { normal++; Assert(input=="Ordinary restored source","wrong source retried"); receive("Normal answer."); } return Task.FromResult(0); };
      try { Join(c,"Reading material"); await Ask(c,"Old reading question"); c.RestoreRecent(new CachedResult { Source="Ordinary restored source",Answer="Restored answer",Mode="translate",Model="fixture",SystemPrompt="normal" }); var retry=(Action)typeof(PopupView).GetField("RetryRequested",Flags).GetValue(c.Popup); retry(); await Task.Delay(150); Assert(normal==1&&reading==1&&!c.Popup.RecoveryVisible,"retry crossed result types"); } finally { c.Dispose(); }
     });
     await Check("external selection cancels reading request and leaves pinned popup usable",async delegate {
      var c=Controller(); var started=new TaskCompletionSource<bool>(); var release=new TaskCompletionSource<bool>(); c.WebStreamer=async delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { started.SetResult(true); await release.Task; receive("LATE SELECTION"); };
      try { Join(c,"material"); c.Popup.Pinned=true; var pending=Ask(c,"question"); await started.Task; await c.AcceptSelection("new selection",new Point(420,240)); release.SetResult(true); await pending; await Tick(); Assert(!(bool)Get(c.Popup,"busy")&&!c.Popup.AnswerText.Contains("LATE SELECTION"),"cancel left pinned send disabled"); } finally { release.TrySetResult(true); c.Dispose(); }
     });
     await Check("screenshot preview can join cropped pixels without asking a model",async delegate {
      var c=Controller(); var view=new OcrOverlay(IterationUiTests.Frame(),null,false); int calls=0; c.WebStreamer=delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,CancellationToken token) { calls++; return Task.FromResult(0); };
      try { view.ReadingImageSubmitted+=image=>Call(c,"JoinReadingImage",image); view.Show(); view.SetImageMode(true); view.SelectForTest(new Point(20,20),new Point(100,100),true); Call(view,"JoinReading"); Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Materials[0].Image.Width==80&&Store(c).Active.Materials[0].Image.Height==80&&calls==0&&view.WasSubmitted,"preview join sent data or lost crop"); await Tick(); } finally { c.Dispose(); if(view.IsVisible) view.Close(); }
     });
     await Check("English reading controls and materials window fit compact popup",async delegate {
      ProductLanguage.Interface="en"; var c=Controller(); try { Join(c,"English reading material"); Call(c,"JoinReadingImage",Image(Colors.Blue)); Call(c,"OpenReading"); await Tick(); Assert(Nodes(c.Popup).OfType<Button>().Any(x=>Convert.ToString(x.Content)=="Add text"),"English join label missing"); var window=(Window)Get(c,"ReadingMaterialsWindow"); Assert(Nodes(window).OfType<Button>().Any(x=>Convert.ToString(x.Content)=="Save as topic"),"English material labels missing"); var close=Nodes(window).OfType<Button>().Single(x=>Convert.ToString(x.Content)=="×"); var heading=Nodes(window).OfType<TextBlock>().First(x=>x.Text=="Quick question"); Assert(close.TranslatePoint(new Point(),window).Y>=20&&heading.TranslatePoint(new Point(),window).Y>=20,"English header outside window"); await Task.Delay(120); UiTests.Capture(window,Path.Combine(folder,"reading-materials-en.png")); UiTests.Capture(c.Popup,Path.Combine(folder,"reading-popup-en.png")); var strip=(FrameworkElement)Get(c.Popup,"ReadingStrip"); Assert(strip.ActualWidth<=c.Popup.Width-32,"reading strip clipped"); } finally { c.Dispose(); ProductLanguage.Interface="zh-CN"; }
     });
    } finally { ProductLanguage.Interface="zh-CN"; report.AppendLine(string.Format("RESULT {0} passed, {1} failed",pass,fail)); File.WriteAllText(reportPath,report.ToString(),new UTF8Encoding(true)); app.Shutdown(fail==0?0:1); }
   })); return app.Run();
  }
 }
}
