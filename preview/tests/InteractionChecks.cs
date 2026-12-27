using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// Exercises the same public bridge as the live host. No desktop input is sent.
public static class InteractionChecks {
    // The standalone pages each open a single tab. Page zero opens two.
    static readonly int[] primaryPages={11,10,3,9};
    static readonly string[] sections={"System","Quick actions","Performance","Shortcuts"};
    static readonly string[] tabNames=sections.Select(name=>name+" tab").ToArray();
    static readonly string[] markers={"Sound settings","More actions,","Pin metrics","Manage apps"};
    static readonly string[] quickActions={"Display options,","Master Alt-F4,","Screenshot options,","Hide taskbar,","Mic settings options,"};
    static readonly string[] moreActions={"Task Manager","Downloads","Screenshots","Notepad","G HUB","Game Mode","Power mode","Settings",
        "PushFPS","Keyboard"};
    const string manageActions="Manage actions";
    static readonly string[] removedSettings={"Night light settings","Bluetooth settings","Network settings","Display settings"};
    static readonly string[] shotModes={"Area screenshot","Window screenshot","Display screenshot","All screens screenshot"};
    static Color? WindowsAccent() {
        object value=Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent","AccentColorMenu",null);
        if(value==null)return null;
        // Explorer stores the DWORD as AABBGGRR. The control fill is opaque.
        int bgr=(int)value;
        return Color.FromRgb((byte)(bgr&255),(byte)((bgr>>8)&255),(byte)((bgr>>16)&255));
    }
    static double Linear(byte channel){
        double s=channel/255.0;
        return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);
    }
    static Color ExpectedTint(Color accent,bool light){
        // The original palette takes the first 10% blend step that clears the theme threshold.
        int endpoint=light?0:255;
        for(int step=0;step<=10;step++){
            double t=step*.1;
            Func<byte,byte> mix=c=>(byte)Math.Round(c*(1-t)+endpoint*t);
            Color shade=Color.FromRgb(mix(accent.R),mix(accent.G),mix(accent.B));
            double luminance=.2126*Linear(shade.R)+.7152*Linear(shade.G)+.0722*Linear(shade.B);
            if(light?luminance<.136:luminance>.39)return shade;
        }
        throw new InvalidOperationException("No suitable Windows accent tint");
    }
    sealed class Demo : IDisposable {
        readonly IDisposable instance;
        internal readonly FrameworkElement root;
        internal int target=-1;
        internal string lastNotice;
        internal Demo(Type surface,int page,bool light,int[] state) {
            instance=(IDisposable)Activator.CreateInstance(surface);
            Action<int> go=number=>target=number;
            Action<string> note=text=>lastNotice=text;
            try {
                root=(FrameworkElement)surface.GetMethod("Make").Invoke(instance,new object[]{page,light,state,go,note});
                Layout();
            } catch { instance.Dispose(); throw; }
        }
        internal void Layout() {
            root.Measure(new Size(root.Width,double.PositiveInfinity));
            root.Arrange(new Rect(new Point(),root.DesiredSize));root.UpdateLayout();
        }
        internal void Remember(){instance.GetType().GetMethod("Remember").Invoke(instance,null);}
        internal void MovePointer(){instance.GetType().GetMethod("PreviewMove").Invoke(instance,null);Layout();}
        internal bool Promote(string name){
            target=int.MinValue;
            bool changed=(bool)instance.GetType().GetMethod("Promote").Invoke(instance,new object[]{name});
            Layout();return changed && target==int.MinValue;
        }
        internal bool Drop(string name,bool add){
            target=int.MinValue;
            bool changed=(bool)instance.GetType().GetMethod("Drop").Invoke(instance,new object[]{name,add});
            Layout();
            if(target!=int.MinValue)throw new Exception("Drop navigated away from "+name);
            return changed;
        }
        internal bool PairRight(string name){
            target=int.MinValue;
            bool changed=(bool)instance.GetType().GetMethod("PairRight").Invoke(instance,new object[]{name});
            Layout();
            if(target!=int.MinValue)throw new Exception("Pairing navigated away from "+name);
            return changed;
        }
        internal bool TryDrag(string name,double x,double y){
            target=int.MinValue;
            bool held=(bool)instance.GetType().GetMethod("PreviewDrag").Invoke(instance,new object[]{name,x,y});
            Layout();
            if(target!=int.MinValue)throw new Exception("Dragging "+name+" navigated away");
            return held;
        }
        internal void Drag(string name,double x,double y){
            if(!TryDrag(name,x,y))throw new Exception("Could not drag "+name+" in place");
        }
        internal bool Release(bool cancel=false){
            target=int.MinValue;
            bool changed=(bool)instance.GetType().GetMethod("PreviewRelease").Invoke(instance,new object[]{cancel});
            Layout();
            if(target!=int.MinValue)throw new Exception("Releasing a tile navigated away");
            return changed;
        }
        internal Canvas DragLayer(){
            return Elements(root).OfType<Canvas>().Single(c=>c.ClipToBounds && !c.IsHitTestVisible);
        }
        internal void CheckDropCue(string label,Rect target,Action<bool,string> check){
            var mark=DragLayer().Children.OfType<Border>().Single(b=>b.Child==null && b.BorderBrush!=null);
            check(mark.Visibility==Visibility.Visible && HasText(label),"label for "+label);
            var area=Bounds(mark);
            check(mark.BorderThickness==new Thickness(0,0,0,3) && Math.Abs(area.Left-target.Left)<1 &&
                Math.Abs(area.Width-target.Width)<1 && Math.Abs(area.Bottom-target.Bottom)<1 &&
                area.Height>target.Height/2,label+" highlights the full card and its entire bottom edge");
            var color=((SolidColorBrush)mark.BorderBrush).Color;
            if(!SystemParameters.HighContrast){
                var fill=mark.Background as SolidColorBrush;
                check(color.G>color.R && color.G>color.B && fill!=null && fill.Color==color &&
                    fill.Opacity>0 && fill.Opacity<.2,"green edge and subtle matching fill for "+label);
            }else check(color==SystemColors.HighlightColor,"high contrast drop target");
        }
        internal int CardCount(){
            return Elements(root).OfType<Grid>().Count(g=>{
                string name=AutomationProperties.GetName(g);
                return name.StartsWith("Large view, ") || name.StartsWith("Medium view, ");
            });
        }
        internal void CheckGrip(Button tile,Action<bool,string> check){
            if(!AutomationProperties.GetName(tile).Contains(" options,")){
                check(!Elements(tile).Any(e=>e.Name=="ActionGrip"),AutomationProperties.GetName(tile)+" has no panel grip");
                return;
            }
            var grip=Elements(tile).OfType<Grid>().Single(g=>g.Name=="ActionGrip");
            var dots=Elements(grip).OfType<Border>().Select(b=>Bounds(b)).ToArray();
            check(!grip.IsHitTestVisible && grip.ActualWidth>grip.ActualHeight && Bounds(tile).Contains(Bounds(grip)) &&
                dots.Length==6 && dots.Select(d=>d.Top).Distinct().Count()==2 && dots.Select(d=>d.Left).Distinct().Count()==3 &&
                dots.All(d=>d.Width>0 && d.Height>0),"draggable tile has a horizontal two-by-three dot grip");
        }
        internal Rect PanelBounds(string name){
            return Bounds(Elements(root).OfType<Grid>().Single(g=>AutomationProperties.GetName(g)==name));
        }
        internal bool CancelPicker(){return (bool)instance.GetType().GetMethod("CancelPicker").Invoke(instance,null);}
        internal double Limit(double height){
            double result=(double)instance.GetType().GetMethod("LimitHeight").Invoke(instance,new object[]{height});
            Layout();return result;
        }
        public void Dispose(){instance.Dispose();}
        static IEnumerable<FrameworkElement> Elements(DependencyObject parent) {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
                var item=VisualTreeHelper.GetChild(parent,i);
                var e=item as FrameworkElement;
                if(e!=null && e.Visibility!=Visibility.Visible)continue;
                if(e!=null)yield return e;
                foreach(var child in Elements(item))yield return child;
            }
        }
        internal T Find<T>(string prefix) where T:Control {
            var found=Elements(root).OfType<T>().Where(c=>AutomationProperties.GetName(c).StartsWith(prefix,StringComparison.Ordinal)).ToArray();
            if(found.Length!=1)throw new Exception("Expected one "+prefix+", found "+found.Length);
            return found[0];
        }
        internal int NamedControls<T>(string name) where T:Control {
            return Elements(root).OfType<T>().Count(c=>AutomationProperties.GetName(c)==name);
        }
        internal Button NamedButton(string name){
            var found=Elements(root).OfType<Button>().Where(b=>AutomationProperties.GetName(b)==name).ToArray();
            if(found.Length!=1)throw new Exception("Expected one button named "+name+", found "+found.Length);
            return found[0];
        }
        internal Button Launcher(string name,Action<bool,string> check){
            var tile=NamedButton(name);
            check(tile.IsEnabled,name+" is an enabled launcher");
            check(tile.Content is StackPanel && !Elements(tile).Any(e=>e.Name=="ActionGrip"),
                name+" has a plain launcher face without a grip");
            return tile;
        }
        internal void SetLauncherPin(string name,bool pin,Action<bool,string> check){
            var menu=Launcher(name,check).ContextMenu;
            string label=pin?"Pin to Quick actions":"Unpin from Quick actions";
            check(menu!=null && menu.Items.Count==2,name+" has pin and hide commands");
            var entry=menu.Items[0] as MenuItem;
            check(entry!=null && (entry.Header as string)==label && entry.Command!=null &&
                entry.Command.CanExecute(entry.CommandParameter),name+" offers "+label);
            var hide=menu.Items[1] as MenuItem;
            check(hide!=null && (hide.Header as string)=="Hide action" && hide.Command!=null &&
                hide.Command.CanExecute(hide.CommandParameter),name+" offers Hide action after "+label);
            target=int.MinValue;
            entry.Command.Execute(entry.CommandParameter);
            Layout();
            check(target==int.MinValue,label+" keeps the current page");
        }
        internal bool HasText(string text){
            return Elements(root).OfType<TextBlock>().Any(t=>String.Equals(t.Text,text,StringComparison.OrdinalIgnoreCase));
        }
        internal bool HasPinAppPicker(){
            return Elements(root).Any(e=>AutomationProperties.GetName(e)=="Pin app picker");
        }
        internal Rect Bounds(FrameworkElement item){
            return item.TransformToAncestor(root).TransformBounds(new Rect(item.RenderSize));
        }
        internal Rect LabelBounds(string text){
            var matches=Elements(root).OfType<TextBlock>().Where(t=>t.Text.Trim()==text).ToArray();
            if(matches.Length!=1)throw new Exception("Expected one visible label "+text+", found "+matches.Length);
            return Bounds(matches[0]);
        }
        internal Rect ActionsHeading(){
            // The tab and the group both display "Quick actions".
            return Bounds(NamedButton("Reorder Quick actions"));
        }
        internal bool ShowsLabel(Button tile,string label){
            var text=Elements(tile).OfType<TextBlock>().SingleOrDefault(t=>t.Text==label);
            if(text==null || text.ActualWidth<=0 || text.ActualHeight<=0)return false;
            var bounds=text.TransformToAncestor(tile).TransformBounds(new Rect(text.RenderSize));
            return new Rect(tile.RenderSize).Contains(bounds);
        }
        internal bool HasButton(string prefix){
            return Elements(root).OfType<Button>().Any(b=>AutomationProperties.GetName(b).StartsWith(prefix,StringComparison.Ordinal));
        }
        internal Button[] Buttons(string prefix){
            return Elements(root).OfType<Button>().Where(b=>AutomationProperties.GetName(b).StartsWith(prefix,StringComparison.Ordinal)).ToArray();
        }
        internal int Click(string prefix){return Click(Find<Button>(prefix));}
        internal int Click(Button button) {
            // -1 asks the host to return to the previous page.
            target=int.MinValue;lastNotice=null;
            if(!button.IsEnabled)throw new Exception("Disabled control "+AutomationProperties.GetName(button));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout();return target;
        }
        internal Slider SliderNamed(string label){return Find<Slider>(label);}
        internal void CheckTitleDot(string title,Action<bool,string> check){
            var heading=LabelBounds(title);
            check(!Elements(root).Any(e=>e.GetType().Name=="TimerOutline"),title+" has no bottom timer line");
            foreach(string action in new[]{"Pin menu (P)","Unpin menu (P)"}){
                var button=Find<Button>(action);
                var pin=Bounds(button);
                check(Buttons("Pin menu").Length+Buttons("Unpin menu").Length==1 &&
                    AutomationProperties.GetName(button)==action && pin.Width==20 && pin.Height==20,
                    title+" has one 20-unit pin target");
                check(Clear(button.Background) && Clear(button.BorderBrush) &&
                    Elements(button).OfType<Border>().All(b=>Clear(b.Background) && Clear(b.BorderBrush)),
                    title+" dot has no surrounding button fill or outline");
                var dot=button.Content as FrameworkElement;
                check(dot!=null && dot.GetType().Name=="TimerDot" && dot.Visibility==Visibility.Visible &&
                    dot.Opacity>0 && dot.ActualWidth==16 && dot.ActualHeight==16 &&
                    Bounds(dot)==new Rect(pin.Left+2,pin.Top+2,16,16),
                    title+" centers a 16-unit dot inside the 20-unit "+action+" target");
                var drawing=VisualTreeHelper.GetDrawing(dot);
                var shapes=drawing.Children.OfType<GeometryDrawing>().ToArray();
                bool pinned=action=="Unpin menu (P)";
                var centers=shapes.Where(g=>g.Geometry is EllipseGeometry && !Clear(g.Brush)).ToArray();
                check(centers.Length==(pinned?1:0),title+" center dot only while pinned");
                if(pinned){
                    var center=(EllipseGeometry)centers[0].Geometry;
                    check(shapes.Length==2 && shapes[0].Pen!=null && !Clear(shapes[0].Pen.Brush) &&
                        shapes[0].Brush==null && center.RadiusX==2.5 && center.RadiusY==2.5 &&
                        center.Center==new Point(8,8),title+" accent ring around a centered 5-unit pin");
                }
                check(pin.Right<=heading.Left+1 && heading.Left-pin.Right<=12 &&
                    pin.Top<heading.Bottom && pin.Bottom>heading.Top,title+" dot immediately before title");
                bool home=title=="Quick Menu";
                var end=Bounds(NamedButton(home?"Dismiss (Esc)":"Back"));
                check(!HasButton(home?"Back":"Dismiss") && end.Left>=heading.Right && end.Left>root.ActualWidth*.8 &&
                    end.Top<heading.Bottom && end.Bottom>heading.Top,title+" has only "+(home?"Dismiss":"Back")+" at the right edge");
                check(Click(action)==int.MinValue && LabelBounds(title)==heading,action+" keeps "+title+" in place");
            }
            check(NamedControls<Button>("Pin menu (P)")==1 && !HasButton("Unpin menu"),title+" returns to unpinned");
        }
        internal Rect CheckCloseHeading(string title,string action,Action<bool,string> check){
            var close=NamedButton(action);
            CheckButtonHint(close,true,check);
            var icon=Bounds(close);
            var face=close.Content as Panel;
            check(close.IsEnabled && close.Focusable && ShowsLabel(close,"\uE76C") &&
                !ShowsLabel(close,title) && !ShowsLabel(close,"Close"),action+" has its own chevron at rest");
            check(face!=null && face.Children.OfType<TextBlock>().Any(t=>t.Text=="\uE711" && t.Visibility==Visibility.Hidden),
                action+" reserves an X in the same target for hover and keyboard focus");
            Rect caption;
            if(action=="Close quick picker"){
                var text=Elements(root).OfType<TextBlock>().Single(t=>t.Text==title &&
                    Bounds(t).Top<icon.Bottom && Bounds(t).Bottom>icon.Top);
                check(!Elements(root).OfType<Button>().Any(b=>b.IsAncestorOf(text)),title+" picker title is plain text");
                caption=Bounds(text);
            }else{
                var handle=NamedButton("Reorder "+title);
                caption=Bounds(handle);
                check(handle.Cursor==Cursors.SizeAll && !ToolTipService.GetIsEnabled(handle),
                    title+" drag handle has the move cursor and no tooltip");
                check(handle.IsEnabled && ShowsLabel(handle,title) && !ShowsLabel(handle,"Close"),
                    title+" stays visible on its drag handle");
                check(Click(handle)==int.MinValue && NamedButton(action)==close && ShowsLabel(handle,title) &&
                    Bounds(handle)==caption,title+" title click leaves the card open in place");
            }
            check(caption.Right<=icon.Left+1 && icon.Left-caption.Right<=8 &&
                caption.Top<icon.Bottom && caption.Bottom>icon.Top,title+" close icon sits beside the title");
            return caption;
        }
        internal bool HasDisplayNote(){
            var last=Find<Button>("Make main display, AOC CU34G2XP");
            double bottom=Bounds(last).Bottom;
            return Elements(last.Parent).OfType<TextBlock>().Any(t=>!String.IsNullOrWhiteSpace(t.Text) && Bounds(t).Top>=bottom);
        }
        internal void CheckOutputIcons(Action<bool,string> check,bool mixer=false){
            var tile=Find<Button>(mixer?"View Speakers (":"Speakers,");
            var icon=Elements(tile).OfType<Viewbox>().SingleOrDefault();
            check(icon!=null && icon.ActualWidth==28 && icon.ActualHeight==28 && Bounds(tile).Contains(Bounds(icon)) &&
                Elements(icon).OfType<System.Windows.Shapes.Shape>().Any(),"speaker output shows the desktop speaker vector");
            check(Elements(Find<Button>(mixer?"View Headphones (":"Headphones,")).OfType<TextBlock>().Any(t=>t.Text=="\uE7F6"),
                "headphone output keeps its headset glyph");
        }
        internal void CheckMixerOutputs(string selected,Action<bool,string> check){
            CheckOutputIcons(check,true);
            foreach(var device in new[]{new{Name="Speakers",Detail="Realtek Audio"},new{Name="Headphones",Detail="Wireless headset"}}){
                string title="View "+device.Name+" ("+device.Detail+")";
                var tile=Find<Button>(title);
                check(tile.ActualHeight==52 && tile.ActualWidth>=2.5*tile.ActualHeight,device.Name+" wide mixer tile");
                check(ShowsLabel(tile,device.Name) && ShowsLabel(tile,device.Detail),device.Name+" mixer name and adapter");
                check(AutomationProperties.GetName(tile)==title+(device.Name==selected?", selected":""),
                    device.Name+" mixer selection when viewing "+selected);
            }
        }
        internal void CheckPerformanceCards(Action<bool,string> check){
            if(!HasButton("Toggle pinned shortcuts")){
                check(!HasText("FPS") && !Elements(root).Any(e=>AutomationProperties.GetName(e).StartsWith("FPS ")),
                    "normal Performance keeps just CPU, RAM and GPU");
                return;
            }
            var fps=Elements(root).Single(e=>AutomationProperties.GetName(e)=="FPS 144");
            check(!(fps is Button) && !Elements(fps).OfType<Button>().Any() &&
                new[]{"FPS","144"}.All(text=>Elements(fps).OfType<TextBlock>().Any(t=>t.Text==text)),
                "FPS is a named read-only card with a live value");
            check(new[]{"CPU ","RAM ","GPU "}.All(s=>Find<Button>(s).IsEnabled) && !HasButton("FPS "),
                "CPU, RAM and GPU remain selectable beside FPS");
        }
        internal void CheckPinnedShortcuts(Action<bool,string> check){
            const string toggle="Toggle pinned shortcuts";
            for(int step=0;step<4;step++){
                bool shown=step%2==0;
                if(step>0)check(Click(NamedButton(toggle))==int.MinValue,"the pinned shortcut switch updates in place");
                check(NamedButton(toggle).IsEnabled && NamedButton("Back").IsEnabled,"the pinned panel keeps its switch and Back button");
                CheckPerformanceCards(check);
                check(Buttons("Quit ").Length==(shown?5:0) && !HasButton("Open ") && !HasButton("Pin app in slot ") &&
                    NamedControls<Button>("Toggle usage view")==(shown?1:0) &&
                    Elements(root).Count(e=>AutomationProperties.GetName(e)=="Usage bar")==(shown?1:0) &&
                    HasText("Share of RAM in use")==shown,
                    shown?"all pinned app slots and their usage bar are visible":"hiding Shortcuts removes the entire usage section");
                if(shown)CheckAppUsage(true,check);
            }
            check(Click(NamedButton("Back"))==3,"Back returns to Performance with the pinned shortcuts hidden");
        }
        internal void CheckUsageToggle(Action<bool,string> check){
            const string toggle="Toggle usage view";
            for(int step=0;step<3;step++){
                bool total=step==1;
                if(step>0)check(Click(NamedButton(toggle))==int.MinValue,"usage mode changes in place");
                var button=NamedButton(toggle);
                check(button.IsEnabled && button.Focusable,"one accessible usage toggle remains after changing modes");
                check(HasText(total?"RAM total":"Share of RAM in use") &&
                    !HasText(total?"Share of RAM in use":"RAM total") &&
                    Elements(root).OfType<TextBlock>().Any(t=>t.Text.Contains("46% used"))==total,
                    total?"total usage identifies the 46% RAM load":"in-use usage shows the share label");
                check(ShowsLabel(Find<Button>("Quit ChatGPT"),total?"6.1%":"13.3%") &&
                    ShowsLabel(Find<Button>("Quit Brave"),total?"4.5%":"9.8%"),
                    total?"RAM shares scale to total capacity":"RAM shares match the original running-app values");
            }
        }
        internal void CheckAppUsage(bool expectRam,Action<bool,string> check){
            string[] names={"Ubisoft Connect","ChatGPT","Discord","Steam","Brave"};
            string[] ram={"3.5%","13.3%","8.5%","6.7%","9.8%"};
            var apps=Buttons("Quit ").OrderBy(b=>Bounds(b).Left).ToArray();
            check(apps.Length==names.Length,"five running app shortcuts");
            for(int i=0;i<names.Length;i++){
                var tile=apps[i];
                string name=names[i];
                var value=Elements(tile).OfType<TextBlock>().Single(t=>t.Text.EndsWith("%"));
                check(tile==Find<Button>("Quit "+name) && tile.IsEnabled && !ShowsLabel(tile,name) &&
                    ToolTipService.GetIsEnabled(tile) && (tile.ToolTip as string ?? "").Contains(name) &&
                    Bounds(tile).Contains(Bounds(value)) && (!expectRam || value.Text==ram[i]),
                    name+" shows a usage percentage, with the app name in its tooltip");
            }
        }
        internal void CheckAppRow(string app,Action<bool,string> check){
            var slider=SliderNamed(app+" volume");
            var row=(FrameworkElement)slider.Parent;
            var parts=Elements(row).ToArray();
            var buttons=parts.OfType<Button>().ToArray();
            check(buttons.Length==1 && buttons[0].IsEnabled && buttons[0].Focusable,app+" has one accessible mute target");
            var button=buttons[0];
            CheckButtonHint(button,true,check);
            var action=AutomationProperties.GetName(button);
            bool muted=action=="Unmute "+app;
            check(muted || action=="Mute "+app,app+" button announces mute state");
            var icons=parts.Where(e=>AutomationProperties.GetName(e)==app+" app icon").ToArray();
            check(icons.Length==1 && button.IsAncestorOf(icons[0]),app+" button owns its single named icon");
            var icon=icons[0];
            var bounds=Bounds(icon);
            check(bounds.Width>0 && bounds.Height>0 && Bounds(button).Contains(bounds) &&
                Bounds(button).Right<=Bounds(slider).Left+1,app+" icon precedes its slider");
            string hint=button.ToolTip as string;
            string status=muted?"Muted":app=="Steam"?"Idle":"Playing";
            check(hint!=null && hint.Contains(app) && hint.IndexOf(status,StringComparison.OrdinalIgnoreCase)>=0,
                app+" tooltip provides name and state");
            var badges=Elements(button).OfType<Border>().Where(b=>AutomationProperties.GetName(b)=="Muted").ToArray();
            check(badges.Length==(muted?1:0) && badges.All(b=>b.ActualWidth>0 && b.ActualHeight>0),
                app+" badge appears only while muted");
            var labels=parts.OfType<TextBlock>().Select(t=>t.Text.Trim()).ToArray();
            check(!labels.Any(t=>t==app || t=="Playing" || t=="Muted" || t=="Idle"),app+" row omits title and status");
            check(labels.Contains(slider.Value.ToString("0")+"%"),app+" has a visible volume percentage");
        }
        internal void CheckIconMute(string app,Action<bool,string> check){
            var volumes=Elements(root).OfType<Slider>().Where(s=>AutomationProperties.GetName(s).EndsWith(" volume"))
                .ToDictionary(s=>AutomationProperties.GetName(s),s=>s.Value);
            var actions=Elements(root).OfType<Button>().Select(b=>AutomationProperties.GetName(b))
                .Where(s=>s.StartsWith("Mute ") || s.StartsWith("Unmute ")).ToArray();
            check(volumes.ContainsKey("Output volume") && volumes.Count>=3 && actions.Contains("Mute "+app),
                app+" joins master and other sessions before mute");
            foreach(bool muted in new[]{true,false}){
                check(Click((muted?"Mute ":"Unmute ")+app)==int.MinValue,app+" icon toggles in place");
                CheckAppRow(app,check);
                check(NamedControls<Button>((muted?"Unmute ":"Mute ")+app)==1,app+" changed mute action");
                check(volumes.All(kv=>SliderNamed(kv.Key).Value==kv.Value),app+" toggle preserves all volume levels");
                check(actions.Where(s=>s!="Mute "+app).All(s=>NamedControls<Button>(s)==1),
                    app+" toggle leaves master and other mute states unchanged");
            }
        }
        internal Color Track(string label){return ((SolidColorBrush)SliderNamed(label).Foreground).Color;}
        internal Color TabIndicator(Button tab){
            var bar=Elements((DependencyObject)tab.Content).OfType<Border>().Single(b=>b.VerticalAlignment==VerticalAlignment.Bottom);
            return ((SolidColorBrush)bar.Background).Color;
        }
        internal Color SurfaceColor(){return ((SolidColorBrush)Elements(root).OfType<Border>().First().Background).Color;}
    }
    static void CheckShots(Demo p,bool expanded,Action<bool,string> check){
        string status=expanded?"expanded":"collapsed";
        check(AutomationProperties.GetName(p.Find<Button>("Screenshot options,"))=="Screenshot options, "+status,"screenshot options "+status);
        CheckCaptureControls(p,expanded,check);
    }
    static void CheckCaptureControls(Demo p,bool expanded,Action<bool,string> check){
        string status=expanded?"expanded":"collapsed";
        foreach(string mode in shotModes)
            check(p.NamedControls<Button>(mode)==(expanded?1:0),mode+" when "+status);
        foreach(string destination in new[]{"Save PNG,","Copy to clipboard,"}){
            int visible=p.NamedControls<Button>(destination+" on")+p.NamedControls<Button>(destination+" off");
            check(visible==(expanded?1:0),destination+" when "+status);
        }
    }
    static void ExpandShots(Demo p,Action<bool,string> check){
        CheckShots(p,false,check);
        check(p.Click("Screenshot options,")==int.MinValue,"expand screenshot options without navigation");
        CheckShots(p,true,check);
    }
    static void CheckMixer(Demo p,bool open,Action<bool,string> check){
        string state=open?"expanded":"collapsed";
        check(p.NamedControls<Button>("Open volume mixer, "+state)==1,"inline mixer button "+state);
        check(p.NamedControls<Button>("Windows mixer")== (open?1:0),"Windows mixer link visibility");
        foreach(string name in new[]{"Brave volume","Discord volume"})
            check(p.NamedControls<Slider>(name)==(open?1:0),name+" shown only with mixer");
        if(open){
            p.CheckAppRow("Brave",check);
            p.CheckAppRow("Discord",check);
            var volume=p.Bounds(p.SliderNamed("Output volume"));
            check(p.Bounds(p.SliderNamed("Brave volume")).Top>=volume.Bottom &&
                p.Bounds(p.SliderNamed("Discord volume")).Top>=volume.Bottom,"inline mixer below output volume");
        }
    }
    static void ExpandMixer(Demo p,Action<bool,string> check){
        CheckMixer(p,false,check);
        check(p.Click("Open volume mixer")==int.MinValue,"compact mixer opens in place");
        CheckMixer(p,true,check);
    }
    static void CheckAudioLinks(Demo p,Action<bool,string> check){
        check(!p.HasButton("Full volume mixer") && !p.HasButton("All outputs"),"old audio navigation links removed");
        foreach(string name in new[]{"Windows mixer","Sound settings"}){
            check(p.NamedControls<Button>(name)==1 && p.Click(name)==int.MinValue && !String.IsNullOrWhiteSpace(p.lastNotice),
                name+" shows a preview hint without navigating");
            check(p.HasButton("Open volume mixer, expanded"),name+" keeps the inline mixer open");
        }
        check(p.Click("Open volume mixer, expanded")==int.MinValue,"close the inline mixer after previewing audio links");
        CheckMixer(p,false,check);
        check(p.NamedControls<Button>("Sound settings")==1,"Sound settings remains available with the inline mixer closed");
    }
    static void CheckDisplay(Demo p,bool open,Action<bool,string> check){
        foreach(string name in new[]{"Main display, Odyssey G93SD","Make main display, AOC CU34G2XP","Open display settings"})
            check(p.Buttons(name).Length==(open?1:0),name+" display picker visibility");
        if(open){
            var settings=p.NamedButton("Open display settings");
            check(!p.HasDisplayNote(),"no preview text below Display buttons");
            check(p.Bounds(settings).Bottom<=p.Bounds(p.Find<Button>("Main display,")).Top,
                "native Display settings button is in the heading");
            check(p.Click(settings)==int.MinValue && p.lastNotice=="Open Display in Windows Settings",
                "Display settings preview targets the Windows Display page");
        }
    }
    static void CheckButtonHint(Button button,bool iconOnly,Action<bool,string> check){
        string name=AutomationProperties.GetName(button);
        check(ToolTipService.GetIsEnabled(button)==iconOnly && (!iconOnly || button.ToolTip!=null),
            name+(iconOnly?" keeps its icon tooltip":" suppresses its labeled tooltip"));
        check(button.Cursor!=Cursors.SizeAll,name+" does not use the title drag cursor");
    }
    static void CheckAudio(Demo p,bool visible,Action<bool,string> check){
        foreach(string name in new[]{"Speakers,","Headphones,","Sound settings","Open volume mixer,"})
            check(p.Buttons(name).Length==(visible?1:0),name+" output card visibility");
        check(p.NamedControls<Slider>("Output volume")== (visible?1:0),"single output volume row when sound shown");
        if(!visible)return;
        var speakers=p.Bounds(p.Find<Button>("Speakers,"));
        var headset=p.Bounds(p.Find<Button>("Headphones,"));
        var volume=p.Bounds(p.SliderNamed("Output volume"));
        var muteButton=p.Find<Button>("Mute Output volume");
        var mixerButton=p.Find<Button>("Open volume mixer,");
        CheckButtonHint(muteButton,true,check);CheckButtonHint(mixerButton,true,check);
        var mute=p.Bounds(muteButton);
        var mixer=p.Bounds(mixerButton);
        check(speakers.Right<=headset.Left && Math.Abs(speakers.Top-headset.Top)<1,"output tiles sit side by side");
        check(volume.Top>=Math.Max(speakers.Bottom,headset.Bottom) && volume.Width>speakers.Width,"wide volume slider under both outputs");
        check(mute.Right<=volume.Left+1 && mixer.Left>=volume.Right-1 && Math.Abs((mixer.Top+mixer.Height/2)-(mute.Top+mute.Height/2))<1,
            "mute left and mixer right on the volume row");
        check(mixer.Width==28 && mixer.Height==28 && mute.Width==30 && mute.Height==30,"30-unit mute and 28-unit mixer buttons");
        var muteIcon=p.Find<Button>("Mute Output volume").Content as TextBlock;
        check(muteIcon!=null && muteIcon.Text=="\uE767" && muteIcon.FontSize==18,"master mute keeps its volume glyph");
        check(((TextBlock)p.Find<Button>("Open volume mixer,").Content).FontSize==16,"mixer keeps its compact icon");
    }
    static void CheckFourColumns(Demo p,IEnumerable<Button> tiles,Action<bool,string> check,string description){
        var cells=tiles.Select(tile=>p.Bounds(tile)).ToArray();
        for(int i=0;i<cells.Length;i++){
            var cell=cells[i];
            check(cell.Left>=0 && cell.Right<=p.root.ActualWidth+1 && cell.Width>0 && cell.Height==64 &&
                Math.Abs(cell.Width-cells[0].Width)<=1 &&
                (i%4==0 || (Math.Abs(cell.Left-cells[i-1].Right-10)<1 && Math.Abs(cell.Top-cells[i-1].Top)<1)) &&
                (i<4 || (Math.Abs(cell.Top-cells[i-4].Bottom-10)<1 && Math.Abs(cell.Left-cells[i-4].Left)<1)),
                description+" row "+(i/4+1)+" column "+(i%4+1));
        }
    }
    static void CheckActionRow(Demo p,int replaced,Action<bool,string> check){
        var title=p.ActionsHeading();
        var tiles=quickActions.Select((prefix,i)=>p.Find<Button>(i==replaced?"Sound options,":prefix)).ToArray();
        CheckFourColumns(p,tiles,check,"Quick actions");
        foreach(var button in tiles){
            p.CheckGrip(button,check);
            CheckButtonHint(button,false,check);
            check(button.IsEnabled && p.Bounds(button).Top>=title.Bottom-1,
                "enabled below the Quick actions header "+AutomationProperties.GetName(button));
        }
        check(!p.HasText("Mixer"),"no separate Mixer tile");
        if(replaced<0)check(!p.HasButton("Sound options,"),"Sound already occupies main card");
    }
    static int ColorDistance(Color a,Color b){
        return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
    }
    static void CheckStretchedRow(Demo p,Action<bool,string> check,params string[] names){
        var row=names.Select(name=>p.Bounds(p.Find<Button>(name))).ToArray();
        var card=p.PanelBounds("Large view, Sound");
        check(Math.Abs(card.Left-row.First().Left)<1 && Math.Abs(card.Right-row.Last().Right)<1 &&
            row.All(r=>Math.Abs(r.Top-row[0].Top)<1 && Math.Abs(r.Width-row[0].Width)<=1),
            names.Length+" actions stretch across the full row without pinned launchers");
    }
    static Color ActionColor(Button button){
        return ((SolidColorBrush)button.Background).Color;
    }
    static void CheckActionColors(Type surface,int[] state,Action<bool,string> check){
        if(SystemParameters.HighContrast)return;
        foreach(bool light in new[]{false,true}){
            var sample=(int[])state.Clone();
            sample[0]=1; // Use a known chromatic accent even on a gray Windows theme.
            using(var p=new Demo(surface,0,light,sample)){
                var neutral=ActionColor(p.Find<Button>("Master Alt-F4,"));
                var accent=p.TabIndicator(p.NamedButton("System tab, selected"));
                check(neutral.R==neutral.G && neutral.G==neutral.B && neutral!=accent,
                    "inactive toggle rests on neutral gray");
                foreach(string key in quickActions)
                    check(ActionColor(p.Find<Button>(key))==neutral,key+" is neutral at rest");
                foreach(string picker in new[]{"Display options,","Screenshot options,","Mic settings options,"}){
                    var tile=p.Find<Button>(picker);
                    string help=AutomationProperties.GetHelpText(tile);
                    check(help.Contains("Ctrl+Enter") && !help.Contains("Ctrl+Right"),
                        picker+" advertises adding below but not pairing beside Sound");
                    p.Click(tile);
                    var tint=ActionColor(p.Find<Button>(picker));
                    check(tint!=neutral && ColorDistance(tint,neutral)<ColorDistance(tint,accent),
                        picker+" uses a subtle accent while open");
                    if(picker=="Display options,")
                        check(ActionColor(p.Find<Button>("Main display,"))==tint,"selected display uses the picker tint");
                    p.Click(picker);
                }
            }
            sample[9]=sample[10]=1;
            using(var p=new Demo(surface,0,light,sample)){
                var accent=p.TabIndicator(p.NamedButton("System tab, selected"));
                foreach(string key in new[]{"Master Alt-F4,","Show taskbar,"})
                    check(ActionColor(p.Find<Button>(key))==accent,key+" uses solid accent when active");
            }
        }
    }
    static void CheckMoreActions(Demo p,bool paired,Action<bool,string> check){
        const string closed="More actions, collapsed",open="More actions, expanded";
        var pins=paired?new[]{"Sound options,",quickActions[1],quickActions[3],quickActions[4]}:quickActions;
        var pinned=pins.ToDictionary(name=>name,name=>p.Bounds(p.Find<Button>(name)));
        Action checkLayout=delegate{
            foreach(var tile in pinned)
                check(p.Bounds(p.Find<Button>(tile.Key))==tile.Value,"More actions preserves "+tile.Key+" placement");
            if(paired)CheckPairedTitles(p,"Display","Screenshot",check);
            else CheckActionRow(p,-1,check);
        };
        Action checkClosed=delegate{
            check(p.NamedControls<Button>(closed)==1 && p.NamedControls<Button>(open)==0 &&
                !p.HasButton(manageActions) && moreActions.All(name=>p.NamedControls<Button>(name)==0),
                "collapsed More actions hides all 10 launchers and Manage actions");
        };
        checkClosed();
        check(p.Click(p.NamedButton(closed))==int.MinValue && p.NamedControls<Button>(open)==1 &&
            p.NamedControls<Button>(closed)==0,"expand More actions in place");
        checkLayout();
        var names=moreActions.Concat(new[]{manageActions}).ToArray();
        var cells=names.Select(name=>p.Bounds(p.NamedButton(name))).ToArray();
        var manage=p.NamedButton(manageActions);
        check(manage.IsEnabled && manage.ContextMenu==null && !p.TryDrag(manageActions,cells[0].Left+4,cells[0].Top+4),
            "Manage actions is fixed and has no pin menu");
        p.CheckGrip(manage,check);
        foreach(string removed in new[]{"Mic settings","Refresh rate","Graphics","Calculator","Quick access"})
            check(p.NamedControls<Button>(removed)==0,removed+" is absent from the default launcher grid");
        if(!SystemParameters.HighContrast){
            var neutral=ActionColor(p.Find<Button>("Master Alt-F4,"));
            foreach(string title in moreActions){
                var tile=(SolidColorBrush)p.NamedButton(title).Background;
                check(tile.Color.A==255 && tile.Opacity==1 &&
                    tile.Color.R+tile.Color.G+tile.Color.B<neutral.R+neutral.G+neutral.B &&
                    ColorDistance(tile.Color,neutral)<90,title+" uses the darker neutral launcher background");
            }
        }
        double bottom=pinned.Values.Max(r=>r.Bottom);
        for(int i=0;i<cells.Length;i++){
            var cell=cells[i];
            check(cell.Width>0 && cell.Height>0 && cell.Top>=bottom &&
                (i%4==0 || (cell.Left>=cells[i-1].Right && Math.Abs(cell.Top-cells[i-1].Top)<1)) &&
                (i<4 || (cell.Top>=cells[i-4].Bottom && Math.Abs(cell.Left-cells[i-4].Left)<1)),
                names[i]+" in row "+(i/4+1)+" column "+(i%4+1)+" below pinned actions");
        }
        foreach(string name in moreActions){
            var button=p.Launcher(name,check);
            check(button.IsEnabled && p.Click(button)==int.MinValue && !String.IsNullOrWhiteSpace(p.lastNotice),
                name+" shows a preview hint without routing");
        }
        check(p.Click(p.NamedButton(open))==int.MinValue,"collapse More actions using the toggle");
        checkClosed();checkLayout();
        check(p.Click(p.NamedButton(closed))==int.MinValue && p.CancelPicker(),"Escape closes More actions");
        p.Layout();
        checkClosed();checkLayout();
        check(!p.CancelPicker(),"closed More actions does not consume a second Escape");
    }
    static void CheckPinnedLaunchers(Type surface,int[] state,Action<bool,string> check){
        const string closed="More actions, collapsed",open="More actions, expanded";
        const string extras="Additional quick actions";
        foreach(bool light in new[]{false,true})using(var p=new Demo(surface,0,light,(int[])state.Clone())){
            var original=quickActions.Select(name=>p.Bounds(p.Find<Button>(name))).ToArray();
            check(p.Click(p.NamedButton(closed))==int.MinValue,"open launchers to pin a shortcut");
            p.SetLauncherPin("Notepad",true,check);
            var pinned=p.Launcher("Notepad",check);
            CheckFourColumns(p,quickActions.Select(n=>p.Find<Button>(n)).Concat(new[]{pinned}),
                check,"First pin beside Mic settings");
            var remaining=p.Launcher("Downloads",check);
            check(p.Bounds(pinned).Top>=original[0].Top && p.Bounds(pinned).Bottom<=p.PanelBounds(extras).Top &&
                p.PanelBounds(extras).Contains(p.Bounds(remaining)),
                "pinned launcher joins the main actions above the remaining shortcuts");
            var neutral=ActionColor(p.Find<Button>("Master Alt-F4,"));
            if(!SystemParameters.HighContrast)
                check(ActionColor(pinned)==neutral && ActionColor(remaining)!=neutral,
                    "pinning a launcher changes it to the primary neutral fill");
            check(moreActions.All(name=>p.NamedControls<Button>(name)==1),"pinning moves a launcher without duplicating it");
            check(p.Click(p.NamedButton(open))==int.MinValue && p.NamedControls<Button>(closed)==1,
                "collapse remaining shortcuts after pinning");
            check(moreActions.All(name=>p.NamedControls<Button>(name)==(name=="Notepad"?1:0)),
                "only the pinned launcher remains when folded");
            check(p.Click(p.Launcher("Notepad",check))==int.MinValue && !String.IsNullOrWhiteSpace(p.lastNotice),
                "pinned launcher still shows its preview hint");
            p.SetLauncherPin("Notepad",false,check);
            check(p.NamedControls<Button>(closed)==1 && moreActions.All(name=>p.NamedControls<Button>(name)==0),
                "unpinning the last launcher leaves More actions folded");

            p.Click(p.NamedButton(closed));
            foreach(string name in moreActions)p.SetLauncherPin(name,true,check);
            check(p.NamedControls<Button>(open)==1 && p.NamedControls<Button>(manageActions)==1 &&
                p.PanelBounds(extras).Contains(p.Bounds(p.NamedButton(manageActions))),
                "Manage actions remains available when all 10 launchers are pinned");
            if(!SystemParameters.HighContrast)
                check(moreActions.All(name=>ActionColor(p.NamedButton(name))==neutral),
                    "every pinned launcher uses the primary neutral fill");
            CheckFourColumns(p,quickActions.Select(n=>p.Find<Button>(n)).Concat(moreActions.Select(n=>p.Launcher(n,check))),
                check,"All pins in order");
            check(quickActions.Select(name=>p.Bounds(p.Find<Button>(name))).SequenceEqual(original),
                "all launcher pins preserve the original quick action positions");
            check(p.Click(p.NamedButton(open))==int.MinValue && !p.HasButton(manageActions) &&
                p.NamedControls<Button>(closed)==1,"the management-only drawer can be collapsed");
            check(p.Click(p.NamedButton(closed))==int.MinValue && p.HasButton(manageActions),
                "the management-only drawer reopens");
            p.Click(p.NamedButton(open));
            p.SetLauncherPin("Settings",false,check);
            check(p.NamedControls<Button>(closed)==1 && p.NamedControls<Button>("Settings")==0,
                "unpinning keeps the More actions drawer folded");
            check(p.Click(p.NamedButton(closed))==int.MinValue &&
                p.PanelBounds(extras).Contains(p.Bounds(p.Launcher("Settings",check))),
                "unpinning returns Settings to the additional shortcuts");
        }
    }
    static void CheckActionOrdering(Type surface,int[] state,Action<bool,string> check){
        using(var p=new Demo(surface,0,false,(int[])state.Clone())){
            Func<string,Button> tile=name=>quickActions.Contains(name)?p.Find<Button>(name):p.NamedButton(name);
            Func<string[],string[]> order=names=>names.OrderBy(name=>p.Bounds(tile(name)).Top)
                .ThenBy(name=>p.Bounds(tile(name)).Left).ToArray();
            Action<string,string> drag=delegate(string source,string target){
                var area=p.Bounds(tile(target));
                p.Drag(source,area.Left+area.Width/2,area.Top+area.Height/2);
            };
            check(p.Click(p.NamedButton("More actions, collapsed"))==int.MinValue,"open the launcher list for reordering");
            var start=p.PanelBounds("Large view, Sound");
            drag("Notepad","Task Manager");
            check(p.Release() && order(moreActions).SequenceEqual(new[]{"Notepad"}.Concat(moreActions.Where(n=>n!="Notepad"))),
                "drop Notepad before Task Manager without changing the other launchers");
            check(order(quickActions).SequenceEqual(quickActions),"reordering More actions leaves the main actions alone");
            drag("Notepad","Screenshots");
            check(p.Release() && order(moreActions).SequenceEqual(moreActions),"drop Notepad after Screenshots");
            drag("Keyboard","PushFPS");
            check(p.Release() && order(moreActions).Skip(8).SequenceEqual(new[]{"Keyboard","PushFPS"}),
                "reorder the two launchers ahead of Manage actions without a grip");
            drag("Keyboard","PushFPS");
            check(p.Release() && order(moreActions).SequenceEqual(moreActions),"restore the last launcher row");

            drag("Taskbar",quickActions[1]);
            check(p.Release() && order(quickActions).SequenceEqual(new[]{quickActions[0],quickActions[3],quickActions[1],quickActions[2],quickActions[4]}),
                "Taskbar reorders without a panel grip");
            drag("Taskbar",quickActions[2]);
            check(p.Release() && order(quickActions).SequenceEqual(quickActions),"restore Taskbar after Screenshot");
            drag("Master Alt+F4",quickActions[0]);
            check(p.Release() && order(quickActions).First()==quickActions[1],"Master Alt+F4 reorders without a panel grip");
            drag("Master Alt+F4",quickActions[0]);
            check(p.Release() && order(quickActions).SequenceEqual(quickActions),"restore Master Alt+F4 after Display");
            drag("Display",quickActions[2]);
            var moved=new[]{quickActions[1],quickActions[2],quickActions[0],quickActions[3],quickActions[4]};
            check(p.Release() && order(quickActions).SequenceEqual(moved),"move Display after Screenshot in the main row");
            check(order(moreActions).SequenceEqual(moreActions),"moving a main action leaves the extra launchers alone");
            p.SetLauncherPin("Notepad",true,check);
            var combined=quickActions.Concat(new[]{"Notepad"}).ToArray();
            var remaining=moreActions.Where(name=>name!="Notepad").ToArray();
            drag("Notepad",quickActions[2]);
            check(p.Release() && order(combined).SequenceEqual(new[]{quickActions[1],"Notepad",quickActions[2],quickActions[0],quickActions[3],quickActions[4]}),
                "a pinned launcher can move between main actions");
            drag("Display","Notepad");
            var mixed=new[]{quickActions[1],quickActions[0],"Notepad",quickActions[2],quickActions[3],quickActions[4]};
            check(p.Release() && order(combined).SequenceEqual(mixed),"a main action can move before a pinned launcher");
            drag("Notepad",quickActions[3]);
            check(!p.Release(true) && order(combined).SequenceEqual(mixed) && p.DragLayer().Children.Count==0,
                "cancel leaves the mixed order in place and clears the marker");
            check(order(remaining).SequenceEqual(remaining),"unpinned launchers retain their independent order");
            check(p.Click(p.NamedButton("More actions, expanded"))==int.MinValue && order(combined).SequenceEqual(mixed),
                "closing More actions preserves the mixed order");
            check(p.CardCount()==1 && p.PanelBounds("Large view, Sound")==start && !p.HasButton("Close quick picker"),
                "tile reordering neither opens a picker nor changes any card");
            check(p.Click(p.Launcher("Notepad",check))==int.MinValue && !String.IsNullOrWhiteSpace(p.lastNotice),
                "a moved pinned launcher still responds to a click");

            check(p.Click("More actions, collapsed")==int.MinValue,"reopen More actions for transfers");
            drag("Display","Downloads");
            check(!p.Release(true) && order(combined).SequenceEqual(mixed) && order(remaining).SequenceEqual(remaining) &&
                p.DragLayer().Children.Count==0,"canceling a transfer preserves both lists and clears its marker");
            Action<string,string,string> roundTrip=delegate(string source,string key,string restoreBefore){
                var extras=new[]{"Task Manager",key}.Concat(remaining.Skip(1)).ToArray();
                var main=mixed.Where(n=>n!=key).ToArray();
                drag(source,"Downloads");
                check(p.Release() && p.PanelBounds("Additional quick actions").Contains(p.Bounds(tile(key))) &&
                    order(extras).SequenceEqual(extras) && order(main).SequenceEqual(main),
                    source+" moves into More immediately before Downloads");
                if(source=="Display"){
                    check(p.Click(tile(key))==int.MinValue && p.HasButton("More actions, expanded") &&
                        p.HasButton("Display options, expanded") && p.HasButton("Main display,"),
                        "Display opens its picker inside More after moving");
                    check(p.Click("Close quick picker")==int.MinValue && p.HasButton("More actions, expanded") &&
                        !p.HasButton("Main display,") && order(extras).SequenceEqual(extras),
                        "closing the moved picker keeps More and its order intact");
                }
                check(p.Click("More actions, expanded")==int.MinValue && !p.HasButton(key) &&
                    order(main).SequenceEqual(main),source+" stays unpinned when More folds");
                p.Click("More actions, collapsed");
                drag(source,restoreBefore);
                check(p.Release() && !p.PanelBounds("Additional quick actions").Contains(p.Bounds(tile(key))) &&
                    order(combined).SequenceEqual(mixed) && order(remaining).SequenceEqual(remaining),
                    source+" pins immediately before "+restoreBefore);
                check(p.Click("More actions, expanded")==int.MinValue && order(combined).SequenceEqual(mixed),
                    source+" remains visible after folding More");
                CheckFourColumns(p,mixed.Select(tile),check,"Restored "+source);
                p.Click("More actions, collapsed");
            };
            roundTrip("Notepad","Notepad",quickActions[2]);
            roundTrip("Display",quickActions[0],"Notepad");
            roundTrip("Taskbar",quickActions[3],quickActions[4]);
            check(p.CardCount()==1 && p.PanelBounds("Large view, Sound")==start && !p.HasButton("Close quick picker") &&
                p.HasButton("Hide taskbar,"),"transfers preserve Sound without opening Display or toggling the taskbar");
        }
    }
    static void CheckMicrophone(Type surface,int[] state,Action<bool,string> check){
        const string name="Mic settings",closed="Mic settings options, collapsed",open="Mic settings options, expanded";
        foreach(bool light in new[]{false,true})using(var p=new Demo(surface,0,light,(int[])state.Clone())){
            check(p.NamedControls<Button>(closed)==1 && p.NamedControls<Slider>("Input volume")==0,
                "Mic settings starts collapsed with one tile");
            double output=p.SliderNamed("Output volume").Value;
            check(p.Click(closed)==int.MinValue && p.NamedControls<Button>(open)==1 &&
                p.NamedControls<Slider>("Input volume")==1,"Mic settings opens a single input volume control");
            p.CheckCloseHeading("Microphone","Close quick picker",check);
            var input=p.SliderNamed("Input volume");
            var tile=p.Bounds(p.NamedButton(open));
            check(input.IsEnabled && input.Minimum==0 && input.Maximum==100 && p.Bounds(input).Top>=tile.Bottom,
                "input volume has a usable percentage range below its tile");
            double level=input.Value==44?58:44;
            input.Value=level;p.Layout();
            check(p.SliderNamed("Input volume").Value==level && p.SliderNamed("Output volume").Value==output,
                "input volume changes independently of output volume");
            check(p.Click("Mute microphone")==int.MinValue && p.HasButton("Unmute microphone") &&
                p.HasButton("Mute Output volume") && p.SliderNamed("Input volume").Value==level,
                "muting the default input preserves its level and leaves the output unmuted");
            check(p.Click("Unmute microphone")==int.MinValue && p.HasButton("Mute microphone"),
                "the microphone button restores the original input mute state");
            check(p.Click(open)==int.MinValue && p.NamedControls<Slider>("Input volume")==0 &&
                p.NamedControls<Button>(closed)==1,"closing the microphone popup restores the row");
            check(p.Promote(name) && !p.HasButton("Mic settings options,") && !p.HasButton("Close quick picker"),
                "promote Mic settings to a card without a duplicate action");
            CheckActionRow(p,4,check);
            var card=p.PanelBounds("Large view, Microphone");
            check(card.Contains(p.Bounds(p.SliderNamed("Input volume"))) && p.SliderNamed("Input volume").Value==level &&
                card.Bottom<=p.ActionsHeading().Top && !p.PairRight("Display"),
                "the full-width microphone card owns the input slider and cannot pair");
            check(p.Promote("Sound") && p.NamedControls<Slider>("Input volume")==0 &&
                p.NamedControls<Button>(closed)==1,"restore Sound and return Mic settings to its tile");
            CheckActionRow(p,-1,check);
        }
    }
    static void CheckSwaps(Demo p,Action<bool,string> check){
        string[] names={"Display","Master Alt+F4","Screenshot","Taskbar"};
        string[] markers={"Main display, Odyssey G93SD","Master Alt-F4,","Area screenshot","Hide taskbar,"};
        for(int i=0;i<names.Length;i++){
            check(p.Promote(names[i]),"promote "+names[i]+" in place");
            CheckActionRow(p,i,check);
            check(p.Bounds(p.Find<Button>(markers[i])).Bottom<=p.ActionsHeading().Top+1,names[i]+" in main card");
            check(p.NamedControls<Button>("Sound options, collapsed")==1,"Sound takes promoted action's slot");
            check(!p.HasButton("Speakers,") && !p.HasButton("Headphones,"),"audio outputs hidden after promoting "+names[i]);
            if(names[i]=="Screenshot")CheckCaptureControls(p,true,check);
            if(names[i]=="Display"){
                CheckDisplay(p,true,check);CheckAudio(p,false,check);
                check(p.Click("Sound options, collapsed")==int.MinValue,"open Sound picker after swap");
                p.CheckCloseHeading("Sound","Close quick picker",check);
                CheckDisplay(p,true,check);CheckAudio(p,true,check);
                ExpandMixer(p,check);CheckAudio(p,true,check);CheckDisplay(p,true,check);
                CheckAudioLinks(p,check);CheckAudio(p,true,check);
                check(p.Click("Sound options, expanded")==int.MinValue,"close Sound picker");
                CheckAudio(p,false,check);
            }
            check(p.Promote("Sound"),"restore Sound in place after "+names[i]);
            CheckAudio(p,true,check);CheckActionRow(p,-1,check);
            check(p.Bounds(p.SliderNamed("Output volume")).Bottom<=p.ActionsHeading().Top+1,"audio card back on top");
            CheckDisplay(p,false,check);CheckMixer(p,false,check);CheckShots(p,false,check);
        }
    }
    static void CheckDisplayBelowSound(Demo p,Action<bool,string> check){
        CheckAudio(p,true,check);CheckDisplay(p,true,check);
        p.CheckCloseHeading("Sound","Remove Sound from large view",check);
        p.CheckCloseHeading("Display","Remove Display from large view",check);
        check(!p.HasButton("Display options,") && !p.HasButton("Sound options,"),
            "large cards have no duplicate quick actions");
        var actions=p.ActionsHeading();
        check(p.Bounds(p.SliderNamed("Output volume")).Bottom<=p.LabelBounds("Display").Top &&
            p.Bounds(p.Find<Button>("Open display settings")).Bottom<=actions.Top,
            "Display follows Sound above quick actions");
        Rect last=Rect.Empty;
        foreach(string name in quickActions.Skip(1)){
            var tile=p.Find<Button>(name);
            var bounds=p.Bounds(tile);
            check(tile.IsEnabled && bounds.Top>=actions.Bottom-1 && bounds.Height==64 &&
                (last.IsEmpty || (bounds.Left>=last.Right && Math.Abs(bounds.Top-last.Top)<1)),
                name+" remains in the four-action row");
            last=bounds;
        }
        CheckStretchedRow(p,check,quickActions.Skip(1).ToArray());
    }
    static void CheckPanelDrops(Type surface,int[] state,Action<bool,string> check){
        var layout=(int[])state.Clone();
        using(var p=new Demo(surface,0,false,layout)){
            check(p.Drop("Display",true),"drop Display below Sound");
            CheckDisplayBelowSound(p,check);
            check(!p.Drop("Display",true),"reject duplicate Display drop");
            CheckDisplayBelowSound(p,check);
            p.Remember();
        }
        using(var p=new Demo(surface,0,true,layout)){
            CheckDisplayBelowSound(p,check);
            ExpandMixer(p,check);
            CheckDisplayBelowSound(p,check);
            check(p.Bounds(p.SliderNamed("Discord volume")).Bottom<=p.LabelBounds("Display").Top,
                "inline mixer stays within Sound above Display");
            p.SliderNamed("Brave volume").Value=51;
            check(p.Click("Open volume mixer, expanded")==int.MinValue,"collapse mixer with Display stacked");
            CheckMixer(p,false,check);
            check(p.Click("Remove Display from large view")==int.MinValue,"remove stacked Display in place");
            CheckDisplay(p,false,check);CheckAudio(p,true,check);CheckActionRow(p,-1,check);
            check(!p.HasButton("Remove Display from large view"),"Display no longer removable");
            ExpandMixer(p,check);
            check(p.SliderNamed("Brave volume").Value==51,"mixer level survives removing Display");
            p.Click("Open volume mixer, expanded");
            p.Remember();
        }
        using(var p=new Demo(surface,0,false,layout)){
            CheckDisplay(p,false,check);CheckActionRow(p,-1,check);
            check(p.Drop("Display",true) && p.Drop("Screenshot",true),"stack two actions below Sound");
            CheckStretchedRow(p,check,quickActions[1],quickActions[3],quickActions[4]);
            CheckAudio(p,true,check);CheckDisplay(p,true,check);CheckCaptureControls(p,true,check);
            check(!p.HasButton("Screenshot options,") &&
                p.Bounds(p.Find<Button>("Open display settings")).Bottom<=p.Bounds(p.Find<Button>("Area screenshot")).Top &&
                p.Bounds(p.Find<Button>("Area screenshot")).Bottom<=p.ActionsHeading().Top,
                "Screenshot follows Display above quick actions");
            check(p.Click("Remove Display from large view")==int.MinValue,"remove the middle card");
            CheckAudio(p,true,check);CheckDisplay(p,false,check);CheckCaptureControls(p,true,check);
            check(p.HasButton("Display options, collapsed") && p.Click("Remove Screenshot from large view")==int.MinValue,
                "Display returns to the row and Screenshot remains removable");
            CheckActionRow(p,-1,check);
            check(p.Drop("Display",false),"drop on the original target replaces Sound");
            CheckAudio(p,false,check);CheckDisplay(p,true,check);CheckActionRow(p,0,check);
        }
    }
    static void CheckPairedTitles(Demo p,string left,string right,Action<bool,string> check){
        var a=p.CheckCloseHeading(left,"Remove "+left+" from large view",check);
        var b=p.CheckCloseHeading(right,"Remove "+right+" from large view",check);
        check(a.Right<=b.Left && Math.Abs((a.Top+a.Height/2)-(b.Top+b.Height/2))<1,
            left+" and "+right+" headings align side by side");
        var firstCard=p.PanelBounds("Medium view, "+left);
        var secondCard=p.PanelBounds("Medium view, "+right);
        check(firstCard.Right<=secondCard.Left && Math.Abs(firstCard.Top-secondCard.Top)<1 &&
            Math.Abs(firstCard.Width-secondCard.Width)<=1,left+" and "+right+" occupy one paired row");
    }
    static void CheckBlockedDrag(Demo p,string source,string destination,bool right,Action<bool,string> check){
        var target=p.PanelBounds(destination);
        int count=p.CardCount();
        p.Drag(source,right?target.Right-10:target.Left+target.Width/2,target.Top+target.Height/2);
        check(!p.HasText("Replace") && !p.HasText("Swap"),source+" cannot replace "+destination);
        check(!p.Release() && p.CardCount()==count && p.DragLayer().Children.Count==0 && p.PanelBounds(destination)==target,
            "blocked "+source+" drop leaves "+destination+" unchanged");
    }
    static void CheckCardEdges(Demo p,string source,Rect target,Action<bool,string> check,bool moving=false){
        int count=p.CardCount();
        foreach(double x in new[]{target.Left+5,target.Left+target.Width/2,target.Right-5})
        foreach(double y in new[]{target.Top+8,target.Top+target.Height/2,target.Bottom-8}){
            p.Drag(source,x,y);
            p.CheckDropCue(moving?"Swap":"Replace",target,check);
            check(!p.HasText("Add below") && !p.HasText("Add right") && !p.HasText("Move below") &&
                !p.HasText("Move right"),"dragging never offers a new row or column");
        }
        check(!p.Release(true) && p.CardCount()==count && p.DragLayer().Children.Count==0,
            "cancel clears the drop marker without changing card count");
    }
    static void CheckDragTargets(Type surface,int[] state,Action<bool,string> check){
        foreach(bool light in new[]{false,true})using(var demo=new Demo(surface,0,light,(int[])state.Clone())){
            var sound=demo.PanelBounds("Large view, Sound");
            CheckCardEdges(demo,"Display",sound,check);
            CheckCardEdges(demo,"Mic settings",sound,check);
            CheckBlockedDrag(demo,"Taskbar","Large view, Sound",false,check);
            CheckBlockedDrag(demo,"Master Alt+F4","Large view, Sound",false,check);
            check(demo.Promote("Display"),"start drag cue checks on a pairable card");
            var area=demo.PanelBounds("Large view, Display");
            check(AutomationProperties.GetHelpText(demo.Find<Button>("Screenshot options,")).Contains("Ctrl+Right") &&
                !AutomationProperties.GetHelpText(demo.Find<Button>("Sound options,")).Contains("Ctrl+Right"),
                "the keyboard pairing shortcut is advertised only on eligible actions");
            CheckCardEdges(demo,"Sound",area,check);
            CheckCardEdges(demo,"Screenshot",area,check);
        }
        using(var p=new Demo(surface,0,false,(int[])state.Clone())){
            var layer=p.DragLayer();
            var source=p.Find<Button>("Display options,");
            var initial=p.PanelBounds("Large view, Sound");
            check(layer.Children.Count==0,"drag layer starts empty");
            p.Drag("Display",245,172);
            check(layer.Children.Count>0,"dragging lifts the tile into the preview overlay");
            p.Drag("Display",-20,172);
            check(!p.Release() && layer.Children.Count==0 && source.Opacity==1 && !ToolTipService.GetIsEnabled(source),
                "release outside clears the overlay and restores the source tile");
            p.Drag("Display",initial.Left+initial.Width/2,initial.Top+initial.Height/2);
            check(!p.Release(true) && layer.Children.Count==0 && p.PanelBounds("Large view, Sound")==initial,
                "explicit cancellation over a valid target leaves no drag visuals or layout changes");
            CheckAudio(p,true,check);CheckActionRow(p,-1,check);CheckDisplay(p,false,check);

            p.Drag("Display",initial.Right-5,initial.Top+initial.Height/2);
            check(p.Release(),"right edge of Sound replaces the full card");
            CheckDisplay(p,true,check);CheckAudio(p,false,check);CheckActionRow(p,0,check);
            var target=p.PanelBounds("Large view, Display");
            p.Drag("Sound",target.Right-5,target.Top+target.Height/2);
            check(p.Release(),"Sound replaces all of Display even at its right edge");
            CheckAudio(p,true,check);CheckDisplay(p,false,check);CheckActionRow(p,-1,check);
            p.Drag("Display",initial.Right-5,initial.Bottom-8);
            check(p.Release() && p.CardCount()==1,"bottom right of Sound replaces the only card");
            CheckDisplay(p,true,check);CheckAudio(p,false,check);
            var display=p.PanelBounds("Large view, Display");
            p.Drag("Sound",display.Right-5,display.Bottom-8);
            check(p.Release() && p.CardCount()==1,"bottom right of Display replaces the only card");
            CheckAudio(p,true,check);CheckDisplay(p,false,check);
            check(p.Promote("Display"),"prepare a pairable drop target");
            CheckActionRow(p,0,check);
            double middle=display.Left+display.Width/2;
            p.Drag("Screenshot",middle,display.Top+display.Height/2);
            p.Drag("Screenshot",middle,display.Bottom-12);
            p.Drag("Screenshot",display.Right-10,display.Top+display.Height/2);
            check(p.PanelBounds("Large view, Display")==display,"moving between targets preserves card geometry");
            check(p.Release() && layer.Children.Count==0 && p.CardCount()==1,
                "moving across center, bottom, and right replaces one card");
            CheckDisplay(p,false,check);CheckCaptureControls(p,true,check);
            check(p.Promote("Display") && p.PairRight("Taskbar"),"explicit pairing creates a second card");
            CheckPairedTitles(p,"Display","Taskbar",check);
            CheckBlockedDrag(p,"Sound","Medium view, Taskbar",true,check);
            CheckBlockedDrag(p,"Mic settings","Medium view, Taskbar",true,check);
            check(!p.Drop("Sound",false) && p.HasButton("Sound options, collapsed"),
                "Sound cannot replace a medium card through direct drop");
            var right=p.PanelBounds("Medium view, Taskbar");
            p.Drag("Screenshot",right.Right-10,right.Top+right.Height/2);
            check(p.Release() && p.CardCount()==2,"far edge of a paired card replaces it without a third column");
            CheckPairedTitles(p,"Display","Screenshot",check);
            CheckCaptureControls(p,true,check);

            right=p.PanelBounds("Medium view, Screenshot");
            var left=p.PanelBounds("Medium view, Display");
            p.Drag("Sound",right.Right-10,right.Bottom-12);
            check(!p.Release() && layer.Children.Count==0 && p.CardCount()==2,
                "bottom-right drop still rejects Sound in a paired card");
            check(p.Click("Sound options, collapsed")==int.MinValue &&
                p.Click("Add Sound below in large view")==int.MinValue && p.CardCount()==3,
                "explicit Add below still creates a full Sound row");
            var below=p.PanelBounds("Large view, Sound");
            check(below.Top>=Math.Max(left.Bottom,right.Bottom) && Math.Abs(below.Left-left.Left)<1 &&
                Math.Abs(below.Right-right.Right)<1 && below.Bottom<=p.ActionsHeading().Top,
                "explicitly added Sound spans both columns above quick actions");
            CheckBlockedDrag(p,"Sound","Medium view, Display",false,check);
            CheckBlockedDrag(p,"Sound","Medium view, Screenshot",false,check);
            CheckBlockedDrag(p,"Display","Large view, Sound",false,check);
            CheckPairedTitles(p,"Display","Screenshot",check);
            CheckAudio(p,true,check);ExpandMixer(p,check);p.CheckIconMute("Brave",check);CheckAudioLinks(p,check);
        }
        var layout=(int[])state.Clone();
        Action<Demo> checkCards=delegate(Demo p){
            check(p.NamedControls<Button>("Remove Screenshot from large view")==1 &&
                p.NamedControls<Button>("Remove Display from large view")==1 &&
                !p.HasButton("Screenshot options,") && !p.HasButton("Display options,"),
                "moving existing cards keeps both close titles without duplicate shortcuts");
            double top=p.ActionsHeading().Bottom;
            foreach(string action in new[]{"Sound options,",quickActions[1],quickActions[3],quickActions[4]})
                check(p.Bounds(p.Find<Button>(action)).Top>=top-1,action+" survives card rearrangement");
            check(p.DragLayer().Children.Count==0,"card drag leaves the overlay empty");
            CheckDisplay(p,true,check);CheckCaptureControls(p,true,check);
        };
        using(var p=new Demo(surface,0,false,layout)){
            var sound=p.PanelBounds("Large view, Sound");
            check(p.TryDrag("Sound",sound.Right-10,sound.Top+sound.Height/2),
                "Sound can start a drag even as the only card");
            check(!p.Release() && p.DragLayer().Children.Count==0 && p.CardCount()==1 &&
                p.PanelBounds("Large view, Sound")==sound,"dropping Sound on itself has no effect");
            check(p.Drop("Display",true),"start with Display below Sound");
            sound=p.PanelBounds("Large view, Sound");
            CheckCardEdges(p,"Sound",p.PanelBounds("Large view, Display"),check,true);
            CheckDisplayBelowSound(p,check);
            p.Drag("Display",sound.Right-5,sound.Top+sound.Height/2);
            p.CheckDropCue("Swap",sound,check);
            check(p.Release() && p.PanelBounds("Large view, Display").Bottom<=p.PanelBounds("Large view, Sound").Top,
                "Sound can still swap full rows with Display");
            CheckAudio(p,true,check);
            check(p.Click("Remove Sound from large view")==int.MinValue && p.Drop("Screenshot",true),
                "stack Screenshot below Display");
            var display=p.PanelBounds("Large view, Display");
            var shot=p.PanelBounds("Large view, Screenshot");
            p.Drag("Screenshot",display.Left+display.Width/2,display.Top+display.Height/2);
            check(!p.Release(true) && p.PanelBounds("Large view, Display")==display &&
                p.PanelBounds("Large view, Screenshot")==shot,"cancelled title drag neither closes nor moves its card");
            var handle=p.NamedButton("Reorder Screenshot");
            check(handle.Cursor==Cursors.SizeAll && !ToolTipService.GetIsEnabled(handle),
                "cancelled title drag restores its move cursor without enabling a tooltip");
            checkCards(p);
            p.Drag("Screenshot",display.Left+display.Width/2,display.Top+display.Height/2);
            check(p.Release(),"drop Screenshot on Display to swap full rows");
            shot=p.PanelBounds("Large view, Screenshot");display=p.PanelBounds("Large view, Display");
            check(shot.Bottom<=display.Top && shot.Width==display.Width,"Screenshot fills the row above Display");
            checkCards(p);
            p.Drag("Display",shot.Right-10,shot.Top+shot.Height/2);
            check(p.Release() && p.CardCount()==2 && p.PanelBounds("Large view, Display").Bottom<=
                p.PanelBounds("Large view, Screenshot").Top,"right-edge swap keeps both full rows");
            checkCards(p);
            check(p.Click("Remove Display from large view")==int.MinValue && p.PairRight("Display"),
                "pair explicitly for title swap checks");
            CheckPairedTitles(p,"Screenshot","Display",check);
            p.Remember();
        }
        using(var p=new Demo(surface,0,true,layout)){
            checkCards(p);CheckPairedTitles(p,"Screenshot","Display",check);
            var display=p.PanelBounds("Medium view, Display");
            p.Drag("Screenshot",display.Left+display.Width/2,display.Top+display.Height/2);
            check(p.Release() && p.CardCount()==2,"center drop swaps the sides of a pair");
            checkCards(p);CheckPairedTitles(p,"Display","Screenshot",check);
            display=p.PanelBounds("Medium view, Display");
            p.Drag("Screenshot",display.Left+display.Width/2,display.Bottom-12);
            p.CheckDropCue("Swap",display,check);
            check(p.Release() && p.CardCount()==2,"bottom-edge swap keeps the existing pair");
            checkCards(p);CheckPairedTitles(p,"Screenshot","Display",check);
            check(p.Click("Remove Screenshot from large view")==int.MinValue && p.Drop("Screenshot",true),
                "explicit Add below restores separate rows");
            p.Remember();
        }
        using(var p=new Demo(surface,0,false,layout)){
            checkCards(p);
            check(p.PanelBounds("Large view, Display").Bottom<=p.PanelBounds("Large view, Screenshot").Top,
                "restored cards stay in separate rows");
        }
    }
    static void CheckPanelPairs(Type surface,int[] state,Action<bool,string> check){
        var layout=(int[])state.Clone();
        using(var p=new Demo(surface,0,false,layout)){
            CheckMoreActions(p,false,check);
            check(!p.PairRight("Display"),"cannot add Display to the right of Sound");
            CheckActionRow(p,-1,check);CheckAudio(p,true,check);CheckDisplay(p,false,check);
            check(p.Click("Display options, collapsed")==int.MinValue &&
                !p.HasButton("Add Display to right in large view"),
                "Display picker offers no right-hand slot beside Sound");
            p.CheckCloseHeading("Display","Close quick picker",check);
            check(p.Click("Close quick picker")==int.MinValue && p.HasButton("Display options, collapsed"),
                "clicking the chevron closes just the Display picker");
            CheckAudio(p,true,check);CheckDisplay(p,false,check);
            check(p.Promote("Display") && !p.PairRight("Sound"),"Sound cannot be added to the right of Display");
            CheckActionRow(p,0,check);CheckAudio(p,false,check);CheckDisplay(p,true,check);
            check(p.Click("Sound options, collapsed")==int.MinValue &&
                !p.HasButton("Add Sound to right in large view") && p.CancelPicker(),
                "Sound picker offers no medium layout");
            check(p.PairRight("Screenshot"),"pair Screenshot to the right of Display");
            check(!p.PairRight("Taskbar"),"reject a third card in one row");
            CheckPairedTitles(p,"Display","Screenshot",check);
            CheckDisplay(p,true,check);CheckCaptureControls(p,true,check);
            p.Remember();
        }
        using(var p=new Demo(surface,0,true,layout)){
            CheckPairedTitles(p,"Display","Screenshot",check);
            CheckMoreActions(p,true,check);
            check(p.Click("Remove Screenshot from large view")==int.MinValue,"close the right title in place");
            CheckShots(p,false,check);CheckDisplay(p,true,check);CheckActionRow(p,0,check);
            check(p.Click("Screenshot options, collapsed")==int.MinValue,"open Screenshot picker");
            p.CheckCloseHeading("Screenshot","Close quick picker",check);
            check(p.Click("Add Screenshot to right in large view")==int.MinValue,"pair from the Screenshot picker");
            CheckPairedTitles(p,"Display","Screenshot",check);
            check(!p.HasButton("Close quick picker"),"pairing closes the picker");
            double narrow=p.PanelBounds("Medium view, Screenshot").Width;
            check(p.Click("Remove Display from large view")==int.MinValue,"close the left title in place");
            CheckDisplay(p,false,check);CheckCaptureControls(p,true,check);
            check(p.PanelBounds("Large view, Screenshot").Width>narrow && p.HasButton("Display options, collapsed"),
                "remaining Screenshot expands to full width and Display returns to quick actions");
        }
        using(var p=new Demo(surface,0,false,(int[])state.Clone())){
            check(p.Promote("Display"),"prepare Display for alternate pairs");
            foreach(var item in new[]{new{Name="Master Alt+F4",Marker="Master Alt-F4,"},
                new{Name="Screenshot",Marker="Area screenshot"},new{Name="Taskbar",Marker="Hide taskbar,"}}){
                check(p.PairRight(item.Name),"pair "+item.Name+" with Display");
                CheckPairedTitles(p,"Display",item.Name,check);
                var marker=p.Bounds(p.Find<Button>(item.Marker));
                check(marker.Left>=p.PanelBounds("Medium view, Display").Right &&
                    marker.Bottom<=p.ActionsHeading().Top,item.Name+" controls stay in the right column");
                check(p.Click("Remove "+item.Name+" from large view")==int.MinValue,"close paired "+item.Name);
                CheckActionRow(p,0,check);
            }
            check(p.PairRight("Screenshot") && p.Drop("Taskbar",false),"replace just the left card");
            CheckPairedTitles(p,"Taskbar","Screenshot",check);
            CheckCaptureControls(p,true,check);CheckDisplay(p,false,check);CheckAudio(p,false,check);
            check(p.HasButton("Display options, collapsed"),"swap restores Display and leaves Screenshot on the right");
        }
    }
    static bool Clear(Brush brush){
        var solid=brush as SolidColorBrush;
        return brush==null || brush.Opacity==0 || (solid!=null && solid.Color.A==0);
    }
    static void CheckChrome(Demo p,Action<bool,string> check){
        p.CheckTitleDot("Quick Menu",check);
        foreach(string text in new[]{"Ctrl + Tab","  Switch tabs","P","  Pin","Esc","  Close"})
            check(!p.HasText(text),"footer no longer displays "+text.Trim());
        var button=p.Find<Button>("Add section");
        var add=p.Bounds(button);
        check(add.Width>0 && add.Left<p.root.ActualWidth*.15 && add.Top>p.root.ActualHeight*.7,"add button at bottom left");
        var glyph=button.Content as TextBlock;
        check(glyph!=null && (glyph.Text=="\uE710" || glyph.Text=="+"),"plain plus glyph");
        check(Math.Abs(add.Height-28)<1,"compact 28-unit add button");
        check(Clear(button.Background) && Clear(button.BorderBrush),"no plus background or border at rest");
        var debug=p.Bounds(p.Find<Button>("Debug"));
        check(debug.Top>=add.Bottom && debug.Top-add.Bottom<=38,"debug bar directly below menu");
        check(p.root.ActualHeight-debug.Bottom<=14,"collapsed bar leaves no empty debug area");
        var mouse=p.LabelBounds("84%");
        var headset=p.LabelBounds("67%");
        foreach(var level in new[]{mouse,headset})
            check(level.Left>=p.root.ActualWidth*.65 && level.Right<=p.root.ActualWidth && level.Top>=add.Top-1 && level.Bottom<=add.Bottom+1,
                "peripheral percentage on right of footer");
        check(p.root.ActualWidth-Math.Max(mouse.Right,headset.Right)<=28,"peripheral strip aligned to right edge");
        check(!mouse.IntersectsWith(headset),"peripheral percentages do not overlap");
        var links=p.Buttons("Open Logitech G HUB for ");
        check(links.Length==2 && links.All(link=>link.IsEnabled),"two active G HUB preview controls");
        foreach(string sample in new[]{"84%","67%"})
            check(links.Count(link=>p.ShowsLabel(link,sample))==1,"G HUB button contains "+sample);
    }
    static readonly string[] timerControls={"Timer normal","Timer warning","Timer critical","Play timer","Pause timer","Reset timer"};
    static void PumpTimerTicks(){
        // Let the preview's 40 ms DispatcherTimer run on this STA thread.
        var frame=new DispatcherFrame();
        var stop=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
        stop.Tick+=delegate{stop.Stop();frame.Continue=false;};
        stop.Start();Dispatcher.PushFrame(frame);
    }
    static void CheckDebug(Demo p,Action<bool,string> check){
        double baseHeight=p.root.ActualHeight;
        var bar=p.Bounds(p.Find<Button>("Debug"));
        check(!timerControls.Any(p.HasButton),"debug controls hidden by default");
        check(p.Click("Debug")==int.MinValue,"open debug panel in place");
        check(p.root.ActualHeight>baseHeight,"debug panel expands the canvas");
        foreach(string name in timerControls){
            var control=p.Bounds(p.Find<Button>(name));
            check(control.Top>=bar.Bottom && control.Bottom<=p.root.ActualHeight+1,name+" in debug panel");
        }
        foreach(string name in timerControls)
            check(p.Click(name)==int.MinValue,name+" remains in preview");
        var ring=p.SliderNamed("Ring");
        check(ring.Minimum==1 && ring.Maximum==4,"ring thickness ranges from 1 to 4 px");
        p.Click("Timer warning");
        var warning=p.Track("Timer remaining");
        p.Click("Timer critical");
        var critical=p.Track("Timer remaining");
        p.Click("Red timer color");
        check(warning==critical && critical==p.Track("Timer remaining"),
            "warning and critical default to the Red swatch or its high-contrast equivalent");
        p.SliderNamed("Duration").Value=10;
        p.Click("Timer critical");p.MovePointer();
        check(p.SliderNamed("Timer remaining").Value==10,"pointer leaves a paused red preset unchanged");
        p.Click("Play timer");p.MovePointer();
        check(p.SliderNamed("Timer remaining").Value==45,"pointer restores a running red timer to 4.5 of 10 seconds");
        for(int i=0;i<3;i++){
            p.MovePointer();
            check(p.SliderNamed("Timer remaining").Value==45,"continued pointer movement holds the rescued time");
        }
        p.Click("Timer normal");p.Click("Play timer");
        PumpTimerTicks();
        double running=p.SliderNamed("Timer remaining").Value;
        check(running>0 && running<80,"debug countdown advances before pinning");
        check(p.Click("Pin menu (P)")==int.MinValue,"pin without leaving debug");
        double paused=p.SliderNamed("Timer remaining").Value;
        PumpTimerTicks();
        check(paused>0 && paused<=running && p.SliderNamed("Timer remaining").Value==paused,
            "pinning pauses the running countdown");
        check(p.Click("Unpin menu (P)")==int.MinValue && p.SliderNamed("Timer remaining").Value==100,
            "unpinning restores the full countdown");
        check(p.Click("Debug")==int.MinValue,"collapse debug panel in place");
        check(!timerControls.Any(p.HasButton) && Math.Abs(p.root.ActualHeight-baseHeight)<1,"collapse restores original layout");
    }
    static void CheckOrder(Demo p,Action<bool,string> check,params string[] order){
        string description=String.Join(" + ",order);
        var primary=p.NamedButton(order[0]+" tab, selected");
        check(!p.HasButton("Apps tab") && !p.HasButton("Pin apps") && !p.HasButton("Manage usage apps"),
            description+" has no separate app usage tab or duplicate management controls");
        foreach(string name in sections){
            string marker=markers[Array.IndexOf(sections,name)];
            int index=Array.IndexOf(order,name);
            var tab=p.NamedButton(name+" tab"+(index==0?", selected":""));
            check(p.Buttons(marker).Length==(index>=0?1:0),description+" content for "+name);
            check((AutomationProperties.GetItemStatus(tab)=="Open")==(index>=0),
                description+" announces the open state of "+name);
            check(p.NamedControls<Button>("Remove "+name)==0 && !p.ShowsLabel(tab,"\uE76C") && p.ShowsLabel(tab,name),
                description+" displays "+name+" without a removal chevron");
            if(index<0)continue;
            check(p.TabIndicator(tab)==p.TabIndicator(primary),description+" highlights "+name+" alongside the primary tab");
            if(order.Length>1){
                var help=AutomationProperties.GetHelpText(tab);
                check(tab.Cursor==Cursors.SizeAll && help.Contains("Click") && help.Contains("Delete"),
                    name+" exposes its drag cursor and mouse and keyboard close commands");
            }
        }
        check(p.NamedControls<Button>(order[0]+" tab, selected")==1,description+" keeps first tab selected");
        double bottom=0;
        foreach(string name in order){
            var marker=p.Find<Button>(markers[Array.IndexOf(sections,name)]);
            var rect=p.Bounds(marker);
            check(rect.Height>0 && rect.Top>=bottom,description+" section order at "+name);
            bottom=rect.Bottom;
        }
        var add=p.Find<Button>("Add section");
        check(add.IsEnabled==(order.Length<sections.Length),description+" plus availability");
        check(p.NamedControls<Button>("Debug")==1,description+" has one debug bar");
    }
    static void Add(Demo p,string name,Action<bool,string> check){
        check(p.Click("Add section")==int.MinValue,"section picker opens in place");
        foreach(string other in sections){
            string marker=markers[Array.IndexOf(sections,other)];
            if(p.HasButton(marker))
                check(!p.HasButton("Add "+other) || !p.Find<Button>("Add "+other).IsEnabled,"cannot duplicate "+other);
        }
        check(p.Click("Add "+name)==int.MinValue,"append "+name+" without switching");
        check(!sections.Any(s=>p.HasButton("Add "+s)),"picker closes after appending "+name);
    }
    static void CheckLastTab(Demo p,string name,Action<bool,string> check){
        const string reopen="Open Quick Menu";
        check(p.Click(p.NamedButton(name+" tab, selected"))==int.MinValue,"close the last "+name+" tab in place");
        check(p.NamedControls<Button>(reopen)==1 && !markers.Any(p.HasButton) && !p.HasButton("Add section"),
            "the collapsed preview hides section controls and offers one reopen button");
        check(p.Click(p.NamedButton(reopen))==int.MinValue && !p.HasButton(reopen),"restore "+name+" in place");
        CheckOrder(p,check,name);
    }
    static void CheckActionsOnly(Demo p,Action<bool,string> check){
        CheckOrder(p,check,"Quick actions");
        check(p.CardCount()==0 && p.NamedControls<Slider>("Output volume")==0,
            "Quick actions alone has no large card or permanent volume slider");
        var tiles=new[]{"Sound options,"}.Concat(quickActions).Select(name=>p.Find<Button>(name)).ToArray();
        CheckFourColumns(p,tiles,check,"Standalone Quick actions");
        foreach(var tile in tiles){
            var rect=p.Bounds(tile);
            check(tile.IsEnabled && rect.Width>0 && rect.Height>0 && rect.Top>=p.ActionsHeading().Bottom-1,
                "available standalone action "+AutomationProperties.GetName(tile));
            foreach(var other in tiles.Where(b=>b!=tile)){
                var overlap=Rect.Intersect(rect,p.Bounds(other));
                check(overlap.Width<=1 || overlap.Height<=1,"standalone tiles do not overlap");
            }
        }
        check(p.Click("Sound options, collapsed")==int.MinValue && p.CardCount()==0,
            "standalone Sound opens a picker without creating a large view");
        CheckAudio(p,true,check);
        check(p.CancelPicker(),"Escape closes standalone Sound");
        p.Layout();CheckAudio(p,false,check);
        check(p.Click("Mic settings options, collapsed")==int.MinValue && p.CardCount()==0 &&
            p.NamedControls<Slider>("Input volume")==1,"standalone Mic settings opens input controls");
        check(p.Click("Close quick picker")==int.MinValue && p.NamedControls<Slider>("Input volume")==0,
            "closing the standalone mic picker restores the action row");
        check(p.Click("More actions, collapsed")==int.MinValue && p.HasButton(manageActions) &&
            moreActions.All(p.HasButton),"standalone More actions exposes the launcher list");
        check(p.CancelPicker(),"Escape closes the standalone launcher list");
        p.Layout();CheckOrder(p,check,"Quick actions");
    }
    static void CheckStacks(Type surface,bool light,int[] state,Action<bool,string> check){
        using(var p=new Demo(surface,0,light,(int[])state.Clone())){
            CheckChrome(p,check);CheckDebug(p,check);
            CheckOrder(p,check,"System","Quick actions");
            check(p.Click("Quick actions tab")==int.MinValue,"close the default Quick actions tab");
            CheckOrder(p,check,"System");
            check(p.Click("Speakers,")==0,"default System keeps its route after closing Quick actions");
            Add(p,"Quick actions",check);
            CheckOrder(p,check,"System","Quick actions");
            check(p.Click("System tab")==int.MinValue,"close the default System tab without removing Quick actions");
            CheckActionsOnly(p,check);
        }
        foreach(int page in primaryPages){
            var local=(int[])state.Clone();
            string first=sections[Array.IndexOf(primaryPages,page)];
            // Reverse additions in light mode so action controls are tested both
            // above and below the System card.
            var remaining=sections.Where(s=>s!=first).ToArray();
            if(light)Array.Reverse(remaining);
            string second=remaining[0],third=remaining[1],fourth=remaining[2];
            using(var p=new Demo(surface,page,light,local)){
                CheckChrome(p,check);
                CheckOrder(p,check,first);
                if(page==10)CheckActionsOnly(p,check);
                CheckLastTab(p,first,check);
                p.Click("Add section");
                check(remaining.All(s=>p.HasButton("Add "+s)) && !p.HasButton("Add Apps"),"picker lists all three remaining sections");
                p.Click("Add section");
                check(!sections.Any(s=>p.HasButton("Add "+s)),"picker can be dismissed");
                Add(p,second,check);CheckOrder(p,check,first,second);
                check(p.Click(second+" tab")==int.MinValue,"single click closes a secondary tab");
                CheckOrder(p,check,first);
                check(p.Click(second+" tab")==int.MinValue,"single click restores the closed tab");
                CheckOrder(p,check,first,second);
                check(p.Click(third+" tab")==int.MinValue,"single click on a closed tab appends it in place");
                CheckOrder(p,check,first,second,third);
                Add(p,fourth,check);CheckOrder(p,check,first,second,third,fourth);
                check(p.Click(second+" tab")==int.MinValue,"single click removes the middle section");
                CheckOrder(p,check,first,third,fourth);
                check(p.Click(second+" tab")==int.MinValue,"reopen the middle section in place");
                CheckOrder(p,check,first,second,third,fourth);
                check(p.Click(fourth+" tab")==int.MinValue,"close the fourth section in place");
                CheckOrder(p,check,first,second,third);
                check(p.Click(second+" tab")==int.MinValue,"remove the reopened section");
                CheckOrder(p,check,first,third);
                check(p.Click(third+" tab")==int.MinValue,"single click removes the last section of a pair");
                CheckOrder(p,check,first);
                Add(p,third,check);
                check(p.Click(first+" tab")==int.MinValue,"single click removes the primary section");
                CheckOrder(p,check,third);
                CheckLastTab(p,third,check);
            }
            using(var p=new Demo(surface,page,light,local)){
                p.Click("Add section");
                check(p.CancelPicker() && !p.CancelPicker() && !p.HasButton("Add "+second),"escape only consumes open picker");
                Add(p,second,check);Add(p,third,check);Add(p,fourth,check);
                CheckOrder(p,check,first,second,third,fourth);
                check(p.Click("CPU ")==int.MinValue && p.ShowsLabel(p.Find<Button>("Quit Discord"),"8.4%"),
                    "Performance CPU updates the existing Discord shortcut");
                check(p.Click("GPU ")==int.MinValue && p.ShowsLabel(p.Find<Button>("Quit Discord"),"1.4%"),
                    "Performance GPU updates the existing Discord shortcut");
                check(p.Click("RAM ")==int.MinValue && p.ShowsLabel(p.Find<Button>("Quit Discord"),"8.5%"),
                    "Performance RAM restores the Discord share");
                check(p.Limit(480)>480 && p.root.ActualHeight<=481,"large stack fits shorter live preview");
                p.Limit(1200);
                check(p.root.ActualHeight>480,"resizing restores natural height");
                p.SliderNamed("Output volume").Value=49;
                check(p.Click("Speakers,")==page,"output change returns to original first section");
                p.Remember();
            }
            using(var p=new Demo(surface,page,!light,local)){
                CheckOrder(p,check,first,second,third,fourth);
                check(p.SliderNamed("Output volume").Value==49,"volume survives stacked navigation");
                ExpandMixer(p,check);
                CheckAudioLinks(p,check);
                CheckOrder(p,check,first,second,third,fourth);
            }
            using(var p=new Demo(surface,1,light,local))
                check(p.Click("Back")== (page==11?0:page),"back returns to first section in stack");
            using(var p=new Demo(surface,page,light,local)){
                CheckOrder(p,check,first,second,third,fourth);
                check(p.Click(fourth+" tab")==int.MinValue,"remove fourth tab after restoring the layout");
                CheckOrder(p,check,first,second,third);
                check(p.Click(third+" tab")==int.MinValue,"remove the last restored tab in place");
                CheckOrder(p,check,first,second);
                check(p.Click(second+" tab")==int.MinValue,"single click removes a restored secondary tab");
                CheckOrder(p,check,first);
            }
        }
    }
    public static void Run(string root) {
        if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)throw new InvalidOperationException("Use an STA thread.");
        Application own=Application.Current==null?new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown}:null;
        try {
            var surface=LiveCompiler.Compile(root).GetType("QuickMenu.Surface",true);
            var state=new[]{-1,100,100,1,1,1,0,0,0,0,0,72,0,0,0,38,0,86,0,64,0,22,0,30,1};
            Array.Resize(ref state,40);
            int count=0;
            Action<bool,string> check=(ok,label)=>{if(!ok)throw new Exception("Failed "+label);count++;};
            foreach(int page in new[]{9,5})foreach(bool light in new[]{false,true})
                using(var p=new Demo(surface,page,light,(int[])state.Clone()))p.CheckUsageToggle(check);
            foreach(bool light in new[]{false,true}){
                var pinnedState=(int[])state.Clone();
                pinnedState[8]=3; // Performance is the originating category.
                using(var p=new Demo(surface,5,light,pinnedState))p.CheckPinnedShortcuts(check);
            }
            foreach(bool light in new[]{false,true})CheckStacks(surface,light,state,check);
            CheckActionColors(surface,state,check);
            CheckMicrophone(surface,state,check);
            CheckPinnedLaunchers(surface,state,check);
            CheckActionOrdering(surface,state,check);
            CheckPanelDrops(surface,state,check);
            CheckPanelPairs(surface,state,check);
            CheckDragTargets(surface,state,check);
            var options=(int[])state.Clone();
            using(var p=new Demo(surface,0,false,options)){
                p.Click("Debug");p.Click("Timer warning");p.Click("Iris timer color");
                p.SliderNamed("Duration").Value=15;
                p.SliderNamed("Ring").Value=4;
                p.SliderNamed("Mouse").Value=12;p.SliderNamed("Headset").Value=46;p.Layout();
                check(p.HasText("12%") && p.HasText("46%"),"preview battery values update");
                check(p.SliderNamed("Timer remaining").Value==30,"warning preset at 30 percent");
                check(p.Click("Shortcuts tab")==int.MinValue && p.NamedControls<Button>("Manage apps")==1 && p.HasButton("Timer warning"),
                    "adding Shortcuts keeps debug controls open");
                p.Remember();
            }
            using(var p=new Demo(surface,9,true,options)){
                check(p.HasButton("Timer warning") && p.SliderNamed("Duration").Value==15 && p.SliderNamed("Ring").Value==4,"debug values restored");
                check(p.HasText("12%") && p.HasText("46%"),"peripheral preview restored");
                if(!SystemParameters.HighContrast)check(p.HasText("#6843B2"),"customized warning color follows theme");
                p.Click("Timer critical");check(p.SliderNamed("Timer remaining").Value==10,"critical preset at 10 percent");
                p.Click("Reset timer");check(p.SliderNamed("Timer remaining").Value==100,"timer reset to full");
            }
            Color sample=Color.FromRgb(0xE3,0x00,0x8C);
            check(ExpectedTint(sample,false)==Color.FromRgb(0xF4,0x99,0xD1),"original dark Windows tint");
            check(ExpectedTint(sample,true)==Color.FromRgb(0xB6,0x00,0x70),"original light Windows tint");
            Color? accent=SystemParameters.HighContrast?null:WindowsAccent();
            if(!accent.HasValue)Console.WriteLine("Skipped Windows accent comparison: "+(SystemParameters.HighContrast?"high contrast":"no AccentColorMenu"));
            else foreach(bool light in new[]{false,true}){
                string theme=light?"light":"dark";
                Color expected=ExpectedTint(accent.Value,light);
                Action<Color,string> exact=(actual,control)=>check(actual==expected,theme+" "+control+" expected "+expected+" got "+actual);
                var styles=(int[])state.Clone();
                using(var p=new Demo(surface,2,light,styles)){
                    exact(p.Track("Panel opacity"),"initial System style");
                    p.Click("Mint style");
                    if(p.Track("Panel opacity")==expected)p.Click("Iris style");
                    check(p.Track("Panel opacity")!=expected,theme+" preset overrides Windows accent");
                    p.Click("System style");
                    check(p.NamedControls<Button>("System style, selected")==1,theme+" System style reselected");
                    exact(p.Track("Panel opacity"),"restored System style");
                }
                using(var p=new Demo(surface,0,light,styles)){
                    exact(p.Track("Output volume"),"output slider");
                    var device=p.Find<Button>("Headphones,");
                    check(AutomationProperties.GetName(device).EndsWith(", selected"),theme+" selected audio device");
                    exact(((SolidColorBrush)device.Background).Color,"selected audio device");
                }
                Console.WriteLine("Verified "+theme+" Windows accent "+accent.Value+" tinted to "+expected);
            }
            foreach(bool light in new[]{false,true})foreach(int page in primaryPages.Concat(new[]{0}))
            using(var p=new Demo(surface,page,light,(int[])state.Clone())){
                check(p.root.ActualWidth>0 && p.root.ActualHeight>0,"primary layout "+page);
                if(page==0 || page==11){
                    foreach(var device in new[]{new{Name="Speakers",Detail="Realtek Audio"},new{Name="Headphones",Detail="Wireless headset"}}){
                        var tile=p.Find<Button>(device.Name+",");
                        check(tile.ActualHeight>0 && tile.ActualWidth>=2.5*tile.ActualHeight,device.Name+" wide output button");
                        check(p.ShowsLabel(tile,device.Name) && p.ShowsLabel(tile,device.Detail),device.Name+" labels inside button");
                        check(!String.IsNullOrWhiteSpace(tile.ToolTip as string),device.Name+" device details");
                        CheckButtonHint(tile,false,check);
                    }
                    check(!p.HasText("Main display") && !p.HasButton("All displays"),"main display section removed");
                    check(!p.HasButton("Display 1,") && !p.HasButton("Display 2,"),"display selector tiles removed");
                    p.CheckOutputIcons(check);
                    CheckAudio(p,true,check);
                    if(page==0)CheckActionRow(p,-1,check);
                    else check(p.CardCount()==1 && !p.HasButton("More actions,") && !p.HasButton("Reorder Quick actions"),
                        "System alone contains only the full-width Sound view");
                }
                foreach(string name in quickActions)
                    check(p.Buttons(name).Length==(page==0 || page==10?1:0),name+" placement on page "+page);
                check(p.Buttons("Sound options,").Length==(page==10?1:0),"Sound tile only when Quick actions is shown alone");
                foreach(string name in removedSettings)
                    check(p.NamedControls<Button>(name)==0,name+" removed from page "+page);
                if(page==0){
                    CheckDisplay(p,false,check);
                    check(p.Click("Display options, collapsed")==int.MinValue,"open Display in place");
                    CheckDisplay(p,true,check);CheckAudio(p,true,check);
                    check(p.Click("Display options, expanded")==int.MinValue,"close Display in place");
                    CheckDisplay(p,false,check);
                    ExpandMixer(p,check);
                    check(p.Click("Open volume mixer")==int.MinValue,"close compact mixer in place");
                    CheckMixer(p,false,check);
                    ExpandShots(p,check);
                    check(p.Click("Screenshot options,")==int.MinValue,"collapse screenshot options without navigation");
                    CheckShots(p,false,check);
                    CheckSwaps(p,check);
                }
                for(int i=0;i<tabNames.Length;i++){
                    string name=tabNames[i];
                    bool active=page==primaryPages[i] || (page==0 && sections[i]=="System");
                    bool open=active || (page==0 && sections[i]=="Quick actions");
                    var tab=p.Find<Button>(name);
                    check(AutomationProperties.GetName(tab)==name+(active?", selected":""),"selected state for "+name+" on page "+page);
                    check((AutomationProperties.GetItemStatus(tab)=="Open")==open,"open state for "+name+" on page "+page);
                    if(open && accent.HasValue){
                        Color expected=ExpectedTint(accent.Value,light);
                        check(p.TabIndicator(tab)==expected,name+" indicator matches "+expected+" in "+(light?"light":"dark"));
                    }
                    if(!open){
                        check(p.Click(name)==int.MinValue && p.HasButton(markers[i]),"append "+name+" from page "+page);
                        check(p.Click(name)==int.MinValue && !p.HasButton(markers[i]),"remove appended "+name);
                    }
                }
            }
            Color dark;
            using(var p=new Demo(surface,0,false,state)){
                dark=p.SurfaceColor();
                check(p.SliderNamed("Output volume").Value==72,"audio output level");
                check(p.NamedControls<Slider>("Brave volume")==0 && p.NamedControls<Slider>("Discord volume")==0,"app sliders stay in mixer");
                check(p.Click("Preferences")==2,"gear navigation");
                ExpandMixer(p,check);
                p.CheckIconMute("Brave",check);
                p.CheckIconMute("Discord",check);
                CheckAudioLinks(p,check);
                ExpandShots(p,check);
                p.Click("Save PNG,");
                check(state[4]==1 && state[5]==0,"mock capture destination");
            }
            using(var p=new Demo(surface,9,false,state)){
                var manage=p.NamedButton("Manage apps");
                check(manage.IsEnabled && p.ShowsLabel(manage,"Manage") &&
                    p.ShowsLabel(p.NamedButton("Reorder Shortcuts"),"Shortcuts") &&
                    !p.HasButton("Pin apps") && !p.HasButton("Pin metrics") && !p.HasButton("Manage usage apps"),
                    "Shortcuts has one visible management control and a single section header");
                foreach(string metric in new[]{"CPU","RAM","GPU"})
                    check(!p.HasButton("Select "+metric) && !p.HasButton(metric+" "),
                        "Shortcuts leaves "+metric+" selection to Performance");
                p.CheckAppUsage(true,check);
                check(p.Click("Quit Discord")==int.MinValue && p.HasText("Quit Discord?") && p.HasButton("Cancel"),
                    "shortcut opens the quit confirmation in place");
                check(p.Click("Cancel")==int.MinValue && !p.HasText("Quit Discord?") &&
                    p.NamedControls<Button>("Shortcuts tab, selected")==1 && p.Buttons("Quit ").Length==5,
                    "Cancel returns to Shortcuts without changing running apps");
                check(p.Click("Quit Brave")==int.MinValue && p.HasText("Quit Brave?") &&
                    p.Click("Cancel")==int.MinValue && p.Buttons("Quit ").Length==5,
                    "the custom app in the fifth slot opens and cancels its own quit prompt");
                check(p.Click("Manage apps")==4,"Shortcuts opens the app library");
            }
            var sparse=(int[])state.Clone();
            using(var p=new Demo(surface,9,false,sparse))p.Remember();
            // The preview stores the missing client bits above its display digit.
            sparse[37]=120+sparse[37]%10;
            using(var p=new Demo(surface,9,false,sparse)){
                check(p.Buttons("Quit ").Length==2 && p.Buttons("Pin app in slot ").Length==3,
                    "two running apps leave three available shortcut slots");
                foreach(int slot in new[]{3,4,5}){
                    var add=p.NamedButton("Pin app in slot "+slot);
                    check(p.ShowsLabel(add,"Pin app") && p.Click(add)==int.MinValue && p.HasPinAppPicker() &&
                        new[]{"Pin Discord","Pin Steam","Pin Brave","Cancel pin app"}.All(p.HasButton),
                        "slot "+slot+" opens the inline app picker");
                    check(p.Click("Cancel pin app")==int.MinValue && !p.HasPinAppPicker() && !p.HasButton("Cancel pin app") &&
                        p.Buttons("Quit ").Length==2 && p.Buttons("Pin app in slot ").Length==3,
                        "cancel leaves both running apps and three empty slots in place");
                }
                check(p.Click("Manage apps")==4,"Manage still opens the app library after canceling an inline pin");
            }
            using(var p=new Demo(surface,3,false,state)){
                p.CheckPerformanceCards(check);
                check(!p.HasButton("Toggle pinned shortcuts"),"only the detached panel offers the shortcut switch");
                check(p.Click("Pin metrics")==5 && !p.HasButton("Manage usage apps") && !p.HasButton("Manage apps"),
                    "Performance opens the compact gauges without app controls");
                p.Click("CPU ");
                check(state[3]==0,"metric selection");
            }
            var desktop=(int[])state.Clone();
            using(var p=new Demo(surface,0,false,desktop)){
                check(p.Click("Hide taskbar,")==0 && desktop[9]==1,"mock taskbar toggle");
                check(p.Click("Master Alt-F4,")==0 && desktop[10]==1,"mock Master Alt-F4 toggle");
            }
            using(var p=new Demo(surface,0,false,desktop)){
                check(p.Click("Show taskbar,")==0 && desktop[9]==0,"mock taskbar restore");
            }
            // This independent mixer visit has no owning tab or stack to return to.
            state[8]=0;
            using(var p=new Demo(surface,1,true,state)){
                p.CheckTitleDot("Volume mixer",check);
                if(!SystemParameters.HighContrast)check(p.SurfaceColor()!=dark,"light and dark surfaces differ");
                foreach(string app in new[]{"Brave","Discord","PushFPS","Steam","System sounds"})
                    p.CheckAppRow(app,check);
                p.CheckIconMute("Brave",check);
                p.CheckIconMute("Discord",check);
                check(p.SliderNamed("Output volume").Value==72,"fixture output level");
                check(p.SliderNamed("Brave volume").Value==38 && p.SliderNamed("Discord volume").Value==86,"mixer application levels");
                p.SliderNamed("Output volume").Value=41;
                p.SliderNamed("Brave volume").Value=16;
                p.Click("Mute Output volume");p.Remember();
                check(state[11]==41 && state[12]==1,"master level and mute");
                check(p.SliderNamed("Brave volume").Value==16 && p.SliderNamed("Discord volume").Value==86,"independent mixer levels");
                p.Click("Unmute Output volume");
                check(state[12]==0,"unmute");
                check(p.Click("Back")==-1,"back navigation");
            }
            using(var p=new Demo(surface,1,false,state)){
                check(p.SliderNamed("Brave volume").Value==16,"session survives theme change");
                int defaultOutput=state[7];
                p.CheckMixerOutputs(defaultOutput==0?"Headphones":"Speakers",check);
                foreach(string device in new[]{"Speakers","Headphones"}){
                    check(p.Click("View "+device)==int.MinValue,"view "+device+" within mixer");
                    p.CheckMixerOutputs(device,check);
                    check(state[7]==defaultOutput,"viewing "+device+" preserves default output");
                    check(p.SliderNamed("Brave volume").Value==16 && p.SliderNamed("Output volume").Value==41,"levels survive output preview");
                }
            }
            using(var p=new Demo(surface,2,false,state)){
                p.CheckTitleDot("Preferences",check);
                p.Click("Mint style");var before=p.Track("Panel opacity");
                p.Click("Iris style");
                check(state[0]==2 && (SystemParameters.HighContrast || p.Track("Panel opacity")!=before),"accent switch");
                p.SliderNamed("Panel opacity").Value=65;p.SliderNamed("Buttons opacity").Value=40;p.Remember();
                check(state[1]==65 && state[2]==40,"independent opacity controls");
                p.Click("Reset panel opacity");
                check(state[1]==100 && state[2]==40,"separate reset");
            }
            using(var p=new Demo(surface,0,true,state)){
                check(p.SliderNamed("Output volume").Value==41,"master state survives a new surface");
                ExpandShots(p,check);
                p.Click("Save PNG,");
                check(state[4]==1 && state[5]==1,"capture selection survives a new surface");
            }
            using(var p=new Demo(surface,1,true,state)){
                check(p.SliderNamed("Output volume").Value==41 && p.SliderNamed("Brave volume").Value==16,"volume survives capture option change");
            }
            using(var p=new Demo(surface,3,true,state)){
                check(AutomationProperties.GetName(p.Find<Button>("CPU ")).EndsWith("selected"),"metric survives a new surface");
            }
            foreach(int page in new[]{4,5,6,7,8})using(var p=new Demo(surface,page,false,state)){
                check(p.root.ActualHeight>0 && p.root.ActualWidth>0,"page "+page);
                if(page==4)p.CheckTitleDot("My apps",check);
                if(page==5 || page==6){
                    var back=p.Bounds(p.NamedButton("Back"));
                    check(back.Left>p.root.ActualWidth*.8 && !p.HasButton("Close pinned panel") && !p.HasButton("Dismiss"),
                        "compact page "+page+" has Back on the right");
                    p.CheckAppUsage(false,check);
                    if(page==5)check(new[]{"CPU ","RAM ","GPU "}.All(p.HasButton),
                        "compact Metrics shows gauges above five usage tiles");
                }
                if(page==8)p.CheckTitleDot("Audio output",check);
                if(page==8)p.CheckOutputIcons(check);
                if(page==7){
                    p.Click("Cancel");
                    check(p.Find<Button>("Preferences").IsEnabled,"prompt cancellation");
                    check(AutomationProperties.GetName(p.Find<Button>("Shortcuts tab"))=="Shortcuts tab, selected","prompt returns to Shortcuts");
                    check(p.Click("System tab")==int.MinValue && p.HasButton("Sound settings") && p.HasButton("Manage apps"),
                        "append System after prompt cancellation");
                }
            }
            Console.WriteLine("Passed "+count+" offscreen QuickMenu preview checks.");
        } finally {if(own!=null)own.Shutdown();}
    }
}
