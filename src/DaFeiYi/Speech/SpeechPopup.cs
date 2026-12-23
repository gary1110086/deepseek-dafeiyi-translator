using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
namespace LightTranslate {
    public partial class PopupView {
        internal Func<ISpeechEngine> SpeechEngineFactory=delegate { return new WindowsSpeechEngine(); };
        SpeechReader speech; bool readingAnswer;
        internal Button SpeechButton { get; private set; }
        internal TextBlock SpeechNotice { get; private set; }
        internal ContextMenu SpeechMenu { get; private set; }
        internal bool SpeechIsSpeaking { get { return speech!=null&&speech.IsSpeaking; } }
        internal bool SpeechMenuOpen { get { return SpeechMenu!=null&&SpeechMenu.IsOpen; } }
        public event Action<string,int> SpeechPreferencesChanged;
        void InitializeSpeech(StackPanel tools,StackPanel notices) {
            SpeechButton=Ui.Button("朗读",delegate { RequestSpeech("default"); },false);
            SpeechButton.Padding=new Thickness(3,5,3,5); SpeechButton.MinWidth=36; SpeechButton.FontSize=11; SpeechButton.Background=System.Windows.Media.Brushes.Transparent;
            SpeechButton.ToolTip=ProductLanguage.T("左键朗读选中回答或原文；右键选择语音与语速"); SpeechButton.Focusable=false;
            SpeechButton.PreviewMouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e) { ShowSpeechMenu(); e.Handled=true; };
            tools.Children.Insert(0,SpeechButton);
            if(ProductLanguage.Interface=="en") {
                translate.MinWidth=explain.MinWidth=0; translate.Padding=explain.Padding=new Thickness(6,6,6,6);
                copy.Padding=recent.Padding=new Thickness(4,5,4,5); favorite.Padding=new Thickness(4,5,4,5);
            }
            SpeechNotice=Ui.Text("",10,"#BC684E"); SpeechNotice.Visibility=Visibility.Collapsed; SpeechNotice.Margin=new Thickness(0,4,0,0); notices.Children.Add(SpeechNotice);
            IsVisibleChanged+=delegate { if(!IsVisible) DisposeSpeech(); };
            Closing+=delegate { DisposeSpeech(); }; Closed+=delegate { DisposeSpeech(); };
        }
        SpeechReader ReaderForSpeech() {
            if(speech==null) {
                speech=new SpeechReader(delegate { return SpeechEngineFactory(); },delegate(Action action) {
                    var dispatcher=Dispatcher;
                    if(dispatcher.HasShutdownStarted||dispatcher.HasShutdownFinished) return;
                    if(dispatcher.CheckAccess()) { action(); return; }
                    try { dispatcher.BeginInvoke(new Action(delegate { if(!dispatcher.HasShutdownStarted&&!dispatcher.HasShutdownFinished) action(); })); }
                    catch(InvalidOperationException) { /* Shutdown can begin between the check and enqueue. */ }
                });
                speech.Changed+=RefreshSpeech;
            }
            return speech;
        }
        void RefreshSpeech() {
            if(SpeechButton==null) return;
            SpeechButton.Content=ProductLanguage.T(SpeechIsSpeaking?"停止":"朗读");
            string error=speech==null?"":speech.ErrorCode; string message="";
            if(error=="empty-text") message="没有可朗读的文字；公式与链接地址会略过。";
            else if(error=="missing-chinese-voice") message="未找到中文语音，请在 Windows 设置中安装中文语音。";
            else if(error=="missing-english-voice") message="未找到英文语音，请在 Windows 设置中安装英文语音。";
            else if(error=="missing-voice") message="所选语音不可用，请右键重新选择语音。";
            else if(!string.IsNullOrEmpty(error)) message="本机朗读暂时不可用，请稍后重试。";
            SpeechNotice.Text=ProductLanguage.T(message); SpeechNotice.Visibility=message.Length==0?Visibility.Collapsed:Visibility.Visible;
        }
        void StopSpeech() { readingAnswer=false; if(speech!=null) speech.Stop(); }
        internal void DisposeSpeech() {
            readingAnswer=false;
            if(SpeechMenu!=null) SpeechMenu.IsOpen=false;
            if(speech!=null) { speech.Changed-=RefreshSpeech; speech.Dispose(); speech=null; }
            RefreshSpeech();
        }
        internal void SetSpeechPreferences(string voice,int rate) {
            voice=voice??""; rate=Math.Max(-5,Math.Min(5,rate));
            if(readingSettings.SpeechVoice!=voice||readingSettings.SpeechRate!=rate) StopSpeech();
            readingSettings.SpeechVoice=voice; readingSettings.SpeechRate=rate;
            if(SpeechPreferencesChanged!=null) SpeechPreferencesChanged(readingSettings.SpeechVoice,readingSettings.SpeechRate);
        }
        internal void RequestSpeech(string kind) { ReadSpeech(kind,SelectedAnswerText); }
        void ReadSpeech(string kind,string selection) {
            if(kind=="stop"||(kind=="default"&&SpeechIsSpeaking)) { StopSpeech(); return; }
            if(kind=="default") kind=!busy&&!string.IsNullOrWhiteSpace(selection)?"selection":"source";
            if((kind=="answer"||kind=="selection")&&busy) return;
            if(kind=="source"&&sourcePreview.Visibility==Visibility.Visible) return;
            string text=kind=="answer"?AnswerText:kind=="selection"?selection:SourceText;
            readingAnswer=kind=="answer"||kind=="selection";
            ReaderForSpeech().Read(text,readingAnswer,readingSettings.SpeechVoice,readingSettings.SpeechRate);
        }
        MenuItem SpeechItem(string label,string tag,bool enabled,Action action) {
            var item=new MenuItem { Header=ProductLanguage.T(label),Tag=tag,IsEnabled=enabled };
            item.Click+=delegate { action(); }; return item;
        }
        internal void ShowSpeechMenu() {
            string selection=SelectedAnswerText;
            if(SpeechMenu!=null) SpeechMenu.IsOpen=false;
            var menu=new ContextMenu(); SpeechMenu=menu;
            menu.Items.Add(SpeechItem("朗读原文","source",sourcePreview.Visibility!=Visibility.Visible&&!string.IsNullOrWhiteSpace(SourceText),delegate { ReadSpeech("source",selection); }));
            menu.Items.Add(SpeechItem("朗读回答","answer",!busy&&!string.IsNullOrWhiteSpace(AnswerText),delegate { ReadSpeech("answer",selection); }));
            menu.Items.Add(SpeechItem("朗读选中部分","selection",!busy&&!string.IsNullOrWhiteSpace(selection),delegate { ReadSpeech("selection",selection); }));
            menu.Items.Add(SpeechItem("停止朗读","stop",SpeechIsSpeaking,StopSpeech)); menu.Items.Add(new Separator());
            var voices=new MenuItem { Header=ProductLanguage.T("语音"),Tag="voice" };
            var auto=SpeechItem("自动按语言","auto",true,delegate { SetSpeechPreferences("",readingSettings.SpeechRate); }); auto.IsCheckable=true; auto.IsChecked=string.IsNullOrEmpty(readingSettings.SpeechVoice); voices.Items.Add(auto);
            foreach(var voice in ReaderForSpeech().Voices) {
                string name=voice.Name; var item=SpeechItem(name+" · "+voice.Language,name,true,delegate { SetSpeechPreferences(name,readingSettings.SpeechRate); }); item.IsCheckable=true; item.IsChecked=name==readingSettings.SpeechVoice; voices.Items.Add(item);
            }
            menu.Items.Add(voices);
            var rates=new MenuItem { Header=ProductLanguage.T("语速"),Tag="rate" }; int[] values={-3,0,3}; string[] labels={"慢速","正常速度","快速"};
            for(int i=0;i<values.Length;i++) { int rate=values[i]; var item=SpeechItem(labels[i],"rate-"+rate,true,delegate { SetSpeechPreferences(readingSettings.SpeechVoice,rate); }); item.IsCheckable=true; item.IsChecked=rate==readingSettings.SpeechRate; rates.Items.Add(item); }
            menu.Items.Add(rates); menu.PlacementTarget=SpeechButton; menu.Placement=PlacementMode.Bottom; menu.IsOpen=true;
        }
    }
}
