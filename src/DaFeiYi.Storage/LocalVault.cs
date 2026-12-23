using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DaFeiYi.Storage;

public static class LocalVault
{
    public static readonly UTF8Encoding Utf8NoBom = new(false);

    public static readonly JsonSerializerOptions ReadJson = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static readonly JsonSerializerOptions WriteJson = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightTranslate");

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string HistoryPath => Path.Combine(DataDirectory, "history.dat");
    public static string TermsPath => Path.Combine(DataDirectory, "terms.dat");
    public static string ReadingPath => Path.Combine(DataDirectory, "reading-dialogs.dat");
    public static string WebProfilePath => Path.Combine(DataDirectory, "DeepSeekWebProfile");
    public static string WebSessionPath => Path.Combine(DataDirectory, "website-session.dat");

    public static byte[] Sha256Bytes(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));

    public static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string Sha256File(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    public static byte[] Protect(byte[] plain, byte[]? entropy = null) =>
        ProtectedData.Protect(plain, entropy, DataProtectionScope.CurrentUser);

    public static byte[] Unprotect(byte[] cipher, byte[]? entropy = null) =>
        ProtectedData.Unprotect(cipher, entropy, DataProtectionScope.CurrentUser);

    public static byte[] UnprotectFile(string path, int maxBytes, byte[]? entropy = null)
    {
        if (new FileInfo(path).Length > maxBytes) throw new InvalidDataException("文件过大");
        byte[] raw = File.ReadAllBytes(path);
        if (raw.Length > maxBytes) throw new InvalidDataException("文件过大");
        return Unprotect(raw, entropy);
    }

    public static void WriteAtomic(string path, byte[] bytes, string? backupPath = null, bool writeThrough = false)
    {
        string full = Path.GetFullPath(path);
        string? dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = $"{full}.{Guid.NewGuid():N}.tmp";
        try
        {
            var opts = writeThrough ? FileOptions.WriteThrough : FileOptions.None;
            using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, opts))
            {
                s.Write(bytes, 0, bytes.Length);
                s.Flush(true);
            }
            if (File.Exists(full)) File.Replace(temp, full, backupPath);
            else File.Move(temp, full);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }
}
