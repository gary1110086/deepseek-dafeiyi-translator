using System.Windows;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Companion;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Desktop.Views;
using DaFeiYi.Providers;
using Xunit;

namespace DaFeiYi.Core.Tests;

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
        }
        finally { reader.Close(); }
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

            var remote = new ReleaseInfo("2.1.3", "", ReleaseChecker.ReleasesPage, "", "");
            win.ApplyReleaseResult(ReleaseChecker.Evaluate("2.1.3", remote));
            win.ApplyReleaseResult(ReleaseChecker.Evaluate("2.0.0", remote));
            win.ApplyReleaseResult(new ReleaseCheckResult(ReleaseCheckStatus.Error, "2.1.3", null, "offline", DateTime.Now));
        }
        finally { win.Close(); }
    });

    [Fact(DisplayName = "划词胶囊与桌面大肥鱼离屏生命周期及精简菜单上限")]
    public void CapsuleAndPetOrbSilentLifecycleAndMenuBudget() => wpf.Run(() =>
    {
        var capsule = WpfTestHost.Offscreen(new SelectionCapsuleWindow());
        var pet = WpfTestHost.Offscreen(new PetOrbWindow());
        try
        {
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
