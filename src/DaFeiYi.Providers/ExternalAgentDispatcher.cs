using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using DaFeiYi.Core;

namespace DaFeiYi.Providers;

public sealed class ExternalAgentDispatcher
{
    private readonly ExplainAgentRunner _runner;
    private readonly DeepSeekApiProvider _api;

    public ExternalAgentDispatcher(ExplainAgentRunner? runner = null, DeepSeekApiProvider? api = null)
    {
        _runner = runner ?? new ExplainAgentRunner();
        _api = api ?? new DeepSeekApiProvider();
    }

    public async IAsyncEnumerable<AiStreamChunk> StreamAsync(
        AiRequest req,
        AgentProfile agent,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var profile = agent.Clone();
        profile.Normalize();

        if (profile.Kind == AgentKind.BuiltIn)
        {
            yield return new AiStreamChunk(StreamKind.Trace, "", null,
                new AgentTraceEvent("agent-builtin", "🤖", $"专题 Agent · {profile.Name}", profile.Description, "running"));
            await foreach (var chunk in _runner.StreamAsync(req, profile, ct).ConfigureAwait(false))
                yield return chunk;
            yield return new AiStreamChunk(StreamKind.Trace, "", null,
                new AgentTraceEvent("agent-builtin", "🤖", $"专题 Agent · {profile.Name}", "已完成", "done"));
            yield break;
        }

        if (profile.Kind == AgentKind.Http)
        {
            await foreach (var chunk in StreamHttpAgentAsync(req, profile, ct).ConfigureAwait(false))
                yield return chunk;
            yield break;
        }

        await foreach (var chunk in StreamCliAgentAsync(req, profile, ct).ConfigureAwait(false))
            yield return chunk;
    }

    private async IAsyncEnumerable<AiStreamChunk> StreamHttpAgentAsync(
        AiRequest req,
        AgentProfile agent,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(agent.Endpoint))
            throw new ArgumentException($"Agent「{agent.Name}」未配置接口地址。");
        var ep = PromptEngine.ValidateEndpoint(agent.Endpoint);
        if (string.IsNullOrWhiteSpace(agent.Model))
            throw new ArgumentException($"Agent「{agent.Name}」未配置模型名称。");

        string key = !string.IsNullOrWhiteSpace(agent.ApiKey)
            ? agent.ApiKey.Trim()
            : (ep.IsLoopback ? "local-agent" : throw new ArgumentException($"Agent「{agent.Name}」未填写 API Key。"));

        yield return new AiStreamChunk(StreamKind.Trace, "", null,
            new AgentTraceEvent("agent-http", "🤖", $"派发 HTTP Agent · {agent.Name}", agent.Model, "running"));

        var snap = req.Settings.Clone();
        snap.Service = "api";
        snap.BaseUrl = agent.Endpoint;
        snap.Model = agent.Model;
        snap.ApiKey = key;
        if (!string.IsNullOrWhiteSpace(agent.SystemPrompt))
            snap.ExplainPrompt = agent.SystemPrompt;

