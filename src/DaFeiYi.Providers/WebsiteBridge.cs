using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DaFeiYi.Core;
using DaFeiYi.Storage;

namespace DaFeiYi.Providers;

public sealed record WebsiteState(string Code, string Message)
{
    public bool Ready => Code == "ready";

    public static WebsiteState FromProbe(JsonElement? data)
    {
        if (data is null || data.Value.ValueKind != JsonValueKind.Object)
            return new("loading", "官网加载中，请稍候检查。");
        bool Yes(string key) => data.Value.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
        if (Yes("login")) return new("login", "需要登录或重新验证，完成后点「检查连接」。");
        if (!Yes("editor")) return new("loading", "页面尚未就绪，请完成验证或刷新。");
        if (Yes("occupied")) return new("draft", "官网输入框有未发送文字，已为你保留。");
        if (!Yes("send")) return new("layout", "未找到发送按钮，请刷新后重试。");
        return new("ready", "官网已就绪，返回浮窗即可使用。");
    }
}

public sealed class ReadingImageBatch
{
    public sealed record FileItem(string Name, string Label, string Base64, int Size);
    public string RequestId { get; }
    public List<FileItem> Files { get; } = [];

    public ReadingImageBatch(ReadingSnapshot snapshot, string requestId)
    {
        if (!Guid.TryParseExact(requestId, "N", out _)) throw new ArgumentException("阅读请求编号无效。");
        PromptEngine.ValidateReading(snapshot, "batch");
        RequestId = requestId;
        foreach (var m in snapshot.Materials)
            if (m.Image is not null)
                Files.Add(new FileItem(FileName(m.Id), m.Id, Convert.ToBase64String(m.Image.Png), m.Image.Png.Length));
    }

    public string FileName(string label) => $"dafeiyi-{RequestId}-{label}.png";
    public string Json => JsonSerializer.Serialize(Files);
    public string NamesJson => JsonSerializer.Serialize(Files.Select(f => f.Name));
    public string ManifestJson => JsonSerializer.Serialize(Files.Select(f => new { f.Name, f.Size }));
}

public sealed class WebAnswerStream
{
    private readonly StringBuilder _pending = new();
    private JsonObject _doc = new();
    private string _path = "", _op = "SET";

    public bool Finished { get; private set; }
    public string Error { get; private set; } = "";

    public string Answer => CollectFragments("RESPONSE");
    public string Thinking => CollectFragments("THINK");
    public IReadOnlyList<SearchSource> Sources => CollectSearchSources();

    private static string TryGetStr(JsonNode? node) =>
        node is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : "";

