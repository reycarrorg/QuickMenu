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

internal static class GroupLifecycle {
    [STAThread]
    static int Main(string[] args) {
        if(args.Length!=2 || (args[0]!="write" && args[0]!="read") ||
           !Path.GetFileName(args[1]).StartsWith("group-check-") ||
           !File.Exists(Path.Combine(args[1],"GroupLifecycle.exe")))return 2;
        AppData.UseTestFolder(args[1]);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var menu=new Palette(true);
        try {menu.GroupLifecycleRun(args[0]=="read");return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {menu.Quit();app.Shutdown();}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        int groupChecks;
        void GCheck(bool ok,string msg){
            if(!ok)throw new InvalidOperationException(msg);
            groupChecks++;
        }
        void ReflowGroups(){
            var root=(FrameworkElement)Content;
            for(int i=0;i<2;i++){
                root.Measure(new Size(Width,double.PositiveInfinity));
                root.Arrange(new Rect(0,0,Width,root.DesiredSize.Height));
                root.UpdateLayout();
                var frame=new DispatcherFrame();
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{frame.Continue=false;}));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            GCheck(!IsVisible && !IsActive && !Registered && AppData.Isolated && testing && ExampleMode,"Isolation");
            GCheck(dragLayer.ActualHeight>0 && viewport.ScrollableHeight>0,"Scroll fixture missing");
        }
        Button GroupButton(HomeGroup key){
            return CardGroup(key)?panelTitles[(PanelKind)key]:groupHandles[key];
        }
        void SetGroupDevice(InputDevice value) {
            // This only changes the test thread's local WPF InputManager.
            typeof(InputManager).GetProperty("MostRecentInputDevice").SetValue(InputManager.Current,value,null);
            GCheck(InputManager.Current.MostRecentInputDevice==value,"Input model");
        }
        void CheckOrder(HomeGroup[] expected) {
            GCheck(visibleGroups.SequenceEqual(expected),"Logical order");
            GCheck(expected.SequenceEqual(groupOrder.Where(groupViews.ContainsKey)),"Saved order");
            int prior=-1;
            foreach(var g in expected){
                int at=body.Children.IndexOf(groupViews[g]);
                GCheck(at>=0 && (prior<0 || at==prior+2) && groupViews[g].IsAncestorOf(GroupButton(g)),"Visual order");
                if(prior>=0)GCheck(body.Children[at-1] is Border,"Divider");
                prior=at;
            }
        }
        void CheckClock() {
            GCheck(inactivity.IsRunning!=pinned && dotTick.IsEnabled!=pinned && dismissTimer.IsEnabled!=pinned,"Timer state");
            if(!pinned)GCheck(limitMs==IdleMs && ElapsedIdleMs<1500 && !motionQuiet.IsRunning,"Stale timer");
        }
        void KeyStep(HomeGroup group,int delta) {
            SetGroupDevice(Keyboard.PrimaryDevice);
            var old=GroupButton(group);
            FocusManager.SetFocusedElement(this,old);
            GCheck(FocusManager.GetFocusedElement(this)==old,"Initial logical focus");
            old.BringIntoView();ReflowGroups();
            var order=visibleGroups.ToList();int at=order.IndexOf(group)+delta;
            order.Remove(group);order.Insert(at,group);
            var ev=new KeyEventArgs(Keyboard.PrimaryDevice,source,1,delta<0?Key.Up:Key.Down){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            old.RaiseEvent(ev);
            GCheck(ev.Handled,"Key route");
            ReflowGroups();
            CheckOrder(order.ToArray());CheckClock();
            var moved=GroupButton(group);
            var bounds=DragBounds(moved);
            GCheck(bounds.Top>=-1 && bounds.Bottom<=dragLayer.ActualHeight+1,"Moved handle offscreen "+bounds+" in "+dragLayer.ActualHeight);
#if !BASELINE
            GCheck(old==moved && FocusManager.GetFocusedElement(this)==moved,"Logical focus lost");
#endif
        }
        Point GroupPoint(HomeGroup group) {
            var h=GroupButton(group);
            h.BringIntoView();ReflowGroups();
            var bounds=DragBounds(h);
            var p=new Point(bounds.Left+6,bounds.Top+bounds.Height/2);
            GCheck(GroupAt(p)==group,"Hit-test");
            return p;
        }
        void DragStep(HomeGroup group,HomeGroup dest,bool cancel) {
            SetGroupDevice(Mouse.PrimaryDevice);
            var order=visibleGroups.ToList();
            if(!cancel){int at=order.IndexOf(dest);order.Remove(group);order.Insert(at,group);}
            GCheck(ArmEmptyDrag(GroupPoint(group)),"Arm");
            StopTimeout();MoveTile(GroupPoint(dest));
            GCheck(hoverGroup==dest && floatingTile!=null && dropMark.Visibility==Visibility.Visible,"Drag indicator");
            double scroll=viewport.VerticalOffset;
            GCheck(FinishActionDrag(cancel)!=cancel,"Drop result");
            ReflowGroups();CheckOrder(order.ToArray());CheckClock();
            GCheck(Math.Abs(scroll-viewport.VerticalOffset)<1,"Scroll changed "+scroll+" to "+viewport.VerticalOffset);
            GCheck(heldTile==null && dragLayer.Children.Count==0 && !dragScroll.IsEnabled,"Drag cleanup");
        }
        internal void GroupLifecycleRun(bool read){
            example=true;viewport.MaxHeight=314;((FrameworkElement)Content).Width=Width;
            var cache=(Dictionary<Client,BitmapSource>)typeof(Launcher).GetField("pictures",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            foreach(Client c in Catalog.Order)cache[c]=null;
            recent=new Sample{Load=new[]{21d,43d,65d},GpuShares=true,Engine="3D"};
            LoadLayouts(false);
            var expected=new[]{HomeGroup.Actions,HomeGroup.Performance,HomeGroup.Shortcuts,HomeGroup.Sound};
            if(read){
                GCheck(RestoreLayout(LastLayout),"Load");
                GCheck(LastLayout==Category.System && inlineMixer && !openPicker.HasValue,"Restored layout flags");
                Home();ReflowGroups();CheckOrder(expected);CheckClock();
                GCheck(faders.Count==3 && mixerMotion!=null && mixerMotion.ActualHeight>0,"Restored mixer");
                Console.WriteLine("Fresh-process restore passed: {0} checks",groupChecks);
                return;
            }
            category=Category.System;
            sections.AddRange(new[]{Category.QuickActions,Category.Performance,Category.Shortcuts});
            Home();ReflowGroups();
            ToggleInlineMixer();ReflowGroups();
            TogglePicker(PanelKind.Screenshot);ReflowGroups();
            GCheck(openPicker==PanelKind.Screenshot && inlineMixer && faders.Count==3,"Picker + mixer");
            var liveBank=bank;var slider=faders["chat"];var picker=pickerMotion;var mixer=mixerMotion;
            slider.Slider.Value=23;EditVolume("chat",null);
            GCheck(liveBank.Rows["chat"].Percent==23 && liveBank.Rows["chat"].Muted,"Example edit");
            for(int i=0;i<3;i++) {
                if(i>0)ChangePin();
                if(!pinned){elapsedOffset=8400;PauseForMotion();GCheck(motionQuiet.IsRunning,"Motion");}
                KeyStep(HomeGroup.Actions,-1);
                KeyStep(HomeGroup.Actions,1);
                KeyStep(HomeGroup.Sound,1);
                KeyStep(HomeGroup.Sound,-1);
                DragStep(HomeGroup.Actions,HomeGroup.Shortcuts,true);
                DragStep(HomeGroup.Actions,HomeGroup.Shortcuts,false);
                DragStep(HomeGroup.Actions,HomeGroup.Performance,false);
                GCheck(openPicker==PanelKind.Screenshot && inlineMixer && faders.Count==3,"Picker after reorder");
#if !BASELINE
                GCheck(liveBank==bank && CurrentFader(slider) && mixerMotion==mixer && pickerMotion==picker,"Rebound state");
                GCheck(bank.Rows["chat"].Percent==23 && bank.Rows["chat"].Muted && mixer.ActualHeight>0 && picker.ActualHeight>0,"Live edits lost");
#endif
            }
            recent.Load[0]=69;PaintSample();
            GCheck(gauges[0].Number.Text=="69%","Sample update");
            faders["chat"].Slider.Value=44;
            GCheck(bank.Rows["chat"].Percent==44 && bank.Rows["@"].Percent==72,"Fader update");
            HidePicker();ReflowGroups();
            GCheck(openPicker==null && inlineMixer && pickerMotion==null && !CurrentFader(slider),"Stale picker or fader");
            DragStep(HomeGroup.Sound,HomeGroup.Shortcuts,false);
            CheckOrder(expected);
            GCheck(File.Exists(Path.Combine(AppData.Folder,"layout.txt")),"Missing save");
            elapsedOffset=IdleMs;OnTimeout(null,EventArgs.Empty);
            GCheck(!dotTick.IsEnabled && !dismissTimer.IsEnabled && bank==null,"Timeout release");
            Console.WriteLine("Group interaction checks passed: {0}",groupChecks);
        }
    }
}
