using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;

namespace LightTranslate {
    internal sealed class WebAnswerStream {
        readonly StringBuilder pending = new StringBuilder();
        readonly JavaScriptSerializer json = LocalStore.Json(1024 * 1024);
        Dictionary<string, object> document = new Dictionary<string, object>();
        string path = "", operation = "SET";
        public bool Finished; public string Error = "";
        public string Answer {
            get {
                object response, fragments; var output = new StringBuilder();
                if (!document.TryGetValue("response", out response)) return "";
                var map = response as Dictionary<string, object>; if (map == null || !map.TryGetValue("fragments", out fragments)) return "";
                var list = fragments as IList; if (list == null) return "";
                foreach (object v in list) { var f = v as Dictionary<string, object>; object t, c; if (f != null && f.TryGetValue("type", out t) && Convert.ToString(t) == "RESPONSE" && f.TryGetValue("content", out c)) output.Append(Convert.ToString(c)); }
                return output.ToString();
            }
        }
        public void Feed(string delta) {
            pending.Append(delta); if (pending.Length > 1024 * 1024) throw new InvalidOperationException("官网返回内容过大，请缩短段落。");
            while (true) {
                string buf = pending.ToString(); int end = buf.IndexOf("\n\n", StringComparison.Ordinal), crlf = buf.IndexOf("\r\n\r\n", StringComparison.Ordinal), sep = 2;
                if (crlf >= 0 && (end < 0 || crlf < end)) { end = crlf; sep = 4; }
                if (end < 0) break;
                pending.Remove(0, end + sep); Parse(buf.Substring(0, end));
            }
        }
        void Parse(string frame) {
            var data = new StringBuilder(); string eventName = "";
            foreach (string line in frame.Split('\n')) {
                if (line.StartsWith("event:")) eventName = line.Substring(6).Trim();
                if (line.StartsWith("data:")) { if (data.Length > 0) data.Append('\n'); data.Append(line.Substring(5).Trim()); }
            }
            string text = data.ToString(); if (text.Length == 0) return; if (text == "[DONE]") { Finished = true; return; }
            var item = json.DeserializeObject(text) as Dictionary<string, object>; if (item == null) return;
            if (eventName == "error") { Error = "官网生成失败，请打开账号窗口检查额度或验证提示。"; return; }
            if (eventName.Length > 0) return;
            object value; if (!item.TryGetValue("v", out value)) { object code; if (item.TryGetValue("code", out code) && Convert.ToString(code) != "0") Error = "官网拒绝了请求，请打开账号窗口查看提示。"; return; }
            if (item.ContainsKey("p")) path = Convert.ToString(item["p"]);
            if (item.ContainsKey("o")) operation = Convert.ToString(item["o"]);
            Patch(path, operation, value);
            object resp, status; var map = document.TryGetValue("response", out resp) ? resp as Dictionary<string, object> : null;
            if (map != null && map.TryGetValue("status", out status)) { string st = Convert.ToString(status); Finished = st == "FINISHED"; if (st == "ERROR" || st == "FAILED") Error = "官网未完成回答，请重试。"; }
        }
        void Patch(string target, string op, object value) {
            if (op == "BATCH") {
                var batch = value as IList; if (batch == null) return;
                foreach (object e in batch) { var m = e as Dictionary<string, object>; if (m == null || !m.ContainsKey("v")) continue; string rel = m.ContainsKey("p") ? Convert.ToString(m["p"]) : ""; Patch((target.Length == 0 ? "" : target + "/") + rel, m.ContainsKey("o") ? Convert.ToString(m["o"]) : "SET", m["v"]); }
                return;
            }
            if (target.Length == 0) { var root = value as Dictionary<string, object>; if (root != null) document = root; return; }
            string[] keys = target.Split('/'); object node = document;
            for (int i = 0; i < keys.Length - 1; i++) {
                var map = node as Dictionary<string, object>; var list = node as IList;
                if (map != null) { object next; if (!map.TryGetValue(keys[i], out next)) { next = new Dictionary<string, object>(); map[keys[i]] = next; } node = next; }
                else if (list != null) { int idx = Index(keys[i], list.Count); if (idx < 0 || idx >= list.Count) return; node = list[idx]; }
                else return;
            }
            string key = keys[keys.Length - 1]; var parent = node as Dictionary<string, object>; var arr = node as IList;
            if (parent != null) { object old; parent.TryGetValue(key, out old); parent[key] = Merge(old, value, op); }
            else if (arr != null) { int idx = Index(key, arr.Count); if (idx >= 0 && idx < arr.Count) arr[idx] = Merge(arr[idx], value, op); }
        }
        static int Index(string text, int count) { int n; return int.TryParse(text, out n) ? (n < 0 ? count + n : n) : -1; }
        static object Merge(object old, object value, string op) {
            if (op != "APPEND") return value;
            if (value is string) return Convert.ToString(old) + Convert.ToString(value);
            var a = old as IList; var b = value as IList;
            if (a != null && b != null) { var r = new List<object>(); foreach (object v in a) r.Add(v); foreach (object v in b) r.Add(v); return r; }
            return value;
        }
    }

