using DaFeiYi.Core;
using Xunit;

namespace DaFeiYi.Tests;

public sealed class CoreTests
{
    [Theory(DisplayName = "中英智能互译按原文语种自动切换方向")]
    [InlineData("今天天气很好，我们去散步吧。", "en", "中 → 英", true)]
    [InlineData("Spin-orbit torque enables deterministic switching.", "zh-CN", "英 → 中", false)]
    public void BilingualAutoDirection(string source, string expectedTarget, string expectedMeta, bool expectsEnglishDirective)
    {
        var s = new AppSettings { TargetLanguage = "auto" };
        Assert.Equal(expectedTarget, LanguageEngine.EffectiveTarget(s, source, TranslateMode.Translate));
        Assert.Equal(expectedMeta, LanguageEngine.DirectionMeta(s, source, TranslateMode.Translate));
        string directive = LanguageEngine.OutputDirective(s, source, TranslateMode.Translate);
        Assert.Equal(expectsEnglishDirective, directive.Contains("Output language: English"));
    }

    [Fact(DisplayName = "润色模式严格保持原语言并注入风格指令")]
    public void PolishPreservesOriginalLanguage()
    {
        var s = new AppSettings { TargetLanguage = "en", PolishStyle = "academic" };
        Assert.Equal("source", LanguageEngine.EffectiveTarget(s, "这是一段草稿", TranslateMode.Polish));
        Assert.Equal("", LanguageEngine.OutputDirective(s, "这是一段草稿", TranslateMode.Polish));
        string sys = PromptEngine.BuildSystemPrompt(s, "这是一段草稿", TranslateMode.Polish);
        Assert.Contains("保持原语言", sys);
        Assert.Contains("学术专业", sys);
        Assert.Contains("原语言 · 学术", LanguageEngine.DirectionMeta(s, "草稿", TranslateMode.Polish));
    }

    [Theory(DisplayName = "字体预设与自定义系统字体解析与回退")]
    [InlineData("noto-serif", "Noto Serif SC", "思源宋体", true)]
    [InlineData("kaiti", "KaiTi", "温润楷体", true)]
    [InlineData("mono", "Cascadia Code", "技术等宽", false)]
    [InlineData("Cambria", "Cambria,", "Cambria", true)]
    public void FontPresetsResolveAndFallback(string id, string expectedInStack, string expectedLabel, bool expectedSerif)
    {
        string stack = FontPresets.ResolveStack(id);
        Assert.Contains(expectedInStack, stack);
        Assert.Contains("Microsoft YaHei UI", stack);
        Assert.Equal(expectedLabel, FontPresets.DisplayName(id));
        Assert.Equal(expectedSerif, FontPresets.IsSerifPreset(id));
    }

    [Fact(DisplayName = "配置归一化约束字号、透明度与装饰风格迁移")]
    public void SettingsNormalizationClampsBounds()
    {
        var s = new AppSettings { UiTheme = "ocean", ReadingFontFamily = "kaiti", ReadingFontSize = 28, WatermarkOpacity = 90, BackgroundTheme = "portrait" };
        s.Normalize();
        Assert.Equal("ocean", s.UiTheme);
        Assert.Equal("kaiti", s.ReadingFontFamily);
        Assert.True(s.SerifReading);
        Assert.Equal(24, s.ReadingFontSize);
        Assert.Equal(35, s.WatermarkOpacity);
        Assert.Equal("cutout", s.BackgroundTheme); // legacy portrait migrates cleanly to pure-alpha cutout

        var legacy = new AppSettings { BackgroundTheme = "thinking" };
        legacy.Normalize();
        Assert.Equal("peek", legacy.BackgroundTheme); // legacy opaque sticker migrates cleanly to window-peeking DaFeiYi
    }

    [Fact(DisplayName = "快捷键被占用时自动静默顺延至可用按键")]
    public void HotkeyPlannerAutoFallback()
    {
        var plan = HotkeyPlanner.Register((_, vk) => vk is not (0x44 or 0x54), "D", "V", "S");
        Assert.True(plan.Ready);
        Assert.Equal("Ctrl+Alt+Q", plan.SelectionLabel);
        Assert.Equal("Ctrl+Alt+V", plan.ClipboardLabel);
        Assert.Equal("Ctrl+Alt+S", plan.OcrLabel);
        Assert.Contains("Ctrl+Alt+D", plan.Notice);
        Assert.Contains("Ctrl+Alt+Q", plan.Notice);
    }

