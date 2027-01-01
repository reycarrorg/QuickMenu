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
        // Keep the five original style IDs stable for existing opacity.txt files.
        const int SystemStyle=5;
        static readonly string[,] Themes={
            {"Arc","#00738D","#55D8F6"},{"Mint","#00775A","#66DFC2"},
            {"Iris","#6843B2","#C5A5FF"},{"Ember","#98490A","#FFB477"},
            {"Steel","#405B79","#BDCEE4"},{"System","#0067C0","#60CDFF"}
        };
        static int styleIndex=SystemStyle;
        static bool lightMode=SystemLight();
        static bool highContrast=SystemParameters.HighContrast;
        static Color systemAccent=ReadAccent();
        static Color ReadAccent(){
            try{
                object raw=Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent","AccentColorMenu",null);
                if(raw is int) {
                    int bgr=(int)raw;
                    return Color.FromRgb((byte)bgr,(byte)(bgr>>8),(byte)(bgr>>16));
                }
            }catch{}
            Color glass=SystemParameters.WindowGlassColor;
            return glass.R==glass.G && glass.G==glass.B?Colors.Transparent:glass;
        }
        static bool Light {get{return lightMode;}}
        static bool SystemLight(){
            try {return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))!=0;}
            catch{return true;}
        }
        static bool RefreshSystemTheme(){
            bool previous=lightMode,priorContrast=highContrast;
            var priorAccent=systemAccent;
            lightMode=SystemLight();highContrast=SystemParameters.HighContrast;
            systemAccent=ReadAccent();
            return previous!=lightMode || priorContrast!=highContrast || priorAccent!=systemAccent;
        }
        static string RGB(Color color){return String.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B);}
        static double LinearByte(byte b){
            double x=b/255.0;return x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);
        }
        // Shared by the timer and every accent brush. A single entry covers both
        // live theme changes and preview overrides without holding WPF visuals.
        static Color cachedSystemColor;
        static bool cachedLight;
        static string cachedTone;
        static string Accent(int index){
            if(UseMacSkin && index==SystemStyle)return Light?"#0064CA":"#8ECFFF";
            if(UseLegacySkin)return LegacyAccent(index);
            if(index!=SystemStyle || systemAccent.A==0)return Themes[index,Light?1:2];
            if(cachedTone==null || cachedLight!=Light || cachedSystemColor!=systemAccent){
                cachedTone=ComputeSystemTone(index);
                cachedSystemColor=systemAccent;cachedLight=Light;
            }
            return cachedTone;
        }
        static string ComputeSystemTone(int index){
            // Follow the Windows hue with the original softer, theme-specific tone.
            string raw=RGB(systemAccent);
            for(int i=0;i<=10;i++){
                string shade=Blend(raw,Light?"#000000":"#FFFFFF",i*.1);
                double y=Luminance(shade);
                if(Light?y<.136:y>.39)return shade;
            }
            return Themes[index,Light?1:2];
        }
        static double Luminance(string color) {
            Color c=Swatch(color);
            return .2126*LinearByte(c.R)+.7152*LinearByte(c.G)+.0722*LinearByte(c.B);
        }
        // Choose a readable icon color against the displayed accent.
        static string AccentInk() {
            return Luminance(Accent(styleIndex))>.179?"#000000":"#FFFFFF";
        }
        static string TextTone(string color) {
            if(color!=Mint || SystemParameters.HighContrast || styleIndex!=SystemStyle)return color;
            double fg=Luminance(Accent(styleIndex))+.05,bg=Luminance(Tint(Panel))+.05;
            return Math.Max(fg,bg)/Math.Min(fg,bg)>=4.5?Mint:White;
        }
        int buttonOpacity=100;
        TextBlock buttonPercent;
        Slider buttonSlider;
        static string Tint(string c) {
            if(UseLegacySkin)return LegacyTint(c);
            if(SystemParameters.HighContrast) {
                switch(c){
                    case Panel:case Cell:case ExtraCell:case "#3E2729":case "#533032":case "#181D24":case "#16352F":
                    case "#20453C":case "#1B463D":case "#293341":case "#273240":case "#283740":
                    case "#252E38":case "#12382E":case "#123830":return RGB(SystemColors.WindowColor);
                    case Mint:case Sky:case Rose:return RGB(SystemColors.HotTrackColor);
                    default:return RGB(SystemColors.WindowTextColor);
                }
            }
            switch(c) {
                case Panel:return Light?"#F3F3F3":"#202020";
                case Cell:return Light?"#FDFDFD":"#2D2D2D";
                case ExtraCell:return Light?"#E8E8E8":"#1B1B1B";
                case ExtraEdge:return Light?"#D9D9D9":"#353535";
                case Line:return Light?"#E2E2E2":"#3B3B3B";
                case White:return Light?"#1A1A1A":"#FFFFFF";
                case Mint:return Accent(styleIndex);
                case Sky:case "#C6B2FF":return Tint(White);
                case Dim:case "#B2BDCA":case "#BBDFD4":case "#D0D8E2":case "#798899":return Light?"#595959":"#CDCDCD";
                case "#788696":case "#97A2AE":case "#8B97A5":return Light?"#6A6A6A":"#B4B4B4";
                case "#16352F":case "#20453C":return Blend(Tint(Cell),Tint(Mint),.12);
                case "#224D43":case "#1B463D":return Blend(Tint(Cell),Tint(Mint),.19);
                case "#377866":case "#4C9B85":return Blend(Tint(Panel),Tint(Mint),.67);
                case "#12382E":case "#123830":return AccentInk();
                case "#293341":case "#273240":case "#283740":return Light?"#F7F7F7":"#414141";
                case "#181D24":return Light?"#F7F7F7":"#313131";
                case "#232A33":return Tint(Line);
                case "#2B3440":case "#252E38":return Light?"#E6E6E6":"#404040";
                case "#3A4550":case "#526070":return Light?"#CACACA":"#555555";
                case "#394B5D":return Light?"#858585":"#9A9A9A";
                case Rose:return Light?"#A71418":"#FFB4AE";
                case "#3E2729":return Light?"#FFE7E6":"#492C2E";
                case "#794344":return Light?"#EDB1AD":"#815250";
                case "#533032":return Light?"#FFD8D7":"#5E393B";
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
            if(UseLegacySkin){LegacySurface();return;}
            if(UseMacSkin){ApplyMacSkin((FrameworkElement)Content,!Light);return;}
            Color tint=Swatch(Tint(Panel));
            if(mica && !SystemParameters.HighContrast)tint.A=24;
            var background=new SolidColorBrush(tint);
            // Only the backing tint fades. Controls and type retain full contrast.
            background.Opacity=SystemParameters.HighContrast?1:opacityPercent*.01;
            background.Freeze();surface.Background=background;
            surface.BorderBrush=B(pinned?"#4C9B85":"#3A4550");
            if(!testing && !AllowsTransparency && !mica)source.CompositionTarget.BackgroundColor=background.Color;
        }
        Brush Plate(string color,bool hot=false,bool edge=false) {
            if(UseLegacySkin)return LegacyPlate(color,hot,edge);
            if(color==Panel)return Brushes.Transparent;
            double alpha=SystemParameters.HighContrast?1:buttonOpacity*.01;
            if(mica && !SystemParameters.HighContrast && (color==Cell || color==Line))alpha*=.77;
            if(edge)alpha=.32+.68*alpha;
            if(hot)alpha=Math.Max(.9,alpha);
            var layer=new SolidColorBrush(Swatch(Tint(color))){Opacity=alpha};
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
        byte[] appearanceSnapshot;
        void LoadStyle() { LoadStyleFrom(PrefFile); }
        void LoadStyleFrom(string path) {
            appearanceReadBlocked=true;
            appearanceMissing=false;
            appearanceSnapshot=null;
            byte[] snapshot;
            string[] lines;
            try {
                // Parse the exact bytes checked before a later save or retry.
                snapshot=File.ReadAllBytes(path);
                var parsed=new System.Collections.Generic.List<string>();
                using(var reader=new StreamReader(new MemoryStream(snapshot))){
                    string line;
                    while((line=reader.ReadLine())!=null)parsed.Add(line);
                }
                lines=parsed.ToArray();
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

            appearanceSnapshot=snapshot;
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
        Border PreferenceCard(UIElement content,Thickness padding) {
            var card=SettingsCard(content);
            card.Padding=padding;
            // Keep the card and its controls in sync during live opacity changes.
            plateUpdates.Add(delegate {
                card.Background=Plate(Cell);
                card.BorderBrush=Plate(Line,false,true);
            });
            return card;
        }
        static Grid PreferenceCaption(string title,string detail) {
            var row=Columns(0,-1);
            row.Height=22;
            Place(row,0,Label(title,14,White,true));
            Place(row,1,Label(detail,12,Dim));
            return row;
        }
        partial void AddPreviewAppearance(StackPanel settings);
        void Appearance() {
            Group("Appearance");
            if(appearanceReadBlocked) {
                Paragraph("Saved appearance is unreadable or invalid. Changes are paused to protect your settings.",Rose);
                var retry=Command("Retry loading appearance",RetryAppearanceRead,true);
                AutomationProperties.SetAutomationId(retry,"retry-appearance");
                Single(retry);
                return;
            }
            var settings=new StackPanel();
            AddPreviewAppearance(settings);
            settings.Children.Add(PreferenceCaption("Accent color",styleIndex==SystemStyle?
                "System tone  "+Accent(SystemStyle):Themes[styleIndex,0]));
            var variants=Columns(0,0,0,0,0,0);
            variants.Margin=new Thickness(0,6,0,0);
            for(int i=0;i<Themes.GetLength(0);i++) {
                int n=i==0?SystemStyle:i-1;
                bool selected=n==styleIndex;
                var inner=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
                var dot=new Border{Width=28,Height=26,Background=Solid(Accent(n)),CornerRadius=new CornerRadius(5),
                    HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,3)};
                if(selected) {
                    var check=(TextBlock)Glyph("check","#123830",14);
                    if(SystemParameters.HighContrast) {
                        dot.Background=SystemColors.HighlightBrush;
                        check.Foreground=SystemColors.HighlightTextBrush;
                    }
                    dot.Child=check;
                }
                inner.Children.Add(dot);
                var name=Label(Themes[n,0],12,White,selected);
                name.HorizontalAlignment=HorizontalAlignment.Center;
                inner.Children.Add(name);
                var tile=ActionButton(inner,Themes[n,0]+" style"+(selected?", selected":""),()=>SelectStyle(n),
                    selected?"#16352F":Panel,selected?Mint:Panel,selected?"#1B463D":"#293341");
                AutomationProperties.SetAutomationId(tile,"accent-"+n);
                tile.Height=60;tile.Margin=new Thickness(i==0?0:2,0,i==5?0:2,0);Place(variants,i,tile);
            }
            settings.Children.Add(variants);
            settings.Children.Add(new Border{Height=1,Background=B(Line),Margin=new Thickness(0,10,0,9)});
            settings.Children.Add(PreferenceCaption("Opacity","Ctrl + wheel adjusts the panel"));
            for(int i=0;i<2;i++){
                bool button=i==1;
                var g=Columns(72,0,55,66);g.Height=39;
                string title=button?"Buttons":"Panel";
                Place(g,0,Label(title,14,White));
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
                AutomationProperties.SetName(reset,"Reset "+title.ToLowerInvariant()+" opacity");
                reset.Height=30;Place(g,3,reset);settings.Children.Add(g);
            }
            body.Children.Add(PreferenceCard(settings,new Thickness(14,10,14,8)));
            AddAppearanceRetry(SaveOpacity);
        }
        static Grid PreferenceDetail(string icon,string title,string detail,bool link) {
            var row=Columns(32,8,0,link?28:-1);
            Place(row,0,Glyph(icon,White,20));
            var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            copy.Children.Add(Label(title,14,White));
            var note=Label(detail,12,Dim);
            note.Margin=new Thickness(0,2,0,0);
            note.TextWrapping=TextWrapping.Wrap;
            note.TextTrimming=TextTrimming.None;
            copy.Children.Add(note);
            Place(row,2,copy);
            if(link)Place(row,3,Glyph("next",Dim,12));
            return row;
        }
        Button PreferenceCommand(string icon,string title,Action action) {
            var row=Columns(16,8,-1);
            row.HorizontalAlignment=HorizontalAlignment.Center;
            Place(row,0,Glyph(icon,White,16));
            Place(row,2,Label(title,14,White));
            var button=ActionButton(row,title,action);
            button.Height=38;
            return button;
        }
        void PreferenceRows(Button startupTile,Button keyTile,string voiceDetail) {
            Group("Quick Menu");
            var apps=ActionButton(PreferenceDetail("apps","My apps","Choose and reorder apps in Shortcuts",true),
                "My apps",AppSettingsPage);
            apps.Padding=new Thickness(8,5,10,5);
            var tabs=Tile("apps","Section bar",barHidden?"Off  ·  Show section tabs":"On  ·  Show section tabs",
                ()=>SetSectionBar(!barHidden),!barHidden);
            AutomationProperties.SetAutomationId(tabs,"section-bar");
            tabs.Tag=actionEditorToken;
            foreach(var row in new[]{startupTile,keyTile,tabs,apps}) {
                row.MinHeight=54;
                row.Margin=new Thickness(0,0,0,4);
                body.Children.Add(row);
            }
            string detail=String.IsNullOrWhiteSpace(voiceDetail)?"Your communications device stays unchanged.":
                "Voice chat stays on "+voiceDetail+" when you switch playback devices.";
            var voice=PreferenceCard(PreferenceDetail("headset","Voice chat",detail,false),new Thickness(8,7,12,7));
            voice.MinHeight=54;
            voice.Margin=new Thickness(0,0,0,12);
            body.Children.Add(voice);
            Pair(PreferenceCommand("activity","Check controls",Diagnostics),
                PreferenceCommand("power","Exit Quick Menu",()=>Application.Current.Shutdown()));
        }
        static readonly ControlTemplate sliderTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
              <Grid Background='Transparent' Height='34'>
                <Border x:Name='Focus' BorderThickness='2' BorderBrush='{TemplateBinding Foreground}' Visibility='Collapsed' CornerRadius='4'/>
                <Border x:Name='Glow' Background='{TemplateBinding Background}' Height='4' CornerRadius='3' Margin='10,0'/>
                <Track Name='PART_Track' Height='32' VerticalAlignment='Center' Orientation='Horizontal'>
                  <Track.DecreaseRepeatButton>
                    <RepeatButton Focusable='False' Command='Slider.DecreaseLarge' Background='{TemplateBinding Foreground}'>
                      <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'>
                        <Border CornerRadius='3' Height='4' Background='{TemplateBinding Background}' Margin='10,0,-10,0'/>
                      </Grid></ControlTemplate></RepeatButton.Template>
                    </RepeatButton>
                  </Track.DecreaseRepeatButton>
                  <Track.Thumb><Thumb Width='20' Height='30' Background='{TemplateBinding Foreground}' BorderBrush='{TemplateBinding BorderBrush}'>
                    <Thumb.Template><ControlTemplate TargetType='Thumb'><Grid Background='Transparent'><Ellipse Width='20' Height='20' Fill='{TemplateBinding BorderBrush}' Stroke='#38000000' StrokeThickness='1'/>
                      <Ellipse x:Name='Core' Width='10' Height='10' Fill='{TemplateBinding Background}'/></Grid></ControlTemplate></Thumb.Template>
                  </Thumb></Track.Thumb>
                  <Track.IncreaseRepeatButton><RepeatButton Focusable='False' Command='Slider.IncreaseLarge'>
                    <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
                  </RepeatButton></Track.IncreaseRepeatButton>
                </Track>
              </Grid>
              <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Focus' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate>");
        static Slider TrackSlider(string name,int min,int value,int step) {
            var slider=new DirectSlider {Template=UseLegacySkin?legacySliderTemplate:sliderTemplate,Minimum=min,Maximum=100,TickFrequency=step,SmallChange=step,LargeChange=10,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=false,Value=value,Height=34,VerticalAlignment=VerticalAlignment.Center,
                Background=B("#394B5D"),BorderBrush=B(Light?"#FFFFFF":"#494949"),Foreground=B(Mint),Cursor=Cursors.Arrow};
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
