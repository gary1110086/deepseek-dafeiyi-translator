using System;
using System.Collections.Generic;

namespace LightTranslate {
    internal sealed class HotkeyRegistration {
        public int SelectionId { get; private set; }
        public bool Ready { get; private set; }
        public string Notice { get; private set; }
        public IList<int> RegisteredIds { get; private set; }

        internal static HotkeyRegistration Register(Func<int,uint,bool> claim) {
            var ids=new List<int>(); var messages=new List<string>();
            bool d=claim(1,0x44),t=false,q=false;
            int selectionId=0;
            if(d) { selectionId=1; ids.Add(1); }
            else {
                t=claim(4,0x54);
                if(t) { selectionId=4; ids.Add(4); messages.Add("Ctrl+Alt+D 被其他程序占用，选中文字已自动改用 Ctrl+Alt+T"); }
                else {
                    q=claim(5,0x51);
                    if(q) { selectionId=5; ids.Add(5); messages.Add("Ctrl+Alt+D 与 Ctrl+Alt+T 被其他程序占用，选中文字已自动改用 Ctrl+Alt+Q"); }
                    else messages.Add("Ctrl+Alt+D、Ctrl+Alt+T 与 Ctrl+Alt+Q 均被其他程序占用");
                }
            }
            bool v=claim(2,0x56); if(v) ids.Add(2); else messages.Add("Ctrl+Alt+V 被其他程序占用");
            bool s=claim(3,0x53); if(s) ids.Add(3); else messages.Add("Ctrl+Alt+S 被其他程序占用");
            bool ready=selectionId!=0&&v&&s;
            string notice=messages.Count==0?"":string.Join("；",messages)+"。";
            if(!ready) notice+="也可从托盘或浮窗使用对应功能。";
            return new HotkeyRegistration { SelectionId=selectionId,Ready=ready,Notice=notice,RegisteredIds=ids.AsReadOnly() };
        }
    }
}
