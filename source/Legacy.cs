using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Markup;

namespace QuickMenu {
    internal partial class Palette {
        // Recover the five palettes, gradient stops, line glyphs and slider
        // from QuickMenu before its Windows 11 restyle. System uses Arc.
        static readonly string[,] LegacyThemes={
            {"Arc","#57E1FF","#8FAFFF","#FFC571","#0A131E","#132230","#223948"},
            {"Mint","#80F2C6","#8DC4FF","#D9B2FF","#101A1C","#19272A","#2D4041"},
            {"Iris","#C1A1FF","#89D7FF","#FFA0BD","#151224","#231F35","#3D3455"},
            {"Ember","#FFB36C","#8ACFFB","#FF939F","#1D1514","#2B2220","#48342E"},
            {"Steel","#DCE5F1","#8ED9D3","#C6B3FA","#14171B","#21262D","#353D46"}
        };

        static readonly string[,] LegacyLight={
            {"Arc","#00596D","#2D4D94","#874800","#ECF5FB","#FCFEFF","#C3D5E1"},
            {"Mint","#005C46","#285786","#734990","#EAF5F1","#FBFFFE","#BED7CE"},
            {"Iris","#613D98","#00607E","#93305C","#F3EFFB","#FEFCFF","#D7CBE9"},
            {"Ember","#8D4109","#235B7D","#9D3044","#FCF1EA","#FFFDFB","#E7CDBF"},
            {"Steel","#354F6B","#146058","#584F8B","#EEF2F6","#FDFEFF","#CAD3DE"}
        };
        static int LegacyIndex(int n){return n>=0 && n<5?n:0;}
        static string LegacyAccent(int n){return (Light?LegacyLight:LegacyThemes)[LegacyIndex(n),1];}
        static string LegacyTint(string c) {
            int i=LegacyIndex(styleIndex);
            var colorsByRole=Light?LegacyLight:LegacyThemes;
            var panel=colorsByRole[i,4];var cell=colorsByRole[i,5];
            var line=colorsByRole[i,6];var accent=colorsByRole[i,1];
            switch(c) {
                case Mint:return accent;
                case Sky:return colorsByRole[i,2];
                case "#C6B2FF":return colorsByRole[i,3];
                case Panel:return panel;
                case Cell:return cell;
                case Line:return line;
                case ExtraCell:case "#181D24":return Blend(panel,cell,.6);
                case ExtraEdge:case "#232A33":return Blend(panel,line,.64);
                case "#16352F":case "#20453C":return Blend(panel,accent,Light?.09:.135);
                case "#224D43":case "#1B463D":return Blend(panel,accent,Light?.15:.21);
                case "#377866":case "#4C9B85":return Blend(panel,accent,.48);
                case "#BBDFD4":return Blend(Light?"#334759":"#C5CED9",accent,.3);
                case "#12382E":case "#123830":return Light?"#FFFFFF":panel;
                case "#293341":case "#273240":case "#283740":return Blend(cell,accent,.09);
                case "#2B3440":case "#252E38":return line;
                case "#3A4550":return Blend(panel,accent,.24);
            }
            if(Light) {
                switch(c) {
                    case White:return "#142231";
                    case Dim:case "#B2BDCA":case "#D0D8E2":return "#4C5C6D";
                    case "#788696":case "#97A2AE":case "#8B97A5":case "#798899":return "#56687A";
                    case "#394B5D":return "#B5C6D5";
                    case Rose:return "#9B2930";
                    case "#3E2729":return "#FFE8E7";
                    case "#533032":return "#FFDAD7";
                    case "#794344":return "#D29EA0";
                }
            }
            return c;
        }
        internal void ApplyLegacy(FrameworkElement root) {
            if(SystemParameters.HighContrast)return;
            TextBlock.SetFontFamily(root,new FontFamily("Segoe UI"));
            surface.CornerRadius=new CornerRadius(19);
            LegacySurface();
        }
        void LegacySurface() {
            // Tint the backing material without dimming text, glyphs or sliders.
            var panel=Tint(Panel);var accent=Tint(Mint);
            var gradient=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(.32,1),Opacity=opacityPercent*.01};
            gradient.GradientStops.Add(new GradientStop(Swatch(Blend(panel,accent,.075)),0));
            gradient.GradientStops.Add(new GradientStop(Swatch(Blend(panel,accent,.019)),.32));
            gradient.GradientStops.Add(new GradientStop(Swatch(panel),.77));
            gradient.GradientStops.Add(new GradientStop(Swatch(Blend(panel,Tint(Sky),.033)),1));
            gradient.Freeze();surface.Background=gradient;
            surface.BorderBrush=B(pinned?"#4C9B85":"#3A4550");
        }
        Brush LegacyPlate(string color,bool hot=false,bool edge=false) {
            if(color==Panel)return Brushes.Transparent;
            double alpha=buttonOpacity*.01;
            if(edge)alpha=.32+.68*alpha;
            if(hot)alpha=Math.Max(.87,alpha);
            string code=Tint(color);
            if(edge){
                var stroke=new SolidColorBrush(Swatch(code)){Opacity=alpha};stroke.Freeze();return stroke;
            }
            var top=code.Length==7 ? Blend(code,Tint(Mint),hot?.09:.035) : code;
            var layer=new LinearGradientBrush(Swatch(top),Swatch(code),90){Opacity=alpha};
            layer.Freeze();return layer;
        }

