using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public static class VisualChecks {
    static readonly string[] titles = {"Quick Menu","Volume mixer","Preferences","Quick Menu","My apps","Metrics","Apps","Quit Discord?","Audio output","Quick Menu","Quick Menu","Quick Menu"};
    static readonly string[] names = {"System","Mixer","Preferences","Performance","My-apps","Pinned-metrics","Pinned-apps","Quit-prompt","Audio-output","Shortcuts","Quick-actions","System-only"};

    static IEnumerable<FrameworkElement> Elements(DependencyObject parent) {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var next=VisualTreeHelper.GetChild(parent,i);
            var el=next as FrameworkElement;
            if(el!=null && el.Visibility!=Visibility.Visible)continue;
            if(el!=null)yield return el;
            foreach(var child in Elements(next))yield return child;
        }
    }
    static void Layout(FrameworkElement view){
        view.Measure(new Size(view.Width,double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();
    }
    static void Activate(FrameworkElement view,string name){
        var button=Elements(view).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==name);
        if(!button.IsEnabled)throw new InvalidOperationException("Disabled "+name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout(view);
    }
    static Rect Bounds(FrameworkElement view,FrameworkElement element){
        return element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
    }
    static void CheckSeparated(FrameworkElement view,IEnumerable<FrameworkElement> controls,Action<bool,string> check){
        var seen=new List<FrameworkElement>();
        foreach(var control in controls){
            var box=Bounds(view,control);
            foreach(var other in seen){
                var overlap=Rect.Intersect(box,Bounds(view,other));
                check(overlap.Width<=1 || overlap.Height<=1,
                    "overlap between "+AutomationProperties.GetName(other)+" and "+AutomationProperties.GetName(control));
            }
            seen.Add(control);
        }
    }
    static void CheckActionRows(FrameworkElement view,Button[] actions,Action<bool,string> check){
        var boxes=actions.Select(b=>Bounds(view,b)).ToArray();
        for(int i=0;i<boxes.Length;i++){
            var box=boxes[i];
            check(Math.Abs(box.Width-boxes[0].Width)<=1 && Math.Abs(box.Height-boxes[0].Height)<=1 &&
                (i%4==0 || (box.Left>boxes[i-1].Right && Math.Abs(box.Top-boxes[i-1].Top)<1)) &&
                (i<4 || (box.Top>boxes[i-4].Bottom && Math.Abs(box.Left-boxes[i-4].Left)<=1)),
                "four-column order and alignment for "+AutomationProperties.GetName(actions[i]));
        }
    }
    static void CheckAppSlots(FrameworkElement view,Button[] running,IEnumerable<FrameworkElement> vacant,Action<bool,string> check){
        string[] names={"Ubisoft Connect","ChatGPT","Discord","Steam","Brave"};
        var apps=running.OrderBy(b=>Bounds(view,b).Left).ToArray();
        var slots=apps.Cast<FrameworkElement>().Concat(vacant.OrderBy(e=>Bounds(view,e).Left)).ToArray();
        check(slots.Length==names.Length,"five app slots");
        var first=Bounds(view,slots[0]);
        for(int i=0;i<slots.Length;i++){
            var box=Bounds(view,slots[i]);
            check(Math.Abs(box.Width-first.Width)<=1 && Math.Abs(box.Height-first.Height)<=1 &&
                Math.Abs(box.Top-first.Top)<=1 && (i==0 || box.Left>Bounds(view,slots[i-1]).Right),
                "app slot "+(i+1)+" aligns in the same row");
            if(i>=apps.Length)continue;
            var app=apps[i];
            var parts=Elements(app).OfType<TextBlock>().ToArray();
            var value=parts.Single(t=>t.Text.EndsWith("%"));
            var face=app.Content as StackPanel;
            var icon=face==null || face.Children.Count==0?null:face.Children[0] as FrameworkElement;
            check(AutomationProperties.GetName(app).StartsWith("Quit "+names[i]) &&
                ToolTipService.GetIsEnabled(app) && (app.ToolTip as string ?? "").Contains(names[i]) &&
                !parts.Any(t=>t.Text==names[i]) && icon!=null && icon.ActualHeight>0 &&
                box.Contains(Bounds(view,icon)) && box.Contains(Bounds(view,value)) &&
                Bounds(view,icon).Bottom<=Bounds(view,value).Top,
                names[i]+" shows its icon above the percentage and its name on hover");
        }
    }
    static MenuItem LauncherCommand(FrameworkElement view,string name,bool hide,Action<bool,string> check){
        var tile=Elements(view).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==name);
        var menu=tile.ContextMenu;
        check(menu!=null && menu.Items.Count==2,name+" has separate pin and hide commands");
        menu.ApplyTemplate();
        for(int i=0;i<2;i++){
            var entry=(MenuItem)menu.Items[i];
            string label=i==0?"Pin to Quick actions":"Hide action";
            entry.ApplyTemplate();entry.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            check((string)entry.Header==label && entry.Command!=null && entry.Command.CanExecute(entry.CommandParameter) &&
                entry.DesiredSize.Width>70 && entry.DesiredSize.Height>=24,name+" offers "+label+" with a visible label");
        }
        return (MenuItem)menu.Items[hide?1:0];
    }
    static void PinLaunchers(FrameworkElement view,Action<bool,string> check,params string[] namesToPin){
        foreach(string name in namesToPin){
            var item=LauncherCommand(view,name,false,check);
            item.Command.Execute(item.CommandParameter);Layout(view);
        }
        Activate(view,"More actions, expanded");
    }
    static void CheckPicker(FrameworkElement view,FrameworkElement[] parts,string picker,Action<bool,string> check){
        var buttons=parts.OfType<Button>().ToArray();
        var tile=buttons.Single(b=>AutomationProperties.GetName(b)==picker+" options, expanded");
        var contour=parts.Single(t=>t.GetType().Name=="PickerContour");
        var face=(Border)tile.Template.FindName("Base",tile);
        var tileBox=Bounds(view,tile);
        var box=Bounds(view,contour);
        var close=buttons.Single(b=>AutomationProperties.GetName(b)=="Close quick picker");
        check(!contour.IsHitTestVisible && face.BorderThickness.Bottom==0 &&
            Math.Abs(box.Top-tileBox.Bottom)<1 && box.Contains(Bounds(view,close)),
            "picker joins the expanded action without a seam or input overlay");

        // Check the path actually drawn, including its width and position after reordering.
        var drawing=VisualTreeHelper.GetDrawing(contour);
        var shape=drawing.Children.OfType<GeometryDrawing>().Single();
        var path=shape.Geometry;
        double left=tileBox.Left-box.Left,right=tileBox.Right-box.Left;
        check(shape.Brush!=null && shape.Pen!=null &&
            path.FillContains(new Point(left+2,1)) && path.FillContains(new Point(right-2,1)) &&
            !path.FillContains(new Point(left-2,1)) && !path.FillContains(new Point(right+2,1)) &&
            path.FillContains(new Point(3,box.Height/2)) && path.FillContains(new Point(box.Width-3,box.Height/2)),
            "picker contour follows both trigger edges and opens to the full card width");
        if(SystemParameters.HighContrast || picker=="Mic settings")return;
        var primary=buttons.Single(b=>AutomationProperties.GetName(b).StartsWith(picker=="Sound"?"Main display,":"Headphones,"));
        var choice=buttons.Single(b=>AutomationProperties.GetName(b).StartsWith(
            picker=="Sound"?"Headphones,":picker=="Display"?"Main display,":"Save PNG, on"));
        var tint=((SolidColorBrush)tile.Background).Color;
        check(((SolidColorBrush)choice.Background).Color==tint && ((SolidColorBrush)primary.Background).Color!=tint,
            "temporary selection shares the trigger tint and differs from the solid primary selection");
    }
    public static void Run(string root) {
        var surfaceType=LiveCompiler.Compile(root).GetType("QuickMenu.Surface",true);
        var make=surfaceType.GetMethod("Make");
        string output=Path.Combine(root,"PreviewChecks");
        Directory.CreateDirectory(output);
        int count=0;
        var variants=new[]{
            new{Name="Shortcuts-Pin",Promote="",Clicks=new string[0]},
            new{Name="Shortcuts-Pin-Picker",Promote="",Clicks=new[]{"Pin app in slot 3"}},
            new{Name="Pinned-metrics-Partial",Promote="",Clicks=new string[0]},
            new{Name="Pinned-metrics-Total",Promote="",Clicks=new[]{"Toggle usage view"}},
            new{Name="Pinned-metrics-Only",Promote="",Clicks=new[]{"Toggle pinned shortcuts"}},
            new{Name="System-Speakers",Promote="",Clicks=new string[0]},
            new{Name="System-Add-section",Promote="",Clicks=new[]{"Add section"}},
            new{Name="System-More",Promote="",Clicks=new[]{"More actions, collapsed"}},
            new{Name="System-Manage",Promote="",Clicks=new[]{"More actions, collapsed","Manage actions"}},
            new{Name="System-Mic",Promote="",Clicks=new[]{"Mic settings options, collapsed"}},
            new{Name="Mic-Large",Promote="Mic settings",Clicks=new string[0]},
            new{Name="System-Pair-More",Promote="",Clicks=new[]{"More actions, collapsed"}},
            new{Name="System-Shortcuts",Promote="",Clicks=new[]{"Add section","Add Shortcuts"}},
            new{Name="System-All",Promote="",Clicks=new[]{"Add section","Add Shortcuts","Add section","Add Performance"}},
            new{Name="System-Shortcuts-Pins",Promote="",Clicks=new[]{"Add section","Add Shortcuts","More actions, collapsed"}},
            new{Name="System-Performance",Promote="",Clicks=new[]{"Add section","Add Performance"}},
            new{Name="System-Debug",Promote="",Clicks=new[]{"Debug"}},
            new{Name="System-Countdown",Promote="",Clicks=new[]{"Debug","Timer normal","Debug"}},
            new{Name="System-Pair-Display",Promote="",Clicks=new string[0]},
            new{Name="System-Pair-Mixer",Promote="",Clicks=new[]{"Open volume mixer, collapsed"}},
            new{Name="System-Pair-Screenshot",Promote="",Clicks=new string[0]},
            new{Name="System-Pair-Master",Promote="",Clicks=new string[0]},
            new{Name="System-Pair-Taskbar",Promote="",Clicks=new string[0]},
            new{Name="System-Dragging",Promote="",Clicks=new string[0]},
            new{Name="System-Dragging-Center",Promote="",Clicks=new string[0]},
            new{Name="System-Dragging-Bottom",Promote="",Clicks=new string[0]},
            new{Name="System-Dragging-Lift",Promote="",Clicks=new string[0]},
            new{Name="System-Stack",Promote="",Clicks=new string[0]},
            new{Name="System-Shortcut-Pins",Promote="",Clicks=new[]{"More actions, collapsed"}},
            new{Name="System-Selection-Tinted",Promote="",Clicks=new[]{"Debug","Tinted selection","Pin menu (P)"}},
            new{Name="System-Selection-Solid",Promote="",Clicks=new[]{"Debug","Solid selection","Pin menu (P)"}},
            new{Name="System-Pinned",Promote="",Clicks=new[]{"Pin menu (P)"}},
            new{Name="System-Critical",Promote="",Clicks=new[]{"Debug","Timer critical","Debug"}},
            new{Name="System-Timer-warning",Promote="",Clicks=new[]{"Debug","Timer warning"}},
            new{Name="System-Display",Promote="",Clicks=new[]{"Display options, collapsed"}},
            new{Name="System-Display-Row1",Promote="",Clicks=new[]{"Display options, collapsed"}},
            new{Name="System-Display-Row2",Promote="",Clicks=new[]{"Display options, collapsed"}},
            new{Name="System-Screenshot",Promote="",Clicks=new[]{"Screenshot options, collapsed"}},
            new{Name="System-Inline-Mixer",Promote="",Clicks=new[]{"Open volume mixer, collapsed"}},
            new{Name="System-Inline-Muted",Promote="",Clicks=new[]{"Open volume mixer, collapsed","Mute Discord"}},
            new{Name="Display-Sound",Promote="Display",Clicks=new[]{"Sound options, collapsed"}}
        };
        for(int i=0;i<names.Length+variants.Length;i++)foreach(bool light in new[]{false,true}){
            int variant=i-names.Length;
            bool speakers=variant>=0 && variants[variant].Name=="System-Speakers";
            bool pinSlots=variant>=0 && variants[variant].Name.StartsWith("Shortcuts-Pin");
            bool choosingApp=pinSlots && variants[variant].Name=="Shortcuts-Pin-Picker";
            bool pinnedMetrics=variant>=0 && variants[variant].Name.StartsWith("Pinned-metrics-");
            bool partialMetrics=pinnedMetrics && variants[variant].Name=="Pinned-metrics-Partial";
            bool totalMetrics=pinnedMetrics && variants[variant].Name=="Pinned-metrics-Total";
            bool metricsOnly=pinnedMetrics && variants[variant].Name=="Pinned-metrics-Only";
            string picker=variant<0?"":variants[variant].Name.StartsWith("System-Display")?"Display":
                variants[variant].Name=="System-Mic"?"Mic settings":
                variants[variant].Name=="System-Screenshot"?"Screenshot":variants[variant].Name=="Display-Sound"?"Sound":"";
            if(variant>=0 && light && !speakers && !pinSlots && !pinnedMetrics && variants[variant].Name!="System-Pinned" && variants[variant].Name!="System-Countdown" &&
                picker=="" && variants[variant].Name!="System-Performance" &&
                variants[variant].Name!="System-Manage" && variants[variant].Name!="Mic-Large" && variants[variant].Name!="System-All" &&
                !variants[variant].Name.StartsWith("System-Pair-") && !variants[variant].Name.StartsWith("System-Dragging") &&
                !variants[variant].Name.StartsWith("System-Selection-") &&
                !variants[variant].Name.StartsWith("System-Shortcuts") && variants[variant].Name!="System-Shortcut-Pins" &&
                variants[variant].Name!="System-Inline-Mixer" && variants[variant].Name!="System-More")continue;
            int page=pinSlots?9:pinnedMetrics?5:variant>=0?0:i;
            string tag=(variant>=0?variants[variant].Name:names[page])+(light?"-Light":"-Dark");
            Action<bool,string> check=(ok,note)=>{if(!ok)throw new InvalidOperationException(tag+" "+note);};
            using(var surface=(IDisposable)Activator.CreateInstance(surfaceType)){
                var state=new[]{-1,100,100,1,1,1,0,0,0,0,0,72,0,0,0,38,0,86,0,64,0,22,0,30,1};
                Array.Resize(ref state,40);
                if(speakers)state[7]=1;
                if(pinSlots || partialMetrics){state[35]=654321;state[37]=120;}
                var view=(FrameworkElement)make.Invoke(surface,new object[]{page,light,state,
                    new Action<int>(p=>{throw new Exception("Unexpected navigation");}),new Action<string>(s=>{})});
                Layout(view);
                if(variant>=0){
                    var sample=variants[variant];
                    if(sample.Name.StartsWith("System-Selection-")){
                        check((bool)surfaceType.GetMethod("Drop").Invoke(surface,new object[]{"Display",true}),"stack display below Sound");
                        Layout(view);
                    }
                    if(sample.Name.StartsWith("System-Pair-")){
                        string action=sample.Name.Substring("System-Pair-".Length);
                        if(action=="Mixer" || action=="More")action="Screenshot";
                        if(action=="Master")action="Master Alt+F4";
                        if(sample.Name=="System-Pair-Mixer"){
                            check((bool)surfaceType.GetMethod("Drop").Invoke(surface,new object[]{"Display",true}),"stack display under sound");
                        }else{
                            string first=action=="Display"?"Screenshot":"Display";
                            check((bool)surfaceType.GetMethod("Promote").Invoke(surface,new object[]{first}),"first panel "+first);
                        }
                        Layout(view);
                        check((bool)surfaceType.GetMethod("PairRight").Invoke(surface,new object[]{action}),"paired "+action);
                        Layout(view);
                    }
                    if(sample.Name=="System-Stack"){
                        check((bool)surfaceType.GetMethod("Drop").Invoke(surface,new object[]{"Display",true}),"explicit add below");
                        Layout(view);
                    }
                    if(sample.Name.StartsWith("System-Dragging")){
                        double x=sample.Name=="System-Dragging"?457:sample.Name.EndsWith("Lift")?82:240;
                        double y=sample.Name.EndsWith("Lift")?271:sample.Name.EndsWith("Bottom")?237:170;
                        bool edge=sample.Name=="System-Dragging";
                        if(edge){
                            check((bool)surfaceType.GetMethod("Promote").Invoke(surface,new object[]{"Display"}),"show Display for edge cue");
                            Layout(view);
                        }
                        check((bool)surfaceType.GetMethod("PreviewDrag").Invoke(surface,new object[]{edge?"Screenshot":"Display",x,y}),"drag started");
                        Layout(view);
                    }
                    if(sample.Promote!=""){
                        check((bool)surfaceType.GetMethod("Promote").Invoke(surface,new object[]{sample.Promote}),"promoted "+sample.Promote);
                        Layout(view);
                    }
                    if(sample.Name.StartsWith("System-Display-Row")){
                        Activate(view,"More actions, collapsed");
                        PinLaunchers(view,check,"Task Manager","Downloads");
                        if(sample.Name.EndsWith("Row2")){
                            var target=Elements(view).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="Downloads");
                            var center=target.TranslatePoint(new Point(target.ActualWidth/2,target.ActualHeight/2),view);
                            check((bool)surfaceType.GetMethod("PreviewDrag").Invoke(surface,new object[]{"Display",center.X,center.Y}),
                                "move Display over the second pinned launcher");
                            check((bool)surfaceType.GetMethod("PreviewRelease").Invoke(surface,new object[]{false}),"move Display to row two");
                            Layout(view);
                        }
                    }
                    foreach(string name in sample.Clicks){
                        if(name=="Manage actions"){
                            var hide=LauncherCommand(view,"Game Mode",true,check);
                            hide.Command.Execute(hide.CommandParameter);Layout(view);
                            check(!Elements(view).OfType<Button>().Any(b=>AutomationProperties.GetName(b)=="Game Mode"),
                                "hiding Game Mode removes it from More actions");
                        }
                        Activate(view,name);
                    }
                    if(sample.Name=="System-Shortcut-Pins" || sample.Name=="System-Shortcuts-Pins"){
                        PinLaunchers(view,check,"Task Manager","Downloads","Notepad","Settings");
                        Activate(view,"Pin menu (P)");
                    }
                }
                int width=(int)Math.Ceiling(view.ActualWidth),height=(int)Math.Ceiling(view.ActualHeight);
                check(width>=200 && width<=2000 && height>=60 && height<=2400,"unexpected canvas dimensions");
                var parts=Elements(view).ToArray();
                var allButtons=parts.OfType<Button>().ToArray();
                bool allSections=tag.StartsWith("System-All-");
                bool managing=tag.StartsWith("System-Manage-");
                bool launchersPinned=tag.StartsWith("System-Shortcut-Pins-") || tag.StartsWith("System-Shortcuts-Pins-");
                if((page==0 && variant<0) || page==10 || tag.StartsWith("System-More-") || launchersPinned){
                    var labels=new List<string>{"Display options,","Master Alt-F4,","Screenshot options,","Hide taskbar,","Mic settings options,"};
                    if(page==10)labels.Insert(0,"Sound options,");
                    if(launchersPinned)labels.AddRange(new[]{"Task Manager","Downloads","Notepad","Settings"});
                    var row=labels.Select(prefix=>allButtons.Single(b=>AutomationProperties.GetName(b).StartsWith(prefix))).ToArray();
                    CheckActionRows(view,row,check);
                    var handle=allButtons.Single(b=>AutomationProperties.GetName(b)=="Reorder Quick actions");
                    var toggle=allButtons.Single(b=>AutomationProperties.GetName(b).StartsWith("More actions,"));
                    check(Elements(handle).OfType<TextBlock>().Any(t=>t.Text=="Quick actions") &&
                        Bounds(view,handle).Right<=Bounds(view,toggle).Left && Bounds(view,toggle).Bottom<=Bounds(view,row[0]).Top,
                        "Quick actions title and drawer toggle sit above the first row");
                    var grips=parts.OfType<Grid>().Where(g=>g.Name=="ActionGrip").ToArray();
                    check(grips.Length==(page==10?4:3) && grips.All(g=>!g.IsHitTestVisible && g.Children.Count==6),"six-dot panel grips");
                    for(int j=0;j<row.Length;j++){
                        check(grips.Any(g=>row[j].IsAncestorOf(g))==labels[j].Contains(" options,"),"only picker actions show grips");
                    }
                }
                if(tag.StartsWith("System-Mic-") || tag.StartsWith("Mic-Large-")){
                    var input=parts.OfType<Slider>().Single(s=>AutomationProperties.GetName(s)=="Input volume");
                    var mute=allButtons.Single(b=>AutomationProperties.GetName(b)=="Mute microphone");
                    var headingText=parts.OfType<TextBlock>().Single(t=>t.Text=="Microphone");
                    var track=Bounds(view,input);var icon=Bounds(view,mute);
                    check(input.IsEnabled && mute.IsEnabled && track.Width>view.ActualWidth/2 &&
                        icon.Right<=track.Left+1 && Math.Abs(icon.Top+icon.Height/2-track.Top-track.Height/2)<1 &&
                        Bounds(view,headingText).Bottom<=track.Top,"microphone controls align below their heading");
                    var actionHeading=Bounds(view,allButtons.Single(b=>AutomationProperties.GetName(b)=="More actions, collapsed"));
                    check(picker==""?track.Bottom<=actionHeading.Top:track.Top>=actionHeading.Bottom,
                        "microphone controls appear on the correct side of Quick actions");
                }
                if(managing){
                    check(parts.OfType<TextBlock>().Any(t=>t.Text=="Manage actions"),"management heading");
                    var controls=new[]{"Add an app","Add a folder","Add a website","Done managing actions"}
                        .Select(name=>allButtons.Single(b=>AutomationProperties.GetName(b)==name)).ToArray();
                    check(controls.All(b=>b.IsEnabled),"all action-management controls are available");
                    CheckSeparated(view,controls,check);
                }
                if(tag.StartsWith("System-Display-Row")){
                    var contour=Bounds(view,parts.Single(t=>t.GetType().Name=="PickerContour"));
                    var display=Bounds(view,parts.OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="Display options, expanded"));
                    var last=Bounds(view,parts.OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="Downloads"));
                    var first=Bounds(view,parts.OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="Screenshot options, collapsed"));
                    if(tag.StartsWith("System-Display-Row2"))
                        check(display.Top>first.Bottom && Math.Abs(display.Top-last.Top)<1 && display.Left>last.Right,
                            "Display moved after the pinned launcher in row two");
                    else check(Math.Abs(display.Top-first.Top)<1 && last.Top>contour.Bottom,
                        "row one opens its picker before the pinned launchers");
                }
                if(tag.StartsWith("System-More-")){
                    var drawer=parts.OfType<Grid>().Single(g=>AutomationProperties.GetName(g)=="Additional quick actions");
                    var shortcuts=Elements(drawer).OfType<Button>().OrderBy(b=>Bounds(view,b).Top).ThenBy(b=>Bounds(view,b).Left).ToArray();
                    var labels=new[]{"Task Manager","Downloads","Screenshots","Notepad","G HUB","Game Mode","Power mode",
                        "Settings","PushFPS","Keyboard","Manage actions"};
                    check(shortcuts.Select(b=>AutomationProperties.GetName(b)).SequenceEqual(labels),
                        "ten launchers followed by Manage actions");
                    CheckActionRows(view,shortcuts,check);
                    var launchers=shortcuts.Take(labels.Length-1).ToArray();
                    check(!Elements(drawer).Any(e=>e.Name=="ActionGrip") && shortcuts.Last().ContextMenu==null &&
                        launchers.All(b=>b.ContextMenu!=null && b.ContextMenu.Items.Count==2),"launcher menus and fixed management tile");
                    CheckSeparated(view,shortcuts,check);
                    if(!SystemParameters.HighContrast){
                        var neutral=((SolidColorBrush)allButtons.Single(b=>AutomationProperties.GetName(b).StartsWith("Master Alt-F4,")).Background).Color;
                        foreach(var tile in launchers){
                            var color=((SolidColorBrush)tile.Background).Color;
                            check(color.R+color.G+color.B<neutral.R+neutral.G+neutral.B &&
                                Math.Max(color.R,Math.Max(color.G,color.B))-Math.Min(color.R,Math.Min(color.G,color.B))<20,
                                "More actions uses a darker neutral fill");
                        }
                    }
                }
                if(launchersPinned){
                    var pinned=new[]{"Task Manager","Downloads","Notepad","Settings"}
                        .Select(name=>allButtons.Single(b=>AutomationProperties.GetName(b)==name)).ToArray();
                    var master=allButtons.Single(b=>AutomationProperties.GetName(b).StartsWith("Master Alt-F4,"));
                    check(pinned.All(b=>Bounds(view,b).Top>Bounds(view,master).Bottom &&
                        b.Background.ToString()==master.Background.ToString() && !Elements(b).Any(e=>e.Name=="ActionGrip")),
                        "pinned launcher row has a neutral fill and no grips");
                    CheckSeparated(view,pinned,check);
                }
                if(tag.StartsWith("System-Selection-")){
                    bool solid=tag.Contains("-Solid-");
                    var buttonsHere=parts.OfType<Button>().ToArray();
                    var endpoint=buttonsHere.Single(b=>AutomationProperties.GetName(b).StartsWith("Headphones,"));
                    var monitor=buttonsHere.Single(b=>AutomationProperties.GetName(b).StartsWith("Main display,"));
                    check(((SolidColorBrush)endpoint.Background).Color==((SolidColorBrush)monitor.Background).Color,
                        "display and Sound use the same selected style");
                    var choice=buttonsHere.Single(b=>AutomationProperties.GetName(b)==(solid?"Solid":"Tinted")+" selection");
                    check(AutomationProperties.GetItemStatus(choice)=="Selected","selection style announced");
                    check(parts.OfType<Grid>().Count(b=>b.Name=="ActionGrip")==2,"two panel grips remain after Display is stacked");
                }
                var heading=parts.OfType<TextBlock>().FirstOrDefault(t=>t.Text==titles[page]);
                check(heading!=null,"missing "+titles[page]);
                var tabs=new List<Rect>();
                foreach(var item in parts.Where(t=>t==heading || t is Button || t is Slider)){
                    var rect=item.TransformToAncestor(view).TransformBounds(new Rect(item.RenderSize));
                    check(rect.Width>0 && rect.Height>0 && rect.Left>=-1 && rect.Top>=-1 &&
                        rect.Right<=width+1 && rect.Bottom<=height+1,"control exceeds canvas "+item.GetType().Name+" "+rect);
                    if(item is Button && AutomationProperties.GetName(item).Contains(" tab")){
                        foreach(var tab in tabs){
                            var overlap=Rect.Intersect(tab,rect);
                            check(overlap.Width<=1 || overlap.Height<=1,"overlapping navigation tabs");
                        }
                        tabs.Add(rect);
                    }
                }
                bool primary=page==0 || page==3 || page==9 || page==10 || page==11;
                var buttons=allButtons.Select(b=>AutomationProperties.GetName(b)).ToArray();
                if(!primary && page!=7){
                    var back=allButtons.Single(b=>AutomationProperties.GetName(b)=="Back");
                    var bounds=Bounds(view,back);
                    var titleBox=Bounds(view,heading);
                    check(back.IsEnabled && bounds.Left>=width*.8 && bounds.Left>=titleBox.Right &&
                        bounds.Top<=titleBox.Top+titleBox.Height/2 && bounds.Bottom>=titleBox.Top+titleBox.Height/2 &&
                        !buttons.Contains("Dismiss (Esc)") && !buttons.Contains("Close pinned panel"),
                        "the right side of the header contains only Back for navigation");
                }
                if(page==2){
                    var labels=parts.OfType<TextBlock>().Select(t=>t.Text).ToArray();
                    check(new[]{"Appearance","Accent color","Opacity","Quick Menu","Voice chat"}.All(labels.Contains),
                        "Preferences includes appearance, menu and communications sections");
                    check(buttons.Count(n=>n.Contains(" style"))==6 && buttons.Contains("System style, selected") &&
                        new[]{"Panel opacity","Buttons opacity"}.All(name=>parts.OfType<Slider>().Any(s=>AutomationProperties.GetName(s)==name)),
                        "six accent choices and two functional opacity sliders");
                    check(new[]{"Reset panel opacity","Reset buttons opacity","My apps","Check controls","Exit Quick Menu"}.All(buttons.Contains) &&
                        buttons.Any(n=>n.StartsWith("Start with Windows,")) && buttons.Any(n=>n.StartsWith("Menu key,")),
                        "Preferences includes reset, startup, key, apps, diagnostics and exit controls");
                    CheckSeparated(view,parts.Where(e=>e is Button || e is Slider),check);
                }
                if(primary){
                    var categories=new[]{"System","Quick actions","Performance","Shortcuts"};
                    check(tabs.Count==categories.Length,"expected four navigation tabs");
                    int selected=page==10?1:page==3?2:page==9?3:0;
                    var open=new[]{page==0 || page==11,page==0 || page==10,
                        page==3 || allSections || tag.StartsWith("System-Performance-"),
                        page==9 || allSections || tag.StartsWith("System-Shortcuts-")};
                    var ordered=allButtons.Where(b=>AutomationProperties.GetName(b).Contains(" tab"))
                        .OrderBy(b=>Bounds(view,b).Left).ToArray();
                    for(int j=0;j<ordered.Length;j++){
                        var tab=ordered[j];
                        check(AutomationProperties.GetName(tab)==categories[j]+" tab"+(j==selected?", selected":"") &&
                            Elements(tab).OfType<TextBlock>().Any(t=>t.Text==categories[j] && Bounds(view,tab).Contains(Bounds(view,t))),
                            "visible tab label in slot "+(j+1));
                        check((AutomationProperties.GetItemStatus(tab)=="Open")==open[j],categories[j]+" open state");
                        if(open[j])check(tab.Background.ToString()==ordered[selected].Background.ToString(),
                            categories[j]+" shares the open tab highlight");
                        if(tag.StartsWith("System-Add-section-"))check(buttons.Contains("Add "+categories[j])==!open[j],
                            "section picker offers only missing categories");
                    }
                }
                if(page==10){
                    var actions=new[]{"Display options,","Master Alt-F4,","Screenshot options,","Hide taskbar,",
                        "Mic settings options,","Sound options,"}.Select(prefix=>
                        allButtons.Single(b=>AutomationProperties.GetName(b).StartsWith(prefix))).ToArray();
                    var top=Bounds(view,allButtons.Single(b=>AutomationProperties.GetName(b)=="More actions, collapsed"));
                    var footer=Bounds(view,allButtons.Single(b=>AutomationProperties.GetName(b)=="Add section"));
                    check(actions.All(b=>Bounds(view,b).Top>=top.Bottom && Bounds(view,b).Bottom<=footer.Top) &&
                        !parts.OfType<Grid>().Any(g=>AutomationProperties.GetName(g).StartsWith("Large view, ") ||
                            AutomationProperties.GetName(g).StartsWith("Medium view, ")) && !buttons.Contains("Sound settings"),
                        "standalone Quick actions has six controls and no expanded card");
                    CheckSeparated(view,parts.Where(e=>e is Button || e is Slider),check);
                }
                if(page==11){
                    check(buttons.Contains("Sound settings") && parts.OfType<Slider>().Any(s=>AutomationProperties.GetName(s)=="Output volume") &&
                        !buttons.Any(n=>n.StartsWith("More actions,") || n.Contains(" options,")) &&
                        !buttons.Contains("Pin metrics") && !buttons.Contains("Manage apps"),"standalone System shows only the Sound card");
                    CheckSeparated(view,parts.Where(e=>e is Button || e is Slider),check);
                }
                if(page==9 || tag.StartsWith("System-Shortcuts-") || allSections){
                    var manage=allButtons.Single(b=>AutomationProperties.GetName(b)=="Manage apps");
                    var handle=allButtons.Single(b=>AutomationProperties.GetName(b)=="Reorder Shortcuts");
                    check(manage.IsEnabled && Elements(manage).OfType<TextBlock>().Any(t=>t.Text=="Manage") &&
                        Elements(handle).OfType<TextBlock>().Any(t=>t.Text=="Shortcuts") &&
                        Bounds(view,handle).Right<=Bounds(view,manage).Left+1,"Shortcuts and Manage share one heading");
                    check(!buttons.Contains("Pin apps") && !buttons.Contains("Manage usage apps") &&
                        !new[]{"Select CPU","Select RAM","Select GPU"}.Any(label=>buttons.Contains(label)),
                        "Shortcuts leaves metric selection to Performance");
                    var running=allButtons.Where(b=>AutomationProperties.GetName(b).StartsWith("Quit ")).ToArray();
                    check(running.Length==(choosingApp?0:pinSlots?2:5),"correct running app count in Shortcuts");
                    var vacant=allButtons.Where(b=>AutomationProperties.GetName(b).StartsWith("Pin app in slot "))
                        .OrderBy(b=>Bounds(view,b).Left).ToArray();
                    check(vacant.Length==(pinSlots && !choosingApp?3:0),"a Pin app button fills each empty slot");
                    if(choosingApp){
                        var card=parts.OfType<Border>().Single(b=>AutomationProperties.GetName(b)=="Pin app picker");
                        var choices=Elements(card).OfType<Button>().Where(b=>AutomationProperties.GetName(b).StartsWith("Pin ")).ToArray();
                        check(choices.Length==3 && choices.All(b=>b.IsEnabled && Bounds(view,card).Contains(Bounds(view,b))) &&
                            buttons.Contains("Cancel pin app") && Bounds(view,card).Top>=Bounds(view,manage).Bottom,
                            "the inline picker offers the three other apps beneath Shortcuts");
                    }else{
                        for(int j=0;j<vacant.Length;j++)
                            check(vacant[j].IsEnabled && AutomationProperties.GetName(vacant[j])=="Pin app in slot "+(j+3) &&
                                Elements(vacant[j]).OfType<TextBlock>().Any(t=>t.Text=="Pin app" && Bounds(view,vacant[j]).Contains(Bounds(view,t))),
                                "empty slot "+(j+3)+" offers a visible Pin app label");
                        CheckAppSlots(view,running,vacant,check);
                    }
                    check(buttons.Contains("Pin metrics")==allSections,"Performance is independent of Shortcuts");
                    CheckSeparated(view,parts.Where(e=>e is Button || e is Slider),check);
                }
                if(allSections)check(buttons.Contains("Manage apps") && buttons.Contains("Pin metrics") &&
                    buttons.Contains("Sound settings") && buttons.Contains("More actions, collapsed"),
                    "all four categories have visible content");
                if(page==3 || tag.StartsWith("System-Performance"))
                    check(buttons.Contains("Pin metrics") && !buttons.Contains("Manage apps") && !buttons.Contains("Manage usage apps"),
                        "Performance contains metrics without app shortcuts");
                check(buttons.Count(n=>n=="Toggle pinned shortcuts")== (page==5?1:0),
                    "the shortcut switch belongs to the detached metrics panel");
                if((page==5 && !metricsOnly) || (page==9 && !choosingApp) || tag.StartsWith("System-Shortcuts-") || allSections){
                    var usage=allButtons.Single(b=>AutomationProperties.GetName(b)=="Toggle usage view");
                    var caption=parts.OfType<TextBlock>().Single(t=>t.Text==(totalMetrics?"RAM total":"Share of RAM in use"));
                    check(usage.IsEnabled && Bounds(view,usage).Height>0 && Bounds(view,caption).Width>0,
                        "a single usage toggle accompanies the RAM caption");
                    if(totalMetrics){
                        var status=parts.OfType<TextBlock>().Single(t=>t.Text.Contains("46% used"));
                        check(Bounds(view,status).Left>=Bounds(view,caption).Right-1 &&
                            Bounds(view,status).Bottom>=Bounds(view,caption).Top && Bounds(view,status).Top<=Bounds(view,caption).Bottom,
                            "the RAM load is visible on the right of the total usage caption");
                        foreach(var app in new[]{new{Name="ChatGPT",Value="6.1%"},new{Name="Brave",Value="4.5%"}}){
                            var tile=allButtons.Single(b=>AutomationProperties.GetName(b).StartsWith("Quit "+app.Name));
                            check(Elements(tile).OfType<TextBlock>().Any(t=>t.Text==app.Value),
                                app.Name+" shows its fraction of total RAM");
                        }
                    }
                }
                if(metricsOnly){
                    check(!buttons.Any(n=>n.StartsWith("Quit ") || n.StartsWith("Open ") || n.StartsWith("Pin app in slot ")) &&
                        !buttons.Contains("Toggle usage view") && !parts.Any(e=>AutomationProperties.GetName(e)=="Usage bar") &&
                        !parts.OfType<TextBlock>().Any(t=>t.Text=="Share of RAM in use" || t.Text=="\u2014"),
                        "metrics-only mode removes app slots, the usage caption and the bar");
                    CheckSeparated(view,allButtons,check);
                }else if(page==5 || page==6){
                    var apps=allButtons.Where(b=>AutomationProperties.GetName(b).StartsWith("Quit ")).ToArray();
                    var vacant=parts.OfType<TextBlock>().Where(t=>t.Text=="\u2014").Select(t=>(FrameworkElement)t.Parent).ToArray();
                    check(apps.Length==(partialMetrics?2:5) && vacant.Length==(partialMetrics?3:0) &&
                        !buttons.Any(b=>b.StartsWith("Pin app in slot ")),"compact panels show five slots without pin controls");
                    CheckAppSlots(view,apps,vacant,check);
                    CheckSeparated(view,allButtons,check);
                }
                bool showsMetrics=page==3 || page==5 || allSections || tag.StartsWith("System-Performance");
                var fpsCards=parts.Where(e=>AutomationProperties.GetName(e)=="FPS 144").ToArray();
                check(fpsCards.Length==(page==5?1:0),"FPS appears only in pinned metrics");
                if(showsMetrics){
                    var metricTiles=parts.OfType<Button>().Where(b=>new[]{"CPU ","RAM ","GPU "}.Any(
                        prefix=>AutomationProperties.GetName(b).StartsWith(prefix))).ToArray();
                    check(metricTiles.Length==3,"three selectable performance gauges");
                    if(page==5){
                        var fps=fpsCards.Single();
                        var fpsBox=Bounds(view,fps);
                        check(!(fps is Button) && !Elements(fps).OfType<Button>().Any() && fpsBox.Right<=width+1 &&
                            metricTiles.All(b=>Bounds(view,b).Right<=fpsBox.Left && Math.Abs(Bounds(view,b).Top-fpsBox.Top)<=1) &&
                            new[]{"FPS","144"}.All(label=>Elements(fps).OfType<TextBlock>().Any(t=>t.Text==label && fpsBox.Contains(Bounds(view,t)))),
                            "the fourth card displays the frame rate beside the selectable gauges");
                    }
                    CheckSeparated(view,metricTiles.Cast<FrameworkElement>().Concat(fpsCards),check);
                    if(page==5 && !metricsOnly){
                        var apps=allButtons.Where(b=>AutomationProperties.GetName(b).StartsWith("Quit ")).ToArray();
                        var bar=parts.OfType<Grid>().Single(g=>AutomationProperties.GetName(g)=="Usage bar" && g.Height==5 && g.ColumnDefinitions.Count==apps.Length+2);
                        if(totalMetrics){
                            var unused=bar.Children.OfType<Border>().Single(b=>Grid.GetColumn(b)==bar.ColumnDefinitions.Count-1);
                            check(Math.Abs(Bounds(view,unused).Right-Bounds(view,bar).Right)<1 &&
                                Math.Abs(Bounds(view,unused).Width-.54*Bounds(view,bar).Width)<1,
                                "the stack grows from the left and leaves exactly 54% unused at the right");
                        }
                        check(metricTiles.All(b=>Bounds(view,b).Bottom<Bounds(view,bar).Top) &&
                            apps.All(b=>Bounds(view,b).Top>Bounds(view,bar).Bottom),
                            "the usage label and share bar separate the gauges from the app row");
                    }
                    var metricColors=new HashSet<Color>();
                    foreach(var tile in metricTiles){
                        var strokes=Elements(tile).OfType<System.Windows.Shapes.Path>().Select(p=>p.Stroke)
                            .OfType<SolidColorBrush>().Select(ink=>ink.Color).ToArray();
                        check(strokes.Length==2 && strokes.Distinct().Count()==1,"metric glyph matches its ring");
                        metricColors.Add(strokes.First());
                        foreach(var marker in Elements(tile).OfType<Border>().Where(b=>b.Height==3 && b.Width==24))
                            check(((SolidColorBrush)marker.Background).Color==strokes.First(),"active mark matches the gauge");
                    }
                    if(!SystemParameters.HighContrast)check(metricColors.Count==3,"distinct CPU, RAM and GPU colors");
                }
                check(buttons.Count(n=>n=="Debug")== (primary?1:0),"debug bar placement");
                bool expanded=variant>=0 && variants[variant].Clicks.Count(click=>click=="Debug")%2==1;
                check(buttons.Contains("Timer warning")==expanded,"debug panel visibility");
                var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                bmp.Render(view);
                if(picker!="")CheckPicker(view,parts,picker,check);
                byte[] pixels=new byte[4*width*height];
                bmp.CopyPixels(pixels,width*4,0);
                long lit=0,covered=0;
                for(int j=0;j<pixels.Length;j+=4){
                    if(pixels[j+3]<128)continue;
                    covered++;
                    if(pixels[j]+pixels[j+1]+pixels[j+2]>3*128)lit++;
                }
                check(covered>width*height*.94,"incomplete raster coverage");
                check(lit>0 && lit<covered,"empty raster");
                if(page!=7 && !SystemParameters.HighContrast)check((lit>covered*.5)==light,"unexpected surface theme");
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                using(var stream=File.Create(Path.Combine(output,tag+".png")))encoder.Save(stream);
                Console.WriteLine("PASS "+tag+" "+width+"x"+height);
                count++;
            }
        }
        Console.WriteLine("Passed "+count+" offscreen preview renders.");
    }
}
