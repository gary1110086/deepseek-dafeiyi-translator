namespace DaFeiYi.Core;

public sealed record AiRequest(
    AppSettings Settings,
    string InputText,
    string Mode,
    IReadOnlyList<Dictionary<string, string>>? History = null,
    string TermReference = "",
    Func<string, string>? TermLookup = null);

public enum StreamKind { Content, Reasoning, Trace, Source }

public sealed record AiStreamChunk(
    StreamKind Kind,
    string Delta,
    SearchSource? Source = null,
    AgentTraceEvent? Trace = null);

public interface IAiProvider
{
    IAsyncEnumerable<AiStreamChunk> StreamAsync(AiRequest request, CancellationToken ct);
}

public sealed record SpeechVoiceInfo(string Name, string Language);

public interface ISpeechEngine : IDisposable
{
    IReadOnlyList<SpeechVoiceInfo> Voices { get; }
    event Action<long, string>? Completed;
    void Speak(long id, string text, string voice, int rate);
    void Stop();
}

public sealed class SpeechReader : IDisposable
{
    private readonly Func<ISpeechEngine> _factory;
    private readonly Action<Action> _dispatch;
    private ISpeechEngine? _engine;
    private long _gen;
    private bool _disposed;

    public event Action? Changed;
    public bool IsSpeaking { get; private set; }
    public string ErrorCode { get; private set; } = "";

    public SpeechReader(Func<ISpeechEngine> factory, Action<Action> dispatch)
    {
        _factory = factory;
        _dispatch = dispatch;
    }

    private void Notify() => Changed?.Invoke();

    private bool EnsureEngine()
    {
        if (_disposed) return false;
        if (_engine is not null) return true;
        try { _engine = _factory(); _engine.Completed += OnCompleted; return true; }
        catch { _engine = null; ErrorCode = "failed"; return false; }
    }

    public IReadOnlyList<SpeechVoiceInfo> Voices
    {
        get
        {
            try { if (EnsureEngine()) return _engine!.Voices.ToList(); }
            catch { ErrorCode = "failed"; }
            if (!_disposed) Notify();
            return [];
        }
    }

    public bool Read(string? text, bool markdown, string? voice, int rate)
    {
        if (_disposed) return false;
        long id = ++_gen;
        IsSpeaking = false;
        ErrorCode = "";
        if (_engine is not null)
        {
            try { _engine.Stop(); }
            catch { ErrorCode = "failed"; Notify(); return false; }
        }
        string prepared = SpeechText.Prepare(text, markdown);
        if (!SpeechText.HasLetters(prepared)) { ErrorCode = "empty-text"; Notify(); return false; }
        if (!EnsureEngine()) { Notify(); return false; }

        try
        {
            var voices = _engine!.Voices;
            SpeechVoiceInfo? selected = null;
            if (!string.IsNullOrEmpty(voice))
            {
                selected = voices.FirstOrDefault(v => v.Name == voice);
                if (selected is null) ErrorCode = "missing-voice";
            }
            else
            {
                bool zh = SpeechText.HasChinese(prepared);
                string lang = zh ? "zh" : "en";
                selected = voices.FirstOrDefault(v =>
                    v.Language.Equals(lang, StringComparison.OrdinalIgnoreCase)
                    || v.Language.StartsWith(lang + "-", StringComparison.OrdinalIgnoreCase));
                if (selected is null) ErrorCode = zh ? "missing-chinese-voice" : "missing-english-voice";
            }
            if (selected is null) { Notify(); return false; }
            IsSpeaking = true;
            _engine.Speak(id, prepared, selected.Name, Math.Clamp(rate, -5, 5));
            Notify();
            return true;
        }
        catch
        {
            ++_gen; IsSpeaking = false; ErrorCode = "failed";
            try { _engine?.Stop(); } catch { }
            Notify();
            return false;
        }
    }

    private void OnCompleted(long id, string error) => _dispatch(() =>
    {
        if (_disposed || id != _gen) return;
        IsSpeaking = false;
        ErrorCode = string.IsNullOrEmpty(error) ? "" : "failed";
        Notify();
    });

    public void Stop()
    {
        if (_disposed) return;
        ++_gen; IsSpeaking = false; ErrorCode = "";
        if (_engine is not null) try { _engine.Stop(); } catch { ErrorCode = "failed"; }
        Notify();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; ++_gen; IsSpeaking = false;
        if (_engine is not null)
        {
            _engine.Completed -= OnCompleted;
            try { _engine.Stop(); } catch { }
            try { _engine.Dispose(); } catch { }
            _engine = null;
        }
    }
}

public sealed record HotkeyPlan(
    int SelectionId,
    bool Ready,
    string Notice,
    IReadOnlyList<int> RegisteredIds,
    string SelectionLabel,
    string ClipboardLabel,
    string OcrLabel);

public static class HotkeyPlanner
{
    private static uint KeyCode(string? letter, uint fallback)
    {
        string v = (letter ?? "").Trim().ToUpperInvariant();
        return v.Length == 1 && v[0] >= 'A' && v[0] <= 'Z' ? v[0] : fallback;
    }

    private static string Label(uint code) => "Ctrl+Alt+" + (char)code;

    public static HotkeyPlan Register(Func<int, uint, bool> claim, string? selKey = "D", string? clipKey = "V", string? ocrKey = "S")
    {
        var ids = new List<int>();
        var msgs = new List<string>();
        uint prefSel = KeyCode(selKey, 0x44), clip = KeyCode(clipKey, 0x56), ocr = KeyCode(ocrKey, 0x53);
        uint[] fallbacks = prefSel == 0x44 ? [0x44, 0x54, 0x51, 0x45] : [prefSel, 0x54, 0x51, 0x44, 0x45];
        int[] slotIds = [1, 4, 5, 6, 7];

        int selectionId = 0;
        uint activeSel = prefSel;
        var missed = new List<string>();
        for (int i = 0; i < fallbacks.Length; i++)
        {
            if (i > 0 && Array.IndexOf(fallbacks, fallbacks[i], 0, i) >= 0) continue;
            if (fallbacks[i] == clip || fallbacks[i] == ocr) continue;
            if (claim(slotIds[i], fallbacks[i]))
            {
                selectionId = slotIds[i]; activeSel = fallbacks[i]; ids.Add(slotIds[i]);
                if (missed.Count > 0)
                    msgs.Add(string.Join("、", missed) + " 已被占用，取词快捷键已自动顺延为 " + Label(activeSel));
                break;
            }
            missed.Add(Label(fallbacks[i]));
        }
        if (selectionId == 0 && missed.Count > 0)
            msgs.Add(string.Join("、", missed) + " 均被其他程序占用");

        bool v = claim(2, clip); if (v) ids.Add(2); else msgs.Add(Label(clip) + " 被占用");
        bool s = claim(3, ocr); if (s) ids.Add(3); else msgs.Add(Label(ocr) + " 被占用");

        bool ready = selectionId != 0 && v && s;
        string notice = msgs.Count == 0 ? "" : string.Join("；", msgs) + "。";
        if (!ready) notice += "也可从托盘或浮窗直接使用。";
        return new HotkeyPlan(selectionId, ready, notice, ids.AsReadOnly(), Label(activeSel), Label(clip), Label(ocr));
    }
}
