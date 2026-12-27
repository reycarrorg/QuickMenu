// Calls the production overrides directly on hidden HWNDs. All pixels are generated
// in memory, all pointer/key events are synthetic method arguments. No activation,
// mouse capture, desktop readback, clipboard, SendInput or Pick/ShowDialog.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using QuickMenu;
internal static class OverlayCheck {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    const BindingFlags Priv=BindingFlags.Instance|BindingFlags.NonPublic;
    static int compared,dirty,empty,dragged,mismatches;
    static Bitmap Pattern(Size size,int dpi){
        var bm=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
        bm.SetResolution(dpi,dpi);
        var data=bm.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.WriteOnly,bm.PixelFormat);
        try{
            var bytes=new byte[data.Stride*size.Height];
            new Random(124).NextBytes(bytes);
            Marshal.Copy(bytes,0,data.Scan0,bytes.Length);
        }finally{bm.UnlockBits(data);}
        return bm;
    }
    static void Ensure(bool value,string note){if(!value)throw new Exception(note);}
    sealed class Probe:IDisposable {
        internal readonly Form form;
        readonly MethodInfo background,paint,move,mouseDown,key;
        internal readonly Bitmap buffer;
        internal readonly Rectangle full;
        internal Rectangle damage;
        internal int calls;
        internal Probe(Form f,int dpi,Size size){
            form=f;
            f.ClientSize=size;
            var handle=f.Handle;
            Ensure(handle!=IntPtr.Zero && !f.Visible && GetForegroundWindow()!=handle && f.ClientSize==size,"hidden geometry "+f.ClientSize+" "+size+" "+f.Visible+" "+f.Focused+" "+handle);
            full=f.ClientRectangle;
            buffer=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb);
            buffer.SetResolution(dpi,dpi);
            var t=f.GetType();
            background=t.GetMethod("OnPaintBackground",Priv);
            paint=t.GetMethod("OnPaint",Priv);
            move=t.GetMethod("OnMouseMove",Priv);
            mouseDown=t.GetMethod("OnMouseDown",Priv);
            key=t.GetMethod("OnKeyDown",Priv);
            f.Invalidated+=delegate(object o,InvalidateEventArgs e){calls++;damage=e.InvalidRect;};
        }
        internal void Start(Point pt){
            // Seed drag fields without asking Windows for mouse capture.
            var t=form.GetType();
            t.GetField("from",Priv).SetValue(form,pt);
            t.GetField("started",Priv).SetValue(form,true);
        }
        internal void Move(Point pt){
            damage=Rectangle.Empty;calls=0;
            move.Invoke(form,new object[]{new MouseEventArgs(MouseButtons.None,0,pt.X,pt.Y,0)});
        }
        internal void Cancel(){
            key.Invoke(form,new object[]{new KeyEventArgs(Keys.Escape)});
            Ensure(form.DialogResult==DialogResult.Cancel,"Escape");
            form.DialogResult=DialogResult.None;
            mouseDown.Invoke(form,new object[]{new MouseEventArgs(MouseButtons.Right,1,0,0,0)});
            Ensure(form.DialogResult==DialogResult.Cancel,"Right click");
        }
        internal void Paint(Rectangle rc){
            if(rc.IsEmpty)return;
            using(var g=Graphics.FromImage(buffer))
            using(var e=new PaintEventArgs(g,rc)){
                g.SetClip(rc);
                background.Invoke(form,new object[]{e});
                paint.Invoke(form,new object[]{e});
            }
        }
        internal byte[] Pixels(){
            var data=buffer.LockBits(full,ImageLockMode.ReadOnly,buffer.PixelFormat);
            try {
                var bytes=new byte[data.Stride*full.Height];Marshal.Copy(data.Scan0,bytes,0,bytes.Length);
                return bytes;
            }finally{buffer.UnlockBits(data);}
        }
        public void Dispose(){
            Ensure(!form.Visible && GetForegroundWindow()!=form.Handle && !form.Capture,"visible or captured");
            form.Dispose();buffer.Dispose();
        }
    }
    static void Compare(Probe before,Probe after,string trial){
        byte[] a=before.Pixels(),b=after.Pixels();
        for(int i=0;i<a.Length;i+=4)if(a[i]!=b[i] || a[i+1]!=b[i+1] || a[i+2]!=b[i+2]){
            if(mismatches++<6)Console.Error.WriteLine(trial+" RGB mismatch at "+(i/4%before.full.Width)+","+(i/4/before.full.Width));
            break;
        }
        compared++;
    }
    static void Case(bool window,Point origin,Size size,int dpi,int offset,int sourceDpi=0){
        var desktop=new Rectangle(origin,size);
        using(var src=Pattern(new Size(size.Width+offset,size.Height+offset),sourceDpi==0?dpi:sourceDpi))
        using(var before=new Probe(new OriginalPicker(desktop,window,src),dpi,size))
        using(var after=new Probe(new FramePicker(desktop,window,src),dpi,size)){
            Ensure(before.form.Bounds.Location==after.form.Bounds.Location &&
                after.form.Bounds.Location==origin,"origin "+origin+" != "+after.form.Bounds.Location);
            var tag=sourceDpi+" -> "+dpi+"dpi at "+origin+" window="+window+" delta="+offset;
            Point prev=Point.Empty;
            before.Paint(before.full);after.Paint(after.full);Compare(before,after,tag+" full");
            foreach(bool started in new[]{false,true}){
                if(started){before.Start(new Point(72,45));after.Start(new Point(72,45));}
                foreach(var pt in new[]{new Point(4,3),new Point(13,7),new Point(13,7),new Point(size.Width-1,size.Height-1),
                        new Point(size.Width,size.Height),new Point(98,102),new Point(-20,220),new Point(-1,-8),Point.Empty}){
                    before.Move(pt);after.Move(pt);
                    Rectangle rc=FramePicker.MoveDamage(prev,pt,size,started,window);
                    Ensure(after.damage==rc && after.calls==(rc.IsEmpty?0:1),"invalidated "+after.damage+" expected "+rc+" calls="+after.calls);
                    if(started && !window){Ensure(rc==after.full,"drag");dragged++;}
                    if(rc.IsEmpty)empty++;else dirty++;
                    before.Paint(before.full);after.Paint(rc);
                    Compare(before,after,tag+" "+prev+" to "+pt+" drag="+started+" clip="+rc);
                    prev=pt;
                }
                var expose=new Rectangle(243,97,111,52);
                after.Paint(expose);
                Compare(before,after,tag+" independent expose");
            }
            before.Cancel();after.Cancel();
            Ensure(FramePicker.Area(new Point(size.Width+50,55),new Point(-5,-5),size)==new Rectangle(0,0,size.Width,55),"reverse clipped rectangle");
        }
    }
    static void Time(bool slow,Size size){
        var desktop=new Rectangle(Point.Empty,size);
        using(var src=Pattern(size,96))
        using(var p=new Probe(slow?(Form)new OriginalPicker(desktop,false,src):new FramePicker(desktop,false,src),96,size)){
            p.Paint(p.full);
            foreach(string kind in new[]{"step","jump","drag"}){
                if(kind=="drag")p.Start(new Point(31,51));
                var samples=new double[21];
                for(int i=-3;i<samples.Length;i++){
                    var at=kind=="step"?new Point(104+9*i,84+i*4):((i&1)==0?new Point(size.Width-1,size.Height-1):Point.Empty);
                    long start=Stopwatch.GetTimestamp();
                    p.Move(at);p.Paint(p.damage);
                    double elapsed=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
                    if(i>=0)samples[i]=elapsed;
                }
                Array.Sort(samples);
                Console.WriteLine("{0},{1},{2},{3},{4:F4},{5:F4}",slow?"before":"after",size.Width,kind,samples.Length,samples[10],samples[19]);
            }
        }
    }
    [STAThread] static int Main(string[] args){
        try {
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            if(args.Length>0){
                Console.WriteLine("build,width,motion,samples,p50_ms,p95_ms");
                foreach(var size in new[]{new Size(1920,1080),new Size(3840,2160)})foreach(bool slow in new[]{true,false})Time(slow,size);
                return 0;
            }
            foreach(bool window in new[]{false,true})foreach(int dpi in new[]{96,120,144,192})foreach(int offset in new[]{0,-17,23})
                Case(window,new Point(-812,1440),new Size(513,311),dpi,offset);
            foreach(int dpi in new[]{120,144,192})foreach(int delta in new[]{0,-17,23}){
                Case(false,new Point(-812,-43),new Size(513,311),dpi,delta,96);
                Case(true,new Point(-812,-43),new Size(513,311),96,delta,dpi);
            }
            Case(false,new Point(0,0),new Size(1920,1080),96,0);
            Case(true,new Point(-1920,-1080),new Size(513,311),96,0);
            Console.WriteLine("frames={0} RGB mismatches={1} invalidations={2} stationary={3} drag={4}",compared,mismatches,dirty,empty,dragged);
            return mismatches>0?1:0;
        } catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
