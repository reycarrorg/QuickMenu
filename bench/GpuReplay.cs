// Compile with the target Metrics.cs, .NET Framework x64, /optimize+ /main:GpuReplay.
// GpuReplay.exe [iterations] [processes] [sparse|dense|idle]
// Replays raw PDH instance names in memory. No GPU, live PDH, driver or UI activity.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using QuickMenu;

internal static class GpuReplay {
    static readonly string[] Names = {"3D","Copy","VideoDecode","Compute","Copy","3D","VideoEncode","Compute"};
    static readonly Dictionary<int,string> Apps = new Dictionary<int,string>();
    static readonly string[] Groups = Enumerable.Range(0,32).Select(i => "app"+i).ToArray();
    static string[] keys;
    static double[] values;
    static int checks;

    static Dictionary<string,GpuSample.Engine> Engines() {
        return new Dictionary<string,GpuSample.Engine>(StringComparer.OrdinalIgnoreCase);
    }
    static string Key(int pid,int engine) {
        return "pid_"+pid+"_luid_0x00000000_0x0000"+(engine<4?"1234":"1235")+
               "_phys_0_eng_"+(engine%4)+"_engtype_"+Names[engine];
    }
    static void Check(bool pass,string message) {
        if(!pass) throw new InvalidOperationException(message);
        checks++;
    }
    static void Test() {
        var map=new Dictionary<int,string>{{1,"A"},{2,"A"},{3,"B"}};
        var engines=Engines();
        foreach(string bad in new[]{null,"","pid_","pid_bad_engtype_3D","pid_1_luid","xpid_1_engtype_3D",
                                   "pid__engtype_3D","pid_2147483648_x_engtype_3D"})
            GpuSample.Add(engines,bad,10);
        foreach(double bad in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,-1})
            GpuSample.Add(engines,Key(1,0),bad);
        var s=new Sample();
        Check(!GpuSample.Assign(s,map,engines.Values) && s.Load[2]<0 && !s.GpuShares,"malformed / unavailable");
        s.Row("A");s.Row("B");
        GpuSample.Add(engines,Key(1,1),0);
        GpuSample.Add(engines,Key(2,0),0);
        Check(GpuSample.Assign(s,map,engines.Values) && s.GpuShares && s.Load[2]==0,"zero counters are available");
        Check(s.Engine=="Copy" && s.Apps["A"].Share[2]==0 && s.Apps["B"].Share[2]==0,"stable zero tie");
        GpuSample.Add(engines,Key(1,1)+"#1",15);
        GpuSample.Add(engines,Key(1,1).ToUpperInvariant()+"#2",10);
        GpuSample.Add(engines,Key(2,1),25);
        GpuSample.Add(engines,Key(3,1),25);
        GpuSample.Add(engines,Key(999,1),25);
        GpuSample.Add(engines,Key(3,0),100);
        GpuSample.Add(engines,Key(3,4),20);
        Check(GpuSample.Assign(s,map,engines.Values) && s.Engine=="Copy" && s.Load[2]==100,"positive tie / independent adapters");
        Check(s.Apps["A"].Share[2]==50 && s.Apps["B"].Share[2]==25 && s.Apps.Count==2,
            "duplicate PID and app aggregation, unknown PID remains unattributed");
        GpuSample.Add(engines,Key(999,0),100);
        Check(GpuSample.Assign(s,map,engines.Values) && s.Engine=="3D" && s.Load[2]==100,"load saturation");
        Check(s.Apps["A"].Share[2]==0 && s.Apps["B"].Share[2]==50,"uncapped denominator and cleared shares");
        engines=Engines();
        GpuSample.Add(engines,Key(1,2)+"#12",23);
        Check(GpuSample.Assign(s,map,engines.Values) && s.Engine=="VideoDecode" && s.Load[2]==23,"instance suffix");
    }
    static void Setup(int processes,string mode) {
        keys=new string[processes*Names.Length];
        values=new double[keys.Length];
        for(int p=0;p<processes;p++) {
            int pid=1000+4*p;
            if(p%17!=0) Apps[pid]=Groups[p%Groups.Length];
            for(int e=0;e<Names.Length;e++) {
                int i=p*Names.Length+e;
                keys[i]=Key(pid,e)+(p%31==0?"#1":"");
                bool active=mode=="dense" || (mode=="sparse" && (p*17+e*11)%53==0);
                values[i]=active ? (1+(p*3+e*7)%13)/(mode=="dense"?64.0:2.0) : 0;
            }
        }
    }
    static Sample Replay() {
        var s=new Sample();
        foreach(string name in Groups) s.Row(name);
        var engines=Engines();
        for(int i=0;i<keys.Length;i++) GpuSample.Add(engines,keys[i],values[i]);
        if(!GpuSample.Assign(s,Apps,engines.Values)) throw new InvalidOperationException("Lost GPU readings");
        return s;
    }
    static string Digest(Sample s) {
        var text=new StringBuilder(s.Engine).Append('|').Append(s.Load[2].ToString("R")).Append('|').Append(s.GpuShares);
        foreach(string name in Groups) text.Append('|').Append(name).Append('=').Append(s.Apps[name].Share[2].ToString("R"));
        using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-","");
    }
    static double Us(long ticks) {return ticks*1000000.0/Stopwatch.Frequency;}
    public static int Main(string[] args) {
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        int n=args.Length>0 ? int.Parse(args[0]) : 64;
        int p=args.Length>1 ? int.Parse(args[1]) : 512;
        string mode=args.Length>2 ? args[2] : "sparse";
        if(n<1 || n>10000 || p<1 || p>4096 || !new[]{"sparse","dense","idle"}.Contains(mode)) return 2;
        AppDomain.MonitoringIsEnabled=true;
        Test();
        Setup(p,mode);
        string expected=Digest(Replay());
        for(int i=0;i<6;i++) Replay();
        var ticks=new long[n];
        var domain=AppDomain.CurrentDomain;
        Sample result=null;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        int gen0=GC.CollectionCount(0);
        long bytes=domain.MonitoringTotalAllocatedMemorySize;
        for(int i=0;i<n;i++) {
            long start=Stopwatch.GetTimestamp();
            result=Replay();
            ticks[i]=Stopwatch.GetTimestamp()-start;
        }
        bytes=domain.MonitoringTotalAllocatedMemorySize-bytes;
        gen0=GC.CollectionCount(0)-gen0;
        Check(Digest(result)==expected,"replay changed");
        Array.Sort(ticks);
        Console.WriteLine("{{\"mode\":\"{0}\",\"iterations\":{1},\"keys\":{2},\"checks\":{3},\"digest\":\"{4}\",\"p50_us\":{5:F3},\"p95_us\":{6:F3},\"bytes_per_replay\":{7:F1},\"gen0\":{8}}}",
            mode,n,keys.Length,checks,expected,Us(ticks[(n-1)/2]),Us(ticks[(int)Math.Ceiling(.95*n)-1]),bytes/(double)n,gen0);
        return 0;
    }
}
