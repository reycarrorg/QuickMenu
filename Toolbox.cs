using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Windows;
using System.Windows.Controls;

namespace QuickMenu {
    [DataContract] internal sealed class KeyboardSettings {
        [DataMember] public string Current {get;set;}
        [DataMember] public LightingProfile[] Profiles {get;set;}
        [DataContract] internal class LightingProfile {
            [DataMember] public string Name {get;set;}
            [DataMember] public string Mode {get;set;}
            [DataMember] public int Brightness {get;set;}
            [DataMember] public bool ApplyAtLaunch {get;set;}
        }
        internal static LightingProfile Read() {
            try {
                var path=Path.Combine(Desktop.Local,@"HuntsmanLocal\profiles.json");
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                    if(stream.Length>4194304)return null;
                    var saved=(KeyboardSettings)new DataContractJsonSerializer(typeof(KeyboardSettings)).ReadObject(stream);
                    return saved.Profiles.FirstOrDefault(p=>p!=null && p.Name==saved.Current);
                }
            }catch{return null;}
        }
        internal static bool Running() {
            try{using(EventWaitHandle.OpenExisting(@"Local\HuntsmanLocal.Show",EventWaitHandleRights.Synchronize))return true;}
            catch{return false;}
        }
    }
    internal partial class Palette {
        void ToolsPage() {
            Start();Header("Tools",true);
            bool keyboard=File.Exists(ToolPath("HuntsmanLocal"));
            bool running=keyboard && KeyboardSettings.Running();
            var profile=keyboard?KeyboardSettings.Read():null;
            Group("HUNTSMAN LOCAL",!keyboard?"Unavailable":running?"Running":"Stopped");
            string detail=profile==null?"Open lighting, macros and remaps":"Saved · "+profile.Mode+" · "+Math.Round(profile.Brightness*100.0/255)+"% brightness";
            var card=Tile("keyboard",profile==null?"Keyboard controls":profile.Name,detail,keyboard?(Action)(()=>LaunchLocal("HuntsmanLocal")):null,false,Mint);
            card.ToolTip="Open Huntsman Local. Values reflect the saved profile.";
            Single(card);
            if(keyboard){
                var open=Command("Open controls",()=>LaunchLocal("HuntsmanLocal"));
                var run=Command(running?"Exit Huntsman Local":"Start saved lighting",()=>KeyboardAction(running));
                run.ToolTip=running?"Stop lighting, macros and remaps and restore the keyboard.":"Start the companion in the tray with its saved profile.";
                open.Height=run.Height=36;Pair(open,run);
            }
            Group("QUICK ACCESS");
            bool push=File.Exists(ToolPath("PushFPS"));
            Pair(Tile("screen","PushFPS",push?"PS5 capture":"Unavailable",push?(Action)(()=>LaunchLocal("PushFPS")):null),
                Tile("cpu","Task Manager","Processes and load",()=>SystemPage(Path.Combine(Environment.SystemDirectory,"Taskmgr.exe"))));
            body.Children.Add(new Border{Height=7});
            Pair(Tile("folder","Screenshots","Open save folder",OpenShots),Tile("window","My apps","Add or remove apps",AppSettingsPage));
            Group("AUDIO AND DISPLAY");
            Pair(Tile("speakers","Volume mixer","Control app levels",()=>MixerPage()),Tile("headset","Sound settings","Inputs and outputs",()=>SystemPage("ms-settings:sound")));
            body.Children.Add(new Border{Height=7});
            Pair(Tile("wide","Display settings","HDR and refresh rate",()=>SystemPage("ms-settings:display")),
                Tile("screen","Night light","Schedule and intensity",()=>SystemPage("ms-settings:nightlight")));
            Group("CONNECTIONS");
            Pair(Tile("mouse","Bluetooth","Pair a device",()=>SystemPage("ms-settings:bluetooth")),Tile("core","Network","Wi-Fi and Ethernet",()=>SystemPage("ms-settings:network-status")));
            Footer("Backspace returns to Quick Menu");Finish();
        }
        async void KeyboardAction(bool wasRunning) {
            if(testing || busy)return;
            if(KeyboardSettings.Running()!=wasRunning){ToolsPage();return;}
            if(wasRunning){
                Start();Header("Exit Huntsman Local?",true);
                Paragraph("This stops keyboard lighting playback, macros and remaps. Your saved profiles stay in place.");
                Pair(Command("Cancel",ToolsPage),Command("Exit companion",()=>RunKeyboard(true),true));Finish();return;
            }
            await Task.Yield();RunKeyboard(false);
        }
        async void RunKeyboard(bool stop) {
            if(testing || busy)return;
            busy=true;StopTimeout();
            try {
                var path=ToolPath("HuntsmanLocal");
                if(KeyboardSettings.Running()==stop)
                    using(Process.Start(new ProcessStartInfo(path,stop?"--quit":"--play --tray"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){}
                for(int i=0;i<20 && KeyboardSettings.Running()==stop;i++)await Task.Delay(170);
                if(KeyboardSettings.Running()==stop)throw new Exception("Check the Huntsman Local controls.");
                busy=false;if(!closing)ToolsPage();
            } catch(Exception e){Failure(e);}
        }
    }
}
