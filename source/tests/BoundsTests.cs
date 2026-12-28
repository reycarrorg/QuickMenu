// Compile with the native sources and /main:BoundsTests. No windows, input or system changes.
using System;
using System.Windows;
using Rectangle=System.Drawing.Rectangle;
using QuickMenu;

internal static class BoundsTests {
    static int cases;
    static Point Check(Rectangle area,Point wanted,double w,double h){
        var result=PaletteBounds.Clamp(area,wanted,w,h);
        if(result.X<area.Left+10 || result.Y<area.Top+10 ||
            result.X+Math.Ceiling(w)>area.Right-10 || result.Y+Math.Ceiling(h)>area.Bottom-10 ||
            result!=PaletteBounds.Clamp(area,result,w,h))
            throw new Exception("Unsafe or unstable placement: "+result);
        cases++;return result;
    }
    static void Main(){
        var primary=new Rectangle(0,0,1920,1040);
        var parked=new Point(700,700);
        var initial=Check(primary,parked,512,300);
        if(initial!=parked)throw new Exception("Parked window moved unexpectedly.");
        var expanded=Check(primary,initial,512,800);
        if(expanded!=new Point(700,230))throw new Exception("Expanded window escaped work area.");
        if(Check(primary,expanded,512,300)!=expanded)throw new Exception("Collapse moved a safe window.");
        foreach(var area in new[]{primary,new Rectangle(-2560,-300,2560,1400),
                                  new Rectangle(80,-1080,1920,1020),new Rectangle(1920,0,768,980)})
        foreach(double scale in new[]{1d,1.25,1.5,1.75,2d}){
            double w=Math.Min(512,Math.Floor((area.Width-20)/scale))*scale;
            double max=Math.Floor((area.Height-20)/scale);
            var at=Check(area,new Point(area.Right-25,area.Bottom-15),w,75*scale);
            for(int i=0;i<=32;i++){
                double height=scale*(75+(max-75)*i/32);
                var fit=Check(area,at,w,height);
                if(fit.Y>at.Y || fit.X!=at.X)throw new Exception("Animated expansion jumped.");
                at=fit;
            }
            var top=Check(area,new Point(area.Left-30,area.Top-10),w,max*scale);
            if(top!=new Point(area.Left+10,area.Top+10))throw new Exception("Upper bounds.");
            var fractional=Check(area,new Point(area.Right,area.Bottom),w-.25,max*scale-.2);
            if(Math.Round((fractional.X/scale)*scale)!=fractional.X ||
               Math.Round((fractional.Y/scale)*scale)!=fractional.Y)throw new Exception("DPI conversion.");
        }
        Console.WriteLine("Passed "+cases+" placement cases using simulated monitor coordinates.");
    }
}
