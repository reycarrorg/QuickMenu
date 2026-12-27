// Compile with the application's C# sources, /platform:x64 /target:exe /main:LegacyProbe.
// Run once per fresh process. No palette, preferences, hotkeys or scheduler writes.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using QuickMenu;

internal static class LegacyProbe {
    [STAThread]
    public static int Main(string[] args) {
        bool worker = args.Length == 1 && args[0] == "--worker";
        if (args.Length > 0 && !worker) return 2;
        // Isolate the diagnostic from common static initialization.
        RuntimeHelpers.RunClassConstructor(typeof(Master).TypeHandle);
        var stopwatch = Stopwatch.StartNew();
        // Worker time includes dispatch, scheduling and completion. Waiting here
        // belongs only to the probe. The application UI should never wait for it.
        string result = worker ? Task.Run(new Func<string>(Master.CheckOldTask)).GetAwaiter().GetResult()
                               : Master.CheckOldTask();
        stopwatch.Stop();
        bool ok = result == "enabled" || result == "disabled" || result == "absent";
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "{0:F3},{1}", stopwatch.Elapsed.TotalMilliseconds, ok ? "success" : "unavailable"));
        return 0;
    }
}
