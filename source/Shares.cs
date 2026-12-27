using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using F=System.Windows.Forms;

namespace QuickMenu {
    internal enum Compact { Full, Metrics, Apps }
    internal partial class Palette {
        readonly Compact compact;
        Palette widget,mainMenu;
        int selectedMetric=1;
        readonly Dictionary<Client,TextBlock> appShares=new Dictionary<Client,TextBlock>();
        readonly List<ColumnDefinition> bands=new List<ColumnDefinition>();
        readonly List<Border> segments=new List<Border>();
        readonly List<Client> shown=new List<Client>();
        static readonly string[] ShareColors={"#658FD5","#2DA390","#9276C7","#D69841","#C87192","#8D9E4F"};
        TextBlock shareTitle,otherLabel;
        // All segments share one clock. The weights always sum to 100, even
        // when a second click reverses an unfinished transition.
        internal sealed class UsageBar : Grid {
            static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(
                "Progress",typeof(double),typeof(UsageBar),new PropertyMetadata(1d,
                (sender,args)=>((UsageBar)sender).Draw((double)args.NewValue)));
            double[] start,target;
            internal Border OtherBand;
            internal double OtherOpacity;
            double fromOpacity;
            internal UsageBar(){
                AutomationProperties.SetName(this,"Usage bar");
                Unloaded+=delegate{Finish();};
            }
            void Draw(double t){
                if(target==null)return;
                if(OtherBand!=null)OtherBand.Opacity=fromOpacity+(OtherOpacity-fromOpacity)*t;
                for(int i=0;i<target.Length;i++){
                    double value=t>=1?target[i]:start[i]+(target[i]-start[i])*t;
                    ColumnDefinitions[i].Width=new GridLength(Math.Max(0,value),GridUnitType.Star);
                }
            }
            internal void Finish(){
                BeginAnimation(ProgressProperty,null);
                Draw(1);
            }
            internal void UpdateBands(double[] weights,bool animate){
                if((animate || (double)GetValue(ProgressProperty)<1) && MotionEnabled && IsVisible && PresentationSource.FromVisual(this)!=null){
                    Interpolate(weights);
                }else{
                    target=weights;Finish();
                }
            }
            internal void Interpolate(double[] weights){
                if(OtherBand!=null)fromOpacity=OtherBand.Opacity;
                start=ColumnDefinitions.Cast<ColumnDefinition>().Select(c=>c.Width.Value).ToArray();
                target=weights;
                double distance=weights.Select((v,i)=>Math.Abs(v-start[i])).Sum()/200;
                var slide=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(170+120*Math.Sqrt(Math.Min(1,distance)))){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},
                    FillBehavior=FillBehavior.Stop
                };
                BeginAnimation(ProgressProperty,slide,HandoffBehavior.SnapshotAndReplace);
                Draw(0);
            }
        }
        Button usageView;
        UsageBar usageBar;
        bool animateUsage;
        bool totalUsage,usagePersistent,usageWriteFailed,metricAppsHidden;
        void ToggleMetricApps(){
            if(compact!=Compact.Metrics || busy || askingQuit || closing)return;
            var owner=mainMenu??this;
            owner.metricAppsHidden=!owner.metricAppsHidden;
            if(owner.usagePersistent && !LayoutStore.SaveMetricHidden(owner.testing,owner.metricAppsHidden))
                error="Shortcuts changed for this session only.";
            bool focus=InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            RefreshActionView();
            if(focus && pinnedShortcutsSwitch!=null)pinnedShortcutsSwitch.Focus();
        }
        Button pinnedShortcutsSwitch;
        void LoadUsageView(bool preview){
            usagePersistent=true;usagePreview=preview;
            totalUsage=LayoutStore.ReadTotal(preview);metricAppsHidden=LayoutStore.ReadMetricHidden(preview);
        }
        const string UsageUnsaved="View not saved";
        bool usagePreview,savingTotal;
        Task<bool> usageSave;
        // The main palette owns the preference even for a pinned widget.
        // Only immutable bools leave the dispatcher. During an outstanding
        // write, successive reversals collapse to the final requested value.
        async void SaveUsageView(){
            if(usageSave!=null)return;
            bool ok;
            do {
                bool value=savingTotal=totalUsage;
                var write=usageSave=Task.Run(()=>LayoutStore.SaveTotal(false,value));
                ok=await write;
                if(usageSave!=write)return; // Quit drained it.
                usageSave=null;
            }while(savingTotal!=totalUsage);
            if(!ok){
                usageWriteFailed=true;
                if(otherLabel!=null)otherLabel.Text=UsageUnsaved;
                if(widget!=null && widget.otherLabel!=null)widget.otherLabel.Text=UsageUnsaved;
            }
        }
        void FlushUsageView(){
            if(usageSave==null)return;
            // Wait only for file I/O, never for a UI continuation.
            bool ok=usageSave.GetAwaiter().GetResult();
            usageSave=null;
            if(!ok || savingTotal!=totalUsage)LayoutStore.SaveTotal(false,totalUsage);
        }
        void ToggleUsageView(){
            if(!home || busy || askingQuit || usageView==null)return;
            var owner=mainMenu??this;
            owner.totalUsage=!owner.totalUsage;
            owner.usageWriteFailed=owner.usagePersistent && owner.usagePreview && !LayoutStore.SaveTotal(true,owner.totalUsage);
            if(owner.usagePersistent && !owner.usagePreview)owner.SaveUsageView();
            owner.UpdateUsageView();
            if(owner.widget!=null && owner.widget!=owner)owner.widget.UpdateUsageView();
            if(this!=owner && this!=owner.widget)UpdateUsageView();
            RestartTimeout();
        }
        void UpdateUsageView(){
            animateUsage=true;
            try {PaintSample();}finally{animateUsage=false;}
        }
        int displayedClients;
        void ClearShares(){
            appShares.Clear();bands.Clear();segments.Clear();shown.Clear();
            if(usageBar!=null)usageBar.Finish();
            shareTitle=otherLabel=null;usageView=null;usageBar=null;
        }
        void PinPart(Compact choice) {
            if(testing || compact!=Compact.Full)return;
            if(widget!=null && widget.busy)return;
            if(widget!=null && widget.IsVisible && widget.compact==choice) {
                widget.Dismiss();Home();return;
            }
            if(widget!=null)widget.Quit();
            if(pinned)ChangePin();
            var top=PointToScreen(new Point(0,0));
            widget=new Palette(false,choice,this);
            widget.parked=new System.Drawing.Point((int)top.X,(int)top.Y);
            widget.selectedMetric=selectedMetric;
            Dismiss();widget.Open();
        }
        void RefreshWidget() {
            if(widget==null || !widget.IsVisible || widget.busy)return;
            widget.ApplyOpacity(opacityPercent,false);widget.ApplyButtonOpacity(buttonOpacity,false);
            widget.ApplySurface();widget.Home();
        }
        void MiniHome(string notice,int? knownClients=null) {
            Start(true);
            pinned=true;surface.BorderBrush=B("#4C9B85");
            var bar=Columns(32,0,-1,35);bar.Height=33;bar.Margin=new Thickness(0,-4,0,8);
            Place(bar,0,TimerButton());
            var drag=Columns(0,24);drag.Background=Brushes.Transparent;drag.Cursor=Cursors.SizeAll;
            drag.MouseLeftButtonDown+=DragTitle;AutomationProperties.SetHelpText(drag,"Drag to move · Double-click to unpin");
            Place(drag,1,Glyph("grip",Dim,18));Place(drag,0,Label(compact==Compact.Apps?"Apps":"Metrics",16,White,true));
            Place(bar,1,drag);
            if(compact==Compact.Apps){
                var pick=Columns(52,52,52);
                for(int i=0;i<3;i++){int k=i;Place(pick,k,TextAction(ResourceNames[k],"Select "+ResourceNames[k],()=>SelectMetric(k),k==selectedMetric));}
                Place(bar,2,pick);
            }
            if(compact==Compact.Metrics){
                bool enabled=!(mainMenu??this).metricAppsHidden;
                var content=Columns(-1,8,40);
                Place(content,0,Label("Shortcuts",12,White));Place(content,2,SwitchVisual(enabled));
                var toggle=ActionButton(content,"Toggle pinned shortcuts",ToggleMetricApps,Panel,Panel);
                toggle.Height=30;toggle.Padding=new Thickness(7,0,7,0);toggle.Margin=new Thickness(4,0,6,0);
                toggle.Tag=actionEditorToken;AutomationProperties.SetItemStatus(toggle,enabled?"On":"Off");
                AutomationProperties.SetHelpText(toggle,enabled?"Hide shortcuts in pinned Metrics":"Show shortcuts in pinned Metrics");
                pinnedShortcutsSwitch=toggle;Place(bar,2,toggle);
            }
            Place(bar,3,Small("back","Back",ChangePin));body.Children.Add(bar);
            if(compact==Compact.Metrics)ResourceStrip();
            if(compact!=Compact.Metrics || !(mainMenu??this).metricAppsHidden)
                DrawApps(ExampleMode?exampleClients:(knownClients??Desktop.Clients()));
            if(!String.IsNullOrWhiteSpace(notice))body.Children.Add(Label(notice,12,Mint));
            Finish();
        }
        void SelectMetric(int index) {
            selectedMetric=index;
            if(mainMenu!=null) {
                mainMenu.selectedMetric=index;
                if(mainMenu.IsVisible && mainMenu.home)mainMenu.PaintSample();
            }
            if(widget!=null && widget.IsVisible && !widget.busy && !widget.askingQuit && widget.selectedMetric!=index)widget.SelectMetric(index);
            if(compact==Compact.Apps){Home();return;}
            PaintSample();RestartTimeout();
        }
        Button PartButton(Compact kind) {
            bool on=widget!=null && widget.IsVisible && widget.compact==kind;
            string action=(on?"Unpin ":"Pin ")+kind.ToString().ToLowerInvariant();
            var label=Columns(22,-1);label.HorizontalAlignment=HorizontalAlignment.Center;
            Place(label,0,Glyph("pin",Mint,14));Place(label,1,Label(action,12,Mint,true));
            var b=ActionButton(label,action,()=>PinPart(kind),Panel,Panel);
            b.Height=28;b.ToolTip=on?"Close the pinned panel":"Keep just this section on top";return b;
        }
        void PerformanceSection() {
            BeginGroup(HomeGroup.Performance);
            var header=Columns(0,112);header.Height=28;header.Margin=new Thickness(0,2,0,4);
            Place(header,0,GroupHandle(HomeGroup.Performance,"Performance"));Place(header,1,PartButton(Compact.Metrics));
            body.Children.Add(header);ResourceStrip();
        }
        void ShortcutSection(int clients) {
            BeginGroup(HomeGroup.Shortcuts);
            displayedClients=clients;
            var shortcuts=Columns(0,84);shortcuts.Height=28;shortcuts.Margin=new Thickness(0,2,0,4);
            Place(shortcuts,0,GroupHandle(HomeGroup.Shortcuts,"Shortcuts"));
            Place(shortcuts,1,TextAction("Manage","Manage apps",AppSettingsPage));
            body.Children.Add(shortcuts);
            if(choosingApp)DrawPinChoices(clients);else DrawApps(clients);
        }
        void AppSettingsPage(){AppSettings();}
        void DrawApps(int clients) {
            displayedClients=clients;
            shown.AddRange((mainMenu??this).priority.Visible(clients));
            var meter=new StackPanel();
            var caption=Columns(-1,21,0,-1);caption.Height=24;
            shareTitle=Label("",12,Dim);Place(caption,0,shareTitle);
            Place(caption,1,Glyph("usageSwap",Mint,13));
            otherLabel=Label("",12,Dim);Place(caption,3,otherLabel);
            meter.Children.Add(caption);
            var bar=usageBar=new UsageBar{Height=5,ClipToBounds=true};
            // Keep unused capacity separate from Windows and unattributed load.
            for(int i=0;i<=shown.Count+1;i++){
                var column=new ColumnDefinition{Width=new GridLength(i==shown.Count?1:0,GridUnitType.Star)};
                var band=new Border{Background=B(i<shown.Count?ShareColors[i]:Line),CornerRadius=new CornerRadius(2)};
                ToolTipService.SetIsEnabled(band,false);
                // App data starts at the left edge. Only the trailing capacity
                // column opens and closes as the used portion changes width.
                bar.ColumnDefinitions.Add(column);
                if(i==shown.Count){bar.OtherBand=band;band.Background=Solid(Blend(Tint(Line),Tint(Dim),.57));}
                bands.Add(column);segments.Add(band);Place(bar,i,band);
            }
            meter.Children.Add(new Border{CornerRadius=new CornerRadius(2),Background=B(Line),
                Margin=new Thickness(0,0,0,4),Child=bar});
            usageView=ActionButton(meter,"Toggle usage view",ToggleUsageView,Panel,Panel);
            usageView.Tag=actionEditorToken;usageView.Cursor=Cursors.Hand;
            usageView.Margin=new Thickness(-1,0,-1,3);body.Children.Add(usageView);
            DrawAppTiles(clients,shown);
        }
        void DrawAppTiles(int clients,IList<Client> apps){
            var tiles=new Grid();
            for(int col=0;col<Math.Max(AppPriority.Slots,apps.Count);col++) {
                if(col>0)tiles.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(8)});
                tiles.ColumnDefinitions.Add(new ColumnDefinition());
            }
            int index=0;
            foreach(Client key in apps) {
                int k=index++;var app=key;
                bool running=(clients&(1<<(int)app))!=0;
                string name=Launcher.Name(app);
                string title=(running?"Quit ":"Open ")+name;
                var face=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                face.Children.Add(ClientIcon(app,28));
                var line=Columns(12,-1);line.HorizontalAlignment=HorizontalAlignment.Center;
                var dot=new Border{Width=7,Height=7,Background=B(ShareColors[k]),CornerRadius=new CornerRadius(4)};
                if(running)Place(line,0,dot);
                else line.ColumnDefinitions[0].Width=new GridLength(0);
                var pct=Label(running?"-":"",12,Dim);
                line.Margin=new Thickness(0,4,0,0);
                if(!running)line.Visibility=Visibility.Collapsed;
                Place(line,1,pct);face.Children.Add(line);
                appShares.Add(app,pct);
                Button tile=null;
                tile=ActionButton(face,title,()=>AppPressed(app,tile),Cell,Line,iconOnly:true);
                tile.Tag=AppIdentity(app);
                tile.Height=64;tile.ToolTip=title;ToolTipService.SetInitialShowDelay(tile,240);
                appButtons[app]=tile;AttachAppPinMenu(tile,app,running);Place(tiles,2*k,tile);
            }
            for(int k=apps.Count;k<AppPriority.Slots;k++){
                if(compact!=Compact.Full){
                    var dash=Label("\u2014",14,Dim);
                    dash.TextAlignment=TextAlignment.Center;
                    var empty=SettingsCard(dash);
                    empty.Height=64;
                    Place(tiles,2*k,empty);
                    continue;
                }
                var face=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                face.Children.Add(Glyph("add",Dim,20));
                var text=Label("Pin app",12,Dim);text.TextAlignment=TextAlignment.Center;
                text.Margin=new Thickness(0,5,0,0);face.Children.Add(text);
                var tile=ActionButton(face,"Pin app in slot "+(k+1),PickApp,Cell,Line);
                tile.Tag=actionEditorToken;
                tile.Height=64;Place(tiles,2*k,tile);
            }
            body.Children.Add(tiles);
        }
        static string PercentPart(double value){
            if(value<0 || Double.IsNaN(value))return "–";
            if(value>0 && value<.1)return "<0.1%";
            return value.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"%";
        }
        internal static double[] Portions(double[] raw) {
            double scale=Math.Max(100,raw.Sum(x=>Math.Max(0,x)));
            double[] result=new double[raw.Length+1];
            for(int i=0;i<raw.Length;i++)result[i]=100*Math.Max(0,raw[i])/scale;
            result[raw.Length]=Math.Max(0,100-result.Sum());
            return result;
        }
        static string LargestContributors(Sample data,HashSet<string> mapped,int k,double factor) {
            // The tooltip needs only four rows. Ignore small or noncompetitive
            // shares before hashing names. Strict comparison keeps ties stable.
            var best=new Usage[4];
            int count=0;
            foreach(var app in data.Apps.Values) {
                double value=app.Share[k];
                if(!(value>=.1) || (count==best.Length && value<=best[count-1].Share[k]) ||
                    mapped.Contains(app.Name))continue;
                int pos=Math.Min(count,best.Length-1);
                while(pos>0 && value>best[pos-1].Share[k]) {
                    best[pos]=best[pos-1];
                    pos--;
                }
                best[pos]=app;
                if(count<best.Length)count++;
            }
            if(count==0)return "";
            var lines=new string[count];
            for(int i=0;i<count;i++){
                var app=best[i];
                string name=System.IO.Path.IsPathRooted(app.Name)?Catalog.Display(app.Name):app.Name;
                lines[i]=name+"   "+PercentPart(app.Share[k]*factor);
            }
            return "\n\nLargest measured contributors\n"+String.Join("\n",lines);
        }
        void PaintShares(Sample data) {
            if(shareTitle==null)return;
            int k=selectedMetric;
            var owner=mainMenu??this;
            bool total=owner.totalUsage;
            bool known=data.Load[k]>=0 && !Double.IsInfinity(data.Load[k]);
            double load=known?Math.Min(100,data.Load[k]):0;
            bool available=load>0 && (k!=2 || data.GpuShares);
            double factor=total?load/100:1;
            string name=ResourceNames[k];
            var mapped=available?new HashSet<string>(StringComparer.OrdinalIgnoreCase):null;
            var raw=new double[shown.Count];
            for(int i=0;i<shown.Count;i++){
                Client app=shown[i];Usage row;
                string key=Catalog.Custom(app)?Catalog.PathFor(app):app.ToString();
                bool running=(displayedClients&(1<<(int)app))!=0;
                if(available && running)mapped.Add(key);
                raw[i]=available && running && data.Apps.TryGetValue(key,out row) ? row.Share[k] : -1;
            }
            var parts=Portions(raw);
            for(int i=0;i<parts.Length;i++)parts[i]*=factor;
            double free=total && known?100-load:0;
            usageBar.OtherOpacity=total && known?1:0;
            // No reading is different from an idle machine. Show only a neutral track.
            if(total && !known)parts[shown.Count]=100;
            usageBar.UpdateBands(parts.Concat(new[]{free}).ToArray(),animateUsage);
            string help=k==1?"Private resident memory":k==0?"CPU time":"Busiest GPU engine · "+data.Engine;
            string pending=recent==null?"Measuring "+name+"…":name+" sample pending";
            shareTitle.Text=total?name+" total":available?"Share of "+name+" in use":!known?pending:
                load==0?"No measurable "+name+" activity":"Per-app "+name+" unavailable";
            string used=k==1 && data.RamTotal>0?Bytes(data.RamUsed)+" / "+Bytes(data.RamTotal)+"   ·   ":"";
            otherLabel.Text=total?(known?used+PercentPart(load)+" used":pending):
                available?"Other  "+PercentPart(parts.Last()):"";
            if(owner.usageWriteFailed)otherLabel.Text=UsageUnsaved;
            string action=total?"Show share of current usage":"Show usage out of total capacity";
            AutomationProperties.SetHelpText(usageView,action+". "+help);
            AutomationProperties.SetItemStatus(usageView,shareTitle.Text+", "+otherLabel.Text+
                (total && known?", "+PercentPart(free)+" unused":""));
            shareTitle.ToolTip=help;
            string otherHelp="Windows, apps off this page and unattributed use"+(k==1?", including shared memory":"");
            if(available)otherHelp+=LargestContributors(data,mapped,k,factor);
            otherLabel.ToolTip=otherHelp;ToolTipService.SetInitialShowDelay(otherLabel,200);
            for(int i=0;i<parts.Length;i++) {
                if(i==shown.Count){segments[i].ToolTip=otherLabel.ToolTip;continue;}
                var app=shown[i];string pct=PercentPart(raw[i]<0?-1:parts[i]);
                string label=Launcher.Name(app);
                bool running=(displayedClients&(1<<(int)app))!=0;
                if(running)appShares[app].Text=pct;
                segments[i].ToolTip=label+" · "+pct;
                string key=Catalog.Custom(app)?Catalog.PathFor(app):app.ToString();
                Usage usage;
                string detail=k==1 && data.Apps.TryGetValue(key,out usage) && usage.Bytes>0?"   ·   "+Bytes(usage.Bytes):"";
                string share=raw[i]<0?"":pct+(total?" of total "+name:" of "+name+" in use")+detail;
                string tip=running?"Quit "+label+(share==""?"":"\n"+share):"Open "+label;
                appButtons[app].ToolTip=tip;AutomationProperties.SetName(appButtons[app],tip);
            }
        }
    }
}