    private IReadOnlyList<SearchSource> CollectSearchSources()
    {
        if (_doc["response"] is not JsonObject resp || resp["fragments"] is not JsonArray arr) return [];
        var list = new List<SearchSource>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in arr)
        {
            if (node is not JsonObject f) continue;
            string type = TryGetStr(f["type"]);
            if (!type.Contains("SEARCH", StringComparison.OrdinalIgnoreCase)) continue;
            var results = f["results"] as JsonArray ?? f["items"] as JsonArray;
            if (results is null) continue;
            foreach (var r in results)
            {
                if (r is not JsonObject ro) continue;
                string title = TryGetStr(ro["title"]).Trim();
                string url = TryGetStr(ro["url"]).Trim();
                string snippet = TryGetStr(ro["snippet"]).Trim();
                if (snippet.Length == 0) snippet = TryGetStr(ro["content"]).Trim();
                if (title.Length == 0 || !UrlSafetyPolicy.TryValidateExternalHttps(url, out var safe) || safe is null) continue;
                if (!seen.Add(safe.AbsoluteUri)) continue;
                if (title.Length > 140) title = title[..140].TrimEnd() + "…";
                if (snippet.Length > 360) snippet = snippet[..360].TrimEnd() + "…";
                string domain = UrlSafetyPolicy.ExtractDomain(safe.AbsoluteUri);
                string kind = domain.Contains("arxiv", StringComparison.OrdinalIgnoreCase) || domain.Contains("doi.org", StringComparison.OrdinalIgnoreCase) ? "paper" : "web";
                list.Add(new SearchSource(list.Count + 1, title, safe.AbsoluteUri, domain, kind, "", snippet));
            }
        }
        return list;
    }

    private string CollectFragments(string type)
    {
        if (_doc["response"] is not JsonObject resp || resp["fragments"] is not JsonArray arr) return "";
        var sb = new StringBuilder();
        foreach (var node in arr)
        {
            if (node is JsonObject f && TryGetStr(f["type"]) == type)
            {
                string content = TryGetStr(f["content"]);
                if (content.Length > 0) sb.Append(content);
            }
        }
        return sb.ToString();
    }

    public void Feed(string delta)
    {
        _pending.Append(delta);
        if (_pending.Length > 1024 * 1024) throw new InvalidOperationException("官网返回内容过大，请缩短段落。");
        while (true)
        {
            string buf = _pending.ToString();
            int lf = buf.IndexOf("\n\n", StringComparison.Ordinal);
            int crlf = buf.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            int end = lf, sep = 2;
            if (crlf >= 0 && (end < 0 || crlf < end)) { end = crlf; sep = 4; }
            if (end < 0) break;
            _pending.Remove(0, end + sep);
            ParseFrame(buf[..end]);
        }
    }

    private void ParseFrame(string frame)
    {
        var data = new StringBuilder();
        string eventName = "";
        foreach (string line in frame.Split('\n'))
        {
            if (line.StartsWith("event:", StringComparison.Ordinal)) eventName = line[6..].Trim();
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (data.Length > 0) data.Append('\n');
                data.Append(line[5..].Trim());
            }
        }
        string text = data.ToString();
        if (text.Length == 0) return;
        if (text == "[DONE]") { Finished = true; return; }
        JsonNode? parsed;
        try { parsed = JsonNode.Parse(text); } catch { return; }
        if (parsed is not JsonObject item) return;
        if (eventName == "error") { Error = "官网生成失败，请打开账号窗口查看提示。"; return; }
        if (eventName.Length > 0) return;
        if (!item.TryGetPropertyValue("v", out var val))
        {
            if (item["code"]?.ToString() is { Length: > 0 } c && c != "0") Error = "官网拒绝了请求，请检查账号窗口。";
            return;
        }
        if (item.TryGetPropertyValue("p", out var pNode) && pNode is not null) _path = pNode.ToString();
        if (item.TryGetPropertyValue("o", out var oNode) && oNode is not null) _op = oNode.ToString();
        Patch(_path, _op, val?.DeepClone());
        if (_doc["response"] is JsonObject resp && resp["status"]?.GetValue<string>() is string st)
        {
            Finished = st == "FINISHED";
            if (st is "ERROR" or "FAILED") Error = "官网未完成回答，请重试。";
        }
    }

    private void Patch(string target, string op, JsonNode? value)
    {
        if (op == "BATCH" && value is JsonArray batch)
        {
            foreach (var e in batch)
                if (e is JsonObject m && m.TryGetPropertyValue("v", out var v))
                    Patch(target.Length == 0 ? (m["p"]?.ToString() ?? "") : target + "/" + (m["p"]?.ToString() ?? ""), m["o"]?.ToString() ?? "SET", v?.DeepClone());
            return;
        }
        if (target.Length == 0) { if (value is JsonObject root) _doc = root; return; }
        string[] keys = target.Split('/');
        JsonNode? cur = _doc;
        for (int i = 0; i < keys.Length - 1; i++)
        {
            if (cur is JsonObject map)
            {
                if (map[keys[i]] is null) map[keys[i]] = new JsonObject();
                cur = map[keys[i]];
            }
            else if (cur is JsonArray arr)
            {
                int idx = ResolveIndex(keys[i], arr.Count);
                if (idx < 0 || idx >= arr.Count) return;
                cur = arr[idx];
            }
            else return;
        }
        string last = keys[^1];
        if (cur is JsonObject parent) parent[last] = Merge(parent[last], value, op);
        else if (cur is JsonArray arr)
        {
            int idx = ResolveIndex(last, arr.Count);
            if (idx >= 0 && idx < arr.Count) arr[idx] = Merge(arr[idx], value, op);
        }
    }

    private static int ResolveIndex(string s, int count) => int.TryParse(s, out int n) ? (n < 0 ? count + n : n) : -1;

    private static JsonNode? Merge(JsonNode? old, JsonNode? value, string op)
    {
        if (op != "APPEND") return value;
        if (value is JsonValue jv && jv.TryGetValue<string>(out var sv))
            return JsonValue.Create((old?.GetValue<string>() ?? "") + sv);
        if (old is JsonArray a && value is JsonArray b)
        {
            var merged = new JsonArray();
            foreach (var x in a) merged.Add(x?.DeepClone());
            foreach (var x in b) merged.Add(x?.DeepClone());
            return merged;
        }
        return value;
    }
}

