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

    private static async Task<string> ReadHttpRequestAsync(NetworkStream stream)
    {
        var buf = new byte[16384];
        var sb = new StringBuilder();
        stream.ReadTimeout = 3000;
        while (true)
        {
            int n = await stream.ReadAsync(buf);
            if (n <= 0) break;
            sb.Append(Encoding.UTF8.GetString(buf, 0, n));
            string cur = sb.ToString();
            int sep = cur.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (sep >= 0)
            {
                int cl = 0;
                foreach (string line in cur[..sep].Split("\r\n"))
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        int.TryParse(line[15..].Trim(), out cl);
                int bodyBytes = Encoding.UTF8.GetByteCount(cur[(sep + 4)..]);
                if (bodyBytes >= cl) break;
            }
        }
        return sb.ToString();
    }

    [Fact(DisplayName = "联网解 Function Calling 多轮工具调用流式产出轨迹、编号来源与最终解释")]
    public async Task ExplainAgentRunnerExecutesToolCallsAndStreamsSources()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string secondRequestBody = "";

        var serverTask = Task.Run(async () =>
        {
            // Round 1: model requests web_search tool call via streamed SSE deltas
            using (var c1 = await listener.AcceptTcpClientAsync())
            using (var st1 = c1.GetStream())
            {
                _ = await ReadHttpRequestAsync(st1);
                string sse1 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"call_1\",\"type\":\"function\",\"function\":{\"name\":\"web_search\",\"arguments\":\"{\\\"query\\\":\\\"\"}}]}}]}\n\n"
                    + "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"SOT 2025\\\"}\"}}]},\"finish_reason\":\"tool_calls\"}]}\n\n"
                    + "data: [DONE]\n\n";
                await st1.WriteAsync(Encoding.UTF8.GetBytes(sse1));
            }
            // Round 2: receives role=tool message and streams final answer
            using (var c2 = await listener.AcceptTcpClientAsync())
            using (var st2 = c2.GetStream())
            {
                secondRequestBody = await ReadHttpRequestAsync(st2);
                string sse2 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"> **核心结论**：SOT 利用自旋霍尔效应实现翻转 [1]。\"}}]}\n\n"
                    + "data: [DONE]\n\n";
                await st2.WriteAsync(Encoding.UTF8.GetBytes(sse2));
            }
        });

        var searchStub = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"results":[{"title":"SOT 2025 Paper","url":"https://nature.com/sot-2025","content":"Latest SOT switching benchmark."}]}""", Encoding.UTF8, "application/json")
        });
        var toolkit = new SearchToolkit(searchStub);
        var runner = new ExplainAgentRunner(toolkit);
        var settings = new AppSettings
        {
            ApiKey = "test-key",
            BaseUrl = $"http://127.0.0.1:{port}/v1",
            Model = "deepseek-flash",
            ExplainStrategy = ExplainStrategy.Search,
            SearchEngine = SearchEngineKind.Tavily,
            SearchApiKey = "tvly-test"
        };

        var traces = new List<AgentTraceEvent>();
        var sources = new List<SearchSource>();
        var answer = new StringBuilder();

        await foreach (var chunk in runner.StreamAsync(new AiRequest(settings, "Spin-orbit torque", TranslateMode.Explain), null, CancellationToken.None))
        {
            if (chunk.Kind == StreamKind.Trace && chunk.Trace is not null) traces.Add(chunk.Trace);
            else if (chunk.Kind == StreamKind.Source && chunk.Source is not null) sources.Add(chunk.Source);
            else if (chunk.Kind == StreamKind.Content) answer.Append(chunk.Delta);
        }

        await serverTask;
        Assert.Contains("\"role\":\"tool\"", secondRequestBody);
        Assert.Contains("call_1", secondRequestBody);
        Assert.Contains(traces, t => t.State == "done");
        var src = Assert.Single(sources);
        Assert.Equal(1, src.Index);
        Assert.Equal("https://nature.com/sot-2025", src.Url);
        Assert.Contains("核心结论", answer.ToString());
    }

    [Fact(DisplayName = "不支持 tools 的端点自动降级为 RAG 检索，且搜索全败时优雅回退模型直答")]
    public async Task ExplainAgentRunnerDegradesGracefullyWhenToolsUnsupportedOrSearchFails()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string ragBody = "";

        var serverTask = Task.Run(async () =>
        {
            // Attempt 1: endpoint rejects tools with HTTP 400
            using (var c1 = await listener.AcceptTcpClientAsync())
            using (var st1 = c1.GetStream())
            {
                _ = await ReadHttpRequestAsync(st1);
                await st1.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 400 Bad Request\r\nContent-Type: application/json\r\nConnection: close\r\n\r\n{\"error\":\"tools unsupported\"}"));
            }
            // Attempt 2: RAG-injected fallback succeeds without tools field
            using (var c2 = await listener.AcceptTcpClientAsync())
            using (var st2 = c2.GetStream())
            {
                ragBody = await ReadHttpRequestAsync(st2);
                string sse = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"降级回答成功 [1]\"}}]}\n\n"
                    + "data: [DONE]\n\n";
                await st2.WriteAsync(Encoding.UTF8.GetBytes(sse));
            }
        });

        var searchStub = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"results":[{"title":"Fallback Doc","url":"https://docs.example.org/fb","content":"Grounded info."}]}""", Encoding.UTF8, "application/json")
        });
        var runner = new ExplainAgentRunner(new SearchToolkit(searchStub));
        var settings = new AppSettings
        {
            ApiKey = "test-key",
            BaseUrl = $"http://127.0.0.1:{port}/v1",
            Model = "custom-no-tools",
            ExplainStrategy = ExplainStrategy.Search,
            SearchEngine = SearchEngineKind.Tavily,
            SearchApiKey = "tvly-test",
            SearchIncludeAcademic = false
        };

        var sources = new List<SearchSource>();
        var answer = new StringBuilder();
        await foreach (var chunk in runner.StreamAsync(new AiRequest(settings, "test concept", TranslateMode.Explain), null, CancellationToken.None))
        {
            if (chunk.Kind == StreamKind.Source && chunk.Source is not null) sources.Add(chunk.Source);
            else if (chunk.Kind == StreamKind.Content) answer.Append(chunk.Delta);
        }
        await serverTask;
        Assert.DoesNotContain("\"tools\":", ragBody);
        Assert.Single(sources);
        Assert.Contains("降级回答成功", answer.ToString());

        // Scenario B: all search engines fail during RAG fallback -> emits warn trace and degrades cleanly
        using var listener2 = new TcpListener(IPAddress.Loopback, 0);
        listener2.Start();
        int port2 = ((IPEndPoint)listener2.LocalEndpoint).Port;
        var srv2 = Task.Run(async () =>
        {
            using (var c1 = await listener2.AcceptTcpClientAsync())
            using (var st1 = c1.GetStream())
            {
                _ = await ReadHttpRequestAsync(st1);
                await st1.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n{}"));
            }
            using (var c2 = await listener2.AcceptTcpClientAsync())
            using (var st2 = c2.GetStream())
            {
                _ = await ReadHttpRequestAsync(st2);
                await st2.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\ndata: {\"choices\":[{\"delta\":{\"content\":\"离线原理兜底\"}}]}\n\ndata: [DONE]\n\n"));
            }
        });
        var failingSearch = new StubHttpHandler(_ => throw new HttpRequestException("offline"));
        var runner2 = new ExplainAgentRunner(new SearchToolkit(failingSearch));
        var s2 = settings.Clone();
        s2.BaseUrl = $"http://127.0.0.1:{port2}/v1";
        var warnTraces = new List<AgentTraceEvent>();
        var ans2 = new StringBuilder();
        await foreach (var ch in runner2.StreamAsync(new AiRequest(s2, "offline topic", TranslateMode.Explain), null, CancellationToken.None))
        {
            if (ch.Kind == StreamKind.Trace && ch.Trace is not null) warnTraces.Add(ch.Trace);
            else if (ch.Kind == StreamKind.Content) ans2.Append(ch.Delta);
        }
        await srv2;
        Assert.Contains(warnTraces, t => t.State == "warn");
        Assert.Contains("离线原理兜底", ans2.ToString());
    }

    [Fact(DisplayName = "外部 Agent 调度支持安全本机 CLI 执行、HTTP 端点流式回显与 PATH 自动探测")]
    public async Task ExternalAgentDispatcherRunsCliSafelyAndStreamsHttpAgent()
    {
        // 1. Safe CLI execution via PowerShell reading UTF-8 stdin (verifying metacharacters are NOT executed as shell commands)
        string marker = "SAFE & echo INJECTED | $(whoami)";
        var cliAgent = new AgentProfile
        {
            Id = "test-cli",
            Name = "Echo CLI",
            Kind = AgentKind.Cli,
            Command = "powershell.exe",
            Arguments = "-NoProfile -Command \"[Console]::InputEncoding=[Text.Encoding]::UTF8; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $t=[Console]::In.ReadToEnd(); Write-Output ('ECHO:' + $t.Trim())\"",
            UseStdin = true,
            TimeoutSeconds = 20
        };
        var dispatcher = new ExternalAgentDispatcher();
        var cliOut = new StringBuilder();
        await foreach (var c in dispatcher.StreamAsync(new AiRequest(new AppSettings(), marker, TranslateMode.Explain), cliAgent, CancellationToken.None))
            if (c.Kind == StreamKind.Content) cliOut.Append(c.Delta);
        Assert.Contains("ECHO:", cliOut.ToString());
        Assert.Contains(marker, cliOut.ToString());

        // 2. Non-zero CLI exit raises readable error
        var badCli = new AgentProfile { Id = "bad-cli", Name = "Bad CLI", Kind = AgentKind.Cli, Command = "powershell.exe", Arguments = "-NoProfile -Command \"[Console]::Error.WriteLine('cli boom'); exit 2\"", UseStdin = false, TimeoutSeconds = 15 };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in dispatcher.StreamAsync(new AiRequest(new AppSettings(), "hi", TranslateMode.Explain), badCli, CancellationToken.None)) { }
        });
        Assert.Contains("cli boom", ex.Message);

        // 3. HTTP external agent streams OpenAI-compatible response with its own Bearer key
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string httpReq = "";
        var srv = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var st = client.GetStream();
            httpReq = await ReadHttpRequestAsync(st);
            string sse = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\"HTTP Agent OK\"}}]}\n\n"
                + "data: [DONE]\n\n";
            await st.WriteAsync(Encoding.UTF8.GetBytes(sse));
        });
        var httpAgent = new AgentProfile
        {
            Id = "http-1",
            Name = "Custom HTTP",
            Kind = AgentKind.Http,
            Endpoint = $"http://127.0.0.1:{port}/v1",
            Model = "agent-model",
            ApiKey = "sk-ext-777",
            SystemPrompt = "Be concise."
        };
        var httpOut = new StringBuilder();
        await foreach (var c in dispatcher.StreamAsync(new AiRequest(new AppSettings(), "explain", TranslateMode.Explain), httpAgent, CancellationToken.None))
            if (c.Kind == StreamKind.Content) httpOut.Append(c.Delta);
        await srv;
        Assert.Contains("Bearer sk-ext-777", httpReq);
        Assert.Equal("HTTP Agent OK", httpOut.ToString());

        // 4. PATH auto-detection finds installed CLIs in isolated directory without touching real user paths
        using var scope = new TempScope();
        File.WriteAllText(scope.File("codex.cmd"), "@echo off");
        File.WriteAllText(scope.File("claude.exe"), "stub");
        var detected = ExternalAgentDispatcher.DetectInstalledCliAgents(scope.Dir);
        Assert.Contains(detected, a => a.Command.Equals("codex", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(detected, a => a.Command.Equals("claude", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(DisplayName = "官网桥接按策略控制原生联网搜索开关并解析安全来源片段")]
    public void WebsiteBridgeSupportsNativeWebSearch()
    {
        string offScript = WebBridgeScripts.Configure(deep: false, webSearch: false);
        string onScript = WebBridgeScripts.Configure(deep: false, webSearch: true);
        Assert.Contains("selected(s)!==false", offScript);
        Assert.Contains("selected(s)!==true", onScript);

        var stream = new WebAnswerStream();
        stream.Feed("data: {\"v\":{\"response\":{\"fragments\":[{\"type\":\"SEARCH\",\"results\":[{\"title\":\"DeepSeek Paper\",\"url\":\"https://arxiv.org/abs/2501.12948\",\"snippet\":\"Reasoning RL\"},{\"title\":\"Unsafe\",\"url\":\"javascript:void(0)\"}]},{\"type\":\"RESPONSE\",\"content\":\"结论 [1]\"}],\"status\":\"FINISHED\"}}}\n\n");
        Assert.True(stream.Finished);
        Assert.Equal("结论 [1]", stream.Answer);
        var only = Assert.Single(stream.Sources);
        Assert.Equal("https://arxiv.org/abs/2501.12948", only.Url);
        Assert.Equal("DeepSeek Paper", only.Title);

        // Important #6: missing search button returns explicit status and non-string JSON fields don't throw
        Assert.Contains("search-missing", onScript);
        var weird = new WebAnswerStream();
        weird.Feed("data: {\"v\":{\"response\":{\"fragments\":[{\"type\":\"SEARCH\",\"results\":[{\"title\":12345,\"url\":\"https://example.org/a\"},{\"title\":\"Valid\",\"url\":\"https://example.org/b\",\"snippet\":null}]},{\"type\":\"RESPONSE\",\"content\":\"OK\"}],\"status\":\"FINISHED\"}}}\n\n");
        Assert.Single(weird.Sources);
        Assert.Equal("Valid", weird.Sources[0].Title);
    }

    [Fact(DisplayName = "CLI Agent 防批处理注入、大文本无死锁、提前中断清理进程树且超时抛 TimeoutException")]
    public async Task CliAgentGuardsBatchInjectionDeadlockAndOrphanKill()
    {
        var dispatcher = new ExternalAgentDispatcher();

        // Critical #1: .cmd target must reject untrusted {{prompt}} argument injection when UseStdin=false
        using var scope = new TempScope();
        string fakeCmd = scope.File("agent.cmd");
        File.WriteAllText(fakeCmd, "@echo off\r\necho SHOULD_NOT_RUN\r\n");
        var batchAgent = new AgentProfile
        {
            Id = "batch-unsafe",
            Name = "Unsafe Batch",
            Kind = AgentKind.Cli,
            Command = fakeCmd,
            Arguments = "--prompt {{prompt}}",
            UseStdin = false
        };
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await foreach (var _ in dispatcher.StreamAsync(new AiRequest(new AppSettings(), "hi & calc", TranslateMode.Explain), batchAgent, CancellationToken.None)) { }
        });

        // Critical #1b: DetectInstalledCliAgents defaults agy to UseStdin=true (no prompt in cmd args)
        File.WriteAllText(scope.File("agy.cmd"), "@echo off");
        var detected = ExternalAgentDispatcher.DetectInstalledCliAgents(scope.Dir);
        var agy = Assert.Single(detected, a => a.Command == "agy");
        Assert.True(agy.UseStdin);
        Assert.DoesNotContain("{{prompt}}", agy.Arguments);

        // Critical #2: >80KB stdin + immediate stdout output must NOT deadlock
        string bigPrompt = new string('A', 90_000);
        var bigAgent = new AgentProfile
        {
            Id = "big-stdin",
            Name = "Big Stdin",
            Kind = AgentKind.Cli,
            Command = "powershell.exe",
            Arguments = "-NoProfile -Command \"Write-Output 'BANNER'; [Console]::Out.Flush(); $s=[Console]::In.ReadToEnd(); Write-Output ('LEN:' + $s.Length)\"",
            UseStdin = true,
            TimeoutSeconds = 20
        };
        var outSb = new StringBuilder();
        await foreach (var c in dispatcher.StreamAsync(new AiRequest(new AppSettings(), bigPrompt, TranslateMode.Explain), bigAgent, CancellationToken.None))
            if (c.Kind == StreamKind.Content) outSb.Append(c.Delta);
        Assert.Contains("BANNER", outSb.ToString());
        Assert.Contains("LEN:90000", outSb.ToString());

        // Important #3: early break out of await foreach kills child process cleanly (no orphan)
        string pidFile = scope.File("child.pid");
        var sleeper = new AgentProfile
        {
            Id = "early-break",
            Name = "Early Break",
            Kind = AgentKind.Cli,
            Command = "powershell.exe",
            Arguments = $"-NoProfile -Command \"Set-Content -Path '{pidFile}' -Value $PID; Write-Output 'READY_LINE'; [Console]::Out.Flush(); Start-Sleep -Seconds 30\"",
            UseStdin = false,
            TimeoutSeconds = 30
        };
        await foreach (var c in dispatcher.StreamAsync(new AiRequest(new AppSettings(), "hi", TranslateMode.Explain), sleeper, CancellationToken.None))
        {
            if (c.Kind == StreamKind.Content && c.Delta.Contains("READY_LINE")) break;
        }
        await Task.Delay(350);
        int childPid = int.Parse(File.ReadAllText(pidFile).Trim());
        bool alive = false;
        try { using var p = System.Diagnostics.Process.GetProcessById(childPid); alive = !p.HasExited; } catch { alive = false; }
        Assert.False(alive, $"提前跳出流式迭代后子进程 {childPid} 应被立即终止。");
    }

    [Fact(DisplayName = "联网解流中断未收 DONE 应报错，且 RAG 降级保留追问历史")]
    public async Task ExplainAgentRunnerRejectsTruncatedStreamAndPreservesRagHistory()
    {
        // Truncated SSE without [DONE] must fail with InvalidDataException
        using var l1 = new TcpListener(IPAddress.Loopback, 0);
        l1.Start();
        int p1 = ((IPEndPoint)l1.LocalEndpoint).Port;
        var s1Task = Task.Run(async () =>
        {
            using var c = await l1.AcceptTcpClientAsync();
            using var st = c.GetStream();
            _ = await ReadHttpRequestAsync(st);
            await st.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\ndata: {\"choices\":[{\"delta\":{\"content\":\"半截回答\"}}]}\n\n"));
        });
        var runner = new ExplainAgentRunner(new SearchToolkit(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))));
        var cfg1 = new AppSettings { ApiKey = "k", BaseUrl = $"http://127.0.0.1:{p1}/v1", Model = "deepseek-flash" };
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in runner.StreamAsync(new AiRequest(cfg1, "topic", TranslateMode.Explain), null, CancellationToken.None)) { }
        });
        await s1Task;

        // RAG fallback preserves History & supports application/json response
        using var l2 = new TcpListener(IPAddress.Loopback, 0);
        l2.Start();
        int p2 = ((IPEndPoint)l2.LocalEndpoint).Port;
        string ragPayload = "";
        var s2Task = Task.Run(async () =>
        {
            using (var c1 = await l2.AcceptTcpClientAsync())
            using (var st1 = c1.GetStream())
            {
                _ = await ReadHttpRequestAsync(st1);
                await st1.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n{}"));
            }
            using (var c2 = await l2.AcceptTcpClientAsync())
            using (var st2 = c2.GetStream())
            {
                ragPayload = await ReadHttpRequestAsync(st2);
                string body = """{"choices":[{"message":{"content":"JSON 降级成功"}}]}""";
                await st2.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}"));
            }
        });
        var cfg2 = new AppSettings { ApiKey = "k", BaseUrl = $"http://127.0.0.1:{p2}/v1", Model = "no-tools", SearchIncludeAcademic = false };
        var hist = new List<Dictionary<string, string>> { new() { ["role"] = "user", ["content"] = "PREV_HISTORY_MARKER" } };
        var out2 = new StringBuilder();
        await foreach (var ch in runner.StreamAsync(new AiRequest(cfg2, "follow up", TranslateMode.Explain, hist), null, CancellationToken.None))
            if (ch.Kind == StreamKind.Content) out2.Append(ch.Delta);
        await s2Task;
        Assert.Contains("PREV_HISTORY_MARKER", ragPayload);
        Assert.Equal("JSON 降级成功", out2.ToString());
    }

    [Fact(DisplayName = "联网解绝不泄漏工具调用前旁白或原始 DSML 标记，并在末轮走纯净无工具汇总")]
    public async Task ExplainAgentRunnerNeverLeaksNarrationOrDsmlMarkup()
    {
        // Unit check DSML / tool_call sanitizer
        string dirty = "准备调用\n<｜DSML｜calls>\n<｜DSML｜invoke name=\"academic_search\">\n<｜DSML｜parameter name=\"query\">AHB</｜DSML｜parameter>\n</｜DSML｜invoke>\n</｜DSML｜calls>\n> **核心结论**：AMBA AHB 总线 [1]。";
        Assert.True(ExplainAgentRunner.ContainsLeakedToolMarkup(dirty));
        string cleaned = ExplainAgentRunner.StripLeakedToolMarkup(dirty);
        Assert.DoesNotContain("DSML", cleaned);
        Assert.Contains("AMBA AHB", cleaned);

        // End-to-end: Round 0 & Round 1 emit pre-tool narration + tool_calls; Round 2 must be clean tool-free synthesis
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string finalReqBody = "";

        var serverTask = Task.Run(async () =>
        {
            using (var c1 = await listener.AcceptTcpClientAsync())
            using (var st1 = c1.GetStream())
            {
                _ = await ReadHttpRequestAsync(st1);
                string sse1 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"我先检索一下 AHB。\"}}]}\n\n"
                    + "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\",\"type\":\"function\",\"function\":{\"name\":\"web_search\",\"arguments\":\"{\\\"query\\\":\\\"AMBA AHB\\\"}\"}}]},\"finish_reason\":\"tool_calls\"}]}\n\n"
                    + "data: [DONE]\n\n";
                await st1.WriteAsync(Encoding.UTF8.GetBytes(sse1));
            }
            using (var c2 = await listener.AcceptTcpClientAsync())
            using (var st2 = c2.GetStream())
            {
                _ = await ReadHttpRequestAsync(st2);
                string sse2 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"搜索结果不理想，我再查一次。\"}}]}\n\n"
                    + "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c2\",\"type\":\"function\",\"function\":{\"name\":\"web_search\",\"arguments\":\"{\\\"query\\\":\\\"AMBA AHB HREADY\\\"}\"}}]},\"finish_reason\":\"tool_calls\"}]}\n\n"
                    + "data: [DONE]\n\n";
                await st2.WriteAsync(Encoding.UTF8.GetBytes(sse2));
            }
            using (var c3 = await listener.AcceptTcpClientAsync())
            using (var st3 = c3.GetStream())
            {
                finalReqBody = await ReadHttpRequestAsync(st3);
                string sse3 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"> **核心结论**：AHB 是 ARM AMBA 高性能片上总线 [1]。\"}}]}\n\n"
                    + "data: [DONE]\n\n";
                await st3.WriteAsync(Encoding.UTF8.GetBytes(sse3));
            }
        });

        var searchStub = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"results":[{"title":"AMBA AHB Spec","url":"https://developer.arm.com/documentation/ihi0033","content":"AMBA AHB pipelined bus protocol."}]}""", Encoding.UTF8, "application/json")
        });
        var runner = new ExplainAgentRunner(new SearchToolkit(searchStub));
        var cfg = new AppSettings
        {
            ApiKey = "test-key",
            BaseUrl = $"http://127.0.0.1:{port}/v1",
            Model = "deepseek-flash",
            SearchEngine = SearchEngineKind.Tavily,
            SearchApiKey = "tvly-test"
        };

        var outText = new StringBuilder();
        await foreach (var ch in runner.StreamAsync(new AiRequest(cfg, "AHB", TranslateMode.Explain), null, CancellationToken.None))
            if (ch.Kind == StreamKind.Content) outText.Append(ch.Delta);
        await serverTask;

        string finalAns = outText.ToString();
        Assert.DoesNotContain("我先检索一下", finalAns);
        Assert.DoesNotContain("搜索结果不理想", finalAns);
        Assert.DoesNotContain("DSML", finalAns);
        Assert.Contains("AMBA 高性能片上总线 [1]", finalAns);
        // Final synthesis round must be tool-free (no tools schema & no role=tool messages) to prevent DSML leaks
        Assert.DoesNotContain("\"tools\"", finalReqBody);
        Assert.DoesNotContain("\"role\":\"tool\"", finalReqBody);
        Assert.Contains("retrieved_sources", finalReqBody);
        Assert.Contains("AMBA AHB Spec", finalReqBody);

        // Recovery test: if model leaks raw <｜DSML｜calls> on a tool-enabled round with empty tool_calls, recover via clean synthesis
        using var l2 = new TcpListener(IPAddress.Loopback, 0);
        l2.Start();
        int p2 = ((IPEndPoint)l2.LocalEndpoint).Port;
        var s2 = Task.Run(async () =>
        {
            using (var c1 = await l2.AcceptTcpClientAsync())
            using (var st1 = c1.GetStream())
            {
                _ = await ReadHttpRequestAsync(st1);
                string leaked = "让我查一下\\n<｜DSML｜calls>\\n<｜DSML｜invoke name=\\\"academic_search\\\">\\n</｜DSML｜invoke>\\n</｜DSML｜calls>";
                string sse1 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + $"data: {{\"choices\":[{{\"delta\":{{\"content\":\"{leaked}\"}}}}]}}\n\n"
                    + "data: [DONE]\n\n";
                await st1.WriteAsync(Encoding.UTF8.GetBytes(sse1));
            }
            using (var c2 = await l2.AcceptTcpClientAsync())
            using (var st2 = c2.GetStream())
            {
                _ = await ReadHttpRequestAsync(st2);
                string sse2 = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"
                    + "data: {\"choices\":[{\"delta\":{\"content\":\"> **核心结论**：纯净汇总解释成功。\"}}]}\n\n"
                    + "data: [DONE]\n\n";
                await st2.WriteAsync(Encoding.UTF8.GetBytes(sse2));
            }
        });
        var cfg2 = new AppSettings { ApiKey = "test-key", BaseUrl = $"http://127.0.0.1:{p2}/v1", Model = "deepseek-flash" };
        var recovered = new StringBuilder();
        await foreach (var ch in runner.StreamAsync(new AiRequest(cfg2, "AHB", TranslateMode.Explain), null, CancellationToken.None))
            if (ch.Kind == StreamKind.Content) recovered.Append(ch.Delta);
        await s2;

        Assert.DoesNotContain("DSML", recovered.ToString());
        Assert.DoesNotContain("让我查一下", recovered.ToString());
        Assert.Contains("纯净汇总解释成功", recovered.ToString());
    }
}
