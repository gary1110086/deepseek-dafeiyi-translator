using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LightTranslate {
    internal static class WebsiteBrowser {
        internal static ProcessStartInfo StartInfo() {
            string chrome = null;
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine }) {
                using (var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe")) {
                    var path = key == null ? null : key.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) { chrome = path; break; }
                }
            }
            if (chrome == null) foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }) {
                string p = Path.Combine(root, @"Google\Chrome\Application\chrome.exe"); if (File.Exists(p)) { chrome = p; break; }
            }
            return chrome == null ? new ProcessStartInfo("https://chat.deepseek.com/") { UseShellExecute = true } : new ProcessStartInfo(chrome, "https://chat.deepseek.com/") { UseShellExecute = true };
        }
        internal static void Open() { Process.Start(StartInfo()); }
    }

    internal sealed class WebsiteState {
        internal string Code, Message;
        internal bool Ready { get { return Code == "ready"; } }
        internal WebsiteState(string code, string message) { Code = code; Message = message; }
        internal static WebsiteState From(Dictionary<string, object> data) {
            if (data == null) return new WebsiteState("loading", "官网正在加载，请稍后检查连接。");
            Func<string, bool> yes = key => data.ContainsKey(key) && Convert.ToBoolean(data[key]);
            if (yes("login")) return new WebsiteState("login", "需要登录或重新验证。完成后点击「检查连接」。");
            if (!yes("editor")) return new WebsiteState("loading", "页面尚未就绪，请完成验证或刷新官网。");
            if (yes("occupied")) return new WebsiteState("draft", "官网有未发送的文字，已为你保留；请先发送或清空。");
            if (!yes("send")) return new WebsiteState("layout", "未找到发送控件，请刷新后重试；可导出不含个人内容的诊断。");
            return new WebsiteState("ready", "官网页面已就绪。返回浮窗即可翻译、解释和追问。");
        }
    }

    internal sealed class WebsiteSessionState { public string TokenValue, DatabaseStamp; }
    internal sealed class WebsiteSessionVault {
        readonly string path; readonly byte[] entropy;
        internal WebsiteSessionVault(string profile, string path) {
            this.path = Path.GetFullPath(path);
            entropy = LocalStore.Sha256Bytes("DaFeiYi website session v1|https://chat.deepseek.com|" + Path.GetFullPath(profile).TrimEnd('\\').ToUpperInvariant());
        }
        internal static bool ValidToken(string token) { return !string.IsNullOrWhiteSpace(token) && token.Length <= 65536 && token.Trim() != "null" && token.Trim() != "undefined" && token.Trim() != "false"; }
        internal bool Save(string token, string stamp) {
            if (!ValidToken(token) || string.IsNullOrEmpty(stamp) || stamp.Length > 128) return false;
            try {
                byte[] plain = Encoding.UTF8.GetBytes(LocalStore.Json().Serialize(new WebsiteSessionState { TokenValue = token, DatabaseStamp = stamp }));
                byte[] cipher; try { cipher = LocalStore.Protect(plain, entropy); } finally { Array.Clear(plain, 0, plain.Length); }
                LocalStore.WriteAtomic(path, cipher, path + ".bak", true);
                return true;
            } catch { return false; }
        }
        internal bool TryLoad(out WebsiteSessionState state) {
            state = null;
            foreach (string candidate in new[] { path, path + ".bak" }) try {
                if (!File.Exists(candidate)) continue;
                byte[] plain = LocalStore.UnprotectFile(candidate, 131072, entropy);
                WebsiteSessionState loaded; try { loaded = LocalStore.Json().Deserialize<WebsiteSessionState>(Encoding.UTF8.GetString(plain)); } finally { Array.Clear(plain, 0, plain.Length); }
                if (loaded != null && ValidToken(loaded.TokenValue) && !string.IsNullOrEmpty(loaded.DatabaseStamp) && loaded.DatabaseStamp.Length <= 128) { state = loaded; return true; }
            } catch { }
            return false;
        }
        internal bool Forget() { try { foreach (string c in new[] { path, path + ".bak" }) if (File.Exists(c)) File.Delete(c); return true; } catch { return false; } }
        internal static string DatabaseStamp(string profile) {
            try { string f = Path.Combine(profile, "EBWebView", "Default", "Local Storage", "leveldb", "CURRENT"); return File.Exists(f) ? File.GetCreationTimeUtc(f).Ticks.ToString(CultureInfo.InvariantCulture) : "missing"; } catch { return "unreadable"; }
        }
    }

    internal static class WebsiteSessionRecovery {
        internal const string Marker = "__dafeiyi_kept_session";
        internal static bool NeedsRecovery(WebsiteSessionState state, string stamp, bool corruption) { return state != null && stamp != "unreadable" && (corruption || stamp != state.DatabaseStamp); }
        internal static string RestoreScript(WebsiteSessionState state, bool allow) {
            string token = allow && state != null ? LocalStore.Json().Serialize(state.TokenValue) : "null";
            return @"(()=>{if(window.top!==window||location.origin!=='https://chat.deepseek.com')return;try{const good=v=>typeof v==='string'&&v.trim().length>0&&!['null','undefined','false'].includes(v.trim());const marker=localStorage.getItem('__dafeiyi_kept_session');const saved=" + token + @";window.__dafeiyiSessionRestored=false;if(marker===null&&!good(localStorage.getItem('userToken'))&&good(saved)){localStorage.setItem('userToken',saved);localStorage.setItem('__dafeiyi_kept_session','1');window.__dafeiyiSessionRestored=true;}}catch{window.__dafeiyiSessionRestoreFailed=true;}})();";
        }
        internal static readonly string Probe = WebBridgeScript.Composer + @"if(location.origin!=='https://chat.deepseek.com'||window.top!==window)return null;try{const login=/sign[_-]?in|login/.test(location.pathname)||[...document.querySelectorAll('input[type=password]')].some(visible);const ready=!!editor()&&!login;const token=localStorage.getItem('userToken');const usable=typeof token==='string'&&token.trim().length>0&&!['null','undefined','false'].includes(token.trim());return {ready,login,complete:document.readyState==='complete',token:ready&&usable?token:null,marker:localStorage.getItem('__dafeiyi_kept_session'),restored:window.__dafeiyiSessionRestored===true};}catch{return null;}})()";
        internal const string MarkSaved = "(()=>{if(location.origin==='https://chat.deepseek.com'&&window.top===window)try{localStorage.setItem('__dafeiyi_kept_session','1');}catch{}})()";
        internal const string MarkSignedOut = "(()=>{if(location.origin==='https://chat.deepseek.com'&&window.top===window)try{localStorage.setItem('__dafeiyi_kept_session','signed-out');}catch{}})()";
    }

    internal sealed class WebsiteSessionDiagnostics {
        internal const string Build = "session-diagnostics-2";
        internal const string InitialProbe = @"(()=>{if(window.top!==window||location.origin!=='https://chat.deepseek.com')return;try{window.__dafeiyiSessionInitialTokenPresent=Object.prototype.hasOwnProperty.call(localStorage,'userToken');}catch{window.__dafeiyiSessionInitialTokenPresent=null;}})();";
        internal const string PresenceProbe = @"(()=>{if(location.origin!=='https://chat.deepseek.com')return null;try{return {initial:typeof window.__dafeiyiSessionInitialTokenPresent==='boolean'?window.__dafeiyiSessionInitialTokenPresent:null,current:Object.prototype.hasOwnProperty.call(localStorage,'userToken')};}catch{return null;}})()";
        static readonly object sync = new object();
        static readonly HashSet<string> allowed = new HashSet<string>(new[] { "app-start", "app-exit", "system-shutdown", "system-logoff", "browser-ready", "browser-closed", "browser-exit-normal", "browser-exit-failed", "browser-failed", "page-loaded", "page-failed", "connection-ready", "connection-login", "connection-verification", "connection-network", "connection-layout", "connection-draft", "connection-loading", "connection-unknown", "connection-runtime", "connection-mode", "session-saved", "session-restored", "session-forgotten", "session-save-failed" });
        readonly string profile, path;
        public sealed class Entry {
            public string Utc, Event, Runtime, ProfileCreatedUtc, StorageNewestUtc;
            public ulong SystemUptimeSeconds;
            public bool ProfileExists, CookiesExist;
            public int StorageFiles; public long StorageBytes;
            public bool? InitialTokenPresent, CurrentTokenPresent;
            public bool RecoveryCorruptionReported, RecoveryDatabaseCreated, RecoveryLogRecovered, RecoveryIoError, RecoveryLogReadFailed;
            public int RecoveryLogsFound; public long RecoveryDroppedBytes;
        }
        internal WebsiteSessionDiagnostics(string profilePath) { profile = profilePath; path = Path.Combine(profile, "dafeiyi-session-diagnostics.jsonl"); }
        static string Runtime(string v) { return v != null && v.Length <= 48 && Regex.IsMatch(v, @"^\d+(\.\d+){1,5}$") ? v : ""; }
        static string Date(string v) { DateTimeOffset p; return v != null && v.Length <= 40 && DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out p) ? p.ToUniversalTime().ToString("o") : null; }
        List<Entry> ReadSafe() {
            var records = new List<Entry>();
            try {
                if (!File.Exists(path) || new FileInfo(path).Length > 65536) return records;
                var json = LocalStore.Json(4096);
                foreach (string line in File.ReadLines(path).Take(256)) try {
                    if (line.Length > 4096) continue; var e = json.Deserialize<Entry>(line);
                    if (e == null || !allowed.Contains(e.Event ?? "")) continue;
                    e.Utc = Date(e.Utc); if (e.Utc == null) continue;
                    e.Runtime = Runtime(e.Runtime); e.ProfileCreatedUtc = Date(e.ProfileCreatedUtc); e.StorageNewestUtc = Date(e.StorageNewestUtc);
                    e.StorageFiles = LocalStore.Clamp(e.StorageFiles, 0, 512); e.StorageBytes = Math.Max(0, e.StorageBytes);
                    e.RecoveryLogsFound = LocalStore.Clamp(e.RecoveryLogsFound, 0, 2); e.RecoveryDroppedBytes = Math.Max(0, e.RecoveryDroppedBytes);
                    records.Add(e);
                } catch { }
            } catch { }
            return records.Skip(Math.Max(0, records.Count - 64)).ToList();
        }
        internal static void ReadRecovery(string storage, Entry e) {
            foreach (string name in new[] { "LOG.old", "LOG" }) {
                string file = Path.Combine(storage, name); if (!File.Exists(file)) continue;
                e.RecoveryLogsFound++;
                try {
                    string text;
                    using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                        if (s.Length > 2 * 1024 * 1024) { e.RecoveryLogReadFailed = true; continue; }
                        using (var r = new StreamReader(s)) text = r.ReadToEnd();
                    }
                    e.RecoveryCorruptionReported |= Regex.IsMatch(text, "corruption", RegexOptions.IgnoreCase);
                    e.RecoveryDatabaseCreated |= Regex.IsMatch(text, "Creating DB", RegexOptions.IgnoreCase);
                    e.RecoveryLogRecovered |= Regex.IsMatch(text, @"Recovering log #\d+", RegexOptions.IgnoreCase);
                    e.RecoveryIoError |= Regex.IsMatch(text, "IO error|I/O error|Access is denied|Permission denied", RegexOptions.IgnoreCase);
                    foreach (Match m in Regex.Matches(text, @"dropping\s+(\d{1,12})\s+bytes", RegexOptions.IgnoreCase)) e.RecoveryDroppedBytes += long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                } catch { e.RecoveryLogReadFailed = true; }
            }
        }
        internal void Record(string eventName, bool? initial, bool? current, string runtime) {
            if (!allowed.Contains(eventName ?? "")) return;
            lock (sync) try {
                var e = new Entry { Utc = DateTimeOffset.UtcNow.ToString("o"), Event = eventName, Runtime = Runtime(runtime), InitialTokenPresent = initial, CurrentTokenPresent = current, SystemUptimeSeconds = Native.GetTickCount64() / 1000 };
                string root = Path.Combine(profile, "EBWebView"); e.ProfileExists = Directory.Exists(root);
                if (e.ProfileExists) e.ProfileCreatedUtc = Directory.GetCreationTimeUtc(root).ToString("o");
                e.CookiesExist = File.Exists(Path.Combine(root, "Default", "Network", "Cookies"));
                string storage = Path.Combine(root, "Default", "Local Storage", "leveldb");
                if (Directory.Exists(storage)) foreach (string file in Directory.EnumerateFiles(storage).Take(512)) {
                    var info = new FileInfo(file); e.StorageFiles++; e.StorageBytes += info.Length;
                    string ts = info.LastWriteTimeUtc.ToString("o"); if (e.StorageNewestUtc == null || string.CompareOrdinal(ts, e.StorageNewestUtc) > 0) e.StorageNewestUtc = ts;
                }
                ReadRecovery(storage, e);
                var records = ReadSafe(); records.Add(e); if (records.Count > 64) records.RemoveAt(0);
                Directory.CreateDirectory(profile); var json = LocalStore.Json();
                File.WriteAllLines(path, records.Select(x => json.Serialize(x)), LocalStore.Utf8NoBom);
            } catch { }
        }
        internal string Export() { lock (sync) { var json = LocalStore.Json(); return string.Join("\n", ReadSafe().Select(x => json.Serialize(x))); } }
    }
}
