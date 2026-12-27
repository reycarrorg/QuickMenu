using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;

namespace QuickMenu {
    // This bridge exists only in the preview assembly. No live app command is dispatched by default.
    internal partial class Palette {
        internal Action<int> route;
        internal void PreviewBackdrop(bool enabled){mica=enabled && !SystemParameters.HighContrast;}
        internal bool CancelDemoPicker(){
            if(heldTile!=null){CancelActionDrag();return true;}
            if(home && choosingApp){CancelPinApp();return true;}
            if(home && managingActions){CloseActionManager();return true;}
            if(home && moreOpen && HasSection(Category.QuickActions)){ToggleMore();return true;}
            if(home && inlineMixer && HasControls){ToggleInlineMixer();return true;}
            if(home && openPicker.HasValue && HasSection(Category.QuickActions)){HidePicker();return true;}
            if(!PickingSection)return false;
            ToggleSectionPicker();return true;
        }
        internal double LimitDemoHeight(double room){
            double padding=VerticalInsets;
            double controls=debugBar==null?0:debugBar.DesiredSize.Height;
            viewport.MaxHeight=Math.Max(142,room-padding-controls);
            return body.DesiredSize.Height+padding+controls;
        }
        internal Action<string> notice;
        internal int[] data;
        bool rememberLayout;
        bool syncHostTab;
        void RestoreDemoSetup(int page){
            if(page!=0 && page!=9 && page!=3 && page!=10 && page!=11)return;
            var app=Application.Current;
            var window=app==null?null:app.MainWindow;
            rememberLayout=AppData.Isolated || (window!=null && window.GetType().Name=="LiveWindow");
            if(!rememberLayout || data.Length<40){
                if(page==0 && (data[8]%10!=1 || data[8]==0))sections.Add(Category.QuickActions);
                RestoreSections(data[8]);return;
            }
            const string started="QuickMenu.Live.LayoutReady";
            bool first=!app.Properties.Contains(started);
            app.Properties[started]=true;
            LoadLayouts(true);
            // The active row from an older per-tab file is the shared menu now.
            if(data[35]==0 || (layoutBaseline!=null && layoutBaseline.StartsWith("1:",StringComparison.Ordinal))){
                if(!first && page==0)ClearLayouts();
                else RestoreLayout(LastLayout);
            }else{
                RestoreShortcutPins(LastLayout);
                if(data[8]>0){
                    int firstId=data[8]%10-1;
                    if(firstId>=0 && firstId<categoryButtons.Length)category=(Category)firstId;
                    RestoreSections(data[8]);
                }
            }
            syncHostTab=DemoPage(category)!=page;
        }
        partial void SavePreviewPanel(){RememberDemo();}
        partial void RestorePreviewPanel(){ApplyDemoAudio();PaintDebug();RememberDemo();}
        partial void ClosePreviewMenu(){
            RememberDemo();StopDebug();Start(false,false);
            if(debugBar!=null)debugBar.Visibility=Visibility.Collapsed;
            var reopen=Command("Open Quick Menu",delegate{
                Home();RestorePreviewPanel();
                if(debugBar!=null)debugBar.Visibility=Visibility.Visible;
                if(!pinned && Window.GetWindow(surface)!=null)StartSampleClock();
            });
            reopen.Tag=actionEditorToken;body.Children.Add(reopen);Finish();
        }
        partial void PreviewOrderChanged(){if(Window.GetWindow(surface)!=null)route(DemoPage(category));}
        internal bool TestPromotion(string name,bool add=false,bool right=false){
            foreach(PanelKind kind in Enum.GetValues(typeof(PanelKind)))
                if(PanelName(kind)==name)return right?PairAction(kind):add?AppendAction(kind):PromoteAction(kind);
            return false;
        }
        internal bool PreviewDrag(string name,double x,double y){
            if(!ExampleMode || (!CanChangeLayout() && !CanMoveSections() && !CanMoveGroups()))return false;
            if(heldTile==null){
                var group=sectionHandles.FirstOrDefault(pair=>TabName(pair.Key)==name);
                var part=groupHandles.FirstOrDefault(pair=>GroupName(pair.Key)==name || "Group, "+GroupName(pair.Key)==name);
                var launcher=orderTiles.FirstOrDefault(pair=>pair.Key>=LauncherStart && AutomationProperties.GetName(pair.Value)==name);
                if(group.Value!=null){heldTile=group.Value;heldSection=group.Key;}
                else if(part.Value!=null){heldTile=part.Value;heldGroup=part.Key;}
                else if(launcher.Value!=null){heldTile=launcher.Value;heldAction=launcher.Key;}
                else{
                    if(!CanChangeLayout())return false;
                    var match=shortcuts.FirstOrDefault(pair=>PanelName(pair.Key)==name);
                    if(match.Value==null){match=panelTitles.FirstOrDefault(pair=>PanelName(pair.Key)==name);}
                    if(match.Value==null || !match.Value.IsEnabled)return false;
                    heldKind=match.Key;heldTile=match.Value;movingPanel=HasSection(Category.System) && IsLarge(heldKind);
                    if(!movingPanel)heldAction=TileId(heldKind);
                }
            }
            string source=heldSection.HasValue?TabName(heldSection.Value):heldGroup.HasValue?GroupName(heldGroup.Value):
                heldAction>=LauncherStart?AutomationProperties.GetName(heldTile):PanelName(heldKind);
            if(source!=name && !(heldGroup.HasValue && "Group, "+source==name))return false;
            MoveTile(surface.TranslatePoint(new Point(x,y),dragLayer));return true;
        }
        internal bool PreviewRelease(bool cancel){return FinishActionDrag(cancel);}
        internal bool PreviewBlank(double x,double y){
            if(!ExampleMode)return false;
            var at=surface.TranslatePoint(new Point(x,y),dragLayer);
            return ArmEmptyDrag(at);
        }
        void SavePanelLayout(){
            if(data.Length<40 || compact!=Compact.Full || !home || askingQuit)return;
            int code=0;
            for(int i=slots.Length-1;i>=0;i--)code=10*code+1+(int)slots[i];
            data[35]=code;
            // The action drawer and quick picker share one transient slot.
            data[36]=moreOpen?-1:openPicker.HasValue?1+(int)openPicker.Value:0;
            data[37]=demoPrimary+10*(exampleClients==31?0:exampleClients==15?16:15-exampleClients);
            data[38]=inlineMixer?1:0;
            int added=0;
            for(int i=addedPanels.Count-1;i>=0;i--)added=added*10+1+(int)addedPanels[i];
            // Up to four card IDs occupy the low digits. The high digits store pair positions.
            foreach(var right in rightPanels)added+=100000*(1<<(int)right);
            data[39]=added;
        }
        void LoadPanelLayout(){
            if(data.Length<40 || data[35]==0)return;
            int code=data[35];
            bool legacy=code<100000;
            if(legacy)code+=600000;
            var restored=new PanelKind[slots.Length];
            for(int i=0;i<restored.Length;i++){
                int id=code%10-1;code/=10;
                if(id<0 || id>=slots.Length)return;
                restored[i]=(PanelKind)id;
            }
            if(code!=0 || restored.Distinct().Count()!=slots.Length)return;
            Array.Copy(restored,slots,slots.Length);
            int radix=legacy?10000:100000;
            int pairMask=data[39]/radix;
            for(int rest=data[39]%radix;rest>0;rest/=10){
                int k=rest%10-1;
                if(k<0 || k>=slots.Length || IsLarge((PanelKind)k)){addedPanels.Clear();rightPanels.Clear();break;}
                if((pairMask&(1<<k))!=0 && (addedPanels.Count==0 || !rightPanels.Contains(addedPanels.Last())))
                    rightPanels.Add((PanelKind)k);
                addedPanels.Add((PanelKind)k);
            }
            NormalizeSoundRow();
            moreOpen=data[36]==-1;
            if(data[36]>0 && data[36]<=slots.Length)
                openPicker=(PanelKind)(data[36]-1);
            demoPrimary=data[37]%10==1?1:0;
            int missing=data[37]/10;
            exampleClients=missing==0?31:missing==16?15:15-Math.Max(0,Math.Min(15,missing));
            inlineMixer=data[38]==1;
        }
        bool systemSample;
        int DemoPage(Category tab){
            // The original live editor has no separate host page for Quick actions.
            // Its System page also restores all active sections from the saved state.
            var host=Application.Current==null?null:Application.Current.MainWindow;
            bool old=host!=null && host.GetType().Assembly.GetName().Name=="QuickMenu-Settings";
            return tab==Category.Shortcuts?9:tab==Category.Performance?3:tab==Category.QuickActions?(old?0:10):systemSample?11:0;
        }
        // State slot 8 holds up to four ordered, nonzero category IDs, lowest digit first.
        void RestoreSections(int saved){
            if(saved%10!=(int)category+1)return;
            for(saved/=10;saved>0;saved/=10){
                int id=saved%10-1;
                if(id>=0 && id<categoryButtons.Length && !HasSection((Category)id))sections.Add((Category)id);
            }
        }
        int DemoHome(){
            int primary=data[8]%10-1;
            return primary>=0 && primary<categoryButtons.Length?DemoPage((Category)primary):-1;
        }
        static readonly string[] demoSessions={"browser","chat","capture","store","system"};
        void ApplyDemoAudio(){
            if(bank==null || bank.DeviceId!="Test device")return;
            if(bank.Rows.ContainsKey("@")){
                bank.Rows["@"].Set(data[11]);bank.Rows["@"].Mute(data[12]!=0);
            }
            for(int i=0;i<demoSessions.Length && data.Length>16+2*i;i++){
                Audio.Level row;
                if(!bank.Rows.TryGetValue(demoSessions[i],out row))continue;
                row.Set(data[15+2*i]);row.Mute(data[16+2*i]!=0);
            }
            UpdateFaders();
        }
        internal static void SetPreviewTheme(bool light){RefreshSystemTheme();lightMode=light;}
        internal void BuildPreview(int page, int[] state, Action<int> navigate, Action<string> notify) {
            PreviewFixtures();
            var app=Application.Current;
            if(AppData.Isolated || (app!=null && app.MainWindow!=null && app.MainWindow.GetType().Name=="LiveWindow"))
                {priority=AppPriority.Load(true);LoadUsageView(true);LoadSectionBar(true);}
            route=navigate;notice=notify;data=state;
            styleIndex=state[0]<0?SystemStyle:state[0];
            selectedMetric=state[3];
            ApplyOpacity(state[1],false);ApplyButtonOpacity(state[2],false);
            shots.Copy=state[4]!=0;shots.Save=state[5]!=0;
            shots.Folder=@"Pictures\Screenshots";
            pinned=compact!=Compact.Full || state[6]!=0;
            RestoreDebug();LoadPanelLayout();
            systemSample=page==11;
            category=page==9||page==7?Category.Shortcuts:page==3?Category.Performance:page==10?Category.QuickActions:Category.System;
            RestoreDemoSetup(page);
            if(!HasSection(Category.QuickActions) || (page!=0 && page!=9 && page!=3 && page!=10 && page!=11)){
                openPicker=null;moreOpen=false;
            }
            if(openPicker.HasValue && HasSection(Category.System) && IsLarge(openPicker.Value))openPicker=null;
            if(!PanelVisible(PanelKind.Sound))inlineMixer=false;
            if(page==1) MixerPage(data[7]==0?"example-headset":"example-speakers");
            else if(page==2) Settings();
            else if(page==4) AppSettings();
            else if(page==8) PreviewOutputs();
            else Home();
            ApplyDemoAudio();
            if(page==7) {
                DrawPrompt(Client.Discord,false,new Point(PreferredWidth*.5,178));
            }
        }
        internal void RememberDemo() {
            SaveDebug();SavePanelLayout();
            data[0]=styleIndex;data[1]=opacityPercent;data[2]=buttonOpacity;data[3]=selectedMetric;
            data[4]=shots.Copy?1:0;data[5]=shots.Save?1:0;
            if(compact==Compact.Full)data[6]=pinned?1:0;
            if(home && compact==Compact.Full && !askingQuit){
                int stamp=0;
                for(int i=sections.Count-1;i>=0;i--)stamp=10*stamp+(int)sections[i]+1;
                data[8]=!rememberLayout && sections.Count==1 && category!=Category.System?0:stamp;
                if(rememberLayout && (AppData.Isolated || Window.GetWindow(surface)!=null))SaveLayout();
            }
            if(bank!=null && bank.Rows.ContainsKey("@")){
                data[11]=bank.Rows["@"].Percent;data[12]=bank.Rows["@"].Muted?1:0;
                for(int i=0;i<demoSessions.Length && data.Length>16+2*i;i++){
                    Audio.Level row;
                    if(!bank.Rows.TryGetValue(demoSessions[i],out row))continue;
                    data[15+2*i]=row.Percent;data[16+2*i]=row.Muted?1:0;
                }
            }
        }
        internal void PreviewOutputs(){
            Start();Header("Audio output",true);Group("Playback devices");
            var id=data[7]==0?"example-headset":"example-speakers";
            foreach(var item in MixerOutputs())Single(OutputTile(item,id));
            Footer("Voice chat keeps its own device");Finish();
        }
        internal FrameworkElement DetachPreview() {
            var view=(FrameworkElement)Content;
            Content=null;
            view.Width=Width;view.HorizontalAlignment=HorizontalAlignment.Center;
            view.VerticalAlignment=VerticalAlignment.Center;
            TextBlock.SetFontFamily(view,FontFamily);TextBlock.SetFontSize(view,FontSize);
            TextOptions.SetTextFormattingMode(view,TextFormattingMode.Display);
            view.UseLayoutRounding=true;view.SnapsToDevicePixels=true;
            foreach(object key in Resources.Keys)view.Resources[key]=Resources[key];
            BindPreviewTimer(view);
            if(!home || compact!=Compact.Full || askingQuit)return view;
            var wrapper=new StackPanel{Width=Width,UseLayoutRounding=true,SnapsToDevicePixels=true};
            TextBlock.SetFontFamily(wrapper,FontFamily);TextBlock.SetFontSize(wrapper,FontSize);
            wrapper.Children.Add(view);
            debugBar=DebugControls();wrapper.Children.Add(debugBar);
            return wrapper;
        }
        void PreviewClick(Button b,string label, Action original) {
            if(!ExampleMode)return;
            if(b.Tag==debugToken || b.Tag==actionEditorToken || label=="Mute microphone" || label=="Unmute microphone"){original();return;}
            if(label.StartsWith("More actions,")){original();return;}
            var shortcut=b.Tag as Shortcut;
            if(shortcut!=null){
                var host=Window.GetWindow(b);
                if(host==null || host==this || !host.IsActive || !b.IsVisible || !b.IsEnabled){
                    notice(shortcut.Help);return;
                }
                try{LaunchShortcut(shortcut,true);}
                catch(InvalidOperationException ex){notice(ex.Message);}
                catch(System.ComponentModel.Win32Exception){notice("Windows couldn't open "+shortcut.Title+".");}
                catch(System.UnauthorizedAccessException){notice("Access denied for "+shortcut.Title+".");}
                catch(System.IO.IOException){notice("Couldn't open "+shortcut.Title+".");}
                return;
            }
            if(label.StartsWith("Open Logitech G HUB for ")){
                try {original();}catch(InvalidOperationException ex){notice(ex.Message);}
                return;
            }
            if(label.StartsWith("Open volume mixer,") || label.StartsWith("Display options,") ||
               label.StartsWith("Mic settings options,") || label.StartsWith("Sound options,") || label.StartsWith("Screenshot options,") ||
               label=="Close quick picker" || label.EndsWith(" in large view") || label.EndsWith(" from large view")){
                original();return;
            }
            string title=AutomationProperties.GetName(b)??label;
            foreach(Category target in Enum.GetValues(typeof(Category))){
                if(label.StartsWith(TabName(target)+" tab") || label=="Add "+TabName(target)){
                    original();return;
                }
            }
            if(label=="Add section"){original();return;}
            if(label=="Preferences"){route(2);return;}
            if(label=="Back" || label=="Close pinned panel" || label.StartsWith("Unpin and return")){route(DemoHome());return;}
            if(label=="Input settings" || label=="Sound settings" || label=="Windows mixer" || label=="Open display settings"){
                // Only an active, interactive preview may open these Settings pages.
                string pageName=label=="Open display settings"?"Display":label;
                var host=Window.GetWindow(b);
                if(host==null || host==this || !host.IsActive || !b.IsVisible || !b.IsEnabled){
                    notice("Open "+pageName+" in Windows Settings");return;
                }
                string uri=label=="Input settings"?InputPageUri:label=="Open display settings"?DisplayPageUri:label=="Sound settings"?SoundPageUri:MixerPageUri;
                try {
                    using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri){UseShellExecute=true})){}
                }catch(System.ComponentModel.Win32Exception){notice("Windows couldn't open "+pageName+".");}
                catch(InvalidOperationException){notice("Windows couldn't open "+pageName+".");}
                return;
            }
            if(label=="My apps"||label.StartsWith("My apps,")||label=="Manage apps"){route(4);return;}
            if(label.StartsWith("Volume mixer,")){route(1);return;}
            if(label=="Pin metrics"){route(5);return;}
            if(label=="Pin apps"){route(6);return;}
            if(label=="Pin menu (P)") {
                ChangePin();StopDebug();
                var host=Window.GetWindow(b);
                if(host!=null)host.Topmost=pinned;
                if(!pinned){
                    fraction=1;
                    if(timedPage && (host!=null || drawing))StartSampleClock();
                }
                PaintDebug();RememberDemo();
                notice(pinned?"Pinned · Click the dot to unpin":"Unpinned");return;
            }
            if(label=="Dismiss (Esc)" || label=="Exit Quick Menu"){route(0);return;}
            if(label.StartsWith("Headphones,") || label.StartsWith("Speakers,")){
                data[7]=label.StartsWith("Speakers,")?1:0;route(home?DemoPage(category):Math.Max(0,DemoHome()));return;
            }
            if(label.StartsWith("Hide taskbar,") || label.StartsWith("Show taskbar,")){data[9]^=1;route(DemoPage(category));return;}
            if(label.StartsWith("Master Alt-F4,")){data[10]^=1;route(DemoPage(category));return;}
            if(label.StartsWith("Start with Windows,")){data[13]^=1;route(2);return;}
            if(label.StartsWith("Menu key,")){data[14]^=1;route(2);return;}
            if(label.StartsWith("Quit ") && !askingQuit){
                foreach(var pair in appButtons)if(pair.Value==b){ConfirmQuit(pair.Key);return;}
            }
            if(askingQuit){CancelPrompt();notice("Preview only. Your apps are still running.");return;}
            if(label.StartsWith("Make main display, ") || label.StartsWith("View ") || label.StartsWith("Save PNG,") || label.StartsWith("Copy to clipboard,")){
                RememberDemo();original();RestorePreviewPanel();return;
            }
            if(label=="Previous shortcuts" || label=="Next shortcuts" || label=="Previous apps" || label=="Next apps" ||
               label.StartsWith("Mute ") || label.StartsWith("Select ") ||
               label.Contains(" style") || label=="Reset") {
                // These select display-only controls or the memory-only audio bank in ExampleMode.
                original();RememberDemo();StopTimeout();return;
            }
            notice("Preview only   /   "+title.Split('\n')[0]);
        }
    }
    // The controls below are outside the app surface. The sample clock never
    // arms the app's dismiss timer or writes the live settings file.
    internal partial class Palette {
        readonly object debugToken=new object();
        Border debugBar;
        readonly DispatcherTimer debugTick=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(40)};
        readonly System.Diagnostics.Stopwatch debugClock=new System.Diagnostics.Stopwatch();
        readonly System.Diagnostics.Stopwatch sampleQuiet=new System.Diagnostics.Stopwatch();
        int seconds=IdleMs/1000;
        int ringWidth=2;
        double fraction=1,startingPoint=1;
        bool drawing,syncDebug;
        Slider scrub;
        TextBlock readout,colorCode;
        readonly string[] stages={"Normal","Warning","Critical"};
        readonly int[] selections={0,2,2};
        bool debugOpen;
        // Design values follow the host's temporary copy, including through
        // theme changes and hot reload. A reset always creates a new copy.
        void RestoreDebug(){
            if(data.Length<35 || data[25]==0)return;
            seconds=data[25];ringWidth=Math.Max(1,Math.Min(4,data[26]));
            for(int i=0;i<3;i++)selections[i]=data[27+i];
            examplePower.Mouse=data[30];examplePower.Headset=data[31];
            // The live host shares a fixed state buffer with the preview compiler.
            debugOpen=(data[32]&1)!=0;
            int look=data[32]>>1;
            selectionLook=look>=0 && look<=2?(SelectionLook)look:SelectionLook.Default;
            drawing=data[33]!=0;fraction=data[34]/1000.0;
        }
        void SaveDebug(){
            if(data.Length<35 || debugBar==null)return;
            data[25]=seconds;data[26]=ringWidth;
            for(int i=0;i<3;i++)data[27+i]=selections[i];
            data[30]=examplePower.Mouse.Value;data[31]=examplePower.Headset.Value;
            data[32]=(debugOpen?1:0)|((int)selectionLook<<1);
            data[33]=drawing?1:0;data[34]=(int)Math.Round(fraction*1000);
        }
        readonly Border[] dots=new Border[3],markers=new Border[3];
        readonly string[] shadeNames={"Accent",null,"Red","Mint","Blue","Iris","White"};
        string Shade(int id){
            if(SystemParameters.HighContrast)return RGB(SystemColors.HighlightColor);
            switch(id){
                case 1:case 2:return TimerShade(id);
                case 3:return Accent(1);
                case 4:return Light?"#0067C0":"#6BBDFF";
                case 5:return Accent(2);
                case 6:return Tint(White);
                default:return Accent(styleIndex);
            }
        }
        int Stage {get{return TimerStage(fraction);}}
        void BindPreviewTimer(FrameworkElement view){
            debugTick.Tick+=delegate{AdvanceDebug();};
            view.Loaded+=delegate{
                var host=Window.GetWindow(view);
                if(host==null)return;
                if(rememberLayout){
                    SaveLayout();
                    if(syncHostTab){syncHostTab=false;RememberDemo();route(DemoPage(category));}
                }
                host.Topmost=pinned;
                if(!drawing && timedPage && !pinned && !askingQuit)StartSampleClock();
            };
            view.Unloaded+=delegate{StopDebug();};
            // The interactive preview counts down to zero but never closes the editor.
            // Manual debug values stay still while the user inspects them.
            Action reset=delegate{
                if(drawing || pinned || !timedPage || askingQuit)return;
                fraction=1;StartSampleClock();
            };
            var last=System.Windows.Forms.Cursor.Position;
            view.PreviewMouseMove+=delegate(object sender,System.Windows.Input.MouseEventArgs e){
                // A panel resizing below a stationary pointer is not user input.
                var at=System.Windows.Forms.Cursor.Position;
                if(Math.Abs(at.X-last.X)>2 || Math.Abs(at.Y-last.Y)>2){last=at;MoveSamplePointer();}
            };
            view.PreviewMouseDown+=delegate{reset();};
            view.PreviewMouseWheel+=delegate{reset();};
            view.PreviewKeyDown+=delegate{reset();};
        }
        internal void MoveSamplePointer(){
            if(pinned || !timedPage || askingQuit || (drawing && !debugTick.IsEnabled))return;
            if(!sampleQuiet.IsRunning){
                if(debugClock.IsRunning)fraction=Math.Max(0,startingPoint-debugClock.Elapsed.TotalSeconds/seconds);
                debugClock.Reset();fraction=AfterPointerMove(fraction,seconds);
                PaintDebug();
            }
            sampleQuiet.Restart();
            if(!debugTick.IsEnabled)debugTick.Start();
        }
        internal void StopDebug(){debugTick.Stop();debugClock.Reset();sampleQuiet.Reset();}
        void PaintDebug(){
            int stage=Stage;
            Brush ink=Solid(Shade(selections[stage]));
            if(timerDot!=null && timedPage){
                if(timerDot.Thickness!=ringWidth)timerDot.Thickness=ringWidth;
                timerDot.Update(fraction,ink);
            }
            if(readout==null)return;
            readout.Text=pinned?"Pinned":(drawing?stages[stage]+"    ":"Timer    ")+(seconds*fraction).ToString("0.0")+" s";
            readout.Foreground=pinned?B(Mint):drawing?ink:B(Dim);
            colorCode.Text=Shade(selections[stage]);
            for(int i=0;i<3;i++){
                dots[i].Background=Solid(Shade(selections[i]));
                markers[i].Background=i==stage?ink:Brushes.Transparent;
            }
            scrub.Foreground=ink;
            syncDebug=true;try{scrub.Value=Math.Round(fraction*100);}finally{syncDebug=false;}
        }
        void SeekDebug(double part){
            StopDebug();fraction=part;drawing=true;PaintDebug();
        }
        void StartSampleClock(){
            if(pinned || !timedPage)return;
            if(fraction<=0)fraction=1;
            sampleQuiet.Reset();startingPoint=fraction;debugClock.Restart();
            if(!debugTick.IsEnabled)debugTick.Start();
        }
        void PlayDebug(){
            drawing=true;StartSampleClock();PaintDebug();
        }
        void AdvanceDebug(){
            if(sampleQuiet.IsRunning){
                if(sampleQuiet.ElapsedMilliseconds<MotionQuietMs)return;
                StartSampleClock();return;
            }
            fraction=Math.Max(0,startingPoint-debugClock.Elapsed.TotalSeconds/seconds);
            if(fraction<=0)StopDebug();
            PaintDebug();
        }
        Button DebugButton(FrameworkElement face,string name,Action click,bool bare=false){
            var control=ActionButton(face,name,click,bare?Panel:Cell,bare?Panel:Line,iconOnly:bare);
            control.Tag=debugToken;control.Height=30;control.ToolTip=name;return control;
        }
        static TextBlock CenterText(string text){
            var label=Label(text,13,White);label.HorizontalAlignment=HorizontalAlignment.Center;return label;
        }
        static Grid DebugRange(string title,int min,int max,int initial,string unit,Action<int> changed){
            var g=Columns(62,0,44);
            Place(g,0,Label(title,13,White));
            var target=Label(initial+unit,12,Dim);target.TextAlignment=TextAlignment.Right;
            var track=TrackSlider(title,min,initial,1);track.Maximum=max;
            track.ValueChanged+=delegate{int value=(int)track.Value;target.Text=value+unit;changed(value);};
            Place(g,1,track);Place(g,2,target);return g;
        }
        Grid SelectionOptions(){
            var row=Columns(120,0,6,0,6,0);
            row.Margin=new Thickness(0,5,0,0);
            Place(row,0,Label("Selected buttons",13,White));
            var marks=new Border[3];
            var options=new Button[3];
            Action update=delegate{
                for(int i=0;i<options.Length;i++){
                    bool active=i==(int)selectionLook;
                    marks[i].Background=active?B(Mint):Brushes.Transparent;
                    AutomationProperties.SetItemStatus(options[i],active?"Selected":"");
                }
            };
            for(int i=0;i<options.Length;i++){
                var look=(SelectionLook)i;
                var face=new Grid{Height=28};
                face.Children.Add(CenterText(look.ToString()));
                marks[i]=new Border{Height=2,Width=26,VerticalAlignment=VerticalAlignment.Bottom,
                    CornerRadius=new CornerRadius(1),Margin=new Thickness(0,0,0,1)};
                face.Children.Add(marks[i]);
                options[i]=DebugButton(face,look+" selection",delegate{
                    if(look==selectionLook)return;
                    selectionLook=look;
                    update();
                    RefreshActionView();
                });
                options[i].ToolTip=i==0?"Use solid highlights in the primary panel":i==1?
                    "Preview solid selections on placed panels":"Preview tinted panel selections";
                Place(row,1+i*2,options[i]);
            }
            update();return row;
        }
        Border DebugControls(){
            var stack=new StackPanel();
            var bar=Columns(88,0,-1);bar.Height=36;
            var options=new StackPanel{Visibility=debugOpen?Visibility.Visible:Visibility.Collapsed,Margin=new Thickness(8,0,8,8)};
            var face=Columns(20,0,18);
            Place(face,0,Glyph("tools",Dim,14));Place(face,1,CenterText("Debug"));
            var arrow=Glyph("next",Dim,10);arrow.RenderTransformOrigin=new Point(.5,.5);
            Place(face,2,arrow);
            Action setArrow=()=>arrow.RenderTransform=new RotateTransform(options.Visibility==Visibility.Visible?-90:90);
            var toggle=DebugButton(face,"Debug",delegate{
                debugOpen=!debugOpen;
                options.Visibility=debugOpen?Visibility.Visible:Visibility.Collapsed;
                if(debugOpen && !drawing)SeekDebug(1);
                setArrow();
            },true);
            setArrow();Place(bar,0,toggle);
            readout=Label("",13,Dim);readout.Margin=new Thickness(0,0,9,0);Place(bar,2,readout);
            stack.Children.Add(bar);stack.Children.Add(options);
            var playback=Columns(70,5,70,5,62,12,0);
            Place(playback,0,DebugButton(CenterText("Play"),"Play timer",PlayDebug));
            Place(playback,2,DebugButton(CenterText("Pause"),"Pause timer",delegate{if(debugTick.IsEnabled)AdvanceDebug();StopDebug();}));
            Place(playback,4,DebugButton(CenterText("Reset"),"Reset timer",()=>SeekDebug(1)));
            scrub=TrackSlider("Timer remaining",0,100,1);
            scrub.ValueChanged+=delegate{if(!syncDebug)SeekDebug(scrub.Value/100);};
            Place(playback,6,scrub);options.Children.Add(playback);
            var stagesRow=Columns(0,6,0,6,0);stagesRow.Margin=new Thickness(0,6,0,3);
            for(int i=0;i<3;i++){
                int item=i;
                var stageFace=new Grid{Height=28};
                var inner=Columns(12,7,-1);inner.HorizontalAlignment=HorizontalAlignment.Center;
                dots[i]=new Border{Width=10,Height=10,CornerRadius=new CornerRadius(5)};
                Place(inner,0,dots[i]);Place(inner,2,CenterText(stages[i]));
                stageFace.Children.Add(inner);
                markers[i]=new Border{HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Bottom,
                    Height=2,Width=26,Margin=new Thickness(0,0,0,1)};
                stageFace.Children.Add(markers[i]);
                var jump=DebugButton(stageFace,"Timer "+stages[i].ToLowerInvariant(),()=>SeekDebug(item==0?.8:item==1?.3:.1));
                jump.ToolTip=stages[i]+(i==0?" · above 35%":i==1?" · 16–35%":" · 15% or less");
                Place(stagesRow,2*i,jump);
            }
            options.Children.Add(stagesRow);
            var colorsRow=Columns(62,0,-1);colorsRow.Height=34;
            Place(colorsRow,0,Label("Color",13,White));
            var shades=new StackPanel{Orientation=Orientation.Horizontal};
            for(int i=0;i<shadeNames.Length;i++){
                if(shadeNames[i]==null)continue;
                int swatch=i;
                var spot=new Border{Width=16,Height=16,CornerRadius=new CornerRadius(8),Background=Solid(Shade(i))};
                var change=DebugButton(spot,shadeNames[i]+" timer color",delegate{
                    StopDebug();selections[Stage]=swatch;drawing=true;PaintDebug();
                },true);
                change.ToolTip=shadeNames[i]+"  "+Shade(i);change.Width=34;shades.Children.Add(change);
            }
            Place(colorsRow,1,shades);colorCode=Label("",13,Dim);Place(colorsRow,2,colorCode);options.Children.Add(colorsRow);
            var measures=Columns(0,22,0);
            Place(measures,0,DebugRange("Duration",1,30,seconds," s",v=>{
                bool running=debugTick.IsEnabled;seconds=v;
                if(running)PlayDebug();else PaintDebug();
            }));
            Place(measures,2,DebugRange("Ring",1,4,ringWidth," px",v=>{
                ringWidth=v;drawing=true;PaintDebug();
            }));
            options.Children.Add(measures);
            var powerRow=Columns(0,22,0);
            Place(powerRow,0,DebugRange("Mouse",0,100,examplePower.Mouse.Value,"%",v=>{examplePower.Mouse=v;ShowPower();}));
            Place(powerRow,2,DebugRange("Headset",0,100,examplePower.Headset.Value,"%",v=>{examplePower.Headset=v;ShowPower();}));
            options.Children.Add(powerRow);
            options.Children.Add(DebugRange("Running",0,5,Enumerable.Range(0,5).Count(i=>(exampleClients&(1<<i))!=0)," apps",v=>{
                exampleClients=(1<<v)-1;
                if(home && !askingQuit && HasSection(Category.Shortcuts))RefreshActionView();
            }));
            options.Children.Add(SelectionOptions());
            PaintDebug();
            return new Border{Child=stack,Background=B(Panel),
                CornerRadius=new CornerRadius(7),Padding=new Thickness(6,0,6,0),Margin=new Thickness(0,8,0,0)};
        }
    }
    public sealed class Surface : IDisposable {
        Palette palette;
        bool mica;
        public void SetMica(bool enabled){mica=enabled;}
        public bool Promote(string name){return palette!=null && palette.TestPromotion(name);}
        public bool Drop(string name,bool add){return palette!=null && palette.TestPromotion(name,add);}
        public bool PairRight(string name){return palette!=null && palette.TestPromotion(name,true,true);}
        public void PreviewMove(){if(palette!=null)palette.MoveSamplePointer();}
        public bool PreviewDrag(string name,double x,double y){return palette!=null && palette.PreviewDrag(name,x,y);}
        public bool PreviewRelease(bool cancel){return palette!=null && palette.PreviewRelease(cancel);}
        public bool PreviewBlank(double x,double y){return palette!=null && palette.PreviewBlank(x,y);}
        public bool CancelPicker(){return palette!=null && palette.CancelDemoPicker();}
        public static void UseIsolatedProfile(string path){
            if(Application.Current.MainWindow!=null && Application.Current.MainWindow.GetType().Name=="LiveWindow")
                throw new InvalidOperationException("The live preview is already running.");
            AppData.UseTestFolder(path);
            Application.Current.Properties.Remove("QuickMenu.Live.LayoutReady");
        }
        public static void SimulateRestart(){
            if(!AppData.Isolated)throw new InvalidOperationException();
            Application.Current.Properties.Remove("QuickMenu.Live.LayoutReady");
        }
        public double LimitHeight(double room){return palette.LimitDemoHeight(room);}
        public FrameworkElement Make(int page,bool light,int[] state,Action<int> route,Action<string> info){
            Palette.SetPreviewTheme(light);
            var mode=page==5?Compact.Metrics:page==6?Compact.Apps:Compact.Full;
            palette=new Palette(true,mode,null);
            palette.PreviewBackdrop(mica);
            palette.BuildPreview(page,state,route,info);
            return palette.DetachPreview();
        }
        public void Dispose(){if(palette!=null){palette.StopDebug();palette.RememberDemo();palette.Quit();palette=null;}}
        public void Remember(){if(palette!=null)palette.RememberDemo();}
    }
}
