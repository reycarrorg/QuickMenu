using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace QuickMenu {
    internal partial class Palette {
        // Render above the scrolling content without moving the targets or intercepting input.
        readonly Canvas dragLayer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
        readonly Dictionary<PanelKind,Border> largeCards=new Dictionary<PanelKind,Border>();
        readonly DispatcherTimer dragScroll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(28)};
        Button heldTile;
        PanelKind heldKind;
        Point pressAt,dragAt;
        Border floatingTile,dropMark;
        TextBlock dropCaption;
        PanelKind? hoverPanel;
        int heldAction,hoverAction;
        static bool MotionEnabled{get{return SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;}}
        void LiftTile(){
            // Leave the actual controls in view and lift just the source glyph.
            var chip=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            if(heldGroup.HasValue)chip.Children.Add(Label(GroupName(heldGroup.Value),12,White,true));
            else if(heldSection.HasValue)chip.Children.Add(Glyph(sectionIcons[(int)heldSection.Value],White,16));
            else if(movingPanel)chip.Children.Add(Glyph(heldKind==PanelKind.Sound?"speakers":heldKind==PanelKind.Display?"screen":
                heldKind==PanelKind.Mic?"mic":heldKind==PanelKind.Screenshot?"snip":heldKind==PanelKind.Master?"keyboard":"bar",White,16));
            else{
                var face=heldTile.Content as StackPanel ?? (StackPanel)((Grid)heldTile.Content).Children[0];
                var glyph=new VisualBrush(face.Children[0]){Stretch=Stretch.Uniform};
                chip.Children.Add(new Border{Width=16,Height=16,Background=glyph});
            }
            dropCaption=Label("",12,White,true);
            dropCaption.Margin=new Thickness(6,0,1,0);
            dropCaption.Visibility=Visibility.Collapsed;chip.Children.Add(dropCaption);
            floatingTile=new Border{Height=30,CornerRadius=new CornerRadius(6),Padding=new Thickness(8,0,8,0),
                Background=B(Cell),BorderThickness=new Thickness(1),BorderBrush=B("#526070"),
                Child=chip,RenderTransformOrigin=new Point(.5,.5)};
            if(MotionEnabled){
                floatingTile.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=9,Opacity=.25,ShadowDepth=2,Direction=270};
                var scale=new ScaleTransform();floatingTile.RenderTransform=scale;
                var lift=new DoubleAnimation(.88,1,TimeSpan.FromMilliseconds(110)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,lift);scale.BeginAnimation(ScaleTransform.ScaleYProperty,lift);
            }
            // Only the hovered target is marked. Its entire surface has one action.
            var ink=SystemParameters.HighContrast?SystemColors.HighlightBrush:(SolidColorBrush)Solid(Light?"#107C41":"#68DA96");
            dropMark=new Border{Visibility=Visibility.Collapsed,SnapsToDevicePixels=true,
                CornerRadius=new CornerRadius(heldSection.HasValue?5:6),BorderBrush=ink,BorderThickness=new Thickness(0,0,0,3),
                Background=SystemParameters.HighContrast?null:new SolidColorBrush(ink.Color){Opacity=heldSection.HasValue?.05:.08}};
            if(!heldSection.HasValue)dropCaption.Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:ink;
            dragLayer.Children.Add(dropMark);dragLayer.Children.Add(floatingTile);
            heldTile.Opacity=.46;heldTile.Cursor=movingPanel || heldSection.HasValue || heldGroup.HasValue?Cursors.SizeAll:Cursors.Hand;
            if(heldTile.IsMouseCaptured && viewport.ScrollableHeight>0){
                viewport.ScrollChanged+=DragScrolled;
                dragScroll.Tick+=ScrollWhileDragging;dragScroll.Start();
            }
        }
        void DragScrolled(object sender,ScrollChangedEventArgs args){
            if(floatingTile!=null && args.VerticalChange!=0)MoveTile(dragAt);
        }
        void ScrollWhileDragging(object sender,EventArgs args){
            if(floatingTile==null || heldTile==null || !heldTile.IsMouseCaptured ||
                !new Rect(dragLayer.RenderSize).Contains(dragAt))return;
            double y=dragAt.Y,room=dragLayer.ActualHeight;
            if(y<28)viewport.ScrollToVerticalOffset(viewport.VerticalOffset-12);
            else if(y>room-28)viewport.ScrollToVerticalOffset(viewport.VerticalOffset+12);
        }
        Rect DragBounds(FrameworkElement element){
            return new Rect(element.TranslatePoint(new Point(),dragLayer),element.RenderSize);
        }
        PanelKind? FindDrop(Point at,out Rect mark){
            mark=Rect.Empty;
            if(!new Rect(dragLayer.RenderSize).Contains(at))return null;
            foreach(var entry in largeZones){
                if(entry.Key==heldKind || !CanSwap(heldKind,entry.Key) || !DragBounds(entry.Value).Contains(at))continue;
                var card=DragBounds(largeCards[entry.Key]);
                if(card.IsEmpty || card.Width<=0 || card.Height<=0)continue;
                mark=card;
                return entry.Key;
            }
            return null;
        }
        bool TryOrderDrop(Point at){
            if(heldAction==0)return false;
            if(new Rect(dragLayer.RenderSize).Contains(at)){
                foreach(var entry in orderTiles){
                    if(entry.Key==heldAction)continue;
                    var area=DragBounds(entry.Value);
                    if(!area.Contains(at))continue;
                    var source=DragBounds(heldTile);
                    bool cross=!SameActionRow(heldAction,entry.Key);
                    bool earlier=cross || area.Top<source.Top || (Math.Abs(area.Top-source.Top)<1 && area.Left<source.Left);
                    hoverAction=entry.Key;hoverPanel=null;
                    dropMark.Visibility=dropCaption.Visibility=Visibility.Visible;
                    dropCaption.Text=cross?(IsMoreAction(heldAction)?"Pin":"Unpin"):earlier?"Move before":"Move after";
                    dropMark.Width=area.Width;dropMark.Height=area.Height;
                    dropMark.BorderThickness=new Thickness(earlier?3:0,0,earlier?0:3,0);
                    Canvas.SetLeft(dropMark,area.Left);Canvas.SetTop(dropMark,area.Top);
                    PositionChip(at);return true;
                }
                bool fromDrawer=IsMoreAction(heldAction);
                var end=fromDrawer?(FrameworkElement)groupHandles[HomeGroup.Actions]:managementTile;
                if(!fromDrawer && (end==null || !DragBounds(end).Contains(at)))end=moreToggle;
                if(end!=null && DragBounds(end).Contains(at)){
                    var area=DragBounds(end);
                    hoverAction=fromDrawer?PinEnd:DrawerEnd;hoverPanel=null;
                    dropMark.Visibility=dropCaption.Visibility=Visibility.Visible;
                    dropCaption.Text=fromDrawer?"Pin":"Unpin";
                    dropMark.Width=area.Width;dropMark.Height=area.Height;
                    dropMark.BorderThickness=new Thickness(0,0,0,3);
                    Canvas.SetLeft(dropMark,area.Left);Canvas.SetTop(dropMark,area.Top);
                    PositionChip(at);return true;
                }
            }
            if(hoverAction!=0){
                hoverAction=0;dropMark.Visibility=dropCaption.Visibility=Visibility.Collapsed;
                dropMark.BorderThickness=new Thickness(0,0,0,3);
            }
            if(heldAction<LauncherStart && HasPicker(heldKind))return false;
            PositionChip(at);return true;
        }
        void MoveTile(Point at){
            dragAt=at;
            if(floatingTile==null)LiftTile();
            if(heldSection.HasValue){ShowSectionDrop(at);return;}
            if((heldGroup.HasValue || movingPanel) && TryGroupDrop(at))return;
            if(TryOrderDrop(at))return;
            Rect bounds;
            var target=FindDrop(at,out bounds);
            if(hoverPanel!=target){
                hoverPanel=target;
                dropCaption.Visibility=target.HasValue?Visibility.Visible:Visibility.Collapsed;
                dropMark.Visibility=dropCaption.Visibility;
                dropCaption.Text=!target.HasValue?"":movingPanel?"Swap":"Replace";
                if(target.HasValue && MotionEnabled && PresentationSource.FromVisual(dragLayer)!=null)
                    dropMark.BeginAnimation(OpacityProperty,new DoubleAnimation(.3,1,TimeSpan.FromMilliseconds(85)));
            }
            if(target.HasValue){
                dropMark.Width=bounds.Width;dropMark.Height=bounds.Height;
                Canvas.SetLeft(dropMark,bounds.Left);Canvas.SetTop(dropMark,bounds.Top);
            }
            PositionChip(at);
        }
        void PositionChip(Point at){
            // Keep the pointer and the insertion edge clear. The chip never handles input.
            floatingTile.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double width=floatingTile.DesiredSize.Width;
            double x=Math.Max(3,Math.Min(at.X-width/2,dragLayer.ActualWidth-width-4));
            double y=at.Y>=41?at.Y-39:at.Y+10;
            Canvas.SetLeft(floatingTile,Math.Round(x));Canvas.SetTop(floatingTile,Math.Round(y));
            floatingTile.Visibility=new Rect(dragLayer.RenderSize).Contains(at)?Visibility.Visible:Visibility.Hidden;
        }
        void CancelActionDrag(){
            var tile=heldTile;if(tile==null)return;
            heldTile=null;hoverPanel=null;
            dragScroll.Stop();dragScroll.Tick-=ScrollWhileDragging;viewport.ScrollChanged-=DragScrolled;
            dragLayer.Children.Clear();floatingTile=null;dropMark=null;dropCaption=null;
            tile.Opacity=1;tile.Cursor=movingPanel || heldSection.HasValue || heldGroup.HasValue?Cursors.SizeAll:Cursors.Arrow;
            heldGroup=hoverGroup=null;heldAction=hoverAction=0;
            movingPanel=blankGrab=false;heldSection=hoverSection=null;
            if(tile.IsMouseCaptured)tile.ReleaseMouseCapture();
            RestartTimeout();
        }
        bool FinishActionDrag(bool cancel){
            var target=hoverPanel;var item=heldKind;
            bool move=movingPanel;
            var section=heldSection;var other=hoverSection;
            var group=heldGroup??(move?PanelGroup(item):(HomeGroup?)null);
            var groupTarget=hoverGroup;
            int action=heldAction,actionTarget=hoverAction;
            CancelActionDrag();
            if(cancel)return false;
            if(actionTarget!=0)return MoveAction(action,actionTarget);
            if(group.HasValue && groupTarget.HasValue)return MoveGroup(group.Value,groupTarget.Value);
            if(section.HasValue)return !cancel && other.HasValue && MoveSection(section.Value,other.Value);
            if(cancel || !target.HasValue)return false;
            return move?MovePanel(item,target.Value):PlaceAction(item,target.Value,false);
        }
        void HookOrderedAction(Button tile,int id,bool extra) {
            // The grip indicates a tile can become a panel. Launchers only reorder.
            if(!tile.IsEnabled)return;
            if(id<LauncherStart && HasPicker(slots[TileSlot(id)]))PanelGrip(tile);
            string tip=AutomationProperties.GetHelpText(tile);
            AutomationProperties.SetHelpText(tile,tip+(String.IsNullOrEmpty(tip)?"":" · ")+
                (extra?"Drag to reorder More actions":"Drag to reorder quick actions")+" · Alt+Left or Alt+Right");
            tile.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                var key=e.Key==Key.System?e.SystemKey:e.Key;
                if(Keyboard.Modifiers!=ModifierKeys.Alt || (key!=Key.Left && key!=Key.Right))return;
                e.Handled=true;if(e.IsRepeat || heldTile!=null)return;
                var ids=new List<int>();
                foreach(int candidate in orderTiles.Keys)if(SameActionRow(id,candidate))ids.Add(candidate);
                ids.Sort((a,b)=>{
                    var first=DragBounds(orderTiles[a]);var second=DragBounds(orderTiles[b]);
                    int row=first.Top.CompareTo(second.Top);
                    return row==0?first.Left.CompareTo(second.Left):row;
                });
                int i=ids.IndexOf(id)+(key==Key.Left?-1:1);
                if(i>=0 && i<ids.Count)MoveAction(id,ids[i]);
            };
            HookDragInput(tile,id<LauncherStart?slots[TileSlot(id)]:PanelKind.Sound,false,null,null,id);
        }
        void PanelGrip(Button tile){
            var face=(StackPanel)tile.Content;
            tile.Content=null;
            var layer=new Grid{Height=tile.Height-2};
            face.Margin=new Thickness(0,8,0,0);
            layer.Children.Add(face);
            var grip=new Grid{Name="ActionGrip",Height=6,Width=14,IsHitTestVisible=false,
                VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,
                Margin=new Thickness(0,4,0,0)};
            var ink=((TextBlock)face.Children[1]).Foreground;
            for(int row=0;row<2;row++)for(int col=0;col<3;col++){
                grip.Children.Add(new Border{Width=2,Height=2,CornerRadius=new CornerRadius(1),Background=ink,
                    HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                    Margin=new Thickness(col*6,row*4,0,0)});
            }
            Action highlight=delegate{
                bool hot=tile.IsMouseOver || tile.IsKeyboardFocused;
                grip.Opacity=SystemParameters.HighContrast?1:hot?.95:.62;
            };
            tile.MouseEnter+=delegate{highlight();};tile.MouseLeave+=delegate{highlight();};
            tile.IsKeyboardFocusedChanged+=delegate{highlight();};
            highlight();
            layer.Children.Add(grip);tile.Content=layer;
        }
        void HookSwap(Button tile,PanelKind item) {
            bool pair=false;
            foreach(var target in largeZones.Keys)if(CanPair(item,target))pair=true;
            string instructions="Shift+Enter replaces · Ctrl+Enter adds below"+(pair?" · Ctrl+Right pairs":"");
            string hint=!HasPicker(item)?"Switch on or off":FullWidth(item)?"Drag onto a full-width card to replace it":"Drag onto a card to replace it";
            tile.ToolTip=tile.ToolTip+"\n"+hint;
            AutomationProperties.SetHelpText(tile,hint+" · "+instructions);
            tile.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Right && Keyboard.Modifiers==ModifierKeys.Control){
                    e.Handled=true;if(!e.IsRepeat && heldTile==null)PairAction(item);return;
                }
                if(e.Key==Key.Enter && (Keyboard.Modifiers==ModifierKeys.Shift || Keyboard.Modifiers==ModifierKeys.Control)){
                    e.Handled=true;
                    if(!e.IsRepeat && heldTile==null){
                        if(Keyboard.Modifiers==ModifierKeys.Control)AppendAction(item);else PromoteAction(item);
                    }
                }else if(e.Key==Key.Escape && heldTile==tile){e.Handled=true;CancelActionDrag();}
            };
        }
        void HookDragInput(Button tile,PanelKind item,bool move,Category? section,HomeGroup? group=null,int action=0){
            tile.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(section.HasValue?!CanMoveSections():group.HasValue || move?!CanMoveGroups():!CanChangeLayout())return;
                if(!tile.IsEnabled || heldTile!=null || !tile.CaptureMouse())return;
                heldGroup=group;heldAction=action;
                heldTile=tile;heldKind=item;movingPanel=move;heldSection=section;pressAt=e.GetPosition(dragLayer);
                e.Handled=true;tile.Focus();StopTimeout();
            };
            tile.LostMouseCapture+=delegate{if(heldTile==tile)CancelActionDrag();};
            tile.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                if(heldTile!=tile)return;
                if(e.LeftButton!=MouseButtonState.Pressed){CancelActionDrag();return;}
                Point at=e.GetPosition(dragLayer);
                if(floatingTile==null && Math.Abs(at.X-pressAt.X)<SystemParameters.MinimumHorizontalDragDistance &&
                   Math.Abs(at.Y-pressAt.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                MoveTile(at);e.Handled=true;
            };
            tile.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(heldTile!=tile)return;
                e.Handled=true;
                if(floatingTile!=null){
                    MoveTile(e.GetPosition(dragLayer));FinishActionDrag(false);
                }else{
                    bool click=!blankGrab && new Rect(tile.RenderSize).Contains(e.GetPosition(tile));
                    CancelActionDrag();
                    if(click)tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            };
        }
    }
}
