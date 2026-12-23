using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
namespace LightTranslate {
 internal static class QualityChecks {
  internal static void Run(Action<string,Action> check) {
   check("large UTF8 history remains readable and retains newest conversations across restart",delegate {
    string path=Path.Combine(Path.GetTempPath(),"dafeiyi-history-budget-"+Guid.NewGuid().ToString("N")+".dat");
    try {
     var items=new List<SessionCache.Item>(); string answer=new string('译',200000);
     for(int i=0;i<25;i++) items.Add(new SessionCache.Item { Key="seed-"+i,Result=new CachedResult { Source="seed "+i,Answer=answer,Mode="translate" } });
     string json=new JavaScriptSerializer { MaxJsonLength=16*1024*1024 }.Serialize(items);
     File.WriteAllBytes(path,ProtectedData.Protect(Encoding.UTF8.GetBytes(json),null,DataProtectionScope.CurrentUser));
     var cache=new SessionCache(path); if(cache.Recent.Count!=25) throw new Exception("fixture was not readable");
     var settings=new Settings(); for(int i=0;i<6;i++) cache.Store(settings,"new "+i,"translate",answer);
     var reopened=new SessionCache(path);
     if(reopened.LastError.Length>0||reopened.Recent.Count==0||reopened.Recent[0].Source!="new 5") throw new Exception("saved history became unreadable or newest result was lost");
     if(new FileInfo(path).Length>16*1024*1024) throw new Exception("encrypted file exceeds loader budget");
    } finally { if(File.Exists(path)) File.Delete(path); }
   });
  }
 }
}
