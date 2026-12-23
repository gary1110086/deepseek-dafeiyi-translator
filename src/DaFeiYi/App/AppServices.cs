using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.0.0")]

namespace LightTranslate {
    internal static class StartupReceipt {
        internal static string Path;
        internal static void Write(bool? saved) {
            if (string.IsNullOrEmpty(Path)) return;
            try { File.WriteAllText(Path, LocalStore.Json().Serialize(new { version = ProductLanguage.Version, build = "dafeiyi-v1.3", processId = Process.GetCurrentProcess().Id, utc = DateTime.UtcNow.ToString("o"), sessionSaved = saved })); } catch { }
        }
    }

    internal sealed class HotkeyRegistration {
        public int SelectionId { get; private set; }
        public bool Ready { get; private set; }
        public string Notice { get; private set; }
        public IList<int> RegisteredIds { get; private set; }
        public string SelectionLabel { get; private set; }
        public string ClipboardLabel { get; private set; }
        public string OcrLabel { get; private set; }

        static uint KeyCode(string letter, uint fallback) {
            letter = (letter ?? "").Trim().ToUpperInvariant();
            return letter.Length == 1 && letter[0] >= 'A' && letter[0] <= 'Z' ? (uint)letter[0] : fallback;
        }
        static string Label(uint code) { return "Ctrl+Alt+" + (char)code; }

        internal static HotkeyRegistration Register(Func<int, uint, bool> claim) {
            return RegisterCustom(claim, "D", "V", "S");
        }

        internal static HotkeyRegistration RegisterCustom(Func<int, uint, bool> claim, string selKey, string clipKey, string ocrKey) {
            var ids = new List<int>(); var messages = new List<string>();
            uint preferredSel = KeyCode(selKey, 0x44), clip = KeyCode(clipKey, 0x56), ocr = KeyCode(ocrKey, 0x53);
            uint[] fallbacks = preferredSel == 0x44 ? new uint[] { 0x44, 0x54, 0x51 } : new uint[] { preferredSel, 0x54, 0x51, 0x44 };
            int[] slotIds = preferredSel == 0x44 ? new[] { 1, 4, 5 } : new[] { 1, 4, 5, 6 };
            int selectionId = 0; uint activeSel = preferredSel;
            var missed = new List<string>();
            for (int i = 0; i < fallbacks.Length; i++) {
                if (i > 0 && Array.IndexOf(fallbacks, fallbacks[i], 0, i) >= 0) continue;
                if (claim(slotIds[i], fallbacks[i])) {
                    selectionId = slotIds[i]; activeSel = fallbacks[i]; ids.Add(slotIds[i]);
                    if (missed.Count > 0) messages.Add(string.Join(" 与 ", missed) + " 被其他程序占用，选中文字已自动改用 " + Label(activeSel));
                    break;
                }
                missed.Add(Label(fallbacks[i]));
            }
            if (selectionId == 0) messages.Add(string.Join("、", missed.Take(Math.Max(0, missed.Count - 1))) + (missed.Count > 1 ? " 与 " : "") + missed.Last() + " 均被其他程序占用");
            bool v = claim(2, clip); if (v) ids.Add(2); else messages.Add(Label(clip) + " 被其他程序占用");
            bool s = claim(3, ocr); if (s) ids.Add(3); else messages.Add(Label(ocr) + " 被其他程序占用");
            bool ready = selectionId != 0 && v && s;
            string notice = messages.Count == 0 ? "" : string.Join("；", messages) + "。";
            if (!ready) notice += "也可从托盘或浮窗使用对应功能。";
            return new HotkeyRegistration {
                SelectionId = selectionId, Ready = ready, Notice = notice, RegisteredIds = ids.AsReadOnly(),
                SelectionLabel = Label(activeSel), ClipboardLabel = Label(clip), OcrLabel = Label(ocr)
            };
        }
    }

    internal sealed class ReleaseUpdate {
        internal string Version, ArchiveUrl, SumsUrl;
        internal bool Available { get { return new Version(Version) > new Version(ProductLanguage.Version); } }
        internal string ArchiveName { get { return "DaFeiYi-Windows-x64-v" + Version + ".zip"; } }
    }
    internal sealed class PreparedUpdate { internal string Package, Work; }

    internal static class AppUpdates {
        internal const string LatestApi = "https://api.github.com/repositories/1404583974/releases/latest";
        internal const string LatestPage = "https://github.com/gary1110086/dafeiyi/releases/latest";
        static readonly string[] ProgramFiles = { "轻译.exe", "轻译.exe.config", "setup.ps1", "update-install.ps1", "README.md", "README.en.md", "LICENSE", "THIRD_PARTY_NOTICES.md", "SECURITY.md", "安装到桌面.cmd", "安装并开机启动.cmd", "distribution-manifest.json" };
        static readonly string[] ProtectedStores = { "settings.json", "history.dat", "terms.dat", "reading-dialogs.dat", "website-session.dat", "website-session.dat.bak" };
        static readonly string[] TrustedHosts = { "api.github.com", "github.com", "release-assets.githubusercontent.com", "objects.githubusercontent.com" };

