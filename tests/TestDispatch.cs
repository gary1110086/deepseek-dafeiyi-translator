using System;
using System.Windows;

namespace LightTranslate {
    internal static class TestDispatch {
        internal static bool IsLiveCheck(string[] args) {
            return args.Length==2&&args[0]=="--reading-live-check";
        }
        internal static bool TryRunBeforeApp(string[] args,out int code) {
            code=0;
            if(args.Length==0) return false;
            if(args[0]=="--self-test") { code=Tests.Run(args.Length>1?args[1]:"self-test.txt"); return true; }
            if(args[0]=="--update-test") { code=UpdateTests.Run(args[1]); return true; }
            return false;
        }
        internal static bool TryRunWithApp(string[] args,Application app,out int code) {
            code=0;
            if(args.Length==0) return false;
            switch(args[0]) {
                case "--reading-live-check": if(args.Length!=2) return false; code=ReadingLiveCheck.Run(args[1],app); return true;
                case "--fixture": UiTests.Fixture(app,args[1]); return true;
                case "--ui-test": code=UiTests.Run(args[1],app); return true;
                case "--runtime-test": code=RuntimeTests.Run(args[1],app); return true;
                case "--pet-test": code=PetUiTests.Run(args[1],app); return true;
                case "--render-test": code=RenderTests.Run(args[1],app); return true;
                case "--companion-test": code=CompanionUiTests.Run(args[1],app); return true;
                case "--reading-test": code=ReadingUiTests.Run(args[1],app); return true;
                case "--reading-dialog-test": code=ReadingUiDialogTests.Run(args[1],app); return true;
                case "--image-ingest-test": code=ReadingImageIngestTests.Run(args[1],app); return true;
                case "--image-drag-fixture": if(args.Length!=4) return false; code=ReadingImageIngestTests.Fixture(app,args[1],new[]{args[2],args[3]}); return true;
                case "--speech-ui-test": code=SpeechUiTests.Run(args[1],app); return true;
                case "--window-test": code=WindowUiTests.Run(args[1],app); return true;
                case "--product-test": code=ProductUiTests.Run(args[1],app); return true;
                case "--web-smoke-test": code=ProductUiTests.WebSmoke(args[1],app); return true;
                case "--web-connect-test": code=ProductUiTests.WebSmoke(args[1],app,true); return true;
                case "--web-bridge-test": code=WebBridgeTests.Run(args[1],app); return true;
                case "--iteration-test": code=IterationUiTests.Run(args[1],app); return true;
                case "--website-ui-test": code=WebsiteUiTests.Run(args[1],app); return true;
                case "--session-persistence-test": code=WebsiteSessionProcessTests.Run(args[1]); return true;
                case "--session-worker": code=WebsiteSessionProcessTests.Worker(args[1],args[2],app); return true;
                case "--vision-connect-test": code=VisionLive.Run(args[1],args.Length>2?args[2]:"web",app); return true;
                default: return false;
            }
        }
    }
}
