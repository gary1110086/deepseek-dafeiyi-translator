using System;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Collections.Generic;
namespace LightTranslate {
    internal static class SessionDiagnosticChecks {
        static void Assert(bool value,string message) { if(!value) throw new Exception(message); }
        internal static void Run(Action<string,Action> check) {
            check("session diagnostics retain database creation and recovery loss without exporting log contents",delegate {
                string folder=Path.Combine(Path.GetTempPath(),"DaFeiYi-recovery-"+Guid.NewGuid().ToString("N"));
                string storage=Path.Combine(folder,"EBWebView","Default","Local Storage","leveldb"); Directory.CreateDirectory(storage);
                string log=Path.Combine(storage,"LOG");
                File.WriteAllText(log,"Recovering log #3\n000003.log: dropping 4731 bytes; Corruption: checksum mismatch\nfixture-private-token C:\\Private\\Account\n");
                var trace=new WebsiteSessionDiagnostics(folder); trace.Record("app-start",null,null,"");
                string exported=trace.Export();
                Assert(exported.Contains("\"RecoveryCorruptionReported\":true")&&exported.Contains("\"RecoveryDroppedBytes\":4731")&&exported.Contains("\"RecoveryLogRecovered\":true"),"database recovery loss is absent from diagnostics");
                Assert(!exported.Contains("fixture-private-token")&&!exported.Contains("C:\\Private")&&!exported.Contains("Recovering log #3"),"raw database logs leaked");
                File.WriteAllText(log,"Creating DB C:\\Private\\Account since it was missing.\n"); trace.Record("browser-ready",null,null,"154.0.4258.62");
                var records=new JavaScriptSerializer().Deserialize<WebsiteSessionDiagnostics.Entry[]>("["+trace.Export().Replace("\n",",")+"]");
                string last=new JavaScriptSerializer().Serialize(records[records.Length-1]);
                Assert(last.Contains("\"RecoveryDatabaseCreated\":true")&&last.Contains("\"RecoveryDroppedBytes\":0"),"new database creation cannot be distinguished from recovery");
            });
            check("session diagnostics preserve only approved metadata across restarts",delegate {
                var type=typeof(Settings).Assembly.GetType("LightTranslate.WebsiteSessionDiagnostics");
                Assert(type!=null,"privacy-safe session diagnostics are missing");
                string folder=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-diagnostics-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
                object trace=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{folder},null);
                var record=type.GetMethod("Record",BindingFlags.Instance|BindingFlags.NonPublic);
                record.Invoke(trace,new object[]{"app-start",null,null,"154.0.4258.62"});
                record.Invoke(trace,new object[]{"page-loaded",true,false,"154.0.4258.62"});
                record.Invoke(trace,new object[]{"connection-login",true,false,"154.0.4258.62"});
                string exported=(string)type.GetMethod("Export",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(trace,null);
                Assert(exported.Contains("app-start")&&exported.Contains("page-loaded")&&exported.Contains("connection-login")&&exported.Contains("\"InitialTokenPresent\":true")&&exported.Contains("\"CurrentTokenPresent\":false"),"lost before/after authentication presence");
                Assert(!exported.Contains(folder)&&!exported.Contains(Environment.UserName),"diagnostics exposed a user path or account");
                object reopened=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{folder},null);
                Assert((string)type.GetMethod("Export",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(reopened,null)==exported,"diagnostics lost restart evidence");
            });
            check("session diagnostics reject secret-bearing labels and redact malformed logs",delegate {
                var type=typeof(Settings).Assembly.GetType("LightTranslate.WebsiteSessionDiagnostics"); Assert(type!=null,"session diagnostics missing");
                string folder=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-redaction-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
                object trace=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{folder},null);
                string secret="sk-do-not-export-private-token";
                type.GetMethod("Record",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(trace,new object[]{secret,null,null,secret});
                string path=Path.Combine(folder,"dafeiyi-session-diagnostics.jsonl");
                File.AppendAllText(path,"{\"Utc\":\""+DateTimeOffset.UtcNow.ToString("o")+"\",\"Event\":\"app-start\",\"Runtime\":\""+secret+"\",\"Password\":\""+secret+"\"}\n"+secret+"\n");
                string exported=(string)type.GetMethod("Export",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(trace,null);
                Assert(!exported.Contains(secret)&&!exported.Contains("Password"),"untrusted log content leaked into export");
            });
            check("session diagnostic retention is bounded and does not alter profile data",delegate {
                var type=typeof(Settings).Assembly.GetType("LightTranslate.WebsiteSessionDiagnostics"); Assert(type!=null,"session diagnostics missing");
                string folder=Path.Combine(Path.GetTempPath(),"DaFeiYi-session-retention-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
                string storage=Path.Combine(folder,"EBWebView","Default","Local Storage","leveldb"); Directory.CreateDirectory(storage);
                string marker=Path.Combine(storage,"fixture.log"); File.WriteAllText(marker,"private account data must stay untouched");
                object trace=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{folder},null);
                var record=type.GetMethod("Record",BindingFlags.Instance|BindingFlags.NonPublic);
                for(int i=0;i<120;i++) record.Invoke(trace,new object[]{"connection-ready",null,true,"154.0.4258.62"});
                string path=Path.Combine(folder,"dafeiyi-session-diagnostics.jsonl");
                Assert(File.ReadAllLines(path).Length<=64&&new FileInfo(path).Length<65536,"diagnostic log grows without bound");
                Assert(File.ReadAllText(marker)=="private account data must stay untouched","diagnostics changed the website profile");
                Assert(!File.ReadAllText(path).Contains("private account data"),"diagnostics exported storage contents");
            });
            check("session diagnostics tolerate inaccessible storage without interrupting the app",delegate {
                var type=typeof(Settings).Assembly.GetType("LightTranslate.WebsiteSessionDiagnostics"); Assert(type!=null,"session diagnostics missing");
                string blocker=Path.GetTempFileName();
                object trace=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{blocker},null);
                type.GetMethod("Record",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(trace,new object[]{"app-start",null,null,""});
                Assert((string)type.GetMethod("Export",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(trace,null)=="","diagnostic write failure escaped or returned unrelated data");
            });
        }
    }
}
