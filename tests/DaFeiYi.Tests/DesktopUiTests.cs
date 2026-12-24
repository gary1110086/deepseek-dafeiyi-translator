using System.IO;
using System.Windows;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Companion;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Desktop.Views;
using DaFeiYi.Platform;
using DaFeiYi.Providers;
using Microsoft.Win32;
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

    [Fact(DisplayName = "阅读浮窗执行轨迹抽屉、参考来源芯片条与小胶囊右键策略在三主题下正常渲染")]
    public void ReaderCardTraceDrawerAndSourcesShelfAcrossThemes() => wpf.Run(() =>
    {
        foreach (string theme in new[] { "ocean", "paper", "ink" })
        {
            ThemeManager.Apply(Application.Current!, theme);
            var reader = WpfTestHost.Offscreen(new ReaderCardWindow());
            var capsule = WpfTestHost.Offscreen(new SelectionCapsuleWindow());
            try
            {
                var s = new AppSettings
                {
                    UiTheme = theme,
                    ExplainStrategy = ExplainStrategy.Search,
                    ActiveAgentId = AgentPresets.ScholarId
                };
                s.Normalize();
                reader.ApplySettings(s);
                reader.SelectMode(TranslateMode.Explain);
                reader.SetSource("Spin-orbit torque switching");
                reader.UpsertTraceStep(new AgentTraceEvent("s1", "🔍", "检索网页", "Spin-orbit torque 2025", "running"), 0.4);
                reader.UpsertTraceStep(new AgentTraceEvent("s1", "🔍", "检索网页", "命中 4 条网页", "done"), 1.1);
                reader.UpsertTraceStep(new AgentTraceEvent("s2", "📚", "检索学术论文", "找到 2 篇论文", "done"), 1.5);
                reader.AddSource(new SearchSource(1, "Field-free SOT Review", "https://arxiv.org/abs/2501.01234", "arxiv.org", "paper", "arXiv · 2025"));
                reader.AddSource(new SearchSource(2, "SOT Documentation", "https://docs.example.org/sot", "docs.example.org", "web"));
                reader.SetAnswer("> **核心结论**：自旋轨道力矩通过自旋霍尔效应实现高速磁矩翻转 [1]。");
                reader.FinishActivitySummary("🌐 已联网查证 · 2 步检索 · 2 条来源 · 1.8s");

                Assert.Equal(2, reader.TraceStepsCount);
                Assert.Equal(2, reader.SourcesCount);
                Assert.True(reader.SourcesVisible);
                Assert.True(reader.ReasoningVisible);
                Assert.False(reader.ReasoningExpanded);

                reader.ClearSources();
                reader.ClearReasoning();
                Assert.Equal(0, reader.SourcesCount);
                Assert.Equal(0, reader.TraceStepsCount);
                Assert.False(reader.SourcesVisible);

                capsule.SetExplainAgents(s.ExplainStrategy, s.ActiveAgentId, s.Agents);
            }
            finally
            {
                capsule.Close();
                reader.Close();
            }
        }
        ThemeManager.Apply(Application.Current!, "ocean");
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

            // Consecutive inline citation markers like [1][2] must never lose their opening '[' bracket
            var citeDoc = AcademicMarkdownRenderer.Render("> **核心结论**：确定性翻转 [1][2]。", 380, s);
            string plain = new System.Windows.Documents.TextRange(citeDoc.ContentStart, citeDoc.ContentEnd).Text;
            Assert.Contains("[1][2]", plain);
        }
    });

    [Fact(DisplayName = "设置中心实时生效与版本更新状态展示")]
    public void SettingsLiveAutoApplyAndUpdateStates() => wpf.Run(() =>
    {
        var initial = new AppSettings { UiTheme = "ocean", ReadingFontFamily = "noto-serif", AutoCheckUpdates = false };
        AppSettings? applied = null;
        int calls = 0;

        using var scope = new TempScope();
        string fakeExe = scope.File("大肥译.exe");
        File.WriteAllText(fakeExe, "stub");
        string regPath = @"Software\DaFeiYi_Test_" + Guid.NewGuid().ToString("N");
        var sys = new WindowsIntegration(regPath, scope.File("Desktop"), scope.File("StartMenu"), scope.File("LegacyStartup"), () => fakeExe);
        var win = WpfTestHost.Offscreen(new SettingsWindow(initial, next => { applied = next; calls++; }, sys));
        try
        {
            Assert.Equal(0, calls);
            Assert.True(win.ApplyNow());
            Assert.Equal(1, calls);
            Assert.Equal("noto-serif", applied!.ReadingFontFamily);
            Assert.True(applied.HealPdfLineBreaks);

            var remote = new ReleaseInfo("3.0.3", "", ReleaseChecker.ReleasesPage, "", "");
            win.ApplyReleaseResult(ReleaseChecker.Evaluate("3.0.3", remote));
            win.ApplyReleaseResult(ReleaseChecker.Evaluate("2.2.0", remote));
            win.ApplyReleaseResult(new ReleaseCheckResult(ReleaseCheckStatus.Error, "3.0.3", null, "offline", DateTime.Now));

            // Dark-mode contrast invariant: Window Foreground must resolve to light Text.Primary under Ink theme
            ThemeManager.Apply(Application.Current!, "ink");
            var fg = Assert.IsType<System.Windows.Media.SolidColorBrush>(win.Foreground);
            Assert.True(fg.Color.R > 200 && fg.Color.G > 200 && fg.Color.B > 200,
                $"墨夜深色主题下窗口文字应继承浅色前景色，实际为 {fg.Color}");
            ThemeManager.Apply(Application.Current!, "ocean");
        }
        finally
        {
            win.Close();
            try { Registry.CurrentUser.DeleteSubKeyTree(regPath, false); } catch { }
        }
    });

    [Fact(DisplayName = "设置中心「搜索与 Agent」页与 Agent 编辑弹窗在明暗主题下对比度正常且实时保存")]
    public void SettingsAgentTabAndEditorDarkContrast() => wpf.Run(() =>
    {
        using var scope = new TempScope();
        string fakeExe = scope.File("大肥译.exe");
        File.WriteAllText(fakeExe, "stub");
        string regPath = @"Software\DaFeiYi_Test_" + Guid.NewGuid().ToString("N");
        var sys = new WindowsIntegration(regPath, scope.File("Desktop"), scope.File("StartMenu"), scope.File("LegacyStartup"), () => fakeExe);

        var initial = new AppSettings { UiTheme = "ink", AutoCheckUpdates = false };
        initial.Normalize();
        AppSettings? applied = null;

        ThemeManager.Apply(Application.Current!, "ink");
        var win = WpfTestHost.Offscreen(new SettingsWindow(initial, next => applied = next, sys));
        var editor = WpfTestHost.Offscreen(new AgentEditorWindow(new AgentProfile { Kind = AgentKind.Cli, Name = "Codex CLI", Command = "codex", Arguments = "exec -" }, _ => { }));
        try
        {
            win.SelectAgentTab();
            Assert.True(win.AgentTabVisible);
            Assert.True(win.ApplyNow());
            Assert.NotNull(applied);
            Assert.True(applied!.Agents.Count >= 3);

            var editorFg = Assert.IsType<System.Windows.Media.SolidColorBrush>(editor.Foreground);
            Assert.True(editorFg.Color.R > 200 && editorFg.Color.G > 200 && editorFg.Color.B > 200,
                $"墨夜深色主题下 Agent 编辑弹窗文字应继承浅色前景色，实际为 {editorFg.Color}");

            // Important #9: Hidden SearXNG invalid URL must not block ApplyNow when engine is Auto
            var hiddenUrlBox = Assert.IsType<System.Windows.Controls.TextBox>(win.FindName("TxtSearchBaseUrl"));
            hiddenUrlBox.Text = "not-a-valid-url";
            Assert.True(win.ApplyNow(), "选择自动零配置引擎时，隐藏的 SearXNG 地址框不应阻塞其他设置实时保存");

            // Important #8: External theme switch refreshes Agent cards & strategy cards
            ThemeManager.Apply(Application.Current!, "ocean");
            var cardFast = Assert.IsType<System.Windows.Controls.Border>(win.FindName("CardExpFast"));
            var fastBg = Assert.IsType<System.Windows.Media.SolidColorBrush>(cardFast.Background);
            Assert.True(fastBg.Color.R > 200, $"外部切回浅色海盐主题后策略卡片背景应同步刷新为浅色，实际为 {fastBg.Color}");
        }
        finally
        {
            editor.Close();
            win.Close();
            ThemeManager.Apply(Application.Current!, "ocean");
            try { Registry.CurrentUser.DeleteSubKeyTree(regPath, false); } catch { }
        }
    });

    [Fact(DisplayName = "系统集成隔离验证开机自启、桌面快捷方式与开始菜单入口一键开关")]
    public void WindowsIntegrationTogglesShortcutsAndAutoStart()
    {
        using var scope = new TempScope();
        string fakeExe = scope.File("大肥译.exe");
        File.WriteAllText(fakeExe, "stub");
        string regPath = @"Software\DaFeiYi_Test_" + Guid.NewGuid().ToString("N");
        string legacyDir = scope.File("LegacyStartup");
        Directory.CreateDirectory(legacyDir);
        File.WriteAllText(Path.Combine(legacyDir, WindowsIntegration.ShortcutFileName), "old");

        var sys = new WindowsIntegration(regPath, scope.File("Desktop"), scope.File("StartMenu"), legacyDir, () => fakeExe);
        try
        {
            // Detects legacy Startup-folder shortcut
            Assert.True(sys.IsAutoStartEnabled());
            Assert.False(sys.ReadState().DesktopShortcut);

            // Enabling auto-start migrates cleanly to HKCU Run and removes legacy shortcut
            sys.SetAutoStart(true);
            Assert.True(sys.IsAutoStartEnabled());
            Assert.False(File.Exists(sys.LegacyStartupShortcutPath));

            // Disabling clears HKCU Run cleanly
            sys.SetAutoStart(false);
            Assert.False(sys.IsAutoStartEnabled());

            // Desktop & Start Menu shortcuts create real .lnk files and delete cleanly
            sys.SetDesktopShortcut(true);
            sys.SetStartMenuShortcut(true);
            var on = sys.ReadState();
            Assert.True(on.DesktopShortcut);
            Assert.True(on.StartMenuShortcut);
            Assert.True(new FileInfo(sys.DesktopShortcutPath).Length > 100);

            sys.SetDesktopShortcut(false);
            sys.SetStartMenuShortcut(false);
            var off = sys.ReadState();
            Assert.False(off.DesktopShortcut);
            Assert.False(off.StartMenuShortcut);
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(regPath, false); } catch { }
        }
    }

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

    [Fact(DisplayName = "解释菜单遵循第一性原理精简命名、繁忙显示停止按钮且取消后清理运行轨迹")]
    public void ExplainMenuFirstPrinciplesNamingAndCancelCleanup() => wpf.Run(() =>
    {
        ThemeManager.Apply(Application.Current!, "ink");
        var s = new AppSettings
        {
            UiTheme = "ink",
            ExplainStrategy = ExplainStrategy.Agent,
            ActiveAgentId = AgentPresets.ScholarId
        };
        s.Normalize();

        var card = WpfTestHost.Offscreen(new ReaderCardWindow());
        try
        {
            card.ApplySettings(s);
            card.SelectMode(TranslateMode.Explain);
            card.SetSource("Dr. Tan Swee Tiam");

            var pill = Assert.IsType<System.Windows.Controls.Button>(card.FindName("BtnContextPill"));
            Assert.Equal("查论文 ▾", pill.Content?.ToString());

            var menu = card.BuildExplainStrategyMenu(pill);
            var items = menu.Items.OfType<System.Windows.Controls.MenuItem>().ToList();
            Assert.DoesNotContain(items, m => !m.IsEnabled); // zero disabled section headers
            foreach (var mi in items)
            {
                string header = mi.Header?.ToString() ?? "";
                Assert.DoesNotContain("内置专题", header);
                Assert.DoesNotContain("模式策略", header);
                Assert.DoesNotContain("极速纯解释", header);
            }
            var activeItem = items.First(m => m.IsChecked);
            Assert.Equal("查论文", activeItem.Header?.ToString());

            // Busy -> retry button switches to 停止; StopRequested fires cleanly
            bool stopped = false;
            card.StopRequested += () => stopped = true;
            card.SetBusy(true, "生成中…");
            var retryBtn = Assert.IsType<System.Windows.Controls.Button>(card.FindName("BtnRetry"));
            Assert.Equal("停止", retryBtn.Content?.ToString());
            retryBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(stopped);

            // Running trace step stops cleanly on cancel
            card.UpsertTraceStep(new AgentTraceEvent("s1", "📚", "搜论文", "Tan Swee Tiam", "running"), 3.1);
            card.AddSource(new SearchSource(1, "Sample Paper", "https://arxiv.org/abs/2401.00001", "arxiv.org", "paper"));
            card.FinishStoppedActivity("已取消", false);
            var title = Assert.IsType<System.Windows.Controls.TextBlock>(card.FindName("ReasoningTitle"));
            Assert.Contains("已取消", title.Text);
            Assert.Contains("1 条来源", title.Text);

            card.SetBusy(false, "已取消");
            Assert.Equal("重试", retryBtn.Content?.ToString());
        }
        finally
        {
            card.Close();
            ThemeManager.Apply(Application.Current!, "ocean");
        }
    });
}
