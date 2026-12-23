using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace LightTranslate {
 internal static class ReadingDialogChecks {
  static void Assert(bool value,string reason) { if(!value) throw new Exception(reason); }
  static void Reject(Action action) { bool rejected=false; try { action(); } catch(ArgumentException) { rejected=true; } Assert(rejected,"invalid input accepted"); }
  static string Temp() { return Path.Combine(Path.GetTempPath(),"dafeiyi-reading-model-"+Guid.NewGuid().ToString("N")+".dat"); }
  static ImageRequest Img(int size,int marker) { var bytes=new byte[size]; bytes[0]=(byte)marker; return new ImageRequest(bytes,2,2,"explain",""); }
  static ImageRequest PaddedPng(int marker) { var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,new byte[] { (byte)marker,0,0,255,0,0,0,255,0,0,0,255,0,0,0,255 },8))); using(var stream=new MemoryStream()) { encoder.Save(stream); var bytes=new byte[ReadingStore.MaxImageBytes]; Buffer.BlockCopy(stream.ToArray(),0,bytes,0,(int)stream.Length); bytes[bytes.Length-1]=(byte)marker; return new ImageRequest(bytes,2,2,"explain",""); } }
  static void Same(ReadingStore store,int version,string id,string text,int next,int turns,int count) { Assert(store.Version==version&&store.Active.Id==id&&store.Active.Materials.Count==count&&store.Active.Materials[0].Text==text&&store.Active.NextMaterialId==next&&store.Active.Turns.Count==turns,"failed save changed committed state"); }
  internal static void Run(Action<string,Action> check) {
   check("optional topic import clones contents and rolls back failed persistence",delegate {
    var quick=new ReadingStore(); quick.AddText("original"); quick.AddImage(Img(10,7)); quick.Complete("question","answer"); bool fail=true; var saved=new ReadingStore("unused",delegate(string p,byte[] b) { if(fail) throw new IOException("fixture"); });
    bool rejected=false; try { saved.Import(quick.Active,"topic"); } catch(IOException) { rejected=true; } Assert(rejected&&saved.Sessions.Count==0&&saved.Version==0&&quick.Active.Turns.Count==1,"failed save changed quick or saved state");
    fail=false; var imported=saved.Import(quick.Active,"topic"); Assert(imported.Id!=quick.Active.Id&&saved.Active.Materials.Count==2&&saved.Active.Turns[0].Answer=="answer","topic copy lost contents"); quick.AddText("later"); Assert(saved.Active.Materials.Count==2&&saved.Active.Turns.Count==1,"quick state leaked into saved topic");
   });
   check("reading image batch commits once with stable IDs and ordered duplicate results",delegate {
    int saves=0; var s=new ReadingStore("unused",delegate(string path,byte[] bytes) { saves++; }); s.AddText("context"); var existing=s.AddImage(Img(10,1)); s.Complete("q","a"); int v=s.Version,previousSaves=saves;
    var added=s.AddImages(new[] { Img(10,2),Img(10,1),Img(10,2),Img(10,3) });
    Assert(added.Count==4&&added[0].Id=="M3"&&added[1].Id==existing.Id&&added[2].Id=="M3"&&added[3].Id=="M4","batch IDs or input order wrong");
    Assert(s.Version==v+1&&saves==previousSaves+1&&s.Active.Materials.Count==4&&s.Active.NextMaterialId==5&&s.Active.Turns.Count==0,"batch did not commit once or reset history"); s.Remove("M3"); Assert(s.AddImages(new[] { Img(10,4) })[0].Id=="M5","batch reused removed ID");
   });
   check("reading duplicate-only image batch preserves full session history version and save count",delegate {
    int saves=0; var s=new ReadingStore("unused",delegate(string path,byte[] bytes) { saves++; }); s.AddImages(new[] { Img(10,1),Img(10,2),Img(10,3),Img(10,4) }); s.Complete("q","a"); int v=s.Version,previousSaves=saves;
    var result=s.AddImages(new[] { Img(10,4),Img(10,2),Img(10,4) }); Assert(result.Count==3&&result[0].Id=="M4"&&result[1].Id=="M2"&&result[2].Id=="M4","duplicate result missing");
    Assert(s.Version==v&&saves==previousSaves&&s.Active.NextMaterialId==5&&s.Active.Materials.Count==4&&s.Active.Turns.Count==1&&s.Active.Turns[0].Answer=="a","duplicates changed state");
   });
   check("reading image batch empty null and incoming count limits do not create state",delegate {
    int saves=0; var s=new ReadingStore("unused",delegate(string path,byte[] bytes) { saves++; }); Assert(s.AddImages(new ImageRequest[0]).Count==0,"empty result wrong"); Reject(delegate { s.AddImages(null); });
    Reject(delegate { s.AddImages(new[] { Img(1,1),Img(1,1),Img(1,1),Img(1,1),Img(1,1) }); }); Assert(s.Active==null&&s.Sessions.Count==0&&s.Version==0&&saves==0,"empty or rejected batch created state");
    var result=s.AddImages(new[] { Img(1,1),Img(1,1),Img(1,2),Img(1,2) }); Assert(result.Count==4&&result[0].Id=="M1"&&result[1].Id=="M1"&&result[2].Id=="M2"&&result[3].Id=="M2"&&s.Active.NextMaterialId==3&&s.Version==1&&saves==1,"lazy batch failed");
   });
   check("reading image batch validates every input before adding any material",delegate {
    var invalid=new ImageRequest[] { null,new ImageRequest(new byte[0],2,2,"explain",""),new ImageRequest(new byte[1],0,2,"explain",""),new ImageRequest(new byte[1],2049,2,"explain",""),Img(ReadingStore.MaxImageBytes+1,2),new ImageRequest(new byte[] { 1 },2,2,"invalid",""),new ImageRequest(new byte[] { 1 },2,2,"explain",new string('q',6001)) };
    var s=new ReadingStore(); s.AddText("prior"); s.Complete("q","a"); int v=s.Version; string id=s.Active.Id;
    foreach(var image in invalid) { Reject(delegate { s.AddImages(new[] { Img(1,2),image }); }); Same(s,v,id,"prior",2,1,1); var empty=new ReadingStore(); Reject(delegate { empty.AddImages(new[] { Img(1,2),image }); }); Assert(empty.Active==null&&empty.Sessions.Count==0&&empty.Version==0,"invalid lazy batch leaked state"); }
    s.AddImage(Img(1,1)); s.Complete("q","a"); v=s.Version; Reject(delegate { s.AddImages(new[] { new ImageRequest(new byte[] { 1 },0,2,"explain","") }); }); Assert(s.Version==v&&s.Active.Turns.Count==1,"invalid duplicate skipped validation");
   });
   check("reading image batch quota failures roll back all additions and numbering",delegate {
    var s=new ReadingStore(); s.AddText("prior"); s.AddImage(Img(1,1)); s.AddImage(Img(1,2)); s.AddImage(Img(1,3)); s.Complete("q","a"); int v=s.Version; string id=s.Active.Id;
    Reject(delegate { s.AddImages(new[] { Img(1,4),Img(1,5) }); }); Same(s,v,id,"prior",5,1,4); Assert(s.AddImage(Img(1,4)).Id=="M5","image quota failure consumed ID");
    s.Clear(); s.AddText("prior"); s.AddImage(Img(ReadingStore.MaxImageBytes,1)); s.Complete("q","a"); v=s.Version; int next=s.Active.NextMaterialId;
    Reject(delegate { s.AddImages(new[] { Img(ReadingStore.MaxImageBytes,2),Img(1,3) }); }); Same(s,v,id,"prior",next,1,2);
    s.Clear(); for(int i=0;i<11;i++) s.AddText("text "+i); s.Complete("q","a"); v=s.Version; next=s.Active.NextMaterialId;
    Reject(delegate { s.AddImages(new[] { Img(1,1),Img(1,2) }); }); Same(s,v,id,"text 0",next,1,11); Assert(s.AddImages(new[] { Img(1,1),Img(1,1) })[0].Id=="M"+next&&s.Active.Materials.Count==12,"duplicate consumed material quota");
   });
   check("reading image batch save failure preserves active state and retries the same IDs",delegate {
    bool fail=false; int saves=0; var s=new ReadingStore("unused",delegate(string path,byte[] bytes) { saves++; if(fail) throw new IOException("private-sensitive"); }); var first=s.Create("first"); s.AddText("prior"); s.Complete("q","a"); s.Create("other"); s.Activate(first.Id); int v=s.Version,previousSaves=saves; fail=true;
    bool rejected=false; try { s.AddImages(new[] { Img(1,1),Img(1,2) }); } catch(IOException e) { rejected=true; Assert(!e.Message.Contains("private"),"save leaked details"); } Assert(rejected&&saves==previousSaves+1&&s.Sessions.Count==2,"batch save was not one attempt"); Same(s,v,first.Id,"prior",2,1,1);
    fail=false; var retry=s.AddImages(new[] { Img(1,1),Img(1,2) }); Assert(retry[0].Id=="M2"&&retry[1].Id=="M3"&&s.Version==v+1,"retry IDs wrong");
    var empty=new ReadingStore("unused",delegate(string path,byte[] bytes) { throw new IOException("private"); }); rejected=false; try { empty.AddImages(new[] { Img(1,1),Img(1,2) }); } catch(IOException) { rejected=true; } Assert(rejected&&empty.Active==null&&empty.Sessions.Count==0&&empty.Version==0,"failed lazy batch leaked state");
   });
   check("reading image batch clones incoming and every returned duplicate PNG array",delegate {
    var first=Img(10,7); var s=new ReadingStore(); var result=s.AddImages(new[] { first,Img(10,7),Img(10,8) }); first.Png[0]=20; result[0].Image.Png[0]=21;
    Assert(result[1].Image.Png[0]==7&&s.Active.Materials[0].Image.Png[0]==7&&s.Active.Materials[1].Image.Png[0]==8,"batch byte arrays shared"); result[1].Image.Png[0]=22; result[2].Image.Png[0]=23; Assert(s.Active.Materials[0].Image.Png[0]==7&&s.Active.Materials[1].Image.Png[0]==8,"result mutation reached committed bytes");
   });
   check("reading image batch encrypted reopen restores committed order IDs and bytes independently",delegate {
    string path=Temp(); try { var s=new ReadingStore(path); s.AddText("PRIVATE-BATCH-TEXT"); s.Complete("q","a"); int v=s.Version; var added=s.AddImages(new[] { Img(100,11),Img(100,12),Img(100,11) }); string id=s.Active.Id; var loaded=new ReadingStore(path);
     Assert(!loaded.IsReadOnly&&loaded.Active.Id==id&&loaded.Version==v+1&&loaded.Active.NextMaterialId==4&&loaded.Active.Turns.Count==0&&loaded.Active.Materials.Count==3&&loaded.Active.Materials[1].Id=="M2"&&loaded.Active.Materials[2].Id=="M3"&&loaded.Active.Materials[1].Image.Png[0]==11&&loaded.Active.Materials[2].Image.Png[0]==12,"batch restart failed");
     added[0].Image.Png[0]=0; loaded.AddImages(new[] { Img(100,13) }); Assert(s.Active.Materials.Count==3&&s.Active.Materials[1].Image.Png[0]==11&&!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("PRIVATE"),"reopened batch exposed/shared state");
    } finally { if(File.Exists(path)) File.Delete(path); }
   });
   check("reading model creates lazily and stable IDs survive remove and clear",delegate {
    var s=new ReadingStore(); Assert(s.Active==null&&s.Sessions.Count==0&&s.Version==0,"not lazy"); var a=s.AddText(" first "); Assert(a!=null&&a.Id=="M1"&&a.Text=="first"&&s.Active.Title=="本次阅读","first add failed"); s.AddText("second"); s.Remove("M1"); Assert(s.AddText("third").Id=="M3","remove reused ID"); s.Clear(); Assert(s.AddText("after clear").Id=="M4","clear reused ID"); Assert(s.Create(" ").Title=="本次阅读"&&s.AddText("new").Id=="M1","new session numbering");
   });
   check("reading model deduplicates without changing history or version",delegate {
    var s=new ReadingStore(); s.AddText("hello"); s.AddImage(Img(10,1)); s.Complete("q","a"); int v=s.Version; Assert(s.AddText(" hello ").Id=="M1"&&s.AddImage(Img(10,1)).Id=="M2","duplicate ID changed"); Assert(s.Version==v&&s.Active.Turns.Count==1,"duplicate mutated context"); s.Rename("renamed"); Assert(s.Active.Turns.Count==1,"rename cleared history"); s.AddText("change"); Assert(s.Active.Turns.Count==0,"changed context kept history");
   });
   check("reading model exposes isolated snapshots sessions returns and PNG bytes",delegate {
    var s=new ReadingStore(); var returned=s.AddImage(Img(10,3)); Assert(returned!=null,"image not added"); returned.Image.Png[0]=8; s.Complete("q","a"); var snapshot=s.Snapshot(); snapshot.Materials[0].Image.Png[0]=9; snapshot.Turns[0].Answer="mutated"; snapshot.Title="mutated"; s.Sessions[0].Materials.Clear(); s.Active.Materials[0].Image.Png[0]=10; var created=s.Create("other"); created.Title="mutated"; var restored=s.Activate(snapshot.SessionId); restored.Materials.Clear(); Assert(s.Active.Materials[0].Image.Png[0]==3&&s.Active.Turns[0].Answer=="a"&&s.Active.Title=="本次阅读","read exposure changed state"); Assert(snapshot.Version<s.Version&&snapshot.SessionId==s.Active.Id,"snapshot identity missing");
   });
   check("reading model enforces session material text and completion bounds",delegate {
    var s=new ReadingStore(); Reject(delegate { s.AddText(" "); }); Reject(delegate { s.Create(new string('t',65)); }); for(int i=0;i<8;i++) s.Create("S"+i); Reject(delegate { s.Create("ninth"); }); for(int i=0;i<12;i++) s.AddText("M"+i); Reject(delegate { s.AddText("thirteenth"); }); s.Clear(); s.AddText(new string('a',24000)); Reject(delegate { s.AddText("b"); }); for(int i=0;i<7;i++) s.Complete("q"+i,"a"+i); Assert(s.Active.Turns.Count==6&&s.Active.Turns[0].Question=="q1","turn cap wrong"); Reject(delegate { s.Complete(new string('q',6001),"a"); }); Reject(delegate { s.Complete("q",new string('a',16001)); }); Reject(delegate { s.Complete(" ","a"); }); Reject(delegate { s.Complete("q"," "); });
   });
   check("reading model enforces image bytes dimensions count and aggregate limits",delegate {
    var s=new ReadingStore(); Reject(delegate { s.AddImage(null); }); Reject(delegate { s.AddImage(new ImageRequest(new byte[0],2,2,"explain","")); }); Reject(delegate { s.AddImage(new ImageRequest(new byte[1],0,2,"explain","")); }); Reject(delegate { s.AddImage(new ImageRequest(new byte[1],2049,2,"explain","")); }); Reject(delegate { s.AddImage(Img(ReadingStore.MaxImageBytes+1,1)); }); s.AddImage(Img(ReadingStore.MaxImageBytes,1)); s.AddImage(Img(ReadingStore.MaxImageBytes,2)); Reject(delegate { s.AddImage(Img(1,3)); }); s.Clear(); for(int i=1;i<=4;i++) s.AddImage(Img(2,i)); Reject(delegate { s.AddImage(Img(2,5)); });
   });
   check("reading model encrypts all material and restores selected session independently",delegate {
    string path=Temp(); try { var s=new ReadingStore(path); s.AddText("PRIVATE-READING-MATERIAL-独立保存"); var id=s.Active.Id; s.AddImage(Img(100,4)); s.Complete("PRIVATE-QUESTION","PRIVATE-ANSWER"); s.Create("other"); s.AddText("other"); s.Activate(id); var loaded=new ReadingStore(path); Assert(!loaded.IsReadOnly&&loaded.LoadError==null&&loaded.Active.Id==id&&loaded.Active.Turns.Count==1&&loaded.Active.Materials[1].Image.Png[0]==4&&loaded.Version==s.Version,"encrypted restart failed"); Assert(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains("PRIVATE"),"plaintext exposed"); } finally { if(File.Exists(path)) File.Delete(path); }
   });
   check("reading model rolls back every failed mutation including active ID and turns",delegate {
    bool fail=false; var s=new ReadingStore("unused",delegate(string path,byte[] bytes) { if(fail) throw new IOException("private-sensitive-details"); }); var first=s.Create("first"); s.AddText("material"); s.Complete("q","a"); var second=s.Create("second"); s.AddText("second"); s.Activate(first.Id); int v=s.Version; fail=true; var actions=new Action[] { delegate { s.Create("third"); },delegate { s.Activate(second.Id); },delegate { s.Rename("renamed"); },delegate { s.AddText("added"); },delegate { s.AddImage(Img(1,2)); },delegate { s.Remove("M1"); },delegate { s.Clear(); },delegate { s.Complete("next","answer"); } }; foreach(var action in actions) { bool rejected=false; try { action(); } catch(IOException e) { rejected=true; Assert(!e.Message.Contains("private"),"unsafe failure details"); } Assert(rejected,"failed save accepted"); Same(s,v,first.Id,"material",2,1,1); Assert(s.Sessions.Count==2,"failed create leaked session"); } fail=false; Assert(s.AddText("later").Id=="M2","failed adds consumed ID");
   });
   check("reading model corrupt and oversized stores stay untouched and write disabled",delegate {
    string path=Temp(); try { File.WriteAllText(path,"PRIVATE-CORRUPTED-FILE"); var before=File.ReadAllBytes(path); var s=new ReadingStore(path); Assert(s.IsReadOnly&&!String.IsNullOrEmpty(s.LoadError)&&!s.LoadError.Contains("PRIVATE"),"corrupt file writable"); bool rejected=false; try { s.AddText("new"); } catch(IOException) { rejected=true; } Assert(rejected&&Encoding.UTF8.GetString(File.ReadAllBytes(path))==Encoding.UTF8.GetString(before),"corrupt file overwritten"); using(var stream=new FileStream(path,FileMode.Create)) stream.SetLength((long)ReadingStore.MaxEncryptedBytes+1); var oversized=new ReadingStore(path); Assert(oversized.IsReadOnly&&new FileInfo(path).Length==ReadingStore.MaxEncryptedBytes+1L,"oversized file not preserved"); } finally { if(File.Exists(path)) File.Delete(path); }
   });
   check("reading model twelve MiB image batch survives encryption and reload",delegate {
    string path=Temp(); try { var s=new ReadingStore(path); s.AddImage(PaddedPng(1)); s.AddImage(PaddedPng(2)); var loaded=new ReadingStore(path); var images=loaded.Active.Materials; Assert(!loaded.IsReadOnly&&images.Count==2&&images[0].Image.Png.Length==6*1024*1024&&images[1].Image.Png[images[1].Image.Png.Length-1]==2,"legal image batch lost"); } finally { if(File.Exists(path)) File.Delete(path); }
   });
   check("reading model first add save failure leaves no phantom session or material ID",delegate {
    var s=new ReadingStore("unused",delegate(string path,byte[] bytes) { throw new IOException("sensitive"); }); bool rejected=false; try { s.AddText("first"); } catch(IOException) { rejected=true; } Assert(rejected&&s.Version==0&&s.Active==null&&s.Sessions.Count==0,"failed first add committed");
   });
   check("reading model eight full twelve MiB sessions survive encrypted save and reload",delegate {
    string path=Temp(); try {
     var memory=new ReadingStore(); for(int i=0;i<8;i++) { memory.Create("full "+i); memory.AddImage(PaddedPng(i*2+1)); memory.AddImage(PaddedPng(i*2+2)); }
     var data=new ReadingStore.StoredLibrary { Schema=1,Version=memory.Version,ActiveId=memory.Active.Id,Sessions=new List<ReadingStore.StoredSession>() };
     foreach(var session in memory.Sessions) { var stored=new ReadingStore.StoredSession { Id=session.Id,Title=session.Title,NextMaterialId=session.NextMaterialId,Turns=session.Turns,Materials=new List<ReadingStore.StoredMaterial>() }; foreach(var material in session.Materials) { var image=material.Image; stored.Materials.Add(new ReadingStore.StoredMaterial { Id=material.Id,Image=new ReadingStore.StoredImage { Png=Convert.ToBase64String(image.Png),Width=image.Width,Height=image.Height,Action=image.Action,Question=image.Question } }); } data.Sessions.Add(stored); }
     string json=new JavaScriptSerializer { MaxJsonLength=ReadingStore.MaxJsonBytes }.Serialize(data); var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(json),null,DataProtectionScope.CurrentUser); File.WriteAllBytes(path,bytes); data=null; json=null; bytes=null; memory=null; GC.Collect();
     var loaded=new ReadingStore(path); Assert(!loaded.IsReadOnly&&loaded.Sessions.Count==8,"legal 96 MiB aggregate reload rejected"); loaded.Rename("saved full aggregate"); loaded=null; GC.Collect(); var reopened=new ReadingStore(path); Assert(!reopened.IsReadOnly&&reopened.Active.Title=="saved full aggregate"&&reopened.Sessions.Count==8,"legal aggregate save rejected"); long total=0; foreach(var session in reopened.Sessions) foreach(var material in session.Materials) total+=material.Image.Png.Length; Assert(total==96L*1024*1024,"aggregate image bytes lost");
    } finally { if(File.Exists(path)) File.Delete(path); }
   });
  }
 }
}
