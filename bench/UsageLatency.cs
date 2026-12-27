using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuickMenu;

internal static class UsageLatency {
    internal static int delay,writes;
    internal static ManualResetEvent gate=null;
    internal static void Write(){
        Interlocked.Increment(ref writes);
        if(gate!=null && !gate.WaitOne(3000))throw new Exception("UI blocked");
        if(delay>0)Thread.Sleep(delay);
    }
    internal static void Drain() {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(delegate {frame.Continue=false;}));
        Dispatcher.PushFrame(frame);
    }
    [STAThread]
    static void Main(string[] args) {
        int count=Int32.Parse(args[0]);
        if(count<8 || count>500)throw new Exception("Invalid count");
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        var folder=Path.Combine(Path.GetTempPath(),"qm-usage-data-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        AppData.UseTestFolder(folder);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
#if BASELINE
        const string name="preview-usage-view.txt";
#else
        const string name="usage-view.txt";
#endif
        var file=Path.Combine(folder,name);
        var menu=new Palette(true);
        try {
            menu.InitUsage();
            Console.WriteLine("delay_ms,clicks_per_burst,iterations,click_p50_ms,click_p95_ms,durable_p50_ms,durable_p95_ms,writes");
            foreach(int ms in new[]{0,8,40}){
                delay=ms;menu.Trials(count,1,file);
                menu.Trials(Math.Max(8,count/2),6,file);
            }
            delay=0;
            menu.CheckWidget(file);
            menu.CheckFailure(file);
            delay=40;
            menu.CheckExit(file);
            menu=null;
            Drain();
        }finally {
            if(menu!=null)menu.Quit();
            app.Shutdown();
            if(File.Exists(file))File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
namespace QuickMenu {
    internal partial class Palette {
        internal void InitUsage(){
            if(!testing || !AppData.Isolated || Registered || IsVisible)throw new Exception("Isolation");
            BenchPrepare();BenchMeters();
#if BASELINE
            LoadUsageView(true);
#else
            LoadUsageView(false);
#endif
            UsageLatency.Drain();
        }
        void Burst(int count){
            for(int i=0;i<count;i++){
                bool prior=totalUsage;
                ToggleUsageView();
                if(totalUsage==prior || shareTitle.Text!=(totalUsage?"RAM total":"Share of RAM in use"))
                    throw new Exception("Missing immediate view "+shareTitle.Text);
            }
            BenchLayout();
        }
        void WaitForWrite(){
            UsageLatency.Drain();
#if !BASELINE
            var clock=Stopwatch.StartNew();
            while(usageSave!=null) {
                if(clock.ElapsedMilliseconds>3000)throw new Exception("Timeout");
                if(!usageSave.Wait(3000))throw new Exception("Write timeout");
                UsageLatency.Drain();
            }
#endif
        }
        void AssertFile(string file){
            if(File.ReadAllText(file)!=(totalUsage?"1":"0")+Environment.NewLine)
                throw new Exception("Stale value");
        }
        internal void Trials(int count,int clicks,string file){
            var fast=new double[count];var saved=new double[count];
            for(int i=-2;i<count;i++){
                if(i==0)UsageLatency.writes=0;
                long t=Stopwatch.GetTimestamp();
                Burst(clicks);
                long mid=Stopwatch.GetTimestamp();
                WaitForWrite();
                long finish=Stopwatch.GetTimestamp();
                AssertFile(file);
                if(usageWriteFailed)throw new Exception("Spurious failure");
                if(i>=0){
                    fast[i]=(mid-t)*1000.0/Stopwatch.Frequency;
                    saved[i]=(finish-t)*1000.0/Stopwatch.Frequency;
                }
            }
            Array.Sort(fast);Array.Sort(saved);
            int m=(count-1)/2,p=(int)Math.Ceiling(.95*count)-1;
            Console.WriteLine("{0},{1},{2},{3:F4},{4:F4},{5:F4},{6:F4},{7}",UsageLatency.delay,clicks,count,fast[m],fast[p],saved[m],saved[p],UsageLatency.writes);
        }
        internal void CheckWidget(string file){
            widget=new Palette(true,Compact.Metrics,this);
            widget.BenchPrepare();widget.recent=recent;widget.Home();widget.BenchLayout();
#if !BASELINE
            using(var held=UsageLatency.gate=new ManualResetEvent(false)){
                try {
                    bool dispatched=false;
                    widget.ToggleUsageView();
                    Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate{dispatched=true;}));
                    UsageLatency.Drain();
                    if(!dispatched || usageSave==null || usageSave.IsCompleted ||
                       widget.shareTitle.Text!=shareTitle.Text || widget.shareTitle.Text!="RAM total")
                        throw new Exception("Pending update blocks dispatcher or loses widget state");
                    Burst(1);
                } finally {held.Set();WaitForWrite();UsageLatency.gate=null;}
            }
#else
            widget.ToggleUsageView();Burst(1);
#endif
            AssertFile(file);
        }
        internal void CheckFailure(string file){
            string prior=File.ReadAllText(file);
            File.WriteAllText(file,"external");
            Burst(1);WaitForWrite();
            if(File.ReadAllText(file)!="external" || !usageWriteFailed || otherLabel.Text!="View not saved" || widget.otherLabel.Text!="View not saved")
                throw new Exception("Conflict handling");
            File.WriteAllText(file,prior);
            Burst(1);WaitForWrite();AssertFile(file);
            if(usageWriteFailed || otherLabel.Text=="View not saved" || widget.otherLabel.Text=="View not saved")throw new Exception("Retry");
        }
        internal void CheckExit(string file){
            Burst(2);Home();BenchLayout();WaitForWrite();AssertFile(file);
            if(shareTitle.Text!=(totalUsage?"RAM total":"Share of RAM in use"))throw new Exception("Reopen");
            Burst(2);Quit();AssertFile(file);
#if BASELINE
            if(LayoutStore.ReadTotal(true)!=totalUsage)throw new Exception("Preview reload");
#else
            if(LayoutStore.ReadTotal(false)!=totalUsage)throw new Exception("Owner reload");
#endif
        }
    }
}


