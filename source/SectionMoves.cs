using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace QuickMenu {
    internal partial class Palette {
        readonly Dictionary<PanelKind,Button> panelTitles=new Dictionary<PanelKind,Button>();
        readonly Dictionary<Category,Button> sectionHandles=new Dictionary<Category,Button>();
        bool movingPanel;
        bool blankGrab;
        Category? heldSection,hoverSection;
        partial void PreviewOrderChanged();
        bool CanMoveSections(){
            return sections.Count>1 && home && compact==Compact.Full && !busy && pending==null && !askingQuit;
        }
        // Only empty surfaces participate. Let actual controls keep native input,
        // even if the pointer landed on their icon, thumb, text or disabled state.
        bool EmptySectionSurface(MouseEventArgs e){
            if(!CanMoveGroups() || heldTile!=null)return false;
            for(var node=e.OriginalSource as DependencyObject;node!=null && node!=body;){
                if(node is ButtonBase || node is Slider || node is Thumb || node is TextBoxBase ||
                   node is Selector || node is ScrollBar || node is PasswordBox)return false;
                var visual=node as Visual;
                if(visual is FrameworkElement && ((FrameworkElement)visual).Cursor==Cursors.SizeAll)return false;
                node=visual!=null?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);
            }
            return true;
        }
        void EmptySectionCursor(object sender,QueryCursorEventArgs e){
            if(!EmptySectionSurface(e) || !EmptyDragAt(e.GetPosition(dragLayer),false))return;
            e.Cursor=Cursors.SizeAll;e.Handled=true;
        }
        void EmptySectionPress(object sender,MouseButtonEventArgs e){
            if(!EmptySectionSurface(e))return;
            var at=e.GetPosition(dragLayer);
            if(!ArmEmptyDrag(at))return;
            if(!heldTile.CaptureMouse()){CancelActionDrag();return;}
            pressAt=at;e.Handled=true;StopTimeout();
        }
        bool ArmEmptyDrag(Point at){return EmptyDragAt(at,true);}
        bool EmptyDragAt(Point at,bool arm){
            if(heldTile!=null || !CanMoveGroups())return false;
            if(CanChangeLayout()){
                foreach(var pair in panelTitles){
                    if(!DragBounds(largeZones[pair.Key]).Contains(at))continue;
                    if(arm){heldKind=pair.Key;heldTile=pair.Value;movingPanel=true;blankGrab=true;}
                    return true;
                }
            }
            var id=GroupAt(at);
            if(!id.HasValue || !groupHandles.ContainsKey(id.Value))return false;
            if(arm){heldGroup=id;heldTile=groupHandles[id.Value];blankGrab=true;}
            return true;
        }
        bool MoveSection(Category item,Category target){
            if(!CanMoveSections() || item==target || !HasSection(item) || !HasSection(target))return false;
            int index=sections.IndexOf(target);
            var was=category;
            sections.Remove(item);sections.Insert(index,item);
            RegroupTabs();
            RefreshActionView();
            if(was!=category)PreviewOrderChanged();
            if(InputManager.Current.MostRecentInputDevice is KeyboardDevice)sectionHandles[item].Focus();
            return true;
        }
        bool MovePanel(PanelKind item,PanelKind target){
            if(!CanChangeLayout() || addedPanels.Count==0 || item==target || !IsLarge(item) || !IsLarge(target) ||
                !CanSwap(item,target))return false;
            // Exchange the two positions, keeping paired columns in the same places.
            var order=new[]{slots[0]}.Concat(addedPanels).ToArray();
            var right=order.Select(rightPanels.Contains).ToArray();
            int a=Array.IndexOf(order,item),b=Array.IndexOf(order,target);
            order[a]=target;order[b]=item;
            int primary=Array.IndexOf(slots,order[0]);
            slots[primary]=slots[0];slots[0]=order[0];
            addedPanels.Clear();addedPanels.AddRange(order.Skip(1));
            rightPanels.Clear();rightPanels.UnionWith(order.Where((panel,index)=>right[index]));
            ExchangeGroups((HomeGroup)item,(HomeGroup)target);
            openingFrom=0;openingPanel=item;RefreshActionView();
            if(InputManager.Current.MostRecentInputDevice is KeyboardDevice)panelTitles[item].Focus();
            return true;
        }
        void HookTitle(Button title,PanelKind panel,Category? section=null){
            title.Cursor=Cursors.SizeAll;
            if(section.HasValue)sectionHandles[section.Value]=title;
            else {panelTitles[panel]=title;SectionMenu(title,Category.System);}
            string hint=section.HasValue?"Drag to rearrange sections":"Drag to move this group or swap two panels";
            title.ToolTip=hint;
            AutomationProperties.SetHelpText(title,hint+" · Ctrl+Up or Ctrl+Down moves the "+(section.HasValue?"section":"panel"));
            title.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(Keyboard.Modifiers!=ModifierKeys.Control || (e.Key!=Key.Up && e.Key!=Key.Down))return;
                e.Handled=true;if(e.IsRepeat || heldTile!=null)return;
                int delta=e.Key==Key.Up?-1:1;
                if(section.HasValue){
                    int index=sections.IndexOf(section.Value)+delta;
                    if(index>=0 && index<sections.Count)MoveSection(section.Value,sections[index]);
                }else{
                    if(delta<0 && rightPanels.Contains(panel))MovePanel(panel,(PanelKind)PanelGroup(panel));
                    else if(delta>0 && HasRight(panel))MovePanel(panel,addedPanels[addedPanels.IndexOf(panel)+1]);
                    else StepGroup(PanelGroup(panel),delta);
                }
            };
            HookDragInput(title,panel,!section.HasValue,section);
        }
        void ShowSectionDrop(Point at){
            hoverSection=null;
            var target=GroupAt(at);
            if(target.HasValue && OwnerOf(target.Value)!=heldSection){
                hoverSection=OwnerOf(target.Value);
                var top=DragBounds(groupViews[target.Value]);
                bool before=sections.IndexOf(heldSection.Value)>sections.IndexOf(hoverSection.Value);
                dropCaption.Text=before?"Move above":"Move below";
                dropMark.BorderThickness=new Thickness(0,before?3:0,0,before?0:3);
                dropMark.Width=body.ActualWidth;dropMark.Height=top.Height;
                Canvas.SetTop(dropMark,top.Top);Canvas.SetLeft(dropMark,0);
            }
            dropMark.Visibility=dropCaption.Visibility=hoverSection.HasValue?Visibility.Visible:Visibility.Collapsed;
            PositionChip(at);
        }
    }
}
