using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using F=System.Windows.Forms;
using PixelPoint=System.Drawing.Point;

namespace QuickMenu {
    internal static class PreferencesFile {
        internal static void WriteAtomic(string path,string[] values) {
            WriteAtomic(path,writer=>{foreach(string value in values)writer.WriteLine(value);});
        }
        // Publish only a complete file, keeping the previous settings on any write failure.
        // The widget and main palette share one destination, including first save.
        static readonly object publishLock=new object();
        internal static void WriteAtomic(string path,Action<StreamWriter> write) {
            lock(publishLock) { Publish(path,write,false); }
        }
        internal static void WriteNew(string path,string[] values) {
            lock(publishLock) {
                Publish(path,writer=>{foreach(string value in values)writer.WriteLine(value);},true);
            }
        }
        internal static void ReplaceUnchanged(string path,string[] values,byte[] expected) {
            if(expected==null)throw new IOException("No saved appearance to replace.");
            lock(publishLock) {
                Publish(path,writer=>{foreach(string value in values)writer.WriteLine(value);},false,delegate {
                    if(!File.ReadAllBytes(path).SequenceEqual(expected))
                        throw new IOException("Saved appearance changed.");
                });
            }
        }
        internal static void ReplaceRowsUnchanged(string path,Action<StreamWriter> write,string[] expected) {
            if(expected==null)throw new IOException("No saved shortcuts to replace.");
            lock(publishLock) {
                Publish(path,write,false,delegate {
                    try {
                        if(!File.ReadLines(path,new System.Text.UTF8Encoding(false,true))
                            .SequenceEqual(expected,StringComparer.Ordinal))
                            throw new IOException("Shortcuts changed. Reload your list before saving.");
                    } catch(System.Text.DecoderFallbackException ex) {
                        throw new IOException("Cannot read the changed shortcut list.",ex);
                    }
                });
            }
        }
        static void Publish(string path,Action<StreamWriter> write,bool createOnly,Action verifyExisting=null) {
            string dir=Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            string temporary=Path.Combine(dir,Path.GetFileName(path)+"."+Guid.NewGuid().ToString("N")+".tmp");
            bool created=false;
            try {
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    created=true;
                    using(var writer=new StreamWriter(stream)) {write(writer);writer.Flush();stream.Flush(true);}
                }
                // Recheck only after the staged file has been flushed and closed.
                // A vanished destination must fail a checked replace, never become a first save.
                if(verifyExisting!=null){
                    verifyExisting();
                    File.Replace(temporary,path,null);
                } else if(!createOnly && File.Exists(path))File.Replace(temporary,path,null);
                else File.Move(temporary,path);
            } finally {
                if(created)try {File.Delete(temporary);}catch {}
            }
        }
    }
    internal partial class Palette {
        bool pinned,dragging,askingQuit,onPreferences;
        PixelPoint? parked;
        Button pinButton;
        int opacityPercent=100;
        TextBlock opacityText;
        Slider opacitySlider;
        static string PrefFile {get{return Path.Combine(AppData.Folder,"opacity.txt");}}
        string lastHealth;
        string performanceState="waiting";
        // One local snapshot for troubleshooting hidden tray launches. No history or input data.
        void Health(Master.State master) {
            if(testing || compact!=Compact.Full)return;
            if(recent!=null) {
                if(recent.Load[0]>=0)performanceState=String.Join("/",recent.Load.Select(x=>x>=0?"OK":"pending"))+(recent.GpuShares?" · GPU shares":" · total only")+(recent.Apps.Values.Any(x=>x.Bytes>0)?" · RAM shares":"");
            }
            string message="Quick Menu "+typeof(Palette).Assembly.GetName().Version+
                Environment.NewLine+"Menu key "+(registered?"registered":MenuError==0?"inactive":"unavailable ("+MenuError+")")+
                Environment.NewLine+"Master Alt-F4 "+master+
                Environment.NewLine+"Mixer "+(mixerAvailable==true?(knownStreams>0?"ready, sessions available":"ready, no sessions"):mixerAvailable==false?"unavailable":"waiting")+
                Environment.NewLine+"Performance "+performanceState+
                Environment.NewLine+"Batteries "+(power==null?"waiting":power.Summary)+
                Environment.NewLine+"Alt-F4 integrated "+(master==Master.State.On?"registered":master.ToString())+
                Environment.NewLine+"Startup "+StartupState()+Environment.NewLine+"Legacy startup "+Master.LegacySchedule;
            if(lastHealth==message)return;
            try {
                string dir=Path.GetDirectoryName(PrefFile);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir,"status.txt"),message);
                lastHealth=message;
            } catch {}
        }
        async void CheckLegacyStartup(){
            if(closing || Dispatcher.HasShutdownStarted)return;
            string result;
            try {result=await System.Threading.Tasks.Task.Run(new Func<string>(Master.CheckOldTask));}
            catch {result="unavailable";}
            if(closing || Dispatcher.HasShutdownStarted)return;
            Master.LegacySchedule=result;
            Health(Master.Read());
        }
        static string StartupState(){try{return Desktop.Startup?"enabled":"off";}catch{return "unknown";}}
        static int ClampOpacity(int p) {return Math.Max(50,Math.Min(100,p));}
        readonly DispatcherTimer live=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1.5)};
        readonly DispatcherTimer saveOpacity=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        string signature;

        void InitializeControls() {
            if(testing)return;
            Health(Master.Read());
            // Only the main palette owns persistence. Pinning must not
            // reload stale values over an unsaved appearance change.
            if(mainMenu==null) {
                LoadStyle();
                desktopLook=LayoutStore.ReadLook();selections[0]=LayoutStore.ReadDot();
                saveOpacity.Tick+=delegate{SaveOpacity();};
            } else {
                // Palette calls ApplySurface immediately after initialization.
                opacityPercent=mainMenu.opacityPercent;
                buttonOpacity=mainMenu.buttonOpacity;
            }
            live.Tick+=RefreshPinned;
            PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e) {
                if(AdjustPanelWheel(Keyboard.Modifiers,e.Delta))e.Handled=true;
            };
        }
        bool AdjustPanelWheel(ModifierKeys keys,int delta) {
            var owner=mainMenu??this;
            if(keys!=ModifierKeys.Control || delta==0 || askingQuit || owner.appearanceReadBlocked)return false;
            owner.ApplyOpacity(owner.opacityPercent+(delta>0?5:-5),true);
            return true;
        }
        bool refreshing;
        bool NeedsLiveRefresh {
            get {
                if(compact==Compact.Metrics)return !(mainMenu??this).metricAppsHidden;
                return compact==Compact.Apps || HasSection(Category.Shortcuts) || (pinned && HasControls);
            }
        }
        bool CanRefresh(){
            return !closing && IsVisible && home && (pinned || HasSection(Category.Shortcuts)) && shortcutMenu==null && !choosingApp && !managingActions && !askingQuit && !busy && !dragging &&
                pending==null && Mouse.Captured==null && Mouse.LeftButton!=MouseButtonState.Pressed;
        }
        async void RefreshPinned(object sender,EventArgs e) {
            if(refreshing || !CanRefresh() || (compact==Compact.Metrics && (mainMenu??this).metricAppsHidden))return;
            int page=version;
            refreshing=true;
            try {
                if(compact==Compact.Full) {
                    if(pinned && HasControls && DesktopSignature(Master.Read(),Desktop.AutoHide)!=signature){Home();return;}
                    if(!HasSection(Category.Shortcuts))return;
                }
                // A slow process query must not block the UI or use a changed app index.
                var snapshot=Catalog.Snapshot();
                int clients=await System.Threading.Tasks.Task.Run(()=>Desktop.Clients(snapshot));
                if(page!=version || !CanRefresh() || !snapshot.SequenceEqual(Catalog.Snapshot()))return;
                if(displayedClients!=clients){
                    long elapsed=ElapsedIdleMs;
                    bool moving=motionQuiet.IsRunning;
                    BuildHome("",clients);
                    if(!pinned && inactivity.IsRunning){
                        elapsedOffset=elapsed;
                        if(moving)PauseForMotion();else {ShowTime();ArmTimeout(Math.Max(1,limitMs-ElapsedIdleMs));}
                    }
                }
            }catch{}finally{refreshing=false;}
        }
        static string DesktopSignature(Master.State master,bool? bar) {
            return master+"|"+bar;
        }
        void ApplyOpacity(int value,bool persist) {
            if(persist && !testing && mainMenu!=null) {
                mainMenu.ApplyOpacity(value,true);
                return;
            }
            if(persist && appearanceReadBlocked)return;
            opacityPercent=ClampOpacity(value);ApplySurface();
            if(opacityText!=null)opacityText.Text=opacityPercent+"%";
            if(opacitySlider!=null && (int)opacitySlider.Value!=opacityPercent)opacitySlider.Value=opacityPercent;
            if(persist && !testing) {
                if(widget!=null && widget.IsVisible)
                    widget.ApplyOpacity(opacityPercent,false);
                saveOpacity.Stop();saveOpacity.Start();
            }
        }
        void SaveOpacity() {
            saveOpacity.Stop();
            if(testing)return;
            if(mainMenu!=null){mainMenu.SaveOpacity();return;}
            if(appearanceReadBlocked)return;
            if(widget!=null && widget.IsVisible){
                widget.ApplyOpacity(opacityPercent,false);
                widget.ApplyButtonOpacity(buttonOpacity,false);
            }
            SaveAppearanceTo(PrefFile);
        }

        bool appearanceUnsaved;
        Button retryAppearance;
        void AddAppearanceRetry(Action retry) {
            retryAppearance=Command("Appearance not saved. Retry",retry,true);
            // Commands normally suppress tooltips. This one explains how to recover a changed file.
            ToolTipService.SetIsEnabled(retryAppearance,true);
            UpdateAppearanceRetryHelp();
            retryAppearance.Visibility=appearanceUnsaved?Visibility.Visible:Visibility.Collapsed;
            Single(retryAppearance);
        }
        void UpdateAppearanceRetryHelp() {
            string help=appearanceMissing?
                "If a settings file appeared after launch, restart Quick Menu to load it. Unsaved edits will be lost.":
                "Try saving again. If the file changed or was deleted, restart Quick Menu to reload. Unsaved edits will be lost.";
            retryAppearance.ToolTip=help;
            AutomationProperties.SetHelpText(retryAppearance,help);
        }
        void SaveAppearanceTo(string path) {
            if(appearanceReadBlocked)return;
            try {
                var values=new[]{opacityPercent.ToString(),buttonOpacity.ToString(),styleIndex.ToString()};
                if(appearanceMissing) {
                    PreferencesFile.WriteNew(path,values);
                    appearanceMissing=false;
                } else PreferencesFile.ReplaceUnchanged(path,values,appearanceSnapshot);
                // StreamWriter writes UTF-8 without a BOM and ends each line.
                appearanceSnapshot=System.Text.Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,values)+Environment.NewLine);
                appearanceUnsaved=false;
            } catch(IOException) { appearanceUnsaved=true; }
              catch(UnauthorizedAccessException) { appearanceUnsaved=true; }
              catch(System.Security.SecurityException) { appearanceUnsaved=true; }
            // A blocked save may finish after leaving Preferences. Keep the
            // failure visible on the next visit until a full retry succeeds.
            if(!onPreferences || retryAppearance==null)return;
            if(appearanceUnsaved)UpdateAppearanceRetryHelp();
            var next=appearanceUnsaved?Visibility.Visible:Visibility.Collapsed;
            if(retryAppearance.Visibility==next)return;
            if(!appearanceUnsaved && retryAppearance.IsKeyboardFocusWithin && opacitySlider!=null)
                opacitySlider.Focus();
            retryAppearance.Visibility=next;
            if(IsVisible)Finish();
        }
        void RememberPoint() {
            if(testing || !IsVisible)return;
            var pt=PointToScreen(new System.Windows.Point(0,0));
            parked=new PixelPoint((int)Math.Round(pt.X),(int)Math.Round(pt.Y));
            monitor=F.Screen.FromHandle(handle);
        }
        Button TimerButton() {
            timerDot=new TimerDot(Solid(TimerShade(0)));
            ApplyDotColor();
            pinButton=ActionButton(timerDot,compact==Compact.Full?"Pin menu (P)":"Unpin and return to Quick Menu",ChangePin,Panel,Panel,Panel,iconOnly:true);
            pinButton.Height=pinButton.Width=20;
            pinButton.Template=dotTemplate;pinButton.BorderThickness=new Thickness(0);pinButton.Cursor=Cursors.Hand;
            ToolTipService.SetInitialShowDelay(pinButton,200);
            UpdatePin();return pinButton;
        }
        void UpdatePin() {
            if(pinButton==null)return;
            timerDot.SetPinned(pinned);
            var name=compact!=Compact.Full?"Unpin and return to Quick Menu":pinned?"Unpin menu (P)":"Pin menu (P)";
            string help=compact!=Compact.Full?name:pinned?"Pinned · Click to unpin (P)":
                timedPage?"Pin menu (P) · Pause the countdown":"Pin menu (P) · Keep on top";
            pinButton.ToolTip=help;
            AutomationProperties.SetName(pinButton,name);
            AutomationProperties.SetHelpText(pinButton,help);
            surface.BorderBrush=B(pinned?"#4C9B85":"#3A4550");
        }
        void ChangePin() {
            if(busy || pending!=null)return;
            if(compact!=Compact.Full){Dismiss();if(mainMenu!=null)mainMenu.Open();return;}
            if(!pinned && widget!=null && widget.IsVisible)widget.Dismiss();
            pinned=!pinned;
            RememberPoint();UpdatePin();
            if(pinned) {
                StopTimeout();
                if(askingQuit)RestartTimeout();
                if(!testing && IsVisible && home && NeedsLiveRefresh)live.Start();
            } else {if(!home || !HasSection(Category.Shortcuts))live.Stop();RestartTimeout();}
        }
        void OnLostFocus() {
            dragTarget=null;
            if(shortcutMenu!=null && shortcutMenu.IsOpen)return;
            if(!building && !dragging && !busy && pending==null && IsVisible) {
                if(!pinned)Dismiss();
                else if(askingQuit)CancelPrompt();
            }
        }
        void AutomaticHide() {
            if(pinned && askingQuit)CancelPrompt();
            else if(!pinned)Dismiss();
        }
        Button MasterShortcut(Master.State state,bool secondary=false) {
            bool on=state==Master.State.On;
            string info=state==Master.State.Legacy?"Exit old utility":state==Master.State.Unavailable?"Shortcut busy":on?"Force close":"Normal close";
            var btn=QuickAction("keyboard","Master Alt+F4","Master Alt-F4, "+info,()=>SwitchMaster(state),on,secondary);
            btn.ToolTip=info+". When on, Alt + F4 can discard unsaved work.";return btn;
        }
        void SwitchMaster(Master.State state) {
            if(testing)return;
            Master.Set(state!=Master.State.On);
            Done(state==Master.State.On?"Master Alt-F4 off":"Master Alt-F4 on");
        }
        static string ToolPath(string app) {return Path.Combine(Desktop.Local,"Programs",app,app+".exe");}
        void LaunchLocal(string name) {
            if(testing || (name!="PushFPS" && name!="HuntsmanLocal"))return;
            var target=ToolPath(name);
            if(!File.Exists(target))throw new Exception("That app is no longer installed here.");
            if(!pinned)Dismiss();
            if(name=="PushFPS") {
                bool found=false;
                foreach(var p in Process.GetProcessesByName(name))using(p) {
                    try {
                        if(!String.Equals(p.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))continue;
                        found=true;
                        if(p.MainWindowHandle!=IntPtr.Zero) {
                            Desktop.BringForward(p.MainWindowHandle);return;
                        }
                    }catch{}
                }
                if(found)throw new Exception("PushFPS is running. Check its tray icon.");
            }
            using(Process.Start(new ProcessStartInfo(target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)})){}
        }
        void SystemPage(string uri) {
            if(testing)return;
            if(!pinned)Dismiss();
            using(Process.Start(new ProcessStartInfo(uri){UseShellExecute=true})){}
        }
    }
}