public static class WebBridgeScripts
{
    public const string InitialProbe = @"(()=>{if(window.top!==window||location.origin!=='https://chat.deepseek.com')return;try{window.__dafeiyiSessionInitialTokenPresent=Object.prototype.hasOwnProperty.call(localStorage,'userToken');}catch{window.__dafeiyiSessionInitialTokenPresent=null;}})();";
    public const string PresenceProbe = @"(()=>{if(location.origin!=='https://chat.deepseek.com')return null;try{return {initial:typeof window.__dafeiyiSessionInitialTokenPresent==='boolean'?window.__dafeiyiSessionInitialTokenPresent:null,current:Object.prototype.hasOwnProperty.call(localStorage,'userToken')};}catch{return null;}})()";
    public const string MarkSaved = "(()=>{if(location.origin==='https://chat.deepseek.com'&&window.top===window)try{localStorage.setItem('__dafeiyi_kept_session','1');}catch{}})()";
    public const string MarkSignedOut = "(()=>{if(location.origin==='https://chat.deepseek.com'&&window.top===window)try{localStorage.setItem('__dafeiyi_kept_session','signed-out');}catch{}})()";

    public const string Capture = @"(()=>{
if(location.origin!=='https://chat.deepseek.com'||window.__dafeiyiBridgeInstalled)return;
window.__dafeiyiBridgeInstalled=true;
window.__dafeiyiCapture={armed:false,started:false,body:'',done:false,status:0};
const match=url=>{try{const u=new URL(url,location.href);return u.origin===location.origin&&/\/chat\/(completion|continue)$/.test(u.pathname);}catch{return false;}};
const claim=url=>{const s=window.__dafeiyiCapture;if(!s||!s.armed||!match(url))return null;s.armed=false;s.started=true;return s;};
const fetch=window.fetch;window.fetch=async function(...args){const s=claim(typeof args[0]==='string'?args[0]:args[0]?.url);try{if(s){const abort=new AbortController();const signal=args[1]?.signal||(args[0] instanceof Request?args[0].signal:null);if(signal){if(signal.aborted)abort.abort();else signal.addEventListener('abort',()=>abort.abort(),{once:true});}args[1]={...(args[1]||{}),signal:abort.signal};s.cancel=()=>abort.abort();}const r=await fetch.apply(this,args);if(s){s.status=r.status;const reader=r.clone().body.getReader(),decoder=new TextDecoder();const cancel=s.cancel;s.cancel=()=>{cancel();reader.cancel().catch(()=>{});};(async()=>{try{while(true){const x=await reader.read();if(x.done)break;s.body+=decoder.decode(x.value,{stream:true});if(s.body.length>1000000)throw Error('oversize');}s.body+=decoder.decode();}catch{s.error='read';}finally{s.done=true;}})();}return r;}catch(e){if(s){s.error='network';s.done=true;}throw e;}};
const open=XMLHttpRequest.prototype.open,send=XMLHttpRequest.prototype.send;
XMLHttpRequest.prototype.open=function(method,url,...args){this.__dafeiyiUrl=url;return open.call(this,method,url,...args);};
XMLHttpRequest.prototype.send=function(...args){const s=claim(this.__dafeiyiUrl);if(s){s.cancel=()=>this.abort();const update=()=>{try{s.body=this.responseText;s.status=this.status;if(s.body.length>1000000){s.error='oversize';this.abort();}}catch{}};this.addEventListener('progress',update);this.addEventListener('error',()=>s.error='network');this.addEventListener('loadend',()=>{update();s.done=true;});}return send.apply(this,args);};
})();";

    public const string State = "(()=>{const s=window.__dafeiyiCapture;return s?{id:s.id,armed:s.armed,started:s.started,body:s.body,done:s.done,status:s.status,error:s.error||''}:null;})()";

    public const string ReadingUploads = @"(()=>{
