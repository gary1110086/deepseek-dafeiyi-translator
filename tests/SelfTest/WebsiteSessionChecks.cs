using System;
using System.IO;
using System.Text;
namespace LightTranslate {
    internal static class WebsiteSessionChecks {
        static void Assert(bool value,string message) { if(!value) throw new Exception(message); }
        internal static void Run(Action<string,Action> check) {
            check("session recovery requires browser database loss and never embeds a secret for an intact database",delegate {
                var state=new WebsiteSessionState { TokenValue="fixture-only-session",DatabaseStamp="database-one" };
                Assert(!WebsiteSessionRecovery.NeedsRecovery(state,"database-one",false)&&WebsiteSessionRecovery.NeedsRecovery(state,"database-two",false)&&!WebsiteSessionRecovery.NeedsRecovery(state,"unreadable",true),"recovery crossed the local data loss boundary");
                Assert(!WebsiteSessionRecovery.RestoreScript(state,false).Contains(state.TokenValue),"intact browser unnecessarily received a saved credential");
            });
            check("website login survives a new process vault instance without plaintext credentials",delegate {
                string root=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-vault-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                string path=Path.Combine(root,"website-session.dat"),profile=Path.Combine(root,"browser");
                var vault=new WebsiteSessionVault(profile,path); string token="fixture-session-value-only";
                Assert(vault.Save(token,"database-one"),"authenticated session was not durably saved");
                Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(token),"session was stored as plaintext");
                WebsiteSessionState state; Assert(new WebsiteSessionVault(profile,path).TryLoad(out state)&&state.TokenValue==token&&state.DatabaseStamp=="database-one","new vault instance lost the session");
                Assert(!new WebsiteSessionVault(Path.Combine(root,"different-browser"),path).TryLoad(out state),"session crossed browser profile boundary");
                Assert(!vault.Save("null","database-one")&&!vault.Save("undefined","database-one")&&!vault.Save("","database-one"),"anonymous login marker was saved");
                Assert(vault.TryLoad(out state)&&state.TokenValue==token,"invalid anonymous state erased the valid session");
            });
            check("website logout removes both encrypted session generations",delegate {
                string root=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-logout-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); string path=Path.Combine(root,"website-session.dat");
                var vault=new WebsiteSessionVault(Path.Combine(root,"browser"),path); Assert(vault.Save("fixture-first-session","database-one")&&vault.Save("fixture-next-session","database-one"),"rotation failed");
                Assert(File.Exists(path+".bak"),"last known good encrypted generation was not retained"); Assert(vault.Forget(),"logout session removal failed");
                WebsiteSessionState state; Assert(!File.Exists(path)&&!File.Exists(path+".bak")&&!vault.TryLoad(out state),"logout could resurrect an old session");
            });
            check("corrupt session primary recovers from its encrypted generation without changing files",delegate {
                string root=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-backup-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); string path=Path.Combine(root,"website-session.dat");
                var vault=new WebsiteSessionVault(Path.Combine(root,"browser"),path); vault.Save("fixture-first-session","database-one"); vault.Save("fixture-next-session","database-one"); File.WriteAllText(path,"damaged fixture");
                WebsiteSessionState state; Assert(vault.TryLoad(out state)&&state.TokenValue=="fixture-first-session","encrypted fallback was unavailable"); Assert(File.ReadAllText(path)=="damaged fixture","read attempted an unrequested repair");
            });
            check("session write failure preserves the prior encrypted session",delegate {
                string root=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-locked-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); string path=Path.Combine(root,"website-session.dat");
                var vault=new WebsiteSessionVault(Path.Combine(root,"browser"),path); Assert(vault.Save("fixture-first-session","database-one"),"initial save failed");
                using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)) Assert(!vault.Save("fixture-next-session","database-one"),"locked session overwrite was treated as success");
                WebsiteSessionState state; Assert(vault.TryLoad(out state)&&state.TokenValue=="fixture-first-session","failed write destroyed prior session");
            });
        }
    }
}
