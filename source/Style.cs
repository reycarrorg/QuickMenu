using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Shapes;
using System.Collections.Generic;
using System.Windows.Markup;
using System.Windows.Controls.Primitives;

namespace QuickMenu {
    internal partial class Palette : Window {
        const string Mint="#80F2C6", Sky="#8DC4FF", Dim="#A2AFBC", White="#F4F7FA", Rose="#FF9F90";
        const string Panel="#12161C", Cell="#1D232C", Line="#2A323D";
        static readonly Dictionary<string,Brush> colors=new Dictionary<string,Brush>();
        static Brush B(string c) {return Solid(Tint(c));}
        static TextBlock Label(string value,double size,string color,bool strong=false) {
            var text=new TextBlock{Text=value,FontSize=size,Foreground=B(TextTone(color)),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            ToolTipService.SetIsEnabled(text,false);
            return text;
        }
        static Grid Columns(params int[] columns) {
            var g=new Grid();
            foreach(int w in columns) g.ColumnDefinitions.Add(new ColumnDefinition{
                Width=w<0?GridLength.Auto:w==0?new GridLength(1,GridUnitType.Star):new GridLength(w)});
            return g;
        }
        static void Place(Grid g,int col,UIElement element) {Grid.SetColumn(element,col);g.Children.Add(element);}
        static FrameworkElement Glyph(string name,string tint,int size=22) {
            // Use the shell's own glyphs. The vector fallback covers app and hardware symbols.
            int code;
            switch(name) {
                case "prefs":code=0xE713;break;
                case "apps":code=0xE71D;break;
                case "tools":code=0xE90F;break;
                case "pin":code=0xE718;break;
                case "shortcut":code=0xE8A7;break;
                case "hide":code=0xED1A;break;
                case "add":code=0xE710;break;
                case "mixer":code=0xE9E9;break;
                case "close":code=0xE711;break;
                case "back":code=0xE72B;break;
                case "priorityUp":code=0xE74A;break;
                case "priorityDown":code=0xE74B;break;
                case "next":code=0xE76C;break;
                case "usageSwap":code=0xE8AB;break;
                case "check":code=0xE73E;break;
                case "folder":code=0xE8B7;break;
                case "mouse":code=0xE962;break;
                case "bolt":case "bolt2":code=0xE945;break;
                case "keyboard":code=0xE765;break;
                
                case "mute":code=0xE74F;break;
                case "speakers":code=0xE767;break;
                case "headset":code=0xE7F6;break;
                case "screen":code=0xE7F4;break;
                case "wide":code=0xE7F4;break;
                case "window":code=0xE737;break;
                case "browser":code=0xE774;break;
                case "windows":
                    return new Path{Width=size-2,Height=size-2,Fill=B(tint),Stretch=Stretch.Uniform,
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                        Data=Geometry.Parse("M0,0 H9 V9 H0 Z M11,0 H20 V9 H11 Z M0,11 H9 V20 H0 Z M11,11 H20 V20 H11 Z")};
                case "power":code=0xE7E8;break;
                case "snip":code=0xE8C6;break;
                case "mic":code=0xE720;break;
                case "download":code=0xE896;break;
                case "calculator":code=0xE8EF;break;
                case "pictures":code=0xE91B;break;
                case "notes":code=0xE70B;break;
                case "gamepad":code=0xE7FC;break;
                case "core":code=0xE774;break;
                case "bluetooth":code=0xE702;break;
                case "wifi":code=0xE701;break;
                case "night":code=0xE708;break;
                default:code=0;break;
            }
            if(code!=0){
                return new TextBlock{Text=Char.ConvertFromUtf32(code),FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                    FontSize=size,Foreground=B(tint),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            }
            string points;
            switch(name) {
                case "external":points="M13,3 H21 V11 M21,3 L10,14 M9,5 H4 V20 H19 V15";break;
                case "activity":points="M3,3 H21 V21 H3 Z M6,13 H9 L11,7 L14,17 L16,11 H18";break;
                case "refresh":points="M4,12 A8,8 0 1 1 12,20 A8,8 0 0 1 5,16 M4,7 V12 H9 M12,12 L16,8";break;
                case "pair":points="M4,3 H20 Q22,3 22,5 V19 Q22,21 20,21 H4 Q2,21 2,19 V5 Q2,3 4,3 Z M12,3 V21";break;
                case "desktopSpeaker":
                    points="M7.8,1.8 H16.2 Q18.6,1.8 18.6,4.2 V19.8 Q18.6,22.2 16.2,22.2 H7.8 Q5.4,22.2 5.4,19.8 V4.2 Q5.4,1.8 7.8,1.8 Z "+
                        "M11.5,6.6 A.5,.5 0 1 0 12.5,6.6 A.5,.5 0 1 0 11.5,6.6 Z "+
                        "M8.4,14.4 A3.6,3.6 0 1 0 15.6,14.4 A3.6,3.6 0 1 0 8.4,14.4 Z";
                    break;
                case "bar":points="M4,4 H20 Q22,4 22,6 V18 Q22,20 20,20 H4 Q2,20 2,18 V6 Q2,4 4,4 Z M2,15 H22 M9,17.5 H15";break;
                case "cpu":points="M5,5 H19 V19 H5 Z M9,9 H15 V15 H9 Z M9,2 V5 M15,2 V5 M2,9 H5 M2,15 H5 M19,9 H22 M19,15 H22 M9,19 V22 M15,19 V22";break;
                case "ram":points="M2,6 H22 V17 H2 Z M6,10 V13 M10,10 V13 M14,10 V13 M18,10 V13 M6,17 V20 M12,17 V20 M18,17 V20";break;
                case "gpu":points="M2,6 H22 V17 H2 Z M16,11.5 A3,3 0 1 0 10,11.5 A3,3 0 1 0 16,11.5 M6,10 V13 M6,17 V19 H16 V17";break;
                case "grip":points="M9,6 H9.3 M15,6 H15.3 M9,12 H9.3 M15,12 H15.3 M9,18 H9.3 M15,18 H15.3";break;
                case "discord":points="M5,6 Q7,5 9,5 L10,7 Q12,6 14,7 L15,5 Q17,5 19,6 Q22,10 22,17 L18,19 L16,16 Q12,18 8,16 L6,19 L2,17 Q2,10 5,6 Z M8,12 V13 M16,12 V13";break;
                case "steam":points="M2,12 L8,15 M3,16 L7,18 M8,15 A2.8,2.8 0 1 1 6.5,18 M9,14 L12,8 A5,5 0 1 1 17,13 L12,17 M15,8 A2,2 0 1 1 19,8 A2,2 0 1 1 15,8";break;
                case "ubisoft":points="M7,5 Q14,0 20,7 C27,18 11,28 4,17 C-1,8 12,1 17,10 C20,16 12,21 8,15 C5,10 13,7 14,12 Q14.5,15 11.5,14";break;
                case "chat":points="M3,7 Q3,4 6,4 H18 Q21,4 21,7 V14 Q21,17 18,17 H11 L5,21 V17 Q3,17 3,14 Z M8,9 H16 M8,12.5 H13";break;
                default:points="M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z";break;
            }
            var path=new Path {Data=Geometry.Parse(points),Stroke=B(tint),StrokeThickness=name=="desktopSpeaker"?1.4:name=="check"?2.6:1.7,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            var canvas=new Canvas{Width=24,Height=24}; canvas.Children.Add(path);
            return new Viewbox{Width=size,Height=size,Child=canvas,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        static readonly Style scrollStyle=(Style)XamlReader.Parse(
            @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
              <Setter Property='Width' Value='12'/>
              <Setter Property='Focusable' Value='False'/>
              <Setter Property='Template'>
                <Setter.Value>
                  <ControlTemplate TargetType='ScrollBar'>
                    <Grid Background='Transparent'>
                      <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
                        <Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False' Opacity='0'/></Track.DecreaseRepeatButton>
                        <Track.Thumb><Thumb MinHeight='20' Background='#99888888'>
                          <Thumb.Template><ControlTemplate TargetType='Thumb'>
                            <Grid Background='Transparent'>
                              <Border x:Name='Rail' Width='4' CornerRadius='3' Margin='2,2,0,2' Background='{TemplateBinding Background}'/>
                            </Grid>
                            <ControlTemplate.Triggers>
                              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Rail' Property='Width' Value='6'/></Trigger>
                            </ControlTemplate.Triggers>
                          </ControlTemplate></Thumb.Template>
                        </Thumb></Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False' Opacity='0'/></Track.IncreaseRepeatButton>
                      </Track>
                    </Grid>
                  </ControlTemplate>
                </Setter.Value>
              </Setter>
            </Style>");
        static readonly ControlTemplate template=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
              <Grid>
                <Border x:Name='Base' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4' Padding='{TemplateBinding Padding}'>
                  <ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/>
                </Border>
                <Border x:Name='Focus' CornerRadius='4' BorderThickness='2' BorderBrush='{TemplateBinding Foreground}' Visibility='Collapsed' IsHitTestVisible='False'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Focus' Property='Visibility' Value='Visible'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='Base' Property='Opacity' Value='0.74'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");
        Button ActionButton(FrameworkElement body,string title,Action action,string fill=Cell,string edge=Line,string hover="#293341",string focus=Mint,bool iconOnly=false) {
            var btn=new Button{Template=template,Background=B(fill),BorderBrush=B(edge),Content=body,
                FocusVisualStyle=null,Foreground=B(White),Cursor=Cursors.Arrow,IsEnabled=action!=null,Padding=new Thickness(0)};
            // Only icon-only controls need pointer hints. Keep screen reader labels on every control.
            ToolTipService.SetIsEnabled(btn,iconOnly);
            AutomationProperties.SetName(btn,title);
            Action style=delegate {
                bool hot=btn.IsEnabled && (btn.IsMouseOver||btn.IsKeyboardFocused);
                btn.Background=Plate(hot?hover:fill,hot);
                btn.BorderBrush=hot && hover!=Panel?B(btn.IsKeyboardFocused?focus:"#526070"):Plate(edge,false,true);
            };
            plateUpdates.Add(style);style();
            btn.MouseEnter+=delegate{style();}; btn.MouseLeave+=delegate{style();};
            btn.IsKeyboardFocusedChanged+=delegate{style();};
            if(action!=null) btn.Click+=delegate{Run(action);};
            return btn;
        }
        static readonly ControlTemplate dotTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
              <Grid>
                <Ellipse Fill='Transparent'/>
                <ContentPresenter x:Name='Dot' IsHitTestVisible='False' RenderTransformOrigin='0.5,0.5'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Dot' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='1.08' ScaleY='1.08'/></Setter.Value></Setter></Trigger>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Dot' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='1.17' ScaleY='1.17'/></Setter.Value></Setter></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='Dot' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='0.9' ScaleY='0.9'/></Setter.Value></Setter></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");
        Button Small(string icon,string title,Action a) {
            var b=ActionButton(Glyph(icon,White,16),title,a,Panel,Panel,iconOnly:true);
            b.Height=b.Width=32; b.ToolTip=title; return b;
        }
        void Header(string title,bool back=false) {
            var row=Columns(-1,32,0,back?-1:36,32);row.Height=36;row.Margin=new Thickness(0,0,0,2);
            // Left and Right favor header controls while Down can still enter the page.
            KeyboardNavigation.SetDirectionalNavigation(row,KeyboardNavigationMode.Local);
            Place(row,1,TimerButton());
            var drag=Columns(0,28);drag.Background=Brushes.Transparent;drag.Cursor=Cursors.SizeAll;
            drag.MouseLeftButtonDown+=DragTitle;AutomationProperties.SetHelpText(drag,"Drag to move · Double-click to pin or unpin");
            var label=Label(title,20,White,true);label.Margin=new Thickness(3,0,0,1);
            label.HorizontalAlignment=HorizontalAlignment.Left;
            Place(drag,0,label);
            Place(drag,1,Glyph("grip",Dim,17));Place(row,2,drag);
            if(!back){SectionMenu(drag);Place(row,3,Small("prefs","Preferences",Settings));}
            Place(row,4,back?Small("back","Back",()=>Home()):Small("close","Dismiss (Esc)",Dismiss));
            body.Children.Add(row);
        }
        static readonly string[] sectionIcons={"screen","bolt","activity","shortcut"};
        bool barHidden,barPersistent;
        void LoadSectionBar(bool preview){
            barHidden=LayoutStore.BarHidden(preview);barPersistent=true;
        }
        void SetSectionBar(bool hide){
            if(closing || askingQuit || busy || pending!=null || compact!=Compact.Full || hide==barHidden)return;
            bool wasSettings=onPreferences;
            barHidden=hide;
            if(barPersistent && !LayoutStore.SaveBar(testing,hide))
                error="Section bar changed for this session only.";
            if(wasSettings)Settings();else RefreshActionView();
        }
        void SectionMenu(FrameworkElement anchor,Category? section=null){
            var menu=ActionMenu(anchor);
            int current=version;
            Action<string,string,Action> command=(text,icon,act)=>{
                var option=new MenuItem{Header=text,Icon=Glyph(icon,White,15),Template=pinEntryTemplate,
                    Foreground=B(White),Background=B("#293341")};
                option.Command=new ShortcutPinCommand(delegate{
                    if(home && version==current && heldTile==null && !closing)act();
                });
                menu.Items.Add(option);
            };
            if(section.HasValue){
                var target=section.Value;
                bool remove=HasSection(target);
                command((remove?"Remove ":"Add ")+TabName(target),remove?"close":"add",
                    ()=>ChangeSection(target,!remove));
            }
            bool hidden=barHidden;
            command(hidden?"Show section bar":"Hide section bar",hidden?"apps":"hide",()=>SetSectionBar(!hidden));
        }
        void CategoryStrip() {
            var row=Columns(0,4,0,4,0,4,0);
            row.Margin=new Thickness(0,5,0,6);
            AutomationProperties.SetName(row,"Categories");
            row.Visibility=barHidden?Visibility.Collapsed:Visibility.Visible;
            row.Background=Brushes.Transparent;SectionMenu(row);
            for(int i=0;i<categoryButtons.Length;i++){
                Category target=(Category)i;
                bool chosen=HasSection(target);
                string title=TabName(target);
                var face=new Grid{Height=36};
                var caption=Columns(16,4,-1);
                caption.HorizontalAlignment=HorizontalAlignment.Center;
                caption.Margin=new Thickness(0,0,0,2);
                Place(caption,0,Glyph(sectionIcons[i],chosen?Mint:White,16));
                Place(caption,2,Label(title,13.5,White,chosen));
                face.Children.Add(caption);
                if(chosen)face.Children.Add(new Border{Height=3,Width=24,CornerRadius=new CornerRadius(2),
                    VerticalAlignment=VerticalAlignment.Bottom,Background=B(Mint)});
                var tab=ActionButton(face,title+" tab"+(category==target?", selected":""),()=>ChangeSection(target,!chosen),
                    chosen?Cell:Panel,chosen?Cell:Panel);
                tab.Height=38;
                categoryButtons[i]=tab;SectionMenu(tab,target);
                AutomationProperties.SetItemStatus(tab,chosen?"Open":"");
                bool removable=chosen && sections.Count>1;
                if(removable){
                    HookTitle(tab,PanelKind.Sound,target);
                    tab.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                        if(e.Key!=Key.Delete || Keyboard.Modifiers!=ModifierKeys.None)return;
                        e.Handled=true;
                        if(!e.IsRepeat && heldTile==null)ChangeSection(target,false);
                    };
                }
                AutomationProperties.SetHelpText(tab,removable?
                    "Click or press Delete to close. Drag or press Ctrl+Up or Ctrl+Down to reorder.":
                    chosen?"Close Quick Menu. Reopening restores "+title+".":"Add "+title+" to this menu.");
                Place(row,2*i,tab);
            }
            body.Children.Add(row);
        }
        Border SettingsCard(UIElement content) {
            return new Border{Child=content,Background=Plate(Cell),BorderBrush=Plate(Line,false,true),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6)};
        }
        void Group(string title,string more="",Action action=null,HomeGroup? movable=null) {
            if(title==title.ToUpperInvariant() && title.Length>1)title=title.Substring(0,1)+title.Substring(1).ToLowerInvariant();
            var row=Columns(0,-1);row.Margin=new Thickness(0,9,0,5);row.Height=24;
            Place(row,0,movable.HasValue?(FrameworkElement)GroupHandle(movable.Value,title):Label(title,14,White,true));
            if(action!=null) {
                var inner=Columns(-1,16);
                Place(inner,0,Label(more,13,Mint));Place(inner,1,Glyph("next",Mint,10));
                var button=ActionButton(inner,more,action,Panel,Panel); button.Padding=new Thickness(6,0,0,0);
                Place(row,1,button);
            } else if(more.Length>0) Place(row,1,Label(more,12,Dim));
            body.Children.Add(row);
        }
        Button addSectionButton;
        StackPanel sectionPicker;
        bool PickingSection {get{return sectionPicker!=null && sectionPicker.Visibility==Visibility.Visible;}}
        Grid CloseHeading(string title,string actionName,Action close,PanelKind? panel=null) {
            var row=Columns(0,24);
            row.HorizontalAlignment=HorizontalAlignment.Left;
            row.Height=28;
            var caption=Label(title,14,White,true);
            if(panel.HasValue) {
                // Only the glyph closes the panel. Its text is a separate drag handle.
                var handle=new Button{Content=caption,Template=plusTemplate,Cursor=Cursors.Hand};
                ToolTipService.SetIsEnabled(handle,false);
                AutomationProperties.SetName(handle,"Reorder "+title);
                HookTitle(handle,panel.Value);
                Place(row,0,handle);
            } else Place(row,0,caption);
            Place(row,1,CloseChevron(actionName,close));
            return row;
        }
        Button CloseChevron(string actionName,Action close) {
            var arrow=Glyph("next",Dim,10);
            arrow.RenderTransform=new TranslateTransform(0,1);
            var cross=Glyph("close",White,11);
            var face=new Grid();
            face.Children.Add(arrow);face.Children.Add(cross);
            var dismiss=ActionButton(face,actionName,close,Panel,Panel,Panel,iconOnly:true);
            dismiss.Template=plusTemplate;
            dismiss.Width=dismiss.Height=24;
            dismiss.SetResourceReference(Control.FocusVisualStyleProperty,SystemParameters.FocusVisualStyleKey);
            dismiss.Cursor=Cursors.Hand;
            dismiss.ToolTip=actionName;
            Action update=delegate {
                bool active=dismiss.IsMouseOver || (dismiss.IsKeyboardFocused &&
                    InputManager.Current.MostRecentInputDevice is KeyboardDevice);
                arrow.Visibility=active?Visibility.Hidden:Visibility.Visible;
                cross.Visibility=active?Visibility.Visible:Visibility.Hidden;
            };
            dismiss.MouseEnter+=delegate{update();};
            dismiss.MouseLeave+=delegate{update();};
            dismiss.IsKeyboardFocusedChanged+=delegate{update();};
            update();
            return dismiss;
        }
        void ToggleSectionPicker() {
            if(sectionPicker==null || sectionPicker.Children.Count==0)return;
            bool open=!PickingSection;
            sectionPicker.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            addSectionButton.Content=Glyph(open?"close":"add",open?Mint:White,open?13:16);
            addSectionButton.ToolTip=open?"Cancel":"Add section";
            if(open && InputManager.Current.MostRecentInputDevice is KeyboardDevice)sectionPicker.Children[0].Focus();
            if(!open)addSectionButton.Focus();
        }
        // A keyboard focus visual appears only during keyboard navigation.
        static readonly ControlTemplate plusTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
                <Grid Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>
              </ControlTemplate>");
        Grid SectionFooter() {
            var row=Columns(28,-1,0);
            sectionPicker=new StackPanel{Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed};
            foreach(Category section in Enum.GetValues(typeof(Category))){
                if(HasSection(section))continue;
                Category item=section;
                bool icons=sections.Count>1;
                var face=Columns(icons?16:-1,icons?6:-1,-1);
                if(icons)Place(face,0,Glyph(sectionIcons[(int)item],White,14));
                Place(face,2,Label(TabName(item),13,White));
                var option=ActionButton(face,"Add "+TabName(item),()=>ChangeSection(item,true));
                option.Height=28;option.Padding=new Thickness(7,0,7,0);option.Margin=new Thickness(6,0,0,0);
                sectionPicker.Children.Add(option);
            }
            bool available=sectionPicker.Children.Count>0;
            addSectionButton=ActionButton(Glyph("add",available?White:Dim,16),"Add section",
                available?(Action)ToggleSectionPicker:null,Panel,Panel,Panel,iconOnly:true);
            addSectionButton.Template=plusTemplate;
            SectionMenu(addSectionButton);
            ContextMenuService.SetShowOnDisabled(addSectionButton,true);
            addSectionButton.SetResourceReference(Control.FocusVisualStyleProperty,SystemParameters.FocusVisualStyleKey);
            addSectionButton.Width=addSectionButton.Height=28;
            addSectionButton.ToolTip=available?"Add section":"All sections are shown";
            ToolTipService.SetShowOnDisabled(addSectionButton,true);
            Place(row,0,addSectionButton);Place(row,1,sectionPicker);
            batteryBox=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(4,0,5,0)};
            Place(row,2,batteryBox);ShowPower();
            return row;
        }
        // Debug can compare the two selected states without changing the Windows theme.
        enum SelectionLook { Default, Solid, Tinted }
        SelectionLook selectionLook=SelectionLook.Default;
        bool AllowSolid {get{return !SystemParameters.HighContrast && buttonOpacity>=90;}}
        bool SolidSelection(bool selected,PanelKind kind){
            if(!selected || !AllowSolid || (home && openPicker==kind))return false;
            // A picker is temporary. Its controls cannot compete with the main selection,
            // even if a previous preview session was comparing solid button fills.
            return selectionLook==SelectionLook.Solid ||
                (selectionLook==SelectionLook.Default && (!home || slots[0]==kind));
        }
        static string SolidHover(){return Blend(Tint(Mint),Tint(Panel),.075);}
        Button Tile(string symbol,string name,string sub,Action click,bool selected=false,string iconColor=Sky,string actionName=null) {
            bool off=click==null;
            bool toggle=onPreferences && (symbol=="power" || symbol=="keyboard" || name=="Section bar");
            // At low button opacity switch to a tonal fill to preserve contrast.
            bool solid=SolidSelection(selected && !toggle,symbol=="screen" || symbol=="wide"?PanelKind.Display:PanelKind.Sound);
            string primary=solid?"#123830":off?Dim:White, accent=solid?primary:Mint;
            var row=Columns(32,0,toggle?48:selected?20:-1);
            Place(row,0,Glyph(symbol,selected && !toggle?accent:primary,symbol=="desktopSpeaker"?28:20));
            var stack=new StackPanel{Margin=new Thickness(8,0,2,0),VerticalAlignment=VerticalAlignment.Center};
            stack.Children.Add(Label(name,14,primary));
            var caption=Label(sub,12,solid?primary:Dim);caption.Margin=new Thickness(0,2,0,0);
            stack.Children.Add(caption);Place(row,1,stack);
            if(toggle)Place(row,2,SwitchVisual(selected));
            else if(selected)Place(row,2,Glyph("check",accent,14));
            bool tone=selected && !toggle;
            var button=ActionButton(row,(actionName??(name+", "+sub))+(selected?", selected":""),click,
                solid?Mint:tone?"#16352F":off?"#181D24":Cell,solid?Mint:tone?"#377866":off?"#232A33":Line,
                solid?SolidHover():tone?"#1B463D":"#273240");
            button.Padding=new Thickness(8,3,10,3);button.Height=52;
            button.ToolTip=name+"  ·  "+sub;
            return button;
        }
        static Border SwitchVisual(bool on) {
            var dot=new Border{Width=12,Height=12,Background=B(on?"#123830":Dim),CornerRadius=new CornerRadius(6),
                HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left};
            return new Border{Width=40,Height=20,Padding=new Thickness(3),BorderThickness=new Thickness(1),
                BorderBrush=B(on?Mint:Dim),Background=on?B(Mint):Brushes.Transparent,CornerRadius=new CornerRadius(10),Child=dot};
        }
        void Pair(Button l,Button r) {
            var g=Columns(0,8,0); Place(g,0,l);Place(g,2,r);body.Children.Add(g);
        }
        void Single(Button b) { b.Margin=new Thickness(0,0,0,7); body.Children.Add(b); }
        Button Command(string title,Action a,bool warn=false) {
            var label=Label(title,14,warn?Rose:White);label.HorizontalAlignment=HorizontalAlignment.Center;
            var b=ActionButton(label,title,a,warn?"#3E2729":Cell,warn?"#794344":Line,warn?"#533032":"#283740");
            b.Height=36;return b;
        }
        void Paragraph(string message,string c=Dim) {
            var t=Label(message,14,c);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;
            t.LineHeight=22;t.Margin=new Thickness(2,12,2,16);body.Children.Add(t);
        }
        void Footer(string message="") {
            if(message=="" && !home)return;
            var footer=new StackPanel();
            if(message!=""){
                var note=Label(message,12,Dim);note.TextWrapping=TextWrapping.Wrap;
                if(home)note.Margin=new Thickness(0,0,0,8);
                footer.Children.Add(note);
            }
            if(home)footer.Children.Add(SectionFooter());
            body.Children.Add(new Border{Child=footer,Margin=new Thickness(0,home?10:12,0,0),Padding=new Thickness(0,home?5:10,0,0),
                BorderBrush=B(Line),BorderThickness=new Thickness(0,1,0,0)});
        }
    }
}

