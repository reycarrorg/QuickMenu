using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using QuickMenu;

// Compile into a separate executable with the production sources. This exercises
// the real window and save timers, without changing the user's settings or keys.
internal static class WidgetTests {
    static int count;
    internal static void Check(bool passed,string description) {
        if(!passed)throw new Exception("FAIL: "+description);
        Console.WriteLine("PASS: "+description);
        count++;
    }

    [STAThread]
    public static int Main() {
        string folder=Path.Combine(Path.GetTempPath(),"QuickMenu-widgets-"+Guid.NewGuid().ToString("N"));
        string path=Path.Combine(folder,"opacity.txt");
        try {
            Directory.CreateDirectory(folder);
            AppData.UseTestFolder(folder);
            Check(AppData.Isolated && String.Equals(Path.GetFullPath(AppData.Folder),folder,StringComparison.OrdinalIgnoreCase),
                  "Dedicated temporary profile active");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try { Palette.RunWidgetChecks(path); }
            finally {app.Shutdown();}
            Check(!Directory.EnumerateFiles(folder,"*.tmp").Any(),"No temporary saves remain");
            Console.WriteLine("Passed "+count+" widget checks.");
            return 0;
        } catch(Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        } finally {
            if(Directory.Exists(folder)) {
                foreach(string name in new[]{"opacity.txt","master.txt","status.txt","apps.txt","capture.txt"})
                    File.Delete(Path.Combine(folder,name));
                if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
            }
        }
    }
}

namespace QuickMenu {
    internal partial class Palette {
        static void WithProductionPalette(Action<Palette> test) {
            var p=new Palette(false){IsHitTestVisible=false,Topmost=false};
            try {
                WidgetTests.Check(!p.Registered && Master.Read()!=Master.State.On,
                    "No system shortcut or force-close control active");
                // Stay on Preferences and the two compact pages. Never activate
                // any playback, display, launch, startup, or process commands.
                p.nextPower=DateTime.UtcNow.AddMinutes(10);
                p.Open(true);
                p.UpdateLayout();
                test(p);
            } finally {p.Quit();}
        }

