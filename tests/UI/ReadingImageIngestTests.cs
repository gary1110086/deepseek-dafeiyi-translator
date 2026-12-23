using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 internal static class ReadingImageIngestTests {
  const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  static object Get(object target,string name) { var f=target.GetType().GetField(name,Flags); if(f==null) throw new Exception("Missing "+name); return f.GetValue(target); }
  static object Call(object target,string name,params object[] args) { var m=target.GetType().GetMethod(name,Flags); if(m==null) throw new Exception("Missing "+name); try { return m.Invoke(target,args); } catch(TargetInvocationException e) { throw e.InnerException; } }
  static void Assert(bool condition,string text) { if(!condition) throw new Exception(text); }
  static IEnumerable<DependencyObject> Nodes(DependencyObject root) { yield return root; for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) foreach(var n in Nodes(VisualTreeHelper.GetChild(root,i))) yield return n; }
  static Button FindButton(Window view,string caption) { return Nodes(view).OfType<Button>().First(x=>Convert.ToString(x.Content)==caption); }
  static Window Preview(AppController c) { return (Window)Get(c,"ReadingImagePreviewWindow"); }
  static ReadingStore Store(AppController c) { return (ReadingStore)Get(c,"Reading"); }
  static AppController Controller() { var c=new AppController(new Settings { ResidentOrb=false,Service="web" },true,null); c.WebStreamer=delegate { throw new Exception("Import must not ask a model"); }; return c; }
  static BitmapSource Bitmap(Color color) { byte[] pixels=new byte[80*60*4]; for(int i=0;i<pixels.Length;i+=4) { pixels[i]=color.B; pixels[i+1]=color.G; pixels[i+2]=color.R; pixels[i+3]=255; } var b=BitmapSource.Create(80,60,96,96,PixelFormats.Bgra32,null,pixels,320); b.Freeze(); return b; }
  static string ImageFile(string folder,string name,Color color) { string path=Path.Combine(folder,name+".png"); File.WriteAllBytes(path,ReadingImageImport.BitmapImage(Bitmap(color)).Png); return path; }
  static DataObject Files(params string[] paths) { var data=new DataObject(); data.SetData(DataFormats.FileDrop,paths); return data; }
  static DataObject Pixels(Color color) { var data=new DataObject(); data.SetData(DataFormats.Bitmap,Bitmap(color)); return data; }
  static DragEventArgs Drag(IDataObject data,DependencyObject target,RoutedEvent routed) {
   var constructor=typeof(DragEventArgs).GetConstructors(Flags).First(); var values=constructor.GetParameters().Select(p=>p.ParameterType==typeof(IDataObject)?(object)data:p.ParameterType==typeof(DragDropKeyStates)?DragDropKeyStates.None:p.ParameterType==typeof(DragDropEffects)?DragDropEffects.Copy:p.ParameterType==typeof(Point)?new Point(40,40):(object)target).ToArray();
   var e=(DragEventArgs)constructor.Invoke(values); e.RoutedEvent=routed; return e;
  }
  static ExecutedRoutedEventArgs Paste(TextBox follow) { var e=(ExecutedRoutedEventArgs)Activator.CreateInstance(typeof(ExecutedRoutedEventArgs),Flags,null,new object[]{ApplicationCommands.Paste,null},null); e.RoutedEvent=CommandManager.PreviewExecutedEvent; follow.RaiseEvent(e); return e; }
  static TextBox Follow(AppController c) { return (TextBox)Get(c.Popup,"follow"); }
  static Task Tick() { return Task.Delay(70); }
  internal static int Fixture(Application app,string info,string[] files) {
   var window=new Window { Title="Generated image drag fixture",Left=70,Top=80,Width=360,Height=220,Topmost=true }; var source=new Border { Background=Brushes.LightBlue,Padding=new Thickness(25),Child=new TextBlock { Text="Drag generated test images",FontSize=18 } }; window.Content=source;
   source.MouseMove+=delegate(object sender,MouseEventArgs e) { if(e.LeftButton==MouseButtonState.Pressed) DragDrop.DoDragDrop(source,Files(files),DragDropEffects.Copy); };
   window.Loaded+=delegate { var b=Native.Bounds(window); File.WriteAllText(info,new WindowInteropHelper(window).Handle.ToInt64().ToString()); File.WriteAllText(info+".bounds",string.Join(",",new[]{b.Left,b.Top,b.Width,b.Height}.Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture)))); }; window.Show(); return app.Run();
  }
  internal static int Run(string folder,Application app) {
   Directory.CreateDirectory(folder); var report=new StringBuilder(); int passed=0,failed=0;
   app.Dispatcher.BeginInvoke(new Action(async delegate {
    Func<string,Func<Task>,Task> check=async (name,test)=>{ try { await test(); report.AppendLine("PASS "+name); passed++; } catch(Exception e) { report.AppendLine("FAIL "+name+": "+e.Message); failed++; } };
    string red=ImageFile(folder,"fixture-red",Colors.Red),blue=ImageFile(folder,"fixture-blue",Colors.Blue);
    try {
     await check("multi-file import previews without saving sending or changing the question",async delegate {
      var c=Controller(); try { Call(c,"ShowReadingAnswer"); Follow(c).Text="Question draft"; Call(c,"PrepareReadingFiles",(object)new[]{red,blue}); await Tick(); var view=Preview(c); Assert(view!=null&&view.IsVisible&&Store(c).Active==null,"did not stage two images before join"); Assert(Follow(c).Text=="Question draft","preview changed question"); Assert(Nodes(view).OfType<Image>().Count()==2,"missing thumbnails"); UiTests.Capture(view,Path.Combine(folder,"image-preview-zh.png")); FindButton(view,"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Tick(); Assert(Preview(c)==null&&Store(c).Active.Materials.Count==2&&Store(c).Active.Materials[0].Id=="M1"&&Store(c).Active.Materials[1].Id=="M2","confirmed batch missing"); } finally { c.Dispose(); }
     });
     await check("preview cancellation preserves materials and completed turns",async delegate {
      var c=Controller(); try { Store(c).AddText("existing"); Store(c).Complete("q","answer"); int version=Store(c).Version; Call(c,"PrepareReadingFiles",(object)new[]{red,blue}); await Tick(); FindButton(Preview(c),"取消").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Preview(c)==null&&Store(c).Version==version&&Store(c).Active.Turns.Count==1,"cancel mutated reading state"); } finally { c.Dispose(); }
     });
     await check("removing one preview image confirms only the remaining image",async delegate {
      var c=Controller(); try { Call(c,"PrepareReadingFiles",(object)new[]{red,blue}); await Tick(); var view=Preview(c); FindButton(view,"移除").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Tick(); Assert(Nodes(view).OfType<Image>().Count()==1,"preview removal failed"); FindButton(view,"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Active.Materials.Count==1&&Store(c).Active.Materials[0].Image.Hash==ReadingImageImport.FileImage(blue).Hash,"wrong preview image saved"); } finally { c.Dispose(); }
     });
     await check("duplicates are skipped and one confirmation makes one store commit",async delegate {
      var c=Controller(); try { Store(c).AddImage(ReadingImageImport.FileImage(red)); Store(c).Complete("q","answer"); Call(c,"ShowReadingAnswer"); int before=Store(c).Version; Call(c,"PrepareReadingFiles",(object)new[]{red,red,blue}); await Tick(); FindButton(Preview(c),"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Active.Materials.Count==2&&Store(c).Version==before+1&&Store(c).Active.Turns.Count==0,"batch committed individually or kept duplicates"); } finally { c.Dispose(); }
     });
     await check("capacity failure keeps every old material and allows preview repair",async delegate {
      var c=Controller(); try { foreach(var color in new[]{Colors.Green,Colors.Yellow,Colors.Purple}) Store(c).AddImage(ReadingImageImport.BitmapImage(Bitmap(color))); Store(c).Complete("q","answer"); Call(c,"ShowReadingAnswer"); int before=Store(c).Version; Call(c,"PrepareReadingFiles",(object)new[]{red,blue}); await Tick(); var view=Preview(c); FindButton(view,"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Version==before&&Store(c).Active.Materials.Count==3&&Store(c).Active.Turns.Count==1&&Preview(c)==view,"capacity failure partially saved or lost preview"); FindButton(view,"移除").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); FindButton(view,"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Active.Materials.Count==4&&Preview(c)==null,"repaired preview could not commit"); } finally { c.Dispose(); }
     });
     await check("session switch closes staged preview and stale confirm cannot join another dialog",async delegate {
      var c=Controller(); try { Store(c).AddText("first"); Call(c,"PrepareReadingFiles",(object)new[]{red}); await Tick(); var stale=Preview(c); var confirm=FindButton(stale,"添加图片"); Call(c,"NewReading","second"); Assert(Preview(c)==null&&!stale.IsVisible,"switch retained old preview"); confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Store(c).Active.Title=="second"&&Store(c).Active.Materials.Count==0,"stale preview added to wrong dialog"); } finally { c.Dispose(); }
     });
     await check("mixed invalid files and oversized batch never create partial materials",async delegate {
      var c=Controller(); string bad=Path.Combine(folder,"fixture-invalid.png"); File.WriteAllText(bad,"invalid"); try { Call(c,"PrepareReadingFiles",(object)new[]{red,bad}); Assert(Preview(c)==null&&Store(c).Active==null,"mixed invalid batch staged or partly joined"); Call(c,"PrepareReadingFiles",(object)new[]{red,blue,red,blue,red}); Assert(Preview(c)==null&&Store(c).Active==null,"batch over four accepted"); } finally { c.Dispose(); File.Delete(bad); } await Tick();
     });
     await check("popup routed file drag shows copy cursor and stages preview only on drop",async delegate {
      var c=Controller(); try { Call(c,"ShowReadingAnswer"); var data=Files(red,blue); var over=Drag(data,c.Popup,UIElement.PreviewDragOverEvent); c.Popup.RaiseEvent(over); Assert(c.Popup.AllowDrop&&over.Handled&&over.Effects==DragDropEffects.Copy&&Preview(c)==null,"drag-over did not accept without importing"); var drop=Drag(data,c.Popup,UIElement.PreviewDropEvent); c.Popup.RaiseEvent(drop); await Tick(); Assert(drop.Handled&&Preview(c)!=null&&Store(c).Active==null,"drop bypassed preview"); } finally { c.Dispose(); }
     });
     await check("bitmap drop is previewed and unrelated file drops are rejected",async delegate {
      var c=Controller(); try { Call(c,"ShowReadingAnswer"); var bad=Drag(Files(Path.Combine(folder,"notes.txt")),c.Popup,UIElement.PreviewDragOverEvent); c.Popup.RaiseEvent(bad); Assert(bad.Handled&&bad.Effects==DragDropEffects.None&&Preview(c)==null,"unsupported drag accepted"); var drop=Drag(Pixels(Colors.Green),c.Popup,UIElement.PreviewDropEvent); c.Popup.RaiseEvent(drop); await Tick(); Assert(drop.Handled&&Preview(c)!=null&&Store(c).Active==null,"bitmap drop not staged"); } finally { c.Dispose(); }
     });
     await check("image paste command previews once and preserves typed question",async delegate {
      var c=Controller(); try { Call(c,"ShowReadingAnswer"); Follow(c).Text="Keep this typed question"; int reads=0; c.GetType().GetField("ReadingClipboardData",Flags).SetValue(c,new Func<IDataObject>(delegate { reads++; return Pixels(Colors.Blue); })); Assert(ApplicationCommands.Paste.CanExecute(null,Follow(c))&&reads==0,"image-only paste disabled or clipboard read during command query"); ApplicationCommands.Paste.Execute(null,Follow(c)); await Tick(); Assert(reads==1&&Preview(c)!=null&&Store(c).Active==null&&Follow(c).Text=="Keep this typed question","paste inserted text or bypassed preview"); } finally { c.Dispose(); }
     });
     await check("removing all preview images disables join and changes no state",async delegate {
      var c=Controller(); try { Call(c,"PrepareReadingFiles",(object)new[]{red}); await Tick(); var view=Preview(c); FindButton(view,"移除").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(!FindButton(view,"添加图片").IsEnabled&&Store(c).Active==null,"empty preview can commit"); view.Close(); Assert(Preview(c)==null&&Store(c).Active==null,"empty preview close mutated store"); } finally { c.Dispose(); }
     });
     await check("batch save failure keeps preview and prior state for retry",async delegate {
      var c=Controller(); string path=Path.Combine(folder,"save-fixture.dat"); bool failSave=false; var store=new ReadingStore(path,delegate(string p,byte[] b) { if(failSave) throw new IOException("fixture failure"); File.WriteAllBytes(p,b); }); store.AddText("Keep existing"); store.Complete("q","answer"); c.GetType().GetField("Reading",Flags).SetValue(c,store);
      try { Call(c,"ShowReadingAnswer"); int before=store.Version; failSave=true; Call(c,"PrepareReadingFiles",(object)new[]{red,blue}); await Tick(); var view=Preview(c); FindButton(view,"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Preview(c)==view&&store.Version==before&&store.Active.Materials.Count==1&&store.Active.Turns.Count==1,"failed save changed state or lost preview"); failSave=false; FindButton(view,"添加图片").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(Preview(c)==null&&store.Active.Materials.Count==3&&store.Version==before+1,"retry did not commit single full batch"); } finally { c.Dispose(); File.Delete(path); }
     });
     await check("ordinary text paste and paste in other textboxes keep their standard handling",async delegate {
      var c=Controller(); try { Call(c,"ShowReadingAnswer"); var text=new DataObject(); text.SetText("ordinary clipboard text"); int reads=0; c.GetType().GetField("ReadingClipboardData",Flags).SetValue(c,new Func<IDataObject>(delegate { reads++; return text; })); var e=Paste(Follow(c)); Assert(!e.Handled&&reads==1&&Preview(c)==null,"text paste swallowed or previewed"); var other=new TextBox(); var unrelated=Paste(other); Assert(!unrelated.Handled&&reads==1,"paste handler leaked to unrelated textboxes"); } finally { c.Dispose(); } await Tick();
     });
     await check("materials manager also accepts image drops and preview disposal releases windows",async delegate {
      var c=Controller(); Call(c,"OpenReading"); await Tick(); var manager=(Window)Get(c,"ReadingMaterialsWindow"); manager.RaiseEvent(Drag(Files(red),manager,UIElement.PreviewDropEvent)); await Tick(); var view=Preview(c); Assert(manager.AllowDrop&&view!=null,"manager drop missed"); c.Dispose(); Assert(!view.IsVisible&&Preview(c)==null,"disposed controller left preview alive");
     });
     await check("English preview fits thumbnails actions and target dialog caption",async delegate {
      ProductLanguage.Interface="en"; var c=Controller(); try { Call(c,"NewReading","Lecture 4"); Call(c,"PrepareReadingFiles",(object)new[]{red,blue}); await Tick(); var view=Preview(c); Assert(view.Title=="Image preview"&&Nodes(view).OfType<TextBlock>().Any(x=>x.Text.Contains("Lecture 4")),"English preview or target missing"); Assert(FindButton(view,"Add images").ActualWidth>0&&FindButton(view,"Cancel").ActualWidth>0,"English actions missing"); UiTests.Capture(view,Path.Combine(folder,"image-preview-en.png")); } finally { c.Dispose(); ProductLanguage.Interface="zh-CN"; }
     });
     await check("held external pointer keeps unpinned drop target and release outside still dismisses",async delegate {
      var c=Controller(); try { Call(c,"ShowReadingAnswer"); bool held=true; var pointer=c.GetType().GetField("PopupPointerDown",Flags); Assert(pointer!=null,"missing drag lifetime pointer input"); pointer.SetValue(c,new Func<bool>(delegate { return held; })); c.Foreground=delegate { return new IntPtr(41); }; Call(c,"HandlePopupAction",2,new Point(1,1)); Call(c,"UpdatePopupVisibility"); Assert(c.Popup.IsVisible&&!c.Popup.Pinned,"external drag press dismissed target"); held=false; Native.TestRestoreCursor(new Point(1,1)); Call(c,"UpdatePopupVisibility"); Assert(!c.Popup.IsVisible,"release outside left passive target open"); } finally { c.Dispose(); } await Tick();
     });
     await check("preview Escape cancellation preserves popup and active request until key release",async delegate {
      var c=Controller(); var started=new TaskCompletionSource<bool>(); var release=new TaskCompletionSource<bool>(); bool cancelled=false; c.WebStreamer=async delegate(Settings s,string input,string mode,List<Dictionary<string,string>> history,Action<string> receive,System.Threading.CancellationToken token) { token.Register(()=>cancelled=true); started.SetResult(true); await release.Task; receive("Finished answer"); };
      try { Store(c).AddText("Keep material"); var pending=(Task)Call(c,"ReadingAskAsync","question"); await started.Task; Call(c,"PrepareReadingFiles",(object)new[]{red}); await Tick(); Assert((bool)Call(c,"HandleReadingPreviewEscape",true)&&Preview(c)==null&&c.Popup.IsVisible&&!cancelled,"preview escape cancelled request"); Assert((bool)Call(c,"HandleReadingPreviewEscape",true),"held escape leaked into popup dismissal"); var repeat=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(c.Popup),Environment.TickCount,Key.Escape) { RoutedEvent=Keyboard.KeyDownEvent }; c.Popup.RaiseEvent(repeat); Assert(c.Popup.IsVisible&&!cancelled,"routed Escape repeat dismissed owner or cancelled request"); Assert(!(bool)Call(c,"HandleReadingPreviewEscape",false),"escape latch did not release"); release.SetResult(true); await pending; Assert(Store(c).Active.Turns.Count==1&&!cancelled,"preview cancellation lost completed request"); var later=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(c.Popup),Environment.TickCount,Key.Escape) { RoutedEvent=Keyboard.KeyDownEvent }; c.Popup.RaiseEvent(later); Assert(!c.Popup.IsVisible,"later Escape press no longer dismisses popup"); } finally { release.TrySetResult(true); c.Dispose(); }
     });
     await check("native drag from separate process reaches default unpinned popup with observer and timer enabled",async delegate {
      string info=Path.Combine(folder,"native-drag-fixture"); System.Diagnostics.Process fixture=null; AppController c=null; var cursor=Native.Cursor();
      try { if(File.Exists(info)) File.Delete(info); fixture=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,"--image-drag-fixture \""+info+"\" \""+red+"\" \""+blue+"\"") { UseShellExecute=false,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden }); for(int i=0;i<80&&!File.Exists(info);i++) await Task.Delay(50); Assert(File.Exists(info),"drag fixture did not load"); var hwnd=new IntPtr(long.Parse(File.ReadAllText(info))); var numbers=File.ReadAllText(info+".bounds").Split(',').Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray(); var from=new Point(numbers[0]+100,numbers[1]+100); Native.TestFocus(hwnd); await Tick();
       c=new AppController(new Settings { ResidentOrb=false,Mode="companion",OnboardingSeen=true,Service="web" },false,null,null,Path.Combine(folder,"native-settings.json"),Path.Combine(folder,"native-reading.dat")); c.WebStreamer=delegate { throw new Exception("drag must not send"); }; c.Popup.SetAnswer("Generated drag test"); c.Popup.Show(); Native.Place(c.Popup,new Point(720,130)); await Tick(); Assert(!c.Popup.Pinned&&c.Popup.IsVisible,"default target not available"); var bounds=Native.Bounds(c.Popup); await Native.TestDrag(hwnd,from,new Point(bounds.Left+90,bounds.Top+110)); for(int i=0;i<40&&Preview(c)==null;i++) await Task.Delay(50); Assert(Preview(c)!=null&&Preview(c).IsVisible&&Store(c).Active==null,"real outside drag never reached preview"); Assert(Nodes(Preview(c)).OfType<Image>().Count()==2,"native multi-file drag lost an image");
      } finally { if(c!=null)c.Dispose(); if(fixture!=null) { if(!fixture.HasExited) { fixture.CloseMainWindow(); if(!fixture.WaitForExit(700)) fixture.Kill(); } fixture.Dispose(); } Native.TestRestoreCursor(cursor); }
     });
    } finally { ProductLanguage.Interface="zh-CN"; report.AppendLine(string.Format("RESULT {0} passed, {1} failed",passed,failed)); File.WriteAllText(Path.Combine(folder,"image-ingest-test.txt"),report.ToString(),new UTF8Encoding(true)); app.Shutdown(failed==0?0:1); }
   })); return app.Run();
  }
 }
}
