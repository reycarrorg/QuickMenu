using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using D=System.Drawing;
using F=System.Windows.Forms;

namespace QuickMenu {
    // The monitor work area, cursor and saved top-left share the thread's native screen coordinates.
    internal static class PaletteBounds {
        internal const int Inset=10;
        static int EdgeInset(int length) {return Math.Min(Inset,Math.Max(0,(length-1)/2));}
        internal static D.Rectangle Usable(D.Rectangle area) {
            return D.Rectangle.Inflate(area,-EdgeInset(area.Width),-EdgeInset(area.Height));
        }
        internal static double DipLimit(int pixels,double scale) {
            double limit=pixels/scale;
            return limit<1?limit:Math.Floor(limit);
        }
        internal static Point Clamp(D.Rectangle area,Point wanted,double width,double height) {
            var usable=Usable(area);
            return new Point(
                Math.Max(usable.Left,Math.Min(usable.Right-Math.Ceiling(width),Math.Round(wanted.X))),
                Math.Max(usable.Top,Math.Min(usable.Bottom-Math.Ceiling(height),Math.Round(wanted.Y))));
        }
    }

    internal static class PaletteDisplay {
        const uint NearestMonitor=2, NoSize=1, NoZOrder=4, NoActivate=16;
        [StructLayout(LayoutKind.Sequential)]
        struct Rect {
            internal int Left,Top,Right,Bottom;
            internal D.Rectangle Bounds {get{return D.Rectangle.FromLTRB(Left,Top,Right,Bottom);}}
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo {
            internal int Size;
            internal Rect Bounds,WorkArea;
            internal uint Flags;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(D.Point point,uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);

        internal static IntPtr At(D.Point point) {return MonitorFromPoint(point,NearestMonitor);}
        internal static IntPtr For(IntPtr hwnd) {return MonitorFromWindow(hwnd,NearestMonitor);}
        internal static bool TryWindowBounds(IntPtr hwnd,out D.Rectangle bounds) {
            Rect rect;
            bool found=GetWindowRect(hwnd,out rect);
            bounds=rect.Bounds;
            return found;
        }
        internal static bool TryWorkArea(ref IntPtr monitor,D.Point fallback,out D.Rectangle area) {
            if(TryWorkArea(monitor,out area))return true;
            monitor=At(fallback);
            return TryWorkArea(monitor,out area);
        }
        static bool TryWorkArea(IntPtr monitor,out D.Rectangle area) {
            var info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
            if(monitor==IntPtr.Zero || !GetMonitorInfo(monitor,ref info)) {
                area=D.Rectangle.Empty;
                return false;
            }
            area=info.WorkArea.Bounds;
            return area.Width>0 && area.Height>0;
        }
        internal static void Move(IntPtr hwnd,Point fit) {
            SetWindowPos(hwnd,IntPtr.Zero,(int)fit.X,(int)fit.Y,0,0,NoSize|NoZOrder|NoActivate);
        }
    }