    [Fact(DisplayName = "术语匹配优先最长词组并尊重英文词边界")]
    public void TermMatcherLongestPhraseAndBoundaries()
    {
        var matcher = new TermMatcher([
            new TermEntry { Id = "1", Term = "torque", Explanation = "力矩" },
            new TermEntry { Id = "2", Term = "spin-orbit torque", Explanation = "自旋轨道力矩" },
            new TermEntry { Id = "3", Term = "orb", Explanation = "球" }
        ]);
        var matches = matcher.Find("spin-orbit torque drives switching.");
        Assert.Single(matches);
        Assert.Equal("2", matches[0].Entry.Id);
    }

    [Fact(DisplayName = "朗读文本清洗去除公式、链接与 Markdown 标记")]
    public void SpeechTextSanitization()
    {
        string cleaned = SpeechText.Prepare("## Heading\nSee **lattice** $E=mc^2$ at https://example.com/a", true);
        Assert.Contains("Heading", cleaned);
        Assert.Contains("lattice", cleaned);
        Assert.DoesNotContain("mc^2", cleaned);
        Assert.DoesNotContain("https://", cleaned);
        Assert.True(SpeechText.HasChinese("晶格 lattice"));
        Assert.False(SpeechText.HasChinese("lattice"));
    }

    [Fact(DisplayName = "接口地址校验、选区长度限制与边缘探头动画策略")]
    public void SecurityAndInteractionPolicies()
    {
        Assert.Throws<ArgumentException>(() => PromptEngine.ValidateEndpoint("http://example.com/v1"));
        Assert.Equal("http://127.0.0.1:8080/v1/chat/completions", PromptEngine.ValidateEndpoint("http://127.0.0.1:8080/v1").AbsoluteUri);
        Assert.Equal("https://api.deepseek.com/chat/completions", PromptEngine.ValidateEndpoint("https://api.deepseek.com").AbsoluteUri);

        var sel = new SelectionPolicy();
        Assert.Equal(SelectionAction.Button, sel.Observe("hello", "button"));
        Assert.Equal(SelectionAction.Ignore, sel.Observe("hello", "button"));
        Assert.Equal(SelectionAction.TooLong, sel.Observe(new string('a', 6001), "button"));
        sel.Clear();
        Assert.Equal(SelectionAction.Translate, sel.Observe("hello", "auto"));

        var edge = new EdgeReveal();
        edge.Open();
        edge.Tick(2000, false, false, false);
        Assert.True(edge.Progress < 1);
        edge.Tick(1000, false, false, false);
        Assert.Equal(0, edge.Progress);
    }

    [Fact(DisplayName = "OCR 划词与框选矩形区域文本提取")]
    public void OcrLinearAndRectSelection()
    {
        var doc = new OcrDocument
        {
            Words =
            [
                new RecognizedWord { Text = "Spin", Bounds = new RectBox(0, 10, 40, 20), Line = 0 },
                new RecognizedWord { Text = "orbit", Bounds = new RectBox(55, 10, 40, 20), Line = 0 },
                new RecognizedWord { Text = "torque", Bounds = new RectBox(105, 10, 60, 20), Line = 0 },
                new RecognizedWord { Text = "Switching", Bounds = new RectBox(0, 50, 50, 20), Line = 1 }
            ]
        };
        Assert.Equal("Spin orbit torque", doc.Select(10, 15, 120, 15, false));
        Assert.Equal("Spin\nSwitching", doc.Select(0, 0, 52, 75, true));
    }

    [Fact(DisplayName = "PDF 断行自愈缝合双栏连字符与中文折行并保护代码块与分段")]
    public void PdfHealerFixesWrapsAndProtectsCode()
    {
        var en = PdfTextHealer.Heal("Spin-orbit torque en-\nables deterministic\nswitching in bilayers.\n\nSecond paragraph\ncontinues smoothly.");
        Assert.True(en.WasHealed);
        Assert.Equal("Spin-orbit torque enables deterministic switching in bilayers.\n\nSecond paragraph continues smoothly.", en.Text);

        var zh = PdfTextHealer.Heal("自旋轨道力矩在室温下\n能够实现高效率的确定性\n磁矩翻转。");
        Assert.True(zh.WasHealed);
        Assert.Equal("自旋轨道力矩在室温下能够实现高效率的确定性磁矩翻转。", zh.Text);

        string code = "public static int Add(int a, int b)\n{\n    return a + b;\n}";
        var untouchedCode = PdfTextHealer.Heal(code);
        Assert.False(untouchedCode.WasHealed);
        Assert.Equal(code, untouchedCode.Text);

        string bullets = "- First point\n- Second point\n- Third point";
        var untouchedList = PdfTextHealer.Heal(bullets);
        Assert.False(untouchedList.WasHealed);
        Assert.Equal(bullets, untouchedList.Text);
    }

