using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
namespace LightTranslate {
 internal sealed class ReadingMaterial { public string Id,Text; public ImageRequest Image; }
 internal sealed class ReadingTurn { public string Question,Answer; }
 internal sealed class ReadingSession { public string Id,Title; public List<ReadingMaterial> Materials=new List<ReadingMaterial>(); public List<ReadingTurn> Turns=new List<ReadingTurn>(); public int NextMaterialId=1; }
 internal sealed class ReadingSnapshot { public string Title,SessionId; public int Version; public List<ReadingMaterial> Materials=new List<ReadingMaterial>(); public List<ReadingTurn> Turns=new List<ReadingTurn>(); }
 internal sealed class ReadingStore {
  public const int MaxSessions=8,MaxMaterials=12,MaxImages=4,MaxTextChars=24000,MaxImageBytes=6*1024*1024,MaxSessionImageBytes=12*1024*1024,MaxQuestionChars=6000,MaxAnswerChars=16000,MaxTurns=6,MaxTitleChars=64,MaxImageSide=2048,MaxJsonBytes=160*1024*1024,MaxEncryptedBytes=180*1024*1024;
  public static string DefaultPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LightTranslate","reading-dialogs.dat"); } }
  public string LoadError { get; private set; } public bool IsReadOnly { get; private set; } public int Version { get; private set; }
  readonly string path; readonly Action<string,byte[]> persist;
  List<ReadingSession> sessions=new List<ReadingSession>(); string activeId;
  public List<ReadingSession> Sessions { get { return CopySessions(sessions); } }
  public ReadingSession Active { get { return Copy(Find(sessions,activeId)); } }
  public ReadingStore(string path=null,Action<string,byte[]> persist=null) {
   this.path=path; this.persist=persist??AtomicSave;
   if(path==null) return;
   try {
    if(!File.Exists(path)) return;
    if(new FileInfo(path).Length>MaxEncryptedBytes) throw new InvalidDataException();
    byte[] encrypted=File.ReadAllBytes(path); if(encrypted.Length>MaxEncryptedBytes) throw new InvalidDataException();
    byte[] plain=ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser); if(plain.Length>MaxJsonBytes) throw new InvalidDataException();
    var data=Serializer().Deserialize<StoredLibrary>(new UTF8Encoding(false,true).GetString(plain));
    var restored=Restore(data); sessions=restored; activeId=data.ActiveId; Version=data.Version;
   } catch { LoadError="无法读取阅读对话，原文件已保留。请恢复有效备份后重新打开。"; IsReadOnly=true; }
  }
  public ReadingSession Create(string title) {
   Writable(); title=Title(title); if(sessions.Count>=MaxSessions) throw new ArgumentException("最多保存 8 个阅读对话。");
   var next=CopySessions(sessions); var session=NewSession(title); next.Add(session); Commit(next,session.Id); return Copy(session);
  }
  public ReadingSession Import(ReadingSession source,string title) {
   Writable(); if(source==null) throw new ArgumentException("请先添加本次提问的内容。");
   if(sessions.Count>=MaxSessions) throw new ArgumentException("最多保存 8 个专题，请先使用已有专题。");
   var imported=Copy(source); imported.Id=Guid.NewGuid().ToString("N"); imported.Title=Title(title);
   ValidateMaterials(imported.Materials); foreach(var turn in imported.Turns) ValidateTurn(turn.Question,turn.Answer);
   var next=CopySessions(sessions); next.Add(imported); Commit(next,imported.Id); return Copy(imported);
  }
  public ReadingSession Activate(string id) {
   Writable(); var selected=Find(sessions,id); if(selected==null) throw new ArgumentException("找不到阅读对话。");
   if(activeId!=id) Commit(CopySessions(sessions),id); return Copy(selected);
  }
  public void Rename(string title) {
   Writable(); title=Title(title); var current=RequireActive(); if(current.Title==title) return;
   var next=CopySessions(sessions); Find(next,activeId).Title=title; Commit(next,activeId);
  }
  public ReadingMaterial AddText(string text) {
   Writable(); text=(text??"").Trim(); if(text.Length==0) throw new ArgumentException("请加入非空文字。"); if(text.Length>MaxTextChars) throw new ArgumentException("阅读文字合计最多 24000 字符。");
   var current=Find(sessions,activeId); if(current!=null) foreach(var existing in current.Materials) if(existing.Image==null&&existing.Text==text) return Copy(existing);
   return Add(new ReadingMaterial { Text=text });
  }
  public ReadingMaterial AddImage(ImageRequest image) {
   return AddImages(new[] { image })[0];
  }
  public List<ReadingMaterial> AddImages(IEnumerable<ImageRequest> images) {
   Writable(); if(images==null) throw new ArgumentNullException("images");
   var incoming=new List<ImageRequest>(); foreach(var image in images) {
    if(incoming.Count>=MaxImages) throw new ArgumentException("每次最多加入 4 张图片。"); ValidateImage(image); incoming.Add(Copy(image));
   }
   var result=new List<ReadingMaterial>(); if(incoming.Count==0) return result;
   var next=CopySessions(sessions); string targetId=activeId; var current=Find(next,targetId);
   if(current==null) { if(next.Count>=MaxSessions) throw new ArgumentException("最多保存 8 个阅读对话。"); current=NewSession("本次阅读"); next.Add(current); targetId=current.Id; }
   var byHash=new Dictionary<string,ReadingMaterial>(); foreach(var material in current.Materials) if(material.Image!=null&&!byHash.ContainsKey(material.Image.Hash)) byHash.Add(material.Image.Hash,material);
   bool changed=false; foreach(var image in incoming) {
    string hash=image.Hash; ReadingMaterial material; if(!byHash.TryGetValue(hash,out material)) {
     if(current.NextMaterialId==int.MaxValue) throw new ArgumentException("材料编号已达上限，请新建阅读对话。");
     material=new ReadingMaterial { Id="M"+current.NextMaterialId,Image=image }; current.Materials.Add(material); current.NextMaterialId++; byHash.Add(hash,material); changed=true;
    }
    result.Add(Copy(material));
   }
   if(changed) { ValidateMaterials(current.Materials); current.Turns.Clear(); Commit(next,targetId); }
   return result;
  }
  ReadingMaterial Add(ReadingMaterial material) {
   var next=CopySessions(sessions); string targetId=activeId; var current=Find(next,targetId);
   if(current==null) { if(next.Count>=MaxSessions) throw new ArgumentException("最多保存 8 个阅读对话。"); current=NewSession("本次阅读"); next.Add(current); targetId=current.Id; }
   if(current.NextMaterialId==int.MaxValue) throw new ArgumentException("材料编号已达上限，请新建阅读对话。");
   material.Id="M"+current.NextMaterialId; current.Materials.Add(material); ValidateMaterials(current.Materials); current.NextMaterialId++; current.Turns.Clear(); Commit(next,targetId); return Copy(material);
  }
  public void Remove(string materialId) {
   Writable(); var current=Find(sessions,activeId); if(current==null||!current.Materials.Exists(delegate(ReadingMaterial m) { return m.Id==materialId; })) return;
   var next=CopySessions(sessions); current=Find(next,activeId); current.Materials.RemoveAll(delegate(ReadingMaterial m) { return m.Id==materialId; }); current.Turns.Clear(); Commit(next,activeId);
  }
  public void Clear() {
   Writable(); var current=Find(sessions,activeId); if(current==null||(current.Materials.Count==0&&current.Turns.Count==0)) return;
   var next=CopySessions(sessions); current=Find(next,activeId); current.Materials.Clear(); current.Turns.Clear(); Commit(next,activeId);
  }
  public void Complete(string question,string answer) {
   Writable(); ValidateTurn(question,answer); var current=RequireActive(); if(current.Materials.Count==0) throw new ArgumentException("请先加入阅读材料。");
   var next=CopySessions(sessions); current=Find(next,activeId); current.Turns.Add(new ReadingTurn { Question=question,Answer=answer }); if(current.Turns.Count>MaxTurns) current.Turns.RemoveAt(0); Commit(next,activeId);
  }
  public ReadingSnapshot Snapshot() { var current=Active; return current==null?null:new ReadingSnapshot { Title=current.Title,SessionId=current.Id,Version=Version,Materials=current.Materials,Turns=current.Turns }; }
  void Writable() { if(IsReadOnly) throw new IOException("阅读对话文件无法读取，当前禁止保存。原文件已保留。"); }
  ReadingSession RequireActive() { var current=Find(sessions,activeId); if(current==null) throw new ArgumentException("请先新建阅读对话或加入材料。"); return current; }
  void Commit(List<ReadingSession> next,string nextActive) {
   int version; try { version=checked(Version+1); if(path!=null) {
    var data=Store(next,nextActive,version); string json=Serializer().Serialize(data); if(Encoding.UTF8.GetByteCount(json)>MaxJsonBytes) throw new InvalidDataException();
    byte[] bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(json),null,DataProtectionScope.CurrentUser); if(bytes.Length>MaxEncryptedBytes) throw new InvalidDataException(); persist(path,bytes);
   } } catch { throw new IOException("阅读对话保存失败，之前的材料和历史已保留，请重试。"); }
   sessions=next; activeId=nextActive; Version=version;
  }
  static void AtomicSave(string path,byte[] bytes) {
   string full=Path.GetFullPath(path),directory=Path.GetDirectoryName(full); Directory.CreateDirectory(directory); string temp=full+"."+Guid.NewGuid().ToString("N")+".tmp";
   try { using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { stream.Write(bytes,0,bytes.Length); stream.Flush(true); } if(File.Exists(full)) File.Replace(temp,full,null); else File.Move(temp,full); }
   finally { try { if(File.Exists(temp)) File.Delete(temp); } catch { } }
  }
  static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength=MaxJsonBytes,RecursionLimit=32 }; }
  static ReadingSession NewSession(string title) { return new ReadingSession { Id=Guid.NewGuid().ToString("N"),Title=title }; }
  static string Title(string title) { title=(title??"").Trim(); if(title.Length==0) title="本次阅读"; if(title.Length>MaxTitleChars) throw new ArgumentException("阅读对话名称最多 64 字符。"); return title; }
  static ReadingSession Find(List<ReadingSession> values,string id) { if(id==null) return null; return values.Find(delegate(ReadingSession s) { return s.Id==id; }); }
  static ImageRequest Copy(ImageRequest image) { return image==null?null:new ImageRequest(image.Png,image.Width,image.Height,image.Action,image.Question); }
  static ReadingMaterial Copy(ReadingMaterial material) { return new ReadingMaterial { Id=material.Id,Text=material.Text,Image=Copy(material.Image) }; }
  static ReadingSession Copy(ReadingSession session) {
   if(session==null) return null; var result=new ReadingSession { Id=session.Id,Title=session.Title,NextMaterialId=session.NextMaterialId };
   foreach(var material in session.Materials) result.Materials.Add(Copy(material)); foreach(var turn in session.Turns) result.Turns.Add(new ReadingTurn { Question=turn.Question,Answer=turn.Answer }); return result;
  }
  static List<ReadingSession> CopySessions(List<ReadingSession> values) { var result=new List<ReadingSession>(); foreach(var session in values) result.Add(Copy(session)); return result; }
  static void ValidateImage(ImageRequest image) {
   if(image==null||image.Png.Length==0) throw new ArgumentException("请加入非空图片。");
   if(image.Png.Length>MaxImageBytes||image.Width<1||image.Height<1||Math.Max(image.Width,image.Height)>MaxImageSide) throw new ArgumentException("单图最多 6 MiB，最长边最多 2048 像素。");
   if(image.Question.Length>MaxQuestionChars) throw new ArgumentException("图片补充问题最多 6000 字符。");
   if(image.Action!="explain"&&image.Action!="translate"&&image.Action!="formula"&&image.Action!="chart") throw new ArgumentException("图片操作无效。");
  }
  static void ValidateTurn(string question,string answer) { if(String.IsNullOrWhiteSpace(question)||String.IsNullOrWhiteSpace(answer)||question.Length>MaxQuestionChars||answer.Length>MaxAnswerChars) throw new ArgumentException("问题须为非空且最多 6000 字符；完成回答须为非空且最多 16000 字符。"); }
  static void ValidateMaterials(List<ReadingMaterial> materials) {
   if(materials==null||materials.Count>MaxMaterials) throw new ArgumentException("每个对话最多 12 份材料。"); int text=0,images=0,bytes=0; var ids=new HashSet<string>();
   foreach(var material in materials) {
    if(material==null||!ids.Add(material.Id)) throw new ArgumentException("材料编号无效。");
    if(material.Image!=null) { if(!String.IsNullOrEmpty(material.Text)) throw new ArgumentException("图片材料格式无效。"); ValidateImage(material.Image); images++; bytes+=material.Image.Png.Length; }
    else { if(String.IsNullOrWhiteSpace(material.Text)||material.Text!=material.Text.Trim()) throw new ArgumentException("文字材料格式无效。"); text+=material.Text.Length; }
   }
   if(text>MaxTextChars) throw new ArgumentException("阅读文字合计最多 24000 字符。"); if(images>MaxImages||bytes>MaxSessionImageBytes) throw new ArgumentException("每个对话最多 4 张图片、合计 12 MiB。");
  }
  // Public DTO fields are required by JavaScriptSerializer. PNG uses base64 to keep
  // eight legal image-filled sessions within the separate 160 MiB storage bound.
  public sealed class StoredImage { public string Png,Action,Question; public int Width,Height; }
  public sealed class StoredMaterial { public string Id,Text; public StoredImage Image; }
  public sealed class StoredSession { public string Id,Title; public int NextMaterialId; public List<StoredMaterial> Materials; public List<ReadingTurn> Turns; }
  public sealed class StoredLibrary { public int Schema,Version; public string ActiveId; public List<StoredSession> Sessions; }
  static StoredLibrary Store(List<ReadingSession> values,string active,int version) {
   var library=new StoredLibrary { Schema=1,Version=version,ActiveId=active,Sessions=new List<StoredSession>() };
   foreach(var session in values) {
    var stored=new StoredSession { Id=session.Id,Title=session.Title,NextMaterialId=session.NextMaterialId,Turns=session.Turns,Materials=new List<StoredMaterial>() };
    foreach(var material in session.Materials) { var image=material.Image; stored.Materials.Add(new StoredMaterial { Id=material.Id,Text=material.Text,Image=image==null?null:new StoredImage { Png=Convert.ToBase64String(image.Png),Width=image.Width,Height=image.Height,Action=image.Action,Question=image.Question } }); } library.Sessions.Add(stored);
   } return library;
  }
  static List<ReadingSession> Restore(StoredLibrary data) {
   if(data==null||data.Schema!=1||data.Version<0||data.Sessions==null||data.Sessions.Count>MaxSessions) throw new InvalidDataException(); var values=new List<ReadingSession>(); var ids=new HashSet<string>();
   foreach(var stored in data.Sessions) {
    Guid guid; if(stored==null||!Guid.TryParseExact(stored.Id,"N",out guid)||!ids.Add(stored.Id)||stored.Title!=Title(stored.Title)||stored.Materials==null||stored.Materials.Count>MaxMaterials||stored.Turns==null||stored.Turns.Count>MaxTurns||stored.NextMaterialId<1) throw new InvalidDataException();
    var session=new ReadingSession { Id=stored.Id,Title=stored.Title,NextMaterialId=stored.NextMaterialId };
    foreach(var material in stored.Materials) {
     int number; if(material==null||String.IsNullOrEmpty(material.Id)||material.Id[0]!='M'||!Int32.TryParse(material.Id.Substring(1),out number)||number<1||material.Id!="M"+number||number>=stored.NextMaterialId) throw new InvalidDataException();
     var image=material.Image; if(image!=null&&(image.Png==null||image.Png.Length>((MaxImageBytes+2)/3)*4)) throw new InvalidDataException();
     session.Materials.Add(new ReadingMaterial { Id=material.Id,Text=material.Text,Image=image==null?null:new ImageRequest(Convert.FromBase64String(image.Png),image.Width,image.Height,image.Action,image.Question) });
    }
    ValidateMaterials(session.Materials); foreach(var turn in stored.Turns) { if(turn==null) throw new InvalidDataException(); ValidateTurn(turn.Question,turn.Answer); session.Turns.Add(new ReadingTurn { Question=turn.Question,Answer=turn.Answer }); } if(session.Materials.Count==0&&session.Turns.Count!=0) throw new InvalidDataException(); values.Add(session);
   }
   if((values.Count==0&&data.ActiveId!=null)||(values.Count>0&&Find(values,data.ActiveId)==null)) throw new InvalidDataException(); return values;
  }
 }
}
