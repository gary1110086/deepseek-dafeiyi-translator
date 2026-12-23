using DaFeiYi.Core;
using Xunit;

namespace DaFeiYi.Core.Tests;

public sealed class CoreEngineTests
{
    [Fact]
    public void BilingualAutoSwitchesDirectionBetweenChineseAndEnglish()
    {
        var s = new AppSettings { TargetLanguage = "auto" };
        Assert.Equal("en", LanguageEngine.EffectiveTarget(s, "今天天气很好，我们去散步吧。", TranslateMode.Translate));
        Assert.Equal("zh-CN", LanguageEngine.EffectiveTarget(s, "Spin-orbit torque enables deterministic switching.", TranslateMode.Translate));
        Assert.Contains("Output language: English", LanguageEngine.OutputDirective(s, "这段中文需要翻成英文", TranslateMode.Translate));
        Assert.Equal("", LanguageEngine.OutputDirective(s, "Hello world", TranslateMode.Translate));
        Assert.Equal("中 → 英", LanguageEngine.DirectionMeta(s, "中文段落", TranslateMode.Translate));
        Assert.Equal("英 → 中", LanguageEngine.DirectionMeta(s, "English text", TranslateMode.Translate));
    }

    [Fact]
    public void PolishModePreservesOriginalLanguageAndAppliesStyle()
    {
        var s = new AppSettings { TargetLanguage = "en", PolishStyle = "academic" };
        Assert.Equal("source", LanguageEngine.EffectiveTarget(s, "这是一段草稿", TranslateMode.Polish));
        Assert.Equal("", LanguageEngine.OutputDirective(s, "这是一段草稿", TranslateMode.Polish));
        string sys = PromptEngine.BuildSystemPrompt(s, "这是一段草稿", TranslateMode.Polish);
        Assert.Contains("保持原语言", sys);
        Assert.Contains("学术专业", sys);
        Assert.Contains("原语言 · 学术", LanguageEngine.DirectionMeta(s, "草稿", TranslateMode.Polish));
    }

    [Fact]
    public void HotkeyPlannerFallsBackSilentlyWhenOccupied()
    {
        var plan = HotkeyPlanner.Register((_, vk) => vk is not (0x44 or 0x54), "D", "V", "S");
        Assert.True(plan.Ready);
        Assert.Equal("Ctrl+Alt+Q", plan.SelectionLabel);
        Assert.Equal("Ctrl+Alt+V", plan.ClipboardLabel);
        Assert.Equal("Ctrl+Alt+S", plan.OcrLabel);
        Assert.Contains("Ctrl+Alt+D", plan.Notice);
        Assert.Contains("Ctrl+Alt+Q", plan.Notice);
    }

    [Fact]
    public void TermMatcherChoosesLongestPhraseAndRespectsWordBoundaries()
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

    [Fact]
    public void SpeechTextStripsMarkdownMathAndUrls()
    {
        string cleaned = SpeechText.Prepare("## Heading\nSee **lattice** $E=mc^2$ at https://example.com/a", true);
        Assert.Contains("Heading", cleaned);
        Assert.Contains("lattice", cleaned);
        Assert.DoesNotContain("mc^2", cleaned);
        Assert.DoesNotContain("https://", cleaned);
        Assert.True(SpeechText.HasChinese("晶格 lattice"));
        Assert.False(SpeechText.HasChinese("lattice"));
    }

    [Fact]
    public void PoliciesAndEndpointSecurityEnforceBounds()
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

    [Fact]
    public void OcrDocumentSelectsLinearAndRectangleRegions()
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

    [Fact]
    public void FontPresetsResolveCuratedAndCustomSystemFontsCleanly()
    {
        Assert.Contains("Noto Serif SC", FontPresets.ResolveStack("noto-serif"));
        Assert.Contains("KaiTi", FontPresets.ResolveStack("kaiti"));
        Assert.Contains("Cascadia Code", FontPresets.ResolveStack("mono"));
        Assert.Equal("思源宋体", FontPresets.DisplayName("noto-serif"));

        string customStack = FontPresets.ResolveStack("Cambria");
        Assert.StartsWith("Cambria,", customStack);
        Assert.Contains("Microsoft YaHei UI", customStack);
        Assert.Equal("Cambria", FontPresets.DisplayName("Cambria"));

        var s = new AppSettings { UiTheme = "ocean", ReadingFontFamily = "kaiti", ReadingFontSize = 28, WatermarkOpacity = 90, BackgroundTheme = "portrait" };
        s.Normalize();
        Assert.Equal("ocean", s.UiTheme);
        Assert.Equal("kaiti", s.ReadingFontFamily);
        Assert.True(s.SerifReading);
        Assert.Equal(24, s.ReadingFontSize);
        Assert.Equal(35, s.WatermarkOpacity);
        Assert.Equal("portrait", s.BackgroundTheme);
    }
}
