using DaFeiYi.Core;
using Xunit;

namespace DaFeiYi.Core.Tests;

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
}
