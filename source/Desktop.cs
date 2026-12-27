using System;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.IO;
using System.Windows.Forms;

namespace QuickMenu {
    internal enum Client { Ubisoft, ChatGPT, Discord, Steam }
    internal static class Desktop {
        [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window,int id);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle,int cmd);
        internal static void BringForward(IntPtr handle) {
            if(IsIconic(handle)) ShowWindowAsync(handle,9);
            SetForegroundWindow(handle);
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string type,string title);
        [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint message,ref AppBar data);
        [StructLayout(LayoutKind.Sequential)] struct AppBar {
            internal int cbSize; internal IntPtr hWnd;
            internal uint callback,edge; internal int left,top,right,bottom;
            internal IntPtr param;
        }
        static AppBar Bar {
            get {
                IntPtr hwnd=FindWindow("Shell_TrayWnd",null);
                if(hwnd==IntPtr.Zero) throw new Exception("Windows Explorer's taskbar is unavailable.");
                return new AppBar {cbSize=Marshal.SizeOf(typeof(AppBar)),hWnd=hwnd};
            }
        }
        internal static bool AutoHide { get {var bar=Bar; return (SHAppBarMessage(4,ref bar).ToUInt64()&1)!=0;} }
        internal static void SetBar(bool auto) {
            var bar=Bar;
            long old=(long)SHAppBarMessage(4,ref bar).ToUInt64();
            bar.param=new IntPtr(auto?old|1L:old&~1L);
            SHAppBarMessage(10,ref bar);
        }
        const string StartPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string StartValue="ReyQuickMenu";
        static string StartCommand {get{return "\""+Application.ExecutablePath+"\" --tray";}}
        internal static bool Startup {
            get { using(var key=Registry.CurrentUser.OpenSubKey(StartPath)) {
                return key!=null && String.Equals(key.GetValue(StartValue) as string,StartCommand,StringComparison.OrdinalIgnoreCase);
            } }
            set {
                if(AppData.Isolated)throw new InvalidOperationException("Startup changes are disabled during tests.");
                using(var key=Registry.CurrentUser.CreateSubKey(StartPath)) {
                    object current=key.GetValue(StartValue);
                    if(current!=null && !String.Equals(current as string,StartCommand,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Another copy of Quick Menu starts with Windows. Turn off startup in that copy first.");
                    if(value) key.SetValue(StartValue,StartCommand,RegistryValueKind.String);
                    else if(Startup) key.DeleteValue(StartValue,false);
                }
                if(Startup!=value) throw new Exception("Windows did not save the startup setting.");
            }
        }


        static readonly string[][] Names={
            new[]{"upc","UbisoftConnect","UbisoftGameLauncher","UbisoftGameLauncher64","UplayWebCore","UbisoftExtension"},
            new[]{"ChatGPT"},new[]{"Discord"},new[]{"steam"}
        };
        static readonly int Session=Process.GetCurrentProcess().SessionId;
        // Desktop apps live under the user's profile, even when a test host redirects its own local data.
        internal static readonly string Local=UserApps();
        static string UserApps() {
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(Directory.Exists(Path.Combine(local,"Programs")))return local;
            string desktop=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","Local");
            return Directory.Exists(Path.Combine(desktop,"Programs"))?desktop:local;
        }
        internal static readonly string SteamPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"Steam\steam.exe");
        internal static bool Matches(Client client,string name,string file,int session) {
            if(Catalog.Custom(client))return session==Session && String.Equals(file,Catalog.PathFor(client),StringComparison.OrdinalIgnoreCase) &&
                String.Equals(Catalog.ProcessName(client),name,StringComparison.OrdinalIgnoreCase) && Catalog.Allowed(file);
            if(session!=Session || !Names[(int)client].Contains(name,StringComparer.OrdinalIgnoreCase)) return false;
            if(!string.Equals(Path.GetFileName(file),name+".exe",StringComparison.OrdinalIgnoreCase)) return false;
            switch(client) {
                case Client.ChatGPT:return true;
                case Client.Discord:
                    var folder=Path.GetDirectoryName(file);
                    return String.Equals(Path.GetDirectoryName(folder),Path.Combine(Local,"Discord"),StringComparison.OrdinalIgnoreCase)
                        && Path.GetFileName(folder).StartsWith("app-",StringComparison.OrdinalIgnoreCase);
                case Client.Steam: return String.Equals(file,SteamPath,StringComparison.OrdinalIgnoreCase);
                default:return file.IndexOf(@"\Ubisoft Game Launcher\",StringComparison.OrdinalIgnoreCase)>=0
                    || file.IndexOf(@"\Ubisoft Connect\",StringComparison.OrdinalIgnoreCase)>=0
                    || file.IndexOf(@"\Ubisoft\",StringComparison.OrdinalIgnoreCase)>=0;
            }
        }
        // Only the set of matching clients is needed. Several installed apps can
        // share a process name, or even also match a built-in alias.
        static readonly Dictionary<string,int> BuiltInNames=IndexNames();
        static Dictionary<string,int> IndexNames() {
            var lookup=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<Names.Length;i++)
                foreach(string name in Names[i])lookup.Add(name,1<<i);
            return lookup;
        }
        internal static int Clients(){return Clients(Catalog.Snapshot());}
        internal static int Clients(string[] extra) {
            var lookup=BuiltInNames;
            if(extra.Length>0) {
                lookup=new Dictionary<string,int>(BuiltInNames,StringComparer.OrdinalIgnoreCase);
                for(int k=0;k<extra.Length;k++) {
                    string name=Path.GetFileNameWithoutExtension(extra[k]);
                    int mask;lookup.TryGetValue(name,out mask);
                    lookup[name]=mask|(1<<(4+k));
                }
            }
            // 4 built-ins and at most 24 validated custom shortcuts fit in this mask.
            int result=0,all=(1<<(4+extra.Length))-1;
            foreach(var p in Process.GetProcesses()) using(p) {
                if(result==all)continue; // Dispose every Process object even after the last match.
                try {
                    string name=p.ProcessName;
                    int pending;
                    if(!lookup.TryGetValue(name,out pending) || (pending&~result)==0)continue;
                    pending&=~result;
                    int session=p.SessionId;
                    if(session!=Session)continue;
                    string file=p.MainModule.FileName;
                    for(int k=0;k<extra.Length;k++) {
                        int bit=1<<(4+k);
                        if((pending&bit)!=0 && String.Equals(extra[k],file,StringComparison.OrdinalIgnoreCase) &&
                           Catalog.Allowed(extra[k]))result|=bit;
                    }
                    for(int i=0;i<Names.Length;i++) {
                        if((pending&(1<<i))!=0 && Matches((Client)i,name,file,session))result|=1<<i;
                    }
                } catch(Exception) { }
            }
            return result;
        }
        internal static List<Process> Targets(Client client) {
            var result=new List<Process>();
            var names=Catalog.Custom(client)?new[]{Catalog.ProcessName(client)}:Names[(int)client];
            foreach(var name in names) foreach(var p in Process.GetProcessesByName(name)) {
                try { if(Matches(client,p.ProcessName,p.MainModule.FileName,p.SessionId)) {result.Add(p);continue;} }
                catch(Exception) { }
                p.Dispose();
            }
            return result;
        }
        internal static bool Running(Client client) {
            var list=Targets(client); foreach(var p in list) p.Dispose(); return list.Count>0;
        }
        internal static void RequestClose(Client client,bool force) {
            // Steam's window close normally minimizes to tray. Ask its client to exit.
            if(client==Client.Steam && !force) {
                if(Running(client)) using(Process.Start(new ProcessStartInfo(SteamPath,"-shutdown") {
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(SteamPath)})) {}
                return;
            }
            foreach(var p in Targets(client)) using(p) {
                try {
                    if(p.HasExited) continue;
                    if(force && Catalog.Custom(client)) {
                        var remaining=Master.Inspect((uint)p.Id);
                        if(remaining!=null && Matches(client,p.ProcessName,p.MainModule.FileName,p.SessionId) && !p.HasExited) Master.Kill(remaining);
                    }else if(force) p.Kill();
                    else if(p.MainWindowHandle!=IntPtr.Zero) p.CloseMainWindow();
                } catch(InvalidOperationException) { }
                catch(System.ComponentModel.Win32Exception) { }
            }
        }
    }
}
