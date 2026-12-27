// Build this file alongside the application sources with /target:exe /main:Lifecycle
// and the same x64 references and manifest. Run in a fresh process per trial.
// Optional argument: idle seconds (default 12, pass 0 for startup-only trials).
// No app entry point, tray, hotkeys, startup diagnostics or visible UI.
// This measures hidden WPF construction in test mode, not first visible paint.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using QuickMenu;

internal static class Lifecycle {
    // Keep the dispatcher alive without adding a periodic polling workload.
    static void Pump(int milliseconds) {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
        timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        timer.Tick += delegate { frame.Continue = false; };
        timer.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { timer.Stop(); }
    }

    static void Check(Palette window, IntPtr hwnd) {
        if (!AppData.Isolated || AppData.TestMenuKey || window.Registered ||
            window.IsVisible || window.IsActive || hwnd == IntPtr.Zero ||
            HwndSource.FromHwnd(hwnd) == null || Master.Read() != Master.State.Off)
            throw new InvalidOperationException("Expected a hidden and isolated WPF window.");
    }

    static void Measure(Palette window, int seconds, Stopwatch elapsed) {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        Check(window, hwnd);
        // A single dispatcher post (no timer tick) establishes a ready marker.
        var ready = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(delegate { ready.Continue = false; }));
        Dispatcher.PushFrame(ready);
        double ms = elapsed.Elapsed.TotalMilliseconds;
        Console.WriteLine("READY managed_ms={0:F3}", ms);
        Console.Out.Flush();

        if (seconds != 0) {
            using (Process process = Process.GetCurrentProcess()) {
                process.Refresh();
                // Warm process counter access before the idle measurement.
                GC.KeepAlive(process.TotalProcessorTime);
                GC.KeepAlive(process.WorkingSet64);
                GC.KeepAlive(process.PrivateMemorySize64);
                GC.KeepAlive(process.HandleCount);
                Pump(1000);
                Check(window, hwnd);
                process.Refresh();
                long ws = process.WorkingSet64, bytes = process.PrivateMemorySize64;
                int handles = process.HandleCount;
                TimeSpan cpu = process.TotalProcessorTime;
                var idle = Stopwatch.StartNew();
                Pump(seconds * 1000);
                idle.Stop();
                process.Refresh();
                double cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds;
                Console.WriteLine("IDLE elapsed_ms={0:F3} cpu_ms={1:F3} private_start={2} private_end={3} ws_start={4} ws_end={5} handles_start={6} handles_end={7}",
                    idle.Elapsed.TotalMilliseconds, cpuMs, bytes, process.PrivateMemorySize64,
                    ws, process.WorkingSet64, handles, process.HandleCount);
            }
        }
        Check(window, hwnd);
    }

    [STAThread]
    public static int Main(string[] args) {
        int seconds = 12;
        if (args.Length > 1 || (args.Length == 1 && !int.TryParse(args[0], out seconds)) ||
            seconds < 0 || seconds > 3600) return 2;
        string folder = Path.Combine(Path.GetTempPath(), "QuickMenu-life-" + Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(folder);
            AppData.UseTestFolder(folder);
            if (!AppData.Isolated || !String.Equals(Path.GetFullPath(folder), AppData.Folder,
                    StringComparison.OrdinalIgnoreCase) || AppData.TestMenuKey)
                throw new InvalidOperationException("Could not isolate profile.");
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var elapsed = Stopwatch.StartNew();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try {
                var window = new Palette(true);
                var hwnd = new WindowInteropHelper(window).Handle;
                bool closed = false;
                window.Closed += delegate { closed = true; };
                var stop = new Stopwatch();
                try { Measure(window, seconds, elapsed); }
                finally {
                    stop.Start();
                    window.Quit();
                    stop.Stop();
                }
                if (!closed || HwndSource.FromHwnd(hwnd) != null)
                    throw new Exception("Window was not released.");
                Console.WriteLine("CLOSED quit_ms={0:F3} hwnd_released=1", stop.Elapsed.TotalMilliseconds);
            } finally { app.Shutdown(); }
            Directory.Delete(folder, false); // The test-mode path should write nothing.
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e.GetType().Name + " in hidden lifecycle test.");
            return 1;
        }
    }
}