if(location.origin!=='https://chat.deepseek.com'||window.__dafeiyiReadingUploadObserver)return;window.__dafeiyiReadingUploadObserver=true;
const owned=body=>{const s=window.__dafeiyiReadingUploads;if(!s||!(body instanceof FormData))return null;const names=[];for(const value of body.values())if(value instanceof File&&s.files.some(f=>f.Name===value.name&&f.Size===value.size&&value.type==='image/png'))names.push(value.name);return names.length?{state:s,names}:null;};
const ownedFile=file=>{const s=window.__dafeiyiReadingUploads;return s&&file instanceof File&&file.type==='image/png'&&s.files.some(f=>f.Name===file.name&&f.Size===file.size)?{state:s,name:file.name}:null;};
const objectUrl=URL.createObjectURL;URL.createObjectURL=function(file){const url=objectUrl.call(this,file),o=ownedFile(file);if(o)o.state.sources[url]=o.name;return url;};
const same=url=>{try{return new URL(typeof url==='string'?url:url?.url,location.href).origin===location.origin;}catch{return false;}};
const finish=(o,status,body)=>{if(!o)return;let bad=status<200||status>=300;try{const data=JSON.parse(body||'{}');if(data.error||data.success===false||(typeof data.code==='number'&&data.code!==0&&data.code!==200))bad=true;}catch{bad=true;}for(const name of o.names)o.state[bad?'errors':'acks'][name]=true;};
const originalFetch=window.fetch;window.fetch=async function(...args){const o=same(args[0])?owned(args[1]?.body):null;try{const response=await originalFetch.apply(this,args);if(o)response.clone().text().then(body=>finish(o,response.status,body)).catch(()=>finish(o,0,''));return response;}catch(e){finish(o,0,'');throw e;}};
const open=XMLHttpRequest.prototype.open,send=XMLHttpRequest.prototype.send;XMLHttpRequest.prototype.open=function(method,url,...args){this.__dafeiyiUploadUrl=url;return open.call(this,method,url,...args);};XMLHttpRequest.prototype.send=function(body){const o=same(this.__dafeiyiUploadUrl)?owned(body):null;if(o)this.addEventListener('loadend',()=>{try{finish(o,this.status,this.responseType==='json'?JSON.stringify(this.response):this.responseText);}catch{finish(o,0,'');}});return send.apply(this,body);};
})();";

    public const string Composer = @"(()=>{
