using System.IO;
using System.Speech.Synthesis;
using DaFeiYi.Core;

namespace DaFeiYi.Platform;

public sealed class WindowsSpeechEngine : ISpeechEngine
{
    private readonly SpeechSynthesizer _synth;
    private readonly List<SpeechVoiceInfo> _voices = [];
    private readonly Dictionary<Prompt, long> _prompts = [];
    private readonly object _gate = new();
    private bool _disposed;

    public IReadOnlyList<SpeechVoiceInfo> Voices => _voices.AsReadOnly();
    public event Action<long, string>? Completed;

    public WindowsSpeechEngine(Stream? output = null)
    {
        _synth = new SpeechSynthesizer();
        try
        {
            foreach (var v in _synth.GetInstalledVoices())
                if (v.Enabled) _voices.Add(new SpeechVoiceInfo(v.VoiceInfo.Name, v.VoiceInfo.Culture.Name));
            if (output is null) _synth.SetOutputToDefaultAudioDevice();
            else _synth.SetOutputToWaveStream(output);
            _synth.SpeakCompleted += OnCompleted;
        }
        catch { _synth.Dispose(); throw; }
    }

    public void Speak(long id, string text, string voice, int rate)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _synth.SelectVoice(voice);
        _synth.Rate = Math.Clamp(rate, -5, 5);
        var prompt = new Prompt(text, SynthesisTextFormat.Text);
        lock (_gate) _prompts[prompt] = id;
        try { _synth.SpeakAsync(prompt); }
        catch { lock (_gate) _prompts.Remove(prompt); throw; }
    }

    private void OnCompleted(object? sender, SpeakCompletedEventArgs args)
    {
        long id;
        lock (_gate)
        {
            if (_disposed || !_prompts.TryGetValue(args.Prompt, out id)) return;
            _prompts.Remove(args.Prompt);
        }
        Completed?.Invoke(id, args.Error is null ? "" : "failed");
    }

    public void Stop() { if (!_disposed) _synth.SpeakAsyncCancelAll(); }

    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; _prompts.Clear(); }
        _synth.SpeakCompleted -= OnCompleted;
        try { _synth.SpeakAsyncCancelAll(); } finally { _synth.Dispose(); }
    }
}
