using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace QuickMenu {
    internal partial class Palette {
        // Stable IDs. The first five follow PanelKind so replacing a card keeps
        // its position, even between two groups belonging to other tabs.
        enum HomeGroup { Sound,Display,Master,Screenshot,Taskbar,Mic,Actions,Performance,Shortcuts }
        readonly List<HomeGroup> groupOrder=new List<HomeGroup>();
        readonly List<HomeGroup> visibleGroups=new List<HomeGroup>();
        readonly Dictionary<HomeGroup,StackPanel> groupViews=new Dictionary<HomeGroup,StackPanel>();
        readonly Dictionary<HomeGroup,Button> groupHandles=new Dictionary<HomeGroup,Button>();
        HomeGroup? heldGroup,hoverGroup;
        int groupStart;
        static Category OwnerOf(HomeGroup id){
            if(id==HomeGroup.Actions)return Category.QuickActions;
            if(id==HomeGroup.Shortcuts)return Category.Shortcuts;
            if(id==HomeGroup.Performance)return Category.Performance;
            return Category.System;
        }
        static bool CardGroup(HomeGroup id){return (int)id<=(int)HomeGroup.Mic;}
        static string GroupName(HomeGroup id){
            switch(id){
                case HomeGroup.Actions:return "Quick actions";
                default:return CardGroup(id)?PanelName((PanelKind)id):id.ToString();
            }
        }
        HomeGroup PanelGroup(PanelKind panel){
            if(!rightPanels.Contains(panel))return (HomeGroup)panel;
            int i=addedPanels.IndexOf(panel);
            return (HomeGroup)(i<=0?slots[0]:addedPanels[i-1]);
        }
        void ResetGroups(){
            groupViews.Clear();groupHandles.Clear();visibleGroups.Clear();
            largeZones.Clear();largeCards.Clear();panelTitles.Clear();shortcuts.Clear();
            orderTiles.Clear();
        }
        void TakeGroup(){
            if(visibleGroups.Count==0)return;
            var key=visibleGroups.Last();
            var view=new StackPanel{Background=Brushes.Transparent};
            AutomationProperties.SetName(view,"Group, "+GroupName(key));
            while(body.Children.Count>groupStart){
                var child=body.Children[groupStart];
                body.Children.RemoveAt(groupStart);view.Children.Add(child);
            }
            groupViews.Add(key,view);
        }
        void BeginGroup(HomeGroup id){
            TakeGroup();groupStart=body.Children.Count;
            visibleGroups.Add(id);
        }
        void ArrangeGroups(){
            TakeGroup();
            // Hidden groups keep their positions. A newly added category goes
            // last, while another permanent card follows the other cards.
            // Render audio only once even when the buttons and the panel are separated.
            var ordered=visibleGroups.OrderBy(g=>sections.IndexOf(OwnerOf(g))).ToArray();
            visibleGroups.Clear();visibleGroups.AddRange(ordered);
            if(groupOrder.Count>0){
                foreach(var id in visibleGroups){
                    if(groupOrder.Contains(id))continue;
                    int prior=CardGroup(id)?groupOrder.FindLastIndex(g=>CardGroup(g) && groupViews.ContainsKey(g)):-1;
                    if(prior>=0)groupOrder.Insert(prior+1,id);else groupOrder.Add(id);
                }
                visibleGroups.Sort((a,b)=>groupOrder.IndexOf(a).CompareTo(groupOrder.IndexOf(b)));
            }
            Category? priorOwner=null;
            foreach(var id in visibleGroups){
                var owner=OwnerOf(id);
                if(priorOwner.HasValue && priorOwner!=owner)
                    body.Children.Add(new Border{Height=1,Background=B(Line),Margin=new Thickness(0,12,0,5)});
                body.Children.Add(groupViews[id]);
                priorOwner=owner;
            }
        }
        void ExchangeGroups(HomeGroup a,HomeGroup b){
            int i=groupOrder.IndexOf(a),j=groupOrder.IndexOf(b);
            if(i>=0)groupOrder[i]=b;
            if(j>=0)groupOrder[j]=a;
        }
        bool CanMoveGroups(){
            return home && compact==Compact.Full && !askingQuit && !busy && pending==null && visibleGroups.Count>1;
        }
        HomeGroup? GroupAt(Point at){
            if(!new Rect(dragLayer.RenderSize).Contains(at))return null;
            foreach(var key in visibleGroups)
                if(DragBounds(groupViews[key]).Contains(at))return key;
            return null;
        }
        Button PanelHandle(PanelKind panel){
            var handle=new Button{Content=Label(PanelTitle(panel),14,White,true),Template=plusTemplate,
                HorizontalAlignment=HorizontalAlignment.Left};
            ToolTipService.SetIsEnabled(handle,false);
            AutomationProperties.SetName(handle,"Reorder "+PanelTitle(panel));
            HookTitle(handle,panel);
            return handle;
        }
        Button GroupHandle(HomeGroup key,string title){
            var button=new Button{Content=Label(title,14,White,true),Template=plusTemplate,
                Cursor=Cursors.SizeAll,HorizontalAlignment=HorizontalAlignment.Left};
            ToolTipService.SetIsEnabled(button,false);
            AutomationProperties.SetName(button,"Reorder "+title);
            AutomationProperties.SetHelpText(button,"Drag to reorder, or use Ctrl+Up and Ctrl+Down");
            groupHandles[key]=button;SectionMenu(button,OwnerOf(key));
            button.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(Keyboard.Modifiers!=ModifierKeys.Control || (e.Key!=Key.Up && e.Key!=Key.Down))return;
                e.Handled=true;
                if(!e.IsRepeat && heldTile==null)StepGroup(key,e.Key==Key.Up?-1:1);
            };
            HookDragInput(button,PanelKind.Sound,false,null,key);
            return button;
        }
        void StepGroup(HomeGroup source,int delta){
            int i=visibleGroups.IndexOf(source)+delta;
            if(i<0 || i>=visibleGroups.Count)return;
            HomeGroup target=visibleGroups[i];
            if(CardGroup(source) && CardGroup(target))MovePanel((PanelKind)source,(PanelKind)target);
            else MoveGroup(source,target);
        }
        bool MoveGroup(HomeGroup source,HomeGroup target){
            if(source==target || !CanMoveGroups() || !visibleGroups.Contains(source) || !visibleGroups.Contains(target))return false;
            if(groupOrder.Count==0)groupOrder.AddRange(visibleGroups);
            int to=groupOrder.IndexOf(target);
            groupOrder.Remove(source);groupOrder.Insert(to,source);
            // Each distinct category has a divider between adjacent groups.
            // Move just the source and the divider on the target side. Mixed
            // cards may need new dividers, so keep the full layout path there.
            int from=body.Children.IndexOf(groupViews[source]);
            int dest=body.Children.IndexOf(groupViews[target]);
            bool distinct=visibleGroups.Select(OwnerOf).Distinct().Count()==visibleGroups.Count;
            if(!distinct || from<0 || dest<0 || Math.Abs(dest-from)<2 || error!=null ||
                homeNotice || PickingSection || choosingApp || managingActions)RefreshActionView();
            else {
                SavePreviewPanel();
                bool down=dest>from;
                var divider=body.Children[down?from+1:from-1];
                body.Children.RemoveRange(down?from:from-1,2);
                body.Children.Insert(down?dest-1:dest,divider);
                body.Children.Insert(dest,groupViews[source]);
                visibleGroups.Sort((a,b)=>groupOrder.IndexOf(a).CompareTo(groupOrder.IndexOf(b)));
                StopTimeout();RestartTimeout();
                if(!testing)SaveLayout();
                RestorePreviewPanel();
            }
            if(InputManager.Current.MostRecentInputDevice is KeyboardDevice){
                var handle=CardGroup(source)?panelTitles[(PanelKind)source]:groupHandles[source];
                handle.Focus();handle.BringIntoView();
            }
            return true;
        }
        void RegroupTabs(){
            if(groupOrder.Count==0)return;
            // A deliberate whole-tab move gathers its groups but keeps the
            // user's ordering inside each category.
            var order=sections.Concat(Enum.GetValues(typeof(Category)).Cast<Category>()).Distinct().ToList();
            var all=groupOrder.OrderBy(v=>order.IndexOf(OwnerOf(v))).ToArray();
            groupOrder.Clear();groupOrder.AddRange(all);
        }
        bool TryGroupDrop(Point at){
            var source=heldGroup??PanelGroup(heldKind);
            var target=GroupAt(at);
            if(movingPanel && target.HasValue && CardGroup(target.Value)){
                if(hoverGroup.HasValue)dropMark.Visibility=dropCaption.Visibility=Visibility.Collapsed;
                hoverGroup=null;
                dropMark.BorderThickness=new Thickness(0,0,0,3);
                return false;
            }
            hoverPanel=null;
            hoverGroup=target==source?null:target;
            if(hoverGroup.HasValue){
                var area=DragBounds(groupViews[hoverGroup.Value]);
                bool before=visibleGroups.IndexOf(source)>visibleGroups.IndexOf(hoverGroup.Value);
                dropCaption.Text=before?"Move above":"Move below";
                dropMark.BorderThickness=new Thickness(0,before?3:0,0,before?0:3);
                dropMark.Width=area.Width;dropMark.Height=area.Height;
                Canvas.SetLeft(dropMark,area.Left);Canvas.SetTop(dropMark,area.Top);
            }
            dropMark.Visibility=dropCaption.Visibility=hoverGroup.HasValue?Visibility.Visible:Visibility.Collapsed;
            PositionChip(at);return true;
        }
    }
}