const visible=e=>!!e&&e.getClientRects().length>0;
const enabled=e=>visible(e)&&!e.disabled&&e.getAttribute('aria-disabled')!=='true'&&!e.classList.contains('ds-button--disabled');
const editor=()=>[...document.querySelectorAll('textarea,[contenteditable=true][role=textbox],[contenteditable=true]')].find(e=>visible(e)&&!e.disabled&&!e.readOnly);
const scope=()=>{const e=editor();if(!e)return null;for(let n=e.parentElement,i=0;n&&i<9;n=n.parentElement,i++){if(n===document.body)break;if(n.querySelector('button,[role=button],.ds-button,.ds-icon-button,.ds-toggle-button,input[type=file]'))return n;}return e.parentElement;};
const controls=()=>{const p=scope();return p?[...p.querySelectorAll('button,[role=button],.ds-button,.ds-icon-button,.ds-toggle-button')].filter(visible):[];};
const label=e=>(e.getAttribute('aria-label')||'')+' '+(e.getAttribute('title')||'')+' '+(e.innerText||'');
const selected=e=>e.getAttribute('aria-pressed')==='true'||e.getAttribute('aria-checked')==='true'||/--selected|\bselected\b|\bactive\b/.test(e.className||'');
const thinking=()=>controls().find(e=>/深度思考|深度思索|思考|Deep\s*Think|\bThink(?:ing)?\b|\bReason(?:ing)?\b/i.test(label(e)));
const search=()=>controls().find(e=>/智能搜索|联网搜索|搜索|\bSearch\b/i.test(label(e)));
const send=()=>{const all=controls();const semantic=all.find(e=>/发送|提交|\bSend\b|\bSubmit\b/i.test(label(e))||e.getAttribute('data-testid')==='send-button'||e.getAttribute('type')==='submit');if(semantic)return semantic;return all.find(e=>e.classList.contains('ds-button--primary')&&e.classList.contains('ds-button--circle'));};
const stop=()=>controls().find(e=>/停止|停止生成|\bStop\b|\bCancel\b/i.test(label(e)));
";

    public static readonly string Stop = Composer + @"const s=window.__dafeiyiCapture;if(!s)return;s.armed=false;if(s.started&&!s.done){const b=stop();if(enabled(b))b.click();if(s.cancel)s.cancel();}s.done=true;})();";
    public static readonly string Editor = Composer + "return !!editor()&&!/sign[_-]?in|login/.test(location.pathname);})()";
    public static readonly string Send = Composer + "const b=send();if(!enabled(b))return false;b.click();return true;})()";
    public static readonly string Probe = Composer + @"const e=editor(),t=thinking(),s=search(),p=scope();return {editor:!!e,occupied:(!!e&&!!(e.value||e.innerText||'').trim())||[...document.querySelectorAll('input[type=file]')].some(i=>i.files.length>0),login:/sign[_-]?in|login/.test(location.pathname),thinking:!!t,thinkingSelected:!!t&&selected(t),search:!!s,send:!!send(),upload:!!p&&!!p.querySelector('input[type=file]')};})()";
    public static readonly string SessionProbe = Composer + @"if(location.origin!=='https://chat.deepseek.com'||window.top!==window)return null;try{const login=/sign[_-]?in|login/.test(location.pathname)||[...document.querySelectorAll('input[type=password]')].some(visible);const ready=!!editor()&&!login;const token=localStorage.getItem('userToken');const usable=typeof token==='string'&&token.trim().length>0&&!['null','undefined','false'].includes(token.trim());return {ready,login,complete:document.readyState==='complete',token:ready&&usable?token:null,marker:localStorage.getItem('__dafeiyi_kept_session'),restored:window.__dafeiyiSessionRestored===true};}catch{return null;}})()";
    public static readonly string UploadPending = Composer + "const p=scope();return !!p&&!!p.querySelector('[role=progressbar],[aria-busy=true],.ds-loading');})()";

    public static string FillDraft(string draft) =>
        Composer + @"const el=editor();if(!el)return 'missing';if((el.value||el.innerText||'').trim())return 'occupied';const text=" + JsonSerializer.Serialize(draft) + @";el.focus();if(el.tagName==='TEXTAREA'){Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(el,text);el.dispatchEvent(new Event('input',{bubbles:true}));}else{el.textContent=text;el.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:text}));}return 'filled';})()";

    public static string Configure(bool deep, bool webSearch = false) =>
        Composer + @"if(!editor())return 'failed';const t=thinking();if(!t&&" + (deep ? "true" : "false") + @")return 'failed';if(t&&selected(t)!==" + (deep ? "true" : "false") + @"){if(!enabled(t))return 'failed';t.click();}const s=search();if(!s&&" + (webSearch ? "true" : "false") + @")return 'search-missing';if(s&&selected(s)!==" + (webSearch ? "true" : "false") + @"){if(!enabled(s))return 'failed';s.click();}return 'ok';})()";

    public static string AttachImage(ImagePayload image) =>
        Composer + @"const p=scope();const input=(p&&p.querySelector('input[type=file]'))||document.querySelector('input[type=file]');if(!input)return 'missing';if(input.files&&input.files.length)return 'occupied';const raw=atob('" + Convert.ToBase64String(image.Png) + @"');const bytes=Uint8Array.from(raw,c=>c.charCodeAt(0));const file=new File([bytes],'dafeiyi-" + image.Hash[..Math.Min(12, image.Hash.Length)] + @".png',{type:'image/png'});const transfer=new DataTransfer();transfer.items.add(file);input.files=transfer.files;input.dispatchEvent(new Event('change',{bubbles:true}));return 'attached';})()";

    public static bool NeedsRecovery(WebsiteSessionState? state, string stamp, bool corruption) =>
        state is not null && stamp != "unreadable" && (corruption || stamp != state.DatabaseStamp);

    public static string RestoreSessionScript(WebsiteSessionState? state, bool allow)
    {
        string token = allow && state is not null ? JsonSerializer.Serialize(state.TokenValue) : "null";
        return @"(()=>{if(window.top!==window||location.origin!=='https://chat.deepseek.com')return;try{const good=v=>typeof v==='string'&&v.trim().length>0&&!['null','undefined','false'].includes(v.trim());const marker=localStorage.getItem('__dafeiyi_kept_session');const saved=" + token + @";window.__dafeiyiSessionRestored=false;if(marker===null&&!good(localStorage.getItem('userToken'))&&good(saved)){localStorage.setItem('userToken',saved);localStorage.setItem('__dafeiyi_kept_session','1');window.__dafeiyiSessionRestored=true;}}catch{window.__dafeiyiSessionRestoreFailed=true;}})();";
    }

    private const string ReadingAttachments = @"
