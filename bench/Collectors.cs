using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows.Media;
using QuickMenu;

internal static class Collectors {
    static readonly AppDomain Domain=AppDomain.CurrentDomain;
    static void Trial(string name,int count,Action work) {
        for(int i=0;i<3;i++)work();
        var samples=new double[count];
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        using(var proc=Process.GetCurrentProcess()){
            long allocated=Domain.MonitoringTotalAllocatedMemorySize;
            TimeSpan cpu=proc.TotalProcessorTime;
            for(int i=0;i<count;i++){
                long t=Stopwatch.GetTimestamp();
                work();
                samples[i]=(Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency;
            }
            double perOp=(proc.TotalProcessorTime-cpu).TotalMilliseconds/count;
            allocated=Domain.MonitoringTotalAllocatedMemorySize-allocated;
            Array.Sort(samples);
            Console.WriteLine("{0},{1},{2:F6},{3:F6},{4},{5:F5}",name,count,samples[(count-1)/2],samples[(int)Math.Ceiling(.95*count)-1],allocated/count,perOp);
        }
    }
    [STAThread] public static void Main() {
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        AppDomain.MonitoringIsEnabled=true;
        Console.WriteLine("metric,count,p50_ms,p95_ms,alloc_bytes_per_op,cpu_ms_per_op");
        using(var meter=new Metrics())Trial("full_metrics",28,delegate {Check(meter.Read());});
        using(var meter=new Metrics())Trial("totals_only",28,delegate {
#if OPTIMIZED
            var data=meter.Read(false);
            if(data.Apps.Count!=0)throw new Exception("Totals enumerated processes");
            Check(data);
#else
            Check(meter.Read());
#endif
        });
        Palette.BenchColors();
        Trial("system_accent_100",100,Palette.BenchAccent);
        // All audio operations are reads of the current default endpoint.
        string current=Audio.Current(0);
        if(!String.IsNullOrEmpty(current))using(var bank=new Audio.Bank(current,false)){
            Trial("audio_read",35,delegate{
                string id=Audio.Current(0);
                if(id!=current)throw new InvalidOperationException("Endpoint changed");
#if OPTIMIZED
                if(!bank.RefreshMaster())throw new InvalidOperationException("Endpoint read failed");
                Validate(bank);
#else
                using(var next=new Audio.Bank(id,false))Validate(next);
#endif
            });
        }
    }
    static void Validate(Audio.Bank b){
        int value=b.Rows["@"].Percent;
        if(value<0||value>100)throw new InvalidOperationException("Bad level");
    }
    static void Check(Sample frame){
        if(frame.RamTotal<=0 || frame.RamUsed>frame.RamTotal)throw new Exception("RAM");
        foreach(double value in frame.Load)if(double.IsNaN(value)||value>100||value< -1)throw new Exception("range");
    }
}
namespace QuickMenu {
    internal partial class Palette {
        internal static void BenchColors(){
            lightMode=false;systemAccent=Color.FromRgb(244,153,209);
            var original=Accent(SystemStyle);
            lightMode=true;
            if(Accent(SystemStyle)==original)throw new Exception("Light theme invalidation");
            lightMode=false;
            systemAccent=Color.FromRgb(8,35,55);
            if(Accent(SystemStyle)==original)throw new Exception("Accent invalidation");
            systemAccent=Color.FromRgb(244,153,209);
            if(Accent(SystemStyle)!=original)throw new Exception("Color changed");
        }
        internal static void BenchAccent(){
            for(int i=0;i<100;i++)if(Accent(SystemStyle).Length!=7)throw new Exception("Invalid color");
        }
    }
}