        var subReq = new AiRequest(snap, req.InputText, TranslateMode.Explain, req.History, req.TermReference);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(agent.TimeoutSeconds));

        var enumerator = _api.StreamAsync(subReq, timeout.Token).GetAsyncEnumerator(timeout.Token);
        try
        {
            while (true)
            {
                bool hasNext;
                try { hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new TimeoutException($"外部 HTTP Agent「{agent.Name}」响应超时（>{agent.TimeoutSeconds}s）。");
                }
                if (!hasNext) break;
                yield return enumerator.Current;
            }
        }
        finally { await enumerator.DisposeAsync().ConfigureAwait(false); }

        yield return new AiStreamChunk(StreamKind.Trace, "", null,
            new AgentTraceEvent("agent-http", "🤖", $"派发 HTTP Agent · {agent.Name}", $"{agent.Model} · 已完成", "done"));
    }

    private static bool IsBatchWrapper(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bat", StringComparison.OrdinalIgnoreCase);
    }

    private static async IAsyncEnumerable<AiStreamChunk> StreamCliAgentAsync(
        AiRequest req,
        AgentProfile agent,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(agent.Command))
            throw new ArgumentException($"本机 Agent「{agent.Name}」未配置可执行命令。");

        string resolvedFile = ResolveExecutable(agent.Command) ?? agent.Command.Trim();
        bool isBatch = IsBatchWrapper(resolvedFile);
        if (isBatch && !agent.UseStdin && (agent.Arguments.Contains("{{prompt}}", StringComparison.OrdinalIgnoreCase)
            || agent.Arguments.Contains("{{text}}", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException($"安全限制：批处理脚本（{Path.GetFileName(resolvedFile)}）禁止在命令行参数中直接拼接未转义文本。请在 Agent 配置中开启「通过 UTF-8 标准输入（stdin）投递内容」，或改指真实 .exe 程序。");
        }

        string targetLang = LanguageEngine.EffectiveTarget(req.Settings, req.InputText, TranslateMode.Explain);
        string fullPrompt = BuildCliPrompt(req, agent, targetLang);

        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["prompt"] = fullPrompt,
            ["text"] = req.InputText,
            ["lang"] = targetLang
        };
        var args = CommandLineTokenizer.Split(agent.Arguments, vars);
        if (isBatch && args.Any(a => a.IndexOfAny(['\r', '\n']) >= 0))
            throw new ArgumentException($"安全限制：批处理脚本（{Path.GetFileName(resolvedFile)}）参数不允许包含换行符。");

        yield return new AiStreamChunk(StreamKind.Trace, "", null,
            new AgentTraceEvent("agent-cli", "⚡", $"调度本机 Agent · {agent.Name}", Path.GetFileName(resolvedFile), "running"));

        var psi = new ProcessStartInfo
        {
            FileName = resolvedFile,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        if (!string.IsNullOrWhiteSpace(agent.WorkingDirectory) && Directory.Exists(agent.WorkingDirectory))
            psi.WorkingDirectory = agent.WorkingDirectory;

        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start())
                throw new InvalidOperationException($"无法启动本机 Agent「{agent.Name}」。");
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"启动「{agent.Name}」（{agent.Command}）失败：{ex.Message}", ex);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(agent.TimeoutSeconds));
        using var killReg = timeout.Token.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        });

        var channel = Channel.CreateUnbounded<string>();
        var stderrBuf = new StringBuilder();
        bool gotStdout = false;

        // Start stdout/stderr pumps BEFORE writing stdin to eliminate pipe deadlocks on large prompts
        var stdoutPump = Task.Run(async () =>
        {
            try
            {
                char[] buf = new char[512];
                while (true)
                {
                    int n = await proc.StandardOutput.ReadAsync(buf.AsMemory(), timeout.Token).ConfigureAwait(false);
                    if (n <= 0) break;
                    await channel.Writer.WriteAsync(new string(buf, 0, n), timeout.Token).ConfigureAwait(false);
                }
            }
            catch { }
            finally { channel.Writer.TryComplete(); }
        }, CancellationToken.None);

        var stderrPump = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    string? line = await proc.StandardError.ReadLineAsync(timeout.Token).ConfigureAwait(false);
                    if (line is null) break;
                    if (stderrBuf.Length < 1200) stderrBuf.AppendLine(line);
                }
            }
            catch { }
        }, CancellationToken.None);

        var stdinPump = Task.Run(async () =>
        {
            try
            {
                if (agent.UseStdin)
                {
                    await proc.StandardInput.WriteAsync(fullPrompt.AsMemory(), timeout.Token).ConfigureAwait(false);
                    await proc.StandardInput.FlushAsync(timeout.Token).ConfigureAwait(false);
                }
            }
            catch { }
            finally
            {
                try { proc.StandardInput.Close(); } catch { }
            }
        }, CancellationToken.None);

        bool completedNormally = false;
        try
        {
            var reader = channel.Reader;
            while (true)
            {
                bool canRead;
                try { canRead = await reader.WaitToReadAsync(timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new TimeoutException($"本机 Agent「{agent.Name}」执行超时（>{agent.TimeoutSeconds}s）。");
                }
                if (!canRead) break;
                while (reader.TryRead(out string? chunk))
                {
                    gotStdout = true;
                    yield return new AiStreamChunk(StreamKind.Content, chunk);
                }
            }

            await Task.WhenAll(stdinPump, stdoutPump, stderrPump).ConfigureAwait(false);
            try { await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"本机 Agent「{agent.Name}」执行超时（>{agent.TimeoutSeconds}s）。");
            }
            completedNormally = true;
        }
        finally
        {
            // Ensure early iterator break (e.g. TestAgentAsync) never orphans the child process tree
            if (!completedNormally)
            {
                try { timeout.Cancel(); } catch { }
                try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
            }
        }

        if (proc.ExitCode != 0)
        {
            string err = stderrBuf.ToString().Trim();
            if (err.Length > 260) err = err[..260] + "…";
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(err)
                    ? $"本机 Agent「{agent.Name}」退出异常（退出码 {proc.ExitCode}）。"
                    : $"本机 Agent「{agent.Name}」返回错误（退出码 {proc.ExitCode}）：{err}");
        }

        if (!gotStdout)
            throw new InvalidDataException($"本机 Agent「{agent.Name}」已运行结束，但未返回任何文本输出。");

        yield return new AiStreamChunk(StreamKind.Trace, "", null,
            new AgentTraceEvent("agent-cli", "⚡", $"调度本机 Agent · {agent.Name}", "执行完成", "done"));
    }

    private static string BuildCliPrompt(AiRequest req, AgentProfile agent, string targetLang)
    {
        if (string.IsNullOrWhiteSpace(agent.SystemPrompt)) return req.InputText;
        string langNote = targetLang switch
        {
            "en" => "请使用英文回答。",
            "ja" => "请使用日语回答。",
            _ => "请使用简体中文回答。"
        };
        return $"{agent.SystemPrompt}\n{langNote}\n\n待处理内容：\n{req.InputText}";
    }

    public static string? ResolveExecutable(string command, string? pathOverride = null)
    {
        string cmd = (command ?? "").Trim().Trim('"');
        if (cmd.Length == 0) return null;
        if (Path.IsPathRooted(cmd) && File.Exists(cmd)) return cmd;

        string pathEnv = pathOverride ?? Environment.GetEnvironmentVariable("PATH") ?? "";
        string[] exts = Path.HasExtension(cmd) ? [""] : [".exe", ".cmd", ".bat", ""];
        foreach (string rawDir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string dir = rawDir.Trim().Trim('"');
            if (dir.Length == 0 || !Directory.Exists(dir)) continue;
            foreach (string ext in exts)
            {
                string candidate = Path.Combine(dir, cmd + ext);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    public static IReadOnlyList<AgentProfile> DetectInstalledCliAgents(string? pathOverride = null)
    {
        var specs = new (string Id, string Name, string Cmd, string Args, bool Stdin, string Desc)[]
        {
            ("cli-codex", "Codex CLI", "codex", "exec -", true, "调用本机 OpenAI Codex CLI 进行深度分析与联网/代码排查"),
            ("cli-claude", "Claude Code", "claude", "-p --output-format text", true, "调用本机 Claude Code CLI 进行结构化分析与技术解释"),
            ("cli-gemini", "Gemini CLI", "gemini", "-p \"\"", true, "调用本机 Gemini CLI 辅助查证与双语解释"),
            ("cli-agy", "Antigravity CLI", "agy", "", true, "通过 UTF-8 标准输入安全调用本机 Antigravity CLI（可在编辑页按版本调整参数）")
        };

        var found = new List<AgentProfile>();
        foreach (var sp in specs)
        {
            if (ResolveExecutable(sp.Cmd, pathOverride) is null) continue;
            found.Add(new AgentProfile
            {
                Id = sp.Id,
                Name = sp.Name,
                Description = sp.Desc,
                Kind = AgentKind.Cli,
                Enabled = true,
                Command = sp.Cmd,
                Arguments = sp.Args,
                UseStdin = sp.Stdin,
                SystemPrompt = "请结合最新知识清晰解释以下内容，首段先用 `> **核心结论**：...` 总结，随后分点解析。",
                TimeoutSeconds = 120
            });
        }
        return found;
    }
}
