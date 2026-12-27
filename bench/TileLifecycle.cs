// Hidden STA harness. No activation, real input, live endpoint, tray, clipboard or real profile.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickMenu;

internal static class TileLifecycle {
    [STAThread]
    static int Main(string[] args) {
        if(args.Length!=2 || (args[0]!="write" && args[0]!="read") ||
           !Path.GetFileName(args[1]).StartsWith("tile-check-") ||
           !File.Exists(Path.Combine(args[1],"TileLifecycle.exe")))return 2;
        AppData.UseTestFolder(args[1]);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var menu=new Palette(true);
        try {menu.TileLifecycleRun(args[0]=="read");return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {menu.Quit();app.Shutdown();}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        int checks,offscreen;
        void Check(bool ok,string msg){
            if(!ok)throw new InvalidOperationException(msg);
            checks++;
        }
        void LayoutPass(){
            var root=(FrameworkElement)Content;
            for(int i=0;i<2;i++){
                root.Measure(new Size(Width,double.PositiveInfinity));
                root.Arrange(new Rect(0,0,Width,root.DesiredSize.Height));
                root.UpdateLayout();
                var frame=new DispatcherFrame();
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{frame.Continue=false;}));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            Check(!IsVisible && !IsActive && !Registered && AppData.Isolated && testing && ExampleMode,"Isolation");
            Check(dragLayer.ActualHeight>0 && viewport.ScrollableHeight>0,"Scroll fixture missing");
        }
        void SetDevice(InputDevice value) {
            // This only changes the test thread's local WPF InputManager.
            typeof(InputManager).GetProperty("MostRecentInputDevice").SetValue(InputManager.Current,value,null);
            Check(InputManager.Current.MostRecentInputDevice==value,"Input model");
        }
        void CheckClock() {
            Check(inactivity.IsRunning!=pinned && dotTick.IsEnabled!=pinned && dismissTimer.IsEnabled!=pinned,"Timer state");
            if(!pinned)Check(limitMs==IdleMs && ElapsedIdleMs<1500 && !motionQuiet.IsRunning,"Stale timer");
        }
        int[] Order(bool extra){
            IEnumerable<int> list=extra?moreOrder:actionOrder;
            if(!list.Any())list=extra?MoreIds():MainIds(slots.Length-1,pinnedShortcuts);
            return list.Where(id=>orderTiles.ContainsKey(id)&&IsMoreAction(id)==extra).ToArray();
        }
        void CheckOrder(int[] expected,bool extra){
            Check(Order(extra).SequenceEqual(expected),"logical order");
            var grids=expected.Select(id=>(Grid)orderTiles[id].Parent).Distinct().ToArray();
            Check(grids.SelectMany(g=>g.Children.OfType<Button>()).Where(t=>t!=managementTile)
                .SequenceEqual(expected.Select(id=>orderTiles[id])),"tab order");
            Point previous=new Point(-1,-10000);
            foreach(int id in expected){
                var b=DragBounds(orderTiles[id]);
                Check(b.Top>previous.Y || (b.Top==previous.Y && b.Left>previous.X),"physical order");
                previous=b.TopLeft;
            }
            CheckClock();
        }
        void Step(int id,int by,bool crossing){
            SetDevice(Keyboard.PrimaryDevice);
            bool extra=IsMoreAction(id);
            var ids=Order(extra).ToList();
            int i=ids.IndexOf(id)+by;
            ids.Remove(id);ids.Insert(i,id);
            var old=orderTiles[id];old.BringIntoView();LayoutPass();
            FocusManager.SetFocusedElement(this,old);
            Check(FocusManager.GetFocusedElement(this)==old,"initial focus");
            int was=version;
            var ev=new KeyEventArgs(Keyboard.PrimaryDevice,source,1,by>0?Key.Right:Key.Left){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            old.RaiseEvent(ev);
            Check(ev.Handled,"Alt arrow");
            LayoutPass();CheckOrder(ids.ToArray(),extra);
            var tile=orderTiles[id];
            var bound=DragBounds(tile);
            if(bound.Top < -1 || bound.Bottom>dragLayer.ActualHeight+1)offscreen++;
#if !BASELINE
            Check(offscreen==0,"Moved tile outside viewport");
#endif
            if(crossing)Check(tile!=old && version!=was,"cross-grid refresh");
#if !BASELINE
            else Check(old==tile && version==was && FocusManager.GetFocusedElement(this)==tile,"same-grid focus");
#endif
        }
        Point Center(int id){
            var tile=orderTiles[id];tile.BringIntoView();LayoutPass();
            var b=DragBounds(tile);
            return new Point(b.Left+b.Width/2,b.Top+b.Height/2);
        }
        void Drag(int id,int dest,bool cancel){
            SetDevice(Mouse.PrimaryDevice);
            var ids=Order(true).ToList();
            if(!cancel){int i=ids.IndexOf(dest);ids.Remove(id);ids.Insert(i,id);}
            var here=Center(id);
            heldAction=id;heldTile=orderTiles[id];StopTimeout();
            MoveTile(here);Check(dragScroll.IsEnabled,"autoscroll armed");
            viewport.ScrollToTop();LayoutPass();
            MoveTile(new Point(here.X,dragLayer.ActualHeight-2));ScrollWhileDragging(null,EventArgs.Empty);
            LayoutPass();Check(viewport.VerticalOffset>0,"down scroll");
            var at=Center(dest);MoveTile(at);
            Check(hoverAction==dest && floatingTile!=null && dropMark.Visibility==Visibility.Visible,"drop target");
            double offset=viewport.VerticalOffset;
            Check(FinishActionDrag(cancel)!=cancel,"drop result");
            LayoutPass();CheckOrder(ids.ToArray(),true);
            Check(Math.Abs(offset-viewport.VerticalOffset)<1,"scroll retained");
            Check(heldTile==null && dragLayer.Children.Count==0 && !dragScroll.IsEnabled,"drag cleanup");
        }
        internal void TileLifecycleRun(bool read){
            example=true;viewport.MaxHeight=215;((FrameworkElement)Content).Width=Width;
            LoadLayouts(false);
            actionStore.Hidden.Add(LauncherId(Destination.Keyboard));
            actionStore.Hidden.Add(LauncherId(Destination.PushFPS));
            category=Category.System;sections.Add(Category.QuickActions);
            var main=MainIds(slots.Length-1,pinnedShortcuts).Where(TileVisible).ToList();
            var extra=MoreIds().Where(TileVisible).ToList();
            if(read){
                Check(RestoreLayout(LastLayout) && LastLayout==Category.System && moreOpen,"persisted sections");
                Home();LayoutPass();
                int a=main[0];main.RemoveAt(0);main.Insert(4,a);
                int b=extra[0];extra.RemoveAt(0);extra.Add(b);
                CheckOrder(main.ToArray(),false);CheckOrder(extra.ToArray(),true);
                Console.WriteLine("Fresh-process tile restore passed {0} checks",checks);return;
            }
            moreOpen=true;Home();LayoutPass();
            Check(main.Count>=5 && extra.Count==8,"fixture");
            CheckOrder(main.ToArray(),false);CheckOrder(extra.ToArray(),true);
            for(int pass=0;pass<3;pass++){
                if(pass>0)ChangePin();
                if(!pinned){elapsedOffset=8400;PauseForMotion();Check(motionQuiet.IsRunning,"motion");}
                Step(main[0],1,false); Step(main[0],-1,false);
                Step(main[3],1,true); Step(main[3],-1,true);
                Step(extra[3],1,false);Step(extra[3],-1,false);
                Drag(extra[0],extra.Last(),true);
                Drag(extra[0],extra.Last(),false);
                Drag(extra[0],extra[1],false);
                CheckOrder(main.ToArray(),false);CheckOrder(extra.ToArray(),true);
            }
            for(int i=0;i<4;i++)Step(main[0],1,i==3);
            Drag(extra[0],extra.Last(),false);
            Check(File.Exists(Path.Combine(AppData.Folder,"layout.txt")),"save");
            elapsedOffset=IdleMs;OnTimeout(null,EventArgs.Empty);
            Check(!dotTick.IsEnabled && !dismissTimer.IsEnabled && bank==null,"timeout release");
            Console.WriteLine("Tile interactions passed {0} checks, keyboard targets offscreen {1}/22",checks,offscreen);
        }
    }
}

