using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace LightTranslate {
    internal static class SpeechChecks {
        static void Assert(bool value,string reason) { if(!value) throw new Exception(reason); }
        static SpeechReader Reader(FakeSpeechEngine engine) { return new SpeechReader(delegate { return engine; },delegate(Action action) { action(); }); }
        public static void Run(Action<string,Action> check) {
            check("speech creates no engine until requested and never autoplays",delegate {
                int created=0; var engine=new FakeSpeechEngine();
                using(var reader=new SpeechReader(delegate { created++; return engine; },delegate(Action action) { action(); })) {
                    reader.Stop(); Assert(created==0&&!reader.IsSpeaking,"idle stop created audio engine");
                    Assert(reader.Voices.Count==2&&created==1&&!reader.IsSpeaking&&engine.Text==null,"voice menu must enumerate without playback");
                }
                Assert(engine.Disposed,"voice-menu engine leaked");
            });
            check("speech reads literal source and automatically chooses Chinese or English",delegate {
                var engine=new FakeSpeechEngine(); using(var reader=Reader(engine)) {
                    string source="  <speak>**hello** $x$</speak>\n";
                    Assert(reader.Read(source,false,"",0)&&reader.IsSpeaking,"source did not start");
                    Assert(engine.Text==source&&engine.Voice=="English"&&engine.Rate==0,"source text changed or wrong voice");
                    Assert(reader.Read("这是中文。",false,"",99)&&engine.Voice=="Chinese"&&engine.Rate==5,"Chinese choice or upper rate clamp failed");
                    Assert(reader.Read("Hello again",false,"Chinese",-99)&&engine.Voice=="Chinese"&&engine.Rate==-5,"explicit voice or lower rate clamp failed");
                }
            });
            check("speech answer cleanup removes markdown URLs and math but keeps readable words",delegate {
                string result=SpeechText.Prepare("# **Heading**\n> - Read [this](https://private.example/path) and ![diagram](image.png).\n`code` ~~old~~ $x^2$ $$a+b$$ \\(q\\) \\[z\\]\nhttps://hidden.example/x",true);
                Assert(result.Contains("Heading")&&result.Contains("Read this")&&result.Contains("code")&&result.Contains("old"),"readable words removed");
                foreach(string removed in new[]{"#","**",">","[","]","`","~~","diagram","private.example","hidden.example","image.png","x^2","a+b","(q)","[z]"}) Assert(!result.Contains(removed),"answer decoration leaked: "+removed);
            });
            check("speech rejects empty meaningful content without creating engine",delegate {
                int created=0; using(var reader=new SpeechReader(delegate { created++; return new FakeSpeechEngine(); },delegate(Action action) { action(); })) {
                    Assert(!reader.Read(" ... ! 123 ",false,"",0)&&reader.ErrorCode=="empty-text"&&!reader.IsSpeaking&&created==0,"punctuation-only input started audio");
                    Assert(!reader.Read("$$x+y$$",true,"",0)&&reader.ErrorCode=="empty-text","math-only answer started audio");
                }
            });
            check("speech reports missing automatic language and removed explicit voice",delegate {
                var engine=new FakeSpeechEngine(); engine.Items.RemoveAt(1); using(var reader=Reader(engine)) {
                    Assert(!reader.Read("中文",false,"",0)&&reader.ErrorCode=="missing-chinese-voice"&&!reader.IsSpeaking,"missing Chinese voice silently fell back");
                    Assert(!reader.Read("hello",false,"Removed",0)&&reader.ErrorCode=="missing-voice","removed preference ignored");
                    engine.Items.Clear(); Assert(!reader.Read("hello",false,"",0)&&reader.ErrorCode=="missing-english-voice","missing English voice ignored");
                }
            });
            check("speech replacement ignores synchronous cancel and queued old completions",delegate {
                var pending=new Queue<Action>(); var engine=new FakeSpeechEngine();
                using(var reader=new SpeechReader(delegate { return engine; },delegate(Action action) { pending.Enqueue(action); })) {
                    Assert(reader.Read("first",false,"",0),"first read failed"); long first=engine.Id;
                    engine.Finish(first,"failed"); engine.CompleteOnStop=true;
                    Assert(reader.Read("second",false,"",0),"second read failed"); long second=engine.Id;
                    while(pending.Count>0) pending.Dequeue()();
                    Assert(first!=second&&reader.IsSpeaking&&reader.ErrorCode=="","old completion stopped replacement");
                    engine.Finish(second,""); Assert(reader.IsSpeaking,"completion bypassed dispatch"); pending.Dequeue()();
                    Assert(!reader.IsSpeaking&&reader.ErrorCode=="","current completion not applied");
                }
            });
            check("speech stop and disposal invalidate completions and release audio",delegate {
                var engine=new FakeSpeechEngine(); var pending=new Queue<Action>();
                var reader=new SpeechReader(delegate { return engine; },delegate(Action action) { pending.Enqueue(action); });
                int changed=0; reader.Changed+=delegate { changed++; };
                Assert(reader.Read("hello",false,"",0),"read failed"); long id=engine.Id; reader.Stop();
                engine.Finish(id,"failed"); while(pending.Count>0) pending.Dequeue()();
                Assert(!reader.IsSpeaking&&reader.ErrorCode==""&&engine.Stops>0&&changed>0,"stop retained playback or stale error");
                Assert(reader.Read("next",false,"",0),"restart failed"); id=engine.Id; engine.Finish(id,"failed"); reader.Dispose(); int before=changed;
                while(pending.Count>0) pending.Dequeue()();
                Assert(engine.Disposed&&!reader.IsSpeaking&&changed==before,"disposed completion changed UI");
                Assert(!reader.Read("after close",false,"",0),"disposed reader restarted"); reader.Dispose();
            });
            check("speech backend failures are generic and cannot crash UI",delegate {
                using(var reader=new SpeechReader(delegate { throw new InvalidOperationException("secret-path"); },delegate(Action action) { action(); })) {
                    Assert(reader.Voices.Count==0&&reader.ErrorCode=="failed","enumeration failure escaped or exposed internals");
                    Assert(!reader.Read("hello",false,"",0)&&reader.ErrorCode=="failed","engine failure escaped");
                }
                var engine=new FakeSpeechEngine(); engine.ThrowSpeak=true; using(var reader=Reader(engine)) {
                    Assert(!reader.Read("hello",false,"",0)&&!reader.IsSpeaking&&reader.ErrorCode=="failed","speak failure escaped");
                    engine.ThrowSpeak=false; Assert(reader.Read("hello",false,"",0)&&reader.ErrorCode=="","error did not clear on retry");
                    engine.Finish(engine.Id,"secret error"); Assert(!reader.IsSpeaking&&reader.ErrorCode=="failed","native error details exposed");
                    engine.ThrowStop=true; reader.Stop(); Assert(!reader.IsSpeaking,"stop failure retained playing state");
                }
            });
            check("Windows speech synthesizes literal text to nonempty PCM WAV in memory",delegate {
                using(var output=new MemoryStream()) using(var done=new ManualResetEvent(false)) using(var engine=new WindowsSpeechEngine(output)) {
                    Assert(engine.Voices.Count>0,"installed Windows voices absent"); string error=null; long completed=-1;
                    engine.Completed+=delegate(long id,string code) { completed=id; error=code; done.Set(); };
                    engine.Speak(42,"Hello <speak>plain text</speak>.",engine.Voices[0].Name,0);
                    Assert(done.WaitOne(9000),"native synthesis exceeded nine seconds");
                    Assert(completed==42&&error=="","native synthesis did not complete successfully");
                    byte[] wav=output.ToArray(); Assert(wav.Length>128,"audio data empty");
                    Assert(Encoding.ASCII.GetString(wav,0,4)=="RIFF"&&Encoding.ASCII.GetString(wav,8,4)=="WAVE","invalid WAV output");
                    Assert(BitConverter.ToInt16(wav,20)==1,"output is not PCM");
                }
            });
        }
        sealed class FakeSpeechEngine : ISpeechEngine {
            public List<SpeechVoice> Items=new List<SpeechVoice> { new SpeechVoice("English","en-US"),new SpeechVoice("Chinese","zh-CN") };
            public IList<SpeechVoice> Voices { get { return Items; } }
            public event Action<long,string> Completed;
            public long Id; public string Text,Voice; public int Rate,Stops; public bool Disposed,CompleteOnStop,ThrowSpeak,ThrowStop;
            public void Speak(long id,string text,string voice,int rate) { if(ThrowSpeak) throw new Exception("secret-speak"); Id=id; Text=text; Voice=voice; Rate=rate; }
            public void Stop() { Stops++; if(CompleteOnStop) Finish(Id,""); if(ThrowStop) throw new Exception("secret-stop"); }
            public void Finish(long id,string code) { var handler=Completed; if(handler!=null) handler(id,code); }
            public void Dispose() { Disposed=true; }
        }
    }
}
