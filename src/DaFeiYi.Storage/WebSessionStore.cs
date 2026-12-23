using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DaFeiYi.Storage;

public sealed class WebsiteSessionState
{
    public string TokenValue { get; set; } = "";
    public string DatabaseStamp { get; set; } = "";
}

public sealed class WebSessionVault
{
    private readonly string _path;
    private readonly byte[] _entropy;

    public WebSessionVault(string profile, string path)
    {
        _path = Path.GetFullPath(path);
        _entropy = LocalVault.Sha256Bytes("DaFeiYi website session v1|https://chat.deepseek.com|" + Path.GetFullPath(profile).TrimEnd('\\').ToUpperInvariant());
    }

    public static bool ValidToken(string? token) =>
        !string.IsNullOrWhiteSpace(token) && token.Length <= 65536
        && token.Trim() is not ("null" or "undefined" or "false");

    public bool Save(string token, string stamp)
    {
        if (!ValidToken(token) || string.IsNullOrEmpty(stamp) || stamp.Length > 128) return false;
        try
        {
            byte[] plain = JsonSerializer.SerializeToUtf8Bytes(new WebsiteSessionState { TokenValue = token, DatabaseStamp = stamp }, LocalVault.WriteJson);
            byte[] cipher;
            try { cipher = LocalVault.Protect(plain, _entropy); } finally { Array.Clear(plain); }
            LocalVault.WriteAtomic(_path, cipher, _path + ".bak", true);
            return true;
        }
        catch { return false; }
    }

    public bool TryLoad(out WebsiteSessionState? state)
    {
        state = null;
        foreach (string candidate in new[] { _path, _path + ".bak" })
        {
            try
            {
                if (!File.Exists(candidate)) continue;
                byte[] plain = LocalVault.UnprotectFile(candidate, 131072, _entropy);
                WebsiteSessionState? loaded;
                try { loaded = JsonSerializer.Deserialize<WebsiteSessionState>(plain, LocalVault.ReadJson); }
                finally { Array.Clear(plain); }
                if (loaded is not null && ValidToken(loaded.TokenValue) && !string.IsNullOrEmpty(loaded.DatabaseStamp) && loaded.DatabaseStamp.Length <= 128)
                {
                    state = loaded;
                    return true;
                }
            }
            catch { }
        }
        return false;
    }

    public bool Forget()
    {
        try
        {
            foreach (string c in new[] { _path, _path + ".bak" })
                if (File.Exists(c)) File.Delete(c);
            return true;
        }
        catch { return false; }
    }

    public static string DatabaseStamp(string profile)
    {
        try
        {
            string f = Path.Combine(profile, "EBWebView", "Default", "Local Storage", "leveldb", "CURRENT");
            return File.Exists(f) ? File.GetCreationTimeUtc(f).Ticks.ToString(CultureInfo.InvariantCulture) : "missing";
        }
        catch { return "unreadable"; }
    }
}

public sealed class WebSessionDiagnostics
{
    public const string Build = "session-diagnostics-2";
    private static readonly object Sync = new();
    private static readonly HashSet<string> Allowed = new(
    [
        "app-start", "app-exit", "system-shutdown", "system-logoff",
        "browser-ready", "browser-closed", "browser-exit-normal", "browser-exit-failed", "browser-failed",
        "page-loaded", "page-failed", "connection-ready", "connection-login", "connection-verification",
        "connection-network", "connection-layout", "connection-draft", "connection-loading",
        "connection-unknown", "connection-runtime", "connection-mode",
        "session-saved", "session-restored", "session-forgotten", "session-save-failed"
    ]);

    public sealed class Entry
    {
        public string? Utc { get; set; }
        public string? Event { get; set; }
        public string? Runtime { get; set; }
        public string? ProfileCreatedUtc { get; set; }
        public string? StorageNewestUtc { get; set; }
        public ulong SystemUptimeSeconds { get; set; }
        public bool ProfileExists { get; set; }
        public bool CookiesExist { get; set; }
        public int StorageFiles { get; set; }
        public long StorageBytes { get; set; }
        public bool? InitialTokenPresent { get; set; }
        public bool? CurrentTokenPresent { get; set; }
        public bool RecoveryCorruptionReported { get; set; }
        public bool RecoveryDatabaseCreated { get; set; }
        public bool RecoveryLogRecovered { get; set; }
        public bool RecoveryIoError { get; set; }
        public bool RecoveryLogReadFailed { get; set; }
        public int RecoveryLogsFound { get; set; }
        public long RecoveryDroppedBytes { get; set; }
    }

    private readonly string _profile, _path;
    public WebSessionDiagnostics(string profilePath) { _profile = profilePath; _path = Path.Combine(profilePath, "dafeiyi-session-diagnostics.jsonl"); }

