using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace QuickMenu {
    internal partial class Palette {
        FrameworkElement PickerBridge(FrameworkElement picker,Button trigger){
            picker.Margin=new Thickness(0,PickerContour.Gap,0,0);
            var card=picker as Border;
            trigger.ApplyTemplate();
            var tile=trigger.Template.FindName("Base",trigger) as Border;
            if(card==null || tile==null)return picker;

            // Keep the button's content, focus ring and hit area intact. Its sides
            // continue into the picker instead of meeting a second horizontal seam.
            tile.CornerRadius=new CornerRadius(4,4,0,0);
            tile.BorderThickness=new Thickness(1,1,1,0);
            var padding=tile.Padding;
            tile.Padding=new Thickness(padding.Left,padding.Top,padding.Right,padding.Bottom+1);

            var wrapper=new Grid();
            wrapper.Children.Add(new PickerContour(trigger,card.Background));
            card.Background=card.BorderBrush=Brushes.Transparent;
            wrapper.Children.Add(card);
            return wrapper;
        }

        // This layer belongs to the same motion host and scroll viewport as the
        // picker. It has no input surface or layout size of its own.
        sealed class PickerContour : Border {
            internal const double Gap=7;
            readonly Button trigger;
            readonly Brush panelFill;
            double left,right;

            internal PickerContour(Button button,Brush fill){
                trigger=button;panelFill=fill;
                IsHitTestVisible=false;
                SetBinding(BackgroundProperty,new Binding("Background"){Source=button});
                SetBinding(BorderBrushProperty,new Binding("BorderBrush"){Source=button});
                Loaded+=delegate{LayoutUpdated+=Track;Track(null,EventArgs.Empty);};
                Unloaded+=delegate{LayoutUpdated-=Track;};
            }
            bool Locate(){
                if(trigger.ActualWidth<=0 || FindCommonVisualAncestor(trigger)==null)return false;
                // The opening animation moves vertically. Only the real horizontal
                // span of the button matters, including after columns are reordered.
                double x=trigger.TranslatePoint(new Point(),this).X;
                double end=x+trigger.ActualWidth;
                if(Math.Abs(left-x)<.01 && Math.Abs(right-end)<.01)return false;
                left=x;right=end;return true;
            }
            void Track(object sender,EventArgs args){
                if(Locate())InvalidateVisual();
            }
            static Color Tone(SolidColorBrush brush){
                var color=brush.Color;
                color.A=(byte)Math.Round(color.A*brush.Opacity);
                return color;
            }
            Brush Fill(){
                var tile=Background as SolidColorBrush;
                var card=panelFill as SolidColorBrush;
                if(tile==null || card==null || SystemParameters.HighContrast)return panelFill;
                var fade=new LinearGradientBrush(Tone(tile),Tone(card),new Point(0,Gap),new Point(0,Gap+28)){
                    MappingMode=BrushMappingMode.Absolute
                };
                fade.Freeze();return fade;
            }
            protected override void OnRender(DrawingContext dc){
                Locate();
                const double inset=.5,radius=6,top=Gap+inset;
                double width=ActualWidth-inset,bottom=ActualHeight-inset;
                if(width<2*radius || bottom<top+2*radius)return;
                double a=Math.Max(inset,left+inset),b=Math.Min(width,right-inset);
                if(b<=a)return;
                double l=Math.Min(radius,(a-inset)/2),r=Math.Min(radius,(width-b)/2);
                var path=new StreamGeometry();
                using(var pen=path.Open()){
                    // An open figure fills across the neck without stroking its top.
                    pen.BeginFigure(new Point(b,0),true,false);
                    if(r>0){
                        pen.LineTo(new Point(b,top-r),true,false);
                        pen.QuadraticBezierTo(new Point(b,top),new Point(b+r,top),true,false);
                        pen.LineTo(new Point(width-r,top),true,false);
                        pen.QuadraticBezierTo(new Point(width,top),new Point(width,top+r),true,false);
                    }
                    pen.LineTo(new Point(width,bottom-radius),true,false);
                    pen.QuadraticBezierTo(new Point(width,bottom),new Point(width-radius,bottom),true,false);
                    pen.LineTo(new Point(inset+radius,bottom),true,false);
                    pen.QuadraticBezierTo(new Point(inset,bottom),new Point(inset,bottom-radius),true,false);
                    if(l>0){
                        pen.LineTo(new Point(inset,top+l),true,false);
                        pen.QuadraticBezierTo(new Point(inset,top),new Point(inset+l,top),true,false);
                        pen.LineTo(new Point(a-l,top),true,false);
                        pen.QuadraticBezierTo(new Point(a,top),new Point(a,top-l),true,false);
                    }
                    pen.LineTo(new Point(a,0),true,false);
                }
                path.Freeze();
                dc.DrawGeometry(Fill(),new Pen(BorderBrush,1),path);
            }
        }
    }
}
