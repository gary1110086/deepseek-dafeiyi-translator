using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
namespace LightTranslate {
    internal static class WebsiteSessionProcessTests {
        const string Token="fixture-session-process-only";
        static void Assert(bool value,string message) { if(!value) throw new Exception(message); }
        internal static int Worker(string root,string action,Application app) {
            app.Dispatcher.BeginInvoke(new Action(async delegate {
                string fixture=Path.Combine(root,"site"),profile=Path.Combine(root,"browser"),vaultPath=Path.Combine(root,"website-session.dat"); Directory.CreateDirectory(fixture);
                string html=action=="write"?"<script>localStorage.setItem('userToken','"+Token+"')</script><textarea></textarea>":action=="logout"?"<script>localStorage.removeItem('userToken')</script><input type=password>":"<script>window.authAvailable=localStorage.getItem('userToken')==='"+Token+"';if(window.authAvailable)document.write('<textarea></textarea>');</script>";
                File.WriteAllText(Path.Combine(fixture,"index.html"),html);
                File.WriteAllText(Path.Combine(fixture,"sign_in.html"),html);
                var view=new DeepSeekWebView(profile,vaultPath); view.ShowActivated=false; view.ShowInTaskbar=false; view.InitialUrlForTests="https://chat.deepseek.com/index.html";
                view.InitializedForTests=delegate(CoreWebView2 core) { core.SetVirtualHostNameToFolderMapping("chat.deepseek.com",fixture,CoreWebView2HostResourceAccessKind.DenyCors); };
                int code=1;
                var browserExit=new TaskCompletionSource<bool>();
                try {
                    view.Show(); for(int i=0;i<150&&!view.Ready;i++) await Task.Delay(100); Assert(view.Ready,"fixture browser did not initialize");
                    view.Browser.CoreWebView2.Environment.BrowserProcessExited+=delegate { browserExit.TrySetResult(true); };
                    await Task.Delay(1500);
                    string flags=await view.Browser.ExecuteScriptAsync("JSON.stringify({path:location.pathname,complete:document.readyState,editor:!!document.querySelector('textarea'),tokenUsable:localStorage.getItem('userToken')==='fixture-session-process-only',restored:window.__dafeiyiSessionRestored===true})");
                    File.WriteAllText(Path.Combine(root,"fixture-flags-"+action+".txt"),flags);
                    if(action=="logout") { await view.CaptureAuthSessionAsync(true); WebsiteSessionState state; Assert(!new WebsiteSessionVault(profile,vaultPath).TryLoad(out state),"explicit logout on a non-login-named route left a recoverable session"); }
                    else if(action=="write") { await view.CaptureAuthSessionAsync(); WebsiteSessionState state; Assert(new WebsiteSessionVault(profile,vaultPath).TryLoad(out state)&&state.TokenValue==Token,"authenticated fixture was not durably saved"); }
                    else {
                        bool available=await view.Browser.ExecuteScriptAsync("window.authAvailable===true")=="true";
                        Assert(available==(action!="signed-out"),"fresh process did not observe the expected authentication state");
                        if(action=="recover") Assert(await view.Browser.ExecuteScriptAsync("window.__dafeiyiSessionRestored===true")=="true","lost database was not restored before page code");
                        if(action!="signed-out") await view.CaptureAuthSessionAsync();
                    }
                    File.WriteAllText(Path.Combine(root,"worker-"+action+".txt"),"PASS "+action+" (fixture only; no credential values exported)"); code=0;
                } catch(Exception e) { File.WriteAllText(Path.Combine(root,"worker-"+action+".txt"),"FAIL "+e.Message); }
                view.Shutdown(); await Task.WhenAny(browserExit.Task,Task.Delay(10000)); app.Shutdown(code);
            })); return app.Run();
        }
        internal static int Run(string folder) {
            Directory.CreateDirectory(folder); string root=Path.Combine(folder,"isolated-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            var report=new StringBuilder(); int passed=0,failed=0;
            Action<string,Action> check=delegate(string name,Action action) { try { action(); passed++; report.AppendLine("PASS "+name); } catch(Exception e) { failed++; report.AppendLine("FAIL "+name+": "+e.Message); } };
            Action<string> worker=delegate(string action) {
                using(var process=Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"--session-worker \""+root+"\" "+action) { UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden })) {
                    Assert(process.WaitForExit(30000),"fixture worker exceeded time limit"); Assert(process.ExitCode==0,File.Exists(Path.Combine(root,"worker-"+action+".txt"))?File.ReadAllText(Path.Combine(root,"worker-"+action+".txt")):"worker report missing");
                }
            };
            Action loseBrowserDatabase=delegate {
                string storage=Path.Combine(root,"browser","EBWebView","Default","Local Storage","leveldb");
                Assert(Directory.Exists(storage),"fixture database missing before loss simulation");
                Directory.Move(storage,Path.Combine(root,"preserved-database-"+Guid.NewGuid().ToString("N")));
            };
            check("authenticated website session is captured with no password and no remote requests",delegate { worker("write"); });
            check("an independent new browser and host process retains the login",delegate { worker("verify"); });
            check("a recreated browser storage database recovers login before website JavaScript runs",delegate { loseBrowserDatabase(); worker("recover"); });
            check("explicit website logout forgets the encrypted session",delegate { worker("logout"); });
            check("an independent process respects logout",delegate { worker("signed-out"); });
            check("database loss after logout cannot resurrect the signed-out session",delegate { loseBrowserDatabase(); worker("signed-out"); });
            report.AppendLine(string.Format("RESULT {0} passed, {1} failed",passed,failed)); File.WriteAllText(Path.Combine(folder,"session-persistence-test.txt"),report.ToString(),new UTF8Encoding(true)); return failed==0?0:1;
        }
    }
}
