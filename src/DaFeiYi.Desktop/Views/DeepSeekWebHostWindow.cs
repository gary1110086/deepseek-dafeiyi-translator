using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DaFeiYi.Core;
using DaFeiYi.Desktop.Themes;
using DaFeiYi.Providers;
using DaFeiYi.Storage;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using WpfButton = System.Windows.Controls.Button;

namespace DaFeiYi.Desktop.Views;

public sealed class DeepSeekWebHostWindow : Window
{
    private readonly WebView2 _browser = new();
    private readonly TextBlock _status;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly DispatcherTimer _sessionTimer = new();
    private readonly string _profilePath, _sessionFile;

    private Task? _initTask;
    private Task _pendingCleanup = Task.CompletedTask;
    private Task? _sessionCapture;
    private WebSessionVault? _vault;
    private WebSessionDiagnostics? _diagnostics;
    private ReadingImageBatch? _pendingReadingCleanup;
    private bool _closed, _shutdown, _polling, _sessionSaved, _hasSavedSession;
    private string _draft = "", _initError = "", _lastToken = "", _lastStamp = "", _restoreScriptId = "";
    private int _loginObs;

    public WebsiteState Connection { get; private set; } = new("unknown", "尚未检查官网登录状态。");
    public event Action<WebsiteState>? ConnectionChanged;
    public bool Ready => _browser.CoreWebView2 is not null;
    private bool IsChatPage => _browser.Source is not null && PromptEngine.IsOfficialChatUrl(_browser.Source.AbsoluteUri);

    public DeepSeekWebHostWindow() : this(LocalVault.WebProfilePath, LocalVault.WebSessionPath) { }

    public DeepSeekWebHostWindow(string profilePath, string sessionFile)
    {
        _profilePath = Path.GetFullPath(profilePath);
        _sessionFile = Path.GetFullPath(sessionFile);
        Title = "大肥译 · DeepSeek 官网账号";
        Width = 900; Height = 700; MinWidth = 640; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var btnClose = new WpfButton { Content = "×", Style = (Style)System.Windows.Application.Current.FindResource("IconButton"), FontSize = 16 };
        btnClose.Click += (_, _) => Hide();
        var btnBack = new WpfButton { Content = "完成登录 · 返回浮窗", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0, 0, 6, 0) };
        btnBack.Click += async (_, _) => { if ((await CheckConnectionAsync()).Ready) Hide(); };
        DockPanel.SetDock(btnClose, Dock.Right);
        DockPanel.SetDock(btnBack, Dock.Right);
        var titleText = new TextBlock { Text = "DeepSeek 官网账号（登录后回答自动回显在浮窗）", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        titleText.SetResourceReference(TextBlock.ForegroundProperty, "Text.Primary");
        head.Children.Add(btnClose); head.Children.Add(btnBack); head.Children.Add(titleText);
        Grid.SetRow(head, 0); root.Children.Add(head);

        Grid.SetRow(_browser, 1); root.Children.Add(_browser);

        var foot = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        _status = new TextBlock { Text = "在此登录官网，登录凭证由 Windows 本机加密保存。", FontSize = 11, Margin = new Thickness(0, 0, 0, 8) };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "Text.Secondary");
        var acts = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        var btnCheck = new WpfButton { Content = "检查连接", Style = (Style)System.Windows.Application.Current.FindResource("PrimaryButton"), Margin = new Thickness(0, 0, 8, 0) };
        btnCheck.Click += async (_, _) => await CheckConnectionAsync();
        var btnRef = new WpfButton { Content = "刷新官网", Margin = new Thickness(0, 0, 8, 0) };
        btnRef.Click += async (_, _) => await RefreshAsync();
        var btnDiag = new WpfButton { Content = "导出诊断" };
        btnDiag.Click += (_, _) => ExportDiagnostics();
        acts.Children.Add(btnCheck); acts.Children.Add(btnRef); acts.Children.Add(btnDiag);
        foot.Children.Add(_status); foot.Children.Add(acts);
        Grid.SetRow(foot, 2); root.Children.Add(foot);