        static FrameworkElement LegacyGlyph(string name,string tint,int size=22) {
            string points;
            if(tint==White){
                switch(name){
                    case "headset":case "speakers":case "desktopSpeaker":case "screen":case "wide":tint=Sky;break;
                    case "bar":case "snip":case "window":case "bolt":case "bolt2":tint="#C6B2FF";break;
                    case "mute":tint=Mint;break;
                    case "close":case "prefs":case "back":tint=Dim;break;
                }
            }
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
                case "desktopSpeaker":case "speakers":points="M3,9 H7 L12,5 V19 L7,15 H3 Z M15,9 Q18,12 15,15 M18,6 Q24,12 18,18";break;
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
                case "check":return null; // Preferences uses a TextBlock here.
                case "next":points="M9,5 L16,12 L9,19";break;
                case "keyboard":points="M4,5 H20 A2,2 0 0 1 22,7 V17 A2,2 0 0 1 20,19 H4 A2,2 0 0 1 2,17 V7 A2,2 0 0 1 4,5 M6,9 H6.2 M10,9 H10.2 M14,9 H14.2 M18,9 H18.2 M6,12 H6.2 M10,12 H10.2 M14,12 H14.2 M18,12 H18.2 M8,15 H16";break;
                default:return null; // Preserve newer tools and their native fallback.
            }
            var path=new Path {Data=Geometry.Parse(points),Stroke=B(tint),StrokeThickness=name=="check"?2.6:1.7,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            var canvas=new Canvas{Width=24,Height=24}; canvas.Children.Add(path);
            return new Viewbox{Width=size,Height=size,Child=canvas,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }

        static readonly ControlTemplate legacyTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
              <Grid>
                <Border x:Name='Base' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='10' Padding='{TemplateBinding Padding}'>
                  <ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/>
                </Border>
                <Border x:Name='Focus' CornerRadius='10' BorderThickness='2' BorderBrush='{TemplateBinding Foreground}' Visibility='Collapsed' IsHitTestVisible='False'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Focus' Property='Visibility' Value='Visible'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='Base' Property='Opacity' Value='0.74'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");

        static readonly ControlTemplate legacySliderTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
              <Grid Background='Transparent' Height='34'>
                <Border x:Name='Glow' Background='{TemplateBinding Background}' Height='5' CornerRadius='3' Margin='4,0'/>
                <Track Name='PART_Track' Height='32' VerticalAlignment='Center' Orientation='Horizontal'>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Focusable='False' Command='Slider.DecreaseLarge' Background='{TemplateBinding Foreground}'>
                      <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'>
                        <Border CornerRadius='3' Height='5' Background='{TemplateBinding Background}' Margin='4,0,-9,0'/>
                      </Grid></ControlTemplate></RepeatButton.Template>
                    </RepeatButton>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb Width='20' Height='30' Background='{TemplateBinding Foreground}'>
                    <Thumb.Template><ControlTemplate TargetType='Thumb'><Grid Background='Transparent'><Ellipse Width='18' Height='18' Fill='#F0FAFF' Stroke='{TemplateBinding Background}' StrokeThickness='2'/></Grid></ControlTemplate></Thumb.Template>
                  </Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Focusable='False' Command='Slider.IncreaseLarge'>
                    <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                  </RepeatButton></Track.IncreaseRepeatButton>
                </Track>
              </Grid>
              <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Glow' Property='Height' Value='7'/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate>");

    }
}
