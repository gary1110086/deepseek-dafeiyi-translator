using System.IO;
using System.Text;
using DaFeiYi.Core;
using DaFeiYi.Storage;
using Xunit;

namespace DaFeiYi.Core.Tests;

public sealed class StorageTests
{
    [Fact(DisplayName = "设置持久化加密 API Key 并完整往返 v2.1 新选项")]
    public void SettingsEncryptAndRoundTrip()
    {
        using var tmp = new TempScope();
        string file = tmp.File("settings.json");

        var s = new AppSettings
        {
            ApiKey = "sk-secret-test-key-12345",
            UiTheme = "ocean",
            ReadingFontFamily = "kaiti",
            ReadingFontSize = 23,
            PaperWatermark = true,
            WatermarkOpacity = 22,
            BackgroundTheme = "portrait",
            PolishStyle = "concise",
            AutoCheckUpdates = false,
            SelectionKey = "Q",
            ClipboardKey = "B",
            OcrKey = "X"
        };
        SettingsStore.Save(s, file);

        string raw = File.ReadAllText(file, Encoding.UTF8);
        Assert.DoesNotContain("sk-secret-test-key-12345", raw);

        var loaded = SettingsStore.Load(file);
        Assert.Equal("sk-secret-test-key-12345", loaded.ApiKey);
        Assert.Equal("ocean", loaded.UiTheme);
        Assert.Equal("kaiti", loaded.ReadingFontFamily);
        Assert.True(loaded.SerifReading);
        Assert.Equal(23, loaded.ReadingFontSize);
        Assert.Equal(22, loaded.WatermarkOpacity);
        Assert.Equal("portrait", loaded.BackgroundTheme);
        Assert.Equal("concise", loaded.PolishStyle);
        Assert.False(loaded.AutoCheckUpdates);
        Assert.Equal("Q", loaded.SelectionKey);
    }

    [Fact(DisplayName = "旧版 v1 设置文件无损迁移并保留加密凭证")]
    public void LegacyV1SettingsMigrateLosslessly()
    {
        using var tmp = new TempScope();
        string file = tmp.File("legacy-settings.json");
        string cipher = Convert.ToBase64String(LocalVault.Protect(Encoding.UTF8.GetBytes("legacy-api-key")));
        File.WriteAllText(file, $$"""
        {"version":2,"service":"api","baseUrl":"https://api.deepseek.com","model":"deepseek-flash","mode":"button","copyApplications":"Obsidian","readingFontSize":14,"targetLanguage":"zh-CN","keyCipher":"{{cipher}}"}
        """, Encoding.UTF8);

        var loaded = SettingsStore.Load(file);
        Assert.Equal("", loaded.LastWarning);
        Assert.Equal("legacy-api-key", loaded.ApiKey);
        Assert.Equal("Obsidian", loaded.CopyApplications);
        Assert.Equal("zh-CN", loaded.TargetLanguage);
        Assert.Equal("system", loaded.UiTheme);
        Assert.True(loaded.AutoCheckUpdates);
        Assert.Equal("noto-serif", loaded.ReadingFontFamily);
    }

    [Fact(DisplayName = "历史缓存按润色风格隔离并持久化追问轮次")]
    public void HistoryIsolatesStylesAndFollowups()
    {
        using var tmp = new TempScope();
        string path = tmp.File("history.dat");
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

    [Fact(DisplayName = "术语库加密落盘、去重并在提示词中隐藏私人笔记")]
    public void TermStoreEncryptionAndReferencePrivacy()
    {
        using var tmp = new TempScope();
        string path = tmp.File("terms.dat");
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

    [Fact(DisplayName = "多材料阅读存储写入失败时完整回滚")]
    public void ReadingStoreAtomicRollback()
    {
        using var tmp = new TempScope();
        string path = tmp.File("reading.dat");
        bool fail = false;
        var store = new ReadingStore(path, (p, b) => { if (fail) throw new IOException("disk full"); LocalVault.WriteAtomic(p, b); });
        store.AddText("Material one");
        store.Complete("What?", "Answer one");
        int v = store.Version;

        fail = true;
        Assert.Throws<IOException>(() => store.AddText("Material two"));
        Assert.Equal(v, store.Version);
        Assert.Single(store.Active!.Materials);

        var reopened = new ReadingStore(path);
        Assert.Single(reopened.Active!.Materials);
        Assert.Single(reopened.Active!.Turns);
    }

    [Fact(DisplayName = "官网会话库主文件损坏时自动从备份恢复")]
    public void WebSessionVaultBackupRecovery()
    {
        using var tmp = new TempScope();
        string path = tmp.File("session.dat");
        var vault = new WebSessionVault(tmp.Dir, path);
        Assert.True(vault.Save("tok-1", "stamp-1"));
        Assert.True(vault.Save("tok-2", "stamp-2"));
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        Assert.True(vault.TryLoad(out var recovered));
        Assert.Equal("tok-1", recovered!.TokenValue);
        Assert.True(vault.Forget());
        Assert.False(vault.TryLoad(out _));
    }
}