    internal static class WebBridgeScript {
        internal const string Capture = @"(()=>{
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
        internal const string State = "(()=>{const s=window.__dafeiyiCapture;return s?{id:s.id,armed:s.armed,started:s.started,body:s.body,done:s.done,status:s.status,error:s.error||''}:null;})()";
        internal const string ReadingUploads = @"(()=>{
if(location.origin!=='https://chat.deepseek.com'||window.__dafeiyiReadingUploadObserver)return;window.__dafeiyiReadingUploadObserver=true;
const owned=body=>{const s=window.__dafeiyiReadingUploads;if(!s||!(body instanceof FormData))return null;const names=[];for(const value of body.values())if(value instanceof File&&s.files.some(f=>f.Name===value.name&&f.Size===value.size&&value.type==='image/png'))names.push(value.name);return names.length?{state:s,names}:null;};
const ownedFile=file=>{const s=window.__dafeiyiReadingUploads;return s&&file instanceof File&&file.type==='image/png'&&s.files.some(f=>f.Name===file.name&&f.Size===file.size)?{state:s,name:file.name}:null;};
const objectUrl=URL.createObjectURL;URL.createObjectURL=function(file){const url=objectUrl.call(this,file),o=ownedFile(file);if(o)o.state.sources[url]=o.name;return url;};
const same=url=>{try{return new URL(typeof url==='string'?url:url?.url,location.href).origin===location.origin;}catch{return false;}};
const finish=(o,status,body)=>{if(!o)return;let bad=status<200||status>=300;try{const data=JSON.parse(body||'{}');if(data.error||data.success===false||(typeof data.code==='number'&&data.code!==0&&data.code!==200))bad=true;}catch{bad=true;}for(const name of o.names)o.state[bad?'errors':'acks'][name]=true;};
const originalFetch=window.fetch;window.fetch=async function(...args){const o=same(args[0])?owned(args[1]?.body):null;try{const response=await originalFetch.apply(this,args);if(o)response.clone().text().then(body=>finish(o,response.status,body)).catch(()=>finish(o,0,''));return response;}catch(e){finish(o,0,'');throw e;}};
const open=XMLHttpRequest.prototype.open,send=XMLHttpRequest.prototype.send;XMLHttpRequest.prototype.open=function(method,url,...args){this.__dafeiyiUploadUrl=url;return open.call(this,method,url,...args);};XMLHttpRequest.prototype.send=function(body){const o=same(this.__dafeiyiUploadUrl)?owned(body):null;if(o)this.addEventListener('loadend',()=>{try{finish(o,this.status,this.responseType==='json'?JSON.stringify(this.response):this.responseText);}catch{finish(o,0,'');}});return send.call(this,body);};
})();";
        internal const string Composer = @"(()=>{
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
const stop=()=>controls().find(e=>/停止|停止生成|\bStop\b|\bCancel\b/i.test(label(e))) ;
";
        internal static readonly string Stop = Composer + @"const s=window.__dafeiyiCapture;if(!s)return;s.armed=false;if(s.started&&!s.done){const b=stop();if(enabled(b))b.click();if(s.cancel)s.cancel();}s.done=true;})();";
        internal static readonly string Editor = Composer + "return !!editor()&&!/sign[_-]?in|login/.test(location.pathname);})()";
        internal static readonly string Send = Composer + "const b=send();if(!enabled(b))return false;b.click();return true;})()";
        internal static readonly string Probe = Composer + @"const e=editor(),t=thinking(),s=search(),p=scope();return {editor:!!e,occupied:(!!e&&!!(e.value||e.innerText||'').trim())||[...document.querySelectorAll('input[type=file]')].some(i=>i.files.length>0),login:/sign[_-]?in|login/.test(location.pathname),thinking:!!t,thinkingSelected:!!t&&selected(t),search:!!s,send:!!send(),upload:!!p&&!!p.querySelector('input[type=file]')};})()";
        internal static string Configure(bool deep) { return Composer + @"if(!editor())return false;const t=thinking();if(!t&&" + (deep ? "true" : "false") + @")return false;if(t&&selected(t)!==" + (deep ? "true" : "false") + @"){if(!enabled(t))return false;t.click();}const s=search();if(s&&selected(s)){if(!enabled(s))return false;s.click();}return true;})()"; }
        internal static string AttachImage(ImageRequest image) { return Composer + @"const p=scope();const input=(p&&p.querySelector('input[type=file]'))||document.querySelector('input[type=file]');if(!input)return 'missing';if(input.files&&input.files.length)return 'occupied';const raw=atob('" + Convert.ToBase64String(image.Png) + @"');const bytes=Uint8Array.from(raw,c=>c.charCodeAt(0));const file=new File([bytes],'dafeiyi-" + image.Hash.Substring(0, 12) + @".png',{type:'image/png'});const transfer=new DataTransfer();transfer.items.add(file);input.files=transfer.files;input.dispatchEvent(new Event('change',{bubbles:true}));return 'attached';})()"; }
        internal static readonly string UploadPending = Composer + "const p=scope();return !!p&&!!p.querySelector('[role=progressbar],[aria-busy=true],.ds-loading');})()";
        internal const string ReadingAttachments = @"
