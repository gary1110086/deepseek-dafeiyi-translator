using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
namespace LightTranslate {
    // Presence and filesystem metadata only. Never read or back up credentials.
    internal sealed class WebsiteSessionDiagnostics {
        internal const string Build="session-diagnostics-2";
        internal const string InitialProbe=@"(()=>{if(window.top!==window||location.origin!=='https://chat.deepseek.com')return;try{window.__dafeiyiSessionInitialTokenPresent=Object.prototype.hasOwnProperty.call(localStorage,'userToken');}catch{window.__dafeiyiSessionInitialTokenPresent=null;}})();";
        internal const string PresenceProbe=@"(()=>{if(location.origin!=='https://chat.deepseek.com')return null;try{return {initial:typeof window.__dafeiyiSessionInitialTokenPresent==='boolean'?window.__dafeiyiSessionInitialTokenPresent:null,current:Object.prototype.hasOwnProperty.call(localStorage,'userToken')};}catch{return null;}})()";
        static readonly object sync=new object();
        static readonly HashSet<string> allowed=new HashSet<string>(new[]{"app-start","app-exit","system-shutdown","system-logoff","browser-ready","browser-closed","browser-exit-normal","browser-exit-failed","browser-failed","page-loaded","page-failed","connection-ready","connection-login","connection-verification","connection-network","connection-layout","connection-draft","connection-loading","connection-unknown","connection-runtime","connection-mode","session-saved","session-restored","session-forgotten","session-save-failed"});
        readonly string profile,path;
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        public sealed class Entry {
            public string Utc,Event,Runtime,ProfileCreatedUtc,StorageNewestUtc;
            public ulong SystemUptimeSeconds;
            public bool ProfileExists,CookiesExist;
            public int StorageFiles;
            public long StorageBytes;
            public bool? InitialTokenPresent,CurrentTokenPresent;
            public bool RecoveryCorruptionReported,RecoveryDatabaseCreated,RecoveryLogRecovered,RecoveryIoError,RecoveryLogReadFailed;
            public int RecoveryLogsFound;
            public long RecoveryDroppedBytes;
        }
        internal WebsiteSessionDiagnostics(string profilePath) { profile=profilePath; path=Path.Combine(profile,"dafeiyi-session-diagnostics.jsonl"); }
        static string Runtime(string value) { return value!=null&&value.Length<=48&&Regex.IsMatch(value,@"^\d+(\.\d+){1,5}$")?value:""; }
        static string Date(string value) { DateTimeOffset parsed; return value!=null&&value.Length<=40&&DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out parsed)?parsed.ToUniversalTime().ToString("o"):null; }
        List<Entry> ReadSafe() {
            var records=new List<Entry>();
            try {
                if(!File.Exists(path)||new FileInfo(path).Length>65536) return records;
                var json=new JavaScriptSerializer { MaxJsonLength=4096 };
                foreach(string line in File.ReadLines(path).Take(256)) try {
                    if(line.Length>4096) continue; var entry=json.Deserialize<Entry>(line);
                    if(entry==null||!allowed.Contains(entry.Event??"")) continue;
                    entry.Utc=Date(entry.Utc); if(entry.Utc==null) continue;
                    entry.Runtime=Runtime(entry.Runtime); entry.ProfileCreatedUtc=Date(entry.ProfileCreatedUtc); entry.StorageNewestUtc=Date(entry.StorageNewestUtc);
                    entry.StorageFiles=Math.Max(0,Math.Min(512,entry.StorageFiles)); entry.StorageBytes=Math.Max(0,entry.StorageBytes);
                    entry.RecoveryLogsFound=Math.Max(0,Math.Min(2,entry.RecoveryLogsFound)); entry.RecoveryDroppedBytes=Math.Max(0,entry.RecoveryDroppedBytes);
                    records.Add(entry);
                } catch { }
            } catch { }
            return records.Skip(Math.Max(0,records.Count-64)).ToList();
        }
        internal static void ReadRecovery(string storage,Entry entry) {
            foreach(string name in new[]{"LOG.old","LOG"}) {
                string file=Path.Combine(storage,name); if(!File.Exists(file)) continue;
                entry.RecoveryLogsFound++;
                try {
                    string text;
                    using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                        if(stream.Length>2*1024*1024) { entry.RecoveryLogReadFailed=true; continue; }
                        using(var reader=new StreamReader(stream)) text=reader.ReadToEnd();
                    }
                    // Keep only fixed flags and counts, never raw lines or paths.
                    entry.RecoveryCorruptionReported|=Regex.IsMatch(text,"corruption",RegexOptions.IgnoreCase);
                    entry.RecoveryDatabaseCreated|=Regex.IsMatch(text,"Creating DB",RegexOptions.IgnoreCase);
                    entry.RecoveryLogRecovered|=Regex.IsMatch(text,@"Recovering log #\d+",RegexOptions.IgnoreCase);
                    entry.RecoveryIoError|=Regex.IsMatch(text,"IO error|I/O error|Access is denied|Permission denied",RegexOptions.IgnoreCase);
                    foreach(Match match in Regex.Matches(text,@"dropping\s+(\d{1,12})\s+bytes",RegexOptions.IgnoreCase)) entry.RecoveryDroppedBytes+=long.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture);
                } catch { entry.RecoveryLogReadFailed=true; }
            }
        }
        internal void Record(string eventName,bool? initial,bool? current,string runtime) {
            if(!allowed.Contains(eventName??"")) return;
            lock(sync) try {
                var entry=new Entry { Utc=DateTimeOffset.UtcNow.ToString("o"),Event=eventName,Runtime=Runtime(runtime),InitialTokenPresent=initial,CurrentTokenPresent=current,SystemUptimeSeconds=GetTickCount64()/1000 };
                string root=Path.Combine(profile,"EBWebView"); entry.ProfileExists=Directory.Exists(root);
                if(entry.ProfileExists) entry.ProfileCreatedUtc=Directory.GetCreationTimeUtc(root).ToString("o");
                entry.CookiesExist=File.Exists(Path.Combine(root,"Default","Network","Cookies"));
                string storage=Path.Combine(root,"Default","Local Storage","leveldb");
                if(Directory.Exists(storage)) foreach(string file in Directory.EnumerateFiles(storage).Take(512)) {
                    var info=new FileInfo(file); entry.StorageFiles++; entry.StorageBytes+=info.Length;
                    string timestamp=info.LastWriteTimeUtc.ToString("o"); if(entry.StorageNewestUtc==null||string.CompareOrdinal(timestamp,entry.StorageNewestUtc)>0) entry.StorageNewestUtc=timestamp;
                }
                ReadRecovery(storage,entry);
                var records=ReadSafe(); records.Add(entry); if(records.Count>64) records.RemoveAt(0);
                Directory.CreateDirectory(profile); var json=new JavaScriptSerializer();
                File.WriteAllLines(path,records.Select(x=>json.Serialize(x)),new UTF8Encoding(false));
            } catch { /* Diagnosis must never interfere with login or shutdown. */ }
        }
        internal string Export() { lock(sync) { var json=new JavaScriptSerializer(); return string.Join("\n",ReadSafe().Select(x=>json.Serialize(x))); } }
    }
}
