using System.Windows;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Companion;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Desktop.Views;
using DaFeiYi.Providers;
using Xunit;

namespace DaFeiYi.Tests;

public sealed class DesktopUiTests(WpfTestHost wpf) : IClassFixture<WpfTestHost>
{
    [Theory(DisplayName = "三套大肥鱼主题与多字体 Markdown / LaTeX 渲染")]
    [InlineData("ocean", "noto-serif", false)]
    [InlineData("paper", "kaiti", false)]
    [InlineData("ink", "Cambria", true)]
    public void ThemesAndFontsRenderMarkdownMath(string theme, string font, bool expectInk) => wpf.Run(() =>
    {
        ThemeManager.Apply(Application.Current!, theme);
        Assert.Equal(theme, ThemeManager.EffectiveTheme);
        Assert.Equal(expectInk, ThemeManager.IsInk);
        Assert.True(FontCatalog.All().Count >= FontPresets.All.Count);

        var s = new AppSettings { UiTheme = theme, ReadingFontFamily = font, ReadingFontSize = 16 };
        var doc = AcademicMarkdownRenderer.Render(
            "## 标题\n\n**加粗** 与行内公式 $E=mc^2$ 及 \\(\\alpha + \\beta\\)。\n\n$$\\tau_{SOT} = \\mathbf{m} \\times \\boldsymbol{\\sigma}$$\n\n| A | B |\n|---|---|\n| 1 | 2 |",
            380, s);
        Assert.True(doc.Blocks.Count >= 4);
    });

    [Fact(DisplayName = "阅读浮窗扒窗探头 / 透明立绘 / 海汐极简与 Aa 排印气泡")]
    public void ReaderCardPopoverAndVisualState() => wpf.Run(() =>
    {
        var reader = WpfTestHost.Offscreen(new ReaderCardWindow());
        try
        {
            foreach (string art in new[] { "peek", "cutout", "wave", "none" })
                reader.ApplySettings(new AppSettings { UiTheme = "ocean", ReadingFontFamily = "noto-sans", BackgroundTheme = art, PaperWatermark = art != "none" });

            reader.ApplySettings(new AppSettings { UiTheme = "ocean", ReadingFontFamily = "noto-serif", BackgroundTheme = "peek" });
            reader.SetSource("spin-orbit torque");
            reader.SetAnswer("自旋轨道力矩 $E=mc^2$");
            Assert.Equal("spin-orbit torque", reader.SourceText);

            reader.ToggleAaPopover();
            Assert.True(reader.SpeechMenuOpen);
            reader.CloseAaPopover();
            Assert.False(reader.SpeechMenuOpen);
            reader.SetVisualState("busy");
            reader.SetVisualState("success");

            // v3.0: Live reasoning drawer expand + auto-collapse
            reader.AppendReasoning("分析自旋轨道力矩公式符号…", 1.2);
            Assert.True(reader.ReasoningVisible);
            Assert.True(reader.ReasoningExpanded);
            reader.CollapseReasoning(2.4);
            Assert.True(reader.ReasoningVisible);
            Assert.False(reader.ReasoningExpanded);
            reader.ClearReasoning();
            Assert.False(reader.ReasoningVisible);

            // v3.0: Polish inline diff toggle & Quick Compose entry
            reader.SelectMode(TranslateMode.Polish);
            reader.SetSource("We propose a very good method.", healedPdf: true);
            reader.SetAnswer("We present a robust method.");
            reader.ToggleDiff();
            Assert.True(reader.DiffModeActive);
            reader.ToggleDiff();
            Assert.False(reader.DiffModeActive);

            reader.EnterQuickCompose();
            Assert.Equal("", reader.SourceText);
        }
        finally { reader.Close(); }
    });

    [Fact(DisplayName = "Diff 视图与公式单击回调渲染在三套主题下无异常")]
    public void DiffAndClickableFormulaRenderAcrossThemes() => wpf.Run(() =>
    {
        foreach (string theme in new[] { "ocean", "paper", "ink" })
        {
            ThemeManager.Apply(Application.Current!, theme);
            var s = new AppSettings { UiTheme = theme, ReadingFontFamily = "noto-serif", ReadingFontSize = 15 };
            var diffDoc = AcademicMarkdownRenderer.RenderDiff("本文提出了一个很好的方法。", "本文提出了一种高效稳健的方法。", s);
            Assert.True(diffDoc.Blocks.Count >= 2);

            string? copied = null;
            var mathDoc = AcademicMarkdownRenderer.Render("公式 $E=mc^2$ 与\n\n$$\\tau = \\mathbf{m} \\times \\mathbf{B}$$", 380, s, l => copied = l);
            Assert.True(mathDoc.Blocks.Count >= 2);
            Assert.Null(copied); // callback registered without premature invocation
        }
    });

    [Fact(DisplayName = "设置中心实时生效与版本更新状态展示")]
    public void SettingsLiveAutoApplyAndUpdateStates() => wpf.Run(() =>
    {
        var initial = new AppSettings { UiTheme = "ocean", ReadingFontFamily = "noto-serif", AutoCheckUpdates = false };
        AppSettings? applied = null;
        int calls = 0;

        var win = WpfTestHost.Offscreen(new SettingsWindow(initial, next => { applied = next; calls++; }));
        try
        {
            Assert.Equal(0, calls);
            Assert.True(win.ApplyNow());
            Assert.Equal(1, calls);
            Assert.Equal("noto-serif", applied!.ReadingFontFamily);
            Assert.True(applied.HealPdfLineBreaks);

            var remote = new ReleaseInfo("3.0.0", "", ReleaseChecker.ReleasesPage, "", "");
            win.ApplyReleaseResult(ReleaseChecker.Evaluate("3.0.0", remote));
            win.ApplyReleaseResult(ReleaseChecker.Evaluate("2.2.0", remote));
            win.ApplyReleaseResult(new ReleaseCheckResult(ReleaseCheckStatus.Error, "3.0.0", null, "offline", DateTime.Now));
        }
        finally { win.Close(); }
    });

    [Fact(DisplayName = "划词胶囊与桌面大肥鱼离屏生命周期、拖放校验及精简菜单上限")]
    public void CapsuleAndPetOrbSilentLifecycleAndMenuBudget() => wpf.Run(() =>
    {
        var capsule = WpfTestHost.Offscreen(new SelectionCapsuleWindow());
        var pet = WpfTestHost.Offscreen(new PetOrbWindow());
        try
        {
            Assert.True(pet.AllowDrop);
            Assert.True(PetOrbWindow.CanAcceptDrop(new DataObject(DataFormats.UnicodeText, "hello whale")));
            Assert.False(PetOrbWindow.CanAcceptDrop(new DataObject(DataFormats.UnicodeText, "   ")));
            Assert.True(pet.TopLevelMenuCount <= 6, $"桌面肥鱼顶级菜单应 ≤ 6 项，当前 {pet.TopLevelMenuCount} 项");
            pet.Show();
            pet.OpenMenu(); // 透明离屏，零闪屏验证关闭不卡死
        }
        finally
        {
            pet.Close();
            capsule.Close();
        }
    });
}
