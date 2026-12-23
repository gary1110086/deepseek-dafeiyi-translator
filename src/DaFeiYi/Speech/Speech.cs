using System;
using System.Collections.Generic;
using System.IO;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace LightTranslate {
    internal sealed class SpeechVoice {
        public string Name, Language;
        public SpeechVoice(string name, string language) { Name = name; Language = language; }
    }
    internal interface ISpeechEngine : IDisposable {
        IList<SpeechVoice> Voices { get; }
        event Action<long, string> Completed;
        void Speak(long id, string text, string voice, int rate);
        void Stop();
    }

    internal sealed class SpeechReader : IDisposable {
        readonly Func<ISpeechEngine> factory; readonly Action<Action> dispatch;
        ISpeechEngine engine; long generation; bool disposed;
        public SpeechReader(Func<ISpeechEngine> factory, Action<Action> dispatch) { this.factory = factory; this.dispatch = dispatch; }
        public event Action Changed;
        public bool IsSpeaking { get; private set; }
        public string ErrorCode { get; private set; }
        void Notify() { var h = Changed; if (h != null) h(); }
        bool EnsureEngine() {
            if (disposed) return false; if (engine != null) return true;
            try { engine = factory(); if (engine == null) throw new InvalidOperationException(); engine.Completed += OnCompleted; return true; }
            catch (Exception) { engine = null; ErrorCode = "failed"; return false; }
        }
        public IList<SpeechVoice> Voices {
            get {
                try { if (EnsureEngine()) return new List<SpeechVoice>(engine.Voices); } catch (Exception) { ErrorCode = "failed"; }
                if (!disposed) Notify(); return new List<SpeechVoice>();
            }
        }
        public bool Read(string text, bool markdown, string voice, int rate) {
            if (disposed) return false;
            long id = ++generation; IsSpeaking = false; ErrorCode = "";
            if (engine != null) try { engine.Stop(); } catch (Exception) { ErrorCode = "failed"; Notify(); return false; }
            string prepared = SpeechText.Prepare(text, markdown);
            if (!SpeechText.HasLetters(prepared)) { ErrorCode = "empty-text"; Notify(); return false; }
            if (!EnsureEngine()) { Notify(); return false; }
            try {
                var voices = engine.Voices; SpeechVoice selected = null;
                if (!string.IsNullOrEmpty(voice)) {
                    foreach (var item in voices) if (item.Name == voice) { selected = item; break; }
                    if (selected == null) ErrorCode = "missing-voice";
                } else {
                    bool zh = SpeechText.HasChinese(prepared); string lang = zh ? "zh" : "en";
                    foreach (var item in voices) if (item.Language != null && (item.Language.Equals(lang, StringComparison.OrdinalIgnoreCase) || item.Language.StartsWith(lang + "-", StringComparison.OrdinalIgnoreCase))) { selected = item; break; }
                    if (selected == null) ErrorCode = zh ? "missing-chinese-voice" : "missing-english-voice";
                }
                if (selected == null) { Notify(); return false; }
                IsSpeaking = true; engine.Speak(id, prepared, selected.Name, LocalStore.Clamp(rate, -5, 5)); Notify(); return true;
            } catch (Exception) {
                ++generation; IsSpeaking = false; ErrorCode = "failed"; try { engine.Stop(); } catch { } Notify(); return false;
            }
        }
        void OnCompleted(long id, string error) {
            dispatch(delegate { if (disposed || id != generation) return; IsSpeaking = false; ErrorCode = string.IsNullOrEmpty(error) ? "" : "failed"; Notify(); });
        }
        public void Stop() {
            if (disposed) return; ++generation; IsSpeaking = false; ErrorCode = "";
            if (engine != null) try { engine.Stop(); } catch (Exception) { ErrorCode = "failed"; }
            Notify();
        }
        public void Dispose() {
            if (disposed) return; disposed = true; ++generation; IsSpeaking = false;
            if (engine != null) { engine.Completed -= OnCompleted; try { engine.Stop(); } catch { } try { engine.Dispose(); } catch { } engine = null; }
        }
    }

    internal static class SpeechText {
        public static bool HasLetters(string text) { if (text == null) return false; foreach (char c in text) if (char.IsLetter(c)) return true; return false; }
        public static bool HasChinese(string text) { foreach (char c in text) if ((c >= '\u3400' && c <= '\u9fff') || (c >= '\uf900' && c <= '\ufaff')) return true; return false; }
        public static string Prepare(string text, bool markdown) {
            if (!markdown || string.IsNullOrEmpty(text)) return text ?? "";
            text = Regex.Replace(text, @"\$\$[\s\S]*?\$\$|\\\[[\s\S]*?\\\]|\\\([\s\S]*?\\\)|(?<!\\)\$[^\$\r\n]+\$", " ");
            text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]*\)|!\[[^\]]*\]\[[^\]]*\]", " ");
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)|\[([^\]]+)\]\[[^\]]*\]", "$1$2");
            text = Regex.Replace(text, @"(?m)^\s*\[[^\]]+\]:\s*\S+.*$", " ");
            text = Regex.Replace(text, @"https?://[^\s<>]+|www\.[^\s<>]+", " ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"(?m)^\s*(`{3,}|~{3,})[^\r\n]*$|(?m)^\s*(?:[-*_]\s*){3,}$", " ");
            text = Regex.Replace(text, @"(?m)^\s*(?:#{1,6}\s+|>\s*|[-+*]\s+|\d+[.)]\s+)+", "");
            text = Regex.Replace(text, @"(`+)(.*?)\1", "$2");
            text = Regex.Replace(text, @"(\*{1,3}|_{1,3}|~~)(\S(?:[\s\S]*?\S)?)\1", "$2");
            return Regex.Replace(text, @"[ \t]+", " ").Trim();
        }
    }

    internal sealed class WindowsSpeechEngine : ISpeechEngine {
        readonly SpeechSynthesizer synthesizer; readonly List<SpeechVoice> voices = new List<SpeechVoice>();
        readonly Dictionary<Prompt, long> prompts = new Dictionary<Prompt, long>(); readonly object gate = new object(); bool disposed;
        public WindowsSpeechEngine() : this(null) { }
        internal WindowsSpeechEngine(Stream output) {
            synthesizer = new SpeechSynthesizer();
            try {
                foreach (var v in synthesizer.GetInstalledVoices()) if (v.Enabled) voices.Add(new SpeechVoice(v.VoiceInfo.Name, v.VoiceInfo.Culture.Name));
                if (output == null) synthesizer.SetOutputToDefaultAudioDevice(); else synthesizer.SetOutputToWaveStream(output);
                synthesizer.SpeakCompleted += OnCompleted;
            } catch { synthesizer.Dispose(); throw; }
        }
        public IList<SpeechVoice> Voices { get { return new List<SpeechVoice>(voices); } }
        public event Action<long, string> Completed;
        public void Speak(long id, string text, string voice, int rate) {
            if (disposed) throw new ObjectDisposedException("WindowsSpeechEngine");
            synthesizer.SelectVoice(voice); synthesizer.Rate = LocalStore.Clamp(rate, -5, 5);
            var prompt = new Prompt(text, SynthesisTextFormat.Text);
            lock (gate) prompts.Add(prompt, id);
            try { synthesizer.SpeakAsync(prompt); } catch { lock (gate) prompts.Remove(prompt); throw; }
        }
        void OnCompleted(object sender, SpeakCompletedEventArgs args) {
            long id; lock (gate) { if (disposed || !prompts.TryGetValue(args.Prompt, out id)) return; prompts.Remove(args.Prompt); }
            var h = Completed; if (h != null) h(id, args.Error == null ? "" : "failed");
        }
        public void Stop() { if (!disposed) synthesizer.SpeakAsyncCancelAll(); }
        public void Dispose() {
            lock (gate) { if (disposed) return; disposed = true; prompts.Clear(); }
            synthesizer.SpeakCompleted -= OnCompleted;
            try { synthesizer.SpeakAsyncCancelAll(); } finally { synthesizer.Dispose(); }
        }
    }

    public partial class PopupView {
        internal Func<ISpeechEngine> SpeechEngineFactory = delegate { return new WindowsSpeechEngine(); };
        SpeechReader speech; bool readingAnswer;
        internal Button SpeechButton { get; private set; }
        internal TextBlock SpeechNotice { get; private set; }
        internal ContextMenu SpeechMenu { get; private set; }
        internal bool SpeechIsSpeaking { get { return speech != null && speech.IsSpeaking; } }
        internal bool SpeechMenuOpen { get { return SpeechMenu != null && SpeechMenu.IsOpen; } }
        public event Action<string, int> SpeechPreferencesChanged;

        void InitializeSpeech(StackPanel tools, StackPanel notices) {
            SpeechButton = Ui.Button("朗读", delegate { RequestSpeech("default"); }, false);
            SpeechButton.Padding = new Thickness(3, 5, 3, 5); SpeechButton.MinWidth = 34; SpeechButton.FontSize = 11; SpeechButton.Background = System.Windows.Media.Brushes.Transparent;
            SpeechButton.ToolTip = ProductLanguage.T("左键朗读选中回答或原文；右键选择语音与语速"); SpeechButton.Focusable = false;
            SpeechButton.PreviewMouseRightButtonUp += delegate (object s, MouseButtonEventArgs e) { ShowSpeechMenu(); e.Handled = true; };
            tools.Children.Insert(0, SpeechButton);
            SpeechNotice = Ui.Text("", 10, "#FFB5AE"); SpeechNotice.Visibility = Visibility.Collapsed; SpeechNotice.Margin = new Thickness(0, 4, 0, 0); notices.Children.Add(SpeechNotice);
            IsVisibleChanged += delegate { if (!IsVisible) DisposeSpeech(); };
            Closing += delegate { DisposeSpeech(); }; Closed += delegate { DisposeSpeech(); };
        }
        SpeechReader ReaderForSpeech() {
            if (speech == null) {
                speech = new SpeechReader(delegate { return SpeechEngineFactory(); }, delegate (Action action) {
                    var d = Dispatcher; if (d.HasShutdownStarted || d.HasShutdownFinished) return;
                    if (d.CheckAccess()) { action(); return; }
                    try { d.BeginInvoke(new Action(delegate { if (!d.HasShutdownStarted && !d.HasShutdownFinished) action(); })); } catch (InvalidOperationException) { }
                });
                speech.Changed += RefreshSpeech;
            }
            return speech;
        }
        void RefreshSpeech() {
            if (SpeechButton == null) return;
            SpeechButton.Content = ProductLanguage.T(SpeechIsSpeaking ? "停止" : "朗读");
            string err = speech == null ? "" : speech.ErrorCode;
            string msg = err == "empty-text" ? "没有可朗读的文字；公式与链接地址会略过。"
                : err == "missing-chinese-voice" ? "未找到中文语音，请在 Windows 设置中安装中文语音。"
                : err == "missing-english-voice" ? "未找到英文语音，请在 Windows 设置中安装英文语音。"
                : err == "missing-voice" ? "所选语音不可用，请右键重新选择语音。"
                : string.IsNullOrEmpty(err) ? "" : "本机朗读暂时不可用，请稍后重试。";
            SpeechNotice.Text = ProductLanguage.T(msg); SpeechNotice.Visibility = msg.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        void StopSpeech() { readingAnswer = false; if (speech != null) speech.Stop(); }
        internal void DisposeSpeech() {
            readingAnswer = false; if (SpeechMenu != null) SpeechMenu.IsOpen = false;
            if (speech != null) { speech.Changed -= RefreshSpeech; speech.Dispose(); speech = null; }
            RefreshSpeech();
        }
        internal void SetSpeechPreferences(string voice, int rate) {
            voice = voice ?? ""; rate = LocalStore.Clamp(rate, -5, 5);
            if (readingSettings.SpeechVoice != voice || readingSettings.SpeechRate != rate) StopSpeech();
            readingSettings.SpeechVoice = voice; readingSettings.SpeechRate = rate;
            if (SpeechPreferencesChanged != null) SpeechPreferencesChanged(readingSettings.SpeechVoice, readingSettings.SpeechRate);
        }
        internal void RequestSpeech(string kind) { ReadSpeech(kind, SelectedAnswerText); }
        void ReadSpeech(string kind, string selection) {
            if (kind == "stop" || (kind == "default" && SpeechIsSpeaking)) { StopSpeech(); return; }
            if (kind == "default") kind = !busy && !string.IsNullOrWhiteSpace(selection) ? "selection" : "source";
            if ((kind == "answer" || kind == "selection") && busy) return;
            if (kind == "source" && sourcePreview.Visibility == Visibility.Visible) return;
            string text = kind == "answer" ? AnswerText : kind == "selection" ? selection : SourceText;
            readingAnswer = kind == "answer" || kind == "selection";
            ReaderForSpeech().Read(text, readingAnswer, readingSettings.SpeechVoice, readingSettings.SpeechRate);
        }
        static MenuItem SpeechItem(string label, string tag, bool enabled, Action action) {
            var item = new MenuItem { Header = ProductLanguage.T(label), Tag = tag, IsEnabled = enabled };
            item.Click += delegate { action(); }; return item;
        }
        internal void ShowSpeechMenu() {
            string sel = SelectedAnswerText; if (SpeechMenu != null) SpeechMenu.IsOpen = false;
            var menu = new ContextMenu(); SpeechMenu = menu;
            menu.Items.Add(SpeechItem("朗读原文", "source", sourcePreview.Visibility != Visibility.Visible && !string.IsNullOrWhiteSpace(SourceText), delegate { ReadSpeech("source", sel); }));
            menu.Items.Add(SpeechItem("朗读回答", "answer", !busy && !string.IsNullOrWhiteSpace(AnswerText), delegate { ReadSpeech("answer", sel); }));
            menu.Items.Add(SpeechItem("朗读选中部分", "selection", !busy && !string.IsNullOrWhiteSpace(sel), delegate { ReadSpeech("selection", sel); }));
            menu.Items.Add(SpeechItem("停止朗读", "stop", SpeechIsSpeaking, StopSpeech)); menu.Items.Add(new Separator());
            var voices = new MenuItem { Header = ProductLanguage.T("语音"), Tag = "voice" };
            var auto = SpeechItem("自动按语言", "auto", true, delegate { SetSpeechPreferences("", readingSettings.SpeechRate); }); auto.IsCheckable = true; auto.IsChecked = string.IsNullOrEmpty(readingSettings.SpeechVoice); voices.Items.Add(auto);
            foreach (var v in ReaderForSpeech().Voices) {
                string name = v.Name; var item = SpeechItem(name + " · " + v.Language, name, true, delegate { SetSpeechPreferences(name, readingSettings.SpeechRate); }); item.IsCheckable = true; item.IsChecked = name == readingSettings.SpeechVoice; voices.Items.Add(item);
            }
            menu.Items.Add(voices);
            var rates = new MenuItem { Header = ProductLanguage.T("语速"), Tag = "rate" };
            int[] values = { -3, 0, 3 }; string[] labels = { "慢速", "正常速度", "快速" };
            for (int i = 0; i < values.Length; i++) { int rate = values[i]; var item = SpeechItem(labels[i], "rate-" + rate, true, delegate { SetSpeechPreferences(readingSettings.SpeechVoice, rate); }); item.IsCheckable = true; item.IsChecked = rate == readingSettings.SpeechRate; rates.Items.Add(item); }
            menu.Items.Add(rates); menu.PlacementTarget = SpeechButton; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true;
        }
    }
}