const attachmentRoot=()=>{let p=scope();for(let i=0;p&&i<8;i++,p=p.parentElement){if(p===document.body)break;if(p.querySelector('input[type=file]')){const outer=p.parentElement;if(outer&&outer!==document.body&&outer.querySelector('.ds-animated-size-item img,[data-file-name],[data-filename],[data-testid*=attachment]'))return outer;return p;}}return scope();};
const imageName=c=>{const s=window.__dafeiyiReadingUploads;if(!s||!s.sources)return '';const images=c.tagName==='IMG'?[c]:[...c.querySelectorAll('img')];const names=images.filter(visible).map(i=>s.sources[i.getAttribute('src')||i.src]||'').filter(Boolean);return names.length===1?names[0]:'';};
const cards=()=>{const p=attachmentRoot();if(!p)return [];const all=[...p.querySelectorAll('[data-file-name],[data-filename],[data-testid*=attachment],[data-testid*=file-card],[class*=attachment],[class*=file-card],[class*=file-chip],[class*=upload-file],[role=listitem]')].filter(visible);for(const c of p.querySelectorAll('.ds-animated-size-item'))if(visible(c)&&[...c.querySelectorAll('img')].some(visible)&&c.querySelector('button,[role=button],.ds-icon-button,[tabindex]')&&!all.includes(c))all.push(c);return all.filter(c=>!all.some(x=>x!==c&&c.contains(x)));};
const fileName=c=>c.getAttribute('data-file-name')||c.getAttribute('data-filename')||imageName(c)||((c.innerText||'').match(/dafeiyi-[a-f0-9]{32}-M\d+\.png/)||[])[0]||'';
const remove=c=>[...c.querySelectorAll('button,[role=button]')].find(e=>/删除|移除|取消附件|\bRemove\b|\bDelete\b/i.test(label(e)));
const bad=c=>/error|failed|rejected/i.test(c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'')||!!c.querySelector('[role=alert],[data-upload-state=error],[data-status=failed]')||/上传失败|upload failed/i.test(c.innerText||'');
const pending=c=>/uploading|pending|loading/i.test(c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'')||c.getAttribute('aria-busy')==='true'||[...c.querySelectorAll('[role=progressbar],[aria-busy=true],.ds-loading')].some(visible);
const acknowledged=c=>/^(ready|success|uploaded|complete|completed)$/.test(c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'')||/上传完成|已上传|uploaded|ready/i.test(c.getAttribute('aria-label')||'');
const guard=(names,prompt)=>{const e=editor();if(e&&(e.value||e.innerText||'').trim()&&(e.value||e.innerText||'')!==prompt)return 'occupied';for(const input of document.querySelectorAll('input[type=file]'))for(const f of input.files||[])if(!names.includes(f.name))return 'occupied';for(const c of cards())if(!names.includes(fileName(c)))return 'occupied';return 'clear';};
";

    public static string ReadingGuard(ReadingImageBatch? batch, string prompt) =>
        Composer + ReadingAttachments + "return guard(" + (batch is null ? "[]" : batch.NamesJson) + "," + JsonSerializer.Serialize(prompt) + ");})()";

    public static string AttachReadingImages(ReadingImageBatch batch) =>
        Composer + ReadingAttachments + @"if(guard([],'')!=='clear')return 'occupied';const p=attachmentRoot(),input=p&&p.querySelector('input[type=file]');if(!input)return 'missing';const files=" + batch.Json + @";if(files.length>1&&!input.multiple)return 'multiple';const transfer=new DataTransfer();for(const item of files){const raw=atob(item.Base64),bytes=Uint8Array.from(raw,c=>c.charCodeAt(0));if(bytes.length!==item.Size)return 'bytes';transfer.items.add(new File([bytes],item.Name,{type:'image/png'}));}input.files=transfer.files;window.__dafeiyiReadingUploads={id:'" + batch.RequestId + @"',files:files.map(f=>({Name:f.Name,Size:f.Size})),acks:{},errors:{},sources:{}};input.dispatchEvent(new Event('change',{bubbles:true}));return 'attached';})()";

    public static string ReadingUploadState(ReadingImageBatch batch, string prompt = "") =>
        Composer + ReadingAttachments + @"const names=" + batch.NamesJson + @",expected=" + batch.ManifestJson + @";if(guard(names," + JsonSerializer.Serialize(prompt) + @")!=='clear')return 'occupied';const uploads=window.__dafeiyiReadingUploads,own=uploads&&uploads.id==='" + batch.RequestId + @"',found=cards(),current=[...document.querySelectorAll('input[type=file]')].flatMap(i=>[...i.files||[]]);if((own&&names.some(n=>uploads.errors[n]))||found.some(c=>names.includes(fileName(c))&&bad(c)))return 'rejected';for(const item of expected){const name=item.Name,matches=found.filter(c=>fileName(c)===name),files=current.filter(f=>f.name===name);if(matches.length>1||files.length>1)return 'rejected';if(files.length===0&&matches.length===0)return 'pending';if(matches.some(pending))return 'pending';if(own&&uploads.acks[name])continue;if(matches.length!==1||!acknowledged(matches[0]))return 'pending';}return 'ready';})()";

    public static string CleanupReadingImages(ReadingImageBatch batch) =>
        Composer + ReadingAttachments + @"const names=" + batch.NamesJson + @";for(const input of document.querySelectorAll('input[type=file]')){const all=[...input.files||[]];if(all.some(f=>names.includes(f.name))){const t=new DataTransfer();for(const f of all)if(!names.includes(f.name))t.items.add(f);input.files=t.files;input.dispatchEvent(new Event('change',{bubbles:true}));}}for(const c of cards())if(names.includes(fileName(c))){const b=remove(c);if(enabled(b))b.click();}return [...document.querySelectorAll('input[type=file]')].some(i=>[...i.files||[]].some(f=>names.includes(f.name)))||cards().some(c=>names.includes(fileName(c)))?'lingering':'clean';})()";
}

