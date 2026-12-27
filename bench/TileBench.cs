// Exercise the production tile reorder path with hidden WPF layout and simulated
// data. No visible window, live app launch, shortcut registration or preference writes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickMenu;

internal static class TileBench {
    static void Drain(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    [STAThread]
    static void Main(){
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        string folder=Path.Combine(Path.GetTempPath(),"QuickMenu-tiles-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        AppData.UseTestFolder(folder);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        AppDomain.MonitoringIsEnabled=true;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        Console.WriteLine("scenario,iterations,p50_us,p95_us,allocated_B_op");
        try {
#if FALLBACK
            const int count=112;
            var scenarios=new[]{"cross_grid"};
#else
            const int count=48;
            var scenarios=new[]{"main","drawer","four_max","cross_grid"};
#endif
            foreach(string scenario in scenarios){
                var p=new Palette(true);
                try {
                    p.TileSetup(scenario);Drain();
                    var times=new double[count];long bytes=0;
                    for(int i=-6;i<count;i++){
                        long before=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                        long start=Stopwatch.GetTimestamp();
                        p.TileStep((i&1)==0);
                        double us=(Stopwatch.GetTimestamp()-start)*1e6/Stopwatch.Frequency;
                        if(i>=0){times[i]=us;bytes+=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-before;}
                        Drain();
                        if(i==0 || i==1)p.CheckTilePixels(i==0);
                    }
                    p.CheckTileActions();
                    if(p.IsVisible || p.Registered || Directory.GetFileSystemEntries(folder).Length!=0)
                        throw new Exception("Fixture escaped isolation");
                    Array.Sort(times);
                    Console.WriteLine("{0},{1},{2:F3},{3:F3},{4}",scenario,count,times[count/2-1],
                        times[(int)Math.Ceiling(.95*count)-1],bytes/count);
                }finally{p.Quit();}
            }
        }finally{app.Shutdown();Directory.Delete(folder);}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        FrameworkElement tileRoot;
        int itemId,forwardId,backId;
        int[] expectedTiles;
        internal void TileSetup(string scenario){
            if(!testing || !AppData.Isolated || IsVisible || registered)throw new Exception("Fixture requires isolated mode");
            example=true;pinned=true;
            lightMode=false;systemAccent=Color.FromRgb(244,153,209);styleIndex=SystemStyle;
            tileRoot=(FrameworkElement)Content;tileRoot.Width=Width;
            // Keep local installation probes out of both builds.
            actionStore.Hidden.Add(LauncherId(Destination.Keyboard));
            actionStore.Hidden.Add(LauncherId(Destination.PushFPS));
            bool maximum=scenario=="four_max";
            moreOpen=maximum || scenario=="drawer";
            if(maximum){
                var cache=(Dictionary<Client,BitmapSource>)typeof(Launcher)
                    .GetField("pictures",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                foreach(Client c in Catalog.Order)cache[c]=null;
                sections.Add(Category.Performance);sections.Add(Category.Shortcuts);
                recent=new Sample{Load=new[]{24d,46d,32d},RamTotal=32000000000L,RamUsed=14720000000L};
                for(int i=0;i<20;i++)actionStore.Items.Add(new CustomAction{
                    Id=actionStore.NextId++,Title="Fixture "+i,Target="https://example.org/"+i});
            }
            Home();TileLayout();
            expectedTiles=(moreOpen?MoreIds():MainIds(slots.Length-1,pinnedShortcuts)).Where(TileVisible).ToArray();
            itemId=expectedTiles[0];backId=expectedTiles[1];
            forwardId=expectedTiles[moreOpen || scenario=="cross_grid"?expectedTiles.Length-1:3];
            if(!orderTiles.ContainsKey(itemId) || !orderTiles.ContainsKey(forwardId) || bank==null ||
                maximum && expectedTiles.Length!=28)throw new Exception("Incorrect fixture");
        }
        void TileLayout(){
            tileRoot.Measure(new Size(Width,double.PositiveInfinity));
            tileRoot.Arrange(new Rect(0,0,Width,tileRoot.DesiredSize.Height));tileRoot.UpdateLayout();
        }
        internal void TileStep(bool forward){
            if(!MoveAction(itemId,forward?forwardId:backId))throw new Exception("Rejected move");
            TileLayout();
        }
        byte[] TilePixels(){
            int w=(int)Width,h=(int)Math.Ceiling(tileRoot.ActualHeight);
            var frame=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            frame.Render(tileRoot);var data=new byte[w*h*4];frame.CopyPixels(data,4*w,0);return data;
        }
        string[] TileOrder(){
            var order=moreOpen?moreOrder:actionOrder;
            var ids=order.Where(x=>SameActionRow(itemId,x)).ToArray();
            var grids=ids.Select(x=>(Grid)orderTiles[x].Parent).Distinct().ToArray();
            if(!grids.SelectMany(g=>g.Children.OfType<Button>()).Where(x=>x!=managementTile)
                .SequenceEqual(ids.Select(x=>orderTiles[x])))throw new Exception("Tab/automation order");
            return ids.Select(x=>AutomationProperties.GetName(orderTiles[x])+"|"+orderTiles[x].IsEnabled).ToArray();
        }
        internal void CheckTilePixels(bool forward){
            var expected=expectedTiles.ToList();
            if(forward){
                int at=expected.IndexOf(forwardId);
                expected.Remove(itemId);expected.Insert(at,itemId);
            }
            if(!(moreOpen?moreOrder:actionOrder).Where(x=>SameActionRow(itemId,x)).SequenceEqual(expected))
                throw new Exception("Wrong logical order");
            if(moreOpen && ((Grid)managementTile.Parent).Children.Cast<UIElement>().Last()!=managementTile)
                throw new Exception("Lost management button position");
            var order=TileOrder();var frame=TilePixels();
            SaveLayout();Home();TileLayout();
            if(!order.SequenceEqual(TileOrder()) || !frame.SequenceEqual(TilePixels()))
                throw new Exception("Reorder and full rebuild differ");
        }
        internal void CheckTileActions(){
            if(!(moreOpen?moreOrder:actionOrder).Where(x=>SameActionRow(itemId,x)).SequenceEqual(expectedTiles))
                throw new Exception("Round trip changed order");
            if(moreOpen){
                // When the main row is empty the first More row has no top margin.
                for(int k=0;k<6;k++)actionStore.Hidden.Add(k);
                Home();TileLayout();
                TileStep(true);CheckTilePixels(true);
                TileStep(false);CheckTilePixels(false);
                TileStep(true);
                var pin=(MenuItem)orderTiles[itemId].ContextMenu.Items[0];
                pin.Command.Execute(null);
                if(IsMoreAction(itemId) || !orderTiles.ContainsKey(itemId))throw new Exception("Lost pin command");
                if(!MoveAction(itemId,backId) || !IsMoreAction(itemId))throw new Exception("Broken transfer");
                return;
            }
            // Only toggle the synthetic screenshot options, never capture.
            int shot=TileId(PanelKind.Screenshot);
            MoveAction(shot,itemId);
            orderTiles[shot].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(openPicker!=PanelKind.Screenshot)throw new Exception("Lost picker command");
            int page=version;
            if(!MoveAction(shot,itemId) || version==page || openPicker!=PanelKind.Screenshot)
                throw new Exception("Picker fallback");
            HidePicker();ToggleSectionPicker();
            if(!PickingSection || !MoveAction(shot,itemId) || PickingSection)throw new Exception("Section picker fallback");
            Home("Transient");page=version;
            if(!MoveAction(shot,itemId) || version==page)throw new Exception("Notice fallback");
            error="Transient";Home();page=version;
            if(!MoveAction(shot,itemId) || version==page)throw new Exception("Error fallback");
            OpenActionManager();page=version;
            if(!MoveAction(shot,itemId) || version==page || !managingActions)throw new Exception("Manager fallback");
        }
    }
}
