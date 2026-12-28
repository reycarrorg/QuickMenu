using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;

namespace QuickMenu {
    internal partial class Palette {
        // Numeric IDs are stored in tab layouts. Append new destinations at the end.
        enum Destination {
            Tasks=0,Downloads=4,Notepad=7, // 5 was the retired Screenshots folder launcher.
            Hub,GameMode,Power,Settings,PushFPS,Keyboard=14
        }
        sealed class Shortcut {
            internal readonly Destination Target;
            internal readonly string Icon,Title,Help;
            internal Shortcut(Destination target,string icon,string title,string help){
                Target=target;Icon=icon;Title=title;Help=help;
            }
        }
        static readonly Shortcut[] builtInActions={
            new Shortcut(Destination.Tasks,"activity","Task Manager","See running processes and performance"),
            new Shortcut(Destination.Settings,"prefs","Settings","Open Windows Settings"),
            new Shortcut(Destination.Power,"bolt","Power mode","Open Windows power and sleep settings"),
            new Shortcut(Destination.GameMode,"gamepad","Game Mode","Open Windows Game Mode settings"),
            new Shortcut(Destination.Hub,"mouse","G HUB","Open Logitech G HUB"),
            new Shortcut(Destination.Keyboard,"keyboard","Keyboard","Open Huntsman Local for lighting, macros and remaps"),
            new Shortcut(Destination.PushFPS,"screen","PushFPS","Open PushFPS for PS5 capture"),
            new Shortcut(Destination.Downloads,"download","Downloads","Open your Downloads folder"),
            new Shortcut(Destination.Notepad,"notes","Notepad","Open Notepad")
        };
        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
        static string DownloadDirectory(){
            // Resolve the actual Downloads folder even when it's on another drive.
            var id=new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path=IntPtr.Zero;
            try{
                int hr=SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out path);
                return hr==0?Marshal.PtrToStringUni(path):null;
            }finally{if(path!=IntPtr.Zero)Marshal.FreeCoTaskMem(path);}
        }
        static string LocalTool(Destination target){
            return target==Destination.PushFPS?"PushFPS":target==Destination.Keyboard?"HuntsmanLocal":null;
        }
        static string MissingTool(Destination target){
            return (target==Destination.Keyboard?"Huntsman Local":"PushFPS")+" was not found in your local Programs folder.";
        }
        static string ShortcutPath(Destination target){
            switch(target){
                case Destination.Tasks:return Path.Combine(Environment.SystemDirectory,"Taskmgr.exe");
                case Destination.Downloads:return DownloadDirectory();
                case Destination.Notepad:return Path.Combine(Environment.SystemDirectory,"notepad.exe");
                case Destination.GameMode:return "ms-settings:gaming-gamemode";
                case Destination.Power:return "ms-settings:powersleep";
                case Destination.Settings:return "ms-settings:";
                case Destination.Keyboard:case Destination.PushFPS:return ToolPath(LocalTool(target));
                default:throw new InvalidOperationException("This action has no Windows shortcut.");
            }
        }
        void LaunchShortcut(Shortcut item,bool interactivePreview=false){
            if(testing && !(ExampleMode && interactivePreview))return;
            if((int)item.Target>=100){
                var custom=actionStore.Items.SingleOrDefault(a=>a.Id==(int)item.Target);
                if(custom==null || ActionStore.Validate(custom.Title,custom.Target)!=null || !TargetAvailable(custom.Target))
                    throw new InvalidOperationException("Destination unavailable. Check the shortcut in Manage actions.");
                if(!testing)SystemPage(custom.Target);
                else using(Process.Start(new ProcessStartInfo(custom.Target){UseShellExecute=true})){}
                return;
            }
            string app=LocalTool(item.Target);
            if(app!=null){
                string path=ShortcutPath(item.Target);
                if(!File.Exists(path))throw new InvalidOperationException(MissingTool(item.Target));
                if(!testing){LaunchLocal(app);return;}
                using(Process.Start(new ProcessStartInfo(path){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)})){}
                return;
            }
            if(item.Target==Destination.Hub){
                GHub.Open();
                if(!testing && !pinned)Dismiss();
                return;
            }
            string target=ShortcutPath(item.Target);
            if(item.Target==Destination.Downloads &&
                (String.IsNullOrEmpty(target) || !Path.IsPathRooted(target) || !Directory.Exists(target)))
                throw new InvalidOperationException(item.Title+" folder is unavailable.");
            if(!testing){SystemPage(target);return;}
            using(Process.Start(new ProcessStartInfo(target){UseShellExecute=true})){}
        }
        bool moreOpen,animateMore;
        readonly List<Destination> pinnedShortcuts=new List<Destination>();
        readonly Dictionary<Destination,Button> shortcutButtons=new Dictionary<Destination,Button>();
        ContextMenu shortcutMenu;
        // Menu commands only move a tile. They never invoke its Windows shortcut.
        sealed class ShortcutPinCommand : ICommand {
            readonly Action execute;
            internal ShortcutPinCommand(Action change){execute=change;}
            public bool CanExecute(object unused){return true;}
            public void Execute(object unused){execute();}
            public event EventHandler CanExecuteChanged {add{} remove{}}
        }
        static readonly ControlTemplate pinMenuTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>
              <Border CornerRadius='7' BorderThickness='1' Padding='4' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'>
                <ItemsPresenter/>
              </Border></ControlTemplate>");
        static readonly ControlTemplate pinEntryTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>
              <Border x:Name='Row' Background='Transparent' CornerRadius='4' Padding='10,6,14,6'>
                <StackPanel Orientation='Horizontal'>
                  <ContentPresenter ContentSource='Icon' Margin='0,0,10,0' VerticalAlignment='Center'/>
                  <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
                </StackPanel>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Row' Property='Background' Value='{Binding Background, RelativeSource={RelativeSource TemplatedParent}}'/></Trigger>
              </ControlTemplate.Triggers></ControlTemplate>");
        ContextMenu ActionMenu(FrameworkElement tile){
            var menu=new ContextMenu{Template=pinMenuTemplate,Background=B(Cell),BorderBrush=B("#526070"),
                FontFamily=FontFamily,FontSize=14,Foreground=B(White)};
            menu.Opened+=delegate{shortcutMenu=menu;StopTimeout();};
            menu.Closed+=delegate{if(shortcutMenu==menu){shortcutMenu=null;RestartTimeout();}};
            tile.ContextMenu=menu;
            return menu;
        }
        void AttachPinMenu(Button tile,Shortcut item,bool saved){
            var menu=ActionMenu(tile);
            string title=saved?"Unpin from Quick actions":"Pin to Quick actions";
            var entry=new MenuItem{Header=title,Icon=Glyph("pin",White,15),Template=pinEntryTemplate,
                Background=B("#293341"),Foreground=B(White)};
            entry.Command=new ShortcutPinCommand(delegate{
                Button current;
                if(!CanChangeLayout() || !shortcutButtons.TryGetValue(item.Target,out current) || current!=tile ||
                    saved!=pinnedShortcuts.Contains(item.Target))return;
                bool focus=InputManager.Current.MostRecentInputDevice is KeyboardDevice;
                if(saved){
                    pinnedShortcuts.Remove(item.Target);
                    actionOrder.Remove(LauncherId(item.Target));
                }else{
                    pinnedShortcuts.Add(item.Target);
                    if(actionOrder.Count!=0)actionOrder.Add(LauncherId(item.Target));
                }
                RefreshActionView();
                if(focus){
                    if(shortcutButtons.TryGetValue(item.Target,out current))current.Focus();
                    else if(moreToggle!=null)moreToggle.Focus();
                }
            });
            menu.Items.Add(entry);
            AutomationProperties.SetHelpText(tile,item.Help+". Right-click or press Shift+F10 to "+title.ToLowerInvariant()+".");
            AddHideCommand(tile,LauncherId(item.Target));
        }
        void AddHideCommand(Button tile,int key){
            var menu=tile.ContextMenu??ActionMenu(tile);
            var entry=new MenuItem{Header="Hide action",Icon=Glyph("hide",White,15),Template=pinEntryTemplate,
                Background=B("#293341"),Foreground=B(White)};
            entry.Command=new ShortcutPinCommand(delegate{
                if(!CanChangeLayout() || !orderTiles.ContainsValue(tile))return;
                SetActionHidden(key,true);
            });
            menu.Items.Add(entry);
            AutomationProperties.SetHelpText(tile,AutomationProperties.GetHelpText(tile)+" Right-click to hide this action.");
        }
        Button moreToggle;
        FrameworkElement moreMotion;
        UIElement actionInput;
        Point? outsidePress;
        MouseButton outsideButton;
        bool outsideFoldQueued;
        void TrackActionClicks(UIElement host){
            if(actionInput==host)return;
            outsidePress=null;
            if(actionInput!=null){
                actionInput.PreviewMouseDown-=StartOutsideClick;
                actionInput.PreviewMouseMove-=CheckOutsideDrag;
                actionInput.PreviewMouseUp-=FinishOutsideClick;
                if(actionInput is Window)((Window)actionInput).Deactivated-=LeaveActions;
            }
            actionInput=host;
            if(host==null)return;
            host.PreviewMouseDown+=StartOutsideClick;
            host.PreviewMouseMove+=CheckOutsideDrag;
            host.PreviewMouseUp+=FinishOutsideClick;
            if(host is Window)((Window)host).Deactivated+=LeaveActions;
        }
        bool ActionTarget(DependencyObject node){
            while(node!=null && node!=actionInput){
                if(node==moreToggle || node==managementTile || node==pickerMotion ||
                   node is System.Windows.Controls.Primitives.ScrollBar ||
                   (node is Button && orderTiles.ContainsValue((Button)node)))return true;
                node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);
            }
            return false;
        }
        bool CanFoldMore(){
            return moreOpen && !closing && !managingActions && !dragging && shortcutMenu==null &&
                CanChangeLayout() && HasSection(Category.QuickActions);
        }
        void StartOutsideClick(object sender,MouseButtonEventArgs e){
            outsidePress=null;
            if(!CanFoldMore() || heldTile!=null || ActionTarget(e.OriginalSource as DependencyObject))return;
            outsideButton=e.ChangedButton;
            outsidePress=e.GetPosition(actionInput);
        }
        void CheckOutsideDrag(object sender,MouseEventArgs e){
            if(!outsidePress.HasValue)return;
            var delta=e.GetPosition(actionInput)-outsidePress.Value;
            if(floatingTile!=null || Math.Abs(delta.X)>=SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(delta.Y)>=SystemParameters.MinimumVerticalDragDistance)outsidePress=null;
        }
        void FinishOutsideClick(object sender,MouseButtonEventArgs e){
            if(!outsidePress.HasValue || outsideButton!=e.ChangedButton)return;
            CheckOutsideDrag(sender,e);
            if(!outsidePress.HasValue)return;
            outsidePress=null;
            // Run the button's click before rebuilding the action list.
            outsideFoldQueued=true;
            Dispatcher.BeginInvoke(new Action(delegate{
                outsideFoldQueued=false;
                FoldMore();
            }));
        }
        void LeaveActions(object sender,EventArgs e){
            outsidePress=null;
            // A launcher can take focus after the button was released. That is still an action.
            if(Mouse.LeftButton==MouseButtonState.Pressed || Mouse.RightButton==MouseButtonState.Pressed)
                Dispatcher.BeginInvoke(new Action(FoldMore));
        }
        void FoldMore(){
            if(!CanFoldMore() || heldTile!=null || actionInput==null)return;
            if(openPicker.HasValue && IsMoreAction(TileId(openPicker.Value))){
                if(openPicker==PanelKind.Sound)inlineMixer=false;
                openPicker=null;
            }
            moreOpen=animateMore=false;
            RefreshActionView();
        }
        void ToggleMore(){
            if(!CanChangeLayout())return;
            bool expand=!moreOpen;
            bool focus=InputManager.Current.MostRecentInputDevice is KeyboardDevice ||
                (moreMotion!=null && moreMotion.IsKeyboardFocusWithin);
            Action change=delegate{
                if(openPicker.HasValue){
                    if(openPicker==PanelKind.Sound)inlineMixer=false;
                    openPicker=null;
                }
                moreOpen=expand;animateMore=expand;
                RefreshActionView();
                if(focus && moreToggle!=null)moreToggle.Focus();
                if(expand && moreMotion!=null && !MotionEnabled)moreMotion.BringIntoView();
            };
            if(expand)change();else CloseThen(moreMotion,change);
        }
        void QuickActionHeading(){
            moreMotion=null;moreToggle=null;shortcutButtons.Clear();
            var row=Columns(0,-1);row.Margin=new Thickness(0,8,0,9);row.Height=24;
            Place(row,0,GroupHandle(HomeGroup.Actions,"Quick actions"));
            var face=Columns(-1,20);
            Place(face,0,Label(moreOpen?"Fewer actions":"More actions",13,Mint));
            var arrow=Glyph("next",Mint,11);arrow.RenderTransformOrigin=new Point(.5,.5);
            arrow.RenderTransform=new RotateTransform(moreOpen?-90:90);Place(face,1,arrow);
            moreToggle=ActionButton(face,"More actions, "+(moreOpen?"expanded":"collapsed"),ToggleMore,Panel,Panel);
            moreToggle.Padding=new Thickness(6,0,0,0);
            moreToggle.ToolTip=moreOpen?"Collapse extra actions (Esc)":"Show more actions below the pinned row";
            AutomationProperties.SetHelpText(moreToggle,(string)moreToggle.ToolTip);
            Place(row,1,moreToggle);body.Children.Add(row);
        }
        Button LauncherTile(Shortcut item,bool saved){
            // Missing companions can still be reordered, pinned and unpinned.
            bool unavailable=LocalTool(item.Target)!=null && !File.Exists(ShortcutPath(item.Target));
            if(unavailable)item=new Shortcut(item.Target,item.Icon,item.Title,MissingTool(item.Target));
            var tile=QuickAction(item.Icon,item.Title,item.Title,()=>LaunchShortcut(item),secondary:!saved,type:QuickActionType.Launcher);
            tile.Tag=item;tile.ToolTip=item.Help;
            if(unavailable)AutomationProperties.SetItemStatus(tile,"Unavailable");
            shortcutButtons[item.Target]=tile;
            AttachPinMenu(tile,item,saved);
            return tile;
        }
    }
}
