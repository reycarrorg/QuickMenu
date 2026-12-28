using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QuickMenu {
    internal static class PanelMotion {
        internal static FrameworkElement Open(FrameworkElement child,bool animate,double startHeight=0) {
            return new MotionHost(child,animate,startHeight);
        }
        internal static bool Close(FrameworkElement element,Action whenDone) {
            var host=element as MotionHost;
            return host!=null && host.Collapse(whenDone);
        }

        // Keep the controls at their natural size and reveal them through a clip.
        // Only this wrapper's height changes, so neighbouring rows move with it.
        sealed class MotionHost : Decorator {
            static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(
                "Progress",typeof(double),typeof(MotionHost),new FrameworkPropertyMetadata(1d,
                FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange,
                (element,args)=>((MotionHost)element).Fade((double)args.NewValue)));
            double Progress {get{return (double)GetValue(ProgressProperty);}}
            double fromHeight,fromOpacity;
            bool waiting,closing;
            int generation;

            internal MotionHost(FrameworkElement panel,bool animate,double startHeight) {
                Child=panel;
                ClipToBounds=true;
                fromHeight=Math.Max(0,startHeight);
                waiting=animate;
                if(animate)Loaded+=OnLoaded;
                Unloaded+=OnUnloaded;
            }
            bool CanAnimate {
                get{return IsVisible && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast &&
                    PresentationSource.FromVisual(this)!=null;}
            }
            protected override Size MeasureOverride(Size available) {
                Child.Measure(new Size(available.Width,double.PositiveInfinity));
                Size wanted=Child.DesiredSize;
                // Disconnected preview renders must always see the final layout.
                double t=waiting && CanAnimate?0:Progress;
                return new Size(wanted.Width,fromHeight*(1-t)+(closing?0:wanted.Height*t));
            }
            protected override Size ArrangeOverride(Size size) {
                // When two cards share a row, stretch both backgrounds to the taller card.
                Child.Arrange(new Rect(0,-8*(1-Opacity),size.Width,Math.Max(size.Height,Child.DesiredSize.Height)));
                return size;
            }
            void Fade(double t) {Opacity=closing?fromOpacity*(1-t):t;}
            void OnLoaded(object sender,RoutedEventArgs args) {
                Loaded-=OnLoaded;waiting=false;
                if(!closing && CanAnimate)Run(210,null);
                else InvalidateMeasure();
            }
            internal bool Collapse(Action done) {
                if(closing)return true;
                if(!IsLoaded || !CanAnimate || ActualHeight<=0)return false;
                // A second click can reverse a reveal at any intermediate height.
                fromHeight=ActualHeight;fromOpacity=Opacity;
                closing=true;IsHitTestVisible=false;
                Run(145,done);return true;
            }
            void Run(int ms,Action done) {
                int id=++generation;
                var tween=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){
                    EasingFunction=new CubicEase{EasingMode=closing?EasingMode.EaseInOut:EasingMode.EaseOut}
                };
                tween.Completed+=delegate{
                    if(id!=generation)return;
                    generation++;
                    BeginAnimation(ProgressProperty,null);
                    if(!IsLoaded || PresentationSource.FromVisual(this)==null)return;
                    if(closing){if(done!=null)done();}
                    else BringIntoView();
                };
                BeginAnimation(ProgressProperty,tween,HandoffBehavior.SnapshotAndReplace);
            }
            void OnUnloaded(object sender,RoutedEventArgs args) {
                // A tab change or palette refresh supersedes any deferred close.
                generation++;closing=false;IsHitTestVisible=true;
                BeginAnimation(ProgressProperty,null);
                Opacity=1;
            }
        }
    }
}
