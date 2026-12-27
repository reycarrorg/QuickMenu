// Run the built EXE's entry point on an STA with only its settings and instance
// event isolated. Do not send keyboard input to the desktop. The Menu test
// verifies registration plus delivery of WM_HOTKEY directly to our own HWND.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

static class TrayHost {
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    delegate bool WindowProc(IntPtr handle,IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread,WindowProc callback,IntPtr param);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    const BindingFlags Local=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static Window palette;
    static Forms.NotifyIcon tray;
    static Exception failure;
    static int checks;
    static void Check(bool pass,string description) {
        if(!pass)throw new Exception(description);
        checks++;Console.WriteLine("PASS "+description);
    }
    static bool Flag(string name) {return (bool)palette.GetType().GetField(name,Local).GetValue(palette);}
    static bool Registered() {return (bool)palette.GetType().GetProperty("Registered",Local).GetValue(palette,null);}
    static Forms.NotifyIcon FindTray() {
        // Inspect only this STA's own managed notification window.
        Forms.NotifyIcon found=null;
        EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr w,IntPtr unused) {
            var sink=Forms.NativeWindow.FromHandle(w);
            if(sink==null || sink.GetType().DeclaringType!=typeof(Forms.NotifyIcon))return true;
            foreach(var field in sink.GetType().GetFields(Local)) {
                if(field.FieldType!=typeof(Forms.NotifyIcon))continue;
                found=field.GetValue(sink) as Forms.NotifyIcon;
                if(found!=null)return false;
            }
            return true;
        },IntPtr.Zero);
        return found;
    }
    static void SendMenu() {
        var hwnd=new WindowInteropHelper(palette).Handle;
        if(hwnd==IntPtr.Zero)throw new Exception("Palette has no native handle.");
        SendMessage(hwnd,0x312,new IntPtr(0x524d),new IntPtr(0x5d0000));
    }
    static void ShutdownOnError(Exception ex) {
        failure=ex;
        if(Application.Current!=null)Application.Current.Shutdown(1);
    }
    static void Probe(string binary,string folder) {
        try {
            var app=Application.Current;
            palette=app.MainWindow;
            Check(palette!=null && !palette.IsVisible && app.Windows.Count==1,"Tray-only start keeps the single palette hidden");
            palette.IsHitTestVisible=false;
            palette.GetType().GetField("nextPower",Local).SetValue(palette,DateTime.UtcNow.AddMinutes(2));
            int error=(int)palette.GetType().GetProperty("MenuError",Local).GetValue(palette,null);
            if(Registered())Check(error==0,"Windows accepted the Menu hotkey registration");
            else {
                Console.WriteLine("BLOCKED Windows Menu key registration. Win32 error "+error);
                Check(error==5 || error==1409,"Recognized registration failure, testing tray fallback");
            }
            tray=FindTray();
            Check(tray!=null && tray.Visible && tray.Icon!=null && tray.ContextMenuStrip!=null,"Managed tray icon and its menu are active");
            var child=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                "\""+binary+"\" \""+folder+"\" secondary"){UseShellExecute=false,CreateNoWindow=true};
            using(var other=Process.Start(child)) {
                if(!other.WaitForExit(8000)){other.Kill();other.WaitForExit();throw new TimeoutException("Secondary process did not exit.");}
                Check(other.ExitCode==0,"Secondary entry point signaled and returned");
            }
            var watch=Stopwatch.StartNew();
            var poll=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(100)};
            poll.Tick+=delegate{
                try {
                    if(!palette.IsVisible && watch.ElapsedMilliseconds<8000)return;
                    poll.Stop();
                    Check(palette.IsVisible && Flag("home") && app.Windows.Count==1,"Secondary launch opened the existing dashboard");
                    palette.UpdateLayout();
                    Console.WriteLine("Dashboard size in DIPs "+palette.ActualWidth+" x "+palette.ActualHeight+", DWM Mica accepted "+Flag("mica"));
                    Check(palette.ActualHeight>100 && palette.ActualWidth>100,"The dashboard was laid out");
                    if(error!=0)Check(!Registered(),"Registration failure leaves the tray available without claiming the key");
                    SendMenu();Check(!palette.IsVisible,"Targeted WM_HOTKEY hides the dashboard");
                    SendMenu();Check(palette.IsVisible && Flag("home"),"Targeted WM_HOTKEY reopens the dashboard");
                    SendMenu();Check(!palette.IsVisible,"Dashboard hidden before tray actions");
                    var menu=tray.ContextMenuStrip.Items;
                    menu[0].PerformClick();
                    Check(palette.IsVisible && Flag("home"),"Tray Open callback opens the dashboard");
                    menu[1].PerformClick();
                    Check(palette.IsVisible && Flag("onPreferences"),"Tray Preferences callback opens settings");
                    menu[3].PerformClick();
                }catch(Exception ex){poll.Stop();ShutdownOnError(ex);}
            };
            poll.Start();
        }catch(Exception ex){ShutdownOnError(ex);}
    }

    [STAThread]
    public static int Main(string[] args) {
        try {
            string binary=args[0],folder=args[1];
            if(!Path.GetFileName(folder).StartsWith("QuickMenu-tray-") ||
               !String.Equals(Path.GetDirectoryName(folder),Path.GetTempPath().TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Use the dedicated tray test runner.");
            var assembly=Assembly.LoadFrom(binary);
            var data=assembly.GetType("QuickMenu.AppData",true);
            data.GetMethod("UseTestFolder",Static).Invoke(null,new object[]{folder});
            data.GetProperty("TestMenuKey",Static).SetValue(null,true,null);
            bool first=args.Length==2;
            if(first)Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>Probe(binary,folder)));
            int code=(int)assembly.EntryPoint.Invoke(null,new object[]{first?new[]{"--tray"}:new string[0]});
            if(!first)return code;
            if(failure!=null)throw failure;
            Check(code==0 && !Registered() && !tray.Visible && !palette.IsVisible,"Tray Exit cleared registration, icon and window");
            Console.WriteLine("Passed "+checks+" tray checks. Menu messages and tray actions were simulated.");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
