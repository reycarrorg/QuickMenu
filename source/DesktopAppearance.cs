using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace QuickMenu {
    internal partial class Palette {
        static int desktopLook;
        static bool UseLegacySkin{get{return desktopLook==1 && !SystemParameters.HighContrast;}}
        static bool UseMacSkin{get{return desktopLook==2 && !SystemParameters.HighContrast;}}
        static readonly string[] StyleNames={"Windows 11","Legacy","macOS"};
        static readonly string[] StyleDetails={"Use Windows 11 controls","Use the original QuickMenu style","Use Mac glass with the QuickMenu layout"};
        static readonly string[] shadeNames={"Accent",null,"Red","Mint","Blue","Iris","White"};
        static TextBlock CenterText(string text){
            var label=Label(text,13,White);
            label.HorizontalAlignment=HorizontalAlignment.Center;return label;
        }
        Button AppearanceButton(FrameworkElement face,string name,Action click,bool bare=false){
            var control=ActionButton(face,name,click,bare?Panel:Cell,bare?Panel:Line,iconOnly:bare);
            control.Height=30;control.ToolTip=name;return control;
        }
        void ChangeLook(int id){
            if(id==desktopLook || id<0 || id>2)return;
            if(!testing && !LayoutStore.SaveLook(id)){
                error="Could not save the app style. Reopen Quick Menu to reload it.";Settings();return;
            }
            desktopLook=id;
            Settings();RefreshWidget();
        }
        void ChooseDot(int id){
            if(!testing && !LayoutStore.SaveDot(id)){
                error="Could not save the dot color. Reopen Quick Menu to reload it.";Settings();return;
            }
            selections[0]=id;ApplyDotColor();
            if(timerDot!=null)timerDot.Update(1,Solid(TimerShade(0)));
            RefreshWidget();
        }
        Grid StyleChoices(){
            var grid=Columns(104,0,5,0,5,0);
            grid.Margin=new Thickness(0,1,0,9);
            Place(grid,0,Label("App style",14,White,true));
            int count=StyleNames.Length;
            for(int i=0;i<count;i++) {
                int id=i;
                var selected=i==desktopLook;
                var face=new Grid{Height=29};
                var label=CenterText(StyleNames[i]);label.FontSize=13;
                if(selected)label.FontWeight=FontWeights.SemiBold;
                face.Children.Add(label);
                if(selected)face.Children.Add(new Border{Height=3,Width=30,CornerRadius=new CornerRadius(2),
                    Background=B(Mint),VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,1)});
                var button=AppearanceButton(face,"App style, "+StyleNames[id],delegate{
                    ChangeLook(id);
                });
                AutomationProperties.SetAutomationId(button,"app-style-"+id);
                button.ToolTip=StyleDetails[id];
                ToolTipService.SetIsEnabled(button,true);
                AutomationProperties.SetHelpText(button,StyleDetails[id]);
                AutomationProperties.SetItemStatus(button,selected?"Selected":"");
                Place(grid,1+i*2,button);
            }
            return grid;
        }
        partial void AddPreviewAppearance(StackPanel settings){
            settings.Children.Add(StyleChoices());
            var row=Columns(104,0,-1);
            Place(row,0,Label("Dot color",14,White,true));
            var value=Label("",12,Dim);Place(row,2,value);
            var choices=new WrapPanel{Orientation=Orientation.Horizontal};
            Place(row,1,choices);
            int[] colors={6,0,2,3,4,5};
            var buttons=new Button[shadeNames.Length];
            var marks=new FrameworkElement[shadeNames.Length];
            Action refresh=delegate{
                value.Text=shadeNames[selections[0]];
                foreach(int i in colors){
                    bool active=i==selections[0];
                    marks[i].Visibility=active?Visibility.Visible:Visibility.Hidden;
                    AutomationProperties.SetItemStatus(buttons[i],active?"Selected":"");
                }
            };
            foreach(int id in colors){
                int swatch=id;
                string color=Shade(id);
                var mark=Glyph("check",White,13);
                TextBlock.SetForeground(mark,Solid(Luminance(color)>.179?"#101010":"#FFFFFF"));
                marks[id]=mark;
                var spot=new Border{Width=22,Height=22,CornerRadius=new CornerRadius(11),
                    Background=Solid(color),BorderThickness=new Thickness(1),
                    BorderBrush=Solid(Blend(color,Tint(White),.22)),Child=mark};
                string name=shadeNames[id]+" dot color";
                var button=AppearanceButton(spot,name,delegate{ChooseDot(swatch);refresh();},true);
                button.Width=38;button.Height=32;
                AutomationProperties.SetHelpText(button,"Set the timer ring and pinned dot to "+shadeNames[id]);
                buttons[id]=button;choices.Children.Add(button);
            }
            refresh();
            settings.Children.Add(row);
            settings.Children.Add(new Border{Height=1,Background=B(Line),Margin=new Thickness(0,9,0,9)});
        }
    }
}