        internal static bool AllowedFile(string relative) {
            if (string.IsNullOrEmpty(relative) || relative.Contains("\\") || relative.StartsWith("/") || relative.Split('/').Any(x => x == ".." || x == "." || x.Length == 0) || relative.Contains(":")) return false;
            if (ProtectedStores.Contains(Path.GetFileName(relative), StringComparer.OrdinalIgnoreCase)) return false;
            return ProgramFiles.Contains(relative, StringComparer.OrdinalIgnoreCase) || (!relative.Contains("/") && relative.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) || relative.StartsWith("Assets/", StringComparison.Ordinal) || relative.StartsWith("Libraries/", StringComparison.Ordinal);
        }
        internal static string Hash(string path) { return LocalStore.Sha256File(path); }
        static Uri Trusted(string text) {
            Uri uri;
            if (!Uri.TryCreate(text, UriKind.Absolute, out uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0 || !TrustedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("更新下载地址无效。");
            return uri;
        }
        static async Task Download(string url, string path, long limit, Action<long, long> progress, CancellationToken token) {
            Uri uri = Trusted(url);
            for (int redirects = 0; redirects < 6; redirects++) {
                token.ThrowIfCancellationRequested();
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.AllowAutoRedirect = false; req.UserAgent = "DaFeiYi/" + ProductLanguage.Version; req.Timeout = 20000; req.ReadWriteTimeout = 60000;
                using (token.Register(req.Abort)) using (var res = (HttpWebResponse)await req.GetResponseAsync()) {
                    if ((int)res.StatusCode >= 300 && (int)res.StatusCode < 400) { uri = Trusted(new Uri(uri, res.Headers["Location"]).AbsoluteUri); continue; }
                    if (res.StatusCode != HttpStatusCode.OK || res.ContentLength > limit) throw new InvalidOperationException("更新文件大小或服务器响应无效。");
                    using (var input = res.GetResponseStream()) using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true)) {
                        var buf = new byte[65536]; long total = 0; int count;
                        while ((count = await input.ReadAsync(buf, 0, buf.Length, token)) > 0) {
                            total += count; if (total > limit) throw new InvalidOperationException("更新文件超过大小限制。");
                            await output.WriteAsync(buf, 0, count, token); if (progress != null) progress(total, res.ContentLength);
                        }
                    }
                    return;
                }
            }
            throw new InvalidOperationException("更新下载重定向过多。");
        }
        static async Task<string> Text(string url, int limit, CancellationToken token) {
            string path = Path.Combine(Path.GetTempPath(), "DaFeiYi-update-" + Guid.NewGuid().ToString("N") + ".txt");
            try { await Download(url, path, limit, null, token); return File.ReadAllText(path, Encoding.UTF8); } finally { if (File.Exists(path)) File.Delete(path); }
        }
        internal static async Task<ReleaseUpdate> Check(CancellationToken token) {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            return ParseRelease(await Text(LatestApi, 1024 * 1024, token));
        }
        internal static ReleaseUpdate ParseRelease(string json) {
            var data = LocalStore.Json().DeserializeObject(json) as Dictionary<string, object>;
            if (data == null || !data.ContainsKey("draft") || !data.ContainsKey("prerelease") || !data.ContainsKey("tag_name") || !data.ContainsKey("html_url") || !data.ContainsKey("assets") || Convert.ToBoolean(data["draft"]) || Convert.ToBoolean(data["prerelease"]))
                throw new InvalidOperationException("未找到正式版本。");
            string tag = Convert.ToString(data["tag_name"]); Version ver;
            if (!Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+$") || !Version.TryParse(tag.Substring(1), out ver)) throw new InvalidOperationException("版本号格式无效。");
            string page = Convert.ToString(data["html_url"]); Uri pageUri = Trusted(page);
            var repo = Regex.Match(page, @"^https://github\.com/gary1110086/([A-Za-z0-9_.-]+)/releases/tag/" + Regex.Escape(tag) + "$");
            if (pageUri.Host != "github.com" || !repo.Success) throw new InvalidOperationException("更新版本来源无效。");
            string root = "https://github.com/gary1110086/" + repo.Groups[1].Value + "/releases/download/" + tag + "/";
            var update = new ReleaseUpdate { Version = tag.Substring(1) };
            foreach (var asset in (data["assets"] as object[]) ?? new object[0]) {
                var row = asset as Dictionary<string, object>; if (row == null || !row.ContainsKey("name") || !row.ContainsKey("browser_download_url")) continue;
                string name = Convert.ToString(row["name"]), url = Convert.ToString(row["browser_download_url"]);
                if (url != root + name) continue;
                if (name == update.ArchiveName) update.ArchiveUrl = url;
                if (name == "SHA256SUMS.txt") update.SumsUrl = url;
            }
            if (update.ArchiveUrl == null || update.SumsUrl == null) throw new InvalidOperationException("正式版本的安装包或校验文件尚未就绪。");
            return update;
        }
        internal static string StageArchive(string archive, string expectedHash, string work, string version) {
            if (!Regex.IsMatch(expectedHash ?? "", @"^[a-fA-F0-9]{64}$") || !string.Equals(Hash(archive), expectedHash, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("更新包校验失败，旧版未被修改。");
            string root = Path.GetFullPath(Path.Combine(work, "extracted")); var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
            using (var zip = ZipFile.OpenRead(archive)) {
                foreach (var e in zip.Entries) {
                    string name = e.FullName; if (!name.StartsWith("DaFeiYi-Windows-x64/", StringComparison.Ordinal) || name.Contains("\\")) throw new InvalidOperationException("更新包路径无效。");
                    if (name.EndsWith("/")) continue;
                    string rel = name.Substring("DaFeiYi-Windows-x64/".Length);
                    if (!AllowedFile(rel) || !entries.Add(rel) || (e.ExternalAttributes >> 16 & 0xF000) == 0xA000) throw new InvalidOperationException("更新包含有不允许的文件。");
                    total += e.Length; if (e.Length > 256L * 1024 * 1024 || total > 600L * 1024 * 1024) throw new InvalidOperationException("解压文件超过大小限制。");
                }
                Directory.CreateDirectory(root);
                foreach (var e in zip.Entries) {
                    if (e.FullName.EndsWith("/")) continue;
                    string p = Path.GetFullPath(Path.Combine(root, e.FullName.Substring("DaFeiYi-Windows-x64/".Length)));
                    if (!p.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("更新包路径越界。");
                    Directory.CreateDirectory(Path.GetDirectoryName(p)); e.ExtractToFile(p, false);
                }
            }
            ValidatePackage(root, version); return root;
        }
        internal static void ValidatePackage(string root, string version) {
            var data = LocalStore.Json().DeserializeObject(File.ReadAllText(Path.Combine(root, "distribution-manifest.json"), Encoding.UTF8)) as Dictionary<string, object>;
            if (data == null || Convert.ToString(data["version"]) != version) throw new InvalidOperationException("更新包版本与清单不一致。");
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in (data["files"] as object[]) ?? new object[0]) {
                var file = entry as Dictionary<string, object>; string rel = file == null ? null : Convert.ToString(file["path"]);
                if (!AllowedFile(rel) || rel == "distribution-manifest.json" || !listed.Add(rel)) throw new InvalidOperationException("更新清单含有不允许的路径。");
                string path = Path.Combine(root, rel);
                if (!File.Exists(path) || !string.Equals(Hash(path), Convert.ToString(file["sha256"]), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("更新文件校验失败，旧版未被修改。");
            }
            if (!listed.Contains("轻译.exe") || !listed.Contains("轻译.exe.config") || !listed.Contains("update-install.ps1")) throw new InvalidOperationException("更新包缺少必要程序文件。");
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) {
                string rel = file.Substring(root.Length + 1).Replace('\\', '/');
                if (rel != "distribution-manifest.json" && !listed.Contains(rel)) throw new InvalidOperationException("更新包存在未列出的文件。");
            }
        }
        internal static async Task<PreparedUpdate> Prepare(ReleaseUpdate release, Action<long, long> progress, CancellationToken token) {
            string sums = await Text(release.SumsUrl, 65536, token);
            var m = Regex.Match(sums, @"(?m)^([a-fA-F0-9]{64})\s+" + Regex.Escape(release.ArchiveName) + @"\s*$");
            if (!m.Success) throw new InvalidOperationException("安装包校验记录缺失。");
            string work = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DaFeiYiUpdates", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work); string archive = Path.Combine(work, "update.zip");
            await Download(release.ArchiveUrl, archive, 256L * 1024 * 1024, progress, token); token.ThrowIfCancellationRequested();
            string root = await Task.Run(() => StageArchive(archive, m.Groups[1].Value, work, release.Version), token); token.ThrowIfCancellationRequested();
            return new PreparedUpdate { Work = work, Package = root };
        }
        static string Quote(string value) { if (value.Contains("\"") || value.Contains("\r") || value.Contains("\n")) throw new InvalidOperationException("更新路径无效。"); return "\"" + value + "\""; }
        internal static void Install(PreparedUpdate update) {
            string current = Path.GetDirectoryName(typeof(Program).Assembly.Location), script = Path.Combine(current, "update-install.ps1"), copy = Path.Combine(update.Work, "apply-update.ps1");
            File.Copy(script, copy, false);
            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -ExecutionPolicy Bypass -File " + Quote(copy) + " -PackageDirectory " + Quote(update.Package) + " -InstallDirectory " + Quote(current) + " -WaitProcessId " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            using (var child = Process.Start(start)) { if (child == null) throw new InvalidOperationException("更新安装器未能启动。"); }
            System.Windows.Application.Current.Shutdown();
        }
    }
}
