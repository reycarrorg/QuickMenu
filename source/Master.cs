using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Diagnostics;
using System.Security.AccessControl;

namespace QuickMenu {
internal static class Native
{
    internal delegate IntPtr KeyboardProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll", SetLastError=true)] internal static extern IntPtr SetWindowsHookEx(int type, KeyboardProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
    internal delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool TerminateProcess(IntPtr handle, uint exitCode);
    [DllImport("kernel32.dll")] internal static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool GetProcessTimes(IntPtr handle, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool IsProcessCritical(IntPtr handle, out bool critical);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern bool QueryFullProcessImageName(IntPtr handle, uint flags, StringBuilder path, ref uint size);
    [DllImport("kernel32.dll")] internal static extern bool ProcessIdToSessionId(uint pid, out uint session);
    [DllImport("kernel32.dll")] internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
}

internal sealed class Target
{
    internal uint Pid;
    internal long Created;
    internal string Name;
}

internal sealed class Burst
{
    internal readonly List<Target> Targets;
    internal int Index;
    internal long LastPress;
    internal Burst(List<Target> targets, long timestamp) { Targets=targets; LastPress=timestamp; }
    internal Target Next(long timestamp)
    {
        LastPress=timestamp;
        return Index < Targets.Count ? Targets[Index++] : null;
    }
}


// Master Alt-F4 is part of this process. Only a distinct, unmodified Alt+F4 hotkey triggers it.
internal static class Master {
    internal enum State { Off, On, Legacy, Unavailable }
    static readonly Native.KeyboardProc callback=Keyboard;
    static IntPtr keyboardHook;
    static bool f4Down,suppressF4Release;
    static System.Windows.Threading.Dispatcher dispatcher;
    static Action pressAction;
    static readonly uint Self=(uint)Process.GetCurrentProcess().Id;
    static readonly uint CurrentSession=(uint)Process.GetCurrentProcess().SessionId;
    static readonly Stopwatch Clock=Stopwatch.StartNew();
    static string Folder {get{return AppData.Folder;}}
    static string Setting {get{return Path.Combine(Folder,"master.txt");}}
    static State state;
    static Burst sequence;
    static bool bound;
    internal static State Read(){return state;}
    internal static string LegacySchedule="not checked";
    internal static string CheckOldTask() {
        object scheduler=null,root=null,task=null;
        try {
            scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            ((dynamic)scheduler).Connect();
            root=((dynamic)scheduler).GetFolder(@"\");
            task=((dynamic)root).GetTask("Master Alt-F4");
            return (bool)((dynamic)task).Enabled?"enabled":"disabled";
        }catch(COMException ex){return ex.ErrorCode==unchecked((int)0x80070002)?"absent":"unavailable";}
        catch{return "unavailable";}
        finally {foreach(var o in new[]{task,root,scheduler})if(o!=null && Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
    }
    internal static bool OldHelper() {
        try {using(EventWaitHandle.OpenExisting(@"Local\MasterAltF4.Stop."+Environment.UserName,EventWaitHandleRights.Synchronize))return true;}
        catch(WaitHandleCannotBeOpenedException){return false;}
        catch(UnauthorizedAccessException){return true;}
        catch(System.Security.SecurityException){return true;}
    }
    static void Remember(bool on) {
        PreferencesFile.WriteAtomic(Setting,new[]{on?"on":"off"});
    }
    internal static bool SavedEnabled(){
        // Only an explicit saved preference can opt into force close.
        // Diagnostics and legacy helper state never grant permission.
        try {return File.ReadAllText(Setting).Trim()=="on";}catch{return false;}
    }
    internal static void Initialize(Action action) {
        if(AppData.Isolated)return;
        dispatcher=System.Windows.Threading.Dispatcher.CurrentDispatcher;pressAction=action;
        bool on=SavedEnabled();
        if(OldHelper()){state=State.Legacy;return;}
        if(on)Bind(true);
        // Only a diagnostic. The palette queues the Task Scheduler check once
        // the initial dispatcher work has completed.
    }
    static bool Bind(bool value) {
        if(value==bound){state=value?State.On:State.Off;return true;}
        if(value) {
            keyboardHook=Native.SetWindowsHookEx(13,callback,Native.GetModuleHandle(null),0);
            if(keyboardHook==IntPtr.Zero){state=State.Unavailable;return false;}
        }else if(keyboardHook!=IntPtr.Zero){
            if(!Native.UnhookWindowsHookEx(keyboardHook))return false;
            keyboardHook=IntPtr.Zero;
        }
        f4Down=false;suppressF4Release=false;bound=value;sequence=null;
        state=bound?State.On:State.Off;return true;
    }
    private static IntPtr Keyboard(int code,IntPtr message,IntPtr data)
    {
        if(code>=0 && bound && data!=IntPtr.Zero)
        {
            if(Marshal.ReadInt32(data)==0x73)
            {
                int kind=message.ToInt32();
                int flags=Marshal.ReadInt32(data,8);
                if(kind==0x100 || kind==0x104)
                {
                    bool wasDown=f4Down;
                    f4Down=true;
                    bool alt=(flags & 0x20)!=0 || (Native.GetAsyncKeyState(0x12) & 0x8000)!=0;
                    bool other=(Native.GetAsyncKeyState(0x11) & 0x8000)!=0 || (Native.GetAsyncKeyState(0x10) & 0x8000)!=0 ||
                        (Native.GetAsyncKeyState(0x5B) & 0x8000)!=0 || (Native.GetAsyncKeyState(0x5C) & 0x8000)!=0;
                    if(alt && !other)
                    {
                        if(!wasDown && !dispatcher.HasShutdownStarted)dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Send,pressAction);
                        suppressF4Release=true;
                        return new IntPtr(1);
                    }
                }
                else if(kind==0x101 || kind==0x105)
                {
                    f4Down=false;
                    if(suppressF4Release) { suppressF4Release=false; return new IntPtr(1); }
                }
            }
        }
        return Native.CallNextHookEx(keyboardHook,code,message,data);
    }

    internal static void Set(bool on) {
        if(AppData.Isolated)return;
        if(on && OldHelper()){state=State.Legacy;throw new Exception("Exit the old Master Alt-F4 tray utility first.");}
        if(!Bind(on))throw new Exception("Windows could not change the Alt + F4 shortcut.");
        try {Remember(on);}catch {
            if(on && Bind(false)) throw new Exception("Could not save the setting. Force close remains off.");
            throw new Exception("Changed for this session only. The preference could not be saved.");
        }
    }
    internal static void Shutdown() {if(bound)Bind(false);GC.KeepAlive(callback);}
    internal static bool OwnWindowActive() {
        uint pid;Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out pid);return pid==Self;
    }
    internal static void ResetBurst(){sequence=null;}
    internal static void Press() {
        if(!bound)return;
        long now=Clock.ElapsedMilliseconds;
        if(sequence==null || now-sequence.LastPress>1500)sequence=new Burst(Snapshot(),now);
        Target target=sequence.Next(now);
        if(target!=null)ThreadPool.QueueUserWorkItem(delegate {try{Kill(target);}catch{}});
    }
    private static readonly HashSet<string> ProtectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "System", "Registry", "Idle", "smss", "csrss", "wininit", "winlogon", "lsass", "services", "svchost",
        "dwm", "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp",
        "TextInputHost", "ApplicationFrameHost", "fontdrvhost", "sihost", "MsMpEng", "SecurityHealthService",
        "MasterAltF4","QuickMenu"
    };

