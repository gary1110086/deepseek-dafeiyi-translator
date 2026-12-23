using System;
using System.Diagnostics;
using System.IO;
using System.Web.Script.Serialization;
[assembly:System.Reflection.AssemblyVersion("1.2.1.0")]
[assembly:System.Reflection.AssemblyFileVersion("1.2.1.0")]
namespace LightTranslate {
    // Optional local verification receipt. No account, URL, token, or page content is written.
    internal static class StartupReceipt {
        internal static string Path;
        internal static void Write(bool? saved) {
            if(string.IsNullOrEmpty(Path)) return;
            try {
                File.WriteAllText(Path,new JavaScriptSerializer().Serialize(new {version=ProductLanguage.Version,build="local-image-ingest-1",processId=Process.GetCurrentProcess().Id,utc=DateTime.UtcNow.ToString("o"),sessionSaved=saved}));
            } catch { }
        }
    }
}
