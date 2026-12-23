using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using DaFeiYi.Core;
using DaFeiYi.Platform;
using DaFeiYi.Providers;
using Xunit;

namespace DaFeiYi.Core.Tests;

public sealed class ProviderTests
{
    [Fact(DisplayName = "DeepSeek API 流式解析 UTF-8 SSE 响应")]
    public async Task DeepSeekApiStreamsUtf8Sse()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var serverTask = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            _ = await stream.ReadAsync(new byte[4096]);
            string sse = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"自旋\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"轨道力矩\"}}]}\n\n"
                + "data: [DONE]\n\n";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(sse));
        });

        var s = new AppSettings { ApiKey = "test-key", BaseUrl = $"http://127.0.0.1:{port}/v1", Model = "deepseek-flash" };
        var sb = new StringBuilder();
        await foreach (string chunk in new DeepSeekApiProvider().StreamAsync(new AiRequest(s, "spin-orbit torque", TranslateMode.Translate), CancellationToken.None))
            sb.Append(chunk);

        await serverTask;
        Assert.Equal("自旋轨道力矩", sb.ToString());
    }

    [Fact(DisplayName = "官网桥接流重组增量补丁并过滤思考片段")]
    public void WebAnswerStreamReconstructsPatches()
    {
        var stream = new WebAnswerStream();
        stream.Feed("data: {\"v\":{\"response\":{\"fragments\":[{\"type\":\"THINK\",\"content\":\"hidden\"},{\"type\":\"RESPONSE\",\"content\":\"Hello \"}],\"status\":\"WIP\"}}}\n\n");
        stream.Feed("data: {\"p\":\"response/fragments/1/content\",\"o\":\"APPEND\",\"v\":\"$E=mc^2$\"}\n\n");
        stream.Feed("data: {\"p\":\"response/status\",\"o\":\"SET\",\"v\":\"FINISHED\"}\n\n");
        Assert.True(stream.Finished);
        Assert.Equal("Hello $E=mc^2$", stream.Answer);
    }

    [Fact(DisplayName = "GitHub 发行版解析与新旧版本判定")]
    public void ReleaseCheckerEvaluatesVersions()
    {
        string json = """
        {"tag_name":"v2.1.0","html_url":"https://github.com/gary1110086/dafeiyi/releases/tag/v2.1.0","body":"Notes","assets":[
          {"name":"DaFeiYi-Windows-x64-v2.1.0.zip","browser_download_url":"https://example.com/a.zip"},
          {"name":"DaFeiYi-Windows-x64-v2.1.0.sha256","browser_download_url":"https://example.com/a.sha256"}
        ]}
        """;
        var info = ReleaseChecker.ParseRelease(json);
        Assert.Equal("2.1.0", info.Version);
        Assert.Equal(ReleaseCheckStatus.UpdateAvailable, ReleaseChecker.Evaluate("2.0.0", info).Status);
        Assert.Equal(ReleaseCheckStatus.UpToDate, ReleaseChecker.Evaluate("2.1.3", info).Status);
    }

    [Fact(DisplayName = "本机语音引擎合成 WAV 音频流")]
    public void WindowsSpeechSynthesizesAudio()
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
