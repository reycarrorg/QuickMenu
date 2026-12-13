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
        static readonly string[] ResourceTints={Mint,Sky,"#C6B2FF"};
        static readonly string[] ResourceGlyph={"cpu","ram","gpu"};
        static string Pct(double n) {
            return n<0 || Double.IsNaN(n)?"–":Math.Min(100,n).ToString("0",CultureInfo.InvariantCulture)+"%";
        }
        static string Bytes(long count) {
            if(count>=1073741824L)return (count/1073741824d).ToString("0.0")+" GB";
            return (count/1048576d).ToString("0")+" MB";
        }
        class Gauge {
            internal TextBlock Number;
            internal Path Sweep;
            internal Button Tile;
        }
        class Fader {
            internal string Key;
            internal Slider Slider;
            internal TextBlock Percent;
            internal Button Mute;
            internal TextBlock State;
        }
        Gauge[] gauges;
        readonly Dictionary<string,Fader> faders=new Dictionary<string,Fader>(StringComparer.OrdinalIgnoreCase);
        Sample recent;
        bool showMixer,syncing;
        CancellationTokenSource meterSource;
        Audio.Bank bank;
        string mixDevice;
        bool hasProbed;
        bool? mixerAvailable;
        int knownStreams;
        readonly DispatcherTimer volumeTick=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1200)};
        void ClearDashboard() {
            ClearShares();volumeWrite.Stop();pendingSlider=null;
            dragTarget=null;plateUpdates.Clear();gauges=null;batteryBox=null;appButtons.Clear();
            showMixer=false;buttonPercent=null;buttonSlider=null;
            volumeTick.Stop();faders.Clear();mixDevice=null;
            if(bank!=null){bank.Dispose();bank=null;}
        }
        void StopMeters() {
            if(meterSource!=null){meterSource.Cancel();meterSource=null;}
            volumeTick.Stop();recent=null;
        }
        void DashboardReady() {
            if(testing)return;
            if(!home && !showMixer){StopMeters();return;}
            if(home && compact==Compact.Full || showMixer)volumeTick.Start();
            if(!home) {
                if(meterSource!=null){meterSource.Cancel();meterSource=null;}return;
            }
            PaintSample();if(compact==Compact.Full)RefreshPower();
            if(meterSource!=null)return;
            var watched=Catalog.Snapshot();
            var owner=meterSource=new CancellationTokenSource();
            var token=owner.Token;
            // Native counters are isolated from input and painting. No polling while hidden.
            Task.Run(delegate {
                try {
                    using(var meter=new Metrics(watched)) {
                        for(int n=0;!token.IsCancellationRequested;n++) {
                            Sample frame;
                            try{frame=meter.Read();}catch{frame=new Sample();}
                            if(token.IsCancellationRequested || Dispatcher.HasShutdownStarted)return;
                            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                                if(token.IsCancellationRequested || meterSource!=owner || !IsVisible)return;
                                bool statusChanged=recent==null || recent.GpuShares!=frame.GpuShares ||
                                    Enumerable.Range(0,3).Any(i=>(recent.Load[i]<0)!=(frame.Load[i]<0));
                                recent=frame;PaintSample();
                                if(statusChanged)Health(Master.Read());
                            }));
                            if(token.WaitHandle.WaitOne(n==0?460:1300))break;
                        }
                    }
                } finally {owner.Dispose();}
            });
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
            var strip=Columns(0,7,0,7,0);strip.Margin=new Thickness(0,0,0,8);
            for(int i=0;i<3;i++) {
                int j=i;string tint=ResourceTints[j];
                var row=Columns(45,0);row.HorizontalAlignment=HorizontalAlignment.Center;
                var dial=new Grid{Height=40,Width=40};
                dial.Children.Add(new Ellipse{Width=36,Height=36,Stroke=B(Line),StrokeThickness=3});
                var sweep=new Path{Stroke=B(tint),StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                dial.Children.Add(sweep);dial.Children.Add(Glyph(ResourceGlyph[i],tint,19));Place(row,0,dial);
                var values=new StackPanel{Width=58,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center};
                values.Children.Add(Label(ResourceNames[i],11,Dim,true));
                var value=Label("–",18,White,true);values.Children.Add(value);
                Place(row,1,values);
                var tile=ActionButton(row,"Select "+ResourceNames[j]+" usage",()=>SelectMetric(j),Cell,Line);
                tile.MouseLeave+=delegate{if(j==selectedMetric)tile.BorderBrush=B(tint);};
                tile.IsKeyboardFocusedChanged+=delegate{if(j==selectedMetric)tile.BorderBrush=B(tint);};
                tile.Height=56;
                gauges[i]=new Gauge{Number=value,Sweep=sweep,Tile=tile};Place(strip,2*i,tile);
            }
            body.Children.Add(strip);PaintSample();
        }
        void PaintSample() {
            var data=recent??new Sample();
            PaintShares(data);
            if(gauges==null)return;
            for(int i=0;i<3;i++){
                var g=gauges[i];g.Number.Text=Pct(data.Load[i]);g.Sweep.Data=Ring(data.Load[i]);
                if(i==selectedMetric)g.Tile.BorderBrush=B(ResourceTints[i]);
                g.Tile.ToolTip=i==1 && data.RamTotal>0?Bytes(data.RamUsed)+" in use of "+Bytes(data.RamTotal):
                    i==2 && data.Engine!=""?data.Engine=="NVIDIA"?"NVIDIA GPU usage":"Busiest GPU engine · "+data.Engine:"Total "+ResourceNames[i]+" use";
                AutomationProperties.SetName(g.Tile,ResourceNames[i]+" "+g.Number.Text);
            }
        }
    }
}