    [Fact(DisplayName = "逐词双语 Diff 引擎精准标记中英文删改且满足无损还原")]
    public void InlineDiffEngineBilingualAndLossless()
    {
        string origEn = "We propose a very good method to get fast switching with low power in room temperature.";
        string revEn = "We present a robust approach that achieves deterministic, low-power switching at room temperature.";
        var en = InlineDiffEngine.Compare(origEn, revEn);
        Assert.True(en.HasChanges);
        Assert.True(en.Deletions <= 4, $"语义合并应避免被空格切碎成过多零散块，当前删改块数：{en.Deletions}");
        Assert.Equal(origEn, string.Concat(en.Segments.Where(s => s.Op != DiffOp.Insert).Select(s => s.Text)));
        Assert.Equal(revEn, string.Concat(en.Segments.Where(s => s.Op != DiffOp.Delete).Select(s => s.Text)));
        Assert.Contains(en.Segments, s => s.Op == DiffOp.Delete && s.Text.Contains("propose"));
        Assert.Contains(en.Segments, s => s.Op == DiffOp.Insert && s.Text.Contains("deterministic"));

        string origZh = "本文提出了一个非常好的快速翻转方法。";
        string revZh = "本文提出了一种高效稳健的确定性翻转方案。";
        var zh = InlineDiffEngine.Compare(origZh, revZh);
        Assert.True(zh.HasChanges);
        Assert.Equal(origZh, string.Concat(zh.Segments.Where(s => s.Op != DiffOp.Insert).Select(s => s.Text)));
        Assert.Equal(revZh, string.Concat(zh.Segments.Where(s => s.Op != DiffOp.Delete).Select(s => s.Text)));

        // Large 6000-char safety check (must use coarse fallback without hanging)
        string bigA = string.Join(" ", Enumerable.Repeat("Spin orbit torque enables switching.", 150));
        string bigB = string.Join(" ", Enumerable.Repeat("Spin orbit torque achieves rapid switching.", 150));
        var big = InlineDiffEngine.Compare(bigA, bigB);
        Assert.Equal(bigA, string.Concat(big.Segments.Where(s => s.Op != DiffOp.Insert).Select(s => s.Text)));
        Assert.Equal(bigB, string.Concat(big.Segments.Where(s => s.Op != DiffOp.Delete).Select(s => s.Text)));
    }