    private static string SafeRuntime(string? v) => v is not null && v.Length <= 48 && Regex.IsMatch(v, @"^\d+(\.\d+){1,5}$") ? v : "";
    private static string? SafeDate(string? v) => v is not null && v.Length <= 40 && DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var p) ? p.ToUniversalTime().ToString("o") : null;

    private List<Entry> ReadSafe()
    {
        var records = new List<Entry>();
        try
        {
            if (!File.Exists(_path) || new FileInfo(_path).Length > 65536) return records;
            foreach (string line in File.ReadLines(_path).Take(256))
            {
                try
                {
                    if (line.Length > 4096) continue;
                    var e = JsonSerializer.Deserialize<Entry>(line, LocalVault.ReadJson);
                    if (e is null || !Allowed.Contains(e.Event ?? "")) continue;
                    e.Utc = SafeDate(e.Utc);
                    if (e.Utc is null) continue;
                    e.Runtime = SafeRuntime(e.Runtime);
                    e.ProfileCreatedUtc = SafeDate(e.ProfileCreatedUtc);
                    e.StorageNewestUtc = SafeDate(e.StorageNewestUtc);
                    e.StorageFiles = Math.Clamp(e.StorageFiles, 0, 512);
                    e.StorageBytes = Math.Max(0, e.StorageBytes);
                    e.RecoveryLogsFound = Math.Clamp(e.RecoveryLogsFound, 0, 2);
                    e.RecoveryDroppedBytes = Math.Max(0, e.RecoveryDroppedBytes);
                    records.Add(e);
                }
                catch { }
            }
        }
        catch { }
        return records.Skip(Math.Max(0, records.Count - 64)).ToList();
    }

    public static void ReadRecovery(string storage, Entry e)
    {
        foreach (string name in new[] { "LOG.old", "LOG" })
        {
            string file = Path.Combine(storage, name);
            if (!File.Exists(file)) continue;
            e.RecoveryLogsFound++;
            try
            {
                string text;
                using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (s.Length > 2 * 1024 * 1024) { e.RecoveryLogReadFailed = true; continue; }
                using var r = new StreamReader(s);
                text = r.ReadToEnd();
                e.RecoveryCorruptionReported |= Regex.IsMatch(text, "corruption", RegexOptions.IgnoreCase);
                e.RecoveryDatabaseCreated |= Regex.IsMatch(text, "Creating DB", RegexOptions.IgnoreCase);
                e.RecoveryLogRecovered |= Regex.IsMatch(text, @"Recovering log #\d+", RegexOptions.IgnoreCase);
                e.RecoveryIoError |= Regex.IsMatch(text, "IO error|I/O error|Access is denied|Permission denied", RegexOptions.IgnoreCase);
                foreach (Match m in Regex.Matches(text, @"dropping\s+(\d{1,12})\s+bytes", RegexOptions.IgnoreCase))
                    e.RecoveryDroppedBytes += long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            catch { e.RecoveryLogReadFailed = true; }
        }
    }

    public void Record(string eventName, bool? initial = null, bool? current = null, string runtime = "")
    {
        if (!Allowed.Contains(eventName)) return;
        lock (Sync)
        {
            try
            {
                var e = new Entry
                {
                    Utc = DateTimeOffset.UtcNow.ToString("o"),
                    Event = eventName,
                    Runtime = SafeRuntime(runtime),
                    InitialTokenPresent = initial,
                    CurrentTokenPresent = current,
                    SystemUptimeSeconds = (ulong)Environment.TickCount64 / 1000
                };
                string root = Path.Combine(_profile, "EBWebView");
                e.ProfileExists = Directory.Exists(root);
                if (e.ProfileExists) e.ProfileCreatedUtc = Directory.GetCreationTimeUtc(root).ToString("o");
                e.CookiesExist = File.Exists(Path.Combine(root, "Default", "Network", "Cookies"));
                string storage = Path.Combine(root, "Default", "Local Storage", "leveldb");
                if (Directory.Exists(storage))
                {
                    foreach (string file in Directory.EnumerateFiles(storage).Take(512))
                    {
                        var info = new FileInfo(file);
                        e.StorageFiles++;
                        e.StorageBytes += info.Length;
                        string ts = info.LastWriteTimeUtc.ToString("o");
                        if (e.StorageNewestUtc is null || string.CompareOrdinal(ts, e.StorageNewestUtc) > 0) e.StorageNewestUtc = ts;
                    }
                }
                ReadRecovery(storage, e);
                var records = ReadSafe();
                records.Add(e);
                if (records.Count > 64) records.RemoveAt(0);
                Directory.CreateDirectory(_profile);
                File.WriteAllLines(_path, records.Select(x => JsonSerializer.Serialize(x, LocalVault.WriteJson)), LocalVault.Utf8NoBom);
            }
            catch { }
        }
    }

    public string Export()
    {
        lock (Sync)
            return string.Join("\n", ReadSafe().Select(x => JsonSerializer.Serialize(x, LocalVault.WriteJson)));
    }
}
