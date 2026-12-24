using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using DaFeiYi.Core;
using DaFeiYi.Platform;
using DaFeiYi.Providers;
using Xunit;

namespace DaFeiYi.Tests;

public sealed class ProviderTests
{
    [Fact(DisplayName = "DeepSeek API 流式分离解析推理思考流与正文响应")]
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
                + "data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"分析术语…\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"自旋\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"轨道力矩\"}}]}\n\n"
                + "data: [DONE]\n\n";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(sse));
        });

        var s = new AppSettings { ApiKey = "test-key", BaseUrl = $"http://127.0.0.1:{port}/v1", Model = "deepseek-flash", Thinking = true };
        var content = new StringBuilder();
        var reasoning = new StringBuilder();
        await foreach (AiStreamChunk chunk in new DeepSeekApiProvider().StreamAsync(new AiRequest(s, "spin-orbit torque", TranslateMode.Translate), CancellationToken.None))
        {
            if (chunk.Kind == StreamKind.Reasoning) reasoning.Append(chunk.Delta);
            else content.Append(chunk.Delta);
        }

        await serverTask;
        Assert.Equal("分析术语…", reasoning.ToString());
        Assert.Equal("自旋轨道力矩", content.ToString());
    }

    [Fact(DisplayName = "官网桥接流分离重组思考过程与正文片段")]
    public void WebAnswerStreamReconstructsPatches()
    {
        var stream = new WebAnswerStream();
        stream.Feed("data: {\"v\":{\"response\":{\"fragments\":[{\"type\":\"THINK\",\"content\":\"step 1\"},{\"type\":\"RESPONSE\",\"content\":\"Hello \"}],\"status\":\"WIP\"}}}\n\n");
        stream.Feed("data: {\"p\":\"response/fragments/1/content\",\"o\":\"APPEND\",\"v\":\"$E=mc^2$\"}\n\n");
        stream.Feed("data: {\"p\":\"response/status\",\"o\":\"SET\",\"v\":\"FINISHED\"}\n\n");
        Assert.True(stream.Finished);
        Assert.Equal("step 1", stream.Thinking);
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

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(responder(request));
        }
    }

    [Fact(DisplayName = "零配置多源网页与学术搜索解析、回退链及 SSRF 抓读防护")]
    public async Task SearchToolkitParsersFallbackAndSsrfProtection()
    {
        var handler = new StubHttpHandler(req =>
        {
            string url = req.RequestUri!.AbsoluteUri;
            if (url.Contains("bing.com/search"))
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (url.Contains("duckduckgo.com/html"))
            {
                string ddg = """
                <html><body>
                  <div class="result">
                    <a class="result__a" href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fdocs.example.org%2Fsot">Spin-Orbit Torque Guide</a>
                    <a class="result__snippet">Deterministic magnetization switching &amp; spin Hall effect.</a>
                  </div>
                </body></html>
                """;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ddg, Encoding.UTF8, "text/html") };
            }
            if (url.Contains("api.tavily.com/search"))
            {
                string json = """{"results":[{"title":"Tavily Hit","url":"https://nature.com/articles/s41565","content":"Nano magnetic memory."}]}""";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (url.Contains("api.openalex.org/works"))
            {
                string oa = """
                {"results":[{
                  "title":"Spin-orbit torque switching in heavy-metal bilayers",
                  "publication_year":2024,
                  "cited_by_count":85,
                  "doi":"https://doi.org/10.1038/s41565-024-0001",
                  "authorships":[{"author":{"display_name":"A. Researcher"}}],
                  "abstract_inverted_index":{"Deterministic":[0],"switching":[1],"at":[2],"room":[3],"temperature.":[4]}
                }]}
                """;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(oa, Encoding.UTF8, "application/json") };
            }
            if (url.Contains("export.arxiv.org/api/query"))
            {
                string atom = """
                <?xml version="1.0" encoding="UTF-8"?>
                <feed xmlns="http://www.w3.org/2005/Atom">
                  <entry>
                    <id>http://arxiv.org/abs/2501.01234v1</id>
                    <published>2025-01-05T00:00:00Z</published>
                    <title>Field-free SOT Review</title>
                    <summary>Comprehensive review of field-free spin-orbit torque devices.</summary>
                    <author><name>B. Physicist</name></author>
                  </entry>
                </feed>
                """;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(atom, Encoding.UTF8, "application/atom+xml") };
            }
            if (url == "https://docs.example.org/sot")
            {
                string html = "<html><head><title>SOT Docs</title><style>body{color:red}</style></head><body><script>evil()</script><main><h1>Spin-Orbit Torque</h1><p>Current-induced torque switches ferromagnets.</p></main></body></html>";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        Task<IPAddress[]> FakeDns(string host, CancellationToken _) => Task.FromResult<IPAddress[]>(host switch
        {
            "internal.evil.test" => [IPAddress.Parse("192.168.1.10")],
            _ => [IPAddress.Parse("93.184.216.34")]
        });

        var toolkit = new SearchToolkit(handler, FakeDns);

        // 1. Auto web fallback: Bing 503 -> DuckDuckGo HTML unwrap
        var autoHits = await toolkit.SearchWebAsync("spin orbit torque", new AppSettings { SearchEngine = SearchEngineKind.Auto }, CancellationToken.None);
        var ddgHit = Assert.Single(autoHits);
        Assert.Equal("https://docs.example.org/sot", ddgHit.Url);
        Assert.Equal("Spin-Orbit Torque Guide", ddgHit.Title);
        Assert.Contains("spin Hall effect", ddgHit.Snippet);

        // 2. Explicit Tavily engine
        var tavHits = await toolkit.SearchWebAsync("sot", new AppSettings { SearchEngine = SearchEngineKind.Tavily, SearchApiKey = "tvly-1" }, CancellationToken.None);
        Assert.Single(tavHits);
        Assert.Equal("https://nature.com/articles/s41565", tavHits[0].Url);

        // 3. Academic search (OpenAlex + arXiv merged)
        var papers = await toolkit.SearchAcademicAsync("spin orbit torque", CancellationToken.None);
        Assert.Equal(2, papers.Count);
        Assert.All(papers, p => Assert.Equal("paper", p.Kind));
        Assert.Contains(papers, p => p.Url.StartsWith("https://arxiv.org/abs/2501.01234"));
        Assert.Contains(papers, p => p.Snippet.Contains("Deterministic switching at room temperature."));

        // 4. Clean webpage reader
        var (title, excerpt) = await toolkit.FetchWebpageAsync("https://docs.example.org/sot", CancellationToken.None);
        Assert.Equal("SOT Docs", title);
        Assert.Contains("Current-induced torque", excerpt);
        Assert.DoesNotContain("evil()", excerpt);

        // 5. SSRF protection: MUST throw BEFORE issuing any HTTP request
        int beforeSsrf = handler.CallCount;
        await Assert.ThrowsAsync<ArgumentException>(() => toolkit.FetchWebpageAsync("http://127.0.0.1/admin", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => toolkit.FetchWebpageAsync("https://169.254.169.254/latest/meta-data", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => toolkit.FetchWebpageAsync("file:///C:/Windows/win.ini", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => toolkit.FetchWebpageAsync("https://internal.evil.test/secret", CancellationToken.None));
        Assert.Equal(beforeSsrf, handler.CallCount);
    }
}
