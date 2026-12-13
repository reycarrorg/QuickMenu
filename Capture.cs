using System;
using System.IO;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using D=System.Drawing;
using F=System.Windows.Forms;
using System.Drawing.Imaging;
using System.Windows.Automation;

namespace QuickMenu {
    internal enum Shot { Area, Window, Display, All }
    internal sealed class ShotOptions {
        internal bool Copy=true,Save=true;
        internal string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"Screenshots");
        static readonly string file=Path.Combine(Desktop.Local,"QuickMenu","screenshots.txt");
        internal void Load(){
            try {
                var lines=File.ReadAllLines(file);
                if(lines.Length!=3 || !Path.IsPathRooted(lines[0]))return;
                Folder=lines[0];Copy=lines[1]=="1";Save=lines[2]=="1";if(!Save && !Copy)Copy=true;
            }catch{}
        }
        internal void Toggle(bool copy){
            if(copy){Copy=!Copy;if(!Copy)Save=true;}
            else {Save=!Save;if(!Save)Copy=true;}
        }
        internal void Store(){
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file,new[]{Folder,Copy?"1":"0",Save?"1":"0"});
        }
        internal string SaveImage(D.Bitmap bitmap){
            Directory.CreateDirectory(Folder);
            string stamp=DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss.fff");
            string name=Path.Combine(Folder,"Quick Menu "+stamp+".png");
            if(File.Exists(name))name=Path.Combine(Folder,"Quick Menu "+stamp+" "+Guid.NewGuid().ToString("N").Substring(0,6)+".png");
            using(var stream=new FileStream(name,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                bitmap.Save(stream,ImageFormat.Png);
            return name;
        }
    }
    // The selection overlay appears only after an explicit capture action. Esc/right click cancels.
    internal sealed class FramePicker:F.Form {
        [StructLayout(LayoutKind.Sequential)] struct Box {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(D.Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint kind);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box bounds);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int item,out Box value,int size);
        readonly bool window;
        readonly D.Rectangle desktop;
        D.Point from,at;
        bool started;
        internal FramePicker(D.Rectangle screen,bool selectWindow,D.Bitmap frozen){
            desktop=screen;window=selectWindow;FormBorderStyle=F.FormBorderStyle.None;StartPosition=F.FormStartPosition.Manual;
            Bounds=screen;TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;KeyPreview=true;
            AutoScaleMode=F.AutoScaleMode.None;Cursor=F.Cursors.Cross;BackgroundImage=frozen;BackgroundImageLayout=F.ImageLayout.None;
        }
        protected override void OnShown(EventArgs e) {
            base.OnShown(e);Bounds=desktop;Activate();at=PointToClient(F.Cursor.Position);Invalidate();
        }
        protected override void OnKeyDown(F.KeyEventArgs e){if(e.KeyCode==F.Keys.Escape)DialogResult=F.DialogResult.Cancel;}
        protected override void OnMouseDown(F.MouseEventArgs e){
            if(e.Button!=F.MouseButtons.Left){DialogResult=F.DialogResult.Cancel;return;}
            Capture=true;started=true;from=at=e.Location;Invalidate();
        }
        protected override void OnMouseMove(F.MouseEventArgs e){at=e.Location;Invalidate();}
        protected override void OnMouseUp(F.MouseEventArgs e){
            if(!started || e.Button!=F.MouseButtons.Left)return;
            at=e.Location;Capture=false;DialogResult=F.DialogResult.OK;
        }
        internal static D.Rectangle Area(D.Point start,D.Point end,D.Size size) {
            var rect=D.Rectangle.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Max(start.X,end.X),Math.Max(start.Y,end.Y));
            return D.Rectangle.Intersect(rect,new D.Rectangle(D.Point.Empty,size));
        }
        protected override void OnPaint(F.PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;var target=Area(from,at,ClientSize);
            using(var shade=new D.SolidBrush(D.Color.FromArgb(64,5,13,19)))g.FillRectangle(shade,ClientRectangle);
            string instruction=window?"Click a window":started?target.Width+" × "+target.Height:"Drag to select";
            if(started && !window && target.Width>0 && target.Height>0) {
                g.DrawImage(BackgroundImage,target,target,D.GraphicsUnit.Pixel);
                using(var pen=new D.Pen(D.Color.FromArgb(91,226,255),2))g.DrawRectangle(pen,target);
            }
            var label=new D.Rectangle(Math.Max(2,Math.Min(Width-225,at.X+16)),Math.Max(2,Math.Min(Height-40,at.Y+18)),220,33);
            using(var fill=new D.SolidBrush(D.Color.FromArgb(12,24,37)))g.FillRectangle(fill,label);
            F.TextRenderer.DrawText(g,instruction+"    ·    Esc to cancel",Font,label,D.Color.White,F.TextFormatFlags.HorizontalCenter|F.TextFormatFlags.VerticalCenter);
        }
        internal D.Rectangle Pick(){
            if(ShowDialog()!=F.DialogResult.OK)return D.Rectangle.Empty;
            if(!window)return Area(from,at,desktop.Size);
            var pt=new D.Point(desktop.Left+at.X,desktop.Top+at.Y);
            var h=GetAncestor(WindowFromPoint(pt),2);
            Box box;
            if(h==IntPtr.Zero || (DwmGetWindowAttribute(h,9,out box,16)!=0 && !GetWindowRect(h,out box)))return D.Rectangle.Empty;
            var bounds=D.Rectangle.Intersect(desktop,D.Rectangle.FromLTRB(box.Left,box.Top,box.Right,box.Bottom));
            bounds.Offset(-desktop.X,-desktop.Y);return bounds;
        }
    }
    internal partial class Palette {
        readonly ShotOptions shots=new ShotOptions();
        Button TextAction(string text,string help,Action action,bool on=false) {
            var label=Label(text,12.5,on?Mint:Dim,true);label.HorizontalAlignment=HorizontalAlignment.Center;
            var b=ActionButton(label,help,action,on?"#16352F":Panel,on?"#377866":Panel);b.Height=26;b.ToolTip=help;
            b.Margin=new Thickness(2,0,0,0);return b;
        }
        void ShotControls() {
            var row=Columns(0,77,71,95,33);row.Margin=new Thickness(1,8,0,6);
            Place(row,0,Label("SCREENSHOT",11.5,Dim,true));
            Place(row,1,TextAction(shots.Save?"✓ Save":"Save","Save a PNG",()=>ChangeDestination(false),shots.Save));
            Place(row,2,TextAction(shots.Copy?"✓ Copy":"Copy","Copy the image to the clipboard",()=>ChangeDestination(true),shots.Copy));
            Place(row,3,TextAction("Folder…","Change save location\n"+shots.Folder,PickFolder));
            var folder=Small("folder","Open "+shots.Folder,OpenShots);folder.Width=folder.Height=28;Place(row,4,folder);
            body.Children.Add(row);
            var modes=Columns(0,7,0,7,0,7,0);
            string[] symbols={"snip","window","screen","wide"};
            string[] tips={"Drag a rectangle","Click a window to capture its visible bounds","Capture the display containing Quick Menu","Capture all displays together"};
            for(int i=0;i<4;i++) {
                Shot choice=(Shot)i;
                var face=Columns(26,-1);face.HorizontalAlignment=HorizontalAlignment.Center;
                Place(face,0,Glyph(symbols[i],"#C6B2FF",18));Place(face,1,Label(i==3?"All screens":choice.ToString(),13,White,true));
                var b=ActionButton(face,tips[i],()=>TakeShot(choice));b.Height=39;b.ToolTip=tips[i];
                Place(modes,i*2,b);
            }
            body.Children.Add(modes);
        }
        void ChangeDestination(bool copy) {
            shots.Toggle(copy);if(!testing)shots.Store();Home();
        }
        void PickFolder() {
            if(testing)return;
            StopTimeout();busy=true;
            try {
                using(var picker=new F.FolderBrowserDialog {Description="Save Quick Menu screenshots here",SelectedPath=Directory.Exists(shots.Folder)?shots.Folder:Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),ShowNewFolderButton=true}){
                    if(picker.ShowDialog(new ParentWindow(handle))==F.DialogResult.OK) {
                        shots.Folder=picker.SelectedPath;shots.Save=true;shots.Store();
                    }
                }
            }finally{busy=false;Activate();Home();}
        }
        sealed class ParentWindow:F.IWin32Window {
            public IntPtr Handle{get;private set;}
            public ParentWindow(IntPtr h){Handle=h;}
        }
        void OpenShots() {
            if(testing)return;
            Directory.CreateDirectory(shots.Folder);SystemPage(shots.Folder);
        }
        async void TakeShot(Shot mode) {
            if(testing || busy)return;
            var bounds=mode==Shot.Display?F.Screen.FromHandle(handle).Bounds:F.SystemInformation.VirtualScreen;
            bool restore=pinned,showWidget=widget!=null && widget.IsVisible;
            if(showWidget)widget.Hide();
            Dismiss();busy=true;
            string note="";
            try {
                await Task.Delay(185);
                if(closing)return;
                using(var frame=new D.Bitmap(bounds.Width,bounds.Height,PixelFormat.Format24bppRgb)) {
                    using(var dc=D.Graphics.FromImage(frame))dc.CopyFromScreen(bounds.Location,D.Point.Empty,bounds.Size,D.CopyPixelOperation.SourceCopy);
                    var rect=new D.Rectangle(D.Point.Empty,bounds.Size);
                    if(mode==Shot.Area || mode==Shot.Window) {
                        using(var pick=new FramePicker(bounds,mode==Shot.Window,frame))rect=pick.Pick();
                    }
                    if(rect.Width<2 || rect.Height<2)return;
                    using(var image=frame.Clone(rect,PixelFormat.Format24bppRgb)) {
                        bool saved=false,copied=false;
                        if(shots.Save)try {await Task.Run(()=>shots.SaveImage(image));saved=true;}catch{}
                        if(shots.Copy)try {
                            var content=new F.DataObject();content.SetImage(image);
                            F.Clipboard.SetDataObject(content,true,5,45);copied=true;
                        }catch{}
                        if(shots.Save&&!saved)note=copied?"Copied. Check the save folder.":"Could not save. Check the folder.";
                        else if(shots.Copy&&!copied)note=saved?"Saved. Clipboard busy.":"Clipboard busy. Try again.";
                        else if(restore)note=saved?(copied?"Screenshot saved and copied":"Screenshot saved"):"Screenshot copied";
                    }
                }
            }catch(Exception){note="Capture unavailable. Try another display or mode.";}
            finally{
                busy=false;
                if(!closing && showWidget && widget!=null){widget.ShowActivated=false;widget.Show();widget.ShowActivated=true;}
                if(!closing && (restore || note!="")){
                    Open();if(note!="")Home(note);
                }
            }
        }
    }
}
