using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using F=System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Quick Menu")]
[assembly: System.Reflection.AssemblyDescription("Local keyboard menu for Windows")]
[assembly: System.Reflection.AssemblyVersion("2.2.0.0")]
namespace QuickMenu {
    internal partial class Palette {
        bool example;
        bool ExampleMode {get{return testing && example;}}
        static Audio.Bank ExampleAudio() {
            return new Audio.Bank(
                new Audio.Level{Key="@",Name="Output volume",Percent=72,Active=true},
                new Audio.Level{Key="browser",Name="Brave",Percent=38,Active=true},
                new Audio.Level{Key="chat",Name="Discord",Percent=86,Active=true},
                new Audio.Level{Key="capture",Name="PushFPS",Percent=64,Active=true},
                new Audio.Level{Key="store",Name="Steam",Percent=22},
                new Audio.Level{Key="system",Name="System sounds",Percent=30,Muted=true});
        }
        internal void TestDashboard(string path) {
            if(!testing)throw new InvalidOperationException();
            Dismiss();example=true;pinned=false;
            try {
                recent=new Sample{Load=new[]{24.0,46.0,32.0},Engine="3D",RamTotal=34200000000,RamUsed=15732000000};
                recent.GpuShares=true;
                recent.Row("Ubisoft").Share=new[]{2.1,3.5,0};
                recent.Row("ChatGPT").Share=new[]{11.2,13.3,6};
                recent.Row("Discord").Share=new[]{8.4,8.5,1.4};
                recent.Row("Steam").Share=new[]{4.6,6.7,1};
                styleIndex=2;ApplyOpacity(90,false);ApplyButtonOpacity(100,false);
                Home();outline.Update(.74,B(Mint));Program.Save(this,Path.Combine(path,"Example.png"));
                if(appButtons.Count!=4 || batteryBox.Children.Count!=2 || gauges[0].Number.Text!="24%")throw new Exception("Dashboard percentages");
                if(surface.ActualHeight+1<body.ActualHeight+33)throw new Exception("Clipped dashboard");
                if(appShares[Client.ChatGPT].Text!="13.3%" || otherLabel.Text!="Other  68%")throw new Exception("RAM attribution");
                recent.Row("Brave").Share[1]=22.1;PaintSample();
                if(!otherLabel.ToolTip.ToString().Contains("Brave   22.1%"))throw new Exception("Other breakdown");
                SelectMetric(0);
                if(appShares[Client.ChatGPT].Text!="11.2%")throw new Exception("CPU selector");
                SelectMetric(2);
                if(appShares[Client.ChatGPT].Text!="6%")throw new Exception("GPU selector");
                recent.GpuShares=false;PaintSample();
                if(appShares[Client.ChatGPT].Text!="–" || otherLabel.Text!="")throw new Exception("GPU total only");
                recent.GpuShares=true;recent.Load[2]=0;PaintSample();
                if(otherLabel.Text!="")throw new Exception("Idle GPU attribution");
                recent.Load[2]=32;SelectMetric(1);
                foreach(var mode in new[]{Compact.Apps,Compact.Metrics}){
                    var mini=new Palette(true,mode,this);
                    try {
                        mini.example=true;mini.recent=recent;mini.Home();
                        Program.Save(mini,Path.Combine(path,mode+"Pinned.png"));
                        if(!mini.pinned || mini.dismissTimer.IsEnabled || mini.surface.ActualHeight>210 ||
                            (mode==Compact.Apps)!=(mini.appButtons.Count==4) || (mode==Compact.Metrics)!=(mini.gauges!=null))
                            throw new Exception("Compact "+mode);
                        if(mode==Compact.Apps){
                            mini.SelectMetric(0);if(mini.appShares[Client.Discord].Text!="8.4%")throw new Exception("Compact metric");
                            Program.Save(mini,Path.Combine(path,"MiniCpu.png"));
                            mini.ConfirmQuit(Client.Steam);
                            Program.Save(mini,Path.Combine(path,"MiniConfirm.png"));
                            mini.AutomaticHide();
                            if(mini.askingQuit || !mini.pinned || mini.dismissTimer.IsEnabled)throw new Exception("Compact cancellation");
                        }
                    }finally{mini.Quit();}
                }
                faders["@"].Slider.Value=43;
                if(bank.Rows["@"].Percent!=43 || faders["@"].Percent.Text!="43%")throw new Exception("Master fader");
                faders["@"].Slider.Value=72;
                foreach(Client app in Enum.GetValues(typeof(Client))) {
                    var tile=appButtons[app];
                    foreach(double location in new[]{.02,.5,.98}) {
                        var at=tile.TranslatePoint(new System.Windows.Point(tile.ActualWidth*location,tile.ActualHeight*.5),quitLayer);
                        DrawPrompt(app,false,at);
                        Program.Save(this,Path.Combine(path,app+"-Check.png"));
                        var hit=quitLayer.TranslatePoint(at,acceptQuit);
                        if(hit.X<0 || hit.X>acceptQuit.ActualWidth || hit.Y<0 || hit.Y>acceptQuit.ActualHeight || armed)
                            throw new Exception("Pointer placement "+app+" "+location+" "+at+" "+hit);
                        if(app==Client.Discord && location==.5)Program.Save(this,Path.Combine(path,"Prompt.png"));
                        CancelPrompt();
                    }
                }
                MixerPage();Program.Save(this,Path.Combine(path,"ExampleMixer.png"));
                if(bank==null || faders.Count!=6)throw new Exception("Mixer rendering");
                faders["chat"].Slider.Value=17;EditVolume("chat",null);
                if(!bank.Rows["chat"].Muted || bank.Rows["chat"].Percent!=17 || bank.Rows["@"].Percent!=72 || bank.Rows["browser"].Percent!=38)
                    throw new Exception("Independent session controls");
                SelectStyle(2);ApplyButtonOpacity(50,false);
                Program.Save(this,Path.Combine(path,"ExampleStyle.png"));
                AppSettings();Program.Save(this,Path.Combine(path,"AppSettings.png"));
                int session=Process.GetCurrentProcess().SessionId;
                var extra=Catalog.Append(@"C:\Apps\ExampleTool.exe");
                if(!Desktop.Matches(extra,"ExampleTool",@"C:\Apps\ExampleTool.exe",session) ||
                    Desktop.Matches(extra,"ExampleTool",@"C:\Other\ExampleTool.exe",session) ||
                    Desktop.Matches(extra,"ExampleTool",@"C:\Apps\ExampleTool.exe",session+1))throw new Exception("Custom app identity");
                for(int i=1;i<=4;i++)Catalog.Append(@"C:\Apps\ExampleTool"+i+".exe");
                Home();Program.Save(this,Path.Combine(path,"ExtraApps.png"));
                if(appButtons.Count!=6)throw new Exception("First app page");
                appPage=1;Home();Program.Save(this,Path.Combine(path,"ExtraPage.png"));
                if(appButtons.Count!=3)throw new Exception("Second app page");
                Catalog.Remove(extra);
                if(Catalog.PathFor(extra)!=@"C:\Apps\ExampleTool1.exe")throw new Exception("App reindex");
                while(Catalog.Order.Count>4)Catalog.Remove(Catalog.Order.Last());
                appPage=0;
            } finally {Dismiss();example=false;}
        }
        static void PumpFor(int milliseconds) {
            var frame=new DispatcherFrame();
            var end=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(milliseconds)};
            end.Tick+=delegate {end.Stop();frame.Continue=false;};
            end.Start();Dispatcher.PushFrame(frame);
        }
        internal void TestExtras(string path) {
            ToolsPage(); Program.Save(this,Path.Combine(path,"Tools.png"));
            Home();ChangePin();Program.Save(this,Path.Combine(path,"Pinned.png"));
            if(surface.ActualHeight+1<body.ActualHeight+33)throw new Exception("Clipped pinned view");
        }
        internal string CheckTimeouts() {
            if(!testing)throw new InvalidOperationException();
            Home();
            if(!dismissTimer.IsEnabled || limitMs!=10000)throw new Exception("Idle timeout missing");
            int before=version;
            PumpFor(650);Done("First action");
            if(version==before || limitMs!=10000)throw new Exception("Ten seconds after actions");
            PumpFor(480);RestartTimeout();int active=version;
            if(Remaining(limitMs,5000)!=.5 || Remaining(limitMs,11000)!=0)throw new Exception("Countdown math");
            PumpFor(9550);
            if(active!=version)throw new Exception("Closed too early");
            PumpFor(900);
            if(active==version || dismissTimer.IsEnabled || outlineTick.IsEnabled)throw new Exception("Ten second close");
            Done("Another action");
            Settings();
            if(dismissTimer.IsEnabled || inactivity.IsRunning)throw new Exception("Settings timer leaked");
            ConfirmQuit(Client.Ubisoft);
            if(!dismissTimer.IsEnabled || limitMs!=10000)throw new Exception("Unsafe confirmation timeout");
            Dismiss();Home();
            if(!dismissTimer.IsEnabled || limitMs!=10000)throw new Exception("Reopen failed");
            Dismiss();
            if(dismissTimer.IsEnabled) throw new Exception("Hidden timer still active");
            Home();ChangePin();Done("Pinned");RestartTimeout();
            if(!pinned || dismissTimer.IsEnabled)throw new Exception("Pin did not suspend dismissal");
            int at=version;OnLostFocus();AutomaticHide();
            if(at!=version)throw new Exception("Pin lost on blur");
            ConfirmQuit(Client.Discord);AutomaticHide();
            if(!pinned || !home || askingQuit || dismissTimer.IsEnabled)throw new Exception("Pinned quit timeout");
            ChangePin();
            if(pinned || !dismissTimer.IsEnabled || limitMs!=10000)throw new Exception("Unpin timeout");
            Settings();ApplyOpacity(1,false);
            if(opacityPercent!=50||Opacity!=1||surface.Background.Opacity!=.5||opacitySlider.Value!=50)throw new Exception("Opacity minimum");
            ApplyOpacity(80,false);if(surface.Background.Opacity!=.8||Opacity!=1)throw new Exception("Opacity update");
            ApplyOpacity(120,false);if(surface.Background.Opacity!=1)throw new Exception("Opacity reset");
            Dismiss();
            Settings();ApplyButtonOpacity(40,false);
            if(buttonOpacity!=40||Opacity!=1 || buttonSlider.Value!=40)throw new Exception("Button opacity interfered with menu");
            ApplyOpacity(85,false);
            if(buttonOpacity!=40 || opacityPercent!=85)throw new Exception("Opacity linked");
            ApplyOpacity(100,false);ApplyButtonOpacity(100,false);
            if(PinGesture(1)||!PinGesture(2)||PinGesture(3))throw new Exception("Double click");
            for(int s=0;s<Themes.GetLength(0);s++){SelectStyle(s);if(styleIndex!=s)throw new Exception("Theme");}
            SelectStyle(0);
            return "10s idle and after actions, outline and input reset, pin, unpin, quit timeout, opacity limits and reopen passed.";
        }
    }
    internal static class Program {
        [STAThread]
        public static int Main(string[] args) {
            if(args.Length==1 && args[0]=="--owned-test"){Thread.Sleep(10000);return 0;}
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            if(args.Length==2 && args[0]=="--test") {
                try { Tests(args[1]); return 0; }
                catch(Exception ex) {File.WriteAllText(Path.Combine(args[1],"failed.txt"),ex.ToString());return 1;}
            }
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ReyQuickMenu.Show.1",out first)) {
                if(!first) {if(!args.Contains("--tray"))signal.Set();return 0;}
                var window=new Palette();
                var wait=ThreadPool.RegisterWaitForSingleObject(signal,(o,timeout)=>app.Dispatcher.BeginInvoke(new Action(()=>window.Open())),null,-1,false);
                using(var icon=Icon.ExtractAssociatedIcon(F.Application.ExecutablePath))
                using(var tray=new F.NotifyIcon {Icon=icon,Text="Quick Menu  ·  Press Menu",Visible=true})
                using(var menu=new F.ContextMenuStrip()) {
                    menu.Items.Add("Open Quick Menu",null,delegate {window.Open();});
                    menu.Items.Add("Preferences",null,delegate {window.Open(true);});
                    menu.Items.Add(new F.ToolStripSeparator());
                    menu.Items.Add("Exit and release Menu",null,delegate {app.Shutdown();});
                    tray.ContextMenuStrip=menu;
                    tray.MouseClick+=delegate(object o,F.MouseEventArgs e){if(e.Button==F.MouseButtons.Left)window.Open();};
                    app.Exit+=delegate {wait.Unregister(null);tray.Visible=false;window.Quit();};
                    app.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e) {
                        e.Handled=true;
                        tray.ShowBalloonTip(3500,"Quick Menu","That action could not finish. Reopen Quick Menu.",F.ToolTipIcon.Warning);
                    };
                    if(!args.Contains("--tray")) window.Open();
                    if(!window.Registered) tray.ShowBalloonTip(5000,"Quick Menu","Menu key unavailable. Check Preferences.",F.ToolTipIcon.Warning);
                    return app.Run();
                }
            }
        }
        static void Assert(bool b,string text) {if(!b)throw new Exception(text);}
        internal static void Save(Palette p,string filename) {
            var ui=(FrameworkElement)p.Content;ui.Width=p.Width;
            ui.InvalidateMeasure();
            ui.Measure(new System.Windows.Size(p.Width,double.PositiveInfinity));
            ui.Arrange(new Rect(0,0,p.Width,ui.DesiredSize.Height));ui.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)p.Width,(int)Math.Ceiling(ui.ActualHeight),96,96,PixelFormats.Pbgra32);
            bmp.Render(ui);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
            using(var file=File.Create(filename))enc.Save(file);
        }
        static void Tests(string path) {
            var portions=Palette.Portions(new[]{3.5,13.3,8.5,6.7,-1.0});
            Assert(Math.Abs(portions.Sum()-100)<.0001 && Math.Abs(portions.Last()-68)<.0001 && portions[4]==0,"Share of used RAM");
            portions=Palette.Portions(new[]{82.0,48.0});
            Assert(Math.Abs(portions.Sum()-100)<.0001 && portions.Last()<.0001,"Sample skew");
            Assert(DirectSlider.At(-5,300,0,100,1)==0 && DirectSlider.At(150,300,0,100,1)==50 &&
                DirectSlider.At(380,300,0,100,1)==100 && DirectSlider.At(150,300,50,100,5)==75,"Drag bounds");
            var crop=FramePicker.Area(new System.Drawing.Point(24,19),new System.Drawing.Point(-2,5),new System.Drawing.Size(20,20));
            Assert(crop==new Rectangle(0,5,20,14),"Reverse area and clipping");
            var shots=new ShotOptions{Folder=path};
            shots.Toggle(true);Assert(shots.Save&&!shots.Copy,"Save only");
            shots.Toggle(false);Assert(!shots.Save&&shots.Copy,"Clipboard only");
            shots.Toggle(false);Assert(shots.Save&&shots.Copy,"Both destinations");
            using(var sourceImage=new Bitmap(20,20)){
                sourceImage.SetPixel(3,6,System.Drawing.Color.Blue);
                using(var piece=sourceImage.Clone(crop,System.Drawing.Imaging.PixelFormat.Format24bppRgb)){
                    var file=shots.SaveImage(piece);
                    try{
                        using(var read=new Bitmap(file))Assert(read.Width==20 && read.Height==14 && read.GetPixel(3,1).B==255,"Screenshot PNG");
                        var data=new F.DataObject();data.SetImage(piece);Assert(data.ContainsImage(),"Clipboard image format");
                    }finally{File.Delete(file);}
                }
            }
            using(var ico=Icon.ExtractAssociatedIcon(F.Application.ExecutablePath))
                Assert(ico!=null && ico.Width>0,"icon");
            var displays=Displays.List();
            if(displays.Count>1) {
                var plan=Displays.Plan(displays,displays[1]);
                Assert(plan[1].Primary,"wrong main");
                Assert(Displays.Same(Displays.Plan(plan,plan[0]),displays,true),"round trip");
                Assert(Displays.Same(plan,displays,false),"mode preservation");
            }
            int s=Process.GetCurrentProcess().SessionId;
            Assert(Desktop.Matches(Client.ChatGPT,"ChatGPT",@"C:\App\ChatGPT.exe",s),"ChatGPT");
            Assert(!Desktop.Matches(Client.ChatGPT,"Codex",@"C:\App\Codex.exe",s),"Codex");
            Assert(!Desktop.Matches(Client.ChatGPT,"chrome",@"C:\App\chrome.exe",s),"Chrome");
            Assert(Desktop.Matches(Client.Ubisoft,"upc",@"C:\Ubisoft\Ubisoft Game Launcher\upc.exe",s),"upc");
            Assert(!Desktop.Matches(Client.Ubisoft,"upc",@"C:\Other\upc.exe",s),"unrelated upc");
            Assert(!Desktop.Matches(Client.Ubisoft,"UplayService",@"C:\Ubisoft\UplayService.exe",s),"service");
            Assert(!Desktop.Matches(Client.Ubisoft,"RainbowSix",@"C:\Ubisoft\RainbowSix.exe",s),"game");
            Assert(!Desktop.Matches(Client.ChatGPT,"ChatGPT",@"C:\App\ChatGPT.exe",s+1),"wrong session");
            string discord=Path.Combine(Desktop.Local,@"Discord\app-1.0.9273\Discord.exe");
            Assert(Desktop.Matches(Client.Discord,"Discord",discord,s),"Discord");
            Assert(!Desktop.Matches(Client.Discord,"Discord",@"D:\unrelated\Discord.exe",s),"unrelated Discord");
            Assert(!Desktop.Matches(Client.Discord,"Discord",discord,s+1),"Discord session");
            Assert(Desktop.Matches(Client.Steam,"steam",Desktop.SteamPath,s),"Steam");
            Assert(!Desktop.Matches(Client.Steam,"steam",@"C:\other\steam.exe",s),"other Steam");
            Assert(!Desktop.Matches(Client.Steam,"steamservice",@"C:\Program Files (x86)\Steam\SteamService.exe",s),"Steam service");
            Assert(!Desktop.Matches(Client.Steam,"game",@"C:\Program Files (x86)\Steam\steamapps\common\game.exe",s),"Steam game");
            Assert(Master.Inspect(0)==null && Master.Inspect(4)==null && Master.Inspect((uint)Process.GetCurrentProcess().Id)==null,"Master excluded targets");
            var owned=new System.Collections.Generic.List<Target>();
            for(uint i=0;i<4;i++)owned.Add(new Target{Pid=i+10});
            var burst=new Burst(owned,0);
            for(int i=0;i<4;i++)Assert(burst.Next(100*i)==owned[i],"Alt-F4 sequence");
            Assert(burst.Next(480)==null,"Alt-F4 limit");
            // This isolated child has no window or hotkeys. Never operate on the real foreground in tests.
            string childPath=Path.Combine(path,"Owned-"+Guid.NewGuid().ToString("N")+".exe");
            File.Copy(F.Application.ExecutablePath,childPath,false);
            try {
                using(var child=Process.Start(new ProcessStartInfo(childPath,"--owned-test"){UseShellExecute=false,CreateNoWindow=true})) {
                    try {
                        var target=Master.Inspect((uint)child.Id);Assert(target!=null,"Owned process verification");
                        var wrong=new Target{Pid=target.Pid,Created=target.Created+1,Name=target.Name};
                        Assert(!Master.Kill(wrong) && !child.HasExited,"Mismatched identity protection");
                        Assert(Master.Kill(target) && child.WaitForExit(2000),"Owned Alt-F4 target");
                    }finally{if(!child.HasExited){child.Kill();child.WaitForExit(2000);}}
                }
            }finally{File.Delete(childPath);}
            var pkt=System.Text.Encoding.UTF8.GetBytes("{\"path\":\"/battery/dev1/state\",\"payload\":{\"deviceId\":\"dev1\",\"percentage\":75,\"charging\":true}}");
            var device=new Power.Device{id="dev1",deviceModel="pro_x_2_wireless_mouse"};
            var levels=new Power();levels.Update(device,Power.Decode(pkt,pkt.Length).payload);
            Assert(levels.Mouse==75 && levels.MouseCharging && levels.Headset==null,"mouse percentage");
            device.deviceModel="pro_71_gaming_wireless_headset";
            levels.Update(device,new Power.Payload{percentage=140});Assert(levels.Headset==null,"invalid percentage");
            levels.Update(device,new Power.Payload{percentage=53});Assert(levels.Headset==53,"headset percentage");
            foreach(Client app in Enum.GetValues(typeof(Client))) {
                try {
                    var cmd=Launcher.Command(app);
                    Assert(!String.IsNullOrWhiteSpace(cmd.FileName),"launch path");
                    File.WriteAllText(Path.Combine(path,app+"-Launch.txt"),cmd.FileName+" "+cmd.Arguments);
                }catch(InvalidOperationException){File.WriteAllText(Path.Combine(path,app+"-Launch.txt"),"Unavailable");}
            }
            Assert(Audio.Level.Number(Audio.Level.Scalar(36))==36 && Audio.Level.Scalar(-5)==0 && Audio.Level.Scalar(130)==1,"volume bounds");
            Assert(Metrics.Share(5,20)==25 && Metrics.Share(0,0)==0 && Metrics.Share(125,120)==100,"metric ratio");
            var source=new System.Collections.Generic.Dictionary<string,GpuSample.Engine>();
            GpuSample.Add(source,"pid_120_luid_0x0_0x1_phys_0_eng_0_engtype_3D",20);
            GpuSample.Add(source,"pid_121_luid_0x0_0x1_phys_0_eng_0_engtype_3D",10);
            GpuSample.Add(source,"pid_122_luid_0x0_0x1_phys_0_eng_0_engtype_3D",10);
            GpuSample.Add(source,"pid_122_luid_0x0_0x1_phys_0_eng_1_engtype_Copy",25);
            var synthetic=new Sample();
            Assert(GpuSample.Assign(synthetic,new System.Collections.Generic.Dictionary<int,string>{{120,"Steam"},{121,"Discord"},{122,"Steam"}},source.Values)&&synthetic.Load[2]==40 && synthetic.Engine=="3D" && synthetic.Row("Steam").Share[2]==75 && synthetic.Row("Discord").Share[2]==25,"GPU total and app shares");
            var p=new Palette(true);
            using(var meter=new Metrics()) {
                meter.Read();Thread.Sleep(520);var measured=meter.Read();
                Assert(measured.Load[0]>=0 && measured.Load[0]<=100 && measured.RamTotal>0 && measured.Load[1]>0 && measured.Load[1]<=100,"CPU and memory readings");
                File.WriteAllText(Path.Combine(path,"readings.txt"),"CPU, RAM, GPU   "+String.Join(" / ",measured.Load.Select(v=>v<0?"unavailable":v.ToString("0.0")+"%"))+" "+measured.Engine);
            }
            var timeoutReport=p.CheckTimeouts();
            p.Home(); Save(p,Path.Combine(path,"Menu.png"));
            p.ConfirmQuit(Client.Ubisoft); Save(p,Path.Combine(path,"Confirm.png"));
            p.ConfirmQuit(Client.ChatGPT); Save(p,Path.Combine(path,"Chat.png"));
            p.Settings();Save(p,Path.Combine(path,"Settings.png"));
            p.ConfirmQuit(Client.Discord);Save(p,Path.Combine(path,"Discord.png"));
            p.ConfirmQuit(Client.Steam);Save(p,Path.Combine(path,"Steam.png"));
            p.TestExtras(path);p.MixerPage();Save(p,Path.Combine(path,"Mixer.png"));p.TestDashboard(path);p.Quit();
            File.WriteAllText(Path.Combine(path,"passed.txt"),"Display translation, process filtering and menu renders passed."+Environment.NewLine+timeoutReport+Environment.NewLine+"Double-click recognition, style presets, independent opacity, simulated mixer levels and mute, total gauges, app icons, pointer alignment, Master Alt-F4 owned child, identity checks, exclusions, burst limit and battery parsing passed."+Environment.NewLine+"Compact panels, metric selection, proportional attribution, drag bounds, app paging and matching, crop, PNG, image format and destination toggles passed.");
        }
    }
}
