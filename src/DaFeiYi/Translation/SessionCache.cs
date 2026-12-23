using System;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.IO;
namespace LightTranslate {
    public class ConversationTurn { public string Question,Answer; }
    public class CachedResult {
        public string Source,Answer,Mode,Model,SystemPrompt,CreatedUtc,UpdatedUtc;
        public List<ConversationTurn> Turns=new List<ConversationTurn>();
        public string Transcript() {
            var text=new StringBuilder(Answer);
            if(Turns!=null) for(int i=0;i<Turns.Count;i++) text.Append("\n\n---\n\n### ").Append(ProductLanguage.Interface=="en"?"Follow-up ":"追问 ").Append(i+1).Append("\n\n").Append(Turns[i].Question).Append("\n\n").Append(Turns[i].Answer);
            return text.ToString();
        }
    }
    public class SessionCache {
        public class Item { public string Key; public CachedResult Result; }
        LinkedList<Item> order=new LinkedList<Item>(); Dictionary<string,LinkedListNode<Item>> entries=new Dictionary<string,LinkedListNode<Item>>();
        readonly string historyPath;
        public string LastError="";
        public static string DefaultPath { get { return Path.Combine(Path.GetDirectoryName(Settings.DefaultPath),"history.dat"); } }
        const int MaxHistoryBytes=16*1024*1024;
        static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength=MaxHistoryBytes }; }
        public SessionCache() { }
        public SessionCache(string path) {
            historyPath=path;
            if(string.IsNullOrEmpty(path)||!File.Exists(path)) return;
            try {
                if(new FileInfo(path).Length>MaxHistoryBytes) throw new IOException("历史文件过大");
                byte[] plain=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
                var items=Serializer().Deserialize<List<Item>>(Encoding.UTF8.GetString(plain));
                foreach(var item in items) {
                    var r=item==null?null:item.Result;
                    if(r==null||string.IsNullOrEmpty(item.Key)||entries.ContainsKey(item.Key)||string.IsNullOrWhiteSpace(r.Source)||r.Source.Length>6000||string.IsNullOrWhiteSpace(r.Answer)||r.Answer.Length>200000||(r.Mode!="translate"&&r.Mode!="explain")) continue;
                    if(r.Turns==null) r.Turns=new List<ConversationTurn>();
                    r.Turns=r.Turns.FindAll(t=>t!=null&&!string.IsNullOrWhiteSpace(t.Question)&&t.Question.Length<=6000&&!string.IsNullOrWhiteSpace(t.Answer)&&t.Answer.Length<=200000);
                    if(r.Turns.Count>6) r.Turns.RemoveRange(6,r.Turns.Count-6);
                    entries[item.Key]=order.AddLast(item); if(order.Count==30) break;
                }
            } catch(Exception) { order.Clear(); entries.Clear(); LastError="历史记录无法读取，可清空后重新记录。"; }
        }
        void SaveHistory() {
            if(string.IsNullOrEmpty(historyPath)) return;
            string temp=historyPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(historyPath)));
                // Count UTF8 bytes, including JSON escaping. Keep the newest whole conversations
                // within the same bound used on startup, with room for DPAPI overhead.
                var serializer=Serializer(); var pieces=new List<string>(); long bytes=2;
                foreach(var item in order) { string json=serializer.Serialize(item); pieces.Add(json); bytes+=Encoding.UTF8.GetByteCount(json)+(pieces.Count>1?1:0); }
                while(bytes>MaxHistoryBytes-4096&&pieces.Count>1) {
                    int last=pieces.Count-1; bytes-=Encoding.UTF8.GetByteCount(pieces[last])+1; pieces.RemoveAt(last);
                }
                byte[] plain=Encoding.UTF8.GetBytes("["+string.Join(",",pieces)+"]");
                byte[] encrypted=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
                if(encrypted.Length>MaxHistoryBytes) throw new IOException("历史文件过大");
                File.WriteAllBytes(temp,encrypted);
                if(File.Exists(historyPath)) File.Replace(temp,historyPath,null); else File.Move(temp,historyPath);
                while(order.Count>pieces.Count) { entries.Remove(order.Last.Value.Key); order.RemoveLast(); }
                LastError="";
            } catch(Exception) { LastError="历史未能保存，本次结果仍可查看。"; }
            finally { try { if(File.Exists(temp)) File.Delete(temp); } catch(IOException) { } }
        }
        public void Clear() { order.Clear(); entries.Clear(); SaveHistory(); }
        public IList<CachedResult> Recent {
            get { var list=new List<CachedResult>(); foreach(var item in order) list.Add(item.Result); return list.AsReadOnly(); }
        }
        static string Key(Settings s,string source,string mode) {
            var profile=new List<string>{(s.BaseUrl??"").Trim().TrimEnd('/'),(s.Model??"").Trim(),s.ApiKey,mode,mode=="explain"?s.ExplainPrompt:s.TranslatePrompt,(source??"").Trim()};
            if(s.Service=="web") profile=new List<string>{"service:web",s.Thinking?"thinking":"standard",mode,mode=="explain"?s.ExplainPrompt:s.TranslatePrompt,(source??"").Trim()};
            // Keep old standard-mode cache keys compatible; isolate thinking results.
            if(s.Service!="web"&&s.Thinking&&ServiceProfile.SupportsThinking(s.Model)) profile.Add("thinking:high");
            if(s.TargetLanguage!="zh-CN") profile.Add("output:"+s.TargetLanguage);
            if(s.Image!=null) profile.Add("image:"+s.Image.Hash+":"+s.Image.Prompt);
            if(s.ReadingContext!=null) profile.Add("reading:"+s.ReadingContext.SessionId+":"+s.ReadingContext.Version);
            using(var hash=SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(profile))));
        }
        public CachedResult Store(Settings settings,string source,string mode,string answer) {
            if(string.IsNullOrWhiteSpace(source)||string.IsNullOrWhiteSpace(answer)||mode=="followup") return null;
            string key=Key(settings,source,mode); LinkedListNode<Item> old;
            if(entries.TryGetValue(key,out old)) { order.Remove(old); entries.Remove(key); }
            var result=new CachedResult { Source=source.Trim(),Answer=answer,Mode=mode,Model=settings.Service=="web"?ServiceProfile.Label(settings):settings.Model,SystemPrompt=mode=="explain"?settings.ExplainPrompt:settings.TranslatePrompt,CreatedUtc=DateTime.UtcNow.ToString("o") };
            entries[key]=order.AddFirst(new Item { Key=key,Result=result });
            while(order.Count>30) { var last=order.Last; entries.Remove(last.Value.Key); order.RemoveLast(); }
            SaveHistory();
            return result;
        }
        public void AppendFollowup(CachedResult result,string question,string answer) {
            if(result==null||string.IsNullOrWhiteSpace(question)||question.Length>6000||string.IsNullOrWhiteSpace(answer)||answer.Length>200000) return;
            LinkedListNode<Item> node=order.First;
            while(node!=null&&!Object.ReferenceEquals(node.Value.Result,result)) node=node.Next;
            // Cleared/evicted history must not be resurrected by a later request.
            if(node==null||result.Turns.Count>=6) return;
            result.Turns.Add(new ConversationTurn { Question=question,Answer=answer }); result.UpdatedUtc=DateTime.UtcNow.ToString("o");
            order.Remove(node); order.AddFirst(node); SaveHistory();
        }
        public bool TryGet(Settings settings,string source,string mode,out CachedResult result) {
            LinkedListNode<Item> hit;
            if(entries.TryGetValue(Key(settings,source,mode),out hit)) { order.Remove(hit); order.AddFirst(hit); result=hit.Value.Result; SaveHistory(); return true; }
            result=null; return false;
        }
    }
}
