// Build alongside the production sources and bench/RenderBench.cs, /main:SharePaint.
// The hidden fixture never starts the product, registers a shortcut or reads a profile.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using QuickMenu;

internal static class SharePaint {
    [STAThread]
    static int Main() {
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        string dir=Path.Combine(Path.GetTempPath(),"QuickMenu-share-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try {
            AppData.UseTestFolder(dir);
            AppDomain.MonitoringIsEnabled=true;
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var p=new Palette(true);
            try {
                p.BenchPrepare();
                p.BenchMeters();
                p.CheckContributors();
                Console.WriteLine("scenario,rows,iterations,p50_us,p95_us,allocated_B_op");
                foreach(int n in new[]{150,400,10000}) {
                    p.MeasureShare(n,false);
                    p.MeasureShare(n,true);
                }
                p.MeasureShare(10000,false,true);
                p.MeasureShare(10000,true,true);
                if(p.IsVisible || p.Registered || Directory.GetFileSystemEntries(dir).Length>0)
                    throw new Exception("Fixture escaped isolation");
            } finally {p.Quit();app.Shutdown();}
        } finally {Directory.Delete(dir);}
        return 0;
    }
}

namespace QuickMenu {
    internal partial class Palette {
        Sample ShareFixture(int n,bool ascending=false) {
            var s=new Sample{Load=new[]{24d,46d,32d},RamTotal=32000000000L,RamUsed=14720000000L,
                Engine="3D",GpuShares=true};
            foreach(var c in shown)s.Row(c.ToString().ToLowerInvariant()).Share=new[]{2d,3d,4d};
            int count=n-shown.Count;
            for(int i=0;i<count;i++){
                // At most 96 visible contributors plus many subthreshold rows at scale.
                double v=(i*37%count)<96?.1+(i%17)*.05:.001;
                // Worst insertion pattern with a valid share budget: 600 strictly
                // increasing eligible RAM shares (about 72%), then inactive rows.
                if(ascending)v=i<600?.1+i/15000d:0;
                s.Row("Renderer "+i).Share=new[]{v,v,v};
            }
            return s;
        }
        internal void CheckContributors(){
            var r=new Random(34811);
            int allRunning=displayedClients;
            for(int i=0;i<96;i++){
                // A shown but closed pin must not exclude an observed process.
                displayedClients=i%4==0?allRunning&~(1<<(int)Client.ChatGPT):allRunning;
                var s=ShareFixture(4+r.Next(0,480));
                selectedMetric=i%3;totalUsage=i%2==0;
                foreach(var app in s.Apps.Values)app.Share[selectedMetric]=r.Next(0,11)*.1;
                s.Row("chatgpt").Share[selectedMetric]=5;
                s.Row(@"C:\Tools\Sample Host.exe").Share[selectedMetric]=3;
                s.Row("ignore").Share[selectedMetric]=double.NaN;
                s.Row("pending").Share[selectedMetric]=-1;
                if(i%13==0)s.Load[selectedMetric]=0;
                if(i%19==0)s.Load[selectedMetric]=-1;
                if(i%7==0)s.GpuShares=false;
                if(i%5==0){
                    s.Apps.Clear();
                    for(int j=0;j<(i%9);j++)s.Row("Tie "+j).Share[selectedMetric]=.1;
                }
                recent=s;PaintSample();
                string expected="Windows, apps off this page and unattributed use"+(selectedMetric==1?", including shared memory":"");
                var k=selectedMetric;
                if(s.Load[k]>0 && (k!=2 || s.GpuShares)){
                    var omit=new HashSet<string>(shown.Where(c=>(displayedClients&(1<<(int)c))!=0)
                        .Select(c=>c.ToString()),StringComparer.OrdinalIgnoreCase);
                    var best=s.Apps.Values.Where(a=>!omit.Contains(a.Name) && a.Share[k]>=.1)
                              .OrderByDescending(a=>a.Share[k]).Take(4).Select(a=>
                              (System.IO.Path.IsPathRooted(a.Name)?Catalog.Display(a.Name):a.Name)+"   "+
                              PercentPart(a.Share[k]*(totalUsage?s.Load[k]/100:1))).ToArray();
                    if(best.Length>0)expected+="\n\nLargest measured contributors\n"+String.Join("\n",best);
                }
                if(expected!=otherLabel.ToolTip.ToString() || expected!=segments[shown.Count].ToolTip.ToString() ||
                    !AutomationProperties.GetItemStatus(usageView).StartsWith(shareTitle.Text+", "+otherLabel.Text))
                    throw new Exception("Contributor ranking or accessibility mismatch "+i);
            }
            displayedClients=allRunning;
        }
        internal void MeasureShare(int n,bool layout,bool ascending=false){
            const int count=160;
            recent=ShareFixture(n,ascending);
            selectedMetric=1;totalUsage=false;
            var first=recent.Row("ChatGPT");
            var times=new double[count];
            Action<int> update=i=>{
                first.Share[1]=3+i%5;
                recent.Load[1]=42+i%5;
                PaintSample();
                if(layout)BenchLayout();
            };
            for(int i=0;i<20;i++)update(i);
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            long before=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            for(int i=0;i<count;i++){
                long start=Stopwatch.GetTimestamp();update(i);
                times[i]=(Stopwatch.GetTimestamp()-start)*1e6/Stopwatch.Frequency;
            }
            long bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-before;
            Array.Sort(times);
            Console.WriteLine("{0},{1},{2},{3:F3},{4:F3},{5}",(layout?"paint_layout":"paint")+(ascending?"_ascending":""),n,count,times[count/2-1],
                times[(int)Math.Ceiling(.95*count)-1],bytes/count);
        }
    }
}
