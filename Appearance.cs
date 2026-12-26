using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using F=System.Windows.Forms;

namespace QuickMenu {
    internal partial class Palette {
        static readonly string[,] Themes={
            {"Arc","#57E1FF","#8FAFFF","#FFC571","#0A131E","#132230","#223948"},
            {"Mint","#80F2C6","#8DC4FF","#D9B2FF","#101A1C","#19272A","#2D4041"},
            {"Iris","#C1A1FF","#89D7FF","#FFA0BD","#151224","#231F35","#3D3455"},
            {"Ember","#FFB36C","#8ACFFB","#FF939F","#1D1514","#2B2220","#48342E"},
            {"Steel","#DCE5F1","#8ED9D3","#C6B3FA","#14171B","#21262D","#353D46"}
        };
        static int styleIndex;
        int buttonOpacity=100;
        TextBlock buttonPercent;
        Slider buttonSlider;
        static string Tint(string c) {
            int i=styleIndex;
            switch(c) {
                case Mint:return Themes[i,1];
                case Sky:return Themes[i,2];
                case "#C6B2FF":return Themes[i,3];
                case Panel:return Themes[i,4];
                case Cell:return Themes[i,5];
                case Line:return Themes[i,6];
                case "#16352F":case "#20453C":return Blend(Themes[i,4],Themes[i,1],.135);
                case "#224D43":case "#1B463D":return Blend(Themes[i,4],Themes[i,1],.21);
                case "#377866":case "#4C9B85":return Blend(Themes[i,4],Themes[i,1],.48);
                case "#BBDFD4":return Blend("#C5CED9",Themes[i,1],.3);
                case "#12382E":case "#123830":return Themes[i,4];
                case "#293341":case "#273240":case "#283740":return Blend(Themes[i,5],Themes[i,1],.09);
                case "#181D24":return Blend(Themes[i,4],Themes[i,5],.6);
                case "#232A33":return Blend(Themes[i,4],Themes[i,6],.64);
                case "#2B3440":case "#252E38":return Themes[i,6];
                case "#3A4550":return Blend(Themes[i,4],Themes[i,1],.24);
                default:return c;
            }
        }
        static string Blend(string a,string b,double t) {
            string rgb="#";
            for(int at=1;at<=5;at+=2)rgb+=((int)Math.Round(Convert.ToByte(a.Substring(at,2),16)*(1-t)+Convert.ToByte(b.Substring(at,2),16)*t)).ToString("X2");
            return rgb;
        }
        static Brush Solid(string code) {
            Brush brush;
            if(!colors.TryGetValue(code,out brush)){
                brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(code));brush.Freeze();colors.Add(code,brush);
            }
            return brush;
        }
        readonly System.Collections.Generic.List<Action> plateUpdates=new System.Collections.Generic.List<Action>();
        static Color Swatch(string code) {return ((SolidColorBrush)Solid(code)).Color;}
        void ApplySurface() {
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
        Brush Plate(string color,bool hot=false,bool edge=false) {
            if(color==Panel)return Brushes.Transparent;
            double alpha=buttonOpacity*.01;
            if(edge)alpha=.32+.68*alpha;
            if(hot)alpha=Math.Max(.87,alpha);
            string code=Tint(color);
            if(edge){
                var stroke=new SolidColorBrush(Swatch(code)){Opacity=alpha};stroke.Freeze();return stroke;
            }
            var top=Blend(code,Tint(Mint),hot?.09:.035);
            var layer=new LinearGradientBrush(Swatch(top),Swatch(code),90){Opacity=alpha};
            layer.Freeze();return layer;
        }
        void ApplyButtonOpacity(int value,bool persist) {
            if(persist && !testing && mainMenu!=null) {
                mainMenu.ApplyButtonOpacity(value,true);
                return;
            }
            if(persist && appearanceReadBlocked)return;
            buttonOpacity=Math.Max(15,Math.Min(100,value));
            if(buttonPercent!=null)buttonPercent.Text=buttonOpacity+"%";
            if(buttonSlider!=null && (int)buttonSlider.Value!=buttonOpacity)buttonSlider.Value=buttonOpacity;
            foreach(var update in plateUpdates)update();
            if(persist && !testing) {
                if(widget!=null && widget.IsVisible)
                    widget.ApplyButtonOpacity(buttonOpacity,false);
                saveOpacity.Stop();saveOpacity.Start();
            }
        }
        // A missing file is normal on first launch. Never write defaults over
        // settings we could not read. Accept older one- and two-line layouts.
        bool appearanceReadBlocked,appearanceMissing;
        void LoadStyle() { LoadStyleFrom(PrefFile); }
        void LoadStyleFrom(string path) {
            appearanceReadBlocked=true;
            appearanceMissing=false;
            string[] lines;
            try {
                lines=File.ReadAllLines(path);
            } catch(FileNotFoundException) { appearanceMissing=true;appearanceReadBlocked=false;return; }
              catch(DirectoryNotFoundException) { appearanceMissing=true;appearanceReadBlocked=false;return; }
              catch(IOException) { return; }
              catch(UnauthorizedAccessException) { return; }
              catch(System.Security.SecurityException) { return; }
              catch(ArgumentException) { return; }
              catch(NotSupportedException) { return; }

            int panel,buttons=buttonOpacity,theme=styleIndex;
            if(lines.Length<1 || lines.Length>3 ||
                !int.TryParse(lines[0],out panel) || panel<50 || panel>100 ||
                (lines.Length>1 && (!int.TryParse(lines[1],out buttons) || buttons<15 || buttons>100)) ||
                (lines.Length>2 && (!int.TryParse(lines[2],out theme) || theme<0 || theme>=Themes.GetLength(0))))
                return;

            styleIndex=theme;
            ApplyOpacity(panel,false);
            ApplyButtonOpacity(buttons,false);
            appearanceReadBlocked=false;
        }
        void RetryAppearanceRead() {
            LoadStyle();
            Settings();
            if(!appearanceReadBlocked && widget!=null && widget.IsVisible){
                widget.ApplyOpacity(opacityPercent,false);
                widget.ApplyButtonOpacity(buttonOpacity,false);
                RefreshWidget();
            }
        }
        void SelectStyle(int which) {
            if(appearanceReadBlocked)return;
            styleIndex=which;ApplySurface();
            Settings();if(!testing){SaveOpacity();RefreshWidget();}
        }
        void Appearance() {
            if(appearanceReadBlocked) {
                Group("APPEARANCE");
                Paragraph("Saved appearance is unreadable or invalid. Changes are paused to protect your settings.",Rose);
                Single(Command("Retry loading appearance",RetryAppearanceRead,true));
                return;
            }
            Group("COLOR STYLE");
            var variants=Columns(0,0,0,0,0);
            for(int i=0;i<Themes.GetLength(0);i++) {
                int n=i;
                var inner=Columns(20,-1);inner.HorizontalAlignment=HorizontalAlignment.Center;
                Place(inner,0,new Border{Width=11,Height=11,Background=Solid(Themes[n,1]),CornerRadius=new CornerRadius(6),HorizontalAlignment=HorizontalAlignment.Left});
                Place(inner,1,Label(Themes[n,0],13,i==styleIndex?Mint:White,true));
                var tile=ActionButton(inner,Themes[n,0]+" style",()=>SelectStyle(n),i==styleIndex?"#16352F":Cell,i==styleIndex?Mint:Line);
                tile.Height=40;tile.Margin=new Thickness(i==0?0:3,0,i==4?0:3,0);Place(variants,i,tile);
            }
            body.Children.Add(variants);
            Group("OPACITY","Ctrl + wheel adjusts the panel");
            for(int i=0;i<2;i++){
                bool button=i==1;
                var g=Columns(88,0,60,70);g.Height=39;
                string title=button?"Buttons":"Panel";
                Place(g,0,Label(title,14,White,true));
                var val=button?buttonOpacity:opacityPercent;
                var txt=Label(val+"%",13,Mint,true);txt.HorizontalAlignment=HorizontalAlignment.Center;
                var slider=TrackSlider(title+" opacity",button?15:50,val,5);
                if(button){buttonSlider=slider;buttonPercent=txt;}else {opacitySlider=slider;opacityText=txt;}
                slider.ValueChanged+=delegate {
                    int v=(int)Math.Round(slider.Value);
                    // Programmatic mirroring raises ValueChanged synchronously.
                    if(v==(button?buttonOpacity:opacityPercent))return;
                    if(button)ApplyButtonOpacity(v,true);else ApplyOpacity(v,true);
                };
                Place(g,1,slider);Place(g,2,txt);
                var reset=Command("Reset",()=>{if(button)ApplyButtonOpacity(100,true);else ApplyOpacity(100,true);});
                reset.Height=31;Place(g,3,reset);body.Children.Add(g);
            }
            AddAppearanceRetry(SaveOpacity);
        }
        static readonly ControlTemplate sliderTemplate=(ControlTemplate)XamlReader.Parse(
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
        static Slider TrackSlider(string name,int min,int value,int step) {
            var slider=new DirectSlider {Template=sliderTemplate,Minimum=min,Maximum=100,TickFrequency=step,SmallChange=step,LargeChange=10,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=false,Value=value,Height=34,VerticalAlignment=VerticalAlignment.Center,
                Background=B("#394B5D"),Foreground=B(Mint),Cursor=Cursors.Hand};
            AutomationProperties.SetName(slider,name);return slider;
        }
        FrameworkElement dragTarget;
        System.Drawing.Point dragFrom;
        internal static bool PinGesture(int clicks) {return clicks==2;}
        void DragTitle(object sender,MouseButtonEventArgs e) {
            if(e.ChangedButton!=MouseButton.Left || busy || testing || !IsVisible)return;
            e.Handled=true;
            if(PinGesture(e.ClickCount)) {dragTarget=null;ChangePin();return;}
            dragTarget=(FrameworkElement)sender;dragFrom=F.Cursor.Position;
        }
        void ContinueDrag(MouseEventArgs e) {
            if(dragTarget==null)return;
            if(e.LeftButton!=MouseButtonState.Pressed || busy || !IsVisible){dragTarget=null;return;}
            var p=F.Cursor.Position;
            if(Math.Abs(p.X-dragFrom.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y-dragFrom.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            dragTarget=null;dragging=true;StopTimeout();
            try {DragMove();RememberPoint();}
            catch(InvalidOperationException){}
            finally {dragging=false;Finish();}
        }
    }
}