        static void PressControl(Button button) {
            if(button==null || !button.IsEnabled || !button.IsVisible)
                throw new InvalidOperationException("Expected a visible enabled control.");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void WaitForSave(Palette owner) {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(owner.saveOpacity.IsEnabled && watch.ElapsedMilliseconds<4000)PumpFor(40);
            if(owner.saveOpacity.IsEnabled)throw new TimeoutException("Save timer did not complete.");
            owner.UpdateLayout();
        }

        void CheckSmallViewport() {
            ScrollViewer scroll=null;
            for(DependencyObject v=retryAppearance;v!=null;v=VisualTreeHelper.GetParent(v)) {
                scroll=v as ScrollViewer;
                if(scroll!=null)break;
            }
            WidgetTests.Check(scroll!=null,"Preferences provides a scrollable viewport");
            double previous=scroll.MaxHeight;
            try {
                scroll.MaxHeight=220;
                UpdateLayout();PumpFor(80);
                WidgetTests.Check(scroll.ScrollableHeight>0,"Short viewport overflows into scrolling");
                foreach(FrameworkElement control in new FrameworkElement[]{retryAppearance,body.Children.OfType<FrameworkElement>().Last()}) {
                    control.BringIntoView();PumpFor(80);UpdateLayout();
                    var location=control.TranslatePoint(new Point(0,0),scroll);
                    WidgetTests.Check(control.IsVisible && control.ActualHeight>0 &&
                        location.Y>=-1 && location.Y+control.ActualHeight<=scroll.ActualHeight+1,
                        (control==retryAppearance?"Retry":"Footer")+" reachable in a short viewport");
                }
            } finally {
                scroll.MaxHeight=previous;scroll.ScrollToTop();UpdateLayout();
            }
        }

        static void CheckUsageBarClock() {
            // The dispatcher needs a presentation source to tick WPF's animation clock.
            var options=new HwndSourceParameters("Usage bar clock",200,4){WindowStyle=0};
            using(var source=new HwndSource(options)){
                var bar=new UsageBar();
                for(int i=0;i<3;i++)bar.ColumnDefinitions.Add(new ColumnDefinition());
                source.RootVisual=bar;
                Func<double[]> read=()=>bar.ColumnDefinitions.Cast<ColumnDefinition>().Select(c=>c.Width.Value).ToArray();
                var initial=new[]{30d,70d,0d};
                bar.UpdateBands(initial,false);
                bar.Interpolate(new[]{12d,28d,60d});
                PumpFor(130);
                var midway=read();
                WidgetTests.Check(midway[0]>12 && midway[0]<30 && midway[1]>28 && midway[1]<70 &&
                    midway[2]>0 && midway[2]<60 && Math.Abs(midway.Sum()-100)<.001,
                    "Usage bands move together and keep a total of 100");
                bar.Interpolate(initial);
                WidgetTests.Check(read().SequenceEqual(midway),"Reversing usage bands preserves the current frame");
                PumpFor(450);
                var settled=read();
                WidgetTests.Check(settled.SequenceEqual(initial) && Math.Abs(settled.Sum()-100)<.001,
                    "Reversed usage bands settle at the requested weights");
            }
        }

        internal static void RunWidgetChecks(string path) {
            Action<bool,string> check=WidgetTests.Check;
            check(String.Equals(Path.GetFullPath(PrefFile),path,StringComparison.OrdinalIgnoreCase),"Save destination is isolated");
            CheckUsageBarClock();
            File.WriteAllText(Path.Combine(AppData.Folder,"status.txt"),"Quick Menu 2.0.0.0\nMaster Alt-F4 On");
            check(!Master.SavedEnabled(),"Legacy diagnostics never opt into force close");
            File.WriteAllText(Path.Combine(AppData.Folder,"master.txt"),"on");
            check(Master.SavedEnabled(),"Explicit saved force-close preference is recognized without enabling the hook");
            File.WriteAllText(Path.Combine(AppData.Folder,"master.txt"),"invalid");
            check(!Master.SavedEnabled(),"Invalid force-close preference defaults off");
            File.WriteAllLines(path,new[]{"90","60","1"});
            var original=File.ReadAllBytes(path);
            WithProductionPalette(p=>{
                check(p.opacitySlider.Value==90 && p.buttonSlider.Value==60 && styleIndex==1,"Production startup restores both sliders and style");
                using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    p.opacitySlider.Value=75;
                    p.buttonSlider.Value=40;
                    check(p.saveOpacity.IsEnabled && p.opacityPercent==75 && p.buttonOpacity==40,"Slider edits schedule the real owner timer");
                    p.PinPart(Compact.Metrics);
                    var mini=p.widget;
                    mini.IsHitTestVisible=false;
                    check(mini.IsVisible && mini.pinned && !p.IsVisible && mini.compact==Compact.Metrics &&
                          mini.opacityPercent==75 && mini.buttonOpacity==40,"Pinning Metrics preserves unsaved values");
                    WaitForSave(p);
                    check(p.appearanceUnsaved && original.SequenceEqual(File.ReadAllBytes(path)),"Blocked background save protects previous bytes");
                    p.Open(true);
                    check(p.retryAppearance.IsVisible && p.opacitySlider.Value==75 && p.buttonSlider.Value==40,
                          "Returning to Preferences retains the warning and both values");
                    p.opacitySlider.Value=50;
                    p.buttonSlider.Value=15;
                    check(mini.opacityPercent==50 && mini.buttonOpacity==15 && mini.Opacity==1 && p.Opacity==1,
                          "Minimum opacity mirrors without dimming the entire window");
                    check(!mini.AdjustPanelWheel(System.Windows.Input.ModifierKeys.None,120) && p.opacityPercent==50,"Plain scrolling leaves opacity alone");
                    check(mini.AdjustPanelWheel(System.Windows.Input.ModifierKeys.Control,120),"Ctrl+wheel on the widget routes a five-point adjustment");
                    check(p.opacitySlider.Value==55 && p.buttonSlider.Value==15 && !mini.saveOpacity.IsEnabled,
                          "Widget panel edit routes to the owner without changing button opacity");
                    p.PinPart(Compact.Apps);
                    var apps=p.widget;
                    apps.IsHitTestVisible=false;
                    check(!mini.IsVisible && apps.IsVisible && apps.compact==Compact.Apps &&
                          apps.opacityPercent==55 && apps.buttonOpacity==15,"Switching to Apps preserves pending settings");
                    p.Open(true);
                    p.SelectStyle(2);
                    p.buttonSlider.Value=45;
                    p.ApplyOpacity(75,true);
                    check(apps.AdjustPanelWheel(System.Windows.Input.ModifierKeys.Control,-120) && p.opacityPercent==70 && p.buttonOpacity==45,
                        "Downward Ctrl+wheel affects only the panel");
                    WaitForSave(p);
                    check(styleIndex==2 && p.retryAppearance.IsVisible && p.opacitySlider.Value==70 && apps.buttonOpacity==45 &&
                          original.SequenceEqual(File.ReadAllBytes(path)),"Latest style and slider edits survive repeat save failure");
                    p.CheckSmallViewport();
                    apps.Dismiss();
                    p.PinPart(Compact.Apps);
                    p.widget.IsHitTestVisible=false;
                    check(p.widget.IsVisible && p.widget.opacityPercent==70 && p.widget.buttonOpacity==45,
                          "Closing and re-pinning keeps the newest values");
                    p.Open(true);
                }
                PressControl(p.retryAppearance);
                check(!p.appearanceUnsaved && !p.retryAppearance.IsVisible &&
                      File.ReadAllLines(path).SequenceEqual(new[]{"70","45","2"}),"Retry after unlock commits only the latest settings");
            });
            styleIndex=0;
            WithProductionPalette(p=>{
                check(p.opacitySlider.Value==70 && p.buttonSlider.Value==45 && styleIndex==2,"Recreated window reloads the persisted appearance");
                p.buttonSlider.Value=35;
            });
            check(File.ReadAllLines(path).SequenceEqual(new[]{"70","35","2"}),"Exit flushes a pending edit");
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
                WithProductionPalette(p=>{
                    check(p.appearanceReadBlocked && p.opacitySlider==null && p.buttonSlider==null,"Locked startup pauses editing");
                    var retry=p.body.Children.OfType<Button>().Single(b=>AutomationProperties.GetName(b).IndexOf("retry",StringComparison.OrdinalIgnoreCase)>=0);
                    locked.Dispose();
                    PressControl(retry);
                    check(!p.appearanceReadBlocked && p.opacitySlider.Value==70 && p.buttonSlider.Value==35,"Retry loading restores controls after unlocking");
                });
            }
            File.Delete(path);
            WithProductionPalette(p=>{
                check(p.appearanceMissing && !p.appearanceReadBlocked,"New profile permits a first save");
                File.WriteAllText(path,"85");
                p.opacitySlider.Value=65;
                WaitForSave(p);
                check(p.retryAppearance.IsVisible && File.ReadAllText(path)=="85","First save preserves settings restored after launch");
            });
            WithProductionPalette(p=>check(p.opacitySlider.Value==85,"Recreated window accepts the restored legacy setting"));
        }
    }
}
