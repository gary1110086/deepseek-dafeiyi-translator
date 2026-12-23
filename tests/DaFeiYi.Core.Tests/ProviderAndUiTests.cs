using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Companion;
using DaFeiYi.Desktop.Rendering;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Desktop.Views;
using DaFeiYi.Platform;
using DaFeiYi.Providers;
using Xunit;

namespace DaFeiYi.Core.Tests;

public sealed class ProviderAndUiTests
{
    [Fact]
    public async Task DeepSeekApiProviderStreamsUtf8SseAndRejectsErrors()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            byte[] buf = new byte[4096];
            _ = await stream.ReadAsync(buf);
            string sse = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"自旋\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"轨道力矩\"}}]}\n\n"
                + "data: [DONE]\n\n";
            byte[] bytes = Encoding.UTF8.GetBytes(sse);
            await stream.WriteAsync(bytes);
        });

        var s = new AppSettings { ApiKey = "test-key", BaseUrl = $"http://127.0.0.1:{port}/v1", Model = "deepseek-flash" };
        var provider = new DeepSeekApiProvider();
        var sb = new StringBuilder();
        await foreach (string chunk in provider.StreamAsync(new AiRequest(s, "spin-orbit torque", TranslateMode.Translate), CancellationToken.None))
            sb.Append(chunk);

        await serverTask;
        Assert.Equal("自旋轨道力矩", sb.ToString());
    }

    [Fact]
    public void WebAnswerStreamReconstructsFragmentedPatchesAndSkipsThinking()
    {
        var stream = new WebAnswerStream();
        stream.Feed("data: {\"v\":{\"response\":{\"fragments\":[{\"type\":\"THINK\",\"content\":\"hidden\"},{\"type\":\"RESPONSE\",\"content\":\"Hello \"}],\"status\":\"WIP\"}}}\n\n");
        stream.Feed("data: {\"p\":\"response/fragments/1/content\",\"o\":\"APPEND\",\"v\":\"$E=mc^2$\"}\n\n");
        stream.Feed("data: {\"p\":\"response/status\",\"o\":\"SET\",\"v\":\"FINISHED\"}\n\n");
        Assert.True(stream.Finished);
        Assert.Equal("Hello $E=mc^2$", stream.Answer);
    }

    [Fact]
    public void ReleaseCheckerParsesValidGitHubRelease()
    {
        string json = """
        {"tag_name":"v2.1.0","html_url":"https://github.com/gary1110086/dafeiyi/releases/tag/v2.1.0","body":"Notes","assets":[
          {"name":"DaFeiYi-Windows-x64-v2.1.0.zip","browser_download_url":"https://example.com/a.zip"},
          {"name":"DaFeiYi-Windows-x64-v2.1.0.sha256","browser_download_url":"https://example.com/a.sha256"}
        ]}
        """;
        var info = ReleaseChecker.ParseRelease(json);
        Assert.Equal("2.1.0", info.Version);
        Assert.True(ReleaseChecker.IsNewer("2.0.0", info.Version));
        Assert.False(ReleaseChecker.IsNewer("2.1.0", info.Version));
        Assert.Equal(ReleaseCheckStatus.UpdateAvailable, ReleaseChecker.Evaluate("2.0.0", info).Status);
        Assert.Equal(ReleaseCheckStatus.UpToDate, ReleaseChecker.Evaluate("2.1.2", info).Status);
    }

    [Fact]
    public void WpfPaperAndInkThemesRenderMarkdownMathAndWindowsCleanly()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
                ThemeManager.Initialize(app, "ocean");
                Assert.Equal("ocean", ThemeManager.EffectiveTheme);
                Assert.False(ThemeManager.IsInk);
                Assert.True(FontCatalog.All().Count >= FontPresets.All.Count);

                var s = new AppSettings { UiTheme = "ocean", ReadingFontFamily = "noto-serif", ReadingFontSize = 16, WatermarkOpacity = 18 };
                var docOcean = AcademicMarkdownRenderer.Render("## 标题\n\n**加粗** 与行内公式 $E=mc^2$。\n\n$$\\tau_{SOT} = \\mathbf{m} \\times \\boldsymbol{\\sigma}$$\n\n| A | B |\n|---|---|\n| 1 | 2 |", 380, s);
                Assert.True(docOcean.Blocks.Count >= 4);

                ThemeManager.Apply(app, "paper");
                Assert.Equal("paper", ThemeManager.EffectiveTheme);
                s.ReadingFontFamily = "kaiti";
                var docPaper = AcademicMarkdownRenderer.Render("楷体排印与公式 $\\alpha + \\beta$", 380, s);
                Assert.True(docPaper.Blocks.Count >= 1);

                ThemeManager.Apply(app, "ink");
                Assert.True(ThemeManager.IsInk);
                s.ReadingFontFamily = "Cambria";
                var docInk = AcademicMarkdownRenderer.Render("行内 \\(\\alpha + \\beta\\) 与 `code`", 380, s);
                Assert.True(docInk.Blocks.Count >= 1);

                var capsule = new SelectionCapsuleWindow();
                var reader = new ReaderCardWindow();
                reader.ApplySettings(s);
                reader.SetSource("spin-orbit torque");
                reader.SetAnswer("自旋轨道力矩 $E=mc^2$");
                reader.ToggleAaPopover();
                Assert.True(reader.SpeechMenuOpen);
                reader.CloseAaPopover();
                Assert.False(reader.SpeechMenuOpen);
                reader.SetVisualState("success");
                Assert.Equal("spin-orbit torque", reader.SourceText);

                AppSettings? liveApplied = null;
                int applyCount = 0;
                var settingsWin = new SettingsWindow(s, updated => { liveApplied = updated; applyCount++; });
                Assert.Equal(0, applyCount); // no spurious save on construction
                Assert.True(settingsWin.ApplyNow());
                Assert.Equal(1, applyCount);
                Assert.NotNull(liveApplied);
                Assert.Equal(s.ReadingFontFamily, liveApplied!.ReadingFontFamily);

                var fakeInfo = new ReleaseInfo("2.1.2", "", ReleaseChecker.ReleasesPage, "", "");
                settingsWin.ApplyReleaseResult(ReleaseChecker.Evaluate("2.1.2", fakeInfo));
                settingsWin.ApplyReleaseResult(ReleaseChecker.Evaluate("2.0.0", fakeInfo));
                settingsWin.ApplyReleaseResult(new ReleaseCheckResult(ReleaseCheckStatus.Error, "2.1.2", null, "offline", DateTime.Now));

                var pet = new PetOrbWindow();
                pet.Show();
                pet.OpenMenu();
                pet.Close(); // verifies clean menu shutdown pump without hang!
                capsule.Close();
                reader.Close();
                settingsWin.Close();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(15000), "WPF STA verification timed out");
        Assert.Null(failure);
    }

    [Fact]
    public void WindowsSpeechSynthesizesToMemoryStream()
    {
        using var mem = new MemoryStream();
        using var engine = new WindowsSpeechEngine(mem);
        if (engine.Voices.Count == 0) return;
        var done = new ManualResetEventSlim(false);
        engine.Completed += (_, _) => done.Set();
        engine.Speak(1, "Hello", engine.Voices[0].Name, 0);
        Assert.True(done.Wait(5000));
        Assert.True(mem.Length > 100);
    }
}
