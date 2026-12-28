using System;
using System.Windows;
using System.Windows.Controls;

// Compatibility anchors for the running Settings preview. Its live compiler
// replaces these exact fixture expressions before compiling each revision.
// The launcher-only menu no longer needs to read or simulate a lighting profile.
// bool keyboard=File.Exists(ToolPath("HuntsmanLocal"));
// bool running=keyboard && KeyboardSettings.Running();
// var profile=keyboard?KeyboardSettings.Read():null;
// bool push=File.Exists(ToolPath("PushFPS"));
namespace QuickMenu {
    internal partial class Palette {
        const string ExtraCell="#18191A", ExtraEdge="#333437";
        const int ActionGap=10;
        enum QuickActionType { Switch, Picker, Launcher }
        Button QuickAction(string symbol,string name,string description,Action action,bool active=false,bool secondary=false,
            QuickActionType type=QuickActionType.Switch) {
            bool solid=AllowSolid && action!=null && type==QuickActionType.Switch && active;
            string ink=action==null?Dim:solid?"#123830":active?Mint:White;
            string fill=solid?Mint:active?"#16352F":secondary?ExtraCell:Cell;
            string edge=solid?Mint:active?"#377866":secondary?ExtraEdge:Line;
            string hover=solid?SolidHover():active?"#1B463D":"#293341";
            var face=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,4,0,0)};
            face.Children.Add(Glyph(symbol,ink,20));
            var title=Label(name,13,ink);title.Margin=new Thickness(0,8,0,0);
            title.TextAlignment=TextAlignment.Center;face.Children.Add(title);
            var button=ActionButton(face,description,action,fill,edge,hover);
            button.Height=80;
            button.Padding=new Thickness(5,0,5,0);
            button.ToolTip=description;
            ToolTipService.SetShowOnDisabled(button,true);
            return button;
        }
    }
}
