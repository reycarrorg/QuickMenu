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
        static readonly string file=Path.Combine(Desktop.Local,"QuickMenu","apps.txt");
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
        internal static Client Append(string path) {
            if(!Allowed(path))throw new InvalidOperationException("Choose the main desktop application file.");
            if(files.Count>=24)throw new InvalidOperationException("Remove a shortcut before adding another.");
            if(files.Any(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Already in Quick Menu.");
            files.Add(path);var app=(Client)(files.Count+3);Order.Add(app);return app;
        }
        internal static void Remove(Client app) {
            if(!Custom(app))return;
            files.RemoveAt((int)app-4);Order.Remove(app);
            for(int i=0;i<Order.Count;i++)if((int)Order[i]>(int)app)Order[i]=(Client)((int)Order[i]-1);
            Launcher.ClearCustomIcons();
        }
        internal static void Load() {
            try {
                if(!File.Exists(file))return;
                foreach(string line in File.ReadAllLines(file).Take(24))try{Append(line);}catch{}
            }catch{}
        }
        internal static void Save(){
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file,files.ToArray());
        }
        internal static string[] Snapshot(){return files.ToArray();}
        internal static IEnumerable<string> Suggestions(){
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int session;
            using(var current=Process.GetCurrentProcess())session=current.SessionId;
            foreach(var p in Process.GetProcesses())using(p) {
                try {
                    if(p.SessionId!=session || p.MainWindowHandle==IntPtr.Zero)continue;
                    string path=p.MainModule.FileName;
                    if(Allowed(path)&&File.Exists(path))paths.Add(path);
                }catch{}
            }
            foreach(string path in new[]{Path.Combine(Desktop.Local,@"Programs\PushFPS\PushFPS.exe"),Path.Combine(Desktop.Local,@"Programs\HuntsmanLocal\HuntsmanLocal.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"BraveSoftware\Brave-Browser\Application\brave.exe")})
                if(File.Exists(path))paths.Add(path);
            return paths.Except(files,StringComparer.OrdinalIgnoreCase).OrderBy(Display).Take(8);
        }
    }
    internal partial class Palette {
        int appPage;
        const int PageSize=6;
        void AppSettings(string note="") {
            Start(timed:false);Header("My apps",true);
            Group("SHORTCUTS",Catalog.Order.Count+" apps");
            var list=new StackPanel();
            foreach(var key in Catalog.Order) {
                var app=key;bool custom=Catalog.Custom(app);
                var row=Columns(40,0,88);row.Height=42;
                Place(row,0,ClientIcon(app,23));
                var name=Label(Launcher.Name(app),14,White,true);
                if(custom)name.ToolTip=Catalog.PathFor(app);Place(row,1,name);
                if(custom)Place(row,2,TextAction("Remove","Remove shortcut only",delegate{
                    if(widget!=null && widget.busy){AppSettings("Wait for the pinned app action to finish.");return;}
                    Catalog.Remove(app);if(!testing)Catalog.Save();RefreshWidget();AppSettings("Shortcut removed. Your app is still installed.");
                }));
                else Place(row,2,Label("Built in",12,Dim));
                list.Children.Add(row);
            }
            body.Children.Add(new ScrollViewer{MaxHeight=215,Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            Group("ADD AN APP");
            var browse=Command("＋   Choose a desktop app  (.exe)",BrowseApp);Single(browse);
            var suggestions=Catalog.Suggestions().ToList();
            if(suggestions.Count>0){
                Group("SUGGESTED","Click to add");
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
                if(!File.Exists(path))throw new InvalidOperationException("Choose an installed desktop app.");
                var item=Catalog.Append(path);Catalog.Save();RefreshWidget();
                appPage=(Catalog.Order.Count-1)/PageSize;AppSettings(Launcher.Name(item)+" added");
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
