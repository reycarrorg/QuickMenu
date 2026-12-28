using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QuickMenu {
    // QuickMenu skin from Live 117. Reuse the real controls, their input handlers,
    // keyboard navigation, accessibility metadata and direct-slider geometry.
    internal partial class Palette {
        MacTreatment macSkin;
        internal void ApplyMacSkin(FrameworkElement root,bool darkMode) {
            if(root==null || SystemParameters.HighContrast)return;
            if(macSkin==null || macSkin.Dark!=darkMode)macSkin=new MacTreatment(darkMode);
            macSkin.CoatSurface(this);
            macSkin.Paint(root);
        }

        sealed class MacTreatment {
            internal readonly bool Dark;
            readonly Brush ink,secondary,accent,hairline,panelRim,cardRim,cardFill;
            readonly FontFamily font=new FontFamily("SF Pro Text, SF Pro, Segoe UI Variable Text, Segoe UI");
            readonly FontFamily headline=new FontFamily("SF Pro Display, SF Pro, Segoe UI Variable Display, Segoe UI");
            readonly ConditionalWeakTable<FrameworkElement,Applied> done=new ConditionalWeakTable<FrameworkElement,Applied>();
            readonly Dictionary<string,ControlTemplate> faces=new Dictionary<string,ControlTemplate>();
            readonly Dictionary<string,Brush> symbols=new Dictionary<string,Brush>();
            sealed class Applied {internal bool Inverse;}
            Brush backing,pinnedRim;
            int transparency=-1;
            bool painted;
            ControlTemplate fader;
            internal MacTreatment(bool dark) {
                Dark=dark;
                ink=Solid(dark?"#FAFBFF":"#161922");
                secondary=Solid(dark?"#DEE3F0":"#444C5B");
                accent=Solid(dark?"#A9D8FF":"#0046AD");
                hairline=Solid(dark?"#38FFFFFF":"#25172A49");
                panelRim=Ramp(dark?"#B0F8FCFF":"#FAFFFFFF",dark?"#29EBF6FF":"#65EEFAFF",
                    dark?"#21A7C3F0":"#4AA4B7D2",dark?"#77DBF4FF":"#BCFFFFFF");
                pinnedRim=Ramp("#D1ECFFFF","#8D6DBBFF","#7B338BFF","#D6BDE5FF");
                cardRim=Ramp(dark?"#61FFFFFF":"#EEFFFFFF",dark?"#24EBF1FF":"#53FFFFFF",
                    dark?"#1CF2F7FF":"#39233551",dark?"#33CEE4FF":"#37FFFFFF");
                cardFill=Ramp(dark?"#21F3F8FF":"#60FFFFFF",dark?"#0AFAFBFF":"#32F5F8FF",
                    dark?"#0FABC6F4":"#3091B2D5",dark?"#15BDDEFF":"#61FFFFFF");
            }
            static LinearGradientBrush Ramp(string a,string b,string c,string d) {
                var result=new LinearGradientBrush {StartPoint=new Point(.18,0),EndPoint=new Point(.82,1)};
                result.GradientStops.Add(new GradientStop(Swatch(a),0));
                result.GradientStops.Add(new GradientStop(Swatch(b),.19));
                result.GradientStops.Add(new GradientStop(Swatch(c),.77));
                result.GradientStops.Add(new GradientStop(Swatch(d),1));
                result.Freeze();return result;
            }
            internal void CoatSurface(Palette menu) {
                var panel=menu.surface;
                if(transparency!=menu.opacityPercent) {
                    transparency=menu.opacityPercent;
                    var baseGlass=Ramp(Dark?"#B52A374A":"#CCF7FCFF",Dark?"#BE1F293B":"#BAE4EFF9",
                                       Dark?"#C21F2635":"#C4DDE8F6",Dark?"#AC38465F":"#CAF3F9FF").Clone();
                    baseGlass.Opacity=.01*transparency;
                    baseGlass.Freeze();backing=baseGlass;
                }
                if(panel.Background!=backing)panel.Background=backing;
                Brush rim=menu.pinned?pinnedRim:panelRim;
                if(panel.BorderBrush!=rim)panel.BorderBrush=rim;
                if(panel.CornerRadius.TopLeft!=28)panel.CornerRadius=new CornerRadius(28);
            }
            const string Start=@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='";
            // Keep the original hit rectangle. The lens, hover and focus strokes are
            // visual only and stay inside the existing bounds.
            const string Lens=@"Button'>
                <Grid Background='Transparent'>
                  <Grid x:Name='Lens' RenderTransformOrigin='0.5,0.5'>
                    <Border CornerRadius='@r' Margin='0,1,0,-1' Background='@shadow' IsHitTestVisible='False'/>
                    <Border CornerRadius='@r' BorderThickness='1' IsHitTestVisible='False'
                       Opacity='{Binding Background.Opacity,RelativeSource={RelativeSource TemplatedParent}}'>
                        <Border.Background>
                            <LinearGradientBrush StartPoint='0.3,0' EndPoint='0.7,1'>
                                <GradientStop Color='@a' Offset='0'/><GradientStop Color='@b' Offset='0.54'/>
                                <GradientStop Color='@c' Offset='1'/>
                            </LinearGradientBrush>
                        </Border.Background>
                        <Border.BorderBrush>
                            <LinearGradientBrush StartPoint='0.35,0' EndPoint='0.65,1'>
                                <GradientStop Color='@top' Offset='0'/><GradientStop Color='@edge' Offset='0.45'/>
                                <GradientStop Color='@base' Offset='1'/>
                            </LinearGradientBrush>
                        </Border.BorderBrush>
                    </Border>
                    <Border x:Name='Shimmer' CornerRadius='@r' Opacity='0' IsHitTestVisible='False'/>
                    <Border x:Name='Wash' CornerRadius='@r' IsHitTestVisible='False'/>
                    <Border BorderThickness='1' Padding='{TemplateBinding Padding}'>
                        <ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/>
                    </Border>
                  </Grid>
                  <Border x:Name='Focus' IsHitTestVisible='False' BorderThickness='2' CornerRadius='@r'/>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='Wash' Property='Background' Value='@hover'/>
                        <Setter TargetName='Shimmer' Property='Opacity' Value='1'/>
                    </Trigger>
                    <Trigger Property='IsKeyboardFocused' Value='True'>
                        <Setter TargetName='Focus' Property='BorderBrush' Value='@focus'/>
                    </Trigger>
                    <Trigger Property='IsPressed' Value='True'>
                        <Setter TargetName='Wash' Property='Background' Value='#35001228'/>
                        <Setter TargetName='Lens' Property='RenderTransform'>
                          <Setter.Value><ScaleTransform ScaleX='0.974' ScaleY='0.974'/></Setter.Value>
                        </Setter>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>";
            ControlTemplate Face(string style,string radius) {
                string key=style+radius+"."+styleIndex;
                ControlTemplate found;
                if(faces.TryGetValue(key,out found))return found;
                bool plain=style=="bare",active=style=="active",tab=style=="tab", danger=style=="danger";
                bool disk=style=="circle";
                bool tint=style=="tonal";
                string a=Dark?"#3FE8F2FF":"#CFFFFFFF", b=Dark?"#1EF2F7FF":"#7EFCFDFF", c=Dark?"#29DCEAFF":"#9BFFFFFF";
                string top=Dark?"#71FFFFFF":"#F9FFFFFF",edge=Dark?"#1BFFFFFF":"#54FFFFFF",bottom=Dark?"#2AFAFFFF":"#22112748";
                string shadow=Dark?"#14061228":"#0E041F42";
                if(active){a="#FF227CFB";b="#FF0667E5";c="#FF0361D9";top="#B498D7FF";edge="#5E96C2FF";bottom="#5351A8FF";}
                if(active && styleIndex!=SystemStyle) {
                    b=Themes[styleIndex,1];a=Blend(b,"#FFFFFF",.10);c=Blend(b,"#000000",.08);
                    top="#ADFFFFFF";edge="#60E7EEFF";bottom="#40FFFFFF";
                }
                if(tint){a=Dark?"#854285DC":"#A5CCE7FF";b=Dark?"#64306FD3":"#80ADCFFF";c=Dark?"#705394D5":"#93BEDBFF";
                    top=Dark?"#9ACAE9FF":"#D3F8FDFF";edge=bottom=Dark?"#589BC5FA":"#914980E7";}
                if(tab){a=Dark?"#64F5F8FF":"#FFFFFFFF";b=Dark?"#3BE1EDFF":"#CAFFFFFF";c=Dark?"#46E3F2FF":"#E9FFFFFF";}
                if(danger){a=Dark?"#5CE5564E":"#DDFFF2F1";b=c=Dark?"#38CE4A42":"#D6FFDCD8";}
                if(disk){a=Dark?"#34EBF6FF":"#99FFFFFF";b=c=Dark?"#1DD8EAFF":"#61F8FAFC";}
                if(plain)a=b=c=top=edge=bottom=shadow="#00FFFFFF";
                string xml=(Start+Lens).Replace("@r",radius).Replace("@shadow",shadow)
                    .Replace("@top",top).Replace("@edge",edge).Replace("@base",bottom)
                    .Replace("@a",a).Replace("@b",b).Replace("@c",c)
                    .Replace("@hover",Dark||active?"#19FFFFFF":"#15022961").Replace("@focus",Dark?"#FFBEE6FF":"#FF0057BB");
                return faces[key]=(ControlTemplate)XamlReader.Parse(xml);
            }
            // The host seeks using a ten-pixel inset. A twenty-point moving cap
            // plus the original PART_Track keeps every detent aligned.
            const string Volume=@"Slider'>
              <Grid Height='34' Background='Transparent'>
                <Border x:Name='Focus' Height='28' BorderThickness='2' CornerRadius='14'/>
                <Border x:Name='Well' Height='20' CornerRadius='10' Background='@well' BorderThickness='1' BorderBrush='@line'/>
                <Track x:Name='PART_Track' Orientation='Horizontal' Height='32' VerticalAlignment='Center'>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                      <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
                        <Grid Background='Transparent'>
                            <Border Height='20' CornerRadius='10,0,0,10' Margin='0,0,-10,0' Background='#FFFAFCFF'/>
                        </Grid>
                      </ControlTemplate></RepeatButton.Template>
                    </RepeatButton>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb Width='20' Height='30'>
                      <Thumb.Template><ControlTemplate TargetType='Thumb'>
                        <Grid Background='Transparent'>
                          <Ellipse Width='20' Height='20' Fill='#FFFAFCFF'/>
                          <Border x:Name='Grip' Width='3' Height='10' CornerRadius='1.5' Background='#4860728E' Visibility='Hidden'/>
                        </Grid>
                        <ControlTemplate.Triggers>
                          <DataTrigger Binding='{Binding IsMouseOver,RelativeSource={RelativeSource AncestorType=Slider}}' Value='True'>
                            <Setter TargetName='Grip' Property='Visibility' Value='Visible'/>
                          </DataTrigger>
                          <DataTrigger Binding='{Binding IsMouseCaptured,RelativeSource={RelativeSource AncestorType=Slider}}' Value='True'>
                            <Setter TargetName='Grip' Property='Visibility' Value='Visible'/>
                            <Setter TargetName='Grip' Property='Background' Value='#1473D9'/>
                          </DataTrigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate></Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                  <Track.IncreaseRepeatButton>
                    <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                      <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                    </RepeatButton>
                  </Track.IncreaseRepeatButton>
                </Track>
                <Border x:Name='Rim' IsHitTestVisible='False' Height='20' CornerRadius='10' BorderThickness='1' BorderBrush='#2012223A'/>
              </Grid>
              <ControlTemplate.Triggers>
                <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Focus' Property='BorderBrush' Value='@focus'/></Trigger>
                <Trigger Property='IsMouseCaptured' Value='True'><Setter TargetName='Rim' Property='BorderBrush' Value='#98A1D9FF'/></Trigger>
                <Trigger Property='IsEnabled' Value='False'><Setter TargetName='PART_Track' Property='Opacity' Value='.48'/></Trigger>
                <DataTrigger Binding='{Binding Foreground.Color,RelativeSource={RelativeSource TemplatedParent}}' Value='@muted'>
                    <Setter TargetName='PART_Track' Property='Opacity' Value='.54'/>
                </DataTrigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>";
            ControlTemplate TrackFace() {
                if(fader==null)fader=(ControlTemplate)XamlReader.Parse((Start+Volume)
                    .Replace("@well",Dark?"#6103112B":"#4A244268")
                    .Replace("@line",Dark?"#33F9FFFF":"#1711284F")
                    .Replace("@focus",Dark?"#FFB9DFFF":"#FF0057BB")
                    .Replace("@muted",Dark?"#FFCDCDCD":"#FF595959"));
                return fader;
            }
            // Draw original single-weight symbols in place. Leave layout and
            // accessibility text untouched, including the grips used to reorder.
            static string Symbol(char glyph) {
                switch(glyph) {
                    case '\uE74E':return "M12 2 V15 M7.5 10.5 L12 15 L16.5 10.5 M4 15 V19 Q4 21 6 21 H18 Q20 21 20 19 V15";
                    case '\uE8C8':return "M5 16 Q2 16 2 13 V5 Q2 2 5 2 H13 Q16 2 16 5 M10 8 H19 Q22 8 22 11 V19 Q22 22 19 22 H10 Q7 22 7 19 V11 Q7 8 10 8 Z";
                    case '\uE8B7':return "M2 7 Q2 4 5 4 H9 L12 7 H19 Q22 7 22 10 V17 Q22 20 19 20 H5 Q2 20 2 17 Z M2 9.5 H22";
                    case '\uE7F4':return "M5 3.5 H19 Q22 3.5 22 6.5 V14 Q22 17 19 17 H5 Q2 17 2 14 V6.5 Q2 3.5 5 3.5 Z M12 17 V20.5 M7.5 20.5 H16.5";
                    case '\uE7F6':return "M3 14 V12 A9 9 0 1 1 21 12 V14 M3 14 Q3 12 5 12 H6 Q8 12 8 14 V19 Q8 21 6 21 H5 Q3 21 3 19 Z M16 14 Q16 12 18 12 H19 Q21 12 21 14 V19 Q21 21 19 21 H18 Q16 21 16 19 Z";
                    case '\uE720':return "M8.5 5.5 A3.5 3.5 0 0 1 15.5 5.5 V11 A3.5 3.5 0 0 1 8.5 11 Z M5 10.5 V11 A7 7 0 0 0 19 11 V10.5 M12 18 V22 M9 22 H15";
                    case '\uE767':return "M2 9 H6 L11 4.5 V19.5 L6 15 H2 Z M14 9 A4.5 4.5 0 0 1 14 15 M17 6 A8.5 8.5 0 0 1 17 18 M20 3 A13 13 0 0 1 20 21";
                    case '\uE74F':return "M2 9 H6 L11 4.5 V19.5 L6 15 H2 Z M15 9 L21 15 M15 15 L21 9";
                    case '\uE9E9':return "M2 7 H6 M11 7 H22 M2 17 H13 M18 17 H22 M6 7 A2.5 2.5 0 1 1 11 7 A2.5 2.5 0 1 1 6 7 M13 17 A2.5 2.5 0 1 1 18 17 A2.5 2.5 0 1 1 13 17";
                    case '\uE945':return "M14.5 2 L4.5 13 H11 L9.5 22 L19.5 10 H13 Z";
                    case '\uE8A7':return "M7.5 3 H17 Q21 3 21 7 V16 M6 7 H14 Q17 7 17 10 V18 Q17 21 14 21 H6 Q3 21 3 18 V10 Q3 7 6 7 Z M7 17 L13 11 M8 11 H13 V16";
                    case '\uE765':return "M4.5 5 H19.5 Q22 5 22 7.5 V16.5 Q22 19 19.5 19 H4.5 Q2 19 2 16.5 V7.5 Q2 5 4.5 5 Z M6 9 h.2 M10 9 h.2 M14 9 h.2 M18 9 h.2 M6 12 h.2 M10 12 h.2 M14 12 h.2 M18 12 h.2 M8 15.3 H16";
                    case '\uE8C6':return "M7 4 H4 V7 M17 4 H20 V7 M4 17 V20 H7 M17 20 H20 V17 M9 8.5 L10.2 7.2 H13.8 L15 8.5 H17 Q18 8.5 18 9.5 V15 Q18 16 17 16 H7 Q6 16 6 15 V9.5 Q6 8.5 7 8.5 Z M10 12.2 A2 2 0 1 1 14 12.2 A2 2 0 1 1 10 12.2";
                    case '\uED1A':return "M5 3.5 H19 Q22 3.5 22 6.5 V17.5 Q22 20.5 19 20.5 H5 Q2 20.5 2 17.5 V6.5 Q2 3.5 5 3.5 Z M7 16.5 H17";
                    case '\uE73E':return "M3.5 12 L9 17.5 L20.5 6";
                    case '\uE711':return "M5 5 L19 19 M19 5 L5 19";
                    case '\uE72B':return "M15.5 4 L7.5 12 L15.5 20";
                    case '\uE76C':return "M8.5 4 L16.5 12 L8.5 20";
                    default:return null;
                }
            }
            Brush Icon(char glyph,Brush color) {
                string path=Symbol(glyph);
                if(path==null)return null;
                string key=glyph+color.ToString();
                Brush result;
                if(symbols.TryGetValue(key,out result))return result;
                var pen=new Pen(color,glyph=='\uE73E'?3.1:glyph=='\uE76C'||glyph=='\uE72B'?2.6:1.95){
                    LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                var drawing=new GeometryDrawing(null,pen,Geometry.Parse(path));
                var brush=new DrawingBrush(drawing){Stretch=Stretch.Uniform,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,24,24)};
                brush.Freeze();return symbols[key]=brush;
            }
            static bool Matches(Brush brush,string tone) {
                var solid=brush as SolidColorBrush;
                return solid!=null && solid.Color==Swatch(Tint(tone));
            }
            Brush Foreground(Brush original,bool inverse) {
                if(inverse)return Brushes.White;
                if(Matches(original,White))return ink;
                if(Matches(original,Dim))return secondary;
                if(Matches(original,Mint))return styleIndex==SystemStyle?accent:original;
                return original;
            }
            void Type(TextBlock text,bool inverse) {
                Brush fg=Foreground(text.Foreground,inverse);
                if(text.Text.Length==1 && text.Text[0]>=0xE000 && text.Text[0]<0xF900 && text.FontFamily.Source.Contains("Icons")) {
                    var glyph=Icon(text.Text[0],fg);
                    if(glyph!=null){text.Background=glyph;text.Foreground=Brushes.Transparent;return;}
                } else {
                    if(text.FontSize>=20){text.FontFamily=headline;text.FontWeight=FontWeights.SemiBold;}
                    else if(text.FontSize>=13 && text.FontWeight==FontWeights.Normal)text.FontWeight=FontWeights.Medium;
                }
                text.Foreground=fg;
            }
            void BorderStyle(Border tile) {
                var dot=tile.Child as Border;
                if(tile.Height==20 && tile.Width==40 && dot!=null && dot.Width==12) {
                    bool on=dot.HorizontalAlignment==HorizontalAlignment.Right;
                    tile.Background=on?Solid("#30B35F"):Solid(Dark?"#64ADC1DB":"#65748093");
                    tile.BorderBrush=on?Solid("#550A9A48"):hairline;
                    tile.Padding=new Thickness(1);dot.Width=19;dot.Height=16;dot.CornerRadius=new CornerRadius(8);
                    dot.Background=Brushes.White;return;
                }
                if(tile.Height==1 && Matches(tile.Background,Line))tile.Background=hairline;
                if(tile.BorderThickness.Top==1 && tile.BorderThickness.Bottom==0)tile.BorderBrush=hairline;
                if(tile.Height==26 && tile.Width==28 && tile.CornerRadius.TopLeft==5)tile.CornerRadius=new CornerRadius(13);
                if(tile.Child==null || tile.BorderThickness.Left!=1 || tile.CornerRadius.TopLeft<5)return;
                if(Matches(tile.Background,Cell)) {
                    // The quit sheet overlays content. A translucent fill would
                    // let the underlying running-app row show through its text.
                    tile.Background=tile.Width==304?Solid(Dark?"#293241":"#F1F5FB"):cardFill;
                    tile.BorderBrush=cardRim;
                    tile.CornerRadius=new CornerRadius(tile.Width==304?22:20);
                }
            }
            static void Reflect(object sender,System.Windows.Input.MouseEventArgs e) {
                var button=(Button)sender;
                if(!button.IsMouseOver || button.ActualWidth<=0 || button.ActualHeight<=0)return;
                var layer=button.Template.FindName("Shimmer",button) as Border;
                if(layer==null)return;
                var light=layer.Background as RadialGradientBrush;
                if(light==null) {
                    light=new RadialGradientBrush(Color.FromArgb(44,255,255,255),Color.FromArgb(0,255,255,255));
                    layer.Background=light;
                }
                var cursor=e.GetPosition(button);
                var origin=new Point(cursor.X/button.ActualWidth,cursor.Y/button.ActualHeight);
                light.Center=light.GradientOrigin=origin;light.RadiusY=1.1;
                light.RadiusX=1.1*button.ActualHeight/button.ActualWidth;
            }
            bool ButtonStyle(Button button) {
                if(button.Template!=template)return false;
                string name=AutomationProperties.GetName(button)??"";
                var bg=button.Background;
                bool tab=name.EndsWith(" tab") || name.EndsWith(" tab, selected");
                bool open=tab && AutomationProperties.GetItemStatus(button)=="Open";
                bool selected=Matches(bg,Mint);
                bool tinted=Matches(bg,"#16352F");
                bool clear=bg==Brushes.Transparent;
                string face=selected?"active":tinted?"tonal":tab?(open?"tab":"bare"):
                    Matches(bg,"#3E2729")?"danger":clear?(button.Width==button.Height?"circle":"bare"):
                    name.Contains(" style")?"swatch":button.Height>=56?"tile":button.Height>40 || button.MinHeight>=40?"row":"pill";
                string radius=tab?"19":name.Contains(" style")?"15":
                    button.Height>=56?"20":button.Height>40 || button.MinHeight>=40?"15":
                    Double.IsNaN(button.Height)?"13":Math.Min(19,Math.Floor(button.Height/2)).ToString();
                button.Template=Face(face,radius);
                if(face!="bare" && SystemParameters.ClientAreaAnimation)button.MouseMove+=Reflect;
                if(open) {
                    var grid=button.Content as Grid;
                    if(grid!=null && grid.Children.Count==2 && grid.Children[1] is Border)
                        grid.Children[1].Opacity=0; // The entire tab capsule now shows selection.
                }
                if(!button.IsEnabled && !selected && !tinted)button.Opacity=.6;
                return selected;
            }
            void Context(ContextMenu popup) {
                popup.Background=Solid(Dark?"#F22A3241":"#F5F7F9FF");popup.BorderBrush=cardRim;popup.FontFamily=font;
                foreach(var item in popup.Items){
                    var entry=item as MenuItem;if(entry==null)continue;
                    entry.Foreground=ink;entry.Background=Solid(Dark?"#553A94FF":"#372986FF");
                }
            }
            internal void Paint(FrameworkElement root) {
                if(!painted){TextBlock.SetFontFamily(root,font);painted=true;}
                Visit(root,false);
            }
            void Visit(FrameworkElement node,bool inverse) {
                if(node==null)return;
                Applied applied;
                if(!done.TryGetValue(node,out applied)){
                    var button=node as Button;
                    if(button!=null)inverse=ButtonStyle(button);
                    else if(node is TextBlock)Type((TextBlock)node,inverse);
                    else if(node is DirectSlider)((Slider)node).Template=TrackFace();
                    else if(node is Border)BorderStyle((Border)node);
                    else if(node is Path){
                        var path=(Path)node;
                        if(path.Stroke!=null)path.Stroke=Foreground(path.Stroke,inverse);
                        if(path.Fill!=null)path.Fill=Foreground(path.Fill,inverse);
                    }
                    if(node.ContextMenu!=null)Context(node.ContextMenu);
                    done.Add(node,new Applied{Inverse=inverse});
                }else {
                    inverse=applied.Inverse;
                    var card=node as Border;
                    if(card!=null && card.Child!=null && card.CornerRadius.TopLeft>=20 && Matches(card.Background,Cell))BorderStyle(card);
                }
                // Traverse app-owned children only. WPF owns template child lifetimes.
                var panel=node as System.Windows.Controls.Panel;
                if(panel!=null){foreach(UIElement child in panel.Children)Visit(child as FrameworkElement,inverse);return;}
                var host=node as ContentControl;
                if(host!=null){Visit(host.Content as FrameworkElement,inverse);return;}
                var wrapper=node as Decorator;
                if(wrapper!=null)Visit(wrapper.Child as FrameworkElement,inverse);
            }
        }
    }
}
