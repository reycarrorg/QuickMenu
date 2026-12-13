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
    internal sealed class TimerOutline : FrameworkElement {
        double level;
        Brush tone;
        public TimerOutline(){IsHitTestVisible=false;SnapsToDevicePixels=false;}
        internal void Update(double part,Brush color) {
            part=Math.Max(0,Math.Min(1,part));
            if(level==part && tone==color)return;
            level=part;tone=color;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc) {
            if(level<.0001 || ActualWidth<50 || ActualHeight<50 || tone==null)return;
            const double pad=1.25,r=18,stroke=2.15;
            double right=ActualWidth-pad,bottom=ActualHeight-pad,mid=ActualWidth/2;
            var shape=new StreamGeometry();var arc=new Size(r,r);
            using(var g=shape.Open()) {
                g.BeginFigure(new Point(mid,pad),false,false);
                g.LineTo(new Point(right-r,pad),true,false);
                g.ArcTo(new Point(right,r+pad),arc,0,false,SweepDirection.Clockwise,true,false);
                g.LineTo(new Point(right,bottom-r),true,false);
                g.ArcTo(new Point(right-r,bottom),arc,0,false,SweepDirection.Clockwise,true,false);
                g.LineTo(new Point(pad+r,bottom),true,false);
                g.ArcTo(new Point(pad,bottom-r),arc,0,false,SweepDirection.Clockwise,true,false);
                g.LineTo(new Point(pad,r+pad),true,false);
                g.ArcTo(new Point(pad+r,pad),arc,0,false,SweepDirection.Clockwise,true,false);
                g.LineTo(new Point(mid,pad),true,false);
            }
            double length=2*(right+bottom-2*pad-4*r)+2*Math.PI*r;
            var pen=new Pen(tone,stroke){DashCap=PenLineCap.Round,DashStyle=new DashStyle(new[]{length*level/stroke,length/stroke+2},0)};
            pen.Freeze();shape.Freeze();dc.DrawGeometry(null,pen,shape);
        }
    }
    internal partial class Palette {
        readonly TimerOutline outline=new TimerOutline();
        readonly DispatcherTimer outlineTick=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
        internal static double Remaining(int ms,long elapsed){return ms<=0?0:Math.Max(0,Math.Min(1,1-elapsed/(double)ms));}
        void ShowTime() {
            double remaining=Remaining(limitMs,inactivity.ElapsedMilliseconds);
            outline.Update(remaining,B(remaining<.2?"#C6B2FF":Mint));
        }
        readonly DispatcherTimer volumeWrite=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(22)};
        string pendingSlider;
        int pendingLevel;
        void QueueVolume(Fader f) {
            if(syncing || (testing && !ExampleMode) || busy || bank==null)return;
            int n=(int)Math.Round(f.Slider.Value);
            f.Percent.Text=n+"%";
            if(!f.Slider.IsMouseCaptured){EditVolume(f.Key,n);return;}
            pendingSlider=f.Key;pendingLevel=n;
            if(!volumeWrite.IsEnabled)volumeWrite.Start();
        }
        void CommitVolume(){
            volumeWrite.Stop();
            string key=pendingSlider;pendingSlider=null;
            if(key!=null)EditVolume(key,pendingLevel);
        }
        void InitInteraction() {
            volumeWrite.Tick+=delegate{CommitVolume();};
            outlineTick.Tick+=delegate{ShowTime();};
        }
    }
}
