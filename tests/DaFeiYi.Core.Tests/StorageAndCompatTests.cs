using System.IO;
using System.Text;
using DaFeiYi.Core;
using DaFeiYi.Storage;
using Xunit;

namespace DaFeiYi.Core.Tests;

public sealed class StorageAndCompatTests
{
    private static string TempDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "DaFeiYi-v2-Tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void SettingsEncryptsApiKeyAndRoundTripsV2Options()
    {
        string dir = TempDir();
        try
        {
            string file = Path.Combine(dir, "settings.json");
            var s = new AppSettings
            {
                ApiKey = "sk-secret-test-key-12345",
                UiTheme = "paper",
                SerifReading = false,
                PaperWatermark = false,
                TargetLanguage = "auto",
                PolishStyle = "concise",
                SelectionKey = "Q",
                ClipboardKey = "B",
                OcrKey = "X"
            };
            SettingsStore.Save(s, file);
            string raw = File.ReadAllText(file, Encoding.UTF8);
            Assert.DoesNotContain("sk-secret-test-key-12345", raw);

            var loaded = SettingsStore.Load(file);
            Assert.Equal("sk-secret-test-key-12345", loaded.ApiKey);
            Assert.Equal("paper", loaded.UiTheme);
            Assert.False(loaded.SerifReading);
            Assert.Equal("system", loaded.ReadingFontFamily);
            Assert.False(loaded.PaperWatermark);
            Assert.Equal("concise", loaded.PolishStyle);
            Assert.Equal("Q", loaded.SelectionKey);

            // v2.1 ocean skin + custom font + watermark opacity round-trip
            s.UiTheme = "ocean";
            s.ReadingFontFamily = "kaiti";
            s.ReadingFontSize = 23;
            s.PaperWatermark = true;
            s.WatermarkOpacity = 22;
            s.BackgroundTheme = "portrait";
            s.AutoCheckUpdates = false;
            SettingsStore.Save(s, file);

            var v21 = SettingsStore.Load(file);
            Assert.Equal("ocean", v21.UiTheme);
            Assert.Equal("kaiti", v21.ReadingFontFamily);
            Assert.True(v21.SerifReading);
            Assert.Equal(23, v21.ReadingFontSize);
            Assert.Equal(22, v21.WatermarkOpacity);
            Assert.Equal("portrait", v21.BackgroundTheme);
            Assert.False(v21.AutoCheckUpdates);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void LegacyV1SettingsFileLoadsLosslessly()
    {
        string dir = TempDir();
        try
        {
            string file = Path.Combine(dir, "legacy-settings.json");
            string cipher = Convert.ToBase64String(LocalVault.Protect(Encoding.UTF8.GetBytes("legacy-api-key")));
            File.WriteAllText(file, $$"""
            {"version":2,"service":"api","baseUrl":"https://api.deepseek.com","model":"deepseek-flash","mode":"button","copyApplications":"Obsidian","readingFontSize":14,"targetLanguage":"zh-CN","keyCipher":"{{cipher}}"}
            """, Encoding.UTF8);

            var loaded = SettingsStore.Load(file);
            Assert.Equal("", loaded.LastWarning);
            Assert.Equal("legacy-api-key", loaded.ApiKey);
            Assert.Equal("Obsidian", loaded.CopyApplications);
            Assert.Equal("zh-CN", loaded.TargetLanguage);
            Assert.Equal("system", loaded.UiTheme); // cleanly defaulted for v2
            Assert.True(loaded.SerifReading);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void RealUserDataFilesDecryptCleanlyReadOnly()
    {
        // Read-only verification against real user data files (NEVER writes or mutates!)
        if (File.Exists(LocalVault.SettingsPath))
        {
            var s = SettingsStore.Load(LocalVault.SettingsPath);
            Assert.Equal("", s.LastWarning);
        }
        if (File.Exists(LocalVault.HistoryPath))
        {
            var h = new HistoryStore(LocalVault.HistoryPath);
            Assert.Equal("", h.LastError);
        }
        if (File.Exists(LocalVault.TermsPath))
        {
            var t = new TermStore(LocalVault.TermsPath);
            Assert.Equal("", t.LastError);
        }
    }

    [Fact]
    public void HistoryIsolatesPolishStylesAndPersistsFollowups()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "history.dat");
            var s = new AppSettings { PolishStyle = "academic" };
            var store = new HistoryStore(path);
            var entry = store.Store(s, "raw sentence", TranslateMode.Polish, "Academic result.");
            Assert.NotNull(entry);
            store.AppendFollowup(entry, "Shorter?", "Brief academic result.");

            s.PolishStyle = "concise";
            Assert.False(store.TryGet(s, "raw sentence", TranslateMode.Polish, out _));

            var reopened = new HistoryStore(path);
            s.PolishStyle = "academic";
            Assert.True(reopened.TryGet(s, "raw sentence", TranslateMode.Polish, out var hit));
            Assert.Single(hit!.Turns);
            Assert.Equal("Brief academic result.", hit.Turns[0].Answer);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void TermStorePersistsEncryptedAndBuildsReference()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "terms.dat");
            var store = new TermStore(path);
            var saved = store.SaveTerm(null, "lattice", "点阵", "crystal lattice", "personal note", "晶格");
            Assert.NotEmpty(saved.Id);
            Assert.Throws<ArgumentException>(() => store.SaveTerm(null, "LATTICE", "dup", "", "", ""));

            var reopened = new TermStore(path);
            Assert.Equal(1, reopened.Count);
            string reference = reopened.BuildReference("The crystal lattice vibrates.");
            Assert.Contains("晶格", reference);
            Assert.DoesNotContain("personal note", reference);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ReadingStorePersistsAndRollsBackFailedCommit()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "reading.dat");
            bool fail = false;
            var store = new ReadingStore(path, (p, b) => { if (fail) throw new IOException("disk full"); LocalVault.WriteAtomic(p, b); });
            store.AddText("Material one");
            store.Complete("What?", "Answer one");
            int v = store.Version;
            fail = true;
            Assert.Throws<IOException>(() => store.AddText("Material two"));
            Assert.Equal(v, store.Version);
            Assert.Single(store.Active!.Materials);
            Assert.Single(store.Active!.Turns);

            var reopened = new ReadingStore(path);
            Assert.Single(reopened.Active!.Materials);
            Assert.Single(reopened.Active!.Turns);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void WebSessionVaultRecoversFromBackupAndForgetsCleanly()
    {
        string dir = TempDir();
        try
        {
            string path = Path.Combine(dir, "session.dat");
            var vault = new WebSessionVault(dir, path);
            Assert.True(vault.Save("tok-1", "stamp-1"));
            Assert.True(vault.Save("tok-2", "stamp-2"));
            File.WriteAllBytes(path, [1, 2, 3, 4]); // corrupt primary
            Assert.True(vault.TryLoad(out var recovered));
            Assert.Equal("tok-1", recovered!.TokenValue);
            Assert.True(vault.Forget());
            Assert.False(vault.TryLoad(out _));
        }
        finally { Directory.Delete(dir, true); }
    }
}