const attachmentRoot=()=>{let p=scope();for(let i=0;p&&i<8;i++,p=p.parentElement){if(p===document.body)break;if(p.querySelector('input[type=file]')){const outer=p.parentElement;if(outer&&outer!==document.body&&outer.querySelector('.ds-animated-size-item img,[data-file-name],[data-filename],[data-testid*=attachment]'))return outer;return p;}}return scope();};
const imageName=c=>{const s=window.__dafeiyiReadingUploads;if(!s||!s.sources)return '';const images=c.tagName==='IMG'?[c]:[...c.querySelectorAll('img')];const names=images.filter(visible).map(i=>s.sources[i.getAttribute('src')||i.src]||'').filter(Boolean);return names.length===1?names[0]:'';};
const cards=()=>{const p=attachmentRoot();if(!p)return [];const all=[...p.querySelectorAll('[data-file-name],[data-filename],[data-testid*=attachment],[data-testid*=file-card],[class*=attachment],[class*=file-card],[class*=file-chip],[class*=upload-file],[role=listitem]')].filter(visible);for(const c of p.querySelectorAll('.ds-animated-size-item'))if(visible(c)&&[...c.querySelectorAll('img')].some(visible)&&c.querySelector('button,[role=button],.ds-icon-button,[tabindex]')&&!all.includes(c))all.push(c);for(const b of p.querySelectorAll('button,[role=button]'))if(visible(b)&&/删除附件|移除附件|删除文件|移除文件|\bRemove\b|\bDelete\b/i.test(label(b))){let found=null;for(let n=b.parentElement,i=0;n&&p.contains(n)&&i<6;n=n.parentElement,i++){if(n.getAttribute('data-file-name')||n.getAttribute('data-filename')||imageName(n)||/\.(png|jpe?g|webp|gif|pdf|txt|docx?|pptx?|xlsx?)\b/i.test(n.innerText||'')){found=n;break;}if(n===p)break;}if(found&&!all.includes(found))all.push(found);else if(!found&&/删除附件|移除附件|删除文件|移除文件|Remove attachment|Delete attachment/i.test(label(b)))all.push(b.parentElement);}return all.filter(c=>!all.some(x=>x!==c&&c.contains(x)));};
const fileName=c=>c.getAttribute('data-file-name')||c.getAttribute('data-filename')||imageName(c)||((c.innerText||'').match(/dafeiyi-[a-f0-9]{32}-M\d+\.png/)||[])[0]||'';
const remove=c=>{const semantic=[...c.querySelectorAll('button,[role=button]')].find(e=>/删除|移除|取消附件|\bRemove\b|\bDelete\b|\bCancel attachment\b/i.test(label(e)));if(semantic)return semantic;const x=[...c.querySelectorAll('svg path')].find(e=>e.getAttribute('d')==='M10.6074 4.40278L8.00975 6.99973L10.6074 9.59739L9.59736 10.6074L6.9997 8.00978L4.40274 10.6074L3.3927 9.59739L5.98966 6.99973L3.3927 4.40278L4.40274 3.39273L6.9997 5.98969L9.59736 3.39273L10.6074 4.40278Z');const b=x&&x.closest('[tabindex]');return b&&c.contains(b)&&b!==c&&b.getAttribute('role')!=='button'?b:null;};
const bad=c=>/error|failed|rejected/i.test(c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'')||!!c.querySelector('[role=alert],[data-upload-state=error],[data-status=failed]')||/上传失败|上传错误|upload failed|upload error|rejected/i.test(c.innerText||'');
const pending=c=>/uploading|pending|loading/i.test(c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'')||c.getAttribute('aria-busy')==='true'||[...c.querySelectorAll('[role=progressbar],[aria-busy=true],.ds-loading')].some(e=>{if(!visible(e))return false;for(let n=e;n&&c.contains(n);n=n.parentElement){const s=getComputedStyle(n);if(s.visibility==='hidden'||s.visibility==='collapse'||Number(s.opacity)===0)return false;}return true;});
const acknowledged=c=>/^(ready|success|uploaded|complete|completed)$/.test(c.getAttribute('data-upload-state')||c.getAttribute('data-status')||'')||/上传完成|已上传|upload complete|uploaded|ready/i.test(c.getAttribute('aria-label')||'');
const guard=(names,prompt)=>{const e=editor();if(e&&(e.value||e.innerText||'').trim()&&(e.value||e.innerText||'')!==prompt)return 'occupied';for(const input of document.querySelectorAll('input[type=file]'))for(const f of input.files||[])if(!names.includes(f.name))return 'occupied';for(const c of cards())if(!names.includes(fileName(c)))return 'occupied';return 'clear';};
";
        internal static string ReadingGuard(ReadingImageBatch batch, string prompt) { return Composer + ReadingAttachments + "return guard(" + (batch == null ? "[]" : batch.NamesJson) + "," + LocalStore.Json().Serialize(prompt ?? "") + ");})()"; }
        internal static string AttachReadingImages(ReadingImageBatch batch) { return Composer + ReadingAttachments + @"if(guard([],'')!=='clear')return 'occupied';const p=attachmentRoot(),input=p&&p.querySelector('input[type=file]');if(!input)return 'missing';const files=" + batch.Json + @";if(files.length>1&&!input.multiple)return 'multiple';const transfer=new DataTransfer();for(const item of files){const raw=atob(item.Base64),bytes=Uint8Array.from(raw,c=>c.charCodeAt(0));if(bytes.length!==item.Size)return 'bytes';transfer.items.add(new File([bytes],item.Name,{type:'image/png'}));}if(transfer.files.length!==files.length)return 'count';if(guard([],'')!=='clear')return 'occupied';input.files=transfer.files;for(let i=0;i<files.length;i++)if(input.files[i]?.name!==files[i].Name||input.files[i]?.size!==files[i].Size){input.value='';return 'count';}window.__dafeiyiReadingUploads={id:'" + batch.RequestId + @"',files:files.map(f=>({Name:f.Name,Size:f.Size})),acks:{},errors:{},sources:{}};input.dispatchEvent(new Event('change',{bubbles:true}));return 'attached';})()"; }
        internal static string ReadingUploadState(ReadingImageBatch batch, string prompt = "") { return Composer + ReadingAttachments + @"const names=" + batch.NamesJson + @",expected=" + batch.ManifestJson + @";if(guard(names," + LocalStore.Json().Serialize(prompt) + @")!=='clear')return 'occupied';const uploads=window.__dafeiyiReadingUploads,own=uploads&&uploads.id==='" + batch.RequestId + @"',found=cards(),current=[...document.querySelectorAll('input[type=file]')].flatMap(i=>[...i.files||[]]);if((own&&names.some(n=>uploads.errors[n]))||found.some(c=>names.includes(fileName(c))&&bad(c)))return 'rejected';for(const item of expected){const name=item.Name,matches=found.filter(c=>fileName(c)===name),files=current.filter(f=>f.name===name);if(matches.length>1||files.length>1)return 'rejected';if(files.some(f=>f.size!==item.Size||f.type!=='image/png'))return 'rejected';if(files.length===0&&matches.length===0)return 'pending';if(matches.some(pending))return 'pending';if(own&&uploads.acks[name])continue;if(matches.length!==1||!acknowledged(matches[0]))return 'pending';}return 'ready';})()"; }
        internal static string CleanupReadingImages(ReadingImageBatch batch) { return Composer + ReadingAttachments + @"const names=" + batch.NamesJson + @";for(const input of document.querySelectorAll('input[type=file]')){const all=[...input.files||[]];if(all.some(f=>names.includes(f.name))){const t=new DataTransfer();for(const f of all)if(!names.includes(f.name))t.items.add(f);input.files=t.files;input.dispatchEvent(new Event('change',{bubbles:true}));}}for(const c of cards())if(names.includes(fileName(c))){const b=remove(c);if(enabled(b))b.click();}return [...document.querySelectorAll('input[type=file]')].some(i=>[...i.files||[]].some(f=>names.includes(f.name)))||cards().some(c=>names.includes(fileName(c)))?'lingering':'clean';})()"; }
    }
}