        DialogChrome.Wrap(this, root, 14);
        Loaded += async (_, _) => await EnsureInitializedAsync();
        Closing += (_, e) => { if (!_shutdown) { e.Cancel = true; Hide(); } };
        _sessionTimer.Interval = TimeSpan.FromSeconds(1);
        _sessionTimer.Tick += async (_, _) => await CaptureAuthSessionAsync();
        Closed += (_, _) => { _closed = true; _sessionTimer.Stop(); _lastToken = ""; _diagnostics?.Record("browser-closed"); _browser.Dispose(); };
    }

    public void Shutdown() { _shutdown = true; Close(); }

    private void SetConnection(WebsiteState state)
    {
        if (state.Ready && _sessionSaved) state = new WebsiteState(state.Code, "官网已连接 · 登录已在本机加密保存。");
        if (_diagnostics is not null && Connection.Code != state.Code) _diagnostics.Record("connection-" + state.Code);
        Connection = state;
        if (!_closed) { _status.Text = state.Message; _status.Foreground = ThemeManager.Brush(state.Ready ? "Accent.Primary" : "Text.Secondary"); }
        ConnectionChanged?.Invoke(state);
    }

    private async Task<JsonElement?> EvalJsonAsync(string script)
    {
        string raw = await _browser.ExecuteScriptAsync(script);
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
    }

    private Task EnsureInitializedAsync() => _initTask ??= InitializeCoreAsync();

    private async Task InitializeCoreAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, _profilePath);
            if (_closed) return;
            await _browser.EnsureCoreWebView2Async(env);
            if (_closed) return;

            _diagnostics = new WebSessionDiagnostics(env.UserDataFolder);
            string rt = env.BrowserVersionString;
            _diagnostics.Record("browser-ready", runtime: rt);
            env.BrowserProcessExited += (_, e) => _diagnostics.Record(e.BrowserProcessExitKind == CoreWebView2BrowserProcessExitKind.Normal ? "browser-exit-normal" : "browser-exit-failed", runtime: rt);
            _browser.CoreWebView2.ProcessFailed += (_, _) => _diagnostics.Record("browser-failed", runtime: rt);
            _browser.CoreWebView2.Settings.IsWebMessageEnabled = false;
            _browser.CoreWebView2.Settings.AreHostObjectsAllowed = false;

            await _browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebBridgeScripts.InitialProbe);
            _vault = new WebSessionVault(env.UserDataFolder, _sessionFile);
            _hasSavedSession = _vault.TryLoad(out var saved);
            var rec = new WebSessionDiagnostics.Entry();
            WebSessionDiagnostics.ReadRecovery(Path.Combine(env.UserDataFolder, "EBWebView", "Default", "Local Storage", "leveldb"), rec);
            bool restore = WebBridgeScripts.NeedsRecovery(saved, WebSessionVault.DatabaseStamp(env.UserDataFolder), rec.RecoveryCorruptionReported);
            _restoreScriptId = await _browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebBridgeScripts.RestoreSessionScript(saved, restore));
            await _browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebBridgeScripts.Capture);
            await _browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(WebBridgeScripts.ReadingUploads);

            _browser.CoreWebView2.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            _browser.CoreWebView2.NewWindowRequested += (_, e) => { e.Handled = true; if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == "https") Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true }); };
            _browser.CoreWebView2.NavigationStarting += (_, e) => { if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme != "https") e.Cancel = true; };
            _browser.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                if (!_closed) SetConnection(new WebsiteState(e.IsSuccess ? "loading" : "network", e.IsSuccess ? "页面已加载，登录完成后点击「检查连接」。" : $"官网加载失败（{e.WebErrorStatus}）"));
                if (!_closed && e.IsSuccess && IsChatPage && _restoreScriptId.Length > 0)
                {
                    _browser.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(_restoreScriptId);
                    _restoreScriptId = "";
                }
            };
            _browser.Source = new Uri("https://chat.deepseek.com/");
            _sessionTimer.Start();
        }
        catch { _initError = "官网连接未能启动，请检查 Edge WebView2 Runtime。"; if (!_closed) _status.Text = _initError; }
    }

    public Task CaptureAuthSessionAsync(bool shuttingDown = false) =>
        _sessionCapture is { IsCompleted: false } ? _sessionCapture : (_sessionCapture = CaptureAuthCoreAsync(shuttingDown));

    private async Task CaptureAuthCoreAsync(bool shuttingDown)
    {
        if (_closed || _polling || !Ready || _vault is null || !IsChatPage) return;
        _polling = true;
        try
        {
            var st = await EvalJsonAsync(WebBridgeScripts.SessionProbe);
            if (st is null || _closed) return;
            var obj = st.Value;
            bool ready = obj.TryGetProperty("ready", out var r) && r.ValueKind == JsonValueKind.True;
            string? token = obj.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (ready && WebSessionVault.ValidToken(token))
            {
                _loginObs = 0;
                string stamp = WebSessionVault.DatabaseStamp(_browser.CoreWebView2.Environment.UserDataFolder);
                if (_lastToken != token || _lastStamp != stamp || !_sessionSaved)
                {
                    if (!_vault.Save(token!, stamp)) { _sessionSaved = false; return; }
                    _lastToken = token!; _lastStamp = stamp; _sessionSaved = _hasSavedSession = true;
                    _diagnostics?.Record(obj.TryGetProperty("restored", out var rs) && rs.ValueKind == JsonValueKind.True ? "session-restored" : "session-saved", null, true);
                }
                await _browser.ExecuteScriptAsync(WebBridgeScripts.MarkSaved);
            }
            else if (_hasSavedSession && obj.TryGetProperty("login", out var l) && l.ValueKind == JsonValueKind.True
                     && obj.TryGetProperty("complete", out var c) && c.ValueKind == JsonValueKind.True)
            {
                if ((++_loginObs >= 3 || shuttingDown) && _vault.Forget())
                {
                    _lastToken = _lastStamp = ""; _hasSavedSession = _sessionSaved = false;
                    await _browser.ExecuteScriptAsync(WebBridgeScripts.MarkSignedOut);
                    _diagnostics?.Record("session-forgotten", null, false);
                }
            }
            else _loginObs = 0;
        }
        catch { }
        finally { _polling = false; }
    }

    private async Task EnsureHostAsync()
    {
        if (!Ready && !IsVisible) { ShowActivated = false; ShowInTaskbar = false; Opacity = 0; Show(); Hide(); Opacity = 1; ShowActivated = true; ShowInTaskbar = true; }
        await EnsureInitializedAsync();
    }

    public async Task<WebsiteState> CheckConnectionAsync()
    {
        try
        {
            await _pendingCleanup;
            SetConnection(new WebsiteState("loading", "正在检查官网连接…"));
            await EnsureHostAsync();
            if (_initError.Length > 0) { SetConnection(new WebsiteState("runtime", _initError)); return Connection; }
            for (int i = 0; i < 65 && !_closed; i++)
            {
                if (IsChatPage)
                {
                    var found = WebsiteState.FromProbe(await EvalJsonAsync(WebBridgeScripts.Probe));
                    if (found.Code != "loading") { await CaptureAuthSessionAsync(); SetConnection(found); return Connection; }
                }
                await Task.Delay(150);
            }
            SetConnection(new WebsiteState("loading", "官网尚未就绪，请先完成登录或验证。"));
        }
        catch { SetConnection(new WebsiteState("network", "连接检查未完成，请刷新重试。")); }
        return Connection;
    }

    private async Task RefreshAsync()
    {
        if (_closed) return;
        try
        {
            await _pendingCleanup;
            if (!Ready) { _initTask = null; _initError = ""; await EnsureHostAsync(); }
            else _browser.CoreWebView2.Navigate("https://chat.deepseek.com/");
            await CheckConnectionAsync();
        }
        catch { SetConnection(new WebsiteState("network", "刷新未完成，请检查网络。")); }
    }

    private void ExportDiagnostics()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "DaFeiYi-connection.txt", Filter = "Text|*.txt" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, $"DaFeiYi {AppMeta.Version}\nConnection: {Connection.Code}\nWebView2: {(Ready ? _browser.CoreWebView2.Environment.BrowserVersionString : "unavailable")}\n\n{(_diagnostics ?? new WebSessionDiagnostics(_profilePath)).Export()}");
            _status.Text = "已导出无敏感信息的连接诊断。";
        }
        catch { _status.Text = "导出失败，请选择可写目录。"; }
    }

    public async IAsyncEnumerable<AiStreamChunk> StreamAsync(AiRequest req, [EnumeratorCancellation] CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        bool owns = false, filled = false, attached = false;
        string id = "", prompt = "", imageName = req.Settings.TransientImage is null ? "" : $"dafeiyi-{req.Settings.TransientImage.Hash[..12]}.png";
        ReadingImageBatch? batch = null;
        try
        {
            await _pendingCleanup; ct.ThrowIfCancellationRequested();
            if (_pendingReadingCleanup is not null) { await CleanupReadingAsync(_pendingReadingCleanup); if (_pendingReadingCleanup is not null) throw new InvalidOperationException("上次附件未清理，请检查官网窗口。"); }
            if (req.Settings.TransientReading is not null)
            {
                id = Guid.NewGuid().ToString("N");
                batch = new ReadingImageBatch(req.Settings.TransientReading, id);
                prompt = PromptEngine.BuildWebPrompt(req.Settings, req.InputText, req.Mode, req.History, batch.FileName, req.TermReference);
                imageName = "";
            }
            if (_closed) throw new InvalidOperationException("官网连接已关闭。");
            await EnsureHostAsync(); ct.ThrowIfCancellationRequested();
            if (_initError.Length > 0) throw new InvalidOperationException(_initError);
            if (IsVisible) throw new InvalidOperationException("请先完成官网登录并点击「返回浮窗」。");
            if (IsChatPage && WebsiteState.FromProbe(await EvalJsonAsync(WebBridgeScripts.Probe)).Code == "draft")
            { ShowAccount(); throw new InvalidOperationException("官网输入框有未发送文字，已为你保留。"); }

            bool nav = false;
            void OnNav(object? s, CoreWebView2NavigationCompletedEventArgs e) { if (e.IsSuccess) nav = true; }
            _browser.CoreWebView2.NavigationCompleted += OnNav;
            try { _browser.CoreWebView2.Navigate("https://chat.deepseek.com/"); for (int i = 0; i < 160 && !nav; i++) await Task.Delay(125, ct); }
            finally { _browser.CoreWebView2.NavigationCompleted -= OnNav; }
            if (!nav) throw new InvalidOperationException("官网加载超时，请检查网络。");

            bool editor = false;
            for (int i = 0; i < 160; i++)
            {
                ct.ThrowIfCancellationRequested(); if (_closed) throw new OperationCanceledException();
                await Task.Delay(125, ct);
                if (IsChatPage)
                {
                    if (_browser.Source.AbsolutePath.Contains("sign_in")) { ShowAccount(); throw new InvalidOperationException("需要登录 DeepSeek 官网。"); }
                    if (await _browser.ExecuteScriptAsync(WebBridgeScripts.Editor) == "true" && await _browser.ExecuteScriptAsync("!!window.__dafeiyiCapture") == "true") { editor = true; break; }
                }
            }
            if (!editor) { ShowAccount(); throw new InvalidOperationException("官网未就绪，请先完成验证。"); }
            await CaptureAuthSessionAsync();
            bool wantWebSearch = req.Mode == TranslateMode.Explain && ExplainStrategy.Normalize(req.Settings.ExplainStrategy) == ExplainStrategy.Search;
            string cfgResult = await _browser.ExecuteScriptAsync(WebBridgeScripts.Configure(req.Settings.Thinking, wantWebSearch));
            if (cfgResult == "\"search-missing\"")
            {
                wantWebSearch = false;
                yield return new AiStreamChunk(StreamKind.Trace, "", null, new AgentTraceEvent("web-native", "🌐", "DeepSeek 官网联网搜索", "当前页面未提供联网按钮，已自动以普通解释继续", "warn"));
            }
            else if (cfgResult != "\"ok\"")
            {
                throw new InvalidOperationException("当前页面无法切换思考或联网模式，可关闭后重试。");
            }
            else if (wantWebSearch)
            {
                yield return new AiStreamChunk(StreamKind.Trace, "", null, new AgentTraceEvent("web-native", "🌐", "DeepSeek 官网联网搜索", "实时检索中…", "running"));
            }

            if (batch is { Files.Count: > 0 })
            {
                attached = true;
                if (await _browser.ExecuteScriptAsync(WebBridgeScripts.AttachReadingImages(batch)) != "\"attached\"")
                    throw new InvalidOperationException("官网无法附加阅读图片，材料已保留。");
                bool uploaded = false;
                for (int a = 0; a < 160; a++)
                {
                    ct.ThrowIfCancellationRequested();
                    string st = await _browser.ExecuteScriptAsync(WebBridgeScripts.ReadingUploadState(batch));
                    if (st == "\"ready\"") { uploaded = true; break; }
                    if (st is "\"rejected\"" or "\"occupied\"") throw new InvalidOperationException("图片上传未通过或页面被占用，材料已保留。");
                    await Task.Delay(150, ct);
                }
                if (!uploaded) throw new InvalidOperationException("图片上传确认超时，材料已保留。");
            }
            else if (batch is null && req.Settings.TransientImage is not null)
            {
                if (await _browser.ExecuteScriptAsync(WebBridgeScripts.AttachImage(req.Settings.TransientImage)) != "\"attached\"")
                    throw new InvalidOperationException("官网图片入口不可用，框选图片已保留。");
                attached = true; await Task.Delay(650, ct);
                for (int a = 0; a < 100 && await _browser.ExecuteScriptAsync(WebBridgeScripts.UploadPending) == "true"; a++) await Task.Delay(150, ct);
            }

            if (batch is null) prompt = PromptEngine.BuildWebPrompt(req.Settings, req.InputText, req.Mode, req.History, null, req.TermReference);
            _draft = prompt;
            if (await _browser.ExecuteScriptAsync(WebBridgeScripts.FillDraft(_draft)) != "\"filled\"")
                throw new InvalidOperationException("官网输入框暂不可用，请重试。");
            filled = true; await Task.Delay(150, ct);

            if (id.Length == 0) id = Guid.NewGuid().ToString("N");
            await _browser.ExecuteScriptAsync($"window.__dafeiyiCapture={{id:'{id}',armed:true,started:false,body:'',done:false,status:0}};");
            owns = true;

            bool sent = false;
            for (int a = 0; a < 30; a++)
            {
                ct.ThrowIfCancellationRequested();
                if (await _browser.ExecuteScriptAsync(WebBridgeScripts.Send) == "true") { sent = true; break; }
                await Task.Delay(100, ct);
            }
            if (!sent) throw new InvalidOperationException("官网发送按钮不可用，请检查页面状态。");

            var decoder = new WebAnswerStream();
            int read = 0, emittedSources = 0;
            bool webSearchMarkedDone = false;
            string emitted = "", emittedThink = "";
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < (req.Settings.Thinking ? 180 : 90))
            {
                await Task.Delay(120, ct); if (_closed) throw new OperationCanceledException();
                if (!IsChatPage) throw new InvalidOperationException("官网页面已跳转，请重试。");
                var st = await EvalJsonAsync(WebBridgeScripts.State);
                if (st is null || st.Value.GetProperty("id").GetString() != id) throw new InvalidOperationException("官网会话已切换，请重试。");
                string body = st.Value.GetProperty("body").GetString() ?? "";
                if (body.Length > read) { decoder.Feed(body[read..]); read = body.Length; }
                var liveSources = decoder.Sources;
                while (emittedSources < liveSources.Count)
                    yield return new AiStreamChunk(StreamKind.Source, "", liveSources[emittedSources++], null);
                string thinking = decoder.Thinking;
                if (thinking.Length > emittedThink.Length) { yield return new AiStreamChunk(StreamKind.Reasoning, thinking[emittedThink.Length..]); emittedThink = thinking; }
                string answer = decoder.Answer;
                if (answer.Length > emitted.Length)
                {
                    if (wantWebSearch && !webSearchMarkedDone)
                    {
                        webSearchMarkedDone = true;
                        yield return new AiStreamChunk(StreamKind.Trace, "", null,
                            new AgentTraceEvent("web-native", "🌐", "DeepSeek 官网联网搜索", emittedSources > 0 ? $"已引用 {emittedSources} 条来源" : "已完成检索", "done"));
                    }
                    yield return new AiStreamChunk(StreamKind.Content, answer[emitted.Length..]);
                    emitted = answer;
                }
                if (decoder.Error.Length > 0) throw new InvalidOperationException(decoder.Error);
                if (st.Value.GetProperty("done").GetBoolean())
                {
                    int code = st.Value.GetProperty("status").GetInt32();
                    string err = st.Value.GetProperty("error").GetString() ?? "";
                    if (err.Length > 0 || code != 200) { ShowAccount(); throw new InvalidOperationException("官网请求失败，请在账号窗口检查状态。"); }
                    if (!decoder.Finished || string.IsNullOrWhiteSpace(emitted)) throw new InvalidOperationException("官网未返回完整回答，请重试。");
                    owns = false; SetConnection(new WebsiteState("ready", "官网连接正常")); yield break;
                }
                if (!st.Value.GetProperty("started").GetBoolean() && sw.Elapsed.TotalSeconds > 12)
                { ShowAccount(); throw new InvalidOperationException("官网未响应，请在账号窗口完成验证。"); }
            }
            throw new TimeoutException("官网回答超时，请缩短内容或关闭深度思考。");
        }
        finally
        {
            if (owns || filled || attached) _pendingCleanup = CleanupAsync(id, prompt, owns, imageName, batch is not null && attached ? batch : null);
            _gate.Release();
        }
    }

    private async Task CleanupReadingAsync(ReadingImageBatch batch)
    {
        _pendingReadingCleanup = batch;
        if (_closed || !Ready || !IsChatPage) return;
        try { for (int i = 0; i < 8; i++) { if (await _browser.ExecuteScriptAsync(WebBridgeScripts.CleanupReadingImages(batch)) == "\"clean\"") { _pendingReadingCleanup = null; return; } await Task.Delay(100); } } catch { }
    }

    private async Task CleanupAsync(string id, string prompt, bool stop, string imageName, ReadingImageBatch? batch)
    {
        if (!_closed && Ready && IsChatPage)
        {
            try
            {
                if (imageName.Length > 0) await _browser.ExecuteScriptAsync($"(()=>{{const n={JsonSerializer.Serialize(imageName)};for(const i of document.querySelectorAll('input[type=file]'))if(i.files.length===1&&i.files[0].name===n)i.value='';}})()");
                if (stop && id.Length > 0) await _browser.ExecuteScriptAsync($"if(window.__dafeiyiCapture?.id==='{id}'){{{WebBridgeScripts.Stop}}}");
                await _browser.ExecuteScriptAsync(WebBridgeScripts.Composer + $"const e=editor();if(e&&(e.value||e.innerText)==={JsonSerializer.Serialize(prompt)}){{if(e.tagName==='TEXTAREA')Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(e,'');else e.textContent='';e.dispatchEvent(new Event('input',{{bubbles:true}}));}}return true;}})()");
            }
            catch { }
        }
        if (batch is not null) await CleanupReadingAsync(batch);
    }

    private void ShowAccount() { if (!IsVisible) Show(); WindowState = WindowState.Normal; Activate(); }
}