public sealed record ReleaseInfo(string Version, string Notes, string PageUrl, string ZipUrl, string HashUrl);

public enum ReleaseCheckStatus { UpToDate, UpdateAvailable, NoReleasePublished, Error }

public sealed record ReleaseCheckResult(
    ReleaseCheckStatus Status,
    string CurrentVersion,
    ReleaseInfo? Remote,
    string Message,
    DateTime CheckedAtLocal);

public static class ReleaseChecker
{
    public const string LatestApi = "https://api.github.com/repositories/1404583974/releases/latest";
    public const string ReleasesPage = "https://github.com/gary1110086/deepseek-dafeiyi-translator/releases/latest";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly object CacheLock = new();
    private static ReleaseCheckResult? _cached;

    public static ReleaseCheckResult? CachedResult
    {
        get { lock (CacheLock) return _cached; }
    }

    public static async Task<ReleaseCheckResult> CheckStatusAsync(CancellationToken ct, bool forceRefresh = false)
    {
        if (!forceRefresh)
        {
            lock (CacheLock)
            {
                if (_cached is not null && (DateTime.Now - _cached.CheckedAtLocal) < TimeSpan.FromMinutes(10))
                    return _cached;
            }
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestApi);
            req.Headers.UserAgent.ParseAdd("DaFeiYi/" + AppMeta.Version);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);

