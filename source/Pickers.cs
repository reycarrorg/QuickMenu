using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace QuickMenu {
    internal partial class Palette {
        int demoPrimary;
        List<MonitorInfo> PickerDisplays() {
            if(!ExampleMode)return Monitors();
            int offset=demoPrimary==1?5120:0;
            return new List<MonitorInfo>{
                new MonitorInfo{Id="demo-1",Label="Odyssey G93SD",X=-offset,W=5120,H=1440,Hz=240},
                new MonitorInfo{Id="demo-2",Label="AOC CU34G2XP",X=5120-offset,W=3440,H=1440,Hz=180}
            };
        }
        void ChoosePrimary(List<MonitorInfo> list,MonitorInfo display) {
            if(ExampleMode){demoPrimary=list.IndexOf(display);Home();return;}
            if(!testing)ChangeDisplay(list,display);
        }
        FrameworkElement DisplayPicker(bool large,bool medium=false) {
            var panel=new StackPanel();
            var items=PickerDisplays();
            bool valid=items.Count(d=>d.Primary)==1;
            bool noCaption=ExampleMode && valid && items.Count>1;
            foreach(var item in items){
                var display=item;
                bool main=valid && display.Primary;
                bool solid=SolidSelection(main,PanelKind.Display);
                string ink=solid?"#123830":White,accent=solid?ink:Mint;
                string name=display.Label;
                if(items.Count(d=>d.Label==display.Label)>1)
                    name+=" ("+display.Id.Replace(@"\\.\DISPLAY","Display ")+")";
                string action=main?"Main display":valid?"Make main display":"Display";
                string title=action+", "+name+", "+display.Detail;
                var face=Columns(medium?26:large?42:34,0,-1);
                Place(face,0,Glyph("screen",main?accent:White,large && !medium?22:18));
                var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,6,0)};
                info.Children.Add(Label(name,medium?13:large?15:14,ink,large));
                string detail=medium?display.W+"×"+display.H+(display.Hz>1?" · "+display.Hz+" Hz":""):display.Detail;
                info.Children.Add(Label(detail,large && !medium?13:12,solid?ink:Dim));
                Place(face,1,info);
                if(valid){
                    var state=Columns(main?(medium?17:22):1,-1);
                    if(main)Place(state,0,Glyph("check",accent,medium?12:14));
                    Place(state,1,Label(main?"Main display":"Make main",medium?12:13,main || medium?accent:White));
                    if(medium)info.Children.Add(state);
                    else Place(face,2,state);
                }
                var button=ActionButton(face,title,valid && !main?(Action)(()=>ChoosePrimary(items,display)):null,
                    solid?Mint:main?"#16352F":Cell,solid?Mint:main?"#377866":Line);
                button.Height=large?68:50;button.Padding=new Thickness(5,0,medium?4:12,0);
                button.Margin=new Thickness(0,0,0,noCaption && item==items.Last()?0:large?6:5);
                button.ToolTip=title;
                ToolTipService.SetShowOnDisabled(button,true);
                if(valid && !main)AutomationProperties.SetHelpText(button,ExampleMode?"Preview this display as main":"Confirm within 15 seconds to keep this change.");
                panel.Children.Add(button);
            }
            if(noCaption)return panel;
            string hint=items.Count==0?"No displays detected":!valid?"Manage this layout in Windows":
                items.Count==1?"One display connected":"Changes revert after 15 seconds unless kept";
            var note=Label(hint,12,Dim);note.TextWrapping=TextWrapping.Wrap;
            note.Margin=new Thickness(2,0,6,0);
            if(medium && valid && items.Count>1)note.Text="Confirm within 15 seconds";
            panel.Children.Add(note);
            return panel;
        }

        FrameworkElement ShotPicker(bool large,bool medium,Grid heading) {
            if(shots.Blocked)
                return Command("Can't read screenshot settings. Retry",delegate{shots.Load();Home();},true);
            var modes=new UniformGrid{Columns=large?2:4};
            bool canPair=!large && largeZones.Keys.Any(k=>CanPair(PanelKind.Screenshot,k));
            string[] icons={"snip","window","screen","wide"};
            string[] tips={"Drag a rectangle","Select a window","This display only","All displays together"};
            for(int i=0;i<4;i++){
                Shot mode=(Shot)i;
                string title=mode==Shot.All?"All screens":mode.ToString();
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var caption=Label(title,large && !medium?14:13,White,large);text.Children.Add(caption);
                FrameworkElement face=text;
                if(large && !medium){
                    var row=Columns(42,0);Place(row,0,Glyph(icons[i],White,20));
                    text.Children.Add(Label(tips[i],12,Dim));Place(row,1,text);
                    face=row;
                }else{
                    caption.HorizontalAlignment=HorizontalAlignment.Center;
                    caption.Margin=new Thickness(0,4,0,0);
                    text.Children.Insert(0,Glyph(icons[i],White,18));
                }
                var button=ActionButton(face,title+" screenshot",()=>TakeShot(mode));
                button.Height=large?68:canPair?PickerBodyHeight-30:92;
                button.Margin=new Thickness(3,large && i>=2?3:0,3,large && i<2?3:0);
                button.ToolTip=tips[i];AutomationProperties.SetHelpText(button,tips[i]);
                modes.Children.Add(button);
            }
            var tools=ShotToolbar(ChangeDestination);
            if(!large){
                if(!canPair)return PickerSettingsRow(modes,tools);
                var options=new StackPanel();
                options.Children.Add(modes);
                var right=TextAction("Add right","Add Screenshot to right in large view",()=>PairAction(PanelKind.Screenshot));
                right.HorizontalAlignment=HorizontalAlignment.Right;
                right.Margin=new Thickness(0,4,0,0);
                options.Children.Add(right);
                return PickerSettingsRow(options,tools);
            }
            Place(heading,1,tools);
            return modes;
        }
    }
}
