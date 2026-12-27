// Build with the production .cs files, .NET Framework x64, /optimize+ /main:RenderBench.
// Measures offscreen WPF work. No tray entry point, input, live desktop presentation or FPS.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickMenu;

internal static class RenderBench {
    static readonly AppDomain Domain=AppDomain.CurrentDomain;

    static void Drain() {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(delegate {frame.Continue=false;}));
        Dispatcher.PushFrame(frame);
    }
    static long Retained() {
        Drain();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Drain();
        return GC.GetTotalMemory(true);
    }
    static void Measure(string name,int count,Action op,bool first=false) {
        if(!first)for(int i=0;i<3;i++){op();Drain();}
        var times=new double[count];
        long before=first?GC.GetTotalMemory(false):Retained();
        int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
        long allocated=0;
        for(int i=0;i<count;i++) {
            long start=Domain.MonitoringTotalAllocatedMemorySize;
            long stamp=Stopwatch.GetTimestamp();
            op();
            times[i]=(Stopwatch.GetTimestamp()-stamp)*1000.0/Stopwatch.Frequency;
            allocated+=Domain.MonitoringTotalAllocatedMemorySize-start;
            // Flush deferred WPF work separately. Timing and allocation are synchronous costs only.
            Drain();
        }
        g0=GC.CollectionCount(0)-g0;g1=GC.CollectionCount(1)-g1;g2=GC.CollectionCount(2)-g2;
        long after=Retained();
        Array.Sort(times);
        Console.WriteLine("{0},{1},{2:F5},{3:F5},{4},{5},{6},{7},{8},{9}",
            name,count,times[(count-1)/2],times[(int)Math.Ceiling(.95*count)-1],
            allocated/count,g0,g1,g2,before,after);
    }

    [STAThread]
    public static int Main(string[] args) {
        int n=24;
        if(args.Length>1 || (args.Length==1 && (!int.TryParse(args[0],out n)||n<8||n>120)))return 2;
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        string temp=Path.Combine(Path.GetTempPath(),"QuickMenuRender-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        Application app=null;
        Palette menu=null;
        try {
            AppData.UseTestFolder(temp);
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            AppDomain.MonitoringIsEnabled=true;
            Console.WriteLine("metric,count,p50_ms,p95_ms,alloc_bytes_per_op,gen0,gen1,gen2,heap_before_bytes,heap_after_bytes");
            Measure("first_wpf_layout",1,delegate {
                app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                menu=new Palette(true);
                menu.BenchPrepare();
                menu.BenchHome();
            },true);
            Measure("home_layout",n,menu.BenchHome);
            Measure("settings_home_roundtrip",n,menu.BenchRoundtrip);
            menu.BenchMeters();
            Measure("changed_sample_layout",n*4,menu.BenchUpdate);
            Measure("unchanged_sample_layout",n*4,menu.BenchSame);
            Measure("changed_sample_raster",n,menu.BenchRaster);
            Measure("meters_home_cycle",n,delegate {menu.BenchHome();menu.BenchMeters();});
            if(menu.IsVisible || menu.Registered || Directory.GetFileSystemEntries(temp).Length!=0)
                throw new InvalidOperationException("Offscreen isolation invariant failed");
            return 0;
        } catch(Exception e) {
            Console.Error.WriteLine("RenderBench failed: "+e.GetType().Name+" "+e.Message);
            return 1;
        } finally {
            if(menu!=null)menu.Quit();
            if(app!=null)app.Shutdown();
            Directory.Delete(temp);
        }
    }
}

namespace QuickMenu {
    internal partial class Palette {
        FrameworkElement benchVisual;
        int benchStep;
        internal void BenchPrepare() {
            if(!testing || !AppData.Isolated || IsVisible || registered)throw new InvalidOperationException();
            example=true;pinned=true;
            lightMode=false;systemAccent=Color.FromRgb(244,153,209);styleIndex=SystemStyle;
            benchVisual=(FrameworkElement)Content;
            benchVisual.Width=Width;
        }
        void BenchLayout() {
            benchVisual.Measure(new Size(Width,double.PositiveInfinity));
            benchVisual.Arrange(new Rect(0,0,Width,benchVisual.DesiredSize.Height));
            benchVisual.UpdateLayout();
            if(benchVisual.ActualHeight<100 || benchVisual.ActualHeight>1400 || IsVisible || registered)
                throw new InvalidOperationException("Invalid layout");
        }
        internal void BenchHome() {
            category=Category.System;
            sections.Add(Category.QuickActions);
            Home();BenchLayout();
            if(faders.Count!=1 || bank==null || onPreferences)throw new InvalidOperationException("Home not ready");
        }
        internal void BenchRoundtrip() {
            Settings();BenchLayout();
            if(!onPreferences)throw new InvalidOperationException("Settings not ready");
            BenchHome();
        }
        internal void BenchMeters() {
            // Seed the icon cache to use built-in vector fallbacks, avoiding local app discovery.
            var cache=(Dictionary<Client,BitmapSource>)typeof(Launcher)
                .GetField("pictures",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            foreach(Client c in Catalog.Order)cache[c]=null;
            category=Category.Performance;
            sections.Add(Category.Shortcuts);
            recent=new Sample {Load=new[]{24d,46d,32d},RamTotal=32000000000L,RamUsed=14720000000L,
                Engine="3D",GpuShares=true};
            foreach(Client c in Catalog.Order)
                recent.Row(c.ToString()).Share=new[]{2d+(int)c,4d+(int)c,6d+(int)c};
            for(int i=0;i<96;i++)recent.Row("App"+i).Share=new[]{.1+i%7*.1,.1+i%6*.1,.1+i%4*.1};
            selectedMetric=1;
            Home();BenchLayout();
            if(gauges==null || gauges.Length!=3 || fpsTile!=null || appShares.Count!=4 ||
                gauges[1].Number.Text!="46%")throw new InvalidOperationException("Meters not ready");
        }
        internal void BenchSame() {
            PaintSample();BenchLayout();
        }
        internal void BenchUpdate() {
            int delta=++benchStep%7;
            recent.Load[0]=24+delta;recent.Load[1]=46+delta;recent.Load[2]=32+delta;
            recent.RamUsed=(long)(recent.RamTotal*recent.Load[1]/100);
            recent.Row("ChatGPT").Share[1]=5+delta;
            BenchSame();
            if(gauges[1].Number.Text!=(46+delta)+"%" || appShares[Client.ChatGPT].Text!=(5+delta)+"%")
                throw new InvalidOperationException("Stale sample");
        }
        internal void BenchRaster() {
            BenchUpdate();
            var bitmap=new RenderTargetBitmap((int)Width,(int)Math.Ceiling(benchVisual.ActualHeight),96,96,PixelFormats.Pbgra32);
            bitmap.Render(benchVisual);
        }
    }
}