    [Fact(DisplayName = "解释策略、Agent 预设归一化、安全参数分词与外链 SSRF 防护")]
    public void ExplainStrategyAgentPresetsAndTokenizer()
    {
        var s = new AppSettings { ExplainStrategy = "unknown", SearchEngine = "invalid" };
        s.Normalize();
        Assert.Equal(ExplainStrategy.Fast, s.ExplainStrategy);
        Assert.Equal("auto", s.SearchEngine);
        Assert.True(s.Agents.Count >= 3);
        Assert.Contains(s.Agents, a => a.Id == "builtin-scholar" && a.Kind == AgentKind.BuiltIn);

        // Deep-clone check: mutating clone's agent list must not affect original
        var copy = s.Clone();
        copy.Agents[0].Name = "Modified";
        Assert.NotEqual("Modified", s.Agents[0].Name);

        // Safe argument tokenization without shell injection
        var args = CommandLineTokenizer.Split(
            "-p {{prompt}} --model \"gpt 5\" --lang={{lang}}",
            new Dictionary<string, string> { ["prompt"] = "a & calc | echo \"x\"", ["lang"] = "zh-CN" });
        Assert.Equal(["-p", "a & calc | echo \"x\"", "--model", "gpt 5", "--lang=zh-CN"], args);

        // External HTTPS + SSRF protection
        Assert.True(UrlSafetyPolicy.TryValidateExternalHttps("https://arxiv.org/abs/2401.00001", out var safeUri));
        Assert.Equal("arxiv.org", safeUri!.Host);
        Assert.False(UrlSafetyPolicy.TryValidateExternalHttps("http://example.com/a", out _));
        Assert.False(UrlSafetyPolicy.TryValidateExternalHttps("file:///C:/Windows/win.ini", out _));
        Assert.False(UrlSafetyPolicy.TryValidateExternalHttps("javascript:alert(1)", out _));
        Assert.False(UrlSafetyPolicy.TryValidateExternalHttps("https://user:pass@example.com/a", out _));
        Assert.False(UrlSafetyPolicy.TryValidateExternalHttps("https://localhost/admin", out _));
        Assert.False(UrlSafetyPolicy.TryValidateExternalHttps("https://[fe80::1%25eth0]/admin", out _));
        Assert.Throws<ArgumentException>(() => PromptEngine.ValidateEndpoint("https://169.254.169.254/v1"));
        Assert.Throws<ArgumentException>(() => PromptEngine.ValidateEndpoint("https://[fe80::1%25eth0]/v1"));

        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("127.0.0.1")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("10.0.0.1")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("172.16.5.1")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("192.168.1.2")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("169.254.169.254")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("::1")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("fe80::1")));
        Assert.True(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("fc00::1")));
        Assert.False(UrlSafetyPolicy.IsPrivateOrLoopback(System.Net.IPAddress.Parse("1.1.1.1")));

        // Structured search-explain prompt & first-principles direction metadata
        var webSet = new AppSettings { ExplainStrategy = ExplainStrategy.Search, TargetLanguage = "zh-CN" };
        string sys = PromptEngine.BuildSearchExplainSystemPrompt(webSet, "Spin-orbit torque");
        Assert.Contains("核心结论", sys);
        Assert.Contains("[1]", sys);
        Assert.Equal("联网", LanguageEngine.DirectionMeta(webSet, "Spin-orbit torque", TranslateMode.Explain));
        Assert.Equal("联网", LanguageEngine.ExplainStrategyShort(webSet));

        var fastSet = new AppSettings { ExplainStrategy = ExplainStrategy.Fast };
        Assert.Equal("直解", LanguageEngine.ExplainStrategyShort(fastSet));

        var agentSet = new AppSettings { ExplainStrategy = ExplainStrategy.Agent, ActiveAgentId = AgentPresets.ScholarId };
        agentSet.Normalize();
        Assert.Equal("查论文", LanguageEngine.ExplainStrategyShort(agentSet));
        Assert.Equal("查论文", LanguageEngine.DirectionMeta(agentSet, "SOT", TranslateMode.Explain));

        // Legacy v3.1.0 default built-in names migrate seamlessly; user-custom names are preserved
        var migrated = new AppSettings
        {
            Agents =
            [
                new AgentProfile { Id = AgentPresets.ScholarId, Name = "学术文献调研", Kind = AgentKind.BuiltIn },
                new AgentProfile { Id = AgentPresets.DerivationId, Name = "原理公式推导", Kind = AgentKind.BuiltIn },
                new AgentProfile { Id = AgentPresets.CodeId, Name = "我的专属排错", Kind = AgentKind.BuiltIn }
            ]
        };
        migrated.Normalize();
        Assert.Equal("查论文", migrated.Agents.First(a => a.Id == AgentPresets.ScholarId).Name);
        Assert.Equal("推公式", migrated.Agents.First(a => a.Id == AgentPresets.DerivationId).Name);
        Assert.Equal("我的专属排错", migrated.Agents.First(a => a.Id == AgentPresets.CodeId).Name);
    }

    [Fact(DisplayName = "鼠标划词空间过滤拒绝跨面板旧选区并精准命中当前拖拽选区")]
    public void SelectionSpatialFilterRejectsStaleSelectionInOtherPane()
    {
        var dragBox = SelectionSpatialFilter.BuildDragBox(600, 480, 690, 482);
        var fullWindow = new UiRect(0, 0, 1920, 1080);

        // Stale selection in another pane (e.g. ". Dr. Tan Swee Tiam" far above/left) must be rejected even inside full-window Document
        var staleRange = new[] { new UiRect(100, 120, 140, 22) };
        Assert.False(SelectionSpatialFilter.IsSelectionNearDrag(dragBox, staleRange, fullWindow));

        // Active selection under mouse drag (e.g. "重启后会") must be accepted
        var activeRange = new[] { new UiRect(602, 474, 86, 22) };
        Assert.True(SelectionSpatialFilter.IsSelectionNearDrag(dragBox, activeRange, fullWindow));

        // Multi-range selection: only ranges near drag count; completely distant ranges rejected
        Assert.True(SelectionSpatialFilter.IsRangeNearDrag(dragBox, activeRange[0]));
        Assert.False(SelectionSpatialFilter.IsRangeNearDrag(dragBox, staleRange[0]));

        // Legacy control without range bounding rects falls back to element rect
        Assert.True(SelectionSpatialFilter.IsSelectionNearDrag(dragBox, [], new UiRect(550, 400, 300, 200)));
        Assert.False(SelectionSpatialFilter.IsSelectionNearDrag(dragBox, [], new UiRect(10, 10, 200, 200)));

        // Spatial BFS pruning skips distant panes but descends into overlapping or empty/unmeasured containers
        Assert.False(SelectionSpatialFilter.ShouldDescend(dragBox, new UiRect(0, 0, 320, 900)));
        Assert.True(SelectionSpatialFilter.ShouldDescend(dragBox, new UiRect(500, 0, 900, 1000)));
        Assert.True(SelectionSpatialFilter.ShouldDescend(dragBox, UiRect.Empty));
    }
}
