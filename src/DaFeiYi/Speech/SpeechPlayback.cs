using System;
using System.Collections.Generic;
using System.IO;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;

namespace LightTranslate {
    internal sealed class SpeechVoice {
        public string Name;
        public string Language;
        public SpeechVoice(string name,string language) { Name=name; Language=language; }
    }
    internal interface ISpeechEngine : IDisposable {
        IList<SpeechVoice> Voices { get; }
        event Action<long,string> Completed;
        void Speak(long id,string text,string voice,int rate);
        void Stop();
    }
    internal sealed class SpeechReader : IDisposable {
        readonly Func<ISpeechEngine> factory;
        readonly Action<Action> dispatch;
        ISpeechEngine engine;
        long generation;
        bool disposed;
        public SpeechReader(Func<ISpeechEngine> factory,Action<Action> dispatch) { this.factory=factory; this.dispatch=dispatch; }
        public event Action Changed;
        public bool IsSpeaking { get; private set; }
        public string ErrorCode { get; private set; }
        void Notify() { var handler=Changed; if(handler!=null) handler(); }
        bool EnsureEngine() {
            if(disposed) return false;
            if(engine!=null) return true;
            try {
                engine=factory();
                if(engine==null) throw new InvalidOperationException();
                engine.Completed+=OnCompleted; return true;
            } catch(Exception) { engine=null; ErrorCode="failed"; return false; }
        }
        public IList<SpeechVoice> Voices {
            get {
                try {
                    if(EnsureEngine()) return new List<SpeechVoice>(engine.Voices);
                } catch(Exception) { ErrorCode="failed"; }
                if(!disposed) Notify();
                return new List<SpeechVoice>();
            }
        }
        public bool Read(string text,bool markdown,string voice,int rate) {
            if(disposed) return false;
            // Invalidate before cancellation: some engines complete synchronously on Stop.
            long id=++generation; IsSpeaking=false; ErrorCode="";
            if(engine!=null) try { engine.Stop(); } catch(Exception) { ErrorCode="failed"; Notify(); return false; }
            string prepared=SpeechText.Prepare(text,markdown);
            if(!SpeechText.HasLetters(prepared)) { ErrorCode="empty-text"; Notify(); return false; }
            if(!EnsureEngine()) { Notify(); return false; }
            try {
                var voices=engine.Voices;
                SpeechVoice selected=null;
                if(!String.IsNullOrEmpty(voice)) {
                    foreach(var item in voices) if(item.Name==voice) { selected=item; break; }
                    if(selected==null) ErrorCode="missing-voice";
                } else {
                    bool chinese=SpeechText.HasChinese(prepared); string language=chinese?"zh":"en";
                    foreach(var item in voices) if(item.Language!=null&&(item.Language.Equals(language,StringComparison.OrdinalIgnoreCase)||item.Language.StartsWith(language+"-",StringComparison.OrdinalIgnoreCase))) { selected=item; break; }
                    if(selected==null) ErrorCode=chinese?"missing-chinese-voice":"missing-english-voice";
                }
                if(selected==null) { Notify(); return false; }
                IsSpeaking=true;
                engine.Speak(id,prepared,selected.Name,Math.Max(-5,Math.Min(5,rate)));
                Notify(); return true;
            } catch(Exception) {
                ++generation; IsSpeaking=false; ErrorCode="failed";
                try { engine.Stop(); } catch(Exception) { }
                Notify(); return false;
            }
        }
        void OnCompleted(long id,string error) {
            dispatch(delegate {
                if(disposed||id!=generation) return;
                IsSpeaking=false; ErrorCode=String.IsNullOrEmpty(error)?"":"failed"; Notify();
            });
        }
        public void Stop() {
            if(disposed) return;
            ++generation; IsSpeaking=false; ErrorCode="";
            if(engine!=null) try { engine.Stop(); } catch(Exception) { ErrorCode="failed"; }
            Notify();
        }
        public void Dispose() {
            if(disposed) return;
            disposed=true; ++generation; IsSpeaking=false;
            if(engine!=null) {
                engine.Completed-=OnCompleted;
                try { engine.Stop(); } catch(Exception) { }
                try { engine.Dispose(); } catch(Exception) { }
                engine=null;
            }
        }
    }
    internal static class SpeechText {
        public static bool HasLetters(string text) {
            if(text==null) return false;
            foreach(char c in text) if(Char.IsLetter(c)) return true;
            return false;
        }
        public static bool HasChinese(string text) {
            foreach(char c in text) if((c>='\u3400'&&c<='\u9fff')||(c>='\uf900'&&c<='\ufaff')) return true;
            return false;
        }
        public static string Prepare(string text,bool markdown) {
            if(!markdown||String.IsNullOrEmpty(text)) return text??"";
            text=Regex.Replace(text,@"\$\$[\s\S]*?\$\$|\\\[[\s\S]*?\\\]|\\\([\s\S]*?\\\)|(?<!\\)\$[^\$\r\n]+\$"," ");
            text=Regex.Replace(text,@"!\[[^\]]*\]\([^)]*\)"," ");
            text=Regex.Replace(text,@"\[([^\]]+)\]\([^)]*\)","$1");
            text=Regex.Replace(text,@"!\[[^\]]*\]\[[^\]]*\]"," ");
            text=Regex.Replace(text,@"\[([^\]]+)\]\[[^\]]*\]","$1");
            text=Regex.Replace(text,@"(?m)^\s*\[[^\]]+\]:\s*\S+.*$"," ");
            text=Regex.Replace(text,@"https?://[^\s<>]+|www\.[^\s<>]+"," ",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"(?m)^\s*(`{3,}|~{3,})[^\r\n]*$"," ");
            text=Regex.Replace(text,@"(?m)^\s*(?:#{1,6}\s+|>\s*|[-+*]\s+|\d+[.)]\s+)+","");
            text=Regex.Replace(text,@"(?m)^\s*(?:[-*_]\s*){3,}$"," ");
            text=Regex.Replace(text,@"(`+)(.*?)\1","$2");
            text=Regex.Replace(text,@"(\*{1,3}|_{1,3}|~~)(\S(?:[\s\S]*?\S)?)\1","$2");
            return Regex.Replace(text,@"[ \t]+"," ").Trim();
        }
    }
    internal sealed class WindowsSpeechEngine : ISpeechEngine {
        readonly SpeechSynthesizer synthesizer;
        readonly List<SpeechVoice> voices=new List<SpeechVoice>();
        readonly Dictionary<Prompt,long> prompts=new Dictionary<Prompt,long>();
        readonly object gate=new object();
        bool disposed;
        public WindowsSpeechEngine() : this(null) { }
        internal WindowsSpeechEngine(Stream output) {
            synthesizer=new SpeechSynthesizer();
            try {
                foreach(var installed in synthesizer.GetInstalledVoices()) if(installed.Enabled) voices.Add(new SpeechVoice(installed.VoiceInfo.Name,installed.VoiceInfo.Culture.Name));
                if(output==null) synthesizer.SetOutputToDefaultAudioDevice();
                else synthesizer.SetOutputToWaveStream(output);
                synthesizer.SpeakCompleted+=OnCompleted;
            } catch { synthesizer.Dispose(); throw; }
        }
        public IList<SpeechVoice> Voices { get { return new List<SpeechVoice>(voices); } }
        public event Action<long,string> Completed;
        public void Speak(long id,string text,string voice,int rate) {
            if(disposed) throw new ObjectDisposedException("WindowsSpeechEngine");
            synthesizer.SelectVoice(voice); synthesizer.Rate=Math.Max(-5,Math.Min(5,rate));
            var prompt=new Prompt(text,SynthesisTextFormat.Text);
            lock(gate) prompts.Add(prompt,id);
            try { synthesizer.SpeakAsync(prompt); }
            catch { lock(gate) prompts.Remove(prompt); throw; }
        }
        void OnCompleted(object sender,SpeakCompletedEventArgs args) {
            long id;
            lock(gate) { if(disposed||!prompts.TryGetValue(args.Prompt,out id)) return; prompts.Remove(args.Prompt); }
            var handler=Completed;
            if(handler!=null) handler(id,args.Error==null?"":"failed");
        }
        public void Stop() { if(!disposed) synthesizer.SpeakAsyncCancelAll(); }
        public void Dispose() {
            lock(gate) { if(disposed) return; disposed=true; prompts.Clear(); }
            synthesizer.SpeakCompleted-=OnCompleted;
            try { synthesizer.SpeakAsyncCancelAll(); } finally { synthesizer.Dispose(); }
        }
    }
}
