using System;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using F=System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Quick Menu")]
[assembly: System.Reflection.AssemblyDescription("Local keyboard menu for Windows")]
[assembly: System.Reflection.AssemblyVersion("2.4.5.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("2.4.5+Live.117")]
namespace QuickMenu {
    // Test hosts opt in before creating any windows. Normal launches keep the original profile.
    internal static class AppData {
        static string testFolder;
        internal static bool Isolated {get{return testFolder!=null;}}
        internal static bool TestMenuKey {get;set;}
        internal static string Folder {get{return testFolder??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuickMenu");}}
        internal static void UseTestFolder(string path) {
            if(Isolated || !Path.IsPathRooted(path) || !Directory.Exists(path))throw new InvalidOperationException("An isolated directory is required.");
            testFolder=Path.GetFullPath(path);
        }
        internal static string Signal {get{return @"Local\ReyQuickMenu.Show.1"+(Isolated?".Test."+Path.GetFileName(testFolder):"");}}
    }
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
            if(FrameMonitor.Parse("FPS 143.700")!=144 || FrameMonitor.Parse("FPS 60.000")!=60 ||
                FrameMonitor.Parse("IDLE")!=-1 || FrameMonitor.Parse("FPS 0")!=-1 ||
                FrameMonitor.Parse("FPS -1")!=-1 || FrameMonitor.Parse("FPS NaN")!=-1 ||
                FrameMonitor.Parse("ERROR Initialize 1")!=-1)throw new Exception("Frame rate protocol");
            Dismiss();example=true;pinned=false;
            try {
                recent=new Sample{Load=new[]{24.0,46.0,32.0},Engine="3D",RamTotal=34200000000,RamUsed=15732000000};
                recent.GpuShares=true;
                recent.Row("Ubisoft").Share=new[]{2.1,3.5,0};
                recent.Row("ChatGPT").Share=new[]{11.2,13.3,6};
                recent.Row("Discord").Share=new[]{8.4,8.5,1.4};
                recent.Row("Steam").Share=new[]{4.6,6.7,1};
                styleIndex=SystemStyle;ApplyOpacity(100,false);ApplyButtonOpacity(100,false);
                category=Category.System;sections.Add(Category.QuickActions);Home();timerDot.Update(.74,B(Mint));Program.Save(this,Path.Combine(path,"Example.png"));
                bool originalLight=lightMode;
                lightMode=true;Home();Program.Save(this,Path.Combine(path,"Light.png"));
                lightMode=false;Home();Program.Save(this,Path.Combine(path,"Dark.png"));
                Program.SavePair(this,path);
                lightMode=originalLight;Settings();Program.Save(this,Path.Combine(path,"Preferences.png"));
                category=Category.System;sections.Add(Category.QuickActions);Home();Program.Save(this,Path.Combine(path,"System.png"));
                if(bank==null || faders.Count!=1 || !faders.ContainsKey("@") || gauges!=null || appButtons.Count!=0)throw new Exception("System controls");
                CheckFullMenu("System tab");
                faders["@"].Slider.Value=43;
                if(bank.Rows["@"].Percent!=43 || faders["@"].Percent.Text!="43%")throw new Exception("Master fader");
                faders["@"].Slider.Value=72;
                category=Category.Performance;Home();Program.Save(this,Path.Combine(path,"ExamplePerformance.png"));
                if(faders.Count!=0 || bank!=null || gauges==null || fpsTile!=null || appButtons.Count!=0 || gauges[0].Number.Text!="24%")throw new Exception("Performance controls");
                category=Category.Shortcuts;Home();Program.Save(this,Path.Combine(path,"Apps.png"));
                if(faders.Count!=0 || gauges!=null)throw new Exception("Apps controls");
                if(appButtons.Count!=4 || appShares.Count!=4 || batteryBox.Children.Count!=2)throw new Exception("Dashboard percentages");
                CheckFullMenu("dashboard");
                Action<string,double> checkTotalBands=delegate(string metric,double unused){
                    if(bands.Count!=appShares.Count+2 || Math.Abs(bands.Last().Width.Value-unused)>.001 ||
                        Math.Abs(bands.Sum(b=>b.Width.Value)-100)>.001)throw new Exception(metric+" total usage bands");
                };
                ToggleUsageView();
                if(shareTitle.Text!="RAM total" || appShares[Client.ChatGPT].Text!="6.1%")throw new Exception("RAM total");
                checkTotalBands("RAM",54);
                SelectMetric(0);
                if(shareTitle.Text!="CPU total" || appShares[Client.ChatGPT].Text!="2.7%")throw new Exception("CPU total");
                checkTotalBands("CPU",76);
                recent.GpuShares=false;SelectMetric(2);
                if(shareTitle.Text!="GPU total" || appShares.Values.Any(label=>label.Text!="\u2013"))throw new Exception("Unavailable GPU attribution in total view");
                checkTotalBands("GPU",68);
                recent.GpuShares=true;SelectMetric(1);ToggleUsageView();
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
                        if(!mini.pinned || mini.dismissTimer.IsEnabled || mini.surface.ActualHeight>(mode==Compact.Metrics?255:210) ||
                            mini.appButtons.Count!=4 || mini.appShares.Count!=4 || (mode==Compact.Metrics)!=(mini.gauges!=null))
                            throw new Exception("Compact "+mode);
                        if(mode==Compact.Metrics){
                            double expanded=mini.surface.ActualHeight;
                            mini.ToggleMetricApps();
                            Program.Save(mini,Path.Combine(path,"MetricsOnly.png"));
                            if(mini.surface.ActualHeight>=expanded || mini.appButtons.Count!=0 || mini.gauges==null ||
                                mini.fpsTile==null || mini.usageBar!=null)throw new Exception("Metrics only");
                            mini.ToggleMetricApps();
                            if(mini.appButtons.Count!=4 || mini.fpsTile==null || mini.usageBar==null)
                                throw new Exception("Metrics shortcuts restore");
                        }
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
                category=Category.Shortcuts;Home();Program.Save(this,Path.Combine(path,"Shortcuts.png"));
                if(appButtons.Count!=4 || appShares.Count!=4)throw new Exception("Shortcuts controls");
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
                category=Category.Shortcuts;Home();Program.Save(this,Path.Combine(path,"ExtraApps.png"));
                if(appButtons.Count!=4)throw new Exception("Four running apps and a vacancy");
                exampleClients=31;Home();
                if(appButtons.Count!=5 || !appButtons.ContainsKey(extra))throw new Exception("Five running shortcut slots");
                var sixth=Catalog.Order[5];exampleClients=63;Home();
                if(appButtons.Count!=5 || appButtons.ContainsKey(sixth))throw new Exception("Running shortcut priority");
                if(!priority.Move(sixth,-5))throw new Exception("Raise extra shortcut");
                Home();if(appButtons.Count!=5 || !appButtons.ContainsKey(sixth) || appButtons.ContainsKey(extra))throw new Exception("Changed running priority");
                exampleClients=3;Home();Program.Save(this,Path.Combine(path,"PinSlots.png"));
                if(appButtons.Count!=2 || !priority.TogglePin(extra))throw new Exception("Pin unused slot");
                Home();if(appButtons.Count!=3 || !appButtons.ContainsKey(extra))throw new Exception("Pinned fallback slot");
                exampleClients=15;priority=new AppPriority();
                Catalog.Remove(extra);
                if(Catalog.PathFor(extra)!=@"C:\Apps\ExampleTool1.exe")throw new Exception("App reindex");
                while(Catalog.Order.Count>4)Catalog.Remove(Catalog.Order.Last());
            } finally {Dismiss();example=false;}
        }
        static void PumpFor(int milliseconds) {
            var frame=new DispatcherFrame();
            var end=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(milliseconds)};
            end.Tick+=delegate {end.Stop();frame.Continue=false;};
            end.Start();Dispatcher.PushFrame(frame);
        }
        internal void TestExtras(string path) {
            if(PreviewSeconds(14999)!=1 || PreviewSeconds(15000)!=0 || PreviewSeconds(21000)!=0)throw new Exception("Display deadline");
            var screens=new System.Collections.Generic.List<MonitorInfo>{
                new MonitorInfo{Id="A",W=1920,H=1080,Hz=60},new MonitorInfo{Id="B",X=1920,W=1920,H=1080,Hz=120}};
            var plan=Displays.Plan(screens,screens[1]);
            var changed=Displays.Plan(screens,screens[1]);changed[1].Y=100;
            if(PlanRestore(screens,screens,plan)!=RestorePlan.AlreadyRestored ||
               PlanRestore(plan,screens,plan)!=RestorePlan.RevertPreview || PlanRestore(changed,screens,plan)!=RestorePlan.ChangedElsewhere)
               throw new Exception("Display rollback guards");
            category=Category.Performance;Home();Program.Save(this,Path.Combine(path,"Performance.png"));
            category=Category.System;sections.Add(Category.QuickActions);Home();ChangePin();Program.Save(this,Path.Combine(path,"Pinned.png"));
            CheckFullMenu("pinned view");
        }
        void CheckFullMenu(string name) {
            if(surface.ActualHeight+1<body.ActualHeight+VerticalInsets || viewport.ScrollableHeight>1 ||
               footerPreferences==null || footerPreferences.ActualHeight<27 ||
               footerPreferences.TranslatePoint(new System.Windows.Point(0,footerPreferences.ActualHeight),surface).Y>
                    surface.ActualHeight-surface.Padding.Bottom)
                throw new Exception("Clipped "+name);
        }
        internal string CheckTimeouts() {
            if(!testing)throw new InvalidOperationException();
            Home();
            if(!dismissTimer.IsEnabled || !dotTick.IsEnabled || limitMs!=10000)throw new Exception("Idle timeout missing");
            if(pinButton==null || timerDot==null || pinButton.Content!=timerDot || timerDot.Pinned ||
                pinButton.Width!=20 || pinButton.Height!=20 || timerDot.Width!=16 || timerDot.Height!=16 ||
                AutomationProperties.GetName(pinButton)!="Pin menu (P)")
                throw new Exception("The 16-unit countdown ring needs a 20-unit click target");
            if(TimerShade(TimerStage(.30))!=TimerShade(TimerStage(.10)))
                throw new Exception("Warning and critical countdown colors must match");
            int before=version;
            PumpFor(650);
            if(!(timerDot.Fraction>0 && timerDot.Fraction<1))throw new Exception("Countdown dot did not advance");
            PauseForMotion();
            long frozen=ElapsedIdleMs;
            PumpFor(70);PauseForMotion();PumpFor(55);
            if(inactivity.IsRunning || ElapsedIdleMs!=frozen || frozen<500 || dotTick.IsEnabled)
                throw new Exception("Movement must pause the current countdown without topping it up");
            PumpFor(MotionQuietMs+100);
            if(!inactivity.IsRunning || ElapsedIdleMs<=frozen || !dotTick.IsEnabled)
                throw new Exception("Countdown failed to resume after movement");
            elapsedOffset=8000;PauseForMotion();
            if(ElapsedIdleMs!=5500 || Math.Abs(timerDot.Fraction-.45)>.00001 || inactivity.IsRunning)
                throw new Exception("Motion in red should leave exactly 4.5 seconds");
            PauseForMotion();
            if(ElapsedIdleMs!=5500 || AfterPointerMove(.37,10)!=.37 || Math.Abs(AfterPointerMove(.35,20)-.4)>.000001 ||
                AfterPointerMove(.1,1)!=1)throw new Exception("Pointer motion threshold or duration clamping");
            Done("First action");
            if(version==before || limitMs!=10000)throw new Exception("Ten seconds after actions");
            PumpFor(480);RestartTimeout();int active=version;
            if(Remaining(limitMs,5000)!=.5 || Remaining(limitMs,11000)!=0)throw new Exception("Countdown math");
            PumpFor(9550);
            if(active!=version)throw new Exception("Closed too early");
            PumpFor(900);
            if(active==version || dismissTimer.IsEnabled || dotTick.IsEnabled)throw new Exception("Ten second close");
            Done("Another action");
            Settings();
            if(dismissTimer.IsEnabled || inactivity.IsRunning)throw new Exception("Settings timer leaked");
            ConfirmQuit(Client.Ubisoft);
            if(category!=Category.Shortcuts || !askingQuit || !dismissTimer.IsEnabled || limitMs!=10000)throw new Exception("Unsafe confirmation timeout");
            Dismiss();Home();
            if(!dismissTimer.IsEnabled || limitMs!=10000)throw new Exception("Reopen failed");
            Dismiss();
            if(dismissTimer.IsEnabled) throw new Exception("Hidden timer still active");
            Home();
            pinButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!pinned || !timerDot.Pinned || dotTick.IsEnabled || dismissTimer.IsEnabled || inactivity.IsRunning ||
                AutomationProperties.GetName(pinButton)!="Unpin menu (P)")throw new Exception("Dot click did not suspend dismissal");
            Done("Pinned");RestartTimeout();
            if(!pinned || !timerDot.Pinned || dotTick.IsEnabled || dismissTimer.IsEnabled)throw new Exception("Pin lost on refresh");
            int at=version;OnLostFocus();AutomaticHide();
            if(at!=version)throw new Exception("Pin lost on blur");
            ConfirmQuit(Client.Discord);AutomaticHide();
            if(!pinned || !home || askingQuit || dismissTimer.IsEnabled)throw new Exception("Pinned quit timeout");
            pinButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(pinned || timerDot.Pinned || !dismissTimer.IsEnabled || !dotTick.IsEnabled || !inactivity.IsRunning ||
                limitMs!=10000 || timerDot.Fraction<.99 || AutomationProperties.GetName(pinButton)!="Pin menu (P)")
                throw new Exception("Unpin did not restart the countdown dot and timeout");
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
            SelectStyle(SystemStyle);
            category=Category.System;
            return "10s idle and after actions, countdown dot and input reset, pin and unpin by click, quit timeout, opacity limits and reopen passed.";
        }
    }
    internal static class Program {
        [STAThread]
        public static int Main(string[] args) {
            if(args.Length==1 && args[0]=="--owned-test"){Thread.Sleep(10000);return 0;}
            if(args.Length==2 && args[0]=="--test")return RunTests(args[1]);
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,AppData.Signal,out first)) {
                if(!first) {if(!args.Contains("--tray"))signal.Set();return 0;}
                return RunOwner(args,signal);
            }
        }
        // Keep WPF out of the entry point so a second launch only opens the event.
        static Application NewApp() {
            return new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        }
        static int RunTests(string folder) {
            NewApp();
            try {
                string path=Path.GetFullPath(folder);
                Directory.CreateDirectory(path);AppData.UseTestFolder(path);
                Tests(path);return 0;
            }
            catch(Exception ex) {File.WriteAllText(Path.Combine(folder,"failed.txt"),ex.ToString());return 1;}
        }
        static int RunOwner(string[] args,EventWaitHandle signal) {
            var app=NewApp();
            var window=new Palette();
            var wait=ThreadPool.RegisterWaitForSingleObject(signal,(o,timeout)=>app.Dispatcher.BeginInvoke(new Action(()=>window.Open())),null,-1,false);
            using(var icon=Icon.ExtractAssociatedIcon(F.Application.ExecutablePath))
            using(var tray=new F.NotifyIcon {Icon=icon,Text="Quick Menu",Visible=true})
            using(var menu=new F.ContextMenuStrip()) {
                menu.Items.Add("Open Quick Menu",null,delegate {window.Open();});
                menu.Items.Add("Preferences",null,delegate {window.Open(true);});
                menu.Items.Add(new F.ToolStripSeparator());
                menu.Items.Add("Exit and release Menu",null,delegate {app.Shutdown();});
                TrayStyle.Apply(menu);
                tray.ContextMenuStrip=menu;
                tray.MouseClick+=delegate(object o,F.MouseEventArgs e){if(e.Button==F.MouseButtons.Left)window.Open();};
                app.Exit+=delegate {wait.Unregister(null);tray.Visible=false;window.Quit();};
                app.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e) {
                    e.Handled=true;
                    tray.ShowBalloonTip(3500,"Quick Menu","That action could not finish. Reopen Quick Menu.",F.ToolTipIcon.Warning);
                };
                if(!args.Contains("--tray")) window.Open();
                if(!window.Registered && !AppData.Isolated)tray.ShowBalloonTip(5000,"Quick Menu","Menu key unavailable. Click the tray icon to open Quick Menu.",F.ToolTipIcon.Warning);
                return app.Run();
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
        // Compose the exact light/dark test renders on a transparent canvas for visual comparisons.
        internal static void SavePair(Palette p,string path) {
            var visual=new DrawingVisual();
            int width=(int)p.Width, height=(int)Math.Ceiling(((FrameworkElement)p.Content).ActualHeight);
            using(var dc=visual.RenderOpen()) {
                int left=0;
                foreach(var mode in new[]{"Dark","Light"}) {
                    using(var file=File.OpenRead(Path.Combine(path,mode+".png"))){
                        var frame=BitmapFrame.Create(file,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                        Assert(frame.PixelWidth==width && frame.PixelHeight==height,"Theme layout mismatch");
                        dc.DrawImage(frame,new Rect(left,0,width,height));
                    }
                    left+=width+20;
                }
            }
            var bitmap=new RenderTargetBitmap(2*width+20,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(Path.Combine(path,"QuickMenu-Windows-11.png")))png.Save(file);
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
            // The OS lists displays by name. The primary can be any index.
            // Exercise every destination in memory, including negative origins.
            var stacked=new System.Collections.Generic.List<MonitorInfo>{
                new MonitorInfo{Id="A",X=-810,Y=1440,W=5120,H=1440,Hz=120},
                new MonitorInfo{Id="B",X=0,Y=0,W=3440,H=1440,Hz=180},
                new MonitorInfo{Id="C",X=-1920,Y=0,W=1920,H=1080,Hz=60}
            };
            foreach(var displays in new[]{Displays.List(),stacked}) {
                if(displays.Count<2)continue;
                int original=displays.FindIndex(m=>m.Primary);
                Assert(original>=0,"missing primary");
                for(int destination=0;destination<displays.Count;destination++){
                    var plan=Displays.Plan(displays,displays[destination]);
                    Assert(plan[destination].Primary,"wrong main");
                    Assert(Displays.Same(Displays.Plan(plan,plan[original]),displays,true),"round trip");
                    Assert(Displays.Same(plan,displays,false),"mode preservation");
                }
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
                    // Do not export local paths or command-line arguments.
                }catch(InvalidOperationException){ /* optional client is not installed */ }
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
            File.WriteAllText(Path.Combine(path,"passed.txt"),"Display translation, rollback guards, deadline, process filtering and menu renders passed."+Environment.NewLine+timeoutReport+Environment.NewLine+"Double-click recognition, style presets, independent opacity, simulated mixer levels and mute, total gauges, app icons, pointer alignment, Master Alt-F4 owned child, identity checks, exclusions, burst limit and battery parsing passed."+Environment.NewLine+"Compact panels, metric selection, proportional attribution, drag bounds, five-slot app priority and matching, crop, PNG, image format and destination toggles passed.");
        }
    }
}
