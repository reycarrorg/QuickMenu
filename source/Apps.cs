using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using F=System.Windows.Forms;

namespace QuickMenu {
    internal static class Launcher {
        const string ChatApp="OpenAI.Codex_2p2nqsd0c76g0!App";
        static readonly string DiscordRoot=Path.Combine(Desktop.Local,"Discord");
        static readonly string UbisoftRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"Ubisoft\Ubisoft Game Launcher");
        static string ChatFile() {
            object shell=null,folder=null,item=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                folder=((dynamic)shell).NameSpace("shell:AppsFolder");
                item=((dynamic)folder).ParseName(ChatApp);
                if(item!=null) {
                    string root=(string)((dynamic)item).ExtendedProperty("System.AppUserModel.PackageInstallPath");
                    if(!String.IsNullOrWhiteSpace(root)) {
                        var packaged=Path.Combine(root,@"app\ChatGPT.exe");
                        if(File.Exists(packaged))return packaged;
                    }
                }
            } catch{}finally {
                foreach(var o in new[]{item,folder,shell})if(o!=null && Marshal.IsComObject(o))Marshal.ReleaseComObject(o);
            }
            return Path.Combine(Desktop.Local,@"Programs\ChatGPT\ChatGPT.exe");
        }
        internal static string FileFor(Client app) {
            if(Catalog.Custom(app))return Catalog.PathFor(app);
            switch(app) {
                case Client.Ubisoft:
                    string client=Path.Combine(UbisoftRoot,"UbisoftConnect.exe");
                    return File.Exists(client)?client:Path.Combine(UbisoftRoot,"upc.exe");
                case Client.Discord:
                    if(!Directory.Exists(DiscordRoot))return null;
                    return Directory.GetDirectories(DiscordRoot,"app-*").Select(x=>Path.Combine(x,"Discord.exe"))
                        .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                case Client.Steam:return Desktop.SteamPath;
                case Client.ChatGPT:return ChatFile();
                default:throw new ArgumentOutOfRangeException();
            }
        }
        internal static string Name(Client app){return Catalog.Custom(app)?Catalog.Display(Catalog.PathFor(app)):app==Client.Ubisoft?"Ubisoft Connect":app.ToString();}
        internal static ProcessStartInfo Command(Client app) {
            if(app==Client.ChatGPT && File.Exists(Path.Combine(Desktop.Local,@"Microsoft\WindowsApps\chatgpt-desktop.exe")))
                return new ProcessStartInfo("shell:AppsFolder\\"+ChatApp){UseShellExecute=true};
            string file=FileFor(app),args="";
            if(app==Client.Discord) {
                var updater=Path.Combine(DiscordRoot,"Update.exe");
                if(File.Exists(updater)){file=updater;args="--processStart Discord.exe";}
            }
            if(!File.Exists(file))throw new InvalidOperationException(Name(app)+" could not be found."+
                (Catalog.Custom(app)?" Remove and add its shortcut again in My apps.":""));
            return new ProcessStartInfo(file,args){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)};
        }
        internal static void Open(Client app) {
            try {using(Process.Start(Command(app))){}}
            catch(System.ComponentModel.Win32Exception ex) {
                if(ex.NativeErrorCode==2 || ex.NativeErrorCode==3)
                    throw new InvalidOperationException(Name(app)+" is no longer available. Check its installation.",ex);
                throw;
            }
        }
        static readonly Dictionary<Client,BitmapSource> pictures=new Dictionary<Client,BitmapSource>();
        internal static BitmapSource Picture(Client app) {
            BitmapSource picture;
            if(pictures.TryGetValue(app,out picture))return picture;
            try {picture=ReadIcon(FileFor(app));}catch{}
            pictures[app]=picture;return picture;
        }
        internal static void ClearCustomIcons(){pictures.Clear();}
        internal static BitmapSource ReadIcon(string path) {
            BitmapSource picture=null;
            try {
                if(File.Exists(path))using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(path)) {
                    if(icon!=null) {
                        picture=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                        picture.Freeze();
                    }
                }
            }catch{}
            return picture;
        }
    }

    internal partial class Palette {
        readonly Dictionary<Client,Button> appButtons=new Dictionary<Client,Button>();
        readonly Canvas quitLayer=new Canvas{Visibility=Visibility.Hidden};
        Point quitPoint;
        readonly Stopwatch promptAge=new Stopwatch();
        Button acceptQuit,returnTile;
        bool closeLostFocus;
        bool armed;
        Border promptCard;
        static FrameworkElement ClientIcon(Client app,int size) {
            var picture=Launcher.Picture(app);
            if(picture==null)return Glyph(Catalog.Custom(app)?(Launcher.Name(app)=="Brave"?"browser":"apps"):app==Client.ChatGPT?"chat":app.ToString().ToLowerInvariant(),White,size);
            var icon=new Image{Source=picture,Width=size,Height=size,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
            if(app!=Client.ChatGPT)return icon;
            icon.Width=icon.Height=size-3;
            return new Border{Child=icon,Width=size,Height=size,Background=B("#F1F6FC"),CornerRadius=new CornerRadius(size*.5)};
        }
        static string AppIdentity(Client app){
            if(!Catalog.Order.Contains(app))return null;
            return Catalog.Custom(app)?Catalog.PathFor(app):app.ToString();
        }
        bool CurrentAppTile(Client app,Button tile){
            // Custom Client values are catalog indices. Both the visible control
            // and its original executable must still refer to the same app.
            Button current;
            return tile!=null && appButtons.TryGetValue(app,out current) && current==tile &&
                tile.Tag is string && String.Equals((string)tile.Tag,AppIdentity(app),StringComparison.OrdinalIgnoreCase);
        }
        void AppPressed(Client app,Button tile) {
            if(testing || askingQuit || busy || !CurrentAppTile(app,tile))return;
            bool running=Desktop.Running(app);
            // A click must never do the opposite of the action that was presented.
            if(running!=((displayedClients&(1<<(int)app))!=0)){Home();return;}
            if(running){ConfirmQuit(app);return;}
            if(!(mainMenu??this).priority.Pinned(app)){Home();return;}
            Launcher.Open(app);
            Done("Opening "+Launcher.Name(app)+"…");
            RefreshLaunch(app,version);
        }
        async void RefreshLaunch(Client app,int opened) {
            try {
                for(int i=0;i<8;i++){
                    await Task.Delay(200);
                    if(!IsVisible || !home || version!=opened || busy || askingQuit || Mouse.Captured!=null)return;
                    if(!Desktop.Running(app))continue;
                    long elapsed=ElapsedIdleMs;
                    bool moving=motionQuiet.IsRunning;
                    Home(Launcher.Name(app)+" opened");
                    // A delayed status refresh is not a fresh user action.
                    if(!pinned && inactivity.IsRunning){
                        elapsedOffset=elapsed;
                        if(moving)PauseForMotion();
                        else {ShowTime();ArmTimeout(limitMs-ElapsedIdleMs);}
                    }
                    return;
                }
            }catch{}
        }
        void CancelPrompt() {
            if(busy || !askingQuit)return;
            var origin=returnTile;
            StopTimeout();ClearPrompt();RestartTimeout();
            if(!testing && IsActive && origin!=null && origin.IsVisible)origin.Focus();
            if(!testing && (pinned || HasSection(Category.Shortcuts)))live.Start();
        }
        void ClearPrompt() {
            if(!askingQuit)return;
            askingQuit=false;viewport.IsEnabled=true;returnTile=null;quitLayer.Visibility=Visibility.Hidden;
            quitLayer.Children.Clear();armed=false;acceptQuit=null;promptCard=null;promptAge.Reset();
            if(!testing && IsActive && IsVisible)Focus();
        }
        static string Warning(Client app) {
            switch(app){
                case Client.Discord:return "Calls and streams will disconnect.";
                case Client.Steam:return "Check games, downloads and cloud saves.";
                case Client.ChatGPT:return "Drafts and active tasks may be interrupted.";
                case Client.Ubisoft:return "Games and downloads may stop.";
                default:return "All windows of this app may close.";
            }
        }
        internal void ConfirmQuit(Client app,bool force=false) {
            if(force){
                if(!askingQuit || !CurrentAppTile(app,returnTile)){CancelPrompt();return;}
            }else{
                if(!home || (compact==Compact.Full && !HasSection(Category.Shortcuts))){
                    if(compact==Compact.Full && !HasSection(Category.Shortcuts))category=Category.Shortcuts;
                    Home();
                }
                Button tile;
                if(!appButtons.TryGetValue(app,out tile) || !CurrentAppTile(app,tile))return;
                var center=tile.TranslatePoint(new Point(tile.ActualWidth/2,tile.ActualHeight/2),quitLayer);
                quitPoint=!testing && tile.IsMouseOver?Mouse.GetPosition(quitLayer):center;
            }
            DrawPrompt(app,force,quitPoint);
        }
        void DrawPrompt(Client app,bool force,Point at) {
            live.Stop();StopTimeout();askingQuit=true;armed=false;viewport.IsEnabled=false;
            appButtons.TryGetValue(app,out returnTile);
            quitPoint=at;
            quitLayer.Children.Clear();quitLayer.Visibility=Visibility.Visible;
            quitLayer.Background=new SolidColorBrush(Color.FromArgb(105,0,0,0));
            double width=quitLayer.ActualWidth>0?quitLayer.ActualWidth:Width-40;
            double height=quitLayer.ActualHeight>0?quitLayer.ActualHeight:600;
            bool left=at.X<=width/2;
            var layout=new StackPanel();
            KeyboardNavigation.SetTabNavigation(layout,KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(layout,KeyboardNavigationMode.Cycle);
            var heading=Columns(32,0);heading.Height=28;
            Place(heading,0,ClientIcon(app,22));
            var question=Label(force?"End "+Launcher.Name(app)+"?":"Quit "+Launcher.Name(app)+"?",16,White,true);
            question.ToolTip=Launcher.Name(app);question.Margin=new Thickness(5,0,0,0);Place(heading,1,question);layout.Children.Add(heading);
            var warning=Label(force?"Unsaved changes will be lost.":Warning(app),14,Dim);
            warning.TextWrapping=TextWrapping.Wrap;warning.TextTrimming=TextTrimming.None;
            warning.Margin=new Thickness(4,3,0,12);layout.Children.Add(warning);
            var actions=Columns(0,8,0);
            int priorStyles=plateUpdates.Count;
            // Only this prompt can accept this gesture. A delayed event from a
            // dismissed or replaced card must never confirm another close.
            Button confirm=null;
            var cancel=Command("Cancel",delegate {if(acceptQuit==confirm)CancelPrompt();});
            confirm=Command(force?"End task":"Quit",delegate {
                if(testing || !IsActive || !IsVisible || !askingQuit || acceptQuit!=confirm ||
                   !confirm.IsKeyboardFocused || !armed || busy)return;
                armed=false;CloseApp(app,force);
            },true);
            acceptQuit=confirm;
            AutomationProperties.SetHelpText(confirm,warning.Text);
            AutomationProperties.SetName(confirm,(force?"End task for ":"Quit ")+Launcher.Name(app));
            plateUpdates.RemoveRange(priorStyles,plateUpdates.Count-priorStyles);
            // A stray double-click on an app cannot confirm it, even when the cursor is on the action.
            acceptQuit.PreviewMouseLeftButtonDown+=delegate(object unused,MouseButtonEventArgs e){
                armed=confirm==acceptQuit && IsActive && e.ClickCount==1 &&
                    promptAge.ElapsedMilliseconds>=F.SystemInformation.DoubleClickTime;
                if(!armed)e.Handled=true;
            };
            acceptQuit.PreviewKeyDown+=delegate(object unused,KeyEventArgs e){
                armed=confirm==acceptQuit && IsActive && !e.IsRepeat && Keyboard.Modifiers==ModifierKeys.None &&
                    (e.Key==Key.Enter || e.Key==Key.Space);
                if(!armed && (e.Key==Key.Enter || e.Key==Key.Space))e.Handled=true;
            };
            confirm.LostKeyboardFocus+=delegate{if(confirm==acceptQuit)armed=false;};
            acceptQuit.Height=cancel.Height=36;
            Place(actions,left?0:2,acceptQuit);Place(actions,left?2:0,cancel);
            layout.Children.Add(actions);
            promptCard=new Border{Width=304,Padding=new Thickness(10,12,10,12),Background=B(Cell),BorderBrush=B("#526070"),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Child=layout};
            quitLayer.Children.Add(promptCard);
            promptCard.Measure(new Size(304,double.PositiveInfinity));
            double h=promptCard.DesiredSize.Height;
            double x=Math.Max(0,Math.Min(width-304,at.X-(left?81:223)));
            double y=Math.Max(0,Math.Min(height-h,at.Y-(h-31)));
            Canvas.SetLeft(promptCard,Math.Round(x));Canvas.SetTop(promptCard,Math.Round(y));
            if(!testing)cancel.Focus();
            promptAge.Restart();RestartTimeout();
        }
        void InitPrompt() {
            Deactivated+=delegate {
                armed=false;
                if(askingQuit && busy)closeLostFocus=true;
            };
            quitLayer.PreviewKeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.IsRepeat && (e.Key==Key.Space || e.Key==Key.Enter))e.Handled=true;
            };
            quitLayer.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) {
                if(e.OriginalSource==quitLayer){e.Handled=true;CancelPrompt();}
            };
        }
        async void CloseApp(Client app,bool force) {
            if(testing)return;
            if(!CurrentAppTile(app,returnTile)){CancelPrompt();return;}
            StopTimeout();busy=true;closeLostFocus=false;
            if(promptCard!=null)promptCard.IsEnabled=false;
            if(acceptQuit!=null)acceptQuit.Content=Label("Closing…",13,Dim,true);
            try {
                Desktop.RequestClose(app,force);
                int tries=force?5:app==Client.Steam?20:7;
                for(int i=0;i<tries;i++) {
                    await Task.Delay(200);
                    if(closing)return;
                    if(!CurrentAppTile(app,returnTile)){busy=false;CancelPrompt();return;}
                    if(!Desktop.Running(app)){busy=false;Done(Launcher.Name(app)+" closed");return;}
                }
                busy=false;
                if(force)throw new Exception("The app is still running. Check its window.");
                // Deactivation while the application handles its normal close
                // request cannot expose an End task button on return.
                if(closeLostFocus || !IsActive || !IsVisible) {
                    CancelPrompt();
                    if(!pinned)Dismiss();
                    return;
                }
                ConfirmQuit(app,true);
            }catch(Exception e){Failure(e);}
        }
    }
}
