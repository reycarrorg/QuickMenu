// Synthetic rendering of the FramePicker move path on GDI+ memory surfaces.
// No real window, capture, clipboard, user profile, WM_PAINT or compositor timings.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using QuickMenu;

internal static class PickerScale {
    // Same baseline expressions as 97b23c5 Capture.cs OnPaint.
    static Rectangle OldLabel(Point at,Size size){
        return new Rectangle(Math.Max(2,Math.Min(size.Width-225,at.X+16)),Math.Max(2,Math.Min(size.Height-40,at.Y+18)),220,33);
    }
    static Rectangle Label(Point at,Size size){
#if PARTIAL
        return FramePicker.HintBounds(at,size);
#else
        return OldLabel(at,size);
#endif
    }
    static Rectangle Dirty(Point before,Point after,Size size,bool dragging,bool window){
#if PARTIAL
        return FramePicker.MoveDamage(before,after,size,dragging,window);
#else
        return new Rectangle(Point.Empty,size);
#endif
    }
    static Bitmap Desktop(Size size){
        var source=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(source)){
            g.Clear(Color.FromArgb(43,51,60));
            using(var brush=new SolidBrush(Color.FromArgb(122,75,218)))
                for(int y=0;y<size.Height;y+=43)
                    for(int x=0;x<size.Width;x+=151)g.FillRectangle(brush,x,y,122,18);
        }
        return source;
    }
    // Repaint the clipped pixels of the frozen background and the production
    // overlay operations, using a memory graphics target instead of a screen DC.
    // Use the installed .NET Framework background renderer with ImageLayout.None
    // like FramePicker. Resolve once, outside the timed loop. This belongs to the
    // benchmark only, and a different framework must fail rather than substitute.
    delegate void Background(Graphics g,Image image,Color back,ImageLayout layout,
                             Rectangle bounds,Rectangle clip,Point scroll,RightToLeft rtl);
    static readonly Background BackgroundDraw=(Background)Delegate.CreateDelegate(
        typeof(Background),typeof(ControlPaint).GetMethod("DrawBackgroundImage",
        System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic,
        null,new[]{typeof(Graphics),typeof(Image),typeof(Color),typeof(ImageLayout),
                   typeof(Rectangle),typeof(Rectangle),typeof(Point),typeof(RightToLeft)},null));
    static void Draw(Graphics g, Bitmap source, Rectangle clip, Rectangle label,bool window,bool reference=false){
        if(clip.IsEmpty)return;
        g.SetClip(clip);
        var full=new Rectangle(Point.Empty,source.Size);
#if PARTIAL
        if(!reference)FramePicker.PaintFrozen(g,source,clip);
        else
#endif
        BackgroundDraw(g,source,Color.Black,ImageLayout.None,full,full,Point.Empty,RightToLeft.No);
        using(var shade=new SolidBrush(Color.FromArgb(64,5,13,19)))
            g.FillRectangle(shade,clip);
        using(var fill=new SolidBrush(Color.FromArgb(12,24,37)))g.FillRectangle(fill,label);
        TextRenderer.DrawText(g,(window?"Click a window":"Drag to select")+"    ·    Esc to cancel",
            SystemFonts.DefaultFont,label,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        g.ResetClip();
    }
    static byte[] Pixels(Bitmap b){
        Rectangle r=new Rectangle(Point.Empty,b.Size);
        var image=b.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            byte[] bytes=new byte[image.Stride*b.Height];
            Marshal.Copy(image.Scan0,bytes,0,bytes.Length);
            return bytes;
        } finally{b.UnlockBits(image);}
    }
    static int Check(){
        var size=new Size(513,311);
        var full=new Rectangle(Point.Empty,size);
        int tested=0;
        using(var input=Desktop(size))
        using(var expected=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
        using(var actual=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
        using(var a=Graphics.FromImage(actual))
        using(var b=Graphics.FromImage(expected)){
            foreach(bool window in new[]{false,true}){
                var old=Point.Empty;
                Draw(a,input,full,Label(old,size),window);
                foreach(var at in new[]{Point.Empty,new Point(5,4),new Point(270,33),new Point(510,310),
                     new Point(512,310),new Point(210,160),new Point(-20,40),new Point(-100,-50),
                     new Point(5,40),new Point(22,70),new Point(24,69),new Point(1000,800),Point.Empty}){
                    var rect=Dirty(old,at,size,false,window);
                    if(Label(at,size)!=OldLabel(at,size) || Dirty(old,at,size,true,false)!=full)
                        throw new InvalidOperationException("Label placement or active drag changed");
#if PARTIAL
                    if(Dirty(old,at,size,true,true)!=rect || (Label(old,size)==Label(at,size))!=rect.IsEmpty)
                        throw new InvalidOperationException("Window or stationary damage changed");
#endif
                    Draw(a,input,rect,Label(at,size),window);
                    Draw(b,input,full,OldLabel(at,size),window,true);
                    var left=Pixels(actual);var right=Pixels(expected);
                    for(int j=0;j<left.Length;++j)
                        if((j&3)!=3 && left[j]!=right[j])throw new InvalidOperationException("Dirty redraw changed RGB pixels "+old+" -> "+at+" rect "+rect+" at "+(j/4%size.Width)+","+(j/4/size.Width)+" "+left[j]+" vs "+right[j]);
                    ++tested;old=at;
                }
            }
        }
        return tested;
    }
    static void Pass(Size size,bool jump,int repeat){
        var full=new Rectangle(Point.Empty,size);
        using(var input=Desktop(size))
        using(var buffer=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
        using(var g=Graphics.FromImage(buffer)){
            var before=new Point(112,143);
            Draw(g,input,full,Label(before,size),false);
            double[] times=new double[repeat];
            long area=0;
            for(int i=-3;i<repeat;i++){
                var after=jump ? ((i&1)==0?new Point(size.Width-1,size.Height-1):Point.Empty)
                               :new Point(before.X+9,before.Y+4);
                long t=Stopwatch.GetTimestamp();
                var rect=Dirty(before,after,size,false,false);
                Draw(g,input,rect,Label(after,size),false);
                if(i>=0){
                    times[i]=(Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency;
                    area+=(long)rect.Width*rect.Height;
                }
                before=after;
            }
            Array.Sort(times);
            Console.WriteLine("{0}x{1},{2},{3},{4:F5},{5:F5},{6}",size.Width,size.Height,
                jump?"corner_jump":"pointer_step",repeat,times[(repeat-1)/2],times[(int)Math.Ceiling(repeat*.95)-1],
                area/repeat);
        }
    }
    [STAThread] static void Main(){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        Console.Error.WriteLine(Check()+" pixel comparisons passed");
        Console.WriteLine("frame,motion,iterations,p50_ms,p95_ms,mean_damage_px");
        foreach(var size in new[]{new Size(1920,1080),new Size(3840,2160),new Size(7680,2160)}){
            Pass(size,false,27);
            Pass(size,true,27);
        }
    }
}
