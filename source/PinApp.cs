using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Forms=System.Windows.Forms;

namespace QuickMenu {
    internal partial class Palette {
        bool choosingApp;
        bool pinRunningOnly;
        Sample pinSample;
        Action rankPinChoices;
        string pinAppNotice="";
        string[] pinSuggestions=new string[0];

        void AttachAppPinMenu(Button tile,Client app,bool running){
            var owner=mainMenu??this;
            var list=owner.priority;
            bool saved=list.Pinned(app);
            if(!running && !saved)return;
            string title=saved?"Unpin from Shortcuts":"Pin to Shortcuts";
            var menu=ActionMenu(tile);
            var entry=new MenuItem{Header=title,Icon=Glyph("pin",White,15),Template=pinEntryTemplate,
                Background=B("#293341"),Foreground=B(White),IsEnabled=list.CanEdit};
            AutomationProperties.SetHelpText(tile,"Right-click or press Shift+F10 to "+title.ToLowerInvariant()+".");
            entry.Command=new ShortcutPinCommand(delegate{
                if(!home || askingQuit || busy || closing || pending!=null || !CurrentAppTile(app,tile) ||
                   owner.priority!=list || saved!=list.Pinned(app) || !list.CanEdit)return;
                bool now=testing?(exampleClients&(1<<(int)app))!=0:Desktop.Running(app);
                if(!saved && !now){RefreshActionView();return;}
                if(!list.TogglePin(app)){
                    Home(list.CanEdit && !saved && list.Ordered().Count(list.Pinned)>=AppPriority.Slots?
                        "Unpin an app first. Five apps can be pinned.":"Couldn't save that pin. Reopen Quick Menu.");
                    return;
                }
                bool focus=InputManager.Current.MostRecentInputDevice is KeyboardDevice;
                RefreshActionView();
                if(owner==this && widget!=null && !widget.askingQuit)RefreshWidget();
                if(owner!=this && owner.IsVisible && owner.home && !owner.askingQuit && !owner.busy)owner.Home();
                Button updated;
                if(focus && appButtons.TryGetValue(app,out updated))updated.Focus();
            });
            menu.Items.Add(entry);
        }
        bool CanPickApp(){
            return home && compact==Compact.Full && HasSection(Category.Shortcuts) &&
                !busy && !closing && !askingQuit && pending==null;
        }
        void PickApp(){OpenPinPicker(false);}
        void PickRunningApp(){OpenPinPicker(true);}
        void OpenPinPicker(bool runningOnly){
            if(!CanPickApp() || choosingApp)return;
            choosingApp=true;pinAppNotice="";pinSuggestions=new string[0];
            // The picker replaces the bar, which can stop per-app sampling.
            // Hold the same readings throughout this interaction so a moving
            // target cannot change the app under the pointer.
            pinRunningOnly=runningOnly;pinSample=recent;
            if(!runningOnly && !testing && !AppData.Isolated && !Catalog.ReadBlocked && priority.CanEdit){
                try {pinSuggestions=Catalog.Suggestions(false).ToArray();}
                catch(System.ComponentModel.Win32Exception){}
                catch(UnauthorizedAccessException){}
                catch(System.Security.SecurityException){}
                catch(InvalidOperationException){}
            }
            RefreshActionView();
        }
        void CancelPinApp(){
            if(!choosingApp)return;
            choosingApp=false;pinAppNotice="";pinSuggestions=new string[0];
            pinRunningOnly=false;pinSample=null;rankPinChoices=null;
            RefreshActionView();
        }
        string PinBlock(int clients){
            if(Catalog.ReadBlocked)return "Open Manage to reload your app shortcuts.";
            if(!priority.CanEdit)return "Reopen Quick Menu to reload your saved pins.";
            if(priority.Ordered().Count(priority.Pinned)>=AppPriority.Slots)return "Unpin an app in Manage to make room.";
            if(!pinRunningOnly && priority.Visible(clients).Count>=AppPriority.Slots)return "All five slots are in use.";
            if(widget!=null && (widget.busy || widget.askingQuit))return "Finish the pinned app action first.";
            return "";
        }
        void PinProblem(string message){
            pinAppNotice=message;RefreshActionView();
        }
        void PinSelectedApp(Client app,bool added){
            if(!priority.Pinned(app) && !priority.TogglePin(app)){
                if(added)RefreshApps();
                PinProblem(added?Launcher.Name(app)+" was added to My apps. Open Manage to retry pinning.":
                    "Couldn't save the pin. Reopen Quick Menu and try again.");
                return;
            }
            RefreshApps();
            CancelPinApp();
            Button tile;
            if(appButtons.TryGetValue(app,out tile)){
                if(InputManager.Current.MostRecentInputDevice is KeyboardDevice)tile.Focus();
                tile.BringIntoView();
            }
        }
        void PinCatalogApp(Client app,string identity){
            if(!choosingApp || !CanPickApp())return;
            if(!String.Equals(AppIdentity(app),identity,StringComparison.OrdinalIgnoreCase)){
                PinProblem("The app list changed. Choose an app again.");return;
            }
            string reason=PinBlock(displayedClients);
            if(reason.Length>0){PinProblem(reason);return;}
            if(priority.Pinned(app)){PinProblem("That app is already pinned.");return;}
            if(pinRunningOnly && !(testing?(exampleClients&(1<<(int)app))!=0:Desktop.Running(app))){
                PinProblem("That app is no longer running.");return;
            }
            PinSelectedApp(app,false);
        }
        void AddAndPinApp(string path){
            if(testing || AppData.Isolated || !choosingApp || !CanPickApp())return;
            string reason=PinBlock(displayedClients);
            if(reason.Length>0){PinProblem(reason);return;}
            if(!File.Exists(path)){PinProblem("That app is no longer available.");return;}
            foreach(var app in Catalog.Order){
                if(Catalog.Custom(app) && String.Equals(Catalog.PathFor(app),path,StringComparison.OrdinalIgnoreCase)){
                    PinSelectedApp(app,false);return;
                }
            }
            Client added;
            try {added=Catalog.Append(path,true);}
            catch(InvalidOperationException ex){PinProblem(ex.Message);return;}
            catch(IOException){PinProblem("Couldn't save this app. Try again from Manage.");return;}
            catch(UnauthorizedAccessException){PinProblem("Windows blocked saving this app.");return;}
            catch(System.Security.SecurityException){PinProblem("Windows blocked saving this app.");return;}
            // The catalog and priority files commit separately. Keep a successfully
            // added shortcut available for retry if the pin cannot be written.
            PinSelectedApp(added,true);
        }
        void BrowsePinApp(){
            if(testing || AppData.Isolated || !choosingApp || !CanPickApp())return;
            string path=null;
            StopTimeout();busy=true;
            try {
                using(var picker=new Forms.OpenFileDialog{Title="Choose an app to pin",CheckFileExists=true,
                    Filter="Desktop applications (*.exe)|*.exe",Multiselect=false,RestoreDirectory=true}){
                    if(picker.ShowDialog(new ParentWindow(handle))==Forms.DialogResult.OK)path=picker.FileName;
                }
            }finally{busy=false;if(!closing)Activate();}
            if(path!=null)AddAndPinApp(path);
        }
        sealed class PinCandidate {
            internal string Key;
            internal Button Tile;
            internal TextBlock Percent;
            internal bool Suggested;
        }
        void RefreshPinRanking(){
            if(choosingApp && rankPinChoices!=null)rankPinChoices();
        }
        static void ResolvePinReadings(List<PinCandidate> candidates){
            // Distinct executables can share one aggregate process name.
            // Keep the choices, but never assign that reading to multiple files.
            foreach(var group in candidates.GroupBy(c=>c.Key,StringComparer.OrdinalIgnoreCase)){
                if(!group.Skip(1).Any())continue;
                foreach(var c in group)if(c.Suggested)c.Key=null;
            }
        }
        double PinShare(string key,int metric){
            Usage usage;
            if(key==null || pinSample==null || !(pinSample.Load[metric]>0) || Double.IsInfinity(pinSample.Load[metric]) ||
               (metric==2 && !pinSample.GpuShares) || !pinSample.Apps.TryGetValue(key,out usage))return -1;
            double n=usage.Share[metric];
            return n>=0 && !Double.IsInfinity(n)?n:-1;
        }
        PinCandidate PinChoice(FrameworkElement icon,string label,string title,string path,Action select,string key,bool suggested=false){
            var face=Columns(30,0,-1,22);face.Margin=new Thickness(3,0,4,0);
            var pct=Label("",12,Dim);pct.Margin=new Thickness(4,0,4,0);
            Place(face,0,icon);Place(face,1,Label(label,13,White,true));Place(face,2,pct);Place(face,3,Glyph("pin",Dim,14));
            int page=version;
            var tile=ActionButton(face,title,delegate{if(page==version)select();},Panel,Line);
            tile.Height=38;tile.Margin=new Thickness(3,0,3,5);tile.Tag=actionEditorToken;
            if(path!=null)AutomationProperties.SetHelpText(tile,path);
            return new PinCandidate{Key=key,Tile=tile,Percent=pct,Suggested=suggested};
        }
        void DrawPinChoices(int clients){
            var panel=new StackPanel();
            var top=Columns(0,-1,32);top.Margin=new Thickness(2,0,0,4);
            var cancel=Small("close","Cancel pin app",CancelPinApp);cancel.Tag=actionEditorToken;
            Place(top,0,Label(pinRunningOnly?"Pin a running app":"Pin an app",14,White,true));Place(top,2,cancel);
            panel.Children.Add(top);
            string block=PinBlock(clients);
            if(!pinRunningOnly && !testing && !AppData.Isolated && block.Length==0){
                var browse=TextAction("Browse...","Browse for app",BrowsePinApp,true);
                browse.Tag=actionEditorToken;browse.Padding=new Thickness(10,0,10,0);Place(top,1,browse);
            }
            if(pinAppNotice.Length>0 || block.Length>0)
                panel.Children.Add(Guidance(pinAppNotice.Length>0?pinAppNotice:block,Rose));
            var choices=new StackPanel();
            var list=new UniformGrid{Columns=2};
            var candidates=new List<PinCandidate>();
            rankPinChoices=null;
            if(block.Length==0)foreach(var item in priority.Ordered()){
                var app=item;
                bool running=(clients&(1<<(int)app))!=0;
                if(running!=pinRunningOnly || priority.Pinned(app))continue;
                string identity=AppIdentity(app),name=Launcher.Name(app);
                candidates.Add(PinChoice(ClientIcon(app,20),name,"Pin "+name,Catalog.Custom(app)?identity:null,
                    ()=>PinCatalogApp(app,identity),identity));
            }
            if(!pinRunningOnly && !testing && !AppData.Isolated && block.Length==0 && pinSuggestions.Length>0){
                foreach(string file in pinSuggestions.Except(Catalog.Snapshot(),StringComparer.OrdinalIgnoreCase)){
                    string path=file;
                    if(!File.Exists(path) || !Catalog.Allowed(path))continue;
                    var image=Launcher.ReadIcon(path);
                    FrameworkElement icon=image==null?Glyph("apps",White,18):new Image{Source=image,Width=20,Height=20};
                    string name=Catalog.Display(path);
                    // Until a file is watched, Metrics groups it by its display name.
                    string key=pinSample!=null && pinSample.Apps.ContainsKey(path)?path:name;
                    candidates.Add(PinChoice(icon,name,"Add and pin "+name,path,()=>AddAndPinApp(path),key,true));
                }
            }
            if(candidates.Count>0){
                ResolvePinReadings(candidates);
                var reason=Guidance("");
                panel.Children.Add(reason);choices.Children.Add(list);
                rankPinChoices=delegate{
                    int k=selectedMetric;
                    string metric=ResourceNames[k];
                    bool total=(mainMenu??this).totalUsage;
                    double factor=total && pinSample!=null?Math.Min(100,pinSample.Load[k])/100:1;
                    // Stable equal and missing readings preserve the saved priority.
                    var ranked=candidates.Select(c=>new{Choice=c,Share=PinShare(c.Key,k)})
                        .OrderByDescending(x=>x.Share).ToArray();
                    string basis=total?" of total "+metric:" of "+metric+" in use";
                    reason.Text=ranked[0].Share>=0?
                        "Recent "+metric+(total?" capacity used":" share")+" \u00b7 Highest first"+(testing?" \u00b7 Sample data":""):
                        metric+" usage unavailable \u00b7 Showing app priority";
                    list.Children.Clear();
                    int suggested=0;
                    foreach(var entry in ranked){
                        var c=entry.Choice;
                        if(c.Suggested && ++suggested>8)continue;
                        string pct=entry.Share<0?"":PercentPart(entry.Share*factor);
                        c.Percent.Text=pct;
                        AutomationProperties.SetItemStatus(c.Tile,pct==""?metric+" reading unavailable":pct+basis);
                        list.Children.Add(c.Tile);
                    }
                };
                RefreshPinRanking();
            }
            if(choices.Children.Count>0){
                panel.Children.Add(new ScrollViewer{Content=choices,MaxHeight=180,Focusable=false,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                    PanningMode=PanningMode.VerticalOnly});
            }else if(block.Length==0)panel.Children.Add(Guidance(pinRunningOnly?"No other running apps to pin.":testing || AppData.Isolated?
                "No more preview apps are available.":"Choose Browse to pin a desktop app."));
            var card=SettingsCard(panel);card.Padding=new Thickness(8,3,8,4);
            AutomationProperties.SetName(card,"Pin app picker");
            card.Loaded+=delegate{
                card.BringIntoView();
                if(InputManager.Current.MostRecentInputDevice is KeyboardDevice)
                    (list.Children.Count>0?(Button)list.Children[0]:cancel).Focus();
            };
            body.Children.Add(card);
        }
    }
}
