using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

internal sealed class SavedChecks : IDisposable {
    readonly Type type;
    readonly IDisposable instance;
    readonly FrameworkElement view;
    int navigated=-1;
    static int[] Fresh(){
        var values=new int[40];values[0]=-1;values[1]=values[2]=100;values[11]=72;return values;
    }
    SavedChecks(Type t,int page,int[] state){
        type=t;instance=(IDisposable)Activator.CreateInstance(type);
        view=(FrameworkElement)Call("Make",page,false,state,new Action<int>(p=>navigated=p),new Action<string>(s=>{}));
        Layout();
    }
    object Call(string name,params object[] args){return type.GetMethod(name).Invoke(instance,args);}
    void Layout(){view.Measure(new Size(view.Width,double.PositiveInfinity));view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();}
    static IEnumerable<FrameworkElement> Tree(DependencyObject root){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var el=VisualTreeHelper.GetChild(root,i) as FrameworkElement;
            if(el==null || el.Visibility!=Visibility.Visible)continue;
            yield return el;
            foreach(var child in Tree(el))yield return child;
        }
    }
    FrameworkElement Get(string name){
        return Tree(view).Single(e=>AutomationProperties.GetName(e)==name);
    }
    bool Has(string name){return Tree(view).Any(e=>AutomationProperties.GetName(e)==name);}
    Color Fill(string prefix){
        var b=Tree(view).OfType<Button>().Single(x=>AutomationProperties.GetName(x).StartsWith(prefix));
        return ((SolidColorBrush)b.Background).Color;
    }
    void Click(string name){Get(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();}
    void ShortcutCommand(string name,string label){
        var tile=TileButton(name);
        Expect(tile.ContextMenu!=null,"shortcut menu on "+name);
        var entry=tile.ContextMenu.Items.OfType<MenuItem>().Single(item=>(string)item.Header==label);
        Expect(entry.Command!=null && entry.Command.CanExecute(entry.CommandParameter),label+" enabled for "+name);
        entry.Command.Execute(entry.CommandParameter);Layout();
    }
    void PinShortcut(string name,bool pin){
        ShortcutCommand(name,pin?"Pin to Quick actions":"Unpin from Quick actions");
    }
    Rect Bounds(string name){
        var el=Get(name);return el.TransformToAncestor(view).TransformBounds(new Rect(el.RenderSize));
    }
    Button TileButton(string name){
        return Tree(view).OfType<Button>().Single(b=>{
            string label=AutomationProperties.GetName(b);
            // Running apps append a live usage reading on the second line.
            return name.EndsWith(",")?label.StartsWith(name,StringComparison.Ordinal):
                label==name || (name.StartsWith("Quit ") && label.StartsWith(name+"\n",StringComparison.Ordinal));
        });
    }
    Rect Tile(string name){
        var tile=TileButton(name);
        return tile.TransformToAncestor(view).TransformBounds(new Rect(tile.RenderSize));
    }
    void DragTo(string source,Rect target){
        Act("PreviewDrag",source,target.Left+target.Width/2,target.Top+target.Height/2);
        Act("PreviewRelease",false);
    }
    void CheckTabs(string primary,params string[] others){
        foreach(var tab in new[]{"System","Quick actions","Performance","Shortcuts"}){
            bool open=tab==primary || others.Contains(tab);
            var button=Get(tab+" tab"+(tab==primary?", selected":""));
            Expect((AutomationProperties.GetItemStatus(button)=="Open")==open && !Has("Remove "+tab),tab+" open state");
            string group=tab=="System"?"Sound":tab;
            Expect(Has("Group, "+group)==open,tab+" group visibility");
        }
    }
    void CheckLastTab(string tab){
        CheckTabs(tab);
        Click(tab+" tab, selected");
        Expect(Has("Open Quick Menu") && !Has(tab+" tab, selected") && !Has("Add section"),"closing the last "+tab+" tab");
        Click("Open Quick Menu");CheckTabs(tab);
        Expect(!Has("Open Quick Menu") && navigated<0,"reopen the last "+tab+" tab in place");
    }
    void CheckCards(){
        Expect(Has("Medium view, Display") && Has("Medium view, Screenshot") && Has("Large view, Sound"),"paired and full cards");
    }
    void CheckGrid(params string[] names){
        var tiles=names.Select(Tile).ToArray();
        for(int i=0;i<tiles.Length;i++){
            var tile=tiles[i];
            Expect(tile.Width>0 && tile.Height>0,"visible tile "+names[i]);
            if(i%4!=0)
                Expect(tiles[i-1].Right<=tile.Left && Math.Abs(tiles[i-1].Top-tile.Top)<1,
                    names[i]+" follows "+names[i-1]+" on the same row");
            else if(i>0)
                Expect(tiles[i-1].Bottom<=tile.Top && Math.Abs(tile.Left-tiles[0].Left)<1,
                    names[i]+" wraps to the first column after four tiles");
        }
    }
    void CheckActions(bool expanded,bool gameHidden=false){
        CheckCards();
        Expect(Has("Pinned quick actions") && Has("More actions, "+(expanded?"expanded":"collapsed")),"pinned and extra rows");
        CheckGrid("Hide taskbar,","Notepad","Master Alt-F4,","Mic settings options,","Downloads");
        if(!expanded){
            Expect(!Has("Additional quick actions") && !Has("Task Manager"),"folded drawer hides unpinned shortcuts");
            return;
        }
        CheckMore(true,gameHidden);
    }
    void CheckMore(bool pinned,bool omitGame=false,bool gameMoved=false){
        var extra=Tree(Get("Additional quick actions")).OfType<Button>()
            .OrderBy(b=>b.TranslatePoint(new Point(),view).Y).ThenBy(b=>b.TranslatePoint(new Point(),view).X)
            .Select(b=>AutomationProperties.GetName(b)).ToArray();
        var expected=new List<string>{"PushFPS","Task Manager","Downloads","Screenshots","Notepad","G HUB","Game Mode",
            "Power mode","Settings","Keyboard","Manage actions"};
        if(pinned){expected.Remove("Downloads");expected.Remove("Notepad");}
        if(omitGame || gameMoved)expected.Remove("Game Mode");
        if(gameMoved)expected.Insert(expected.IndexOf("Task Manager"),"Game Mode");
        Expect(!Has("Quick access") && extra.SequenceEqual(expected),"independent More order without duplicate pins");
        CheckGrid(extra);
    }
    void CheckWithoutSystem(bool expanded){
        Expect(!Has("Medium view, Display") && !Has("Medium view, Screenshot") && !Has("Large view, Sound") &&
            Has("Sound options, collapsed"),"closing System replaces panels with quick actions");
        Expect(Has("Notepad") && Has("Downloads") && Has("More actions, "+(expanded?"expanded":"collapsed")),
            "Quick actions keeps pins and drawer state without System");
        if(expanded)CheckMore(true);
        else Expect(!Has("Additional quick actions"),"closing Quick actions folds its drawer");
    }
    void CheckGroups(bool regrouped=false){
        var names=regrouped?new[]{"Display","Sound","Shortcuts","Performance","Quick actions"}:
            new[]{"Shortcuts","Display","Sound","Quick actions"};
        var groups=names.Select(name=>Bounds("Group, "+name)).ToArray();
        for(int i=1;i<groups.Length;i++)
            Expect(groups[i-1].Bottom<=groups[i].Top,"cross-category group order at "+i);
    }
    void Expect(bool ok,string note){if(!ok)throw new InvalidOperationException("Saved layouts: "+note);}
    void Act(string name,params object[] args){Expect((bool)Call(name,args),name);Layout();}
    public void Dispose(){instance.Dispose();}
    static SavedChecks Restart(Type type){
        type.GetMethod("SimulateRestart").Invoke(null,null);
        return new SavedChecks(type,0,Fresh());
    }
    static void CheckWebsitePin(Type type,string folder){
        const string title="Study resources",url="https://example.com";
        string file=Path.Combine(folder,"preview-actions.txt");
        using(var menu=Restart(type)){
            menu.CheckTabs("Shortcuts");
            menu.Click("Quick actions tab");menu.Click("More actions, collapsed");
            menu.Click("Manage actions");menu.Click("Add a website");
            var destination=(TextBox)menu.Get("Action destination");
            ((TextBox)menu.Get("Action name")).Text=title;
            string original=File.ReadAllText(file);
            foreach(string invalid in new[]{"http://example.com","https://"}){
                destination.Text=invalid;menu.Click("Add & pin");
                menu.Expect(menu.Has("Action name") && !menu.Has(title) &&
                    !String.IsNullOrWhiteSpace(((TextBlock)menu.Get("Action feedback")).Text) &&
                    File.ReadAllText(file)==original,"invalid website stays in the editor without saving");
            }
            destination.Text=url;menu.Click("Add & pin");
            menu.Expect(!menu.Has("Action manager") && menu.Has(title) && menu.navigated<0,
                "Add & pin creates the named website without navigating");
            menu.Click("More actions, expanded");
            menu.Expect(menu.Has(title) && !menu.Has("Manage actions"),"website stays visible with More closed");
        }
        using(var menu=Restart(type)){
            var tile=(Button)menu.Get(title);
            menu.Expect((string)tile.ToolTip==url && menu.Has("More actions, collapsed") &&
                tile.ContextMenu.Items.OfType<MenuItem>().Any(entry=>(string)entry.Header=="Unpin from Quick actions"),
                "website keeps its destination and pinned state after restart");
            menu.Click("More actions, collapsed");menu.Click("Manage actions");
            menu.Expect(Tree(menu.Get("Action manager")).OfType<TextBlock>().Any(t=>t.Text==url),
                "manager displays the saved website address");
            menu.Click("Remove "+title);menu.Click("Keep "+title);
            menu.Expect(menu.Has("Remove "+title) && menu.Has(title),"cancel removal keeps the website pinned");
            menu.Click("Remove "+title);menu.Click("Remove "+title);
            menu.Expect(!menu.Has("Remove "+title) && !menu.Has("Keep "+title),"confirmed removal clears the editor entry");
            menu.Click("Done managing actions");
            menu.Expect(!menu.Has(title) && menu.navigated<0,"removed website is absent from both action lists");
        }
        using(var menu=Restart(type)){
            menu.Expect(!menu.Has(title) && menu.Has("Manage actions"),"website removal survives restart");
            menu.Click("Manage actions");
            menu.Expect(!menu.Has("Remove "+title),"website remains absent from the manager");
            menu.Click("Done managing actions");menu.Click("Quick actions tab");
            menu.CheckTabs("Shortcuts");
        }
    }
    void SetRunning(int count){
        if(!Has("Running"))Click("Debug");
        var slider=(Slider)Get("Running");
        Expect(slider.Maximum==5,"preview supports up to five running apps");
        slider.Value=count;Layout();
        Click("Debug");
    }
    void CheckAppRow(params string[] names){
        var row=names.Select(Tile).ToArray();
        int slots=Tree(Get("Group, Shortcuts")).OfType<Button>().Count(button=>{
            string label=AutomationProperties.GetName(button);
            return label.StartsWith("Quit ") || label.StartsWith("Open ") || label.StartsWith("Pin app in slot ");
        });
        Expect(slots==5 && row.Length==5,"Shortcuts has five slots");
        for(int i=0;i<row.Length;i++)
            Expect(row[i].Width>0 && row[i].Height>0 && Math.Abs(row[i].Top-row[0].Top)<1 &&
                (i==0 || row[i-1].Right<=row[i].Left),names[i]+" in shortcut slot "+(i+1));
    }
    static void CheckAppPins(Type type){
        using(var menu=Restart(type)){
            menu.CheckTabs("Shortcuts");
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Quit Discord","Quit Steam","Quit Brave");
            menu.ShortcutCommand("Quit Steam","Pin to Shortcuts");
            menu.Expect(menu.navigated<0 && !menu.Has("Cancel"),"context pin neither opens nor quits Steam");
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Quit Discord","Quit Steam","Quit Brave");
        }
        using(var menu=Restart(type)){
            menu.SetRunning(2);
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Open Steam","Pin app in slot 4","Pin app in slot 5");
            menu.ShortcutCommand("Open Steam","Unpin from Shortcuts");
            menu.Expect(!menu.Has("Open Steam") && menu.navigated<0,"unpin removes the offline app in place");
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Pin app in slot 3","Pin app in slot 4","Pin app in slot 5");
        }
        using(var menu=Restart(type)){
            menu.SetRunning(2);
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Pin app in slot 3","Pin app in slot 4","Pin app in slot 5");
            menu.Click("Pin app in slot 3");
            menu.Expect(menu.Has("Pin app picker") && !menu.Has("Browse for app") &&
                !menu.Has("Pin Ubisoft Connect") && !menu.Has("Pin ChatGPT") && menu.Has("Pin Brave"),
                "picker offers offline preview apps only");
            menu.Click("Pin Steam");
            menu.Expect(!menu.Has("Pin app picker") && menu.Has("Open Steam") && menu.Has("Pin app in slot 4"),
                "one click pins Steam without launching it");
            menu.Click("Pin app in slot 4");
            menu.Expect(!menu.Has("Pin Steam") && menu.Has("Pin Discord"),"picker excludes existing pins");
            menu.Click("Cancel pin app");
        }
        var sparse=Fresh();
        type.GetMethod("SimulateRestart").Invoke(null,null);
        using(var menu=new SavedChecks(type,0,sparse))menu.Call("Remember");
        // Older saved previews use 120 plus the display digit for two running apps.
        sparse[37]=120+sparse[37]%10;
        using(var menu=new SavedChecks(type,9,sparse)){
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Open Steam","Pin app in slot 4","Pin app in slot 5");
            menu.Click("Pin app in slot 5");menu.Click("Pin Brave");
            menu.CheckAppRow("Quit Ubisoft Connect","Quit ChatGPT","Open Steam","Open Brave","Pin app in slot 5");
            menu.Click("Manage apps");menu.Expect(menu.navigated==4,"open My apps from Shortcuts");
        }
        using(var apps=new SavedChecks(type,4,Fresh())){
            apps.Expect(apps.Has("Unpin Steam") && apps.Has("Unpin Brave"),"My apps reflects built-in and custom pins");
            apps.Click("Move ChatGPT up");apps.Click("Move Steam up");apps.Click("Move Brave up");apps.Click("Pin Discord");
            apps.Expect(apps.Has("Unpin Discord") && !apps.Get("Move ChatGPT up").IsEnabled,
                "My apps saves priority and a third fallback pin");
        }
        using(var menu=Restart(type)){
            menu.CheckAppRow("Quit ChatGPT","Quit Ubisoft Connect","Quit Steam","Quit Brave","Quit Discord");
            menu.SetRunning(2);
            menu.CheckAppRow("Quit ChatGPT","Quit Ubisoft Connect","Open Steam","Open Brave","Open Discord");
        }
    }
    static SavedChecks RestartRamView(Type type,int page){
        type.GetMethod("SimulateRestart").Invoke(null,null);
        var state=Fresh();state[3]=1; // RAM. The usage view must come from the profile.
        return new SavedChecks(type,page,state);
    }
    void CheckRamShare(bool total){
        string percent=total?"6.1%":"13.3%";
        string reading=percent+(total?" of total RAM":" of RAM in use");
        var tile=TileButton("Quit ChatGPT");
        Expect(Get("Toggle usage view").IsEnabled && navigated<0,"usage toggle stays on the current view");
        Expect(Tree(tile).OfType<TextBlock>().Any(t=>t.Text==percent),"visible ChatGPT reading "+reading);
        Expect(AutomationProperties.GetName(tile).StartsWith("Quit ChatGPT\n"+reading,StringComparison.Ordinal),
            "accessible ChatGPT reading "+reading);
    }
    static void CheckUsageViews(Type type,string folder){
        using(var menu=RestartRamView(type,9)){
            menu.CheckRamShare(false);
            menu.Click("Toggle usage view");menu.CheckRamShare(true);
            menu.Expect(File.Exists(Path.Combine(folder,"preview-usage-view.txt")) &&
                !File.Exists(Path.Combine(folder,"usage-view.txt")),"usage choice saves only to the preview profile");
        }
        using(var menu=RestartRamView(type,9))menu.CheckRamShare(true);
        using(var metrics=RestartRamView(type,5)){
            metrics.CheckRamShare(true);
            metrics.Click("Toggle usage view");metrics.CheckRamShare(false);
        }
        using(var menu=RestartRamView(type,9))menu.CheckRamShare(false);
        using(var metrics=RestartRamView(type,5))metrics.CheckRamShare(false);
    }
    void CheckMetricsShortcuts(bool shown){
        var labels=Tree(view).OfType<Button>().Select(b=>AutomationProperties.GetName(b)).ToArray();
        const string toggle="Toggle pinned shortcuts";
        Expect(Has(toggle) && Get(toggle).IsEnabled && navigated<0,"shortcut switch stays available in pinned Metrics");
        Expect(AutomationProperties.GetItemStatus(Get(toggle))==(shown?"On":"Off"),"shortcut switch reports current visibility");
        foreach(var metric in new[]{"CPU ","RAM ","GPU "})
            Expect(labels.Count(name=>name.StartsWith(metric,StringComparison.Ordinal))==1,"Metrics preserves "+metric+"gauge");
        Expect(Has("Toggle usage view")==shown && Has("Usage bar")==shown,"pinned usage controls follow shortcut visibility");
        Expect(labels.Count(name=>name.StartsWith("Quit ",StringComparison.Ordinal))==(shown?5:0),
            "pinned app row follows shortcut visibility");
        if(shown)CheckRamShare(false);
    }
    static void CheckMetricShortcutSetting(Type type,string folder){
        const string toggle="Toggle pinned shortcuts";
        using(var metrics=RestartRamView(type,5)){
            metrics.CheckMetricsShortcuts(true);
            double expanded=metrics.view.ActualHeight;
            metrics.Click(toggle);metrics.CheckMetricsShortcuts(false);
            metrics.Expect(metrics.view.ActualHeight<expanded,"hiding pinned shortcuts reclaims the row height");
            metrics.Expect(File.Exists(Path.Combine(folder,"preview-metric-shortcuts.txt")) &&
                !File.Exists(Path.Combine(folder,"metric-shortcuts.txt")),"pinned shortcut setting uses the preview profile");
        }
        using(var metrics=RestartRamView(type,5))metrics.CheckMetricsShortcuts(false);
        using(var menu=RestartRamView(type,9)){
            menu.Expect(!menu.Has(toggle),"the pinned shortcut switch stays out of the full palette");
            menu.CheckRamShare(false);
            menu.CheckAppRow("Quit ChatGPT","Quit Ubisoft Connect","Quit Steam","Quit Brave","Quit Discord");
        }
        using(var metrics=RestartRamView(type,5)){
            metrics.CheckMetricsShortcuts(false);
            metrics.Click(toggle);metrics.CheckMetricsShortcuts(true);
        }
        using(var metrics=RestartRamView(type,5))metrics.CheckMetricsShortcuts(true);
    }
    void CheckBarHidden(){
        // Tree skips whole branches when the parent row is collapsed.
        Expect(!Has("Categories") && new[]{"System","Quick actions","Performance","Shortcuts"}
            .All(tab=>!Has(tab+" tab") && !Has(tab+" tab, selected")),"hidden section bar exposes no visible tabs");
        Expect(Has("Group, Sound") && Has("Sound settings") && Has("Group, Shortcuts") && Has("Manage apps") &&
            !Has("Group, Quick actions") && !Has("Group, Performance"),"hiding the bar preserves exactly the open sections");
        Expect(Get("Add section").IsEnabled,"footer plus remains available with the section bar hidden");
    }
    static void CheckSectionBar(Type type,string folder){
        using(var menu=Restart(type)){
            menu.CheckTabs("Shortcuts");
            menu.ShortcutCommand("System tab","Add System");menu.CheckTabs("Shortcuts","System");
            menu.ShortcutCommand("System tab","Remove System");menu.CheckTabs("Shortcuts");
            menu.ShortcutCommand("System tab","Add System");
            menu.ShortcutCommand("Shortcuts tab, selected","Remove Shortcuts");menu.CheckTabs("System");
            menu.ShortcutCommand("Shortcuts tab","Add Shortcuts");menu.CheckTabs("System","Shortcuts");
            menu.ShortcutCommand("System tab, selected","Hide section bar");menu.CheckBarHidden();
            menu.Expect(File.Exists(Path.Combine(folder,"preview-section-bar.txt")) &&
                !File.Exists(Path.Combine(folder,"section-bar.txt")),"section bar visibility saves only to the preview profile");
        }
        using(var menu=Restart(type)){
            menu.CheckBarHidden();
            menu.ShortcutCommand("Add section","Show section bar");
            menu.CheckTabs("System","Shortcuts");
        }
        using(var menu=Restart(type))menu.CheckTabs("System","Shortcuts");
    }
    internal static void Run(string root){
        var type=LiveCompiler.Compile(root).GetType("QuickMenu.Surface",true);
        string path=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"QuickMenuLayout-"+Guid.NewGuid().ToString("N"))).FullName;
        try{
            type.GetMethod("UseIsolatedProfile").Invoke(null,new object[]{path});
            var state=Fresh();
            using(var a=new SavedChecks(type,0,state)){
                a.CheckTabs("System","Quick actions");
                a.CheckGrid("Display options,","Master Alt-F4,","Screenshot options,","Hide taskbar,","Mic settings options,");
                a.Act("PreviewBlank",216d,110d);
                a.Expect(!(bool)a.Call("PreviewRelease",true),"cancel solitary group drag");
                a.Act("Drop","Display",true);
                a.Click("Debug");
                var originalSound=a.Fill("Headphones,");
                var originalDisplay=a.Fill("Main display,");
                a.Click("Solid selection");
                a.Expect(a.Fill("Main display,")==originalSound,"Solid uses the selected output color");
                a.Click("Tinted selection");
                a.Expect(a.Fill("Headphones,")==originalDisplay,"Tinted uses the selected display color");
                a.Click("Default selection");
                a.Expect(a.Fill("Headphones,")==originalSound && a.Fill("Main display,")==originalDisplay,"restore both default fills");
                a.Click("Tinted selection");a.Click("Debug");
                var display=a.Bounds("Large view, Display");
                a.Act("PreviewBlank",display.Left+142,display.Top+17);
                a.Act("PreviewDrag","Display",232d,155d);
                a.Act("PreviewRelease",false);
                a.Expect(a.Bounds("Large view, Display").Top<a.Bounds("Large view, Sound").Top,"blank area swaps full cards");
                a.Act("PairRight","Screenshot");
                a.Click("More actions, collapsed");
                a.DragTo("PushFPS",a.Tile("Task Manager"));
                a.PinShortcut("Notepad",true);a.PinShortcut("Downloads",true);
                a.DragTo("Taskbar",a.Tile("Master Alt-F4,"));
                a.DragTo("Notepad",a.Tile("Master Alt-F4,"));
                a.CheckActions(true);
                a.Click("Shortcuts tab");a.CheckTabs("System","Quick actions","Shortcuts");
                a.DragTo("Group, Shortcuts",a.Bounds("Group, Display"));
                a.CheckGroups();
                a.Click("Add section");a.Click("Add Performance");
                a.CheckTabs("System","Quick actions","Shortcuts","Performance");
                a.Click("Open volume mixer, collapsed");
                a.Click("Performance tab");a.CheckTabs("System","Quick actions","Shortcuts");
                a.Click("Performance tab");
                a.Expect(a.navigated<0,"toggling a secondary tab keeps the current view");
                a.CheckTabs("System","Quick actions","Shortcuts","Performance");a.CheckGroups();a.CheckActions(true);
            }
            using(var b=new SavedChecks(type,0,state)){
                b.CheckTabs("System","Quick actions","Shortcuts","Performance");b.CheckGroups();b.CheckActions(true);
                b.Expect(b.Has("Open volume mixer, expanded"),"mixer survives rebuilding the shared view");
                b.Expect(!b.Has("Tinted selection"),"debug stays folded");
                b.Click("Debug");
                b.Expect(AutomationProperties.GetItemStatus(b.Get("Tinted selection"))=="Selected","selection survives rebuild");
                b.Click("Debug");
                b.ShortcutCommand("Game Mode","Hide action");
                b.Expect(!b.Has("Game Mode"),"context menu hides Game Mode");
                b.CheckActions(true,true);
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            state=Fresh();
            using(var c=new SavedChecks(type,0,state)){
                c.CheckTabs("System","Quick actions","Shortcuts","Performance");c.CheckGroups();c.CheckActions(true,true);
                c.Expect(c.Has("Open volume mixer, expanded"),"mixer survives restart");
                c.Click("Manage actions");
                c.Expect(c.Has("Show Game Mode") && c.Has("Done managing actions"),"manager lists the saved hidden action");
                c.Click("Show Game Mode");c.Expect(!c.Has("Show Game Mode"),"restored shortcut leaves hidden list");
                c.Click("Done managing actions");c.CheckActions(true);
                c.Click("Shortcuts tab");c.CheckTabs("System","Quick actions","Performance");
                c.Click("Performance tab");c.CheckTabs("System","Quick actions");
                c.Click("Quick actions tab");c.CheckLastTab("System");c.CheckCards();
                c.Expect(!c.Has("Additional quick actions") && !c.Has("Notepad"),"System alone hides the entire action grid");
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            state=Fresh();
            using(var d=new SavedChecks(type,0,state)){
                d.CheckTabs("System");d.CheckCards();
                d.Click("Quick actions tab");d.CheckTabs("System","Quick actions");d.CheckActions(false);
                d.Click("More actions, collapsed");d.CheckActions(true);
                d.Click("Add section");d.Click("Add Shortcuts");
                d.CheckTabs("System","Quick actions","Shortcuts");d.CheckGroups();
                d.Click("Performance tab");d.CheckTabs("System","Quick actions","Shortcuts","Performance");
                d.Click("System tab, selected");
                d.CheckTabs("Quick actions","Shortcuts","Performance");d.CheckWithoutSystem(true);
            }
            using(var rebuilt=new SavedChecks(type,10,state)){
                rebuilt.CheckTabs("Quick actions","Shortcuts","Performance");rebuilt.CheckWithoutSystem(true);
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            using(var e=new SavedChecks(type,0,Fresh())){
                e.CheckTabs("Quick actions","Shortcuts","Performance");e.CheckWithoutSystem(true);
                e.Click("Quick actions tab, selected");e.CheckTabs("Shortcuts","Performance");
                e.Click("Quick actions tab");e.CheckTabs("Shortcuts","Performance","Quick actions");e.CheckWithoutSystem(false);
                e.Click("System tab");e.CheckTabs("Shortcuts","Performance","Quick actions","System");e.CheckActions(false);
                e.Click("More actions, collapsed");
                e.CheckGroups();e.CheckActions(true);
                e.Click("More actions, expanded");e.CheckActions(false);
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            using(var f=new SavedChecks(type,0,Fresh())){
                f.CheckTabs("Shortcuts","Performance","Quick actions","System");f.CheckGroups();f.CheckActions(false);
                f.DragTo("System",f.Bounds("Group, Shortcuts"));
                f.CheckTabs("System","Shortcuts","Performance","Quick actions");f.CheckGroups(true);
                f.PinShortcut("Notepad",false);f.PinShortcut("Downloads",false);
                f.Expect(!f.Has("Pinned quick actions") && !f.Has("Notepad") && !f.Has("Downloads"),"empty pin row is removed");
                f.Click("More actions, collapsed");f.CheckMore(false);
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            using(var g=new SavedChecks(type,0,Fresh())){
                g.CheckTabs("System","Shortcuts","Performance","Quick actions");g.CheckGroups(true);
                g.Expect(!g.Has("Pinned quick actions") && g.Tile("Hide taskbar,").Right<=g.Tile("Master Alt-F4,").Left,
                    "main actions keep their order after removing pins");
                g.CheckMore(false);
                g.DragTo("Game Mode",g.Tile("Master Alt-F4,"));
                g.CheckGrid("Hide taskbar,","Game Mode","Master Alt-F4,","Mic settings options,");
                g.CheckMore(false,true);
                g.Click("More actions, expanded");
                g.Expect(g.Has("Game Mode") && !g.Has("Task Manager"),"dragging onto a main action pins before its target");
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            using(var h=new SavedChecks(type,0,Fresh())){
                h.CheckGrid("Hide taskbar,","Game Mode","Master Alt-F4,","Mic settings options,");
                h.Click("More actions, collapsed");h.CheckMore(false,true);
                h.DragTo("Game Mode",h.Tile("Task Manager"));
                h.CheckGrid("Hide taskbar,","Master Alt-F4,","Mic settings options,");
                h.CheckMore(false,gameMoved:true);
                h.Click("More actions, expanded");
                h.Expect(!h.Has("Game Mode") && !h.Has("Pinned quick actions"),"dragging back to More removes the pin");
            }
            type.GetMethod("SimulateRestart").Invoke(null,null);
            using(var i=new SavedChecks(type,0,Fresh())){
                i.Expect(!i.Has("Game Mode") && !i.Has("Pinned quick actions"),"unpin survives restart");
                i.Click("More actions, collapsed");i.CheckMore(false,gameMoved:true);
                i.Click("System tab, selected");i.Click("Shortcuts tab, selected");i.Click("Performance tab, selected");
                i.CheckLastTab("Quick actions");
                i.Click("Performance tab");i.Click("Quick actions tab, selected");i.CheckLastTab("Performance");
                i.Click("Shortcuts tab");i.Click("Performance tab, selected");i.CheckLastTab("Shortcuts");
            }
            CheckWebsitePin(type,path);
            CheckAppPins(type);
            CheckUsageViews(type,path);
            CheckMetricShortcutSetting(type,path);
            CheckSectionBar(type,path);
            foreach(string name in new[]{"layout.txt","actions.txt","apps.txt","app-priority.txt","usage-view.txt","section-bar.txt","metric-shortcuts.txt"})
                if(File.Exists(Path.Combine(path,name)))throw new Exception("Preview wrote native settings "+name);
            Console.WriteLine("PASS four tabs, saved section bar, groups, action and website pins, hidden shortcuts, app priority, RAM usage views, pinned Metrics shortcuts, restart and profile isolation.");
        }finally{
            foreach(string name in new[]{"preview-layout.txt","preview-actions.txt","preview-app-priority.txt","preview-usage-view.txt","preview-section-bar.txt","preview-metric-shortcuts.txt"})
                File.Delete(Path.Combine(path,name));
            if(!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path);
        }
    }
}
