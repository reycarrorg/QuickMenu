using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Globalization;

namespace QuickMenu {
    internal partial class Palette {
        static readonly string[] ResourceNames={"CPU","RAM","GPU"};
        static readonly string[] ResourceGlyph={"cpu","ram","gpu"};
        // Original per-style CPU, RAM and GPU colors. System uses the Arc trio
        // so the three readings stay distinct regardless of the desktop accent.
        static readonly string[,] ResourceTints={
            {"#57E1FF","#8FAFFF","#FFC571"},{"#80F2C6","#8DC4FF","#D9B2FF"},
            {"#C1A1FF","#89D7FF","#FFA0BD"},{"#FFB36C","#8ACFFB","#FF939F"},
            {"#DCE5F1","#8ED9D3","#C6B3FA"}
        };
        static string MetricInk(int index){
            if(SystemParameters.HighContrast)return White;
            int theme=styleIndex>=0 && styleIndex<ResourceTints.GetLength(0)?styleIndex:0;
            string shade=ResourceTints[theme,index];
            // Darken against light cards and skip semantic accent substitution.
            if(Light)shade=Blend(shade,"#000000",.50);
            return "#FF"+shade.Substring(1);
        }
        static string Pct(double n) {
            return n<0 || Double.IsNaN(n)?"–":Math.Min(100,n).ToString("0",CultureInfo.InvariantCulture)+"%";
        }
        static string Bytes(long count) {
            if(count>=1073741824L)return (count/1073741824d).ToString("0.0")+" GB";
            return (count/1048576d).ToString("0")+" MB";
        }
        class Gauge {
            internal double Drawn=double.NaN;
            internal TextBlock Number;
            internal Path Sweep;
            internal Border Active;
            internal Button Tile;
        }
        class Fader {
            internal string Key;
            internal Slider Slider;
            internal TextBlock Percent;
            internal Button Mute;
            internal int MuteIconSize;
            internal Border MutedBadge;
        }
        Gauge[] gauges;
        readonly Dictionary<string,Fader> faders=new Dictionary<string,Fader>(StringComparer.OrdinalIgnoreCase);
        Sample recent,priorGauges;
        void PrepareGaugeWarmup(){
            // Counters need two reads for deltas. On a mode switch, keep only
            // the last machine totals on the gauges for the first interval.
            // Never use these values as the denominator for a new app list.
            if(gauges==null || meterSource==null)priorGauges=null;
            else if(priorGauges==null && recent!=null)
                priorGauges=new Sample{Load=(double[])recent.Load.Clone(),RamUsed=recent.RamUsed,
                    RamTotal=recent.RamTotal,Engine=recent.Engine};
            recent=null;
        }
        bool showMixer,syncing;
        CancellationTokenSource meterSource;
        Audio.Bank bank;
        string mixDevice;
        bool hasProbed;
        bool? mixerAvailable;
        int knownStreams;
        readonly DispatcherTimer volumeTick=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1200)};
        void ClearDashboard() {
            ClearMicrophone();ClearShares();volumeWrite.Stop();pendingSlider=null;
            fpsTile=null;fpsValue=null;dragTarget=null;plateUpdates.Clear();gauges=null;batteryBox=null;appButtons.Clear();
            showMixer=false;buttonPercent=null;buttonSlider=null;
            volumeTick.Stop();faders.Clear();mixDevice=null;
            if(bank!=null){bank.Dispose();bank=null;}
        }
        bool perApp;
        string[] meterPaths;
        void StopSampling() {
            // The UI owns the reference. Late posts cannot target a replacement.
            var old=meterSource;
            meterSource=null;
            if(old!=null)old.Cancel();
        }
        void StopMeters() {
            WatchFrames(false);
            StopSampling();
            volumeTick.Stop();recent=priorGauges=null;
        }
        void DashboardReady() {
            // Paint once, after the gauge strip and all shortcut labels exist.
            if(testing){if(gauges!=null || shareTitle!=null)PaintSample();return;}
            WatchFrames(home && fpsTile!=null);
            if(!home && !showMixer){StopMeters();return;}
            if(home && compact==Compact.Full || showMixer)volumeTick.Start();
            if(home && compact==Compact.Full)RefreshPower();
            if(!home || (shareTitle==null && gauges==null)) {
                StopSampling();recent=priorGauges=null;return;
            }
            bool needApps=shareTitle!=null;
            var watched=needApps?Catalog.Snapshot():new string[0];
            if(meterSource!=null && perApp==needApps && meterPaths.SequenceEqual(watched)){
                PaintSample();return;
            }
            PrepareGaugeWarmup();
            StopSampling();
            perApp=needApps;meterPaths=watched;
            PaintSample();
            var owner=meterSource=new CancellationTokenSource();
            RunSampler(owner,watched,needApps);
        }
        async void RunSampler(CancellationTokenSource owner,string[] watched,bool includeApps) {
            // Await each dispatcher pass, bounding pending samples even if input or
            // a modal dialog keeps the UI busy. Delay without parking a worker.
            var token=owner.Token;
            try {
                await Task.Run(async delegate {
                    using(var meter=new Metrics(watched)){
                        for(int n=0;!token.IsCancellationRequested;n++){
                            Sample frame;
                            try {frame=meter.Read(includeApps);} catch {frame=new Sample();}
                            if(token.IsCancellationRequested || Dispatcher.HasShutdownStarted)return;
                            await Dispatcher.InvokeAsync(delegate {
                                if(token.IsCancellationRequested || meterSource!=owner || !IsVisible)return;
                                bool statusChanged=recent==null || recent.GpuShares!=frame.GpuShares ||
                                    Enumerable.Range(0,3).Any(i=>(recent.Load[i]<0)!=(frame.Load[i]<0));
                                if(n>0)priorGauges=null;
                                recent=frame;PaintSample();
                                if(statusChanged)Health(Master.Read());
                            },DispatcherPriority.Background,token).Task.ConfigureAwait(false);
                            await Task.Delay(n==0?460:1300,token).ConfigureAwait(false);
                        }
                    }
                });
            } catch(OperationCanceledException) {}
            finally {
                // A first Open can run before Application.Run installs a context.
                // Always detach and dispose on the same dispatcher that cancels.
                if(Dispatcher.CheckAccess())ReleaseSampler(owner);
                else if(!Dispatcher.HasShutdownStarted)QueueSamplerCleanup(owner);
            }
        }
        void ReleaseSampler(CancellationTokenSource owner){
            if(meterSource==owner)meterSource=null;
            owner.Dispose();
        }
        void QueueSamplerCleanup(CancellationTokenSource owner){
            Dispatcher.BeginInvoke(new Action(()=>ReleaseSampler(owner)));
        }
        static Geometry Ring(double percent) {
            if(percent<=0)return Geometry.Empty;
            double end=Math.PI*2*Math.Min(.99995,percent/100);
            var curve=new StreamGeometry();
            using(var s=curve.Open()) {
                s.BeginFigure(new Point(20,2),false,false);
                s.ArcTo(new Point(20+18*Math.Sin(end),20-18*Math.Cos(end)),new Size(18,18),0,end>Math.PI,SweepDirection.Clockwise,true,false);
            }
            curve.Freeze();return curve;
        }
        void ResourceStrip() {
            gauges=new Gauge[3];
            bool withFps=compact==Compact.Metrics;
            var strip=withFps?Columns(0,7,0,7,0,7,0):Columns(0,8,0,8,0);strip.Margin=new Thickness(0,0,0,4);
            for(int i=0;i<3;i++) {
                int j=i;string tint=MetricInk(i);
                var face=new Grid();
                var row=Columns(40,withFps?57:68);row.HorizontalAlignment=HorizontalAlignment.Center;
                var dial=new Grid{Height=40,Width=40};
                dial.Children.Add(new Ellipse{Width=36,Height=36,Stroke=B(Line),StrokeThickness=3});
                var sweep=new Path{Stroke=B(tint),StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                dial.Children.Add(sweep);dial.Children.Add(Glyph(ResourceGlyph[i],tint,18));Place(row,0,dial);
                var values=new StackPanel{Margin=new Thickness(withFps?7:12,0,0,0),VerticalAlignment=VerticalAlignment.Center};
                values.Children.Add(Label(ResourceNames[i],12,Dim));
                var value=Label("-",18,White,true);values.Children.Add(value);
                Place(row,1,values);face.Children.Add(row);
                // Keep selection independent of hover, button opacity and keyboard focus.
                var active=new Border{Background=B(tint),CornerRadius=new CornerRadius(2),
                    Width=24,Height=3,VerticalAlignment=VerticalAlignment.Bottom};
                face.Children.Add(active);
                var tile=ActionButton(face,"Select "+ResourceNames[j]+" usage",()=>SelectMetric(j),Cell,Line);
                tile.Height=56;face.Height=54;
                gauges[i]=new Gauge{Number=value,Sweep=sweep,Tile=tile,Active=active};Place(strip,2*i,tile);
            }
            if(withFps)AddFrameCard(strip);
            body.Children.Add(strip);
        }
        void AddFrameCard(Grid strip){
            var fpsRow=Columns(40,57);fpsRow.HorizontalAlignment=HorizontalAlignment.Center;
            string tintFps=SystemParameters.HighContrast?White:Light?"#176B3D":"#8CDF98";
            var emblem=new Grid{Width=40,Height=40};
            emblem.Children.Add(new Ellipse{Width=36,Height=36,Stroke=B(Line),StrokeThickness=3});
            emblem.Children.Add(Glyph("activity",tintFps,19));Place(fpsRow,0,emblem);
            var column=new StackPanel{Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            column.Children.Add(Label("FPS",12,Dim));
            fpsValue=Label("",18,White,true);column.Children.Add(fpsValue);
            Place(fpsRow,1,column);
            fpsTile=SettingsCard(fpsRow);fpsTile.Height=56;Place(strip,6,fpsTile);
            PaintFps(ExampleMode?144:-1);
        }
        Border fpsTile;
        TextBlock fpsValue;
        void PaintFps(int value){
            if(fpsTile==null)return;
            string text=value>0?value.ToString(CultureInfo.InvariantCulture):"\u2013";
            fpsValue.Text=text;
            AutomationProperties.SetName(fpsTile,"FPS "+text);
            AutomationProperties.SetHelpText(fpsTile,value>0?"Average frames per second in the foreground app":
                "Waiting for a supported foreground app or frame data");
        }
        void PaintSample() {
            var data=recent??new Sample();
            PaintShares(data);
            if(gauges==null)return;
            data=priorGauges??data;
            for(int i=0;i<3;i++){
                var g=gauges[i];
                if(!g.Drawn.Equals(data.Load[i])){
                    g.Number.Text=Pct(data.Load[i]);g.Sweep.Data=Ring(data.Load[i]);g.Drawn=data.Load[i];
                }
                g.Active.Visibility=i==selectedMetric?Visibility.Visible:Visibility.Hidden;
                g.Tile.ToolTip=i==1 && data.RamTotal>0?Bytes(data.RamUsed)+" in use of "+Bytes(data.RamTotal):
                    i==2 && data.Engine!=""?data.Engine=="NVIDIA"?"NVIDIA GPU usage":"Busiest GPU engine · "+data.Engine:"Total "+ResourceNames[i]+" use";
                AutomationProperties.SetName(g.Tile,ResourceNames[i]+" "+g.Number.Text+(i==selectedMetric?", selected":", show app usage"));
            }
        }
    }
}

