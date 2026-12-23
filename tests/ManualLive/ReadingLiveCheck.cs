using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 // Opt-in local canary: generated shapes only, never user selections or screenshots.
 internal static class ReadingLiveCheck {
  static ImageRequest Shape(bool circle) {
   var v=new DrawingVisual(); using(var d=v.RenderOpen()) { d.DrawRectangle(Brushes.White,null,new Rect(0,0,180,140)); if(circle) d.DrawEllipse(Brushes.Red,null,new Point(90,70),40,40); else d.DrawRectangle(Brushes.Blue,null,new Rect(50,30,80,80)); }
   var bitmap=new RenderTargetBitmap(180,140,96,96,PixelFormats.Pbgra32); bitmap.Render(v); return ReadingImageImport.BitmapImage(bitmap);
  }
  internal static int Run(string folder,Application app) {
   Directory.CreateDirectory(folder); bool created;
   using(var singleton=new Mutex(true,"Local\\LightTranslate.Desktop.v1",out created)) {
    if(!created) { File.WriteAllText(Path.Combine(folder,"live-reading.txt"),"FAIL: close the existing app before this explicit canary.\n"); return 1; }
    app.Dispatcher.BeginInvoke(new Action(async delegate {
     var web=new DeepSeekWebView(); var answer=new StringBuilder(); int exit=1; string error=null;
     try {
      var store=new ReadingStore(); store.AddText("discarded fixture"); store.AddImage(Shape(true)); store.AddImage(Shape(false)); store.Remove("M1"); store.AddText("请对比材料 M2 和 M3 的图形形状与颜色。只依据图片，不猜测。");
      var settings=Settings.Load(Settings.DefaultPath).Copy(); settings.Service="web"; settings.Thinking=false; settings.TargetLanguage="zh-CN"; settings.Image=null; settings.ReadingContext=store.Snapshot();
      using(var cancellation=new CancellationTokenSource(TimeSpan.FromSeconds(115))) await web.StreamAsync(settings,"分别说明 M2 与 M3 的颜色及形状。", "reading",null,delta=>answer.Append(delta),cancellation.Token);
      string result=answer.ToString();
      if(!result.Contains("红")||!result.Contains("圆")||!result.Contains("蓝")||!(result.Contains("方")||result.Contains("矩形"))||!result.Contains("M2")||!result.Contains("M3")) throw new Exception("The two generated image shapes and stable material IDs were not both identified.");
      store.Complete("分别说明 M2 与 M3 的颜色及形状。",result); settings.ReadingContext=store.Snapshot(); answer.Clear();
      using(var cancellation=new CancellationTokenSource(TimeSpan.FromSeconds(115))) await web.StreamAsync(settings,"结合上一轮，简短对比 M2 与 M3 的形状与颜色。", "reading",null,delta=>answer.Append(delta),cancellation.Token);
      if(!answer.ToString().Contains("M2")||!answer.ToString().Contains("M3")) throw new Exception("The subsequent question did not retain stable material references.");
      File.WriteAllText(Path.Combine(folder,"live-reading.txt"),"PASS: official website recognized both generated PNGs (M2 red circle, M3 blue square), then completed a second question with the same materials and saved turn. No personal screenshot or stored reading material used.\n",new UTF8Encoding(true)); exit=0;
     } catch(Exception e) { error=e.Message; }
     if(error!=null) {
      File.WriteAllText(Path.Combine(folder,"live-reading.txt"),"FAIL: "+error+"\n",new UTF8Encoding(true));
      if(web.Ready) try {
       // Structure and owned-file readiness only. No page text, login storage, URLs or credentials.
       string meta=await web.Browser.ExecuteScriptAsync(WebBridgeScript.Composer+WebBridgeScript.ReadingAttachments+@"const u=window.__dafeiyiReadingUploads,names=u?u.files.map(f=>f.Name):[],leaves=[...document.querySelectorAll('body *')].filter(e=>e.children.length===0&&names.some(n=>(e.textContent||'').includes(n)));return {inputs:[...document.querySelectorAll('input[type=file]')].map(i=>({multiple:i.multiple,count:i.files.length})),editor:!!editor(),owned:u?u.files.map(f=>({name:f.Name,acked:!!u.acks[f.Name],error:!!u.errors[f.Name]})):[],cards:cards().map(c=>({tag:c.tagName,classes:c.className,owned:/^dafeiyi-[a-f0-9]{32}-M\d+\.png$/.test(fileName(c)),state:c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'',busy:pending(c),ready:acknowledged(c),removable:!!remove(c)})),ancestors:leaves.slice(0,8).map(e=>{const a=[];for(let n=e,i=0;n&&i<6;n=n.parentElement,i++)a.push({tag:n.tagName,classes:typeof n.className==='string'?n.className:'',attributes:[...n.attributes].map(x=>x.name),buttons:[...n.querySelectorAll('button,[role=button]')].slice(0,8).map(b=>({tag:b.tagName,classes:typeof b.className==='string'?b.className:'',aria:b.getAttribute('aria-label')||'',title:b.getAttribute('title')||''}))});return a;})};})()");
       File.WriteAllText(Path.Combine(folder,"live-structure.json"),meta,new UTF8Encoding(false));
       string imageMeta=await web.Browser.ExecuteScriptAsync(WebBridgeScript.Composer+WebBridgeScript.ReadingAttachments+@"const root=attachmentRoot();return {root:root?{tag:root.tagName,classes:root.className}:null,images:root?[...root.querySelectorAll('img')].slice(0,12).map(e=>{const a=[];for(let n=e,i=0;n&&i<5;n=n.parentElement,i++)a.push({tag:n.tagName,classes:typeof n.className==='string'?n.className:'',attributes:[...n.attributes].map(x=>x.name),role:n.getAttribute('role')||'',buttons:[...n.querySelectorAll('button,[role=button],.ds-icon-button')].slice(0,6).map(b=>({tag:b.tagName,classes:typeof b.className==='string'?b.className:'',aria:b.getAttribute('aria-label')||'',title:b.getAttribute('title')||''}))});return {sourceKind:(e.getAttribute('src')||'').split(':')[0],width:e.width,height:e.height,ancestors:a};}):[]};})()");
       File.WriteAllText(Path.Combine(folder,"live-image-structure.json"),imageMeta,new UTF8Encoding(false));
       string fullMeta=await web.Browser.ExecuteScriptAsync(WebBridgeScript.Composer+@"const info=e=>({tag:e.tagName,classes:typeof e.className==='string'?e.className:'',role:e.getAttribute('role')||'',attributes:[...e.attributes].map(a=>a.name),images:e.querySelectorAll('img').length,files:e.querySelectorAll('input[type=file]').length});const chain=e=>{const a=[];for(let n=e,i=0;n&&i<8;n=n.parentElement,i++)a.push(info(n));return a;};return {editorParents:editor()?chain(editor()):[],images:[...document.querySelectorAll('img')].filter(visible).slice(0,20).map(e=>({kind:(e.getAttribute('src')||'').split(':')[0],parents:chain(e)})),backgrounds:[...document.querySelectorAll('[style]')].filter(e=>visible(e)&&getComputedStyle(e).backgroundImage.includes('url(')).slice(0,12).map(e=>({kind:getComputedStyle(e).backgroundImage.includes('blob:')?'blob':getComputedStyle(e).backgroundImage.includes('data:')?'data':'remote',parents:chain(e)}))};})()");
       File.WriteAllText(Path.Combine(folder,"live-global-structure.json"),fullMeta,new UTF8Encoding(false));
       string controlMeta=await web.Browser.ExecuteScriptAsync(@"(()=>{return [...document.querySelectorAll('.ds-animated-size-item')].filter(c=>c.querySelector('img[src^=""blob:""]')).slice(0,4).map(c=>[...c.querySelectorAll('*')].slice(0,32).map(e=>({tag:e.tagName,classes:typeof e.className==='string'?e.className:'',role:e.getAttribute('role')||'',aria:e.getAttribute('aria-label')||'',title:e.getAttribute('title')||'',attributes:[...e.attributes].map(a=>a.name),path:e.tagName.toLowerCase()==='path'?e.getAttribute('d')||'':''})));})()");
       File.WriteAllText(Path.Combine(folder,"live-control-structure.json"),controlMeta,new UTF8Encoding(false));
      } catch { }
     }
     try { await web.CaptureAuthSessionAsync(true); await Task.Delay(1000); } catch { } web.Shutdown(); app.Shutdown(exit);
    })); return app.Run();
   }
  }
 }
}