            ReleaseCheckResult result;
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                result = new ReleaseCheckResult(
                    ReleaseCheckStatus.NoReleasePublished,
                    AppMeta.Version,
                    null,
                    $"已是最新版本（v{AppMeta.Version}）",
                    DateTime.Now);
            }
            else if (!resp.IsSuccessStatusCode)
            {
                return new ReleaseCheckResult(
                    ReleaseCheckStatus.Error,
                    AppMeta.Version,
                    null,
                    "暂无法连接 GitHub（点击重试）",
                    DateTime.Now);
            }
            else
            {
                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var info = ParseRelease(json);
                result = Evaluate(AppMeta.Version, info);
            }

            lock (CacheLock) _cached = result;
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            return new ReleaseCheckResult(
                ReleaseCheckStatus.Error,
                AppMeta.Version,
                null,
                "暂无法连接 GitHub（点击重试）",
                DateTime.Now);
        }
    }

    public static ReleaseCheckResult Evaluate(string currentVersion, ReleaseInfo info) =>
        IsNewer(currentVersion, info.Version)
            ? new ReleaseCheckResult(ReleaseCheckStatus.UpdateAvailable, currentVersion, info, $"发现新版本 v{info.Version}", DateTime.Now)
            : new ReleaseCheckResult(ReleaseCheckStatus.UpToDate, currentVersion, info, $"已是最新版本（v{currentVersion}）", DateTime.Now);

    public static async Task<ReleaseInfo> CheckLatestAsync(CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, LatestApi);
        req.Headers.UserAgent.ParseAdd("DaFeiYi/" + AppMeta.Version);
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException("暂时无法检查更新。");
        string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseRelease(json);
    }

    public static ReleaseInfo ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        var m = Regex.Match(tag, @"^v(\d+\.\d+\.\d+)$");
        if (!m.Success) throw new InvalidDataException("发行版本号无效。");
        string ver = m.Groups[1].Value;
        string page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPage : ReleasesPage;
        string body = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string zip = "", sha = "";
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assets.EnumerateArray())
            {
                string name = a.GetProperty("name").GetString() ?? "";
                string dl = a.GetProperty("browser_download_url").GetString() ?? "";
                if (name == $"DaFeiYi-Windows-x64-v{ver}.zip") zip = dl;
                if (name == $"DaFeiYi-Windows-x64-v{ver}.sha256") sha = dl;
            }
        }
        return new ReleaseInfo(ver, body, page, zip, sha);
    }

    public static bool IsNewer(string current, string latest) =>
        Version.TryParse(current, out var c) && Version.TryParse(latest, out var l) && l > c;
}
