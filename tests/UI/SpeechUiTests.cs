using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
namespace LightTranslate {
    internal static class SpeechUiTests {
        static int pass,fail; static StringBuilder report=new StringBuilder(); static string reportPath;
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static void Assert(bool ok,string reason) { if(!ok) throw new Exception(reason); }
        static object Get(object o,string name) { var p=o.GetType().GetProperty(name,Flags); if(p!=null) return p.GetValue(o,null); var f=o.GetType().GetField(name,Flags); Assert(f!=null,"Missing "+name); return f.GetValue(o); }
        static void Set(object o,string name,object value) { var f=o.GetType().GetField(name,Flags); Assert(f!=null,"Missing "+name); f.SetValue(o,value); }
        static object Call(object o,string name,params object[] args) { var m=o.GetType().GetMethod(name,Flags); Assert(m!=null,"Missing "+name); return m.Invoke(o,args); }
        static async Task Check(string name,Func<Task> action) { try { await action(); pass++; report.AppendLine("PASS "+name); } catch(Exception e) { fail++; report.AppendLine("FAIL "+name+": "+e.GetBaseException().Message); } File.WriteAllText(reportPath,report.ToString(),new UTF8Encoding(true)); }
        sealed class Engine : ISpeechEngine {
            public IList<SpeechVoice> Voices { get; private set; }
            public event Action<long,string> Completed;
            public long Id; public string Text,Voice; public int Rate,Reads,Stops; public bool Disposed;
            public Engine() { Voices=new List<SpeechVoice> { new SpeechVoice("English test","en-US"),new SpeechVoice("Chinese test","zh-CN") }; }
            public void Speak(long id,string text,string voice,int rate) { Id=id; Text=text; Voice=voice; Rate=rate; Reads++; }
            public void Stop() { Stops++; }
            public void Dispose() { Disposed=true; }
            public void Complete(long id,string error) { if(Completed!=null) Completed(id,error); }
        }
        static PopupView Popup(Engine e) { var p=new PopupView(); Set(p,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { return e; })); p.SetSource("Raw **source** text."); p.SetAnswer("**Answer** with $x=2$ and [link](https://example.com)."); return p; }
        static RichTextBox Answer(PopupView p) { return (RichTextBox)Get(p,"answer"); }
        static ImageRequest ImageFixture() { var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(1,1,96,96,System.Windows.Media.PixelFormats.Bgra32,null,new byte[]{0,0,0,255},4); var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); using(var stream=new MemoryStream()) { encoder.Save(stream); return new ImageRequest(stream.ToArray(),1,1,"formula",""); } }
        static MenuItem Menu(PopupView p,string tag) { return ((ContextMenu)Get(p,"SpeechMenu")).Items.OfType<MenuItem>().First(x=>Equals(x.Tag,tag)); }
        static void CaptureMenu(PopupView p,string path) { var menu=(ContextMenu)Get(p,"SpeechMenu"); menu.UpdateLayout(); var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth),(int)Math.Ceiling(menu.ActualHeight),96,96,System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(menu); var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); using(var stream=File.Create(path)) encoder.Save(stream); }
        static void Close(PopupView p) { Call(p,"DisposeSpeech"); p.Hide(); }
        internal static int Run(string folder,Application app) {
            Directory.CreateDirectory(folder); reportPath=Path.Combine(folder,"speech-ui-test.txt"); app.Dispatcher.BeginInvoke(new Action(async delegate {
                try {
                    await Check("preferences defaults legacy roundtrip clamp and connection preservation",async delegate {
                        var s=new Settings { Service="web",Model="deepseek-v4-pro",ApiKey="isolated-test-key" }; Assert((string)Get(s,"SpeechVoice")==""&&(int)Get(s,"SpeechRate")==0,"defaults wrong");
                        string path=Path.Combine(folder,"isolated-settings.json"); File.WriteAllText(path,"{}"); var legacy=Settings.Load(path); Assert((int)Get(legacy,"SpeechRate")==0,"legacy defaults wrong"); Set(s,"SpeechVoice","English test"); Set(s,"SpeechRate",99); s.Save(path); var loaded=Settings.Load(path); Assert((string)Get(loaded,"SpeechVoice")=="English test"&&(int)Get(loaded,"SpeechRate")==5,"roundtrip/clamp wrong"); Assert(loaded.Service==s.Service&&loaded.Model==s.Model&&loaded.ApiKey==s.ApiKey,"connection fields changed"); File.Delete(path); await Task.Delay(1);
                    });
                    await Check("lazy initialization and default source action stop toggle",async delegate {
                        int factories=0; var e=new Engine(); var p=Popup(e); try { Set(p,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { factories++; return e; })); p.Show(); await Task.Delay(80); Assert(factories==0&&e.Reads==0,"autoplay or eager engine"); ((Button)Get(p,"SpeechButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(factories==1&&e.Text=="Raw **source** text."&&e.Voice=="English test","default action did not read source"); Assert((bool)Get(p,"SpeechIsSpeaking"),"UI not playing"); ((Button)Get(p,"SpeechButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Assert(!(bool)Get(p,"SpeechIsSpeaking")&&e.Stops>0,"default second action did not stop"); } finally { Close(p); }
                    });
                    await Check("selected answer takes priority and menu retains selection after focus",async delegate {
                        var e=new Engine(); var p=Popup(e); try { p.SetAnswer("Selected answer words"); p.Show(); await Task.Delay(50); Answer(p).SelectAll(); Call(p,"RequestSpeech","default"); Assert(e.Text=="Selected answer words","selected answer did not take priority"); Call(p,"RequestSpeech","stop"); Call(p,"ShowSpeechMenu"); Answer(p).Selection.Select(Answer(p).Document.ContentEnd,Answer(p).Document.ContentEnd); Menu(p,"selection").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Assert(e.Text=="Selected answer words","menu lost selection snapshot"); ((ContextMenu)Get(p,"SpeechMenu")).IsOpen=false; } finally { Close(p); }
                    });
                    await Check("answer cleaned while source literal and stale completion ignored",async delegate {
                        var e=new Engine(); var p=Popup(e); try { Call(p,"RequestSpeech","answer"); Assert(e.Text.Contains("Answer")&&!e.Text.Contains("x=2")&&!e.Text.Contains("https://")&&!e.Text.Contains("**"),"answer not cleaned"); long old=e.Id; Call(p,"RequestSpeech","source"); e.Complete(old,"failed"); await Task.Delay(30); Assert((bool)Get(p,"SpeechIsSpeaking")&&((TextBlock)Get(p,"SpeechNotice")).Text.Length==0,"stale completion changed UI"); e.Complete(e.Id,null); await Task.Delay(30); Assert(!(bool)Get(p,"SpeechIsSpeaking"),"current completion ignored"); } finally { Close(p); }
                    });
                    await Check("busy disables answer but source streams without being interrupted",async delegate {
                        var e=new Engine(); var p=Popup(e); try { Call(p,"RequestSpeech","answer"); p.SetBusy(true,"working"); Assert(!(bool)Get(p,"SpeechIsSpeaking"),"new request did not stop"); Call(p,"RequestSpeech","answer"); Assert(e.Reads==1,"busy answer read"); Call(p,"RequestSpeech","source"); p.SetAnswer("stream chunk"); Assert((bool)Get(p,"SpeechIsSpeaking"),"stream interrupted source"); p.Show(); Call(p,"ShowSpeechMenu"); Assert(!Menu(p,"answer").IsEnabled&&!Menu(p,"selection").IsEnabled&&Menu(p,"source").IsEnabled,"busy menu gates incorrect"); ((ContextMenu)Get(p,"SpeechMenu")).IsOpen=false; await Task.Delay(1); } finally { Close(p); }
                    });
                    await Check("content changes hide reopen and close release playback",async delegate {
                        var engines=new List<Engine>(); var p=new PopupView(); Set(p,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { var e=new Engine(); engines.Add(e); return e; })); try { p.SetSource("Source"); p.SetAnswer("Answer"); p.Show(); Call(p,"RequestSpeech","answer"); p.SetAnswer("Changed answer"); Assert(!(bool)Get(p,"SpeechIsSpeaking"),"changed answer still playing"); Call(p,"RequestSpeech","source"); p.SetSource("Changed source"); Assert(!(bool)Get(p,"SpeechIsSpeaking"),"changed source still playing"); Call(p,"RequestSpeech","source"); p.Hide(); Assert(engines[0].Disposed&&!(bool)Get(p,"SpeechIsSpeaking"),"hide did not release"); p.Show(); Call(p,"RequestSpeech","source"); Assert(engines.Count==2&&engines[1].Reads==1,"reopen did not recreate"); await Task.Delay(1); } finally { Close(p); } Assert(engines.All(x=>x.Disposed),"dispose leaked engine");
                    });
                    await Check("image-only source and missing voices/math-only report separate notice",async delegate {
                        var e=new Engine(); var p=Popup(e); try { p.SetSource(""); Call(p,"RequestSpeech","source"); Assert(e.Reads==0,"empty source read"); p.SetAnswer("$x^2$ $$y=2$$"); p.SetBusy(false,"translation complete"); Call(p,"RequestSpeech","answer"); Assert(((TextBlock)Get(p,"SpeechNotice")).Text.Length>0&&((TextBlock)Get(p,"status")).Text=="translation complete","speech error replaced translation status"); p.SetSource("中文"); e.Voices.Clear(); e.Voices.Add(new SpeechVoice("English test","en-US")); Call(p,"RequestSpeech","source"); Assert(((TextBlock)Get(p,"SpeechNotice")).Text.Contains("中文"),"missing Chinese voice message absent"); p.Show(); Call(p,"ShowSpeechMenu"); ((ContextMenu)Get(p,"SpeechMenu")).IsOpen=false; await Task.Delay(1); } finally { Close(p); }
                    });
                    await Check("menu exposes voice speed and controller updates preference",async delegate {
                        var s=new Settings { ResidentOrb=false }; var c=new AppController(s,true); try { var e=new Engine(); Set(c.Popup,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { return e; })); c.Popup.SetSource("A lattice repeats by translation."); c.Popup.SetAnswer("点阵通过平移重复。右键朗读可以选择原文、回答、语音与语速。"); c.Popup.Show(); Call(c.Popup,"ShowSpeechMenu"); await Task.Delay(60); CaptureMenu(c.Popup,Path.Combine(folder,"speech-menu-zh.png")); Assert(Menu(c.Popup,"voice").Items.Count==3&&Menu(c.Popup,"rate").Items.Count==3,"voice/rate menu missing"); Menu(c.Popup,"voice").Items.OfType<MenuItem>().First(x=>Equals(x.Tag,"English test")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Menu(c.Popup,"rate").Items.OfType<MenuItem>().First(x=>Equals(x.Tag,"rate--3")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Assert((string)Get(s,"SpeechVoice")=="English test"&&(int)Get(s,"SpeechRate")==-3,"controller preference not updated"); Call(c.Popup,"RequestSpeech","source"); Assert(e.Voice=="English test"&&e.Rate==-3,"preferences ignored"); ((ContextMenu)Get(c.Popup,"SpeechMenu")).IsOpen=false; UiTests.Capture(c.Popup,Path.Combine(folder,"speech-popup-zh.png")); await Task.Delay(1); } finally { c.Dispose(); }
                    });
                    await Check("stale settings dialog preserves newer popup speech preferences",async delegate {
                        string path=Path.Combine(folder,"stale-settings.json"); var s=new Settings { ResidentOrb=false,Service="web",Model="deepseek-v4-pro",ApiKey="isolated-test-key" }; var c=new AppController(s,true,null,null,path); try { Call(c,"OpenSettings"); var window=Get(c,"settingsWindow"); Call(c.Popup,"SetSpeechPreferences","Chinese test",3); var draft=(Settings)Call(window,"Draft"); var save=(Action<Settings>)Get(window,"save"); save(draft); var loaded=Settings.Load(path); Assert((string)Get(loaded,"SpeechVoice")=="Chinese test"&&(int)Get(loaded,"SpeechRate")==3,"stale dialog reset preferences"); Assert(loaded.Service=="web"&&loaded.Model==s.Model&&loaded.ApiKey==s.ApiKey,"stale save changed connection"); await Task.Delay(1); } finally { c.Dispose(); if(File.Exists(path)) File.Delete(path); }
                    });
                    await Check("English compact toolbar labels and menu do not dismiss controller popup",async delegate {
                        ProductLanguage.Interface="en"; var c=new AppController(new Settings { ResidentOrb=false,InterfaceLanguage="en" },true); try { var e=new Engine(); Set(c.Popup,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { return e; })); c.Popup.SetSource("Source"); c.Popup.SetAnswer("Read source, answer or selected text with installed Windows voices."); c.Foreground=delegate { return new IntPtr(42); }; c.Popup.Show(); await Task.Delay(70); var b=(Button)Get(c.Popup,"SpeechButton"); Assert(Convert.ToString(b.Content)=="Read","English read label missing"); Call(c.Popup,"ShowSpeechMenu"); c.Foreground=delegate { return new IntPtr(43); }; c.UpdatePopupVisibility(); c.HandlePopupAction(2,new Point(-10000,-10000)); Assert(c.Popup.IsVisible,"speech menu dismissed popup"); Assert(Convert.ToString(Menu(c.Popup,"source").Header)=="Read source","English source menu missing"); await Task.Delay(60); CaptureMenu(c.Popup,Path.Combine(folder,"speech-menu-en.png")); UiTests.Capture(c.Popup,Path.Combine(folder,"speech-popup-en.png")); ((ContextMenu)Get(c.Popup,"SpeechMenu")).IsOpen=false; var parent=(FrameworkElement)b.Parent; Assert(parent.ActualWidth<=c.Popup.Width-40,"toolbar exceeds compact popup"); } finally { c.Dispose(); ProductLanguage.Interface="zh-CN"; }
                    });
                    await Check("image label is not spoken and image change stops playback",async delegate {
                        var e=new Engine(); var p=Popup(e); try { Call(p,"RequestSpeech","source"); var fixture=ImageFixture(); p.SetSource(fixture.Label); p.SetImage(fixture); Assert(!(bool)Get(p,"SpeechIsSpeaking"),"image did not stop playback"); int reads=e.Reads; Call(p,"RequestSpeech","source"); Assert(e.Reads==reads,"image label spoken"); p.Show(); Call(p,"ShowSpeechMenu"); Assert(!Menu(p,"source").IsEnabled,"image source menu enabled"); ((ContextMenu)Get(p,"SpeechMenu")).IsOpen=false; await Task.Delay(1); } finally { Close(p); }
                    });
                    await Check("changing voice or speed stops playback without autoplay",async delegate {
                        var e=new Engine(); var p=Popup(e); try { Call(p,"RequestSpeech","source"); Call(p,"SetSpeechPreferences","English test",3); Assert(!(bool)Get(p,"SpeechIsSpeaking")&&e.Reads==1,"preference change retained old playback or autoplayed"); await Task.Delay(1); } finally { Close(p); }
                    });
                    await Check("worker completion dispatches safely and new controller request stops speech",async delegate {
                        var s=new Settings { ResidentOrb=false,Service="web" }; var c=new AppController(s,true); var e=new Engine(); try { Set(c.Popup,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { return e; })); c.Popup.SetSource("Source"); Call(c.Popup,"RequestSpeech","source"); long id=e.Id; await Task.Run(delegate { e.Complete(id,null); }); await Task.Delay(25); Assert(!(bool)Get(c.Popup,"SpeechIsSpeaking"),"worker completion did not update UI"); Call(c.Popup,"RequestSpeech","source"); c.WebStreamer=delegate(Settings unused,string input,string mode,List<Dictionary<string,string>> conversation,Action<string> chunk,System.Threading.CancellationToken token) { chunk("Local response"); return Task.FromResult(0); }; await c.AcceptSelection("New source",new Point(600,300)); await c.RequestAsync("translate",null); Assert(!(bool)Get(c.Popup,"SpeechIsSpeaking"),"new request retained speech"); } finally { c.Dispose(); }
                    });
                    await Check("controller disposal releases engine and delayed completion safe",async delegate {
                        var c=new AppController(new Settings { ResidentOrb=false },true); var e=new Engine(); Set(c.Popup,"SpeechEngineFactory",new Func<ISpeechEngine>(delegate { return e; })); c.Popup.SetSource("Source"); Call(c.Popup,"RequestSpeech","source"); long id=e.Id; c.Dispose(); Assert(e.Disposed,"controller disposal leaked"); e.Complete(id,"failed"); await Task.Delay(20); Assert(!(bool)Get(c.Popup,"SpeechIsSpeaking"),"late completion revived disposed reader");
                    });
                } finally { report.AppendLine(string.Format("RESULT {0} passed, {1} failed",pass,fail)); File.WriteAllText(reportPath,report.ToString(),new UTF8Encoding(true)); app.Shutdown(fail==0?0:1); }
            })); return app.Run();
        }
    }
}