    internal static Target Inspect(uint pid)
    {
        uint session;
        if (pid<=4 || pid==Self || !Native.ProcessIdToSessionId(pid, out session) ||
            session!=CurrentSession) return null;
        IntPtr handle=Native.OpenProcess(0x1000, false, pid);
        if (handle==IntPtr.Zero) return null;
        try
        {
            bool critical;
            // Failure to establish safety skips the process.
            if (!Native.IsProcessCritical(handle, out critical) || critical) return null;
            StringBuilder image=new StringBuilder(32768);
            uint length=(uint)image.Capacity;
            if (!Native.QueryFullProcessImageName(handle, 0, image, ref length)) return null;
            string name=Path.GetFileNameWithoutExtension(image.ToString());
            if (ProtectedNames.Contains(name)) return null;
            long created, exited, kernel, user;
            if (!Native.GetProcessTimes(handle, out created, out exited, out kernel, out user)) return null;
            return new Target { Pid=pid, Created=created, Name=name };
        }
        finally { Native.CloseHandle(handle); }
    }

    internal static bool Kill(Target target)
    {
        if (target==null || target.Pid<=4 || target.Pid==Self || ProtectedNames.Contains(target.Name)) return false;
        IntPtr handle=Native.OpenProcess(0x1000|0x0001|0x00100000, false, target.Pid);
        if (handle==IntPtr.Zero)
        {

            return false;
        }
        try
        {
            bool critical;
            long created, exited, kernel, user;
            uint session;
            StringBuilder image=new StringBuilder(32768);
            uint imageLength=(uint)image.Capacity;
            if (!Native.IsProcessCritical(handle, out critical) || critical ||
                !Native.GetProcessTimes(handle, out created, out exited, out kernel, out user) || created!=target.Created ||
                !Native.ProcessIdToSessionId(target.Pid,out session) || session!=CurrentSession ||
                !Native.QueryFullProcessImageName(handle,0,image,ref imageLength) ||
                !String.Equals(Path.GetFileNameWithoutExtension(image.ToString()),target.Name,StringComparison.OrdinalIgnoreCase))
            { return false; }
            if (!Native.TerminateProcess(handle, 1))
            { return false; }
            bool ended=Native.WaitForSingleObject(handle, 2000)==0;

            return ended;
        }
        finally { Native.CloseHandle(handle); }
    }

    internal static List<Target> Snapshot()
    {
        List<Target> targets=new List<Target>();
        HashSet<uint> seen=new HashSet<uint>();
        IntPtr foreground=Native.GetForegroundWindow();
        uint firstPid;
        Native.GetWindowThreadProcessId(foreground, out firstPid);
        Target first=Inspect(firstPid);
        // A desktop/system foreground does not cause unrelated background apps to be closed.
        if (first==null) return targets;
        targets.Add(first); seen.Add(firstPid);
        Native.EnumWindows(delegate(IntPtr hwnd, IntPtr unused) {
            if (targets.Count>=4) return false;
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || Native.GetWindow(hwnd,4)!=IntPtr.Zero) return true;
            int cloaked;
            if (Native.DwmGetWindowAttribute(hwnd,14,out cloaked,4)==0 && cloaked!=0) return true;
            uint pid; Native.GetWindowThreadProcessId(hwnd,out pid);
            if (seen.Contains(pid)) return true;
            Target target=Inspect(pid);
            if (target!=null) { targets.Add(target); seen.Add(pid); }
            return true;
        },IntPtr.Zero);
        return targets;
    }


}
}
