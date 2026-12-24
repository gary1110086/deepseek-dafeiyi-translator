using System.IO;
using System.Text;
using DaFeiYi.Core;
using DaFeiYi.Storage;
using Xunit;

namespace DaFeiYi.Tests;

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
            BackgroundTheme = "wave",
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
        Assert.Equal("wave", loaded.BackgroundTheme);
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

    [Fact(DisplayName = "搜索与外部 Agent 密钥经 DPAPI 加密持久化，且历史记录保留参考来源与轨迹")]
    public void SearchAndAgentSecretsEncryptedRoundTripAndHistorySources()
    {
        using var tmp = new TempScope();
        string settingsFile = tmp.File("settings.json");

        var s = new AppSettings
        {
            ApiKey = "sk-main-test",
            ExplainStrategy = ExplainStrategy.Search,
            SearchEngine = SearchEngineKind.Tavily,
            SearchApiKey = "tvly-secret-999",
            SearchBaseUrl = "http://127.0.0.1:8888",
            SearchIncludeAcademic = false,
            SearchAllowPageRead = false,
            ActiveAgentId = "custom-http"
        };
        s.Agents.Add(new AgentProfile
        {
            Id = "custom-http",
            Name = "Perplexity 外部研究",
            Kind = AgentKind.Http,
            Endpoint = "https://api.example.com/v1",
            Model = "sonar-pro",
            ApiKey = "sk-agent-888",
            SystemPrompt = "Answer with citations.",
            TimeoutSeconds = 110
        });
        s.Agents.Add(new AgentProfile
        {
            Id = "custom-cli",
            Name = "Codex CLI",
            Kind = AgentKind.Cli,
            Command = "codex",
            Arguments = "exec -",
            UseStdin = true
        });
        SettingsStore.Save(s, settingsFile);

        string rawJson = File.ReadAllText(settingsFile, Encoding.UTF8);
        Assert.DoesNotContain("tvly-secret-999", rawJson);
        Assert.DoesNotContain("sk-agent-888", rawJson);

        var loaded = SettingsStore.Load(settingsFile);
        Assert.Equal(ExplainStrategy.Search, loaded.ExplainStrategy);
        Assert.Equal(SearchEngineKind.Tavily, loaded.SearchEngine);
        Assert.Equal("tvly-secret-999", loaded.SearchApiKey);
        Assert.Equal("http://127.0.0.1:8888", loaded.SearchBaseUrl);
        Assert.False(loaded.SearchIncludeAcademic);
        Assert.False(loaded.SearchAllowPageRead);
        Assert.Equal("custom-http", loaded.ActiveAgentId);
        var loadedHttp = Assert.Single(loaded.Agents, a => a.Id == "custom-http");
        Assert.Equal("sk-agent-888", loadedHttp.ApiKey);
        Assert.Equal("sonar-pro", loadedHttp.Model);
        var loadedCli = Assert.Single(loaded.Agents, a => a.Id == "custom-cli");
        Assert.Equal("codex", loadedCli.Command);
        Assert.Equal("exec -", loadedCli.Arguments);

        // History cache isolates explain strategies and preserves clickable sources + trace summary
        string histFile = tmp.File("history.dat");
        var hist = new HistoryStore(histFile);
        var fastSet = new AppSettings { ExplainStrategy = ExplainStrategy.Fast };
        var webSet = new AppSettings { ExplainStrategy = ExplainStrategy.Search };
        hist.Store(fastSet, "SOT", TranslateMode.Explain, "速解答案");
        hist.Store(webSet, "SOT", TranslateMode.Explain, "联网答案 [1]",
            sources:
            [
                new SearchSource(1, "SOT Review", "https://arxiv.org/abs/2401.00001", "arxiv.org", "paper", "2024"),
                new SearchSource(2, "Bad Link", "javascript:alert(1)", "bad", "web")
            ],
            traceSummary: "已联网查证 · 1 条来源");

        Assert.True(hist.TryGet(fastSet, "SOT", TranslateMode.Explain, out var fastHit));
        Assert.Equal("速解答案", fastHit!.Answer);
        Assert.Empty(fastHit.Sources);

        var reopened = new HistoryStore(histFile);
        Assert.True(reopened.TryGet(webSet, "SOT", TranslateMode.Explain, out var webHit));
        Assert.Equal("联网答案 [1]", webHit!.Answer);
        Assert.Equal("已联网查证 · 1 条来源", webHit.TraceSummary);
        var onlySafe = Assert.Single(webHit.Sources);
        Assert.Equal("https://arxiv.org/abs/2401.00001", onlySafe.Url);
    }
}
