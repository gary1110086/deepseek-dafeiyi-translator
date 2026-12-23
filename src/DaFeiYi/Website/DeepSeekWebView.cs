using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
namespace LightTranslate {
    // The website is a session host. Normal answers are displayed by PopupView.
    public sealed class DeepSeekWebView:Window {
        readonly WebView2 browser=new WebView2(); readonly TextBlock status;
        readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
        Task initialization; bool closed,shutdown; string draft="",initializationError="";
        Task pendingCleanup=Task.FromResult(true);
        ReadingImageBatch pendingReadingCleanup;
        WebsiteSessionDiagnostics sessionDiagnostics;
        readonly string userDataPath,sessionFile;
        WebsiteSessionVault sessionVault;
        readonly DispatcherTimer sessionTimer=new DispatcherTimer();
        bool sessionPolling,sessionSaved,hasSavedSession; int loginObservations;
        Task sessionCapture;
        string lastSavedToken="",lastSavedStamp="";
        string restoreScriptId="";
        internal Action<CoreWebView2> InitializedForTests;
        internal string InitialUrlForTests;
        internal WebsiteState Connection=new WebsiteState("unknown","尚未检查官网登录状态。");
        internal event Action<WebsiteState> ConnectionChanged;
        internal void SetConnection(WebsiteState value) { if(value.Ready&&sessionSaved) value=new WebsiteState(value.Code,"官网已连接 · 登录已在本机加密保存。"); if(sessionDiagnostics!=null&&Connection.Code!=value.Code) sessionDiagnostics.Record("connection-"+value.Code,null,null,""); Connection=value; if(!closed) { status.Text=value.Message; status.Foreground=Ui.Brush(value.Ready?"#8CD3DF":"#AEBFD3"); } if(ConnectionChanged!=null) ConnectionChanged(value); }
        internal bool Ready { get { return browser.CoreWebView2!=null; } }
        internal string DraftText { get { return draft; } }
        internal WebView2 Browser { get { return browser; } }
        internal static string ProfilePath { get { return Path.Combine(Path.GetDirectoryName(Settings.DefaultPath),"DeepSeekWebProfile"); } }
        public DeepSeekWebView():this(ProfilePath,Path.Combine(Path.GetDirectoryName(Settings.DefaultPath),"website-session.dat")) { }
        internal DeepSeekWebView(string profile,string sessionPath) {
            userDataPath=Path.GetFullPath(profile); sessionFile=Path.GetFullPath(sessionPath);
            Title=ProductLanguage.T("大肥译 · 官网账号管理"); Width=900; Height=720; MinWidth=640; MinHeight=480; WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResize; Background=Ui.Brush("#101E32");
            var root=new Grid { Margin=new Thickness(12) }; root.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            var title=new DockPanel { Background=Brushes.Transparent,Margin=new Thickness(2,0,2,12) };
            var back=Ui.Button("完成登录 · 返回浮窗",async delegate { if((await CheckConnectionAsync()).Ready) Hide(); },true); DockPanel.SetDock(back,Dock.Right); title.Children.Add(back);
            var close=Ui.Button("×",Hide,false); DockPanel.SetDock(close,Dock.Right); title.Children.Add(close);
            var brand=new StackPanel { Orientation=Orientation.Horizontal }; brand.Children.Add(WhaleTheme.Portrait(32)); var words=new StackPanel { Margin=new Thickness(10,0,0,0) }; words.Children.Add(Ui.Text(ProductLanguage.T("DeepSeek 官网账号"),16,"#DEE8F4")); words.Children.Add(Ui.Text(ProductLanguage.T("在这里登录；翻译、解释和追问仍显示在大肥译浮窗"),11,"#AEBFD3")); brand.Children.Add(words); title.Children.Add(brand);
            title.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) { if(!Ui.Interactive(e.OriginalSource as DependencyObject,title)) try { DragMove(); } catch(InvalidOperationException) { } }; Ui.Row(root,title,0);
            browser.DefaultBackgroundColor=System.Drawing.Color.FromArgb(255,16,30,50); Ui.Row(root,browser,1);
            var footer=new StackPanel(); status=Ui.Text(ProductLanguage.T("首次使用请登录官网，完成后检查连接并返回浮窗。"),11,"#AEBFD3"); status.Margin=new Thickness(2,10,2,8); footer.Children.Add(status);
            footer.Children.Add(Ui.Text(ProductLanguage.T("官网登录会话由 Windows 在本机加密保存，重开或本地浏览器资料丢失时恢复；不保存密码。"),11,"#AEBFD3"));
            var actions=new StackPanel { Orientation=Orientation.Horizontal }; actions.Children.Add(Ui.Button("检查连接",async delegate { await CheckConnectionAsync(); },true)); var refresh=Ui.Button("刷新官网",async delegate { await RefreshAsync(); },false); refresh.Margin=new Thickness(8,0,0,0); actions.Children.Add(refresh);
            var diagnosis=Ui.Button("导出连接诊断",ExportDiagnostics,false); diagnosis.Margin=new Thickness(8,0,0,0); actions.Children.Add(diagnosis); footer.Children.Add(actions); Ui.Row(root,footer,2); Content=root;
            Loaded+=async delegate { await EnsureInitialized(); };
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(!shutdown) { e.Cancel=true; Hide(); } };
            sessionTimer.Interval=TimeSpan.FromSeconds(1); sessionTimer.Tick+=async delegate { await CaptureAuthSessionAsync(); };
            Closed+=delegate { closed=true; sessionTimer.Stop(); lastSavedToken=""; if(sessionDiagnostics!=null) sessionDiagnostics.Record("browser-closed",null,null,""); browser.Dispose(); };
        }
        public void Prepare(string question) { draft=question??""; }
        internal void Shutdown() { shutdown=true; Close(); }
        Task EnsureInitialized() { if(initialization==null) initialization=Initialize(); return initialization; }
        async Task Initialize() {
            try {
                var environment=await CoreWebView2Environment.CreateAsync(null,userDataPath);
                if(closed) return; await browser.EnsureCoreWebView2Async(environment); if(closed) return;
                sessionDiagnostics=new WebsiteSessionDiagnostics(environment.UserDataFolder);
                string runtime=environment.BrowserVersionString;
                sessionDiagnostics.Record("browser-ready",null,null,runtime);
                var diagnostics=sessionDiagnostics;
                environment.BrowserProcessExited+=delegate(object sender,CoreWebView2BrowserProcessExitedEventArgs e) { diagnostics.Record(e.BrowserProcessExitKind==CoreWebView2BrowserProcessExitKind.Normal?"browser-exit-normal":"browser-exit-failed",null,null,runtime); };
                browser.CoreWebView2.ProcessFailed+=delegate { diagnostics.Record("browser-failed",null,null,runtime); };
                browser.CoreWebView2.Settings.IsWebMessageEnabled=false;
                browser.CoreWebView2.Settings.AreHostObjectsAllowed=false;
                await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebsiteSessionDiagnostics.InitialProbe);
                sessionVault=new WebsiteSessionVault(environment.UserDataFolder,sessionFile);
                WebsiteSessionState saved; hasSavedSession=sessionVault.TryLoad(out saved);
                var recovery=new WebsiteSessionDiagnostics.Entry(); WebsiteSessionDiagnostics.ReadRecovery(Path.Combine(environment.UserDataFolder,"EBWebView","Default","Local Storage","leveldb"),recovery);
                bool restore=WebsiteSessionRecovery.NeedsRecovery(saved,WebsiteSessionVault.DatabaseStamp(environment.UserDataFolder),recovery.RecoveryCorruptionReported);
                restoreScriptId=await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebsiteSessionRecovery.RestoreScript(saved,restore));
                await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebBridgeScript.Capture);
                await browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebBridgeScript.ReadingUploads);
                browser.CoreWebView2.PermissionRequested+=delegate(object sender,CoreWebView2PermissionRequestedEventArgs e) { e.State=CoreWebView2PermissionState.Deny; };
                browser.CoreWebView2.NewWindowRequested+=delegate(object sender,CoreWebView2NewWindowRequestedEventArgs e) { e.Handled=true; Uri uri; if(Uri.TryCreate(e.Uri,UriKind.Absolute,out uri)&&uri.Scheme=="https") Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute=true }); };
                browser.CoreWebView2.NavigationStarting+=delegate(object sender,CoreWebView2NavigationStartingEventArgs e) { Uri uri; if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out uri)||uri.Scheme!="https") e.Cancel=true; };
                browser.CoreWebView2.NavigationCompleted+=async delegate(object sender,CoreWebView2NavigationCompletedEventArgs e) {
                    if(!closed) SetConnection(new WebsiteState(e.IsSuccess?"loading":"network",e.IsSuccess?"页面已加载，完成登录后点击「检查连接」。":"官网加载失败（"+e.WebErrorStatus+"），请检查网络后刷新。"));
                    await CaptureSessionPresence(e.IsSuccess?"page-loaded":"page-failed");
                    if(!closed&&e.IsSuccess&&ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)&&restoreScriptId.Length>0) { browser.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(restoreScriptId); restoreScriptId=""; }
                };
                if(InitializedForTests!=null) InitializedForTests(browser.CoreWebView2);
                browser.Source=new Uri(InitialUrlForTests??"https://chat.deepseek.com/");
                sessionTimer.Start();
            } catch(Exception) { initializationError="官网连接未能启动，请检查 Edge WebView2 Runtime。"; if(!closed) status.Text=initializationError; }
        }
        internal Task CaptureAuthSessionAsync(bool shuttingDown=false) {
            if(sessionCapture!=null&&!sessionCapture.IsCompleted) return sessionCapture;
            return sessionCapture=CaptureAuthSessionCore(shuttingDown);
        }
        async Task CaptureAuthSessionCore(bool shuttingDown) {
            if(closed||sessionPolling||!Ready||sessionVault==null||!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) return;
            sessionPolling=true;
            try {
                var state=new JavaScriptSerializer().DeserializeObject(await browser.ExecuteScriptAsync(WebsiteSessionRecovery.Probe)) as Dictionary<string,object>;
                if(state==null||closed) return;
                bool ready=state.ContainsKey("ready")&&object.Equals(state["ready"],true);
                string token=state.ContainsKey("token")?state["token"] as string:null;
                if(ready&&WebsiteSessionVault.ValidToken(token)) {
                    loginObservations=0; string stamp=WebsiteSessionVault.DatabaseStamp(browser.CoreWebView2.Environment.UserDataFolder);
                    if(lastSavedToken!=token||lastSavedStamp!=stamp||!sessionSaved) {
                        if(!sessionVault.Save(token,stamp)) { sessionSaved=false; sessionDiagnostics.Record("session-save-failed",null,null,""); return; }
                        lastSavedToken=token; lastSavedStamp=stamp; sessionSaved=hasSavedSession=true;
                        StartupReceipt.Write(true);
                        sessionDiagnostics.Record(object.Equals(state["restored"],true)?"session-restored":"session-saved",null,true,"");
                    }
                    await browser.ExecuteScriptAsync(WebsiteSessionRecovery.MarkSaved);
                } else if(hasSavedSession&&object.Equals(state["login"],true)&&object.Equals(state["complete"],true)) {
                    if((++loginObservations>=3||shuttingDown)&&sessionVault.Forget()) {
                        lastSavedToken=""; lastSavedStamp=""; hasSavedSession=sessionSaved=false;
                        StartupReceipt.Write(false);
                        await browser.ExecuteScriptAsync(WebsiteSessionRecovery.MarkSignedOut);
                        sessionDiagnostics.Record("session-forgotten",null,false,"");
                    }
                } else loginObservations=0;
            } catch { /* Never display or log credential-bearing JavaScript data. */ }
            finally { sessionPolling=false; }
        }
        async Task CaptureSessionPresence(string eventName) {
            try {
                if(closed||sessionDiagnostics==null||!Ready||!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) return;
                var state=new JavaScriptSerializer().DeserializeObject(await browser.ExecuteScriptAsync(WebsiteSessionDiagnostics.PresenceProbe)) as Dictionary<string,object>;
                if(state==null||closed) return;
                sessionDiagnostics.Record(eventName,state.ContainsKey("initial")?state["initial"] as bool?:null,state.ContainsKey("current")?state["current"] as bool?:null,browser.CoreWebView2.Environment.BrowserVersionString);
            } catch { }
        }
        async Task EnsureHost() {
            if(!Ready&&!IsVisible) { ShowActivated=false; ShowInTaskbar=false; Opacity=0; Show(); Hide(); Opacity=1; ShowActivated=true; ShowInTaskbar=true; }
            await EnsureInitialized();
        }
        internal async Task<WebsiteState> CheckConnectionAsync() {
            try {
                await pendingCleanup; SetConnection(new WebsiteState("loading","正在检查官网连接…")); await EnsureHost();
                if(initializationError.Length>0) { SetConnection(new WebsiteState("runtime",initializationError)); return Connection; }
                for(int i=0;i<65&&!closed;i++) {
                    if(browser.Source!=null&&ServiceProfile.IsChat(browser.Source.AbsoluteUri)) {
                        var data=new JavaScriptSerializer().DeserializeObject(await browser.ExecuteScriptAsync(WebBridgeScript.Probe)) as Dictionary<string,object>;
                        var found=WebsiteState.From(data); if(found.Code!="loading") { await CaptureAuthSessionAsync(); SetConnection(found); await CaptureSessionPresence("connection-"+found.Code); return Connection; }
                    }
                    await Task.Delay(150);
                }
                SetConnection(new WebsiteState("loading","官网尚未就绪，请在页面完成登录或验证，再检查连接。"));
            } catch(Exception) { SetConnection(new WebsiteState("network","连接检查未完成，请刷新官网并检查网络。")); }
            return Connection;
        }
        internal async Task RefreshAsync() {
            if(closed) return;
            try { await pendingCleanup;
            // Never clear the profile, cookies, or a user's unsent draft.
            if(Ready&&ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) {
                var state=new JavaScriptSerializer().DeserializeObject(await browser.ExecuteScriptAsync(WebBridgeScript.Probe)) as Dictionary<string,object>;
                if(WebsiteState.From(state).Code=="draft") { SetConnection(WebsiteState.From(state)); return; }
            }
            if(!Ready) { initialization=null; initializationError=""; await EnsureHost(); } else browser.CoreWebView2.Navigate("https://chat.deepseek.com/");
            await CheckConnectionAsync();
            } catch(Exception) { SetConnection(new WebsiteState("network","官网刷新未完成，请检查网络后再试。")); }
        }
        void ExportDiagnostics() {
            var dialog=new Microsoft.Win32.SaveFileDialog { FileName="DaFeiYi-connection.txt",Filter="Text|*.txt" };
            if(dialog.ShowDialog(this)!=true) return;
            try { File.WriteAllText(dialog.FileName,"DaFeiYi "+ProductLanguage.Version+"\nSession diagnostics: "+WebsiteSessionDiagnostics.Build+"\nConnection: "+Connection.Code+"\nWebView2: "+(Ready?browser.CoreWebView2.Environment.BrowserVersionString:"unavailable")+"\nWebsite: https://chat.deepseek.com\nNo account, cookie values, tokens, API keys, selected text, paths or chat content included. Presence flags do not establish token validity.\n\n"+(sessionDiagnostics??new WebsiteSessionDiagnostics(ProfilePath)).Export()); status.Text="诊断已保存，不含账号、Cookie、API Key 或聊天内容。"; } catch(Exception) { status.Text="诊断文件未能保存，请选择可写入的位置。"; }
        }
        internal async Task<string> FillDraft() {
            if(closed||!Ready||!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) return "unavailable";
            if(string.IsNullOrWhiteSpace(draft)) return "empty";
            return await browser.ExecuteScriptAsync(ServiceProfile.FillScript(draft));
        }
        internal async Task StreamAsync(Settings settings,string input,string mode,List<Dictionary<string,string>> conversation,Action<string> chunk,CancellationToken cancellation) {
            await gate.WaitAsync(cancellation);
            bool ownsRequest=false,filled=false,attachedImage=false; string id="",prompt="",imageName=settings.Image==null?"":"dafeiyi-"+settings.Image.Hash.Substring(0,12)+".png";
            ReadingImageBatch batch=null;
            try {
                await pendingCleanup; cancellation.ThrowIfCancellationRequested();
                if(pendingReadingCleanup!=null) { await CleanupReadingAsync(pendingReadingCleanup); if(pendingReadingCleanup!=null) throw new InvalidOperationException("上次阅读附件尚未清理，请打开官网移除对应附件后重试。"); }
                if(settings.ReadingContext!=null) { ReadingTransport.Validate(settings.ReadingContext,input); id=Guid.NewGuid().ToString("N"); batch=new ReadingImageBatch(settings.ReadingContext,id); prompt=ServiceProfile.WebPrompt(settings,input,mode,conversation,batch); imageName=""; }
                if(closed) throw new InvalidOperationException("官网连接已关闭，请重试。");
                await EnsureHost(); cancellation.ThrowIfCancellationRequested();
                if(initializationError.Length>0) throw new InvalidOperationException(initializationError);
                if(IsVisible) throw new InvalidOperationException("请先完成官网登录，点击「返回肥鱼浮窗」，再重试。");
                if(batch!=null&&ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) await RequireReadingClear(null,"");
                if(ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)&&WebsiteState.From(new JavaScriptSerializer().DeserializeObject(await browser.ExecuteScriptAsync(WebBridgeScript.Probe)) as Dictionary<string,object>).Code=="draft") {
                    ShowAccount(); throw new InvalidOperationException("官网输入框中还有未发送的文字，已为你保留。请先处理后再试。");
                }
                bool navigated=false; EventHandler<CoreWebView2NavigationCompletedEventArgs> completed=delegate(object sender,CoreWebView2NavigationCompletedEventArgs e) { if(e.IsSuccess) navigated=true; };
                browser.CoreWebView2.NavigationCompleted+=completed;
                try {
                    browser.CoreWebView2.Navigate("https://chat.deepseek.com/");
                    for(int i=0;i<160&&!navigated;i++) await Task.Delay(125,cancellation);
                } finally { browser.CoreWebView2.NavigationCompleted-=completed; }
                if(!navigated) throw new InvalidOperationException("官网加载超时，请检查网络后重试。");
                if(batch!=null) await RequireReadingClear(null,"");
                bool editor=false;
                for(int i=0;i<160;i++) {
                    cancellation.ThrowIfCancellationRequested(); if(closed) throw new OperationCanceledException();
                    await Task.Delay(125,cancellation);
                    if(browser.Source!=null&&ServiceProfile.IsChat(browser.Source.AbsoluteUri)) {
                        if(browser.Source.AbsolutePath.Contains("sign_in")) { ShowAccount(); throw new InvalidOperationException("需要登录 DeepSeek 官网。登录后返回浮窗并重试。"); }
                        if(await browser.ExecuteScriptAsync(WebBridgeScript.Editor)=="true"&&await browser.ExecuteScriptAsync("!!window.__dafeiyiCapture")=="true") { editor=true; break; }
                    }
                }
                if(!editor) { ShowAccount(); throw new InvalidOperationException("官网未就绪，请在账号窗口完成登录或验证后重试。"); }
                if(batch!=null) await RequireReadingClear(null,"");
                await CaptureAuthSessionAsync();
                if(batch!=null) await RequireReadingClear(null,"");
                if(await browser.ExecuteScriptAsync(WebBridgeScript.Configure(settings.Thinking))!="true") { SetConnection(new WebsiteState("mode","此官网页面暂未提供可切换的深度思考。可关闭深度思考后重试，或打开官网检查模式。")); throw new InvalidOperationException(Connection.Message); }
                if(batch!=null&&batch.Files.Count>0) {
                    await RequireReadingClear(null,""); attachedImage=true;
                    if(await browser.ExecuteScriptAsync(WebBridgeScript.AttachReadingImages(batch))!="\"attached\"") throw new InvalidOperationException("官网无法一次加入全部阅读图片；请检查多图入口或待发送附件。材料已保留。");
                    bool uploaded=false;
                    for(int attempt=0;attempt<160;attempt++) { cancellation.ThrowIfCancellationRequested(); await RequireReadingClear(batch,""); string state=await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch)); if(state=="\"ready\"") { uploaded=true; break; } if(state=="\"rejected\"") throw new InvalidOperationException("官网拒绝了阅读图片上传；本次问题未发送，材料已保留。"); if(state=="\"occupied\"") throw new InvalidOperationException("官网出现其他待发送材料，本次问题未发送。"); await Task.Delay(150,cancellation); }
                    if(!uploaded) throw new InvalidOperationException("官网无法确认全部阅读图片已上传完成；本次问题未发送，材料已保留。");
                } else if(batch==null&&settings.Image!=null) {
                    string attached=await browser.ExecuteScriptAsync(WebBridgeScript.AttachImage(settings.Image));
                    if(attached!="\"attached\"") throw new InvalidOperationException("官网图片入口不可用或已有待发送附件。请打开官网检查；框选图片已保留，可重试。不会自动切换 API。");
                    attachedImage=true; await Task.Delay(650,cancellation);
                    for(int attempt=0;attempt<100&&await browser.ExecuteScriptAsync(WebBridgeScript.UploadPending)=="true";attempt++) await Task.Delay(150,cancellation);
                    if(await browser.ExecuteScriptAsync(WebBridgeScript.UploadPending)=="true") throw new TimeoutException("官网图片仍在上传，请检查网络并重试。");
                }
                if(batch==null) prompt=ServiceProfile.WebPrompt(settings,input,mode,conversation); else await RequireReadingClear(batch,""); Prepare(prompt);
                if(await FillDraft()!="\"filled\"") throw new InvalidOperationException("官网输入框暂时不可用，原有文字已保留，请稍后重试。");
                filled=true;
                await Task.Delay(150,cancellation);
                if(id.Length==0) id=Guid.NewGuid().ToString("N");
                await browser.ExecuteScriptAsync("window.__dafeiyiCapture={id:'"+id+"',armed:true,started:false,body:'',done:false,status:0};"); ownsRequest=true;
                bool sent=false; for(int attempt=0;attempt<30;attempt++) { cancellation.ThrowIfCancellationRequested(); if(batch!=null) { await RequireReadingClear(batch,prompt); if(batch.Files.Count>0&&await browser.ExecuteScriptAsync(WebBridgeScript.ReadingUploadState(batch,prompt))!="\"ready\"") throw new InvalidOperationException("阅读附件尚未全部上传成功，本次问题未发送。"); } if(await browser.ExecuteScriptAsync(WebBridgeScript.Send)=="true") { sent=true; break; } await Task.Delay(100,cancellation); }
                if(!sent) { SetConnection(new WebsiteState("layout","官网发送按钮暂时不可用。请检查连接或刷新；选中文字已保留。")); throw new InvalidOperationException(Connection.Message); }
                var decoder=new WebAnswerStream(); int read=0; string emitted=""; var watch=Stopwatch.StartNew();
                var json=new JavaScriptSerializer { MaxJsonLength=2*1024*1024 };
                while(watch.Elapsed.TotalSeconds<(settings.Thinking?180:90)) {
                    await Task.Delay(120,cancellation); if(closed) throw new OperationCanceledException();
                    if(!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) throw new InvalidOperationException("官网连接已跳转，请重新登录后重试。");
                    var state=json.DeserializeObject(await browser.ExecuteScriptAsync(WebBridgeScript.State)) as Dictionary<string,object>;
                    if(state==null||!state.ContainsKey("id")||Convert.ToString(state["id"])!=id) throw new InvalidOperationException("官网页面已切换，请重试；未使用旧对话回答。");
                    string body=Convert.ToString(state["body"]); if(body.Length<read) throw new InvalidOperationException("官网响应已重置，请重试。");
                    if(body.Length>read) { decoder.Feed(body.Substring(read)); read=body.Length; }
                    string answer=decoder.Answer;
                    if(answer.Length>200000) throw new InvalidOperationException("回答太长，请分段处理。");
                    if(!answer.StartsWith(emitted,StringComparison.Ordinal)) throw new InvalidOperationException("官网修改了已返回的回答，请重试以取得完整内容。");
                    if(answer.Length>emitted.Length) { chunk(answer.Substring(emitted.Length)); emitted=answer; }
                    if(decoder.Error.Length>0) throw new InvalidOperationException(decoder.Error);
                    if(Convert.ToBoolean(state["done"])) {
                        if(Convert.ToString(state["error"]).Length>0||Convert.ToInt32(state["status"])!=200) { ShowAccount(); throw new InvalidOperationException("官网连接中断或请求被拒绝，请在账号窗口查看验证、网络或额度提示。"); }
                        if(!decoder.Finished||string.IsNullOrWhiteSpace(emitted)) throw new InvalidOperationException("官网未返回完整回答，请重试；未保存为完成结果。");
                        ownsRequest=false; SetConnection(new WebsiteState("ready","官网连接正常，回答已返回肥鱼浮窗。")); return;
                    }
                    if(!Convert.ToBoolean(state["started"])&&watch.Elapsed.TotalSeconds>12) { ShowAccount(); throw new InvalidOperationException("官网未开始生成，请在账号窗口完成验证后重试。"); }
                }
                throw new TimeoutException("官网回答等待超时，请缩短内容或关闭深度思考后重试。");
            } finally {
                if(ownsRequest||filled||attachedImage) pendingCleanup=CleanupRequestAsync(id,prompt,ownsRequest,imageName,batch!=null&&attachedImage?batch:null);
                gate.Release();
            }
        }
        async Task CleanupRequestAsync(string id,string prompt,bool stop,string imageName,ReadingImageBatch batch) {
            await CleanupAsync(id,prompt,stop,imageName);
            if(batch!=null) await CleanupReadingAsync(batch);
        }
        async Task RequireReadingClear(ReadingImageBatch batch,string prompt) {
            if(closed||!Ready||!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) throw new InvalidOperationException("官网页面已切换，请重新检查连接。");
            if(await browser.ExecuteScriptAsync(WebBridgeScript.ReadingGuard(batch,prompt))!="\"clear\"") throw new InvalidOperationException("官网还有其他待发送文字或附件，已为你保留。请先处理后重试。");
        }
        async Task CleanupReadingAsync(ReadingImageBatch batch) {
            pendingReadingCleanup=batch;
            if(closed||!Ready||!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) return;
            try { for(int i=0;i<8;i++) { if(await browser.ExecuteScriptAsync(WebBridgeScript.CleanupReadingImages(batch))=="\"clean\"") { pendingReadingCleanup=null; return; } await Task.Delay(100); } }
            catch(Exception) { /* The next request retries cleanup and refuses lingering owned files. */ }
        }
        async Task CleanupAsync(string id,string prompt,bool stop,string imageName="") {
            if(closed||!Ready||!ServiceProfile.IsChat(browser.Source==null?"":browser.Source.AbsoluteUri)) return;
            try {
                if(imageName.Length>0) await browser.ExecuteScriptAsync("(()=>{const name="+new JavaScriptSerializer().Serialize(imageName)+";for(const i of document.querySelectorAll('input[type=file]'))if(i.files.length===1&&i.files[0].name===name){i.value='';i.dispatchEvent(new Event('change',{bubbles:true}));}})()");
                if(stop&&id.Length>0) await browser.ExecuteScriptAsync("if(window.__dafeiyiCapture?.id==='"+id+"'){"+WebBridgeScript.Stop+"}");
                await browser.ExecuteScriptAsync(WebBridgeScript.Composer+"const e=editor();if(e&&(e.value||e.innerText)==="+new JavaScriptSerializer().Serialize(prompt)+"){if(e.tagName==='TEXTAREA')Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(e,'');else e.textContent='';e.dispatchEvent(new Event('input',{bubbles:true}));}return true;})()");
            } catch(Exception) { }
        }
        void ShowAccount() { if(!IsVisible) Show(); WindowState=WindowState.Normal; Activate(); }
    }
}
