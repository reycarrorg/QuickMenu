// Hidden WPF only. No system sampling, global shortcuts, display mutation or user profile.
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using QuickMenu;

internal static class UsageSamples {
    [STAThread]
    static void Main(string[] args){
        Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
        string dir=Directory.CreateDirectory(Path.Combine(args[0],"isolated")).FullName;
        AppData.UseTestFolder(dir);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var p=new Palette(true);
        try{
            p.BenchPrepare();p.BenchMeters();
#if CONTROLLED
            p.ExerciseMotion(args.Length>1?args[1]:"");
            Console.WriteLine("Controlled usage transitions passed, {0} assertions",Palette.UsageChecks);
#else
            p.ExerciseSamples();
            Console.WriteLine("Unmodified hidden WPF usage passed, {0} assertions",Palette.UsageChecks);
#endif
        }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
        finally{p.Quit();app.Shutdown();Directory.Delete(dir);}
    }
}
namespace QuickMenu {
    internal partial class Palette {
        internal static int UsageChecks;
        static void RequireSample(bool ok,string message){
            UsageChecks++;
            if(!ok)throw new Exception(message);
        }
        static void NearSample(double a,double b,string field){
            RequireSample(Math.Abs(a-b)<.00001,field+" "+a+" vs "+b);
        }
        void CheckBands(){
            NearSample(bands.Sum(b=>b.Width.Value),100,"band sum");
            RequireSample(bands.All(b=>b.Width.IsStar && b.Width.Value>=0),"invalid band");
            NearSample(segments[0].TranslatePoint(new Point(),usageBar).X,0,"anchored left edge");
        }
        Sample FrozenSample(){
            var s=new Sample{Engine="3D",GpuShares=true,Load=new[]{25d,41.1,75},RamUsed=13152000000L,RamTotal=32000000000L};
            s.Row("ChatGPT").Share=new[]{20d,8.9,40};
            s.Row("Discord").Share=new[]{8d,20,10};
            s.Row("Steam").Share=new[]{.09,.09,.09};
            s.Row("HiddenThreshold").Share=new[]{.1,.1,.1};
            s.Row("HiddenTiny").Share=new[]{.099,.099,.099};
            return s;
        }
        internal void ExerciseSamples(){
            RequireSample(fpsTile==null && gauges.Length==3 && shown.Count==4,"FPS on normal menu");
            recent=FrozenSample();
            var original=recent;
            foreach(int k in new[]{0,1,2}){
                SelectMetric(k);BenchLayout();CheckBands();
                string name=ResourceNames[k];
                int row=shown.IndexOf(Client.ChatGPT);
                double used=original.Load[k],share=original.Apps["ChatGPT"].Share[k];
                RequireSample(shareTitle.Text=="Share of "+name+" in use","wrong usage title");
                NearSample(bands[row].Width.Value,share,"unscaled app");
                NearSample(bands.Last().Width.Value,0,"no unused in share mode");
                RequireSample(appShares[Client.Steam].Text=="<0.1%" && appShares[Client.Ubisoft].Text=="\u2013","sub-threshold/missing");
                string tip=otherLabel.ToolTip.ToString();
                RequireSample(tip.Contains("HiddenThreshold") && !tip.Contains("HiddenTiny") && !tip.Contains("ChatGPT"),"threshold or duplicate");
                RequireSample(gauges[k].Active.Visibility==Visibility.Visible &&
                    AutomationProperties.GetName(gauges[k].Tile).Contains("selected"),"metric focus state");
                ToggleUsageView();BenchLayout();CheckBands();
                RequireSample(recent==original && shareTitle.Text==name+" total","changed sample or title");
                NearSample(bands[row].Width.Value,share*used/100,"total app");
                NearSample(bands.Last().Width.Value,100-used,"unused");
                RequireSample(appShares[Client.ChatGPT].Text==new[]{"5%","3.7%","30%"}[k],"same sample label");
                RequireSample(AutomationProperties.GetItemStatus(usageView).Contains("unused") &&
                    AutomationProperties.GetName(appButtons[Client.ChatGPT]).Contains("of total "+name),"inaccessible total");
                ToggleUsageView();BenchLayout();CheckBands();
                NearSample(bands[row].Width.Value,share,"roundtrip");
                RequireSample(original.Apps["ChatGPT"].Share[k]==share && original.Load[k]==used,"mutated input");
            }
            recent.GpuShares=false;PaintSample();BenchLayout();CheckBands();
            RequireSample(shareTitle.Text=="Per-app GPU unavailable" && appShares.Values.All(t=>t.Text=="\u2013"),"unattributed GPU");
            ToggleUsageView();NearSample(bands.Last().Width.Value,25,"unattributed free");
            NearSample(bands[shown.Count].Width.Value,75,"unattributed used");
            ToggleUsageView();
            for(int k=0;k<3;k++){
                recent=null;SelectMetric(k);BenchLayout();CheckBands();
                RequireSample(shareTitle.Text=="Measuring "+ResourceNames[k]+"\u2026" && appShares.Values.All(t=>t.Text=="\u2013"),"missing sample");
                ToggleUsageView();BenchLayout();CheckBands();
                NearSample(bands.Last().Width.Value,0,"unknown is not idle");
                RequireSample(!AutomationProperties.GetItemStatus(usageView).Contains("unused") && usageBar.OtherBand.Opacity==0,"unknown capacity");
                recent=FrozenSample();recent.Load[k]=0;PaintSample();BenchLayout();CheckBands();
                NearSample(bands.Last().Width.Value,100,"idle capacity");
                ToggleUsageView();
                RequireSample(shareTitle.Text.StartsWith("No measurable ") && appShares.Values.All(t=>t.Text=="\u2013"),"idle labels");
                recent=FrozenSample();recent.Row("ChatGPT").Share[k]=80;recent.Row("Discord").Share[k]=80;
                PaintSample();BenchLayout();CheckBands();
                NearSample(bands[shown.IndexOf(Client.ChatGPT)].Width.Value,8000/160.09,"normalized overflow");
            }
            recent=FrozenSample();SelectMetric(1);
            var mini=new Palette(true,Compact.Metrics,this);
            try {
                mini.BenchPrepare();mini.recent=recent;mini.Home();mini.BenchLayout();
                RequireSample(mini.gauges.Length==3 && mini.fpsTile!=null && mini.appButtons.Count==4 && mini.usageBar!=null,"missing pinned metrics");
                foreach(int value in new[]{-1,0,144,60,-1}){
                    mini.PaintFps(value);
                    string expected=value>0?value.ToString():"\u2013";
                    RequireSample(mini.fpsValue.Text==expected && AutomationProperties.GetName(mini.fpsTile)=="FPS "+expected,"FPS label or missing data");
                }
                for(int n=0;n<6;n++){
                    mini.ToggleMetricApps();mini.BenchLayout();
                    bool hidden=(n%2)==0;
                    RequireSample(mini.fpsTile!=null && mini.gauges.Length==3 && (mini.usageBar==null)==hidden &&
                        mini.appButtons.Count==(hidden?0:4) && AutomationProperties.GetItemStatus(mini.pinnedShortcutsSwitch)==(hidden?"Off":"On"),"pinned switch");
                }
                mini.ToggleUsageView();
                RequireSample(shareTitle.Text=="RAM total" && mini.shareTitle.Text=="RAM total","owner toggle mirror");
                mini.ToggleUsageView();
            }finally{mini.Quit();}
            var apps=new Palette(true,Compact.Apps,this);
            try {
                apps.BenchPrepare();apps.recent=recent;apps.Home();apps.BenchLayout();
                RequireSample(apps.fpsTile==null && apps.usageBar!=null,"FPS visible in Apps");
            }finally{apps.Quit();}
            RequireSample(!IsVisible && !Registered && fpsTile==null,"isolation");
        }
#if CONTROLLED
        static bool sampleMotion;
        static AnimationClock clock;
        static TimeSpan duration;
        static void SampleClock(UsageBar bar,DependencyProperty progress,DoubleAnimation slide){
            duration=slide.Duration.TimeSpan;
            clock=(AnimationClock)slide.CreateClock(true);
            bar.ApplyAnimationClock(progress,clock,HandoffBehavior.SnapshotAndReplace);
            clock.Controller.Pause();
            clock.Controller.SeekAlignedToLastTick(TimeSpan.Zero,TimeSeekOrigin.BeginTime);
        }
        int frame;
        void SeekSample(double position,string folder){
            clock.Controller.SeekAlignedToLastTick(TimeSpan.FromTicks((long)(duration.Ticks*position)),TimeSeekOrigin.BeginTime);
            BenchLayout();CheckBands();
            if(!String.IsNullOrEmpty(folder)){
                int width=(int)Math.Ceiling(benchVisual.ActualWidth),height=(int)Math.Ceiling(benchVisual.ActualHeight);
                var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                bmp.Render(benchVisual);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                using(var f=new FileStream(Path.Combine(folder,(frame++).ToString("000")+".png"),FileMode.CreateNew))encoder.Save(f);
            }
        }
        internal void ExerciseMotion(string frames){
            recent=FrozenSample();
            foreach(int k in new[]{0,1,2}){
                sampleMotion=false;SelectMetric(k);BenchLayout();
                double free=100-recent.Load[k];
                var previous=clock;
                ToggleUsageView();BenchLayout();CheckBands();
                NearSample(bands.Last().Width.Value,free,"reduced-motion total");
                ToggleUsageView();BenchLayout();CheckBands();
                NearSample(bands.Last().Width.Value,0,"reduced-motion share");
                RequireSample(clock==previous,"reduced motion started clock");
                sampleMotion=true;
                ToggleUsageView();RequireSample(previous!=clock,"clock did not start");
                double last=-1;
                for(int tick=0;tick<=6;tick++){
                    SeekSample(tick/12d,frames);
                    double current=bands.Last().Width.Value;
                    RequireSample(current>last,"right edge did not expand");last=current;
                }
                NearSample(last,free/2,"eased midpoint");
                var snapshot=bands.Select(b=>b.Width.Value).ToArray();double opacity=usageBar.OtherBand.Opacity;
                ToggleUsageView();SeekSample(0,frames);
                for(int i=0;i<bands.Count;i++)NearSample(snapshot[i],bands[i].Width.Value,"reversal jump");
                NearSample(opacity,usageBar.OtherBand.Opacity,"opacity jump");
                for(int tick=1;tick<=12;tick++){
                    SeekSample(tick/12d,frames);
                    double current=bands.Last().Width.Value;
                    RequireSample(current<last,"right edge did not contract");last=current;
                }
                NearSample(last,0,"share finish");
                for(int action=0;action<2;action++){
                    ToggleUsageView();
                    for(int tick=0;tick<=12;tick++)SeekSample(tick/12d,frames);
                    NearSample(bands.Last().Width.Value,action==0?free:0,"finished width");
                }
                ToggleUsageView();SeekSample(.25,"");
                sampleMotion=false;ToggleUsageView();BenchLayout();CheckBands();
                NearSample(bands.Last().Width.Value,0,"disable motion mid-animation");
                RequireSample(!IsVisible && !Registered,"clock escaped isolation");
            }
        }
#endif
    }
}
