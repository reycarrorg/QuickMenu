using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using F=System.Windows.Forms;

namespace QuickMenu {
    internal partial class Palette : Window {
        readonly StackPanel body=new StackPanel();
        readonly Border surface;
        readonly DispatcherTimer timer=new DispatcherTimer();
        const int IdleMs=10000, GraceMs=IdleMs;
        readonly DispatcherTimer dismissTimer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch inactivity=new Stopwatch();
        int limitMs;
        bool timedPage;
        System.Drawing.Point lastPointer;
        readonly IntPtr handle;
        readonly HwndSource source;
        bool registered,home,busy,building,closing;
        Layout pending;
        List<MonitorInfo> expected,original;
        int version;
        string error;
        F.Screen monitor;
        System.Drawing.Point anchor;
        readonly bool testing;
        internal bool Registered {get{return registered;}}
        internal Palette(bool test=false,Compact view=Compact.Full,Palette parent=null) {
            testing=test;compact=view;mainMenu=parent;pinned=view!=Compact.Full;
            Title="Quick Menu";
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;Topmost=true;
            AllowsTransparency=true; Background=Brushes.Transparent;ShowInTaskbar=false;
            SizeToContent=SizeToContent.Height;Width=556;
            FontFamily=new FontFamily("Segoe UI"); UseLayoutRounding=true; SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            var contents=new Grid();contents.Children.Add(body);contents.Children.Add(quitLayer);
            quitLayer.Margin=new Thickness(-16,-12,-16,-12);
            InitPrompt();
            surface=new Border {Background=B(Panel),BorderBrush=B("#3A4550"),BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(19),Padding=new Thickness(19,16,19,15),Child=contents};
            var root=new Grid();root.Children.Add(surface);root.Children.Add(outline);Content=root;InitInteraction();
            if(!testing && compact==Compact.Full){Catalog.Load();shots.Load();}
            handle=new WindowInteropHelper(this).EnsureHandle();
            source=HwndSource.FromHwnd(handle);
            if(!testing && compact==Compact.Full) {source.AddHook(WndProc); Bind(true);Master.Initialize(HandleMaster);}
            InitializeControls();ApplySurface();
            volumeTick.Tick+=delegate{TickAudio();};
            PreviewMouseMove+=delegate(object o,MouseEventArgs e){ContinueDrag(e);};
            PreviewMouseLeftButtonUp+=delegate {dragTarget=null;};
            Deactivated+=delegate { OnLostFocus(); };
            dismissTimer.Tick+=OnTimeout;
            PreviewMouseMove+=delegate {
                // Ignore layout-only WPF mouse events and tiny pointer jitter.
                var p=F.Cursor.Position;
                if(Math.Abs(p.X-lastPointer.X)>2 || Math.Abs(p.Y-lastPointer.Y)>2) RestartTimeout();
            };
            PreviewMouseDown+=delegate {RestartTimeout();};
            PreviewMouseUp+=delegate {RestartTimeout();};
            PreviewMouseWheel+=delegate {RestartTimeout();};
            PreviewTouchDown+=delegate {RestartTimeout();};
            PreviewKeyDown+=KeyPressed;
            Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e) {
                if(!closing) {e.Cancel=true; Dismiss();}
            };
            timer.Interval=TimeSpan.FromSeconds(1);
        }
        void StopTimeout() {
            dismissTimer.Stop();outlineTick.Stop();outline.Update(0,null);
            inactivity.Reset();
        }
        void RestartTimeout(int ms=IdleMs) {
            if(!timedPage || (pinned && !askingQuit) || dragging || Mouse.Captured is DirectSlider || pending!=null || busy || closing || (!IsVisible && !testing)) return;
            lastPointer=F.Cursor.Position;
            limitMs=ms;
            inactivity.Restart();
            if(!outlineTick.IsEnabled){ShowTime();outlineTick.Start();}
            // Normal pointer input only extends the deadline. Avoid restarting a
            // native timer on every high-rate mouse event.
            if(!dismissTimer.IsEnabled || ms<IdleMs) {
                dismissTimer.Stop();
                dismissTimer.Interval=TimeSpan.FromMilliseconds(ms);
                dismissTimer.Start();
            }
        }
        void OnTimeout(object sender,EventArgs e) {
            dismissTimer.Stop();
            if(!inactivity.IsRunning || !timedPage || busy || pending!=null || closing || (!IsVisible && !testing)) return;
            long remaining=limitMs-inactivity.ElapsedMilliseconds;
            if(remaining>0) {
                dismissTimer.Interval=TimeSpan.FromMilliseconds(remaining);
                dismissTimer.Start();
                return;
            }
            if(!testing && (Mouse.Captured!=null || Keyboard.IsKeyDown(Key.Space))) {
                RestartTimeout();
                return;
            }
            AutomaticHide();
        }
        internal bool Bind(bool on) {
            if(on && !registered) registered=Desktop.RegisterHotKey(handle,0x524d,0x4000,0x5d);
            else if(!on && registered && Desktop.UnregisterHotKey(handle,0x524d)) registered=false;
            return on==registered;
        }
        IntPtr WndProc(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled) {
            if(msg==0x312 && w.ToInt32()==0x524d) {
                handled=true;
                if(!busy) Run(Toggle);
            }
            if(msg==0x7b) handled=true;
            return IntPtr.Zero;
        }
        void HandleMaster() {
            if(closing || Master.Read()!=Master.State.On)return;
            if(Master.OwnWindowActive()){
                Master.ResetBurst();
                var target=widget!=null && widget.IsActive?widget:this;
                if(target.askingQuit)target.CancelPrompt();else target.Dismiss();
            }
            else Master.Press();
        }
        internal void Quit() {
            StopTimeout();
            StopMeters();ClearDashboard();
            live.Stop();
            if(saveOpacity.IsEnabled)SaveOpacity();
            if(pending!=null) Undo();
            if(widget!=null){widget.Quit();widget=null;}
            if(!testing && compact==Compact.Full)Master.Shutdown();Bind(false);closing=true;Close();
        }
        internal void Run(Action action) {
            if(busy || action==null) return;
            try {action();} catch(Exception ex) {Failure(ex);}
        }
        void Failure(Exception ex) {
            busy=false;
            if(pending!=null) {Undo();return;}
            error=ex is UnauthorizedAccessException || ex is System.Security.SecurityException ?
                "Windows blocked that action." : ex.Message;
            if(!IsVisible) Open(false); else Home();
        }
        void Start(bool first=false,bool timed=true) {
            ClearPrompt();ClearDashboard();
            live.Stop();pinButton=null;askingQuit=false;onPreferences=false;opacityText=null;opacitySlider=null;
            buttonPercent=null;buttonSlider=null;retryAppearance=null;
            StopTimeout();timedPage=timed;
            version++;home=first;body.Children.Clear();
            if(error!=null) {
                string msg=error;error=null;
                Paragraph(msg,Rose);
            }
        }
        void Finish() {
            RestartTimeout();
            DashboardReady();
            // A page swap can invalidate just the inner stack before the next WPF layout pass.
            body.InvalidateMeasure();
            surface.InvalidateMeasure();
            if(monitor==null || testing) return;
            if(pinned && home)live.Start();
            surface.Measure(new Size(Width,double.PositiveInfinity));
            var a=monitor.WorkingArea;
            var scale=source.CompositionTarget.TransformToDevice;
            double w=Width*scale.M11,h=surface.DesiredSize.Height*scale.M22;
            double x=Math.Max(a.Left+10,Math.Min(a.Right-w-10,parked.HasValue?parked.Value.X:anchor.X-w/2));
            double y=Math.Max(a.Top+10,Math.Min(a.Bottom-h-10,parked.HasValue?parked.Value.Y:anchor.Y-65*scale.M22));
            Left=Math.Round(x/scale.M11);
            Top=Math.Round(y/scale.M22);
        }
        internal void Open(bool prefs=false) {
            if(pending!=null || busy){Activate();return;}
            building=true;
            try {
                if(!pinned && !IsVisible)parked=null;
                anchor=F.Cursor.Position;monitor=F.Screen.FromPoint(parked??anchor);
                if(mainMenu!=null) {
                    // A hidden widget can miss mirrored edits and reloads.
                    opacityPercent=mainMenu.opacityPercent;
                    buttonOpacity=mainMenu.buttonOpacity;
                    ApplySurface();
                }
                if(prefs && compact==Compact.Full) Settings(); else Home();
                if(!IsVisible) Show();
                Desktop.SetForegroundWindow(handle);Activate();Focus();
                RestartTimeout();
            } finally { building=false; }
        }
        internal void Toggle(){if(IsVisible)Dismiss();else Open();}
        internal void Dismiss() {
            if(busy)return;
            if(pending!=null) { Undo();return;}
            StopTimeout();live.Stop();StopMeters();ClearPrompt();ClearDashboard();timedPage=false;
            version++; Hide();
        }
        void KeyPressed(object sender,KeyEventArgs e) {
            RestartTimeout();
            if(askingQuit) {
                if(e.Key==Key.Escape || e.Key==Key.Back){e.Handled=true;CancelPrompt();}
                return;
            }
            if(e.Key==Key.Escape) { e.Handled=true;Dismiss();return; }
            if(e.Key==Key.Back && !home && pending==null && !busy) {e.Handled=true;Home();return;}
            if(busy || Keyboard.Modifiers!=ModifierKeys.None) return;
            if(e.Key==Key.P && pending==null) {e.Handled=true;if(!e.IsRepeat)ChangePin();return;}
            if(compact!=Compact.Full)return;
            if(e.Key==Key.T && home) {e.Handled=true;if(!e.IsRepeat)ToolsPage();return;}
            if(e.Key==Key.V && (home||showMixer)) {e.Handled=true;if(!e.IsRepeat){if(showMixer)Home();else MixerPage();}return;}
            if(e.Key==Key.F5 && home) {e.Handled=true;if(!e.IsRepeat)Home();return;}
            // Arrow navigation uses the actual layout. Number keys have no menu action.
            if(Keyboard.FocusedElement is Slider || (Keyboard.FocusedElement is DependencyObject &&
                faders.Values.Any(f=>f.Slider.IsKeyboardFocusWithin)))return;
            if(e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Up || e.Key==Key.Down) {
                var dir=e.Key==Key.Left?FocusNavigationDirection.Left:e.Key==Key.Right?FocusNavigationDirection.Right:
                    e.Key==Key.Up?FocusNavigationDirection.Up:FocusNavigationDirection.Down;
                var current=Keyboard.FocusedElement as UIElement;
                if(current!=null)e.Handled=current.MoveFocus(new TraversalRequest(current==this?FocusNavigationDirection.First:dir));
            }
        }
        static List<Output> AudioChoices() {
            try{return Audio.List();}catch{return new List<Output>();}
        }
        static string DefaultId(int role) {try{return Audio.Current(role);}catch{return null;}}
        static List<MonitorInfo> Monitors(){try{return Displays.List();}catch{return new List<MonitorInfo>();}}
        Button OutputTile(Output item,string current,bool fixedHead=false) {
            if(item==null) return Tile(fixedHead?"headset":"speakers",fixedHead?"Headphones":"Speakers","Disconnected",null);
            return Tile(item.IsHeadset?"headset":item.IsSpeakers?"speakers":"screen",item.Label,item.Detail,
                ()=>{ Audio.Switch(item,false);Done(item.Label+" selected");},item.Id==current,Mint);
        }
        Button ScreenTile(MonitorInfo item,List<MonitorInfo> list) {
            if(item==null) return Tile("screen","Second display","Disconnected",null);
            return Tile(item.W>3*item.H?"wide":"screen",item.Label,item.Detail,
                ()=>{if(item.Primary)Done(item.Label+" is already main");else ChangeDisplay(list,item);},item.Primary);
        }
        internal void Home(string message="") {
            if(compact!=Compact.Full){MiniHome(message);return;}
            Start(true);Header("Quick menu");
            var outs=AudioChoices();var current=DefaultId(0);
            var left=outs.FirstOrDefault(o=>o.IsSpeakers);
            var right=outs.FirstOrDefault(o=>o.IsHeadset);
            Group("AUDIO OUTPUT","All outputs",()=>AllAudio());
            Pair(OutputTile(left,current),OutputTile(right,current,true));
            MasterFader(current);
            var screens=Monitors();
            if(screens.Count>2) Group("MAIN DISPLAY","All displays",AllDisplays);
            else Group("MAIN DISPLAY");
            Pair(ScreenTile(screens.FirstOrDefault(),screens),ScreenTile(screens.Skip(1).FirstOrDefault(),screens));
            Group("DESKTOP","Tools",ToolsPage);
            bool? hide=null;try {hide=Desktop.AutoHide;} catch{}
            var master=ExampleMode?Master.State.On:Master.Read();Health(master);
            Pair(Tile("bar",hide==true?"Show taskbar":"Hide taskbar",hide==null?"Unavailable":hide==true?"Turn auto-hide off":"Turn auto-hide on",
                hide.HasValue?(Action)(()=>ToggleBar(!hide.Value)):null,false,"#C6B2FF"),MasterRow(master));
            ShotControls();
            int clients=ExampleMode?15:Desktop.Clients();
            signature=LiveSignature(clients,master,current,screens,hide);
            AppSection(clients);
            if(message=="" && !registered && !testing) message="Menu key inactive. Check preferences.";
            if(message=="" && current!=null && !outs.Any(o=>(o==left || o==right) && o.Id==current)) {
                var active=outs.FirstOrDefault(o=>o.Id==current);if(active!=null) message="Playing on "+active.Label;
            }
            Footer(message);PaintSample();Finish();
        }
        void AllAudio(int page=0) {
            Start();Header("Audio output",true);Group("PLAYBACK DEVICES");
            var outputs=AudioChoices(); string current=DefaultId(0);
            foreach(var item in outputs.Skip(page*6).Take(6)) Single(OutputTile(item,current));
            if(outputs.Count==0) Paragraph("No active playback devices found.");
            if(outputs.Count>6) Single(Command("More outputs",()=>AllAudio((page+1)*6>=outputs.Count?0:page+1)));
            Footer("Voice chat keeps its own device");Finish();
        }
        void AllDisplays() {
            Start();Header("Main display",true);Group("EXTENDED DISPLAYS");
            var items=Monitors();
            foreach(var item in items) Single(ScreenTile(item,items));
            Footer("Changes revert after 15 seconds unless kept");Finish();
        }
        internal void Settings() {
            Start(timed:false);onPreferences=true;Header("Preferences",true);
            Appearance();
            Group("QUICK MENU","My apps",AppSettingsPage);
            bool? startup=null;try {startup=Desktop.Startup;}catch{}
            Single(Tile("power","Start with Windows",startup==null?"Unavailable":startup.Value?"On  ·  Starts quietly in the tray":"Off  ·  Click to enable",
                startup.HasValue?(Action)(()=>{Desktop.Startup=!startup.Value;Settings();}):null,startup==true));
            Single(Tile("keyboard","Menu key",registered?"Active  ·  Click to release the key":"Inactive  ·  Click to enable",
                ()=>{if(!Bind(!registered)) error="Another app may be using Menu."; Settings();},registered));
            var voice=DefaultId(2);var device=AudioChoices().FirstOrDefault(o=>o.Id==voice);
            Group("VOICE CHAT");
            Paragraph(device==null?"Your communications device stays unchanged.":"Windows will keep "+device.Detail+" as your communications output when you switch playback.");
            Pair(Command("Check controls",Diagnostics),Command("Exit Quick Menu",()=>Application.Current.Shutdown()));
            Footer("Shift + F10 opens the usual context menu");Finish();
        }
        void Diagnostics() {
            Start(timed:false);Header("Check controls",true);Group("READ-ONLY CHECKS");
            var status=new List<string>();
            status.Add(registered?"Menu key registered":"Menu key inactive");
            status.Add("Master Alt-F4 · "+Master.Read()+" · Quick Menu");
            status.Add(power==null?"Batteries · Waiting for G HUB":power.Summary);
            try { status.Add(Desktop.Startup?"Startup enabled":"Startup off"); } catch {status.Add("Startup status unavailable");}
            try {var outs=Audio.List();string comm=Audio.Current(2);
                status.Add(outs.Count+" outputs detected"+(Audio.CanSet()?" · Audio control available":""));
                var device=outs.FirstOrDefault(o=>o.Id==comm);
                if(device!=null) status.Add("Communications · "+device.Detail);
            } catch {status.Add("Audio control unavailable");}
            try {status.Add(Desktop.AutoHide?"Taskbar · Auto-hide":"Taskbar · Always visible");}catch{status.Add("Taskbar unavailable");}
            try {
                var list=Displays.List();var next=list.FirstOrDefault(m=>!m.Primary);
                if(next==null) status.Add("No second monitor");
                else {new Layout(list,next).Test(); status.Add("Windows validated the other main display");}
            } catch(Exception e) { status.Add(e.Message); }
            Paragraph(String.Join("\n",status),White);
            Single(Command("Back to preferences",Settings));Finish();
        }
        void Done(string message) {
            Home(message);
            RestartTimeout(GraceMs);
        }
        async void ToggleBar(bool hide) {
            try {
                Desktop.SetBar(hide);
                Done(hide?"Taskbar auto-hide on":"Taskbar always visible");
                int id=version;
                await System.Threading.Tasks.Task.Delay(220);
                if(id!=version || busy || pending!=null || !IsVisible)return;
                if(Desktop.AutoHide!=hide)throw new Exception("Windows didn't confirm the taskbar change.");
            } catch(Exception e){Failure(e);}
        }
        void ChangeDisplay(List<MonitorInfo> before,MonitorInfo item) {
            StopTimeout();
            busy=true;
            try {
                var layout=new Layout(before,item);layout.Test();
                original=before; expected=Displays.Plan(before,item);
                pending=layout;
                layout.Preview();
                if(!Displays.Same(Displays.List(),expected,true))throw new Exception("Windows did not keep the selected layout.");
                monitor=F.Screen.FromPoint(new System.Drawing.Point(0,0));var area=monitor.WorkingArea;
                parked=null;
                anchor=new System.Drawing.Point(area.Left+area.Width/2,area.Top+area.Height/2-60);
                Start(timed:false);
                var title=Label("Keep "+item.Label+" as main?",20,White,true); body.Children.Add(title);
                title.MouseLeftButtonDown+=DragTitle;title.Cursor=Cursors.SizeAll;
                int seconds=15;
                var countdown=Label("Restoring previous layout in 15 seconds",14,Dim);
                countdown.Margin=new Thickness(0,16,0,20);body.Children.Add(countdown);
                Pair(Command("Revert",Undo),Command("Keep changes",Keep));
                Finish();Activate();
                EventHandler tick=null;
                tick=delegate {
                    if(--seconds<=0 || pending!=layout) {
                        timer.Tick-=tick;
                        if(pending==layout)Undo();
                    } else countdown.Text="Restoring previous layout in "+seconds+" seconds";
                };
                timer.Tick+=tick;timer.Start();
            }finally {busy=false;}
        }
        void Keep() {
            if(pending==null)return;
            busy=true;
            try {
                if(!Displays.Same(Displays.List(),expected,true)) throw new Exception("Layout changed.");
                pending.Keep();pending=null;timer.Stop();
            } finally {busy=false;}
            Done("Main display updated");
        }
        void Undo() {
            var previous=pending;pending=null;timer.Stop();
            if(previous==null)return;
            try {
                if(!Displays.Same(Displays.List(),original,false)) throw new Exception("Displays changed. Check Windows settings.");
                previous.Revert();
                if(!Displays.Same(Displays.List(),original,true)) throw new Exception("Check your layout in Windows settings.");
                Dismiss();
            } catch(Exception e) {Failure(e);}
        }
    }
}


