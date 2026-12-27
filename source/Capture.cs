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
        static string file {get{return Path.Combine(AppData.Folder,"screenshots.txt");}}
        internal bool Blocked { get; private set; }
        bool firstWrite;
        internal void Load(){
            Blocked=true;
            try {
                var lines=File.ReadAllLines(file);
                if(lines.Length!=3 || !Path.IsPathRooted(lines[0]) || Path.GetPathRoot(lines[0]).Length<3 ||
                   (lines[1]!="1" && lines[1]!="0") || (lines[2]!="1" && lines[2]!="0") ||
                   (lines[1]=="0" && lines[2]=="0"))return;
                Folder=Path.GetFullPath(lines[0]);Copy=lines[1]=="1";Save=lines[2]=="1";
                firstWrite=false;Blocked=false;
            } catch(FileNotFoundException){firstWrite=true;Blocked=false;}
              catch(DirectoryNotFoundException){firstWrite=true;Blocked=false;}
              catch(IOException){} catch(UnauthorizedAccessException){} catch(System.Security.SecurityException){}
              catch(ArgumentException){} catch(NotSupportedException){}
        }
        internal void Toggle(bool copy){
            if(copy){Copy=!Copy;if(!Copy)Save=true;}
            else {Save=!Save;if(!Save)Copy=true;}
        }
        internal bool TryStore(string folder,bool copy,bool save){
            if(Blocked || (!copy && !save))return false;
            var values=new[]{folder,copy?"1":"0",save?"1":"0"};
            // Publish before changing the live destinations. Never silently enable
            // clipboard access or start saving to a folder after a failed change.
            try {
                if(firstWrite)PreferencesFile.WriteNew(file,values);
                else PreferencesFile.WriteAtomic(file,values);
            } catch(IOException){if(firstWrite && File.Exists(file))Blocked=true;return false;}
              catch(UnauthorizedAccessException){return false;}
              catch(System.Security.SecurityException){return false;}
            firstWrite=false;Folder=folder;Copy=copy;Save=save;
            return true;
        }
        internal bool TryToggle(bool copy){
            var next=(ShotOptions)MemberwiseClone();
            next.Toggle(copy);
            return TryStore(next.Folder,next.Copy,next.Save);
        }
        internal string SaveImage(D.Bitmap bitmap){
            Directory.CreateDirectory(Folder);
            string stamp=DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss.fff",System.Globalization.CultureInfo.InvariantCulture);
            string name=Path.Combine(Folder,"Quick Menu "+stamp+".png");
            string unique=Guid.NewGuid().ToString("N");
            string temp=Path.Combine(Folder,".QuickMenu-"+unique+".tmp");
            bool created=false;
            try {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;
                    bitmap.Save(stream,ImageFormat.Png);
                    stream.Flush(true);
                }
                if(File.Exists(name))name=Path.Combine(Folder,"Quick Menu "+stamp+" "+unique.Substring(0,6)+".png");
                File.Move(temp,name);
                created=false;
                return name;
            }finally{if(created)try{File.Delete(temp);}catch{}}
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
        internal static D.Rectangle HintBounds(D.Point point,D.Size size) {
            return new D.Rectangle(Math.Max(2,Math.Min(size.Width-225,point.X+16)),
                Math.Max(2,Math.Min(size.Height-40,point.Y+18)),220,33);
        }
        internal static D.Rectangle MoveDamage(D.Point before,D.Point after,D.Size size,bool dragging,bool window) {
            var bounds=new D.Rectangle(D.Point.Empty,size);
            // During an area drag the selection and its border change too.
            if(dragging && !window)return bounds;
            var previous=HintBounds(before,size);
            var next=HintBounds(after,size);
            if(previous==next)return D.Rectangle.Empty;
            return D.Rectangle.Intersect(bounds,D.Rectangle.Union(previous,next));
        }
        protected override void OnMouseMove(F.MouseEventArgs e){
            var dirty=MoveDamage(at,e.Location,ClientSize,started,window);
            at=e.Location;
            if(!dirty.IsEmpty)Invalidate(dirty);
        }
        protected override void OnMouseUp(F.MouseEventArgs e){
            if(!started || e.Button!=F.MouseButtons.Left)return;
            at=e.Location;Capture=false;DialogResult=F.DialogResult.OK;
        }
        internal static D.Rectangle Area(D.Point start,D.Point end,D.Size size) {
            var rect=D.Rectangle.FromLTRB(Math.Min(start.X,end.X),Math.Min(start.Y,end.Y),Math.Max(start.X,end.X),Math.Max(start.Y,end.Y));
            return D.Rectangle.Intersect(rect,new D.Rectangle(D.Point.Empty,size));
        }
        // Keep ImageLayout.None anchored to the desktop origin on partial repaints.
        // Supplying just the clip to the framework can shift the source image.
        internal static void PaintFrozen(D.Graphics g,D.Image image,D.Rectangle clip) {
            g.DrawImage(image,clip,clip,D.GraphicsUnit.Pixel);
        }
        protected override void OnPaintBackground(F.PaintEventArgs e){
            var image=BackgroundImage;
            if(image==null || image.Size!=ClientSize){
                // A display change can resize the overlay after capture.
                // Retain the full image origin even for a partial expose.
                var state=e.Graphics.Save();
                try {
                    e.Graphics.SetClip(e.ClipRectangle,D.Drawing2D.CombineMode.Intersect);
                    using(var aligned=new F.PaintEventArgs(e.Graphics,ClientRectangle))
                        base.OnPaintBackground(aligned);
                } finally {e.Graphics.Restore(state);}
                return;
            }
            PaintFrozen(e.Graphics,image,e.ClipRectangle);
        }
        protected override void OnPaint(F.PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;var target=Area(from,at,ClientSize);
            using(var shade=new D.SolidBrush(D.Color.FromArgb(64,5,13,19)))g.FillRectangle(shade,e.ClipRectangle);
            string instruction=window?"Click a window":started?target.Width+" × "+target.Height:"Drag to select";
            if(started && !window && target.Width>0 && target.Height>0) {
                g.DrawImage(BackgroundImage,target,target,D.GraphicsUnit.Pixel);
                using(var pen=new D.Pen(D.Color.FromArgb(91,226,255),2))g.DrawRectangle(pen,target);
            }
            var label=HintBounds(at,ClientSize);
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
        readonly Button[] destinations=new Button[2];
        Button ShotToggle(bool copy){
            bool on=copy?shots.Copy:shots.Save;
            string title=copy?"Copy":"Save";
            string help=(copy?"Copy to clipboard":"Save PNG")+(on?", on":", off");
            var face=Columns(on?19:0,-1);face.HorizontalAlignment=HorizontalAlignment.Center;
            bool solid=SolidSelection(on,PanelKind.Screenshot);
            string ink=solid?"#123830":Mint;
            if(on)Place(face,0,Glyph("check",ink,13));
            Place(face,1,Label(title,13,on?ink:White));
            var button=ActionButton(face,help,()=>ChangeDestination(copy),solid?Mint:on?"#16352F":Cell,
                solid?Mint:on?"#377866":Line,solid?SolidHover():on?"#1B463D":"#293341");
            button.Height=28;button.Margin=new Thickness(2,0,2,0);
            button.ToolTip=help+"\nAt least one destination stays on.";
            destinations[copy?1:0]=button;
            return button;
        }
        void ShotControls() {
            if(shots.Blocked){
                Group("Screenshots");
                Single(Command("Can't read screenshot settings. Retry",delegate{shots.Load();Home();},true));
                return;
            }
            var row=Columns(0,76,76,80,32);row.Margin=new Thickness(0,8,0,4);
            Place(row,0,Label("Screenshots",14,White,true));
            Place(row,1,ShotToggle(false));
            Place(row,2,ShotToggle(true));
            Place(row,3,TextAction("Folder…","Change save location\n"+shots.Folder,PickFolder));
            var folder=Small("folder","Open "+shots.Folder,OpenShots);folder.Width=folder.Height=28;Place(row,4,folder);
            body.Children.Add(row);
            var modes=Columns(0,8,0,8,0,8,0);
            string[] symbols={"snip","window","screen","wide"};
            string[] tips={"Drag a rectangle","Click a window to capture its visible bounds","Capture the display containing Quick Menu","Capture all displays together"};
            for(int i=0;i<4;i++) {
                Shot choice=(Shot)i;
                var face=Columns(24,-1);face.HorizontalAlignment=HorizontalAlignment.Center;
                string label=i==3?"All screens":choice.ToString();
                Place(face,0,Glyph(symbols[i],White,16));Place(face,1,Label(label,13,White));
                var b=ActionButton(face,label+" screenshot",()=>TakeShot(choice));b.Height=36;b.ToolTip=tips[i];
                AutomationProperties.SetHelpText(b,tips[i]);
                Place(modes,i*2,b);
            }
            body.Children.Add(modes);
        }
        void ChangeDestination(bool copy) {
            var index=copy?1:0;
            bool focus=destinations[index].IsKeyboardFocusWithin;
            bool switched=copy?!shots.Save:!shots.Copy;
            bool saved=true;
            if(testing)shots.Toggle(copy);else saved=shots.TryToggle(copy);
            Home(!saved?"Couldn't save. Destinations unchanged.":switched?(copy?"Saving to the folder only":"Copying to the clipboard only"):"");
            if(focus && !shots.Blocked)destinations[index].Focus();
        }
        void PickFolder() {
            if(testing)return;
            StopTimeout();busy=true;
            string status="";
            try {
                using(var picker=new F.FolderBrowserDialog {Description="Save Quick Menu screenshots here",SelectedPath=Directory.Exists(shots.Folder)?shots.Folder:Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),ShowNewFolderButton=true}){
                    if(picker.ShowDialog(new ParentWindow(handle))==F.DialogResult.OK)
                        status=shots.TryStore(picker.SelectedPath,shots.Copy,true)?"Save folder updated":"Couldn't save. Folder unchanged.";
                }
            }finally{busy=false;Activate();Home(status);}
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
            if(testing || busy || shots.Blocked)return;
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
                    if(rect.Width<2 || rect.Height<2){if(rect.Width>0 || rect.Height>0)note="Select a larger area.";return;}
                    using(var image=frame.Clone(rect,PixelFormat.Format24bppRgb)) {
                        bool saved=false,copied=false;
                        if(shots.Save)try {await Task.Run(()=>shots.SaveImage(image));saved=true;}catch{}
                        if(shots.Copy)try {
                            var content=new F.DataObject();content.SetImage(image);
                            F.Clipboard.SetDataObject(content,true,5,45);copied=true;
                        }catch{}
                        if(shots.Save && !saved && shots.Copy && !copied)note="Couldn't save or copy the screenshot.";
                        else if(shots.Save&&!saved)note=copied?"Copied. Check the save folder.":"Could not save. Check the folder.";
                        else if(shots.Copy&&!copied)note=saved?"Saved. Clipboard busy.":"Clipboard busy. Try again.";
                        else if(restore)note=saved?(copied?"Screenshot saved and copied":"Screenshot saved"):"Screenshot copied";
                    }
                }
            }catch(Exception){note="Capture unavailable. Try another display or mode.";}
            finally{
                busy=false;
                if(!closing && showWidget && widget!=null){widget.ShowActivated=false;try{widget.Show();}finally{widget.ShowActivated=true;}}
                if(!closing && (restore || note!="")){
                    Open();if(note!="")Home(note);
                }
            }
        }
    }
}
