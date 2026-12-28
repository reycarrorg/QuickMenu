using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace QuickMenu {
    internal partial class Palette {
        readonly object actionEditorToken=new object();
        ActionStore actionStore=new ActionStore();
        bool storeAttached,managingActions;
        string managerNotice="";
        int removingId;
        string inlineEditor;
        static bool WebTarget(string path){return path.StartsWith("https://",StringComparison.OrdinalIgnoreCase);}
        static bool TargetAvailable(string path){
            return WebTarget(path) || (path.EndsWith("\\",StringComparison.Ordinal)?Directory.Exists(path):
                path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && File.Exists(path));
        }
        IEnumerable<Shortcut> AvailableActions(){
            foreach(var item in builtInActions)yield return item;
            foreach(var custom in actionStore.Items){
                string icon=WebTarget(custom.Target)?"browser":custom.Target.EndsWith("\\",StringComparison.Ordinal)?"folder":"apps";
                yield return new Shortcut((Destination)custom.Id,icon,custom.Title,custom.Target);
            }
        }
        bool HiddenAction(int id){return actionStore.Hidden.Contains(id);}
        bool PersistActions(){
            return actionStore.CanEdit && (!storeAttached || actionStore.Save());
        }
        const string StoreWarning="Couldn't save changes. Reopen Quick Menu and try again.";
        void SetActionHidden(int key,bool hide){
            if(!CanChangeLayout() || HiddenAction(key)==hide)return;
            if(hide)actionStore.Hidden.Add(key);else actionStore.Hidden.Remove(key);
            if(!PersistActions()){
                if(hide)actionStore.Hidden.Remove(key);else actionStore.Hidden.Add(key);
                if(managingActions)managerNotice=StoreWarning;else error=StoreWarning;
            }else{
                managerNotice="";
                if(hide && openPicker.HasValue && (int)openPicker.Value==key){
                    if(openPicker==PanelKind.Sound)inlineMixer=false;
                    openPicker=null;
                }
            }
            RefreshActionView();
        }
        void OpenActionManager(){
            if(!CanChangeLayout())return;
            if(openPicker==PanelKind.Sound)inlineMixer=false;
            openPicker=null;managingActions=true;managerNotice="";removingId=0;inlineEditor=null;
            moreOpen=true;animateMore=true;RefreshActionView();
        }
        void CloseActionManager(){
            inlineEditor=null;removingId=0;managingActions=false;managerNotice="";
            RefreshActionView();
        }
        void RemoveCustom(CustomAction item){
            if(removingId!=item.Id){removingId=item.Id;RefreshActionView();return;}
            removingId=0;
            int index=actionStore.Items.IndexOf(item),key=item.Id+LauncherStart;
            if(index<0)return;
            bool hidden=actionStore.Hidden.Remove(key);
            actionStore.Items.RemoveAt(index);
            if(!PersistActions()){
                actionStore.Items.Insert(index,item);if(hidden)actionStore.Hidden.Add(key);
                managerNotice=StoreWarning;
            }else{
                pinnedShortcuts.Remove((Destination)item.Id);actionOrder.Remove(key);moreOrder.Remove(key);
                managerNotice="";
            }
            RefreshActionView();
        }
        Button ManagerLink(string label,string name,Action run){
            var button=TextAction(label,name,run);
            button.Tag=actionEditorToken;
            button.Padding=new Thickness(6,0,6,0);return button;
        }
        TextBlock Guidance(string value,string ink=Dim){
            var line=Label(value,13,ink);
            line.TextTrimming=TextTrimming.None;line.TextWrapping=TextWrapping.Wrap;
            line.Margin=new Thickness(0,2,0,6);return line;
        }
        Grid ManagerRow(string symbol,string title,Button command){
            var row=Columns(28,0,-1);
            row.Height=34;Place(row,0,Glyph(symbol,White,16));
            Place(row,1,Label(title,13,White));Place(row,2,command);
            return row;
        }
        FrameworkElement ManagementView(){
            var card=new StackPanel();
            var title=Columns(0,-1);
            Place(title,0,Label("Manage actions",15,White,true));
            Place(title,1,ManagerLink("Done","Done managing actions",CloseActionManager));
            card.Children.Add(title);
            if(inlineEditor!=null)card.Children.Add(EditorForm(inlineEditor,delegate{inlineEditor=null;RefreshActionView();}));
            else {
                card.Children.Add(Guidance("Choose what to open, then give the shortcut a name."));
                var choices=Columns(0,8,0,8,0);
                int at=0;
                foreach(string option in new[]{"App","Folder","Website"}){
                    string kind=option;
                    string help=kind=="App"?"Add an app":kind=="Folder"?"Add a folder":"Add a website";
                    var button=QuickAction(kind=="App"?"apps":kind=="Folder"?"folder":"browser",kind,help,
                        actionStore.CanEdit && actionStore.Items.Count<20?(Action)(()=>CreateAction(kind)):null,
                        secondary:true,type:QuickActionType.Launcher);
                    button.Tag=actionEditorToken;Place(choices,at,button);at+=2;
                }
                card.Children.Add(choices);
                if(!actionStore.CanEdit)card.Children.Add(Guidance(StoreWarning,Rose));
                else if(actionStore.Items.Count>=20)card.Children.Add(Guidance("Remove a custom action to make room for another."));
                else if(managerNotice.Length>0)card.Children.Add(Guidance(managerNotice,Mint));
                var hiddenTitle=Label("Hidden actions",14,White,true);
                hiddenTitle.Margin=new Thickness(0,13,0,3);card.Children.Add(hiddenTitle);
                int shown=0;
                foreach(int value in actionStore.Hidden.OrderBy(n=>n)){
                    int key=value;
                    string label,symbol;
                    if(key<LauncherStart){
                        var kind=(PanelKind)key;
                        label=kind==PanelKind.Taskbar?"Taskbar":PanelName(kind);
                        symbol=kind==PanelKind.Sound?"speakers":kind==PanelKind.Mic?"mic":kind==PanelKind.Display?"screen":
                            kind==PanelKind.Screenshot?"snip":kind==PanelKind.Master?"keyboard":"bar";
                    }else{
                        var launcher=AvailableActions().FirstOrDefault(s=>LauncherId(s.Target)==key);
                        if(launcher==null)continue;
                        label=launcher.Title;symbol=launcher.Icon;
                    }
                    card.Children.Add(ManagerRow(symbol,label,ManagerLink("Show","Show "+label,()=>SetActionHidden(key,false))));
                    shown++;
                }
                if(shown==0)card.Children.Add(Guidance("Right-click a tile and choose Hide action. You can bring it back here."));
                if(actionStore.Items.Count>0){
                    var heading=Label("Your actions",14,White,true);
                    heading.Margin=new Thickness(0,10,0,4);card.Children.Add(heading);
                    foreach(var item in actionStore.Items){
                        var custom=item;
                        var row=Columns(0,-1,-1);
                        var detail=new StackPanel{Margin=new Thickness(0,4,4,4)};
                        detail.Children.Add(Label(custom.Title,13,White,true));
                        detail.Children.Add(Label(custom.Target,12,Dim));
                        Place(row,0,detail);
                        if(removingId==custom.Id)Place(row,1,ManagerLink("Cancel","Keep "+custom.Title,delegate{removingId=0;RefreshActionView();}));
                        Place(row,2,ManagerLink(removingId==custom.Id?"Confirm":"Remove","Remove "+custom.Title,()=>RemoveCustom(custom)));
                        card.Children.Add(row);
                    }
                }
            }
            var shell=SettingsCard(card);shell.Padding=new Thickness(13,10,13,10);
            shell.Margin=new Thickness(0,10,0,0);
            AutomationProperties.SetName(shell,"Action manager");
            return shell;
        }
        string TryCreateAction(string kind,string title,string target){
            title=title.Trim();target=target.Trim();
            if(kind=="Folder" && !target.EndsWith("\\",StringComparison.Ordinal))target+="\\";
            if(kind=="Website" && target.Length!=0 && !target.Contains(":"))target="https://"+target;
            string warning=ActionStore.Validate(title,target);
            if(warning!=null)return warning;
            if(kind=="Website" && !WebTarget(target))return "Use an HTTPS website address.";
            if(kind=="App" && (WebTarget(target) || !target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)))
                return "Choose an application ending in .exe.";
            if(!TargetAvailable(target))return "That destination is unavailable. Check the path and try again.";
            if(AvailableActions().Any(x=>String.Equals(x.Title,title,StringComparison.OrdinalIgnoreCase)) ||
                Enum.GetValues(typeof(PanelKind)).Cast<PanelKind>().Any(k=>String.Equals(PanelName(k),title,StringComparison.OrdinalIgnoreCase)) ||
                String.Equals(title,"Manage actions",StringComparison.OrdinalIgnoreCase))return "Choose a different name. This one is in use.";
            if(actionStore.Items.Count>=20 || !actionStore.CanEdit)return "This menu cannot accept another shortcut.";
            var item=new CustomAction{Title=title,Target=target,Id=actionStore.NextId++};
            actionStore.Items.Add(item);
            if(!PersistActions()){
                actionStore.Items.Remove(item);actionStore.NextId--;
                return StoreWarning;
            }
            if(moreOrder.Count>0)moreOrder.Add(LauncherStart+item.Id);
            return null;
        }
        TextBox EditorField(string name,int length){
            var field=new TextBox{Height=35,Padding=new Thickness(8,4,8,4),VerticalContentAlignment=VerticalAlignment.Center,
                FontFamily=FontFamily,FontSize=14,MaxLength=length,Background=B(ExtraCell),Foreground=B(White),CaretBrush=B(White),
                BorderBrush=B("#526070"),BorderThickness=new Thickness(1)};
            AutomationProperties.SetName(field,name);
            field.GotKeyboardFocus+=delegate{field.BorderBrush=B(Mint);};
            field.LostKeyboardFocus+=delegate{field.BorderBrush=B("#526070");};
            return field;
        }
        FrameworkElement EditorForm(string kind,Action close){
            bool web=kind=="Website",app=kind=="App";
            var content=new StackPanel();
            content.Children.Add(Label(web?"New website":app?"New app shortcut":"New folder shortcut",18,White,true));
            content.Children.Add(Guidance(web?"Enter a website, such as https://example.com.":app?
                "Choose the .exe file of an app you trust.":"Choose a folder you open often."));
            var path=EditorField("Action destination",4096);
            var name=EditorField("Action name",24);
            var fields=Columns(0,-1);
            Place(fields,0,path);
            var warning=Guidance("",Rose);
            AutomationProperties.SetName(warning,"Action feedback");
            if(!web){
                var browse=Command("Browse",delegate{
                    string selected=null;
                    if(app){
                        var picker=new Microsoft.Win32.OpenFileDialog{Title="Choose an app",CheckFileExists=true,
                            Filter="Windows applications (*.exe)|*.exe",Multiselect=false};
                        if(picker.ShowDialog(Window.GetWindow(path))==true)selected=picker.FileName;
                    }else using(var picker=new Forms.FolderBrowserDialog{Description="Choose a folder",ShowNewFolderButton=false}){
                        if(picker.ShowDialog()==Forms.DialogResult.OK)selected=picker.SelectedPath;
                    }
                    if(String.IsNullOrEmpty(selected))return;
                    path.Text=selected;
                    if(name.Text.Length==0){
                        var label=app?Path.GetFileNameWithoutExtension(selected):new DirectoryInfo(selected).Name;
                        name.Text=label.Substring(0,Math.Min(label.Length,24));
                    }
                    name.Focus();name.SelectAll();
                });
                browse.Margin=new Thickness(7,0,0,0);browse.Width=90;browse.Tag=actionEditorToken;Place(fields,1,browse);
            }
            content.Children.Add(fields);
            var caption=Label("Shortcut name",13,White,true);
            caption.Margin=new Thickness(0,14,0,5);content.Children.Add(caption);
            content.Children.Add(name);
            content.Children.Add(Guidance("Add to More actions, or pin it to the main row."));
            content.Children.Add(warning);
            var buttons=Columns(0,8,0,8,0);
            var cancel=Command("Cancel",close);cancel.Tag=actionEditorToken;
            Action<bool> create=delegate(bool pin){
                var reason=TryCreateAction(kind,name.Text,path.Text);
                if(reason!=null){warning.Text=reason;return;}
                if(pin){
                    var item=actionStore.Items.Last();
                    pinnedShortcuts.Add((Destination)item.Id);
                    if(actionOrder.Count>0)actionOrder.Add(LauncherStart+item.Id);
                }
                managerNotice="";managingActions=false;close();
            };
            var save=Command("Add action",()=>create(false));
            var pinNow=Command("Add & pin",()=>create(true));
            save.Tag=pinNow.Tag=actionEditorToken;save.IsDefault=true;
            Place(buttons,0,cancel);Place(buttons,2,save);Place(buttons,4,pinNow);
            content.Children.Add(buttons);
            return content;
        }
        void CreateAction(string kind){
            if(busy || !managingActions)return;
            var host=Window.GetWindow(surface);
            if(host==null || !host.IsVisible){
                inlineEditor=kind;RefreshActionView();return;
            }
            // An owned editor keeps text entry independent of palette hotkeys.
            var editor=new Window{Owner=host,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,Width=430,
                Background=B(Panel),Foreground=B(White),FontFamily=FontFamily,FontSize=14,Title="Add action"};
            editor.Content=new Border{Padding=new Thickness(20),Child=EditorForm(kind,editor.Close)};
            editor.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;editor.Close();}};
            StopTimeout();busy=true;
            try{editor.ShowDialog();}
            finally{busy=false;if(!closing)RefreshActionView();}
        }
    }
}
