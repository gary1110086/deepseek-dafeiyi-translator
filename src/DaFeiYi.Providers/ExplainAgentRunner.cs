using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using DaFeiYi.Core;

namespace DaFeiYi.Providers;

public sealed class ExplainAgentRunner
{
    private const int MaxToolRounds = 4;

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly HttpClient LoopbackHttp = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private readonly SearchToolkit _toolkit;

    public ExplainAgentRunner(SearchToolkit? toolkit = null) => _toolkit = toolkit ?? new SearchToolkit();

    private static HttpClient ClientFor(Uri uri) => uri.IsLoopback ? LoopbackHttp : Http;

    private sealed class ToolCallAcc
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public StringBuilder Arguments { get; } = new();
    }

    public async IAsyncEnumerable<AiStreamChunk> StreamAsync(
        AiRequest req,
        AgentProfile? specialist,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var s = req.Settings;
        if (string.IsNullOrWhiteSpace(s.ApiKey))
            throw new ArgumentException("请先在「设置 → 连接与模型」填写 API Key。");
        if (string.IsNullOrWhiteSpace(req.InputText))
            throw new ArgumentException("没有选中文字。");
        if (req.InputText.Length > 6000)
            throw new ArgumentException("选中文字超过 6000 字符，请缩小选区。");

        var endpoint = PromptEngine.ValidateEndpoint(s.BaseUrl);
        int timeoutSec = specialist?.TimeoutSeconds is > 0 ? specialist.TimeoutSeconds : (s.Thinking && PromptEngine.SupportsThinking(s.Model) ? 180 : 120);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

        bool includeAcademic = s.SearchIncludeAcademic || specialist?.BuiltInPreset == "scholar";
        bool allowPageRead = s.SearchAllowPageRead;
        bool hasTermLookup = req.TermLookup is not null;

        string sysPrompt = PromptEngine.BuildSearchExplainSystemPrompt(s, req.InputText, specialist, req.TermReference);
        var messages = new List<Dictionary<string, object>>
        {
            new() { ["role"] = "system", ["content"] = sysPrompt }
        };
        if (req.History is { Count: > 0 })
        {
            foreach (var h in req.History)
                if (!string.Equals(h.GetValueOrDefault("role"), "system", StringComparison.OrdinalIgnoreCase))
                    messages.Add(new Dictionary<string, object> { ["role"] = h["role"], ["content"] = h["content"] });
        }
        messages.Add(new Dictionary<string, object> { ["role"] = "user", ["content"] = req.InputText });

        var tools = BuildToolsSchema(includeAcademic, allowPageRead, hasTermLookup);
        var collectedSources = new List<SearchSource>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int round = 0; round < MaxToolRounds; round++)
        {
            bool allowTools = round < MaxToolRounds - 1;
            string payload = BuildPayload(s, messages, allowTools ? tools : null);
            HttpResponseMessage resp;
            try
            {
                using var httpReq = new HttpRequestMessage(HttpMethod.Post, endpoint);
                httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.ApiKey.Trim());
                httpReq.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                resp = await ClientFor(endpoint).SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。");
            }

            // Graceful fallback: endpoint rejects tools with HTTP 400 / 422 -> RAG pre-retrieval
            if (round == 0 && allowTools && resp.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity)
            {
                resp.Dispose();
                await foreach (var fbChunk in RunRagFallbackAsync(req, specialist, endpoint, includeAcademic, collectedSources, seenUrls, timeoutSec, timeout.Token, ct).ConfigureAwait(false))
                    yield return fbChunk;
                yield break;
            }

            var roundContent = new StringBuilder();
            var roundReasoning = new StringBuilder();
            var toolCalls = new SortedDictionary<int, ToolCallAcc>();
            string? finishReason = null;
            bool streamDone = false;

            using (resp)
            {
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException(DeepSeekApiProvider.StatusError((int)resp.StatusCode));

                if (resp.Content.Headers.ContentType?.MediaType == "application/json")
                {
                    string raw;
                    try { raw = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。"); }
                    var (c, r, tcs, fr) = ParseNonStreamJson(raw);
                    if (r.Length > 0) { roundReasoning.Append(r); yield return new AiStreamChunk(StreamKind.Reasoning, r); }
                    if (c.Length > 0) { roundContent.Append(c); if (tcs.Count == 0) yield return new AiStreamChunk(StreamKind.Content, c); }
                    foreach (var kv in tcs) toolCalls[kv.Key] = kv.Value;
                    finishReason = fr;
                    streamDone = true;
                }
                else
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    var frame = new StringBuilder();
                    while (true)
                    {
                        string? line;
                        try { line = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。");
                        }
                        if (line is null) break;
                        if (line.Length == 0)
                        {
                            if (frame.Length == 0) continue;
                            string data = frame.ToString().Trim();
                            frame.Clear();
                            if (data == "[DONE]") { streamDone = true; break; }
                            var (c, r, fr) = ParseSseDelta(data, toolCalls);
                            if (r.Length > 0) { roundReasoning.Append(r); yield return new AiStreamChunk(StreamKind.Reasoning, r); }
                            if (c.Length > 0) { roundContent.Append(c); if (toolCalls.Count == 0) yield return new AiStreamChunk(StreamKind.Content, c); }
                            if (!string.IsNullOrEmpty(fr)) finishReason = fr;
                        }
                        else if (line.StartsWith("data:", StringComparison.Ordinal))
                        {
                            if (frame.Length > 0) frame.Append('\n');
                            frame.Append(line[5..].TrimStart());
                        }
                    }
                }
            }

            if (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
                throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。");
            ct.ThrowIfCancellationRequested();
            if (!streamDone && toolCalls.Count == 0)
                throw new InvalidDataException("连接在生成完成前断开，可点击重试。");

            if (toolCalls.Count == 0 || !allowTools)
            {
                if (roundContent.Length == 0 && finishReason != "tool_calls")
                    throw new InvalidDataException("服务未返回可显示的解释内容。");
                yield break;
            }

            // Append assistant message with tool_calls (preserving reasoning_content when present)
            var callList = toolCalls.Values.Select(tc => new Dictionary<string, object>
            {
                ["id"] = string.IsNullOrWhiteSpace(tc.Id) ? "call_" + Guid.NewGuid().ToString("N")[..8] : tc.Id,
                ["type"] = "function",
                ["function"] = new Dictionary<string, object>
                {
                    ["name"] = tc.Name,
                    ["arguments"] = tc.Arguments.Length == 0 ? "{}" : tc.Arguments.ToString()
                }
            }).ToList();

            var assistantMsg = new Dictionary<string, object>
            {
                ["role"] = "assistant",
                ["content"] = roundContent.Length > 0 ? roundContent.ToString() : "",
                ["tool_calls"] = callList
            };
            if (roundReasoning.Length > 0) assistantMsg["reasoning_content"] = roundReasoning.ToString();
            messages.Add(assistantMsg);

            // Emit running traces & execute tool calls in parallel
            var execTasks = new List<(string CallId, string StepId, string Icon, string Label, string QuerySummary, Task<(string ToolJson, List<SearchSource> NewSources, string StatusText, bool Warn)> Work)>();
            int stepSeq = 0;
            foreach (var call in callList)
            {
                string callId = (string)call["id"];
                var fn = (Dictionary<string, object>)call["function"];
                string fnName = (string)fn["name"];
                string fnArgs = (string)fn["arguments"];
                string stepId = $"r{round}_s{stepSeq++}";
                var (icon, label, detail) = DescribeToolCall(fnName, fnArgs);
                yield return new AiStreamChunk(StreamKind.Trace, "", null, new AgentTraceEvent(stepId, icon, label, detail, "running"));
                execTasks.Add((callId, stepId, icon, label, detail, ExecuteToolAsync(fnName, fnArgs, req, timeout.Token)));
            }

            try { await Task.WhenAll(execTasks.Select(t => t.Work)).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"联网检索超时（>{timeoutSec} 秒），请稍后重试。");
            }

            foreach (var item in execTasks)
            {
                var (toolJson, newSources, statusText, warn) = await item.Work.ConfigureAwait(false);
                var numbered = new List<SearchSource>();
                foreach (var src in newSources)
                {
                    if (!string.IsNullOrEmpty(src.Url) && !seenUrls.Add(src.Url)) continue;
                    var indexed = src with { Index = collectedSources.Count + 1 };
                    collectedSources.Add(indexed);
                    numbered.Add(indexed);
                    yield return new AiStreamChunk(StreamKind.Source, "", indexed, null);
                }

                // Rewrite toolJson with assigned global citation indices when sources were produced
                string finalToolPayload = numbered.Count > 0 ? SerializeNumberedHits(numbered) : toolJson;
                yield return new AiStreamChunk(StreamKind.Trace, "", null,
                    new AgentTraceEvent(item.StepId, item.Icon, item.Label, $"{item.QuerySummary} · {statusText}", warn ? "warn" : "done"));

                messages.Add(new Dictionary<string, object>
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = item.CallId,
                    ["content"] = finalToolPayload
                });
            }
        }
    }

    private async IAsyncEnumerable<AiStreamChunk> RunRagFallbackAsync(
        AiRequest req,
        AgentProfile? specialist,
        Uri endpoint,
        bool includeAcademic,
        List<SearchSource> collected,
        HashSet<string> seenUrls,
        int timeoutSec,
        CancellationToken timeoutToken,
        [EnumeratorCancellation] CancellationToken userCt)
    {
        string query = BuildCompactQuery(req.InputText);
        yield return new AiStreamChunk(StreamKind.Trace, "", null,
            new AgentTraceEvent("rag-web", "🔍", "联网检索", query, "running"));

        var webTask = SafeSearch(() => _toolkit.SearchWebAsync(query, req.Settings, timeoutToken, 4));
        var acadTask = includeAcademic
            ? SafeSearch(() => _toolkit.SearchAcademicAsync(query, timeoutToken, 3))
            : Task.FromResult<IReadOnlyList<SearchSource>>([]);

        await Task.WhenAll(webTask, acadTask).ConfigureAwait(false);

        foreach (var src in webTask.Result.Concat(acadTask.Result))
        {
            if (!seenUrls.Add(src.Url)) continue;
            var indexed = src with { Index = collected.Count + 1 };
            collected.Add(indexed);
            yield return new AiStreamChunk(StreamKind.Source, "", indexed, null);
        }

        yield return new AiStreamChunk(StreamKind.Trace, "", null,
            new AgentTraceEvent("rag-web", "🔍", "联网检索",
                collected.Count > 0 ? $"命中 {collected.Count} 条参考来源" : "暂未命中实时结果，已切回模型原理解释",
                collected.Count > 0 ? "done" : "warn"));

        var sb = new StringBuilder(req.InputText);
        if (collected.Count > 0)
        {
            sb.Append("\n\n<retrieved_sources>\n");
            foreach (var src in collected)
                sb.Append($"[{src.Index}] ({src.KindLabel}) {src.Title} — {src.Domain} {src.Meta}\n{src.Snippet}\n\n");
            sb.Append("</retrieved_sources>");
        }

        string sys = PromptEngine.BuildSearchExplainSystemPrompt(req.Settings, req.InputText, specialist, req.TermReference);
        var messages = new List<Dictionary<string, object>>
        {
            new() { ["role"] = "system", ["content"] = sys }
        };
        if (req.History is { Count: > 0 })
        {
            foreach (var h in req.History)
                if (!string.Equals(h.GetValueOrDefault("role"), "system", StringComparison.OrdinalIgnoreCase))
                    messages.Add(new Dictionary<string, object> { ["role"] = h["role"], ["content"] = h["content"] });
        }
        messages.Add(new Dictionary<string, object> { ["role"] = "user", ["content"] = sb.ToString() });

        HttpResponseMessage resp;
        try
        {
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, endpoint);
            httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", req.Settings.ApiKey.Trim());
            httpReq.Content = new StringContent(BuildPayload(req.Settings, messages, null), Encoding.UTF8, "application/json");
            resp = await ClientFor(endpoint).SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, timeoutToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!userCt.IsCancellationRequested)
        {
            throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。");
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode) throw new InvalidOperationException(DeepSeekApiProvider.StatusError((int)resp.StatusCode));

            if (resp.Content.Headers.ContentType?.MediaType == "application/json")
            {
                string raw;
                try { raw = await resp.Content.ReadAsStringAsync(timeoutToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!userCt.IsCancellationRequested) { throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。"); }
                var (c, r, _, _) = ParseNonStreamJson(raw);
                if (r.Length > 0) yield return new AiStreamChunk(StreamKind.Reasoning, r);
                if (string.IsNullOrWhiteSpace(c)) throw new InvalidDataException("服务未返回可显示的解释内容。");
                yield return new AiStreamChunk(StreamKind.Content, c);
                yield break;
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(timeoutToken).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var frame = new StringBuilder();
            var dummy = new SortedDictionary<int, ToolCallAcc>();
            bool done = false, gotText = false;
            while (true)
            {
                string? line;
                try { line = await reader.ReadLineAsync(timeoutToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!userCt.IsCancellationRequested) { throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。"); }
                if (line is null) break;
                if (line.Length == 0)
                {
                    if (frame.Length == 0) continue;
                    string data = frame.ToString().Trim();
                    frame.Clear();
                    if (data == "[DONE]") { done = true; break; }
                    var (c, r, _) = ParseSseDelta(data, dummy);
                    if (r.Length > 0) yield return new AiStreamChunk(StreamKind.Reasoning, r);
                    if (c.Length > 0) { gotText = true; yield return new AiStreamChunk(StreamKind.Content, c); }
                }
                else if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (frame.Length > 0) frame.Append('\n');
                    frame.Append(line[5..].TrimStart());
                }
            }
            if (timeoutToken.IsCancellationRequested && !userCt.IsCancellationRequested)
                throw new TimeoutException($"联网解释超时（>{timeoutSec} 秒），请稍后重试。");
            userCt.ThrowIfCancellationRequested();
            if (!done) throw new InvalidDataException("连接在生成完成前断开，可点击重试。");
            if (!gotText) throw new InvalidDataException("服务未返回可显示的解释内容。");
        }
    }

    private async Task<(string ToolJson, List<SearchSource> NewSources, string StatusText, bool Warn)> ExecuteToolAsync(
        string name, string argsJson, AiRequest req, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson);
            var root = doc.RootElement;

            if (name == "web_search")
            {
                string q = root.TryGetProperty("query", out var qe) ? qe.GetString() ?? "" : "";
                var hits = await _toolkit.SearchWebAsync(q, req.Settings, ct, 5).ConfigureAwait(false);
                return hits.Count > 0
                    ? ("", hits.ToList(), $"命中 {hits.Count} 条网页", false)
                    : ("{\"status\":\"empty\",\"note\":\"未检索到网页结果，可换关键词或基于已有原理谨慎说明。\"}", [], "未命中网页", true);
            }
            if (name == "academic_search")
            {
                string q = root.TryGetProperty("query", out var qe) ? qe.GetString() ?? "" : "";
                var hits = await _toolkit.SearchAcademicAsync(q, ct, 4).ConfigureAwait(false);
                return hits.Count > 0
                    ? ("", hits.ToList(), $"找到 {hits.Count} 篇论文", false)
                    : ("{\"status\":\"empty\",\"note\":\"未检索到相关论文，可尝试英文术语或直接原理说明。\"}", [], "未命中论文", true);
            }
            if (name == "fetch_webpage")
            {
                string url = root.TryGetProperty("url", out var ue) ? ue.GetString() ?? "" : "";
                var (title, excerpt) = await _toolkit.FetchWebpageAsync(url, ct, 4500).ConfigureAwait(false);
                string json = JsonSerializer.Serialize(new { title, url, excerpt });
                return (json, [], "已精读正文", false);
            }
            if (name == "lookup_terms" && req.TermLookup is not null)
            {
                string q = root.TryGetProperty("query", out var qe) ? qe.GetString() ?? "" : "";
                string found = req.TermLookup(q);
                return (JsonSerializer.Serialize(new { matches = found }), [], string.IsNullOrWhiteSpace(found) ? "术语本无记录" : "命中本地术语", false);
            }
            return ("{\"status\":\"unsupported\"}", [], "工具未启用", true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return (JsonSerializer.Serialize(new { status = "error", message = ex.Message }), [], "已跳过（" + ShortErr(ex.Message) + "）", true);
        }
    }

    private static string SerializeNumberedHits(List<SearchSource> sources) =>
        JsonSerializer.Serialize(sources.Select(s => new
        {
            index = s.Index,
            kind = s.Kind,
            title = s.Title,
            url = s.Url,
            domain = s.Domain,
            meta = s.Meta,
            snippet = s.Snippet
        }));

    private static (string Icon, string Label, string Detail) DescribeToolCall(string name, string argsJson)
    {
        string argVal = "";
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson);
            if (doc.RootElement.TryGetProperty("query", out var q)) argVal = q.GetString() ?? "";
            else if (doc.RootElement.TryGetProperty("url", out var u)) argVal = UrlSafetyPolicy.ExtractDomain(u.GetString());
        }
        catch { }
        if (argVal.Length > 34) argVal = argVal[..34] + "…";
        return name switch
        {
            "academic_search" => ("📚", "检索学术论文", argVal),
            "fetch_webpage" => ("📄", "精读网页正文", argVal),
            "lookup_terms" => ("🔖", "查询本地术语本", argVal),
            _ => ("🔍", "检索网页", argVal)
        };
    }

    private static object[] BuildToolsSchema(bool includeAcademic, bool allowPageRead, bool hasTermLookup)
    {
        var tools = new List<object>
        {
            ToolDef("web_search", "Search live web pages for up-to-date concepts, documentation, news, libraries, or error messages.", "query", "Concise search keywords in English or Chinese")
        };
        if (includeAcademic)
            tools.Add(ToolDef("academic_search", "Search academic papers on arXiv and OpenAlex for scholarly definitions, methods, and citations.", "query", "Academic topic, method name, or paper title in English")) ;
        if (allowPageRead)
            tools.Add(ToolDef("fetch_webpage", "Read the clean text excerpt of a public HTTPS webpage returned by search tools.", "url", "The exact HTTPS URL to read"));
        if (hasTermLookup)
            tools.Add(ToolDef("lookup_terms", "Look up saved user terms and preferred translations in the local personal glossary.", "query", "Technical term to check"));
        return tools.ToArray();
    }

    private static object ToolDef(string name, string description, string paramName, string paramDesc) => new
    {
        type = "function",
        function = new
        {
            name,
            description,
            parameters = new
            {
                type = "object",
                properties = new Dictionary<string, object>
                {
                    [paramName] = new { type = "string", description = paramDesc }
                },
                required = new[] { paramName }
            }
        }
    };

    private static string BuildPayload(AppSettings s, List<Dictionary<string, object>> messages, object[]? tools)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = s.Model.Trim(),
            ["messages"] = messages,
            ["stream"] = true,
            ["max_tokens"] = s.Thinking && PromptEngine.SupportsThinking(s.Model) ? 16384 : 4096
        };
        if (tools is { Length: > 0 })
        {
            body["tools"] = tools;
            body["tool_choice"] = "auto";
        }
        if (PromptEngine.SupportsThinking(s.Model))
        {
            body["thinking"] = new { type = s.Thinking ? "enabled" : "disabled" };
            if (s.Thinking) body["reasoning_effort"] = "high";
        }
        return JsonSerializer.Serialize(body);
    }

    private static (string Content, string Reasoning, string? FinishReason) ParseSseDelta(string data, SortedDictionary<int, ToolCallAcc> acc)
    {
        try
        {
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out _))
                throw new InvalidDataException("服务在生成过程中返回错误，请稍后重试。");
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                return ("", "", null);

            var first = choices[0];
            string content = "", reasoning = "";
            if (first.TryGetProperty("delta", out var d) && d.ValueKind == JsonValueKind.Object)
            {
                if (d.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String)
                    content = c.GetString() ?? "";
                if (d.TryGetProperty("reasoning_content", out var rc) && rc.ValueKind == JsonValueKind.String)
                    reasoning = rc.GetString() ?? "";
                else if (d.TryGetProperty("reasoning", out var r) && r.ValueKind == JsonValueKind.String)
                    reasoning = r.GetString() ?? "";

                if (d.TryGetProperty("tool_calls", out var tcs) && tcs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tc in tcs.EnumerateArray())
                    {
                        int idx = tc.TryGetProperty("index", out var iEl) && iEl.TryGetInt32(out int iv) ? iv : 0;
                        if (!acc.TryGetValue(idx, out var slot)) { slot = new ToolCallAcc(); acc[idx] = slot; }
                        if (tc.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String && idEl.GetString() is { Length: > 0 } id)
                            slot.Id = id;
                        if (tc.TryGetProperty("function", out var fn) && fn.ValueKind == JsonValueKind.Object)
                        {
                            if (fn.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String && nEl.GetString() is { Length: > 0 } nm)
                                slot.Name += nm;
                            if (fn.TryGetProperty("arguments", out var aEl) && aEl.ValueKind == JsonValueKind.String && aEl.GetString() is { Length: > 0 } arg)
                                slot.Arguments.Append(arg);
                        }
                    }
                }
            }
            string? reason = first.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String ? fr.GetString() : null;
            return (content, reasoning, reason);
        }
        catch (InvalidDataException) { throw; }
        catch { return ("", "", null); }
    }

    private static (string Content, string Reasoning, SortedDictionary<int, ToolCallAcc> ToolCalls, string? FinishReason) ParseNonStreamJson(string raw)
    {
        var acc = new SortedDictionary<int, ToolCallAcc>();
        using var doc = JsonDocument.Parse(raw);
        var first = doc.RootElement.GetProperty("choices")[0];
        var msg = first.GetProperty("message");
        string reasoning = msg.TryGetProperty("reasoning_content", out var rc) && rc.ValueKind == JsonValueKind.String ? rc.GetString() ?? "" : "";
        string content = msg.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : "";
        if (msg.TryGetProperty("tool_calls", out var tcs) && tcs.ValueKind == JsonValueKind.Array)
        {
            int idx = 0;
            foreach (var tc in tcs.EnumerateArray())
            {
                var slot = new ToolCallAcc
                {
                    Id = tc.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : ""
                };
                if (tc.TryGetProperty("function", out var fn) && fn.ValueKind == JsonValueKind.Object)
                {
                    slot.Name = fn.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    if (fn.TryGetProperty("arguments", out var aEl)) slot.Arguments.Append(aEl.GetString() ?? "");
                }
                acc[idx++] = slot;
            }
        }
        string? fr = first.TryGetProperty("finish_reason", out var frEl) && frEl.ValueKind == JsonValueKind.String ? frEl.GetString() : null;
        return (content, reasoning, acc, fr);
    }

    private static async Task<IReadOnlyList<SearchSource>> SafeSearch(Func<Task<IReadOnlyList<SearchSource>>> fn)
    {
        try { return await fn().ConfigureAwait(false); }
        catch { return []; }
    }

    private static string BuildCompactQuery(string input)
    {
        string flat = string.Join(" ", (input ?? "").Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
        return flat.Length > 120 ? flat[..120].Trim() : flat.Trim();
    }

    private static string ShortErr(string msg) => msg.Length > 28 ? msg[..28] + "…" : msg;
}
