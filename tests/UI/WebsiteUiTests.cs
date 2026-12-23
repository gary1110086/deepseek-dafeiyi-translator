using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
namespace LightTranslate {
 internal static class WebsiteUiTests {
  static void Assert(bool value,string message) { if(!value) throw new Exception(message); }
  internal static int Run(string folder,Application app) {
   Directory.CreateDirectory(folder); app.Dispatcher.BeginInvoke(new Action(async delegate {
    var log=new StringBuilder(); int passed=0,failed=0;
    var browser=new WebView2(); var view=new Window { Content=browser,Width=700,Height=500,ShowActivated=false,ShowInTaskbar=false };
    Func<string,Func<Task>,Task> check=async delegate(string name,Func<Task> action) { try { await action(); passed++; log.AppendLine("PASS "+name); } catch(Exception e) { failed++; log.AppendLine("FAIL "+name+": "+e.Message); } };
    try {
     view.Show(); var fixtureEnvironment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(folder,"website-fixture-profile-"+Guid.NewGuid().ToString("N"))); await browser.EnsureCoreWebView2Async(fixtureEnvironment);
     Func<string,Task> page=async delegate(string body) { browser.NavigateToString("<html><body><style>textarea{width:440px;height:100px}button,[role=button]{display:inline-block;padding:12px}</style>"+body+"</body></html>"); for(int i=0;i<100;i++) { await Task.Delay(30); if(await browser.ExecuteScriptAsync("!!document.querySelector('#fixture')")=="true") return; } throw new Exception("fixture navigation timeout"); };
     await check("English semantic thinking/search controls configure without old CSS",async delegate {
      await page("<section id='fixture'><textarea placeholder='Message'></textarea><button aria-pressed='false' onclick=\"this.setAttribute('aria-pressed',this.getAttribute('aria-pressed')==='true'?'false':'true')\">Thinking</button><button aria-pressed='true' onclick=\"this.setAttribute('aria-pressed','false')\">Search</button><button aria-label='Send message'></button></section>");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.Configure(true))=="true","modern thinking mode rejected");
      Assert(await browser.ExecuteScriptAsync("document.querySelectorAll('button')[0].getAttribute('aria-pressed')==='true'&&document.querySelectorAll('button')[1].getAttribute('aria-pressed')==='false'")=="true","requested thinking/search state not applied");
     });
     await check("ordinary website translation works without optional mode controls",async delegate {
      await page("<section id='fixture'><textarea placeholder='Message'></textarea><button aria-label='Send message'></button></section>");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.Configure(false))=="true","missing optional thinking control blocks ordinary translation");
     });
     await check("contenteditable composer is recognized and filled without touching hidden editor",async delegate {
      await page("<section id='fixture'><textarea hidden></textarea><div contenteditable='true' role='textbox'></div><button aria-label='Send message'></button></section>");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.Editor)=="true","visible contenteditable editor not detected");
      Assert(await browser.ExecuteScriptAsync(ServiceProfile.FillScript("a \"quoted\" question"))=="\"filled\"","fill failed");
      Assert(await browser.ExecuteScriptAsync("document.querySelector('[contenteditable]').innerText==='a \"quoted\" question'&&document.querySelector('textarea').value===''")=="true","wrong editor changed");
     });
     await check("semantic send selects composer button rather than unrelated page control",async delegate {
      await page("<button aria-label='Send message' onclick='window.wrong=true'>Outside composer</button><section id='fixture'><textarea>draft</textarea><button aria-label='Send message' onclick='window.sent=true'></button></section>");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.Send)=="true","semantic send missing");
      Assert(await browser.ExecuteScriptAsync("window.sent===true&&window.wrong!==true")=="true","wrong send button clicked");
     });
     await check("disabled send never clicks and occupied draft stays intact",async delegate {
      await page("<section id='fixture'><textarea>my unsent message</textarea><button disabled aria-label='Send message' onclick='window.sent=true'></button></section>");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.Send)=="false","disabled send accepted");
      Assert(await browser.ExecuteScriptAsync(ServiceProfile.FillScript("replacement"))=="\"occupied\"","personal draft overwritten");
     });
     await check("image attachment carries real PNG bytes and is protected as an unsent draft",async delegate {
      await page("<section id='fixture'><textarea></textarea><input type='file' accept='image/png'><button aria-label='Send message'></button></section>");
      var crop=ImageRequest.Crop(IterationUiTests.Frame(),new Rect(0,0,80,80),"chart","");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachImage(crop))=="\"attached\"","image not attached");
      Assert(await browser.ExecuteScriptAsync("document.querySelector('input').files[0].size==="+crop.Png.Length+"&&document.querySelector('input').files[0].type==='image/png'")=="true","attachment bytes or MIME lost");
      Assert((await browser.ExecuteScriptAsync(WebBridgeScript.Probe)).Contains("\"occupied\":true"),"personal image draft could be discarded");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachImage(crop))=="\"occupied\"","second upload replaced draft");
     });
     await check("cancel never clicks an unlabelled Send button or guesses missing thinking mode",async delegate {
      await page("<section id='fixture'><textarea></textarea><div class='ds-button ds-button--primary ds-button--circle' onclick='window.sent=true'></div></section>");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.Configure(true))=="false","deep mode silently ignored");
      await browser.ExecuteScriptAsync("window.__dafeiyiCapture={armed:true,started:true,done:false,cancel:()=>window.cancelled=true}"); await browser.ExecuteScriptAsync(WebBridgeScript.Stop);
      Assert(await browser.ExecuteScriptAsync("window.cancelled===true&&window.sent!==true")=="true","cancel sent a new question");
     });
     await check("reading batch attaches both original PNG files atomically and waits for explicit upload readiness",async delegate {
      await page("<section id='fixture'><textarea></textarea><input type='file' multiple accept='image/png'><button aria-label='Send message'></button></section>"); var store=new ReadingStore(); var first=ReadingTransportChecks.Png(11); var second=ReadingTransportChecks.Png(72); store.AddImage(first); store.AddText("middle"); store.AddImage(second); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N"));
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"attached\"","batch not attached");
      await browser.ExecuteScriptAsync("window.fixtureBytes=false;(async()=>{const f=document.querySelector('input').files;if(f.length!==2||f[0].name!=="+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(batch.Files[0].Name)+"||f[1].name!=="+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(batch.Files[1].Name)+")return;const b=await Promise.all([...f].map(async x=>btoa(String.fromCharCode(...new Uint8Array(await x.arrayBuffer())))));window.fixtureBytes=b[0]==='"+Convert.ToBase64String(first.Png)+"'&&b[1]==='"+Convert.ToBase64String(second.Png)+"';})()"); for(int i=0;i<100&&await browser.ExecuteScriptAsync("window.fixtureBytes")!="true";i++) await Task.Delay(20); Assert(await browser.ExecuteScriptAsync("window.fixtureBytes")=="true","filename order or original bytes lost");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"pending\"","missing acknowledgement accepted");
      await browser.ExecuteScriptAsync("for(const f of document.querySelector('input').files){const c=document.createElement('div');c.dataset.fileName=f.name;c.dataset.uploadState='uploading';c.innerHTML='<span>'+f.name+'</span><button aria-label=\"Remove attachment\" onclick=\"this.parentElement.remove()\"></button>';document.querySelector('#fixture').append(c);}");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"pending\"","pending upload accepted"); await browser.ExecuteScriptAsync("document.querySelectorAll('[data-file-name]').forEach(c=>c.dataset.uploadState='ready')"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"ready\"","complete batch not acknowledged");
      await browser.ExecuteScriptAsync("document.querySelector('[data-file-name]').dataset.uploadState='error'"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"rejected\"","rejected upload accepted");
     });
     await check("reading batch refuses a nonmultiple input before changing anything",async delegate {
      await page("<section id='fixture'><textarea></textarea><input type='file'><button aria-label='Send message'></button></section>"); var store=new ReadingStore(); store.AddImage(ReadingTransportChecks.Png(10)); store.AddImage(ReadingTransportChecks.Png(70)); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N")); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"multiple\"","nonmultiple entry accepted"); Assert(await browser.ExecuteScriptAsync("document.querySelector('input').files.length===0&&document.querySelector('textarea').value===''")=="true","partial attachment or draft mutation");
     });
     await check("reading upload observer associates fetch acknowledgements with every owned filename and rejects failures",async delegate {
      await page("<section id='fixture'><textarea></textarea><input type='file' multiple><button aria-label='Send message'></button></section>"); var store=new ReadingStore(); store.AddImage(ReadingTransportChecks.Png(51)); store.AddImage(ReadingTransportChecks.Png(81)); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N"));
      await browser.ExecuteScriptAsync("window.fetch=async()=>new Response(JSON.stringify(window.fixtureFail?{code:400,error:'rejected'}:{code:0}),{status:200});"); await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploads.Replace("location.origin!=='https://chat.deepseek.com'||","").Replace(".origin===location.origin",".origin==='https://chat.deepseek.com'")); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"attached\"","setup failed");
      await browser.ExecuteScriptAsync("(()=>{const f=document.querySelector('input').files;const data=new FormData();data.append('file',f[0]);fetch('https://chat.deepseek.com/api/file/upload',{method:'POST',body:data});})()"); await Task.Delay(50); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"pending\"","first-only upload accepted");
      await browser.ExecuteScriptAsync("(()=>{const data=new FormData();data.append('file',document.querySelector('input').files[1]);fetch('https://chat.deepseek.com/api/file/upload',{method:'POST',body:data});})()"); await Task.Delay(50); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"ready\"","two associated uploads not acknowledged");
      await browser.ExecuteScriptAsync("(()=>{window.fixtureOriginalFiles=[...document.querySelector('input').files];const t=new DataTransfer();t.items.add(window.fixtureOriginalFiles[0]);document.querySelector('input').files=t.files;})()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))!="\"ready\"","stale ACK accepted a removed current attachment");
      await browser.ExecuteScriptAsync("(()=>{const t=new DataTransfer();for(const f of window.fixtureOriginalFiles)t.items.add(f);document.querySelector('input').files=t.files;for(let i=0;i<2;i++){const c=document.createElement('div');c.dataset.fileName=window.fixtureOriginalFiles[1].name;c.dataset.uploadState='ready';c.innerText=c.dataset.fileName;document.querySelector('#fixture').append(c);}})()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))!="\"ready\"","duplicate current owned cards accepted");
      await browser.ExecuteScriptAsync("(()=>{document.querySelectorAll('[data-file-name]').forEach(c=>c.remove());const t=new DataTransfer();t.items.add(window.fixtureOriginalFiles[0]);t.items.add(new File(['wrong-size'],window.fixtureOriginalFiles[1].name,{type:'image/png'}));document.querySelector('input').files=t.files;})()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))!="\"ready\"","wrong byte count accepted through old ACK");
      await browser.ExecuteScriptAsync("(()=>{const t=new DataTransfer();for(const f of window.fixtureOriginalFiles)t.items.add(f);document.querySelector('input').files=t.files;})()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"ready\"","restored current full batch not ready");
      await browser.ExecuteScriptAsync("(()=>{window.fixtureFail=true;const data=new FormData();data.append('file',document.querySelector('input').files[1]);fetch('https://chat.deepseek.com/api/file/upload',{method:'POST',body:data});})()"); await Task.Delay(50); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"rejected\"","business upload rejection accepted");
     });
     await check("reading batch protects private text files and attachment cards",async delegate {
      var store=new ReadingStore(); store.AddImage(ReadingTransportChecks.Png(19)); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N"));
      await page("<section id='fixture'><textarea>private draft</textarea><input type='file' multiple><button aria-label='Send message'></button></section>"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"occupied\"","private draft accepted");
      await page("<section id='fixture'><textarea></textarea><input type='file' multiple><div data-file-name='private.png' data-upload-state='ready'>private.png<button aria-label='Remove attachment'></button></div><button aria-label='Send message'></button></section>"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"occupied\"","private chip accepted"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingGuard(null,""))=="\"occupied\"","private card missing in navigation guard");
      await page("<section id='fixture'><textarea></textarea><input type='file' multiple><div class='site-layout-changed'><span>private.png</span><button aria-label='Remove attachment'></button></div><button aria-label='Send message'></button></section>"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingGuard(null,""))=="\"occupied\"","semantic private chip missed after site class changed");
      await page("<section id='fixture'><textarea></textarea><input type='file' multiple><button aria-label='Send message'></button></section>"); await browser.ExecuteScriptAsync("const t=new DataTransfer();t.items.add(new File(['private'],'private.png'));document.querySelector('input').files=t.files;"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"occupied\"","private file accepted");
     });
     await check("reading unnamed sibling blob thumbnails retain exact current ownership after input clears",async delegate {
      await page("<section id='fixture'><div><div id='previews'></div><div><textarea></textarea><input type='file' multiple><button aria-label='Send message'></button></div></div></section>"); var store=new ReadingStore(); store.AddImage(ReadingTransportChecks.Png(55)); store.AddImage(ReadingTransportChecks.Png(85)); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N")); await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploads.Replace("location.origin!=='https://chat.deepseek.com'||","")); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"attached\"","setup failed");
      await browser.ExecuteScriptAsync("(()=>{for(const f of document.querySelector('input').files){const c=document.createElement('div');c.className='ds-animated-size-item';c.setAttribute('role','button');c.onclick=()=>window.fixtureOpened=true;const image=document.createElement('img');image.src=URL.createObjectURL(f);image.width=40;image.height=40;c.append(image);const b=document.createElement('div');b.setAttribute('tabindex','0');b.innerHTML='<svg width=20 height=20><path d=\"M10.6074 4.40278L8.00975 6.99973L10.6074 9.59739L9.59736 10.6074L6.9997 8.00978L4.40274 10.6074L3.3927 9.59739L5.98966 6.99973L3.3927 4.40278L4.40274 3.39273L6.9997 5.98969L9.59736 3.39273L10.6074 4.40278Z\"></path></svg>';b.onclick=e=>{e.stopPropagation();c.remove();};c.append(b);const loading=document.createElement('div');loading.className='ds-loading';loading.style.display='none';c.append(loading);document.querySelector('#previews').append(c);window.__dafeiyiReadingUploads.acks[f.name]=true;}document.querySelector('input').value='';})()"); await Task.Delay(50); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))=="\"ready\"","current unnamed sibling thumbnails not recognized or hidden spinner blocks");
      await browser.ExecuteScriptAsync("document.querySelector('.ds-animated-size-item').remove()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))!="\"ready\"","removed thumbnail accepted through historical ACK");
      await browser.ExecuteScriptAsync("document.querySelector('#previews').append(document.querySelector('.ds-animated-size-item').cloneNode(true))"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch))!="\"ready\"","duplicate thumbnail accepted");
      await browser.ExecuteScriptAsync("document.querySelector('#previews').lastElementChild.remove()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.CleanupReadingImages(batch))=="\"clean\"","owned unnamed thumbnail cleanup failed"); Assert(await browser.ExecuteScriptAsync("window.fixtureOpened!==true")=="true","cleanup clicked image-open card");
      await browser.ExecuteScriptAsync("(()=>{const c=document.createElement('div');c.className='ds-animated-size-item';const i=document.createElement('img');i.src=URL.createObjectURL(new File(['private'],'private.png',{type:'image/png'}));i.width=40;i.height=40;c.append(i);const b=document.createElement('button');b.setAttribute('aria-label','Remove attachment');c.append(b);document.querySelector('#previews').append(c);})()"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingGuard(null,""))=="\"occupied\"","unowned private blob thumbnail missed"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.CleanupReadingImages(batch))=="\"clean\"","private thumbnail blocked own cleanup"); Assert(await browser.ExecuteScriptAsync("document.querySelectorAll('#previews img').length===1")=="true","private thumbnail removed");
     });
     await check("reading cancellation removes only owned unsent files and cards and detects lingering ones",async delegate {
      await page("<section id='fixture'><textarea></textarea><input type='file' multiple><button aria-label='Send message'></button></section>"); var store=new ReadingStore(); store.AddImage(ReadingTransportChecks.Png(13)); store.AddImage(ReadingTransportChecks.Png(77)); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N")); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"attached\"","setup failed"); await browser.ExecuteScriptAsync("for(const f of document.querySelector('input').files){const c=document.createElement('div');c.dataset.fileName=f.name;c.dataset.uploadState='ready';c.innerHTML='<span>'+f.name+'</span><button aria-label=\"Remove attachment\" onclick=\"this.parentElement.remove()\"></button>';document.querySelector('#fixture').append(c);}const t=new DataTransfer();for(const f of document.querySelector('input').files)t.items.add(f);t.items.add(new File(['private'],'private.png'));document.querySelector('input').files=t.files;document.querySelector('textarea').value='private-after-cancel';"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.CleanupReadingImages(batch))=="\"clean\"","owned batch cleanup failed"); Assert(await browser.ExecuteScriptAsync("document.querySelectorAll('[data-file-name]').length===0&&document.querySelector('input').files.length===1&&document.querySelector('input').files[0].name==='private.png'&&document.querySelector('textarea').value==='private-after-cancel'")=="true","cleanup modified private draft");
      await browser.ExecuteScriptAsync("const c=document.createElement('div');c.dataset.fileName="+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(batch.Files[0].Name)+";c.innerText=c.dataset.fileName;document.querySelector('#fixture').append(c)"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.CleanupReadingImages(batch))=="\"lingering\"","unremovable own card ignored");
     });
     await check("reading same-image private data URL cannot inherit an owned filename or cleanup permission",async delegate {
      await page("<section id='fixture'><div><div id='previews'></div><div><textarea></textarea><input type='file' multiple><button aria-label='Send message'></button></div></div></section>"); var store=new ReadingStore(); store.AddImage(ReadingTransportChecks.Png(93)); var batch=new ReadingImageBatch(store.Snapshot(),Guid.NewGuid().ToString("N")); await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploads.Replace("location.origin!=='https://chat.deepseek.com'||","")); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))=="\"attached\"","setup failed");
      await browser.ExecuteScriptAsync("(()=>{window.fixtureOwnedFile=document.querySelector('input').files[0];const r=new FileReader();r.onload=()=>window.fixtureOwnedDataUrl=r.result;r.readAsDataURL(window.fixtureOwnedFile);document.querySelector('input').value='';})()"); for(int i=0;i<100&&await browser.ExecuteScriptAsync("!!window.fixtureOwnedDataUrl")!="true";i++) await Task.Delay(20); Assert(await browser.ExecuteScriptAsync("!!window.fixtureOwnedDataUrl")=="true","owned FileReader did not finish");
      await browser.ExecuteScriptAsync("(()=>{const r=new FileReader();r.onload=()=>{window.fixturePrivateDataUrl=r.result;const c=document.createElement('div');c.className='ds-animated-size-item';const image=document.createElement('img');image.src=r.result;image.width=40;image.height=40;c.append(image);const b=document.createElement('button');b.setAttribute('aria-label','Remove attachment');b.onclick=()=>c.remove();c.append(b);document.querySelector('#previews').append(c);};r.readAsDataURL(new File([window.fixtureOwnedFile],'private-same-image.png',{type:'image/png'}));})()"); for(int i=0;i<100&&await browser.ExecuteScriptAsync("!!window.fixturePrivateDataUrl")!="true";i++) await Task.Delay(20); await Task.Delay(20); Assert(await browser.ExecuteScriptAsync("window.fixturePrivateDataUrl===window.fixtureOwnedDataUrl")=="true","fixture did not reproduce identical data URL alias");
      Assert(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingGuard(batch,""))=="\"occupied\"","same private PNG inherited owned data URL identity"); Assert(await browser.ExecuteScriptAsync(WebBridgeScript.CleanupReadingImages(batch))=="\"clean\"","private same-image card blocked own cleanup"); Assert(await browser.ExecuteScriptAsync("document.querySelectorAll('#previews img').length===1")=="true","cleanup removed private data URL card");
     });
     await check("cancel aborts only the website HTTP request armed by this app",async delegate {
      await page("<section id='fixture'><textarea></textarea><button aria-label='Send message'></button></section>");
      await browser.ExecuteScriptAsync("window.fetch=async function(url,options){window.attachedSignal=!!options?.signal;return new Response(new ReadableStream({start(c){if(options?.signal)options.signal.addEventListener('abort',()=>{window.aborted=true;c.error(Error('aborted'));});}}));}");
      // Fixture origin differs; production match remains restricted to the DeepSeek origin.
      await browser.ExecuteScriptAsync(WebBridgeScript.Capture.Replace("location.origin!=='https://chat.deepseek.com'||","").Replace("u.origin===location.origin","u.origin==='https://chat.deepseek.com'"));
      await browser.ExecuteScriptAsync("window.__dafeiyiCapture.armed=true;fetch('https://chat.deepseek.com/unrelated')"); Assert(await browser.ExecuteScriptAsync("window.attachedSignal===false&&window.__dafeiyiCapture.armed===true")=="true","unrelated request intercepted");
      await browser.ExecuteScriptAsync("fetch('https://chat.deepseek.com/api/v0/chat/completion')"); await Task.Delay(50); await browser.ExecuteScriptAsync(WebBridgeScript.Stop); Assert(await browser.ExecuteScriptAsync("window.aborted===true&&window.__dafeiyiCapture.done===true")=="true","cancel only stopped display, not app's HTTP request");
     });
     await check("session presence probe cannot read an unrelated origin",async delegate {
      await page("<section id='fixture'><textarea></textarea></section>");
      await browser.ExecuteScriptAsync("localStorage.setItem('userToken','fixture-private-value')");
      Assert(await browser.ExecuteScriptAsync(WebsiteSessionDiagnostics.PresenceProbe)=="null","session presence crossed the website origin boundary");
     });
     await check("session diagnostics distinguish stored login from a website clearing it without exposing values",async delegate {
      string fixture=Path.Combine(folder,"session-site"); Directory.CreateDirectory(fixture);
      File.WriteAllText(Path.Combine(fixture,"index.html"),"<!doctype html><script>localStorage.setItem('userToken','fixture-private-value')</script><textarea></textarea>");
      browser.CoreWebView2.SetVirtualHostNameToFolderMapping("chat.deepseek.com",fixture,CoreWebView2HostResourceAccessKind.DenyCors);
      string id=await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebsiteSessionDiagnostics.InitialProbe);
      Func<Task> navigate=async delegate {
       var loaded=new TaskCompletionSource<bool>(); EventHandler<CoreWebView2NavigationCompletedEventArgs> handler=delegate(object s,CoreWebView2NavigationCompletedEventArgs e){loaded.TrySetResult(e.IsSuccess);};
       browser.NavigationCompleted+=handler;
       try { browser.Source=new Uri("https://chat.deepseek.com/index.html?fixture="+Guid.NewGuid().ToString("N")); Assert(await Task.WhenAny(loaded.Task,Task.Delay(10000))==loaded.Task&&await loaded.Task,"local diagnostic site failed to load"); }
       finally { browser.NavigationCompleted-=handler; }
      };
      try {
       await navigate(); string state=await browser.ExecuteScriptAsync(WebsiteSessionDiagnostics.PresenceProbe);
       Assert(state.Contains("\"initial\":false")&&state.Contains("\"current\":true")&&!state.Contains("fixture-private-value"),"presence probe failed to capture initial and current state privately");
       File.WriteAllText(Path.Combine(fixture,"index.html"),"<!doctype html><script>localStorage.removeItem('userToken')</script><textarea></textarea>");
       await navigate(); state=await browser.ExecuteScriptAsync(WebsiteSessionDiagnostics.PresenceProbe);
       Assert(state.Contains("\"initial\":true")&&state.Contains("\"current\":false")&&!state.Contains("fixture-private-value"),"website-side removal cannot be distinguished from missing disk data");
      } finally { browser.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(id); browser.CoreWebView2.ClearVirtualHostNameToFolderMapping("chat.deepseek.com"); }
     });
    } catch(Exception e) { failed++; log.AppendLine("FAIL setup: "+e.Message); }
    finally { view.Close(); browser.Dispose(); log.AppendLine(string.Format("RESULT {0} passed, {1} failed",passed,failed)); File.WriteAllText(Path.Combine(folder,"website-ui-test.txt"),log.ToString(),new UTF8Encoding(true)); app.Shutdown(failed==0?0:1); }
   })); return app.Run();
  }
 }
}
