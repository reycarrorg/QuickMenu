// Compile alongside candidate source/*.cs using /main:SamplerTests, x64 .NET Framework.
// Never starts QuickMenu's entry point or shows a window. The actual dispatcher,
// WPF cancellation, process and hardware counter readers are exercised.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using QuickMenu;

internal static class SamplerTests {
    [STAThread]
    public static int Main() {
        string folder=Path.Combine(Path.GetTempPath(),"QuickMenu-sampler-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            AppData.UseTestFolder(folder);
            if(!AppData.Isolated || AppData.TestMenuKey)throw new Exception("Unisolated test environment");
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
                var menu=new Palette(true);
                try {menu.CheckSamplerLifecycle();}
                finally {menu.Quit();}
            } finally {app.Shutdown();}
            Directory.Delete(folder,false);
            Console.WriteLine("PASS profile empty and hidden window closed");
            return 0;
        } catch(Exception e) {
            Console.Error.WriteLine("Sampler failed: "+e.GetType().Name+" "+e.Message);
            return 1;
        }
    }
}

namespace QuickMenu {
    internal partial class Palette {
        static void PumpUntil(Func<bool> done) {
            var elapsed=Stopwatch.StartNew();
            var frame=new DispatcherFrame();
            var clock=new DispatcherTimer(DispatcherPriority.ApplicationIdle);
            clock.Interval=TimeSpan.FromMilliseconds(10);
            clock.Tick+=delegate {if(done() || elapsed.ElapsedMilliseconds>=8000)frame.Continue=false;};
            clock.Start();
            try {Dispatcher.PushFrame(frame);}
            finally {clock.Stop();}
            if(!done())throw new TimeoutException("Dispatcher or collector did not settle");
        }
        static bool SourceDisposed(CancellationTokenSource owner) {
            try {var token=owner.Token;return false;}
            catch(ObjectDisposedException){return true;}
        }
        CancellationTokenSource StartTestSampler(bool includeApps) {
            if(meterSource!=null || !testing || IsVisible || registered || !Dispatcher.CheckAccess())
                throw new Exception("Invalid hidden test state");
            var owner=meterSource=new CancellationTokenSource();
            RunSampler(owner,new string[0],includeApps);
            return owner;
        }
        internal void CheckSamplerLifecycle() {
            using(var meter=new Metrics()){
                if(meter.Read().Apps.Count==0)throw new Exception("No full sample");
                var totals=meter.Read(false);
                if(totals.Apps.Count!=0 || totals.GpuShares || totals.RamTotal<=0)
                    throw new Exception("Incorrect totals-only sample");
                var full=meter.Read();
                if(full.Apps.Count==0)throw new Exception("Missing restored rows");
                foreach(var row in full.Apps.Values)
                    if(row.Share[0]>=0)throw new Exception("Stale CPU deltas reused");
            }
            Console.WriteLine("PASS full/totals/full, missing CPU deltas remain unavailable");
            PumpUntil(()=>true);
            using(var prior=meterSource=new CancellationTokenSource()){
                recent=new Sample{Load=new[]{31d,46d,53d},Engine="3D",GpuShares=true};
                recent.Row("Test").Share[0]=1;
                gauges=new Gauge[3];
                PrepareGaugeWarmup();
                if(recent!=null || priorGauges==null || priorGauges.Apps.Count!=0 || priorGauges.GpuShares ||
                    priorGauges.Load[0]!=31 || priorGauges.Load[2]!=53 || priorGauges.Engine!="3D")
                    throw new Exception("Gauge continuity or stale attribution");
                StopMeters();gauges=null;
                if(priorGauges!=null)throw new Exception("Stale gauge after dismissal");
                Console.WriteLine("PASS gauge continuity without app attribution, dismissed state cleared");
            }
            var sentinel=recent=new Sample();
            int posts=0;
            using(var firstPost=new ManualResetEventSlim(false)){
                DispatcherHookEventHandler onPost=delegate(object sender,DispatcherHookEventArgs e) {
                    if(!Dispatcher.CheckAccess() && e.Operation.Priority==DispatcherPriority.Background){
                        Interlocked.Increment(ref posts);
                        firstPost.Set();
                    }
                };
                Dispatcher.Hooks.OperationPosted+=onPost;
                try {
                    var blocked=StartTestSampler(false);
                    // Stall only this private dispatcher for longer than the 460ms initial cadence.
                    if(!firstPost.Wait(8000))throw new Exception("No sample queued");
                    Thread.Sleep(850);
                    if(Volatile.Read(ref posts)!=1)throw new Exception("Queued more than one sample");
                    StopSampling();StopSampling();
                    var replacement=StartTestSampler(true);
                    PumpUntil(()=>SourceDisposed(blocked) && Volatile.Read(ref posts)>=3);
                    if(meterSource!=replacement || SourceDisposed(replacement) || recent!=sentinel)
                        throw new Exception("Late result affected replacement or hidden palette");
                    StopSampling();
                    PumpUntil(()=>SourceDisposed(replacement));
                    Console.WriteLine("PASS one post during 850ms stall, replacement survives, delay cancels");
                } finally {Dispatcher.Hooks.OperationPosted-=onPost;}
            }
            var owners=new List<CancellationTokenSource>();
            for(int i=0;i<96;i++){
                var active=StartTestSampler((i&1)==0);
                if(i%8==0)Thread.Sleep(3);
                StopSampling();
                if(!active.IsCancellationRequested || meterSource!=null)throw new Exception("Detach failed");
                owners.Add(active);
            }
            PumpUntil(()=>owners.TrueForAll(SourceDisposed));
            if(recent!=sentinel || IsVisible || registered || meterSource!=null)
                throw new Exception("Post-cancel update or visible UI");
            Console.WriteLine("PASS 96 rapid start/stop cycles, every source disposed, no hidden updates");
        }
    }
}
