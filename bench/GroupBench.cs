// Compile alongside the production C# sources. No visible window or system actions. More checks local tool availability.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickMenu;

internal static class GroupBench {
    static void Drain() {
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(delegate {frame.Continue=false;}));
        Dispatcher.PushFrame(frame);
    }
    [STAThread]
    public static void Main() {
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        var temp=Path.Combine(Path.GetTempPath(),"QuickMenuGroup-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        AppData.UseTestFolder(temp);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        AppDomain.MonitoringIsEnabled=true;
        var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var menu=new Palette(true);
        try {
            foreach(bool expanded in new[]{false,true}) {
                menu.GroupSetup(expanded);Drain();
                int count=64;
                var times=new double[count];long bytes=0;
                for(int i=-4;i<count;i++) {
                    long start=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                    long stamp=Stopwatch.GetTimestamp();
                    menu.GroupStep((i&1)==0);
                    double elapsed=(Stopwatch.GetTimestamp()-stamp)*1000.0/Stopwatch.Frequency;
                    if(i>=0) {
                        times[i]=elapsed;
                        bytes+=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-start;
                    }
                    Drain();
                    if(i==0 || i==1)menu.CheckGroupRaster();
                }
                menu.CheckAllMoves();
                Array.Sort(times);
                Console.WriteLine("{0},{1},{2:F4},{3:F4},{4:F4},{5}",expanded?"four_more":"two",count,
                    times[31],times[60],times[63],bytes/count);
            }
            if(menu.IsVisible || menu.Registered || Directory.GetFileSystemEntries(temp).Length!=0)
                throw new InvalidOperationException("Isolation failed");
        } finally {menu.Quit();app.Shutdown();Directory.Delete(temp);}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        FrameworkElement groupRoot;
        internal void GroupSetup(bool expanded) {
            if(!testing || !AppData.Isolated || IsVisible || registered)throw new InvalidOperationException();
            example=true;pinned=true;
            lightMode=false;systemAccent=Color.FromRgb(244,153,209);styleIndex=SystemStyle;
            groupRoot=(FrameworkElement)Content;
            groupRoot.Width=Width;
            groupOrder.Clear();
            category=Category.System;
            sections.Add(Category.QuickActions);
            moreOpen=expanded;
            if(expanded) {
                var cache=(Dictionary<Client,BitmapSource>)typeof(Launcher)
                    .GetField("pictures",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                foreach(Client c in Catalog.Order)cache[c]=null;
                sections.Add(Category.Performance);sections.Add(Category.Shortcuts);
                recent=new Sample {Load=new[]{24d,46d,32d},RamTotal=32000000000L,RamUsed=14720000000L,
                    Engine="3D",GpuShares=true};
                foreach(Client c in Catalog.Order)recent.Row(c.ToString()).Share=new[]{2d+(int)c,4d+(int)c,6d+(int)c};
                for(int i=0;i<150;i++)recent.Row("App"+i).Share=new[]{.1+i%7*.1,.1+i%6*.1,.1+i%4*.1};
                selectedMetric=1;
            }
            Home();GroupLayout();
            if(visibleGroups.Count!=sections.Count || !groupViews.ContainsKey(HomeGroup.Sound))
                throw new Exception("Invalid fixture");
        }
        void GroupLayout() {
            groupRoot.Measure(new Size(Width,double.PositiveInfinity));
            groupRoot.Arrange(new Rect(0,0,Width,groupRoot.DesiredSize.Height));
            groupRoot.UpdateLayout();
        }
        internal void GroupStep(bool up) {
            if(!MoveGroup(up?HomeGroup.Actions:HomeGroup.Sound,up?HomeGroup.Sound:HomeGroup.Actions))
                throw new Exception("Move failed");
            GroupLayout();
            if(visibleGroups[0]!=(up?HomeGroup.Actions:HomeGroup.Sound) ||
               groupViews[visibleGroups[0]].TranslatePoint(new Point(),body).Y>=
               groupViews[visibleGroups[1]].TranslatePoint(new Point(),body).Y ||
               faders.Count!=1 || bank==null)throw new Exception("Stale controls");
        }
        internal void CheckAllMoves() {
            var groups=visibleGroups.ToArray();
            // Include non-adjacent moves, both directions, and a hidden slot.
            groupOrder.Insert(1,HomeGroup.Screenshot);
            foreach(var source in groups)foreach(var target in groups) {
                if(source==target)continue;
                if(!MoveGroup(source,target))throw new Exception("Move rejected");
                GroupLayout();CheckGroupRaster();
                if(!groupOrder.Contains(HomeGroup.Screenshot))throw new Exception("Hidden slot lost");
            }
            if(sections.Count==2) {
                Home("Transient status");GroupLayout();
                var old=groupViews[HomeGroup.Actions];
                if(!MoveGroup(HomeGroup.Actions,HomeGroup.Sound) || groupViews[HomeGroup.Actions]==old)
                    throw new Exception("Notice not dismissed");
                ToggleSectionPicker();
                if(!PickingSection || !MoveGroup(HomeGroup.Sound,HomeGroup.Actions) || PickingSection)
                    throw new Exception("Picker not dismissed");
            }
            if(sections.Count==4) {
                addedPanels.Add(PanelKind.Display);
                Home();GroupLayout();
                if(!MoveGroup(HomeGroup.Actions,HomeGroup.Display))throw new Exception("Mixed group move rejected");
                GroupLayout();CheckGroupRaster();
            }
        }
        byte[] GroupPixels() {
            int w=(int)Width,h=(int)Math.Ceiling(groupRoot.ActualHeight);
            var b=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            b.Render(groupRoot);var data=new byte[w*h*4];b.CopyPixels(data,4*w,0);return data;
        }
        internal void CheckGroupRaster() {
            var pixels=GroupPixels();
            SaveLayout();
            var order=visibleGroups.ToArray();
            Home();GroupLayout();
            if(!order.SequenceEqual(visibleGroups) || !pixels.SequenceEqual(GroupPixels()))
                throw new Exception("Raster or order differs after full rebuild");
        }
    }
}
