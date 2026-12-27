// Offscreen example data only. Reuse the project's isolated WPF RenderBench measurement loop.
using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickMenu;
internal static class ShotReturn {
    [STAThread]
    static int Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        AppDomain.MonitoringIsEnabled=true;
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        string example=System.IO.Path.Combine(args[0],"empty");
        System.IO.Directory.CreateDirectory(example);
        AppData.UseTestFolder(example);
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        Palette menu=null;
        try {
            menu=new Palette(true);
            menu.BenchPrepare();
            menu.BenchMeters(); // includes cached, synthetic shortcut icons
            var measure=(Action<string,int,Action,bool>)Delegate.CreateDelegate(typeof(Action<string,int,Action,bool>),
                typeof(RenderBench).GetMethod("Measure",BindingFlags.Static|BindingFlags.NonPublic));
            Console.WriteLine("metric,count,p50_ms,p95_ms,alloc_bytes_per_op,gen0,gen1,gen2,heap_before_bytes,heap_after_bytes");
            foreach(int tabs in new[]{2,4})foreach(bool more in new[]{false,true}){
                menu.SetShotLayout(tabs,more,args[3]=="1");
                foreach(bool pinned in new[]{true,false})menu.AssertShotRendering(pinned);
                menu.SetShotLayout(tabs,more,args[3]=="1");
                foreach(bool once in args[2]=="1"?new[]{true,false}:new[]{false,true}){
                    string name="tabs"+tabs+(more?"_more":"")+(once?"_once":"_twice");
                    measure(name,int.Parse(args[1]),()=>menu.ReplayShot(once),false);
                }
            }
            if(menu.IsVisible || menu.Registered)throw new InvalidOperationException("Isolation lost");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{
            if(menu!=null)menu.Quit();
            app.Shutdown();
            System.IO.Directory.Delete(example);
        }
    }
}
namespace QuickMenu {
    internal partial class Palette {
        const string Notice="Screenshot saved and copied";
        internal void SetShotLayout(int tabs,bool more,bool picker){
            pinned=true;category=Category.System;sections.Add(Category.QuickActions);
            if(tabs==4){sections.Add(Category.Performance);sections.Add(Category.Shortcuts);}
            moreOpen=more;animateMore=false;openPicker=picker?(PanelKind?)PanelKind.Screenshot:null;animatePicker=false;
            Home();ShotLayout();
            if(picker && pickerMotion==null)throw new InvalidOperationException("Missing screenshot picker");
        }
        void ShotLayout(){
            benchVisual.Measure(new Size(Width,double.PositiveInfinity));
            benchVisual.Arrange(new Rect(0,0,Width,benchVisual.DesiredSize.Height));
            benchVisual.UpdateLayout();
            if(benchVisual.ActualHeight<100 || benchVisual.ActualHeight>2400 || IsVisible || registered)
                throw new InvalidOperationException("Layout or isolation");
        }
        void Prior(string text){
            Home();ShotLayout();RestartTimeout();
            if(text.Length>0){Home(text);ShotLayout();}
        }
        internal void ReplayShot(bool once){
            if(once)ReplayNotice(Notice);else Prior(Notice);
        }
        byte[] ShotPixels(){
            int w=(int)Width,h=(int)Math.Ceiling(benchVisual.ActualHeight);
            var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            image.Render(benchVisual);
            var pixels=new byte[w*h*4];image.CopyPixels(pixels,w*4,0);
            if(pixels.All(p=>p==0))throw new InvalidOperationException("Empty bitmap");
            return pixels;
        }
        internal void AssertShotRendering(bool keep){
            pinned=keep;
            var before=sections.ToArray();bool expanded=moreOpen;var panel=openPicker;
            string[] messages={Notice,"Capture unavailable. Try another display or mode.","Select a larger area.",""};
            foreach(string text in messages){
                StopTimeout();
                Prior(text);
                var pixels=ShotPixels();
                StopTimeout();
                int previous=version;
                ReplayNotice(text);
                if(version!=previous+1 || pinned!=keep || !home || onPreferences || !timedPage ||
                    dotTick.IsEnabled==keep || dismissTimer.IsEnabled==keep || (!keep && limitMs!=10000) ||
                    expanded!=moreOpen || panel!=openPicker || (panel!=null && pickerMotion==null) || !sections.SequenceEqual(before))throw new InvalidOperationException("Timer/layout discrepancy");
                if(text.Length>0){
                    var last=(Border)body.Children[body.Children.Count-1];
                    if(((TextBlock)((StackPanel)last.Child).Children[0]).Text!=text)throw new InvalidOperationException("Missing notice");
                }
                if(!pixels.SequenceEqual(ShotPixels()))throw new InvalidOperationException("Pixel mismatch "+before.Length+" "+expanded+" "+keep+" "+text);
            }
            StopTimeout();
            ReturnPage(true,"must not leak");
            if(!onPreferences || home || dismissTimer.IsEnabled || dotTick.IsEnabled)throw new InvalidOperationException("Preferences");
            ReturnPage();
            if(onPreferences||!home)throw new InvalidOperationException("Default page");
            StopTimeout();
        }
    }
}
