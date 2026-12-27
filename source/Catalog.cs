using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using F=System.Windows.Forms;

namespace QuickMenu {
    internal static class Catalog {
        static string file {get{return Path.Combine(AppData.Folder,"apps.txt");}}
        static readonly List<string> files=new List<string>();
        internal static readonly List<Client> Order=new List<Client>{Client.Ubisoft,Client.ChatGPT,Client.Discord,Client.Steam};
        internal static bool Custom(Client app){return (int)app>=4;}
        internal static string PathFor(Client app){return files[(int)app-4];}
        internal static string Display(string fileName){return Metrics.AppName(Path.GetFileNameWithoutExtension(fileName));}
        internal static string ProcessName(Client app){return Path.GetFileNameWithoutExtension(PathFor(app));}
        internal static bool Allowed(string path) {
            try {
                if(String.IsNullOrWhiteSpace(path) || path.Length>400 || path.StartsWith(@"\\") || !Path.IsPathRooted(path) ||
                    !String.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))return false;
                if(path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+@"\",StringComparison.OrdinalIgnoreCase))return false;
                string name=Path.GetFileNameWithoutExtension(path);
                return name.Length>0 && !new[]{"QuickMenu","MasterAltF4","upc","UbisoftConnect","ChatGPT","Discord","steam","SteamWebHelper","explorer","svchost","winlogon","lsass","dwm","csrss","services","wininit","System","Update","uninstall","setup"}.Contains(name,StringComparer.OrdinalIgnoreCase);
            }catch{return false;}
        }
        static bool missing;
        internal static bool ReadBlocked {get;private set;}
        static void Validate(List<string> entries,string path) {
            if(!Allowed(path))throw new InvalidOperationException("Choose the main desktop application file.");
            if(entries.Count>=24)throw new InvalidOperationException("Remove a shortcut before adding another.");
            if(entries.Contains(path,StringComparer.OrdinalIgnoreCase))throw new InvalidOperationException("Already in Quick Menu.");
        }
        // Custom Client IDs are list indexes. Publish to disk before changing any UI-visible IDs.
        static void Publish(List<string> next,bool persist) {
            if(persist) {
                if(ReadBlocked)throw new InvalidOperationException("Reload your shortcuts before changing them.");
                try {
                    if(missing)PreferencesFile.WriteNew(file,next.ToArray());
                    else PreferencesFile.WriteAtomic(file,next.ToArray());
                } catch(IOException) {ReadBlocked=true;throw;}
                  catch(UnauthorizedAccessException) {ReadBlocked=true;throw;}
                  catch(System.Security.SecurityException) {ReadBlocked=true;throw;}
                missing=false;
            }
            files.Clear();files.AddRange(next);
            Order.RemoveRange(4,Order.Count-4);
            for(int i=0;i<files.Count;i++)Order.Add((Client)(i+4));
            Launcher.ClearCustomIcons();
        }
        internal static Client Append(string path,bool persist=false) {
            Validate(files,path);
            Publish(new List<string>(files){path},persist);
            return Order.Last();
        }
        internal static void Remove(Client app,bool persist=false) {
            if(!Custom(app))return;
            var next=new List<string>(files);
            next.RemoveAt((int)app-4);
            Publish(next,persist);
        }
        internal static void Load() {
            ReadBlocked=true;
            var next=new List<string>();
            try {
                // An unreadable row must never turn a later save into a silent partial overwrite.
                foreach(var path in File.ReadLines(file,new System.Text.UTF8Encoding(false,true))) {
                    Validate(next,path);next.Add(path);
                }
                missing=false;
            }catch(FileNotFoundException){missing=true;}
             catch(DirectoryNotFoundException){missing=true;}
             catch(IOException){return;}
             catch(UnauthorizedAccessException){return;}
             catch(System.Security.SecurityException){return;}
             catch(ArgumentException){return;}
             catch(InvalidOperationException){return;}
            Publish(next,false);ReadBlocked=false;
        }
        internal static string[] Snapshot(){return files.ToArray();}
        internal static IEnumerable<string> Suggestions(){
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int session;
            using(var current=Process.GetCurrentProcess())session=current.SessionId;
            var visible=VisibleProcesses();
            foreach(var p in Process.GetProcesses())using(p) {
                try {
                    if(p.SessionId!=session)continue;
                    if(!HasWindow(p,visible))continue;
                    string path=p.MainModule.FileName;
                    if(!paths.Contains(path) && Allowed(path) && File.Exists(path))paths.Add(path);
                }catch{}
            }
            foreach(string path in new[]{Path.Combine(Desktop.Local,@"Programs\PushFPS\PushFPS.exe"),Path.Combine(Desktop.Local,@"Programs\HuntsmanLocal\HuntsmanLocal.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"BraveSoftware\Brave-Browser\Application\brave.exe")})
                if(File.Exists(path))paths.Add(path);
            return paths.Except(files,StringComparer.OrdinalIgnoreCase).OrderBy(Display).Take(8);
        }
        // Mirror .NET Framework MainWindowFinder, including minimized windows.
        // A picker needs the whole set, so walk the desktop once per request.
        static Dictionary<uint,IntPtr> VisibleProcesses(){
            var ids=new Dictionary<uint,IntPtr>();
            bool complete=Native.EnumWindows(delegate(IntPtr hwnd,IntPtr unused){
                const uint GW_OWNER=4;
                uint id;
                if(Native.GetWindowThreadProcessId(hwnd,out id)!=0 &&
                   Native.GetWindow(hwnd,GW_OWNER)==IntPtr.Zero && Native.IsWindowVisible(hwnd) &&
                   !ids.ContainsKey(id))ids.Add(id,hwnd);
                return true;
            },IntPtr.Zero);
            // A partial enumeration must not hide legitimate suggestions.
            return complete?ids:null;
        }
        static bool HasWindow(Process process,Dictionary<uint,IntPtr> visible){
            if(visible==null)return process.MainWindowHandle!=IntPtr.Zero;
            IntPtr hwnd;
            uint id=(uint)process.Id,owner;
            if(!visible.TryGetValue(id,out hwnd))return false;
            // The desktop may have changed while collecting the process list.
            // A closed or recycled window must not qualify a background process.
            if(Native.GetWindowThreadProcessId(hwnd,out owner)!=0 && owner==id &&
               Native.GetWindow(hwnd,4)==IntPtr.Zero && Native.IsWindowVisible(hwnd))return true;
            return process.MainWindowHandle!=IntPtr.Zero;
        }
    }
    internal partial class Palette {
        int exampleClients=15;
        AppPriority priority=new AppPriority();
        void ChangePriority(Client app,int step){
            if(!CanEditApps())return;
            bool ok=step==0?priority.TogglePin(app):priority.Move(app,step);
            string note=ok?"":step==0 && priority.CanEdit && !priority.Pinned(app) && priority.Ordered().Count(priority.Pinned)>=AppPriority.Slots?"Unpin another app first. Five apps can be pinned.":
                "Couldn't save the priority list. Reopen Quick Menu and try again.";
            if(ok)RefreshWidget();
            AppSettings(note,app);
        }
        Button OrderControl(Client app,int step,bool enabled){
            string name="Move "+Launcher.Name(app)+(step<0?" up":" down");
            var button=Small(step<0?"priorityUp":"priorityDown",name,
                enabled?(Action)(()=>ChangePriority(app,step)):null);
            button.Tag=actionEditorToken;button.Opacity=enabled?1:.3;
            return button;
        }
        bool CanEditApps() {
            if(widget==null || (!widget.busy && !widget.askingQuit))return true;
            AppSettings("Finish the pinned app action first.");return false;
        }
        void RefreshApps() {
            RefreshWidget();
        }
        void AppSettings(string note="",Client? focusApp=null) {
            Start(timed:false);Header("My apps",true);
            if(Catalog.ReadBlocked) {
                Paragraph("Quick Menu could not read or save your shortcuts. Check apps.txt in the QuickMenu folder and try again. Your saved list is unchanged.",Rose);
                Single(Command("Reload shortcuts",delegate {
                    if(!CanEditApps())return;
                    Catalog.Load();RefreshApps();AppSettings();
                }));
                Footer("Your shortcuts are protected.");Finish();return;
            }
            Group("Shortcuts",Catalog.Order.Count+" apps");
            body.Children.Add(Guidance("The first five running apps appear in priority order. Right-click an app in Shortcuts to keep it after it closes."));
            var list=new StackPanel();
            var ordered=priority.Ordered();
            FrameworkElement changed=null;
            for(int i=0;i<ordered.Count;i++){
                var app=ordered[i];bool custom=Catalog.Custom(app);
                var row=Columns(24,34,0,36,36,67,34);row.Height=43;
                string label=Launcher.Name(app);
                Place(row,0,Label((i+1).ToString(),12,Dim));
                Place(row,1,ClientIcon(app,22));
                var name=Label(label,14,White,true);
                if(custom)name.ToolTip=Catalog.PathFor(app);
                Place(row,2,name);
                Place(row,3,OrderControl(app,-1,priority.CanEdit && i>0));
                Place(row,4,OrderControl(app,1,priority.CanEdit && i<ordered.Count-1));
                bool pinnedApp=priority.Pinned(app);
                var toggle=TextAction(pinnedApp?"Unpin":"Pin",(pinnedApp?"Unpin ":"Pin ")+label,
                    ()=>ChangePriority(app,0),pinnedApp);
                toggle.Tag=actionEditorToken;toggle.IsEnabled=priority.CanEdit;
                Place(row,5,toggle);
                if(custom)Place(row,6,Small("close","Remove "+label+" shortcut only",delegate{
                    if(!CanEditApps())return;
                    try {Catalog.Remove(app,!testing);}
                    catch(Exception e){AppSettings(e.Message);return;}
                    RefreshApps();AppSettings("Shortcut removed. Your app is still installed.");
                }));
                list.Children.Add(row);
                if(focusApp==app)changed=row;
            }
            var scroll=new ScrollViewer{MaxHeight=215,Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var card=SettingsCard(scroll);card.Padding=new Thickness(9,3,5,3);body.Children.Add(card);
            if(changed!=null)changed.Loaded+=delegate{changed.BringIntoView();};
            if(!priority.CanEdit)body.Children.Add(Guidance("The saved priority list is unavailable. Your shortcuts are unchanged.",Rose));
            Group("Add an app");
            var browse=Command("＋   Choose a desktop app  (.exe)",BrowseApp);Single(browse);
            var suggestions=Catalog.Suggestions().ToList();
            if(suggestions.Count>0){
                Group("Suggested apps","Click to add");
                for(int i=0;i<suggestions.Count;i+=2) {
                    var row=Columns(0,8,0);row.Margin=new Thickness(0,0,0,5);
                    for(int k=0;k<2 && i+k<suggestions.Count;k++) {
                        string path=suggestions[i+k];
                        var face=Columns(31,0,19);
                        var img=Launcher.ReadIcon(path);
                        if(img!=null)Place(face,0,new Image{Source=img,Height=21,Width=21});
                        Place(face,1,Label(Catalog.Display(path),13,White,true));Place(face,2,Label("+",17,Mint,true));
                        var b=ActionButton(face,"Add "+Catalog.Display(path),()=>AddApp(path));
                        b.Height=37;b.ToolTip=path;Place(row,2*k,b);
                    }
                    body.Children.Add(row);
                }
            }
            Footer(note==""?"Removing a shortcut keeps the app installed.":note);Finish();
        }
        void AddApp(string path) {
            if(testing)return;
            try {
                if(!CanEditApps())return;
                if(!File.Exists(path))throw new InvalidOperationException("Choose an installed desktop app.");
                var item=Catalog.Append(path,true);RefreshApps();
                AppSettings(Launcher.Name(item)+" added",item);
            }catch(Exception e){AppSettings(e.Message);}
        }
        void BrowseApp() {
            if(testing)return;
            busy=true;
            try {
                using(var picker=new F.OpenFileDialog{CheckFileExists=true,Multiselect=false,Title="Add an app to Quick Menu",Filter="Desktop applications (*.exe)|*.exe",RestoreDirectory=true}) {
                    if(picker.ShowDialog(new ParentWindow(handle))==F.DialogResult.OK)AddApp(picker.FileName);
                }
            }finally{busy=false;Activate();}
        }
    }
}