    internal partial class Palette : Window {
        readonly StackPanel body=new StackPanel();
        readonly ScrollViewer viewport=new ScrollViewer {
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            PanningMode=PanningMode.VerticalOnly,Focusable=false,CanContentScroll=false };
        const double PreferredWidth=512;
        const double SidePadding=12;
        bool mica;
        void UpdateChrome() {
            if(testing || AllowsTransparency)return;
            mica=NativeBackdrop.Apply(this,Light);
        }
        readonly Border surface;
        double VerticalInsets {get{
            return surface.Padding.Top+surface.Padding.Bottom+surface.BorderThickness.Top+surface.BorderThickness.Bottom;
        }}
        readonly DispatcherTimer timer=new DispatcherTimer();
        const int IdleMs=10000, GraceMs=IdleMs, MotionQuietMs=165;
        readonly DispatcherTimer dismissTimer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch inactivity=new Stopwatch();
        readonly Stopwatch motionQuiet=new Stopwatch();
        long elapsedOffset;
        long ElapsedIdleMs {get{return elapsedOffset+inactivity.ElapsedMilliseconds;}}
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
        IntPtr monitor;
        D.Point anchor;
        D.Rectangle measuredArea;
        Matrix measuredScale;
        readonly bool testing;
        internal bool Registered {get{return registered;}}
        internal int MenuError {get;private set;}
        string MenuStatus {get{
            if(registered)return "Active  ·  Click to release the key";
            if(MenuError==5)return "Access denied by Windows. Open from the tray.";
            if(MenuError==1409)return "In use by another app. Click to retry.";
            if(MenuError!=0)return "Unavailable ("+MenuError+"). Click to retry.";
            return "Inactive  ·  Click to enable";
        }}
        internal Palette(bool test=false,Compact view=Compact.Full,Palette parent=null) {
            testing=test;compact=view;mainMenu=parent;pinned=view!=Compact.Full;
            Title="Quick Menu";
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;Topmost=true;
            AllowsTransparency=testing || Environment.OSVersion.Version.Build<22621;
            Background=Brushes.Transparent;ShowInTaskbar=false;
            SizeToContent=SizeToContent.Height;Width=PreferredWidth;
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI Variable, Segoe UI"); FontSize=14; UseLayoutRounding=true; SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            if(!SystemParameters.HighContrast)Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=scrollStyle;
            viewport.Content=body;
            body.Background=Brushes.Transparent;
            body.PreviewMouseLeftButtonDown+=EmptySectionPress;
            body.QueryCursor+=EmptySectionCursor;
            var contents=new Grid();contents.Children.Add(viewport);contents.Children.Add(dragLayer);contents.Children.Add(quitLayer);
            KeyboardNavigation.SetTabNavigation(contents,KeyboardNavigationMode.Cycle);
            quitLayer.Margin=new Thickness(-SidePadding,-12,-SidePadding,-12);
            InitPrompt();
            surface=new Border {Background=B(Panel),BorderBrush=B("#3A4550"),BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(8),Padding=new Thickness(SidePadding,7,SidePadding,18),Child=contents};
            var root=new Grid();root.Children.Add(surface);Content=root;InitInteraction();
            TrackActionClicks(surface);
            // The preview reparents the palette into its own window.
            surface.Loaded+=delegate{TrackActionClicks((UIElement)Window.GetWindow(surface)??surface);};
            surface.Unloaded+=delegate{TrackActionClicks(null);};
            if(!testing && compact==Compact.Full){
                Catalog.Load();priority=AppPriority.Load(false);LoadUsageView(false);LoadSectionBar(false);shots.Load();
                LoadLayouts(false);RestoreLayout(LastLayout);
            }
            handle=new WindowInteropHelper(this).EnsureHandle();
            source=HwndSource.FromHwnd(handle);
            if(!testing) {
                source.AddHook(WndProc);
                SizeChanged+=delegate {QueueBoundsCheck();};
                IsVisibleChanged+=delegate {if(IsVisible)QueueBoundsCheck();};
            }
            if(!testing && compact==Compact.Full) {
                if(!AppData.Isolated || AppData.TestMenuKey)Bind(true);
                Master.Initialize(HandleMaster);
                if(!AppData.Isolated && Master.Read()!=Master.State.Legacy)
                    Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(CheckLegacyStartup));
            }
            InitializeControls();UpdateChrome();ApplySurface();
            volumeTick.Tick+=delegate{TickAudio();};
            PreviewMouseMove+=delegate(object o,MouseEventArgs e){ContinueDrag(e);};
            PreviewMouseLeftButtonUp+=delegate {dragTarget=null;};
            Deactivated+=delegate { CancelActionDrag();OnLostFocus(); };
            dragLayer.Unloaded+=delegate{CancelActionDrag();};
            dismissTimer.Tick+=OnTimeout;
            PreviewMouseMove+=delegate {
                // Ignore layout-only WPF mouse events and tiny pointer jitter.
                var p=F.Cursor.Position;
                if(Math.Abs(p.X-lastPointer.X)<=2 && Math.Abs(p.Y-lastPointer.Y)<=2)return;
                lastPointer=p;
                if(IsMouseOver)PauseForMotion();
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
            dismissTimer.Stop();dotTick.Stop();
            inactivity.Reset();motionQuiet.Reset();elapsedOffset=0;
        }
        void ArmTimeout(long ms) {
            dismissTimer.Stop();
            dismissTimer.Interval=TimeSpan.FromMilliseconds(Math.Max(1,ms));
            dismissTimer.Start();
        }
        void PauseForMotion() {
            // Only the first event in a burst freezes the clock and tests the red zone.
            // Further movement extends the quiet period without rearming a native timer.
            if(motionQuiet.IsRunning){motionQuiet.Restart();return;}
            if(!inactivity.IsRunning || !timedPage || (pinned && !askingQuit) || busy || closing ||
                dragging || heldTile!=null || Mouse.Captured is DirectSlider || pending!=null)return;
            inactivity.Stop();dotTick.Stop();
            double fraction=Remaining(limitMs,ElapsedIdleMs);
            double adjusted=AfterPointerMove(fraction,limitMs/1000d);
            if(adjusted>fraction){
                elapsedOffset=(long)Math.Round((1-adjusted)*limitMs);
                inactivity.Reset();
            }
            ShowTime();
            motionQuiet.Restart();ArmTimeout(MotionQuietMs);
        }
        void RestartTimeout(int ms=IdleMs) {
            if(shortcutMenu!=null && shortcutMenu.IsOpen)return;
            if(!timedPage || (pinned && !askingQuit) || dragging || heldTile!=null || Mouse.Captured is DirectSlider || pending!=null || busy || closing || (!IsVisible && !testing)) return;
            lastPointer=F.Cursor.Position;
            limitMs=ms;motionQuiet.Reset();elapsedOffset=0;
            inactivity.Restart();
            if(!dotTick.IsEnabled){ShowTime();dotTick.Start();}
            if(!dismissTimer.IsEnabled || ms<IdleMs)ArmTimeout(ms);
        }
        void OnTimeout(object sender,EventArgs e) {
            dismissTimer.Stop();
            if(!timedPage || busy || pending!=null || closing || (pinned && !askingQuit) || (!IsVisible && !testing)){
                StopTimeout();return;
            }
            if(motionQuiet.IsRunning){
                long quietLeft=MotionQuietMs-motionQuiet.ElapsedMilliseconds;
                if(quietLeft>0){ArmTimeout(quietLeft);return;}
                motionQuiet.Reset();inactivity.Start();dotTick.Start();
            }
            if(!inactivity.IsRunning)return;
            long remaining=limitMs-ElapsedIdleMs;
            if(remaining>0){ArmTimeout(remaining);return;}
            if(!testing && (Mouse.Captured!=null || Keyboard.IsKeyDown(Key.Space))) {
                RestartTimeout();
                return;
            }
            AutomaticHide();
        }
        internal bool Bind(bool on) {
            if(on && !registered) {
                registered=Desktop.RegisterHotKey(handle,0x524d,0x4000,0x5d);
                MenuError=registered?0:System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            }
            else if(!on && registered && Desktop.UnregisterHotKey(handle,0x524d)) registered=false;
            return on==registered;
        }
        const int WmDisplayChange=0x007e,WmSettingChange=0x001a,WmDpiChanged=0x02e0;
        IntPtr WndProc(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled) {
            if(msg==WmDisplayChange || msg==WmSettingChange || msg==WmDpiChanged)QueueBoundsCheck();
            if(compact==Compact.Full && msg==0x312 && w.ToInt32()==0x524d) {
                handled=true;
                // Ignore queued Menu messages after release, or when registration failed.
                if(registered && !closing && !busy) Run(Toggle);
            }
            if(compact==Compact.Full && msg==0x7b) handled=true;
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
            if(!testing && home && !askingQuit && compact==Compact.Full)SaveLayout();
            CancelActionDrag();
            StopTimeout();
            StopMeters();ClearDashboard();
            live.Stop();
            if(saveOpacity.IsEnabled || appearanceUnsaved)SaveOpacity();
            if(pending!=null) Undo();
            if(widget!=null){widget.Quit();widget=null;}
            if(!testing && compact==Compact.Full)Master.Shutdown();
            Bind(false);closing=true;Close();
        }
        internal void Run(Action action) {
            if(busy || action==null) return;
            try {action();} catch(Exception ex) {Failure(ex);}
        }
        void Failure(Exception ex) {
            busy=false;
            if(pending!=null) {Undo("Display change failed. "+ex.Message);return;}
            error=ex is UnauthorizedAccessException || ex is System.Security.SecurityException ?
                "Windows blocked that action." : ex.Message;
            if(!IsVisible) Open(false); else Home();
        }
        void Start(bool first=false,bool timed=true) {
            CancelActionDrag();
            ClearPrompt();ClearDashboard();
            live.Stop();pinButton=null;timerDot=null;headerBack=null;askingQuit=false;onPreferences=false;opacityText=null;opacitySlider=null;
            buttonPercent=null;buttonSlider=null;retryAppearance=null;
            StopTimeout();timedPage=timed;
            version++;home=first;body.Children.Clear();
            if(mainMenu!=null)selections[0]=mainMenu.selections[0];
            if(!UseMacSkin){
                macSkin=null;
                ((FrameworkElement)Content).ClearValue(TextBlock.FontFamilyProperty);
                surface.CornerRadius=new CornerRadius(UseLegacySkin?19:8);
            }
            surface.Padding=new Thickness(SidePadding,7,SidePadding,home && compact==Compact.Full?7:18);
            footerPreferences=null;
            viewport.ScrollToTop();
            ApplySurface();
            if(error!=null) {
                string msg=error;error=null;
                Paragraph(msg,Rose);
            }
        }
        // SizeToContent can grow again after Finish, e.g. during picker expansion.
        // Coalesce layout changes and leave the user's preferred anchor untouched.
        bool boundsQueued;
        void QueueBoundsCheck() {
            if(boundsQueued || !IsVisible || closing || dragging || Dispatcher.HasShutdownStarted)return;
            boundsQueued=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                boundsQueued=false;
                ClampVisibleBounds();
            }));
        }
        void ClampVisibleBounds() {
            if(!IsVisible || closing || dragging || source.CompositionTarget==null)return;
            D.Rectangle bounds,area;
            if(!PaletteDisplay.TryWindowBounds(handle,out bounds) || !PaletteDisplay.TryWorkArea(ref monitor,bounds.Location,out area))return;
            var scale=source.CompositionTarget.TransformToDevice;
            var fit=FitVisibleBounds(area,scale,bounds);
            if(fit.X!=bounds.X || fit.Y!=bounds.Y)PaletteDisplay.Move(handle,fit);
        }
        Point FitVisibleBounds(D.Rectangle area,Matrix scale,D.Rectangle bounds) {
            var origin=new Point(bounds.X,bounds.Y);
            // A work area or scale change may make the current viewport too large.
            // Refit its size before trying to move the old rectangle into the new area.
            if(area==measuredArea && scale==measuredScale)
                return PaletteBounds.Clamp(area,origin,bounds.Width,bounds.Height);

            var focused=FocusedPreferenceControl();
            double top=focused==null?0:focused.TranslatePoint(new Point(),viewport).Y;
            // Preserve the focus position only if the control was in view before the reflow.
            bool reveal=focused!=null && top<viewport.ViewportHeight && top+focused.ActualHeight>0;
            var fit=MeasurePlacement(area,scale,origin);
            if(reveal)AfterPageLayout(delegate {
                if(FocusedPreferenceControl()==focused)focused.BringIntoView();
            });
            return fit;
        }
        void Finish() {
            RestartTimeout();
            DashboardReady();
            if(UseLegacySkin)ApplyLegacy((FrameworkElement)Content);
            else if(UseMacSkin)ApplyMacSkin((FrameworkElement)Content,!Light);
            // A page swap can invalidate just the inner stack before the next WPF layout pass.
            body.InvalidateMeasure();
            surface.InvalidateMeasure();
            if(testing) return;
            if(home && NeedsLiveRefresh)live.Start();
            D.Rectangle area;
            if(source.CompositionTarget==null || !PaletteDisplay.TryWorkArea(ref monitor,parked??anchor,out area))return;
            var scale=source.CompositionTarget.TransformToDevice;
            var fit=MeasurePlacement(area,scale);
            if(IsVisible) {
                D.Rectangle bounds;
                if(!PaletteDisplay.TryWindowBounds(handle,out bounds) || fit.X!=bounds.X || fit.Y!=bounds.Y)
                    PaletteDisplay.Move(handle,fit);
            }
            else {
                Left=fit.X/scale.M11;
                Top=fit.Y/scale.M22;
            }
        }
        Point MeasurePlacement(D.Rectangle area,Matrix scale,Point? origin=null) {
            measuredArea=area;
            measuredScale=scale;
            var usable=PaletteBounds.Usable(area);
            Width=Math.Min(PreferredWidth,PaletteBounds.DipLimit(usable.Width,scale.M11));
            MaxHeight=PaletteBounds.DipLimit(usable.Height,scale.M22);
            viewport.MaxHeight=Math.Max(0,MaxHeight-VerticalInsets);
            // A synchronous measure after replacing the page must refresh the
            // scroll presenter and content grid, even when their limits match.
            for(var visual=VisualTreeHelper.GetParent(body);visual!=null && visual!=surface;visual=VisualTreeHelper.GetParent(visual)) {
                var element=visual as UIElement;
                if(element!=null)element.InvalidateMeasure();
            }
            viewport.InvalidateMeasure();
            surface.Child.InvalidateMeasure();
            surface.InvalidateMeasure();
            surface.Measure(new Size(Width,double.PositiveInfinity));
            double w=Width*scale.M11,h=surface.DesiredSize.Height*scale.M22;
            var wanted=parked.HasValue?new Point(parked.Value.X,parked.Value.Y):new Point(anchor.X-w/2,anchor.Y-65*scale.M22);
            return PaletteBounds.Clamp(area,origin??wanted,w,h);
        }
        internal void Open(bool prefs=false,string notice="") {
            if(pending!=null || busy){Activate();return;}
            if(!testing && !AppData.Isolated && mainMenu==null)recentTarget=FrameMonitor.Foreground(recentTarget);
            building=true;
            try {
                if(!pinned && !IsVisible)parked=null;
                anchor=F.Cursor.Position;
                if(!testing)monitor=PaletteDisplay.At(parked??anchor);
                if(mainMenu!=null) {
                    // A hidden widget can miss mirrored edits and reloads.
                    opacityPercent=mainMenu.opacityPercent;
                    buttonOpacity=mainMenu.buttonOpacity;
                    ApplySurface();
                }
                if(mainMenu==null && (RefreshSystemTheme() || (!AllowsTransparency && mica!=NativeBackdrop.Enabled))){
                    UpdateChrome();
                    if(widget!=null && widget.IsVisible){widget.UpdateChrome();RefreshWidget();}
                }
                if(prefs && compact==Compact.Full) Settings(); else Home(notice);
                if(!IsVisible) Show();
                if(prefs && compact==Compact.Full && !testing) {
                    // Fit the actual Preferences window before returning to the tray callback.
                    UpdateLayout();
                    ClampVisibleBounds();
                }
                Desktop.SetForegroundWindow(handle);Activate();
                if(prefs && compact==Compact.Full)FocusAfterPageChange(headerBack);else Focus();
                RestartTimeout();
            } finally { building=false; }
        }
        internal void Toggle(){if(IsVisible)Dismiss();else Open();}
        internal void Dismiss() {
            if(busy)return;
            if(pending!=null) { Undo();return;}
            if(!testing && home && !askingQuit && compact==Compact.Full)SaveLayout();
            CancelActionDrag();
            if(compact==Compact.Full){
                choosingApp=false;pinSuggestions=new string[0];pinAppNotice="";
                managingActions=false;inlineEditor=null;removingId=0;managerNotice="";
            }
            StopTimeout();live.Stop();StopMeters();ClearPrompt();ClearDashboard();timedPage=false;
            version++; Hide();
        }
        void KeyPressed(object sender,KeyEventArgs e) {
            if(heldTile!=null && e.Key==Key.Escape){CancelActionDrag();e.Handled=true;return;}
            RestartTimeout();
            if(askingQuit) {
                if(e.Key==Key.Escape || e.Key==Key.Back){e.Handled=true;CancelPrompt();}
                return;
            }
            if(e.Key==Key.Escape && home && choosingApp){e.Handled=true;CancelPinApp();return;}
            if(e.Key==Key.Escape && home && managingActions){e.Handled=true;CloseActionManager();return;}
            if(e.Key==Key.Escape && home && moreOpen && HasSection(Category.QuickActions)){e.Handled=true;ToggleMore();return;}
            if(e.Key==Key.Escape && home && inlineMixer && HasControls){e.Handled=true;ToggleInlineMixer();return;}
            if(e.Key==Key.Escape && home && openPicker.HasValue){e.Handled=true;HidePicker();return;}
            if(e.Key==Key.Escape) { e.Handled=true;Dismiss();return; }
            if(e.Key==Key.Back && !home && pending==null && !busy) {e.Handled=true;GoBack();return;}
            if(home && compact==Compact.Full && !busy && pending==null) {
                var mods=Keyboard.Modifiers;
                bool cycle=e.Key==Key.Tab && (mods==ModifierKeys.Control || mods==(ModifierKeys.Control|ModifierKeys.Shift));
                bool along=mods==ModifierKeys.None && (e.Key==Key.Left || e.Key==Key.Right) &&
                    categoryButtons.Any(b=>b!=null && b.IsKeyboardFocusWithin);
                if(cycle && barHidden){e.Handled=true;if(!e.IsRepeat)SetSectionBar(false);return;}
                if(cycle || along) {
                    int offset=e.Key==Key.Left || (mods&ModifierKeys.Shift)!=0 ? -1 : 1;
                    e.Handled=true;
                    int focused=Array.FindIndex(categoryButtons,b=>b!=null && b.IsKeyboardFocusWithin);
                    if(focused<0)focused=(int)category;
                    if(!e.IsRepeat)categoryButtons[(focused+categoryButtons.Length+offset)%categoryButtons.Length].Focus();
                    return;
                }
            }
            if(busy || Keyboard.Modifiers!=ModifierKeys.None) return;
            if(e.Key==Key.P && pending==null) {e.Handled=true;if(!e.IsRepeat)ChangePin();return;}
            if(compact!=Compact.Full)return;
            if(e.Key==Key.T && home) {e.Handled=true;if(!e.IsRepeat)ChangeSection(Category.Performance,true);return;}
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
            if(item==null) return Tile(fixedHead?"headset":"desktopSpeaker",fixedHead?"Headphones":"Speakers","Disconnected",null);
            return Tile(item.Symbol,item.Label,item.Detail,
                ()=>{ Audio.Switch(item,false);Done(item.Label+" selected");},item.Id==current,Mint);
        }
        Button ScreenTile(MonitorInfo item,List<MonitorInfo> list) {
            if(item==null) return Tile("screen","Second display","Disconnected",null);
            return Tile(item.W>3*item.H?"wide":"screen",item.Label,item.Detail,
                ()=>{if(item.Primary)Done(item.Label+" is already main");else ChangeDisplay(list,item);},item.Primary);
        }
        enum Category { System, QuickActions, Performance, Shortcuts }
        static string TabName(Category section){return section==Category.QuickActions?"Quick actions":section.ToString();}
        bool HasControls {get{return HasSection(Category.System) || HasSection(Category.QuickActions);}}
        readonly List<Category> sections=new List<Category>{Category.System,Category.QuickActions};
        Category category {
            get{return sections[0];}
            set{sections.Clear();sections.Add(value);}
        }
        bool HasSection(Category item){return sections.Contains(item);}
        readonly Button[] categoryButtons=new Button[4];
        partial void ClosePreviewMenu();
        bool ChangeSection(Category item,bool add) {
            if(!home || compact!=Compact.Full || busy || askingQuit || pending!=null ||
                add==HasSection(item))return false;
            if(!add && sections.Count==1){
                // Keep the last visible section in the saved layout, never a blank menu.
                if(testing)ClosePreviewMenu();else Dismiss();
                return true;
            }
            bool focus=InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            var previous=category;
            SavePreviewPanel();
            if(add){
                sections.Add(item);
                if(item==Category.System && openPicker.HasValue && IsLarge(openPicker.Value))openPicker=null;
            }
            else {
                if(groupOrder.Count==0)groupOrder.AddRange(visibleGroups);
                sections.Remove(item);
                if(item==Category.System){inlineMixer=false;}
                if(item==Category.QuickActions){
                    moreOpen=false;openPicker=null;
                    if(!HasSection(Category.System) || !IsLarge(PanelKind.Sound))inlineMixer=false;
                }
            }
            Home();RestorePreviewPanel();
            if(add){
                var first=visibleGroups.FirstOrDefault(g=>OwnerOf(g)==item);
                if(groupViews.ContainsKey(first))groupViews[first].BringIntoView();
            }
            if(focus && categoryButtons[(int)item]!=null)categoryButtons[(int)item].Focus();
            if(previous!=category)PreviewOrderChanged();
            return true;
        }
        internal void Home(string message="") {BuildHome(message,null);}
        void BuildHome(string message,int? knownClients) {
            if(compact!=Compact.Full){MiniHome(message,knownClients);return;}
            if(!HasSection(Category.QuickActions))moreOpen=false;
            if(!moreOpen)managingActions=false;
            double offset=home && (sections.Count>1 || addedPanels.Count>0 || moreOpen)?viewport.VerticalOffset:0;
            sectionHandles.Clear();ResetGroups();
            if(!HasSection(Category.Shortcuts))choosingApp=false;
            Start(true,!managingActions && !choosingApp);Header("Quick Menu");CategoryStrip();
            bool drewControls=false;
            foreach(Category section in sections) {
                if(section==Category.Shortcuts){
                    ShortcutSection(testing?exampleClients:(knownClients??Desktop.Clients()));
                }
                else if(section==Category.Performance)PerformanceSection();
                else if(!drewControls){DeviceControls(ref message);drewControls=true;}
            }
            ArrangeGroups();
            if(message=="" && !registered && !testing) message="Menu key inactive. Check preferences.";
            Footer(message);Finish();
            if(!testing)SaveLayout();
            if(offset>0)viewport.ScrollToVerticalOffset(offset);
        }
        void DeviceControls(ref string message) {
            var current=!PanelVisible(PanelKind.Sound)?null:ExampleMode?"example-headset":DefaultId(0);
            bool? hide=null;try {hide=ExampleMode?false:Desktop.AutoHide;} catch{}
            var master=ExampleMode?Master.State.Off:Master.Read();Health(master);
            DrawActionPanels(current,master,hide,ref message);
            signature=DesktopSignature(master,hide);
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
            double offset=onPreferences?viewport.VerticalOffset:0;
            var focused=FocusedPreferenceControl();
            string focusId=focused==null?null:AutomationProperties.GetAutomationId(focused);
            Start(timed:false);onPreferences=true;Header("Preferences",true);
            Appearance();
            bool? startup=null;try {startup=ExampleMode?false:Desktop.Startup;}catch{}
            var startupTile=Tile("power","Start with Windows",startup==null?"Unavailable":startup.Value?"On  ·  Start in the system tray":"Off",
                startup.HasValue?(Action)(()=>{Desktop.Startup=!startup.Value;Settings();}):null,startup==true);
            var keyTile=(Tile("keyboard","Menu key",MenuStatus,
                ()=>{if(!Bind(!registered) && registered)error="Windows could not release the Menu key."; Health(Master.Read());Settings();},registered));
            AutomationProperties.SetAutomationId(startupTile,"start-with-windows");
            AutomationProperties.SetAutomationId(keyTile,"menu-key");
            var voice=ExampleMode?"example-headset":DefaultId(2);var device=MixerOutputs().FirstOrDefault(o=>o.Id==voice);
            PreferenceRows(startupTile,keyTile,device==null?null:device.Detail);
            Footer("Shift + F10 opens the usual context menu");Finish();
            if(offset>0)viewport.ScrollToVerticalOffset(offset);
            if(!String.IsNullOrEmpty(focusId))FocusAfterPageChange(FindPreferenceControl(body,focusId)??headerBack);
        }
        Control FocusedPreferenceControl() {
            var focused=onPreferences?FocusManager.GetFocusedElement(this) as Control:null;
            return focused!=null && body.IsAncestorOf(focused)?focused:null;
        }
        static Control FindPreferenceControl(DependencyObject item,string id) {
            var control=item as Control;
            if(control!=null && AutomationProperties.GetAutomationId(control)==id)return control;
            foreach(var child in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>()) {
                var match=FindPreferenceControl(child,id);
                if(match!=null)return match;
            }
            return null;
        }
        void OpenPreferences() {
            Settings();
            FocusAfterPageChange(headerBack);
        }
        void GoBack() {
            bool fromPreferences=onPreferences;
            Home();
            if(fromPreferences)FocusAfterPageChange(footerPreferences);
        }
        void FocusAfterPageChange(Control target) {
            if(target==null)return;
            AfterPageLayout(delegate {
                if(Window.GetWindow(target)!=this || !target.Focusable || !target.IsEnabled)return;
                if(IsActive && IsVisible)target.Focus();
                else FocusManager.SetFocusedElement(this,target);
                target.BringIntoView();
            });
        }
        void AfterPageLayout(Action action) {
            if(Dispatcher.HasShutdownStarted)return;
            int page=version;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                if(page==version && !closing)action();
            }));
        }
        void Diagnostics() {
            Start(timed:false);Header("Check controls",true);Group("READ-ONLY CHECKS");
            var status=new List<string>();
            status.Add(registered?"Menu key registered":MenuError==0?"Menu key inactive":"Menu key unavailable (Windows error "+MenuError+")");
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
                layout.Preview();pending=layout;previewTime.Restart();
                if(!Displays.Same(Displays.List(),expected,true))throw new Exception("Windows did not keep the selected layout.");
                var primary=new D.Point();
                monitor=PaletteDisplay.At(primary);
                D.Rectangle area;
                parked=null;
                anchor=PaletteDisplay.TryWorkArea(ref monitor,primary,out area)?
                    new D.Point(area.Left+area.Width/2,area.Top+area.Height/2-60):primary;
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
                    seconds=PreviewSeconds(previewTime.ElapsedMilliseconds);
                    if(seconds<=0 || pending!=layout) {
                        timer.Tick-=tick;
                        if(pending==layout)Undo();
                    } else countdown.Text="Restoring previous layout in "+seconds+" seconds";
                };
                rollbackTick=tick;timer.Tick+=tick;timer.Start();
            }finally {busy=false;}
        }
        readonly Stopwatch previewTime=new Stopwatch();
        static int PreviewSeconds(long elapsed){return (int)Math.Max(0,15-elapsed/1000);}
        enum RestorePlan { AlreadyRestored, RevertPreview, ChangedElsewhere }
        static RestorePlan PlanRestore(List<MonitorInfo> current,List<MonitorInfo> before,List<MonitorInfo> preview) {
            if(Displays.Same(current,before,true))return RestorePlan.AlreadyRestored;
            return Displays.Same(current,preview,true)?RestorePlan.RevertPreview:RestorePlan.ChangedElsewhere;
        }
        EventHandler rollbackTick;
        void ClearRollbackTimer() {
            timer.Stop();previewTime.Reset();
            if(rollbackTick!=null){timer.Tick-=rollbackTick;rollbackTick=null;}
        }
        void Keep() {
            if(pending==null)return;
            if(PreviewSeconds(previewTime.ElapsedMilliseconds)==0){Undo();return;}
            busy=true;
            try {
                if(!Displays.Same(Displays.List(),expected,true)) throw new Exception("Layout changed.");
                if(PreviewSeconds(previewTime.ElapsedMilliseconds)==0){Undo();return;}
                pending.Keep();pending=null;ClearRollbackTimer();
            } finally {busy=false;}
            Done("Main display updated");
        }
        void Undo() {Undo(null);}
        void Undo(string reason) {
            var previous=pending;pending=null;ClearRollbackTimer();
            if(previous==null)return;
            try {
                var restore=PlanRestore(Displays.List(),original,expected);
                if(restore==RestorePlan.ChangedElsewhere)throw new Exception("The display layout changed elsewhere. Check Windows display settings.");
                if(restore==RestorePlan.RevertPreview){
                    previous.Revert();
                    if(!Displays.Same(Displays.List(),original,true))throw new Exception("Check your layout in Windows settings.");
                }
                if(reason==null){busy=false;Dismiss();}
                else {error=reason;Home();}
            } catch(Exception e) {Failure(e);}
        }
    }
}


