using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
namespace LightTranslate {
    internal sealed class WebsiteSessionState { public string TokenValue,DatabaseStamp; }
    internal sealed class WebsiteSessionVault {
        readonly string path; readonly byte[] entropy;
        internal WebsiteSessionVault(string profile,string path) {
            this.path=Path.GetFullPath(path);
            using(var hash=SHA256.Create()) entropy=hash.ComputeHash(Encoding.UTF8.GetBytes("DaFeiYi website session v1|https://chat.deepseek.com|"+Path.GetFullPath(profile).TrimEnd('\\').ToUpperInvariant()));
        }
        internal static bool ValidToken(string token) { return !string.IsNullOrWhiteSpace(token)&&token.Length<=65536&&token.Trim()!="null"&&token.Trim()!="undefined"&&token.Trim()!="false"; }
        internal bool Save(string token,string stamp) {
            if(!ValidToken(token)||string.IsNullOrEmpty(stamp)||stamp.Length>128) return false;
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                byte[] plain=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new WebsiteSessionState {TokenValue=token,DatabaseStamp=stamp}));
                byte[] cipher; try { cipher=ProtectedData.Protect(plain,entropy,DataProtectionScope.CurrentUser); } finally { Array.Clear(plain,0,plain.Length); }
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)) { stream.Write(cipher,0,cipher.Length); stream.Flush(true); }
                if(File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path);
                return true;
            } catch { return false; }
            finally { try { if(File.Exists(temp)) File.Delete(temp); } catch { } }
        }
        internal bool TryLoad(out WebsiteSessionState state) {
            state=null;
            foreach(string candidate in new[]{path,path+".bak"}) try {
                if(!File.Exists(candidate)||new FileInfo(candidate).Length>131072) continue;
                byte[] plain=ProtectedData.Unprotect(File.ReadAllBytes(candidate),entropy,DataProtectionScope.CurrentUser);
                WebsiteSessionState loaded; try { loaded=new JavaScriptSerializer().Deserialize<WebsiteSessionState>(Encoding.UTF8.GetString(plain)); } finally { Array.Clear(plain,0,plain.Length); }
                if(loaded!=null&&ValidToken(loaded.TokenValue)&&!string.IsNullOrEmpty(loaded.DatabaseStamp)&&loaded.DatabaseStamp.Length<=128) { state=loaded; return true; }
            } catch { }
            return false;
        }
        internal bool Forget() {
            try { foreach(string candidate in new[]{path,path+".bak"}) if(File.Exists(candidate)) File.Delete(candidate); return true; } catch { return false; }
        }
        internal static string DatabaseStamp(string profile) {
            try { string file=Path.Combine(profile,"EBWebView","Default","Local Storage","leveldb","CURRENT"); return File.Exists(file)?File.GetCreationTimeUtc(file).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture):"missing"; } catch { return "unreadable"; }
        }
    }
    internal static class WebsiteSessionRecovery {
        internal const string Marker="__dafeiyi_kept_session";
        internal static bool NeedsRecovery(WebsiteSessionState state,string stamp,bool corruption) {
            return state!=null&&stamp!="unreadable"&&(corruption||stamp!=state.DatabaseStamp);
        }
        internal static string RestoreScript(WebsiteSessionState state,bool allow) {
            string token=allow&&state!=null?new JavaScriptSerializer().Serialize(state.TokenValue):"null";
            return @"(()=>{if(window.top!==window||location.origin!=='https://chat.deepseek.com')return;try{const good=v=>typeof v==='string'&&v.trim().length>0&&!['null','undefined','false'].includes(v.trim());const marker=localStorage.getItem('__dafeiyi_kept_session');const saved="+token+@";window.__dafeiyiSessionRestored=false;if(marker===null&&!good(localStorage.getItem('userToken'))&&good(saved)){localStorage.setItem('userToken',saved);localStorage.setItem('__dafeiyi_kept_session','1');window.__dafeiyiSessionRestored=true;}}catch{window.__dafeiyiSessionRestoreFailed=true;}})();";
        }
        internal static readonly string Probe=WebBridgeScript.Composer+@"if(location.origin!=='https://chat.deepseek.com'||window.top!==window)return null;try{const login=/sign[_-]?in|login/.test(location.pathname)||[...document.querySelectorAll('input[type=password]')].some(visible);const ready=!!editor()&&!login;const token=localStorage.getItem('userToken');const usable=typeof token==='string'&&token.trim().length>0&&!['null','undefined','false'].includes(token.trim());return {ready,login,complete:document.readyState==='complete',token:ready&&usable?token:null,marker:localStorage.getItem('__dafeiyi_kept_session'),restored:window.__dafeiyiSessionRestored===true};}catch{return null;}})()";
        internal const string MarkSaved="(()=>{if(location.origin==='https://chat.deepseek.com'&&window.top===window)try{localStorage.setItem('__dafeiyi_kept_session','1');}catch{}})()";
        internal const string MarkSignedOut="(()=>{if(location.origin==='https://chat.deepseek.com'&&window.top===window)try{localStorage.setItem('__dafeiyi_kept_session','signed-out');}catch{}})()";
    }
}
