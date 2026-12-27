using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace QuickMenu {
    internal partial class Palette {
        // Main IDs refer to shortcut slots, so replacing a card inherits its tile position.
        // More keeps the positions of pinned launchers for when they are unpinned.
        const int LauncherStart=10,PrimaryTile=6;
        int TileSlot(int id){return id==PrimaryTile?0:id;}
        int TileId(PanelKind kind){int i=Array.IndexOf(slots,kind);return i==0?PrimaryTile:i;}
        readonly List<int> actionOrder=new List<int>(),moreOrder=new List<int>();
        readonly Dictionary<int,Button> orderTiles=new Dictionary<int,Button>();
        static int LauncherId(Destination target){return LauncherStart+(int)target;}
        static IEnumerable<int> MainIds(int count,IEnumerable<Destination> pins){
            return new[]{PrimaryTile}.Concat(Enumerable.Range(1,count)).Concat(pins.Select(LauncherId));
        }
        IEnumerable<int> MoreIds(){return AvailableActions().Select(s=>LauncherId(s.Target));}
        const int PinEnd=-1,DrawerEnd=-2;
        Button managementTile;
        bool IsMoreAction(int id){
            if(id==PinEnd || id==DrawerEnd)return id==DrawerEnd;
            return id>=LauncherStart?!pinnedShortcuts.Contains((Destination)(id-LauncherStart)):moreOrder.Contains(id);
        }
        bool TileVisible(int id){
            if(id>=LauncherStart)return !HiddenAction(id);
            var panel=slots[TileSlot(id)];
            return (!HasSection(Category.System) || !IsLarge(panel)) && !HiddenAction((int)panel);
        }
        bool TransferAction(int item,int target){
            if(!orderTiles.ContainsKey(item) || (target>0 && !orderTiles.ContainsKey(target)))return false;
            bool pin=IsMoreAction(item);
            if(pin==IsMoreAction(target))return false;
            if(actionOrder.Count==0)actionOrder.AddRange(MainIds(slots.Length-1,pinnedShortcuts));
            if(moreOrder.Count==0)moreOrder.AddRange(MoreIds());
            if(item>=LauncherStart){
                var app=(Destination)(item-LauncherStart);
                if(pin)pinnedShortcuts.Add(app);
                else {pinnedShortcuts.Remove(app);actionOrder.Remove(item);}
            }else if(pin)moreOrder.Remove(item);
            var order=pin?actionOrder:moreOrder;
            order.Remove(item);
            int at=order.IndexOf(target);
            if(at<0)order.Add(item);else order.Insert(at,item);
            if(openPicker.HasValue && TileId(openPicker.Value)==item){
                if(openPicker==PanelKind.Sound)inlineMixer=false;
                openPicker=null;
            }
            RefreshActionView();return true;
        }
        bool SameActionRow(int a,int b){
            return orderTiles.ContainsKey(a) && orderTiles.ContainsKey(b) && IsMoreAction(a)==IsMoreAction(b);
        }
        bool MoveAction(int item,int target){
            if(!CanChangeLayout() || item==target)return false;
            if(IsMoreAction(item)!=IsMoreAction(target))return TransferAction(item,target);
            if(!SameActionRow(item,target))return false;
            bool extra=IsMoreAction(item);
            var order=extra?moreOrder:actionOrder;
            if(order.Count==0)order.AddRange(extra?MoreIds():MainIds(slots.Length-1,pinnedShortcuts));
            var visible=order.Where(id=>SameActionRow(item,id)).ToList();
            int from=visible.IndexOf(item),to=visible.IndexOf(target);
            if(from<0 || to<0)return false;
            visible.RemoveAt(from);visible.Insert(to,item);
            // Leave hidden slots in place when an action is currently expanded.
            int next=0;
            for(int i=0;i<order.Count;i++)if(SameActionRow(item,order[i]))order[i]=visible[next++];
            if(!MoveWithinActionGrid(orderTiles[item],orderTiles[target],to-from))RefreshActionView();
            Button moved;
            if(InputManager.Current.MostRecentInputDevice is KeyboardDevice && orderTiles.TryGetValue(item,out moved)){moved.Focus();moved.BringIntoView();}
            return true;
        }
        static void PositionActionTile(Button tile,int index,int columns,bool above){
            tile.Margin=new Thickness(0,above || index>=columns?ActionGap:0,0,0);
            Grid.SetRow(tile,index/columns);
            Grid.SetColumn(tile,(index%columns)*2);
        }
        bool MoveWithinActionGrid(Button tile,Button target,int delta){
            if(!HasSection(Category.QuickActions) || openPicker.HasValue || PickingSection || managingActions ||
                choosingApp || inlineEditor!=null || shortcutMenu!=null || heldTile!=null || dragging || error!=null)return false;
            // Start consumes an error into a leading paragraph. Footer may also
            // carry a one-shot message. Allow the usual rebuild to clear either.
            var row=sectionPicker==null?null:sectionPicker.Parent as Grid;
            var footer=row==null?null:row.Parent as StackPanel;
            if(footer==null || footer.Children.Count!=1 || body.Children.Count==0 || body.Children[0] is TextBlock)return false;
            var grid=tile.Parent as Grid;
            if(grid==null || target.Parent!=grid)return false;
            int from=grid.Children.IndexOf(tile),to=grid.Children.IndexOf(target);
            int columns=(grid.ColumnDefinitions.Count+1)/2;
            if(from<0 || to<0 || to-from!=delta || columns<1 || columns>4 || !(grid.Children[0] is Button))return false;
            int first=Math.Min(from,to),last=Math.Max(from,to);
            for(int i=first;i<=last;i++)if(!(grid.Children[i] is Button) || grid.Children[i]==managementTile)return false;
            bool above=((Button)grid.Children[0]).Margin.Top>0;
            SavePreviewPanel();
            // Child order controls keyboard traversal and automation, so move
            // the actual element as well as the affected row and column slots.
            grid.Children.RemoveAt(from);
            grid.Children.Insert(to,tile);
            for(int i=first;i<=last;i++)PositionActionTile((Button)grid.Children[i],i,columns,above);
            StopTimeout();RestartTimeout();
            if(!testing)SaveLayout();
            RestorePreviewPanel();
            return true;
        }
        Grid ActionGrid(int[] ids,int start,int end,int columns,bool extra,bool above,Master.State master,bool? hidden){
            var grid=Columns(Enumerable.Range(0,columns*2-1).Select(k=>k%2==0?0:ActionGap).ToArray());
            if(extra)AutomationProperties.SetName(grid,"Additional quick actions");
            else if((start==4 || (start==0 && ids.Length<=4)) && ids.Any(id=>id>=LauncherStart))
                AutomationProperties.SetName(grid,"Pinned quick actions");
            for(int i=start;i<end;i++){
                int id=ids[i],index=i-start;
                if(index%columns==0)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                Button tile;
                if(id==0){
                    tile=QuickAction("prefs","Manage actions","Manage actions",OpenActionManager,secondary:true,type:QuickActionType.Launcher);
                    tile.Tag=actionEditorToken;managementTile=tile;
                }else if(id<LauncherStart){
                    var item=slots[TileSlot(id)];
                    tile=ActionTile(item,master,hidden,extra);shortcuts[item]=tile;
                    HookSwap(tile,item);
                }else tile=LauncherTile(AvailableActions().First(s=>LauncherId(s.Target)==id),!extra);
                if(id!=0){
                    orderTiles.Add(id,tile);
                    HookOrderedAction(tile,id,extra);
                    if(id<LauncherStart)AddHideCommand(tile,(int)slots[TileSlot(id)]);
                }
                PositionActionTile(tile,index,columns,above);
                grid.Children.Add(tile);
            }
            return grid;
        }
        void DrawOrderedActions(List<Output> outs,string current,Master.State master,bool? hidden){
            orderTiles.Clear();managementTile=null;
            var main=actionOrder.Count==0?MainIds(slots.Length-1,pinnedShortcuts):actionOrder;
            var ids=main.Where(id=>!IsMoreAction(id) && TileVisible(id)).ToArray();
            int columns=Math.Min(ids.Length,4);
            int pickerIndex=openPicker.HasValue?Array.IndexOf(ids,TileId(openPicker.Value)):-1;
            int pickerAfter=pickerIndex<0?-1:Math.Min(ids.Length,(pickerIndex/columns+1)*columns);
            // Keep a single grid for overflow rows unless a picker separates them.
            for(int start=0;start<ids.Length;){
                int end=start==0?Math.Min(columns,ids.Length):ids.Length;
                if(pickerAfter>start && pickerAfter<end)end=pickerAfter;
                body.Children.Add(ActionGrid(ids,start,end,columns,false,start>0,master,hidden));
                if(end==pickerAfter){
                    var picker=PanelView(openPicker.Value,false,outs,current,master,hidden);
                    var wrapper=PickerBridge(picker,shortcuts[openPicker.Value]);
                    pickerMotion=PanelMotion.Open(wrapper,animatePicker,pickerFrom);
                    body.Children.Add(pickerMotion);animatePicker=false;
                }
                start=end;
            }
            if(!moreOpen)return;
            var extras=moreOrder.Count==0?MoreIds():moreOrder;
            var others=extras.Where(id=>IsMoreAction(id) && TileVisible(id)).Concat(new[]{0}).ToArray();
            FrameworkElement grid;
            if(managingActions)grid=ManagementView();
            else {
                int index=openPicker.HasValue?Array.IndexOf(others,TileId(openPicker.Value)):-1;
                int split=index<0?others.Length:Math.Min(others.Length,(index/4+1)*4);
                grid=ActionGrid(others,0,split,4,true,ids.Length>0,master,hidden);
                if(index>=0){
                    var host=new StackPanel();
                    host.Children.Add(grid);
                    var picker=PanelView(openPicker.Value,false,outs,current,master,hidden);
                    var wrapper=PickerBridge(picker,shortcuts[openPicker.Value]);
                    pickerMotion=PanelMotion.Open(wrapper,animatePicker,pickerFrom);
                    host.Children.Add(pickerMotion);animatePicker=false;
                    if(split<others.Length)host.Children.Add(ActionGrid(others,split,others.Length,4,true,true,master,hidden));
                    grid=host;
                }
            }
            moreMotion=PanelMotion.Open(grid,animateMore);animateMore=false;
            body.Children.Add(moreMotion);
        }
    }
}
