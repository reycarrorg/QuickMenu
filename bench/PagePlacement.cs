// Exercise production page measurement before any deferred size correction.
// A hidden test palette lays out real WPF controls on simulated screen rectangles.
// No Show, Activate, device action, registration or change to Windows DPI.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickMenu;
using Rectangle=System.Drawing.Rectangle;

internal static class PagePlacement {
    internal static int Cases,Outside,Stale,Scroll;
    [STAThread] public static int Main(string[] args) {
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        AppData.UseTestFolder(args[0]);
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        try {
            Console.WriteLine("screen,scale,parked,page,measured_dip,actual_dip,scroll_dip,top_px,bottom_px,margin_px,elapsed_ms");
            foreach(var area in new[]{new Rectangle(0,0,3440,1392),new Rectangle(-812,1440,5120,1440),
                new Rectangle(-1366,-720,1366,720),new Rectangle(32,40,1920,1020)})
            foreach(double scale in new[]{1d,1.25,1.5,1.75,2d})foreach(bool parked in new[]{false,true}){
                var m=new Palette(true);
                try {m.RunSeamCases(area,scale,parked);}finally{m.Quit();}
            }
            Console.Error.WriteLine("{0} pages, {1} scrollable, {2} stale measurements, {3} edge violations",
                Cases,Scroll,Stale,Outside);
            if(Scroll==0 || Cases!=320)throw new Exception("Incomplete coverage");
            if(args[1]=="0" && (Stale!=0 || Outside!=0))throw new Exception("Unsafe first placement");
            return 0;
        } catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {app.Shutdown();}
    }
}
namespace QuickMenu {
    internal partial class Palette {
        internal void RunSeamCases(Rectangle area,double scale,bool saved) {
            if(!AppData.Isolated || IsVisible || !testing || registered)throw new Exception("Test isolation");
            ShowActivated=false;
            example=true;pinned=true;
            var cache=(Dictionary<Client,BitmapSource>)typeof(Launcher)
                .GetField("pictures",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            foreach(Client c in Catalog.Order)cache[c]=null;
            recent=new Sample{Load=new[]{10d,40d,13d},RamTotal=32000000000L,RamUsed=12800000000L,
                Engine="3D",GpuShares=true};
            anchor=new System.Drawing.Point(area.Right-25,area.Bottom-5);
            if(saved)parked=anchor;
            Action<string,Action> page=(name,build)=>{
                long start=Stopwatch.GetTimestamp();
                build();
                var fit=MeasurePlacement(area,new Matrix(scale,0,0,scale,0,0));
                var first=surface.DesiredSize.Height;
                double x=fit.X,y=fit.Y;
                var root=(FrameworkElement)Content;
                root.Width=Width;
                Action layout=delegate{
                    root.InvalidateMeasure();
                    root.Measure(new Size(Width,double.PositiveInfinity));
                    root.Arrange(new Rect(0,0,Width,root.DesiredSize.Height));
                    root.UpdateLayout();
                    Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
                    root.UpdateLayout();
                };
                layout();
                double took=(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
                double bottom=y+Math.Ceiling(root.ActualHeight*scale);
                double right=x+Math.Ceiling(root.ActualWidth*scale);
                double margin=Math.Min(Math.Min(area.Bottom-bottom,area.Right-right),Math.Min(x-area.Left,y-area.Top));
                if(IsVisible || registered || root.ActualHeight<100 || (saved && parked!=anchor))
                    throw new Exception("Isolation or geometry failure");
                if(margin<10)PagePlacement.Outside++;
                if(Math.Abs(first-root.ActualHeight)>.1)PagePlacement.Stale++;
                if(viewport.ScrollableHeight>0)PagePlacement.Scroll++;
                PagePlacement.Cases++;
                Console.WriteLine("{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10:F3}",area.Width,scale,saved,name,
                    first,root.ActualHeight,viewport.ScrollableHeight,y,bottom,margin,took);
                if(viewport.ScrollableWidth>0 || viewport.ScrollableHeight+.1<Math.Max(0,body.ActualHeight-viewport.ViewportHeight))
                    throw new Exception("Insufficient scroll range "+name);
                viewport.ScrollToEnd();layout();
                var footer=(FrameworkElement)body.Children[body.Children.Count-1];
                if(footer.TranslatePoint(new Point(0,footer.ActualHeight),viewport).Y>viewport.ActualHeight+1)
                    throw new Exception("Footer unreachable "+name);
                viewport.ScrollToTop();layout();
                if(Math.Abs(body.TranslatePoint(new Point(),viewport).Y)>1)
                    throw new Exception("Header unreachable "+name);
            };
            category=Category.System;sections.Add(Category.QuickActions);
            page("Home",()=>Home());
            page("Preferences",Settings);
            page("Back",()=>Home());
            page("Reopen",Settings);
            sections.Add(Category.Performance);sections.Add(Category.Shortcuts);
            moreOpen=true;inlineMixer=true;
            page("All",()=>Home());
            foreach(PanelKind k in new[]{PanelKind.Display,PanelKind.Screenshot,PanelKind.Mic})
                page("Add"+k,()=>{if(!AppendAction(k))throw new Exception("Expansion rejected");});
        }
    }
}

