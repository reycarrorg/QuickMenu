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
            return new TextBlock{Text=value,FontSize=size,Foreground=B(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        static Grid Columns(params int[] columns) {
            var g=new Grid();
            foreach(int w in columns) g.ColumnDefinitions.Add(new ColumnDefinition{
                Width=w<0?GridLength.Auto:w==0?new GridLength(1,GridUnitType.Star):new GridLength(w)});
            return g;
        }
        static void Place(Grid g,int col,UIElement element) {Grid.SetColumn(element,col);g.Children.Add(element);}
        static FrameworkElement Glyph(string name,string tint,int size=22) {
            string points;
            switch(name) {
                case "mouse":points="M5,9 A7,7 0 0 1 19,9 V15 A7,7 0 0 1 5,15 Z M12,6 V10";break;
                case "bolt":points="M14,2 L4,14 H11 L10,22 L20,10 H13 Z";break;
                case "folder":points="M2,7 V5 Q2,4 4,4 H10 L12,7 H21 Q22,7 22,9 V18 Q22,20 20,20 H4 Q2,20 2,18 Z M3,10 H21";break;
                case "window":points="M3,4 H21 V20 H3 Z M3,9 H21 M6,6.5 H7";break;
                case "bolt2":points="M13,2 L3,14 H10 L9,22 L21,9 H14 Z";break;
                case "mute":points="M3,9 H7 L12,5 V19 L7,15 H3 Z M16,9 L22,15 M22,9 L16,15";break;
                case "cpu":points="M5,5 H19 V19 H5 Z M9,9 H15 V15 H9 Z M9,2 V5 M15,2 V5 M2,9 H5 M2,15 H5 M19,9 H22 M19,15 H22 M9,19 V22 M15,19 V22";break;
                case "ram":points="M2,6 H22 V17 H2 Z M6,10 V13 M10,10 V13 M14,10 V13 M18,10 V13 M6,17 V20 M12,17 V20 M18,17 V20";break;
                case "gpu":points="M2,6 H22 V17 H2 Z M16,11.5 A3,3 0 1 0 10,11.5 A3,3 0 1 0 16,11.5 M6,10 V13 M6,17 V19 H16 V17";break;
                case "core":points="M12,1 L22,6.5 V17.5 L12,23 L2,17.5 V6.5 Z M6.5,9 L17.5,9 L12,18 Z M12,4 V6 M4.5,16 L6.5,15 M19.5,16 L17.5,15";break;
                case "pin":points="M7,3 H17 M8,3 V10 L5,14 V15 H19 V14 L16,10 V3 M12,15 V22";break;
                case "grip":points="M9,6 H9.3 M15,6 H15.3 M9,12 H9.3 M15,12 H15.3 M9,18 H9.3 M15,18 H15.3";break;
                case "discord":points="M5,6 Q7,5 9,5 L10,7 Q12,6 14,7 L15,5 Q17,5 19,6 Q22,10 22,17 L18,19 L16,16 Q12,18 8,16 L6,19 L2,17 Q2,10 5,6 Z M8,12 V13 M16,12 V13";break;
                case "steam":points="M2,12 L8,15 M3,16 L7,18 M8,15 A2.8,2.8 0 1 1 6.5,18 M9,14 L12,8 A5,5 0 1 1 17,13 L12,17 M15,8 A2,2 0 1 1 19,8 A2,2 0 1 1 15,8";break;
                case "speakers":points="M3,9 H7 L12,5 V19 L7,15 H3 Z M15,9 Q18,12 15,15 M18,6 Q24,12 18,18";break;
                case "headset":points="M3,14 V11 A9,9 0 0 1 21,11 V14 M3,14 Q3,12 5,12 H7 V20 H5 Q3,20 3,18 Z M21,14 Q21,12 19,12 H17 V20 H19 Q21,20 21,18 Z";break;
                case "screen":points="M4,4 H20 Q22,4 22,6 V16 Q22,17 20,17 H4 Q2,17 2,15 V6 Q2,4 4,4 Z M12,17 V21 M8,21 H16";break;
                case "wide":points="M2,6 Q12,8 22,6 V16 Q12,18 2,16 Z M12,17 V21 M8,21 H16";break;
                case "bar":points="M4,4 H20 Q22,4 22,6 V18 Q22,20 20,20 H4 Q2,20 2,18 V6 Q2,4 4,4 Z M2,15 H22 M10,17.5 H14";break;
                case "snip":points="M3,8 V5 Q3,3 5,3 H8 M16,3 H19 Q21,3 21,5 V8 M21,16 V19 Q21,21 19,21 H16 M8,21 H5 Q3,21 3,19 V16 M8,12 H16 M12,8 V16";break;
                case "ubisoft":points="M7,5 Q14,0 20,7 C27,18 11,28 4,17 C-1,8 12,1 17,10 C20,16 12,21 8,15 C5,10 13,7 14,12 Q14.5,15 11.5,14";break;
                case "chat":points="M3,7 Q3,4 6,4 H18 Q21,4 21,7 V14 Q21,17 18,17 H11 L5,21 V17 Q3,17 3,14 Z M8,9 H16 M8,12.5 H13";break;
                case "close":points="M6,6 L18,18 M6,18 L18,6";break;
                case "prefs":points="M3,7 H7 M11,7 H21 M3,17 H13 M17,17 H21 M7,7 A2.2,2.2 0 1 1 11.4,7 A2.2,2.2 0 1 1 7,7 M13,17 A2.2,2.2 0 1 1 17.4,17 A2.2,2.2 0 1 1 13,17";break;
                case "back":points="M20,12 H4 M11,5 L4,12 L11,19";break;
                case "power":points="M12,3 V11 M7,5 A9,9 0 1 0 17,5";break;
                case "check":points="M4,12 L10,18 L20,6";break;
                case "next":points="M9,5 L16,12 L9,19";break;
                case "keyboard":points="M4,5 H20 A2,2 0 0 1 22,7 V17 A2,2 0 0 1 20,19 H4 A2,2 0 0 1 2,17 V7 A2,2 0 0 1 4,5 M6,9 H6.2 M10,9 H10.2 M14,9 H14.2 M18,9 H18.2 M6,12 H6.2 M10,12 H10.2 M14,12 H14.2 M18,12 H18.2 M8,15 H16";break;
                default:points="M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z";break;
            }
            var path=new Path {Data=Geometry.Parse(points),Stroke=B(tint),StrokeThickness=name=="check"?2.6:1.7,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            var canvas=new Canvas{Width=24,Height=24}; canvas.Children.Add(path);
            return new Viewbox{Width=size,Height=size,Child=canvas,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        static ControlTemplate template=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
            <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='10' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/></Border></ControlTemplate>");
        Button ActionButton(FrameworkElement body,string title,Action action,string fill=Cell,string edge=Line,string hover="#293341",string focus=Mint) {
            var btn=new Button{Template=template,Background=B(fill),BorderBrush=B(edge),Content=body,
                FocusVisualStyle=null,Cursor=Cursors.Hand,IsEnabled=action!=null,Padding=new Thickness(0)};
            AutomationProperties.SetName(btn,title);
            Action style=delegate {
                bool hot=btn.IsEnabled && (btn.IsMouseOver||btn.IsKeyboardFocused);
                btn.Background=Plate(hot?hover:fill,hot);
                btn.BorderBrush=hot?B(btn.IsKeyboardFocused?focus:"#526070"):Plate(edge,false,true);
            };
            plateUpdates.Add(style);style();
            btn.MouseEnter+=delegate{style();}; btn.MouseLeave+=delegate{style();};
            btn.IsKeyboardFocusedChanged+=delegate{style();};
            if(action!=null) btn.Click+=delegate{Run(action);};
            return btn;
        }
        Button Small(string icon,string title,Action a) {
            var b=ActionButton(Glyph(icon,Dim,20),title,a,Panel,Panel);
            b.Height=b.Width=34; b.ToolTip=title; return b;
        }
        void Header(string title,bool back=false) {
            var row=Columns(40,0,38,back?1:38,34);row.Height=40;row.Margin=new Thickness(0,0,0,2);
            if(back) Place(row,0,Small("back","Back",()=>Home()));
            else {
                var mark=new Border {CornerRadius=new CornerRadius(11),Background=B(Mint),Width=36,Height=36,
                    HorizontalAlignment=HorizontalAlignment.Left,Child=Glyph("core","#12382E",25)};
                mark.ToolTip="Drag to move · Double-click to pin";mark.Cursor=Cursors.SizeAll;mark.MouseLeftButtonDown+=DragTitle;
                Place(row,0,mark);
            }
            var drag=Columns(0,-1,24);drag.Background=Brushes.Transparent;drag.Cursor=Cursors.SizeAll;
            drag.MouseLeftButtonDown+=DragTitle;drag.ToolTip="Drag to move · Double-click to pin or unpin";
            var label=Label(title,22,White,true);label.Margin=new Thickness(8,0,0,1);
            Place(drag,0,label);
            if(home){batteryBox=new StackPanel{Orientation=Orientation.Horizontal};Place(drag,1,batteryBox);ShowPower();}
            Place(drag,2,Glyph("grip","#798899",21));Place(row,1,drag);
            pinButton=Small("pin","Pin menu (P)",ChangePin);Place(row,2,pinButton);UpdatePin();
            if(!back) Place(row,3,Small("prefs","Preferences",Settings));
            Place(row,4,Small("close","Dismiss (Esc)",Dismiss));
            body.Children.Add(row);
        }
        void Group(string title,string more="",Action action=null) {
            var row=Columns(0,-1);row.Margin=new Thickness(1,7,0,4);row.Height=22;
            Place(row,0,Label(title,11.5,Dim,true));
            if(action!=null) {
                var inner=Columns(-1,16);
                Place(inner,0,Label(more,12.5,Mint,true));Place(inner,1,Glyph("next",Mint,13));
                var button=ActionButton(inner,more,action,Panel,Panel); button.Padding=new Thickness(6,0,0,0);
                Place(row,1,button);
            } else if(more.Length>0) Place(row,1,Label(more,12,Dim));
            body.Children.Add(row);
        }
        static Border Keycap(string text,string tint,string bg) {
            var label=Label(text,12,tint,true); label.HorizontalAlignment=HorizontalAlignment.Center;
            return new Border{CornerRadius=new CornerRadius(5),Background=B(bg),Height=22,MinWidth=22,
                Padding=new Thickness(5,0,5,1),VerticalAlignment=VerticalAlignment.Center,Child=label};
        }
        Button Tile(string symbol,string name,string sub,Action click,bool selected=false,string iconColor=Sky) {
            bool off=click==null;
            var row=Columns(37,0);
            Place(row,0,Glyph(symbol,off?"#788696":selected?Mint:iconColor,23));
            var stack=new StackPanel{Margin=new Thickness(5,0,2,0),VerticalAlignment=VerticalAlignment.Center};
            var top=Columns(-1,20);
            Place(top,0,Label(name,15.3,off?"#97A2AE":selected?Mint:White,true));
            if(selected) Place(top,1,Glyph("check",Mint,15));
            stack.Children.Add(top);
            var caption=Label(sub,12.2,off?"#8B97A5":selected?"#BBDFD4":"#B2BDCA");caption.Margin=new Thickness(0,3,0,0);
            stack.Children.Add(caption);
            Place(row,1,stack);
            var button=ActionButton(row,name+", "+sub+(selected?", selected":""),click,
                selected?"#16352F":off?"#181D24":Cell,selected?"#377866":off?"#232A33":Line,selected?"#1B463D":"#273240");
            button.Padding=new Thickness(7,3,10,3); button.Height=60;
            button.ToolTip=name+"  ·  "+sub;
            return button;
        }
        void Pair(Button l,Button r) {
            var g=Columns(0,10,0); Place(g,0,l);Place(g,2,r);body.Children.Add(g);
        }
        void Single(Button b) { b.Margin=new Thickness(0,0,0,7); body.Children.Add(b); }
        Button Command(string title,Action a,bool warn=false) {
            var label=Label(title,14,warn?Rose:White,true);label.HorizontalAlignment=HorizontalAlignment.Center;
            var b=ActionButton(label,title,a,warn?"#3E2729":Cell,warn?"#794344":Line,warn?"#533032":"#283740");
            b.Height=44;return b;
        }
        void Paragraph(string message,string c=Dim) {
            var t=Label(message,14,c);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;
            t.LineHeight=22;t.Margin=new Thickness(2,12,2,16);body.Children.Add(t);
        }
        void Footer(string message="") {
            var row=Columns(-1,0,-1,-1);
            if(message=="") {
                var shortcuts=new StackPanel{Orientation=Orientation.Horizontal};
                string[] keys={"P","V","T"},text={"Pin","Mixer","Tools"};
                for(int i=0;i<keys.Length;i++) {
                    shortcuts.Children.Add(Keycap(keys[i],"#D0D8E2","#252E38"));
                    var hint=Label("  "+text[i],12.5,Dim);hint.Margin=new Thickness(0,0,18,0);shortcuts.Children.Add(hint);
                }
                Place(row,1,shortcuts);
            } else Place(row,1,Label(message,12.5,Mint,true));
            Place(row,2,Keycap("Esc","#D0D8E2","#252E38"));Place(row,3,Label("  Close",12.5,Dim));
            body.Children.Add(new Border{Child=row,Margin=new Thickness(0,12,0,0),Padding=new Thickness(0,10,0,0),
                BorderBrush=B(Line),BorderThickness=new Thickness(0,1,0,0)});
        }
    }
}

