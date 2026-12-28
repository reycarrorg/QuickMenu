using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Linq;

namespace QuickMenu {
    // The whole control, including the track, owns the drag until release.
    internal sealed class DirectSlider : Slider {
        internal static double At(double x,double width,double min,double max,double tick) {
            var fraction=Math.Max(0,Math.Min(1,(x-10)/Math.Max(1,width-20)));
            return Math.Max(min,Math.Min(max,min+Math.Round(fraction*(max-min)/tick)*tick));
        }
        void Seek(MouseEventArgs e) {
            Value=At(e.GetPosition(this).X,ActualWidth,Minimum,Maximum,TickFrequency);
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) {
            e.Handled=true;Focus();
            if(CaptureMouse())Seek(e);
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e) {
            if(!IsMouseCaptured)return;
            e.Handled=true;
            if(e.LeftButton==MouseButtonState.Pressed)Seek(e);else ReleaseMouseCapture();
        }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) {
            if(!IsMouseCaptured)return;
            Seek(e);e.Handled=true;ReleaseMouseCapture();
        }
    }
    internal sealed class TimerDot : FrameworkElement {
        internal double Fraction {get;private set;}
        internal bool Pinned {get;private set;}
        Brush accent;
        Brush tone;
        double thickness=2;
        internal double Thickness {
            get{return thickness;}
            set{thickness=Math.Max(1,Math.Min(4,value));InvalidateVisual();}
        }
        internal TimerDot(Brush color){
            Width=Height=16;HorizontalAlignment=HorizontalAlignment.Center;
            VerticalAlignment=VerticalAlignment.Center;IsHitTestVisible=false;SnapsToDevicePixels=false;
            accent=tone=color;Fraction=1;
        }
        internal void SetPinned(bool value){
            if(Pinned==value)return;
            Pinned=value;InvalidateVisual();
        }
        internal void SetNormalBrush(Brush color){
            if(accent==color)return;
            accent=color;InvalidateVisual();
        }
        internal void Update(double part,Brush color) {
            part=Math.Max(0,Math.Min(1,part));
            if(Fraction==part && tone==color)return;
            Fraction=part;tone=color;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            var center=new Point(8,8);
            double r=7.5-thickness/2;
            if(Pinned){
                dc.DrawEllipse(null,new Pen(accent,thickness),center,r,r);
                dc.DrawEllipse(accent,null,center,2.5,2.5);
                return;
            }
            // Only the outer ring counts down. The center dot is reserved for pinning.
            var ring=new Pen(tone,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            if(Fraction>=.9999){dc.DrawEllipse(null,ring,center,r,r);return;}
            dc.PushOpacity(.24);dc.DrawEllipse(null,ring,center,r,r);dc.Pop();
            if(Fraction<=0)return;
            double angle=Fraction*2*Math.PI;
            var arc=new StreamGeometry();
            using(var path=arc.Open()){
                path.BeginFigure(new Point(center.X,center.Y-r),false,false);
                path.ArcTo(new Point(center.X+r*Math.Sin(angle),center.Y-r*Math.Cos(angle)),new Size(r,r),
                    0,Fraction>.5,SweepDirection.Clockwise,true,false);
            }
            arc.Freeze();dc.DrawGeometry(null,ring,arc);
        }
    }
    internal partial class Palette {
        TimerDot timerDot;
        readonly DispatcherTimer dotTick=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
        internal static double Remaining(int ms,long elapsed){return ms<=0?0:Math.Max(0,Math.Min(1,1-elapsed/(double)ms));}
        const double RedThreshold=.35;
        static int TimerStage(double part){return part<=.15?2:part<=RedThreshold?1:0;}
        internal static double AfterPointerMove(double fraction,double seconds) {
            return fraction<=RedThreshold?Math.Min(1,RedThreshold+1/seconds):fraction;
        }
        readonly int[] selections={6,2,2};
        string TimerShade(int stage){return Shade(selections[stage]);}
        string Shade(int id){
            if(SystemParameters.HighContrast)return RGB(SystemColors.HighlightColor);
            switch(id){
                case 1:case 2:return Light?"#C42B1C":"#FF827B";
                case 3:return Accent(1);
                case 4:return Light?"#0067C0":"#6BBDFF";
                case 5:return Accent(2);
                case 6:return "#FFFFFF";
                default:return Accent(styleIndex);
            }
        }
        void ApplyDotColor(){
            if(timerDot==null)return;
            var normal=Solid(TimerShade(0));
            timerDot.SetNormalBrush(normal);
            if(!timedPage)timerDot.Update(onPreferences?1:0,normal);
            // Keep a white ring distinct against pale material and light themes.
            bool edge=Light && selections[0]==6 && !SystemParameters.HighContrast;
            timerDot.Effect=edge?new System.Windows.Media.Effects.DropShadowEffect{
                Color=Colors.Black,Opacity=.82,BlurRadius=2.5,ShadowDepth=0}:null;
        }
        void ShowTime() {
            if(timerDot==null || pinned)return;
            double remaining=Remaining(limitMs,ElapsedIdleMs);
            timerDot.Update(remaining,Solid(TimerShade(TimerStage(remaining))));
        }
        readonly DispatcherTimer volumeWrite=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(22)};
        Fader pendingSlider;
        int pendingLevel;
        bool CurrentFader(Fader f) {
            Fader current;
            return f!=null && faders.TryGetValue(f.Key,out current) && current==f;
        }
        void QueueVolume(Fader f) {
            if(syncing || (testing && !ExampleMode) || busy || bank==null || !CurrentFader(f))return;
            int n=(int)Math.Round(f.Slider.Value);
            f.Percent.Text=n+"%";
            if(!f.Slider.IsMouseCaptured){
                volumeWrite.Stop();pendingSlider=null;
                EditVolume(f.Key,n);return;
            }
            pendingSlider=f;pendingLevel=n;
            if(!volumeWrite.IsEnabled)volumeWrite.Start();
        }
        void CommitVolume(){
            volumeWrite.Stop();
            var f=pendingSlider;pendingSlider=null;
            // A new page can reuse the same session key on a different device.
            if(CurrentFader(f))EditVolume(f.Key,pendingLevel);
        }
        void InitInteraction() {
            volumeWrite.Tick+=delegate{CommitVolume();};
            dotTick.Tick+=delegate{ShowTime();};
        }
    }
}
