using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public sealed class LiveWindow : Window {
    static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string[] pages={"System","Volume mixer","Preferences","Performance","My apps","Pinned metrics","Pinned apps","Quit prompt","Audio output","Shortcuts","Quick actions","System only"};
    static readonly int[] categories={0,10,3,9};
    static int[] DefaultData(){
        var values=new[]{-1,100,100,1,1,1,0,0,0,0,0,72,0,0,0,38,0,86,0,64,0,22,0,30,1};
        // Extra slots for preview-only timer controls and battery samples.
        Array.Resize(ref values,40);
        return values;
    }
    readonly DispatcherTimer watch=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(280)};
    readonly Stopwatch settled=new Stopwatch();
    readonly Border slot=new Border {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top};
    readonly Viewbox fit=new Viewbox {Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(12)};
    readonly TextBlock message=Text("",12), status=Text("Loading",12);
    readonly Button select;
    readonly ContextMenu list,themes;
    readonly Border lamp=new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,7,0)};
    readonly Button theme=Tool("System \u25BE","Theme (L toggles light or dark, Shift+L follows Windows)");
    readonly Button previous=Tool("Before","Compare the last two revisions (B)");
    readonly Button pick=Tool("Pick","Select a control to name it in chat (I)");
    readonly Button reset=Tool("\uE72C","Reset sample data and go home (R)",true);
    readonly Border canvas=new Border();
    readonly Grid stage=new Grid();
    readonly Border marker=new Border{BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(5),
        IsHitTestVisible=false,Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
    string observed,applied;
    Assembly latest,prior;
    object surface;
    int[] data=DefaultData();
    int page,revision,lastPrimary,themeTicks;
    bool? themeOverride,statusOK;
    int? systemAccent;
    bool light,showBefore,inspecting,loading,closing,sourceReady,mica,highContrast,allowBackdrop;
    string error;
    static SolidColorBrush Paint(string value){return (SolidColorBrush)new BrushConverter().ConvertFromString(value);}
    static TextBlock Text(string value,int size){
        return new TextBlock{Text=value,FontSize=size,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static readonly ControlTemplate toolStyle=(ControlTemplate)XamlReader.Parse(@"
        <ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
           <Border x:Name='Box' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4' Padding='{TemplateBinding Padding}'>
             <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
           </Border>
           <ControlTemplate.Triggers>
             <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource ToolHover}'/></Trigger>
             <Trigger Property='IsPressed' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource ToolPressed}'/></Trigger>
             <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Box' Property='Opacity' Value='0.4'/></Trigger>
           </ControlTemplate.Triggers>
        </ControlTemplate>");
    static readonly ControlTemplate menuChoice=(ControlTemplate)XamlReader.Parse(@"
        <ControlTemplate TargetType='MenuItem' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
          <Border x:Name='Row' Background='Transparent' CornerRadius='4' Padding='8,0'>
            <DockPanel VerticalAlignment='Center'>
              <TextBlock x:Name='Check' Width='22' Text='&#xE73E;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='12' Visibility='Hidden' VerticalAlignment='Center'/>
              <TextBlock DockPanel.Dock='Right' Margin='12,0,0,0' Text='{TemplateBinding InputGestureText}' FontSize='12' VerticalAlignment='Center'/>
              <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
            </DockPanel>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'><Setter TargetName='Check' Property='Visibility' Value='Visible'/></Trigger>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Row' Property='Background' Value='#33808080'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>");
    static Button Tool(object value,string description,bool icon=false) {
        var b=new Button{Content=value,ToolTip=icon?description:null,Template=toolStyle,
            Padding=new Thickness(icon?9:12,0,icon?9:12,0),Height=32,FontSize=icon?15:13,Margin=new Thickness(3,0,3,0)};
        if(icon)b.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        AutomationProperties.SetName(b,description);return b;
    }
    static StackPanel Strip(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    LiveWindow(){
        Title="QuickMenu   /   Settings preview";
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        MinWidth=540; MinHeight=410;Width=572;Height=Math.Min(680,SystemParameters.WorkArea.Height-20);
        var layout=new DockPanel{Background=Brushes.Transparent};Content=layout;
        var tools=new DockPanel{Height=52,Margin=new Thickness(12,0,12,0)};DockPanel.SetDock(tools,Dock.Top);layout.Children.Add(tools);
        var nav=Strip();nav.Children.Add(Text("Screens",13));
        var chevron=Text("\uE70D",11);chevron.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        chevron.Margin=new Thickness(14,1,0,0);nav.Children.Add(chevron);
        select=Tool(nav,"Screens");list=new ContextMenu{Placement=PlacementMode.Bottom,PlacementTarget=select,FontSize=14};
        foreach(int index in new[]{1,8,2,4,5,6,7,-1,0,10,3,9}){
            if(index<0){list.Items.Add(new Separator());continue;}
            int n=index;var item=new MenuItem {Header=pages[n],Height=32,MinWidth=178,InputGestureText=n<9?(n+1).ToString():""};
            item.Click+=delegate{AddCategory(n);};list.Opened+=delegate{item.IsChecked=n==page;};list.Items.Add(item);
        }
        select.Click+=delegate{list.IsOpen=true;};DockPanel.SetDock(select,Dock.Left);tools.Children.Add(select);
        var buttons=Strip();DockPanel.SetDock(buttons,Dock.Right);
        foreach(var b in new[]{theme,previous,pick,reset})buttons.Children.Add(b);
        tools.Children.Add(buttons);tools.Children.Add(new Grid());
        themes=new ContextMenu{Placement=PlacementMode.Bottom,PlacementTarget=theme,FontSize=14};
        foreach(bool? choice in new bool?[]{null,true,false}){
            bool? mode=choice;
            var option=new MenuItem{Header=ThemeLabel(mode),Height=32,MinWidth=154,InputGestureText=mode.HasValue?"":"Shift+L"};
            option.Click+=delegate{SetTheme(mode);};
            themes.Opened+=delegate{option.IsChecked=themeOverride==mode;};
            themes.Items.Add(option);
        }
        theme.Click+=delegate{themes.IsOpen=true;};previous.Click+=delegate{Compare();};
        previous.IsEnabled=false;pick.Click+=delegate{Inspect(!inspecting);};reset.Click+=delegate{ResetView();};
        var footer=new DockPanel{Height=38,Margin=new Thickness(16,0,16,0)};DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
        var live=Strip();live.Children.Add(lamp);live.Children.Add(status);DockPanel.SetDock(live,Dock.Right);
        footer.Children.Add(live);message.Margin=new Thickness(0,0,16,0);footer.Children.Add(message);
        canvas.Background=Brushes.Transparent;canvas.BorderThickness=new Thickness(0,1,0,1);
        canvas.Child=stage;stage.Children.Add(fit);stage.Children.Add(marker);fit.Child=slot;layout.Children.Add(canvas);
        stage.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){if(inspecting)Mark(e.OriginalSource as DependencyObject,false);};
        stage.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){
            if(!inspecting)return;e.Handled=true;Mark(e.OriginalSource as DependencyObject,true);
        };
        stage.MouseLeave+=delegate{if(inspecting)marker.Visibility=Visibility.Collapsed;};
        stage.SizeChanged+=delegate{marker.Visibility=Visibility.Collapsed;FitPanel();};
        slot.SizeChanged+=delegate{FitPanel();};
        PreviewKeyDown+=OnKey;
        SourceInitialized+=delegate{sourceReady=true;ApplyHostTheme();};
        Loaded+=delegate{SetStatus("Building");Note("Loading the Windows controls…");observe();watch.Start();};
        RefreshTheme();
        watch.Tick+=delegate{
            if(Mouse.Captured!=null || loading || closing)return;
            if(++themeTicks>=4){themeTicks=0;RefreshTheme();}
            observe();
        };
        Closed+=delegate{closing=true;watch.Stop();Release();};
    }
    void Note(string hint){message.Text=hint;}
    void Hint(){Note(inspecting?"Click a control to identify it.":"Sample data     /     Pick a control or try a setting");}
    void Inspect(bool yes){
        inspecting=yes;pick.Background=yes?(highContrast?SystemColors.HighlightBrush:Paint(light?"#D9D9D9":"#535353")):theme.Background;
        pick.Foreground=yes && highContrast?SystemColors.HighlightTextBrush:theme.Foreground;
        marker.Visibility=Visibility.Collapsed;stage.Cursor=yes?Cursors.Cross:null;Hint();
    }
    void Mark(DependencyObject node,bool select){
        var el=node as FrameworkElement;
        var text=el as TextBlock;
        while(el!=null && !(el is Button) && !(el is Slider) && el!=slot)el=VisualTreeHelper.GetParent(el) as FrameworkElement;
        if(el==slot || el==null)el=text;
        if(el==null)return;
        string label=AutomationProperties.GetName(el);
        if(String.IsNullOrWhiteSpace(label) && text!=null)label=text.Text;
        if(String.IsNullOrWhiteSpace(label))return;
        label=label.Split('\n')[0];
        if(select)Inspect(false);
        Rect r=el.TransformToAncestor(stage).TransformBounds(new Rect(el.RenderSize));
        marker.Margin=new Thickness(r.Left-2,r.Top-2,0,0);marker.Width=r.Width+4;marker.Height=r.Height+4;
        marker.Visibility=Visibility.Visible;
        Note(pages[page]+"  /  "+label+"   ·   "+Math.Round(el.ActualWidth)+" × "+Math.Round(el.ActualHeight));
    }
    // Grow for added sections when space permits. The menu's own ScrollViewer
    // handles overflow, keeping normal text and target sizes on smaller screens.
    bool fitting;
    double previousContentHeight;
    void FitPanel(){
        if(fitting || closing || surface==null || stage.ActualHeight<=0 || slot.Child==null)return;
        var method=surface.GetType().GetMethod("LimitHeight");
        if(method==null)return;
        fitting=true;
        try{
            double room=Math.Max(140,Math.Floor(stage.ActualHeight-fit.Margin.Top-fit.Margin.Bottom));
            double content=(double)method.Invoke(surface,new object[]{room});
            var work=SystemParameters.WorkArea;
            if(content>previousContentHeight+1 && content>room+1 && content>640 &&
               WindowState==WindowState.Normal && Left>=work.Left && Left<work.Right && Top>=work.Top && Top<work.Bottom){
                double height=Math.Min(work.Height-20,Math.Ceiling(ActualHeight+content-room)+2);
                if(height>ActualHeight+1){
                    Top=Math.Max(work.Top+10,Math.Min(Top,work.Bottom-10-height));
                    Height=height;
                }
            }
            previousContentHeight=content;
        }finally{fitting=false;}
    }
    int ParentScreen(){
        if(data[8]>0 && (page==1 || page==8 || page==4 || page==5 || page==6 || page==2)){
            int first=data[8]%10-1;
            if(first>=0 && first<categories.Length)return categories[first];
        }
        if(page==2)return lastPrimary;
        if(page==4 || page==7)return 9;
        if(page==5 || page==6)return 9;
        if(page==1 || page==8)return 0;
        return page;
    }
    static int TabId(DependencyObject item){
        if(item==null)return -1;
        string name=AutomationProperties.GetName(item);
        foreach(int id in categories){
            string label=pages[id]+" tab";
            if(name==label || name==label+", selected")return id;
        }
        return -1;
    }
    static Button FindButton(DependencyObject node,Func<Button,bool> match){
        if(node==null)return null;
        if(node is Button && match((Button)node))return (Button)node;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
            var found=FindButton(VisualTreeHelper.GetChild(node,i),match);
            if(found!=null)return found;
        }
        return null;
    }
    void FocusTab(int category){
        var view=slot.Child;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
            if(closing || slot.Child!=view)return;
            var tab=FindButton(view,b=>TabId(b)==category);
            if(tab!=null && tab.IsVisible && tab.IsEnabled)tab.Focus();
        }));
    }
    void OnKey(object s,KeyEventArgs e) {
        if(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)return;
        var mods=Keyboard.Modifiers;
        bool cycle=e.Key==Key.Tab && (mods==ModifierKeys.Control || mods==(ModifierKeys.Control|ModifierKeys.Shift));
        int focused=TabId(Keyboard.FocusedElement as DependencyObject);
        bool arrow=focused>=0 && mods==ModifierKeys.None && (e.Key==Key.Left || e.Key==Key.Right);
        if(cycle || arrow){
            e.Handled=true;if(e.IsRepeat)return;
            int index=Array.IndexOf(categories,focused>=0?focused:ParentScreen());
            int step=(mods&ModifierKeys.Shift)!=0 || e.Key==Key.Left?-1:1;
            int id=categories[(index+step+categories.Length)%categories.Length];
            if(Array.IndexOf(categories,page)<0)Navigate(ParentScreen());
            FocusTab(id);return;
        }
        if(e.Key==Key.L && mods==ModifierKeys.Shift){e.Handled=true;if(!e.IsRepeat)SetTheme(null);return;}
        if(mods!=ModifierKeys.None || e.IsRepeat)return;
        if((e.Key==Key.Escape || e.Key==Key.Back) && !inspecting && surface!=null){
            var cancel=surface.GetType().GetMethod("CancelPicker");
            if(cancel!=null && (bool)cancel.Invoke(surface,null)){e.Handled=true;return;}
        }
        if(e.Key>=Key.D1 && e.Key<=Key.D9)AddCategory((int)e.Key-(int)Key.D1);
        else if(e.Key==Key.L)ToggleLight();
        else if(e.Key==Key.B)Compare();
        else if(e.Key==Key.I)Inspect(!inspecting);
        else if(e.Key==Key.R)ResetView();
        else if(e.Key==Key.P){
            var pin=FindButton(slot.Child,b=>{
                string label=AutomationProperties.GetName(b);
                return label=="Pin menu (P)" || label=="Unpin menu (P)";
            });
            if(pin!=null && pin.IsEnabled && pin.IsVisible)pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        else if(e.Key==Key.Escape || e.Key==Key.Back){if(inspecting)Inspect(false);else {int parent=ParentScreen();Navigate(parent);FocusTab(parent);}}
        else if(e.Key==Key.V)Navigate(page==1?0:1);
        else if(e.Key==Key.T)AddCategory(3);
        else if(e.Key==Key.F5){applied=null;settled.Restart();}
        else return;
        e.Handled=true;
    }
    void ResetView(){Release();data=DefaultData();showBefore=false;Navigate(0);}
    string OriginalPath {get{return Path.Combine(root,"preview",light?"Dashboard-Light.png":"Dashboard-Dark.png");}}
    void ApplyHostTheme(){
        highContrast=SystemParameters.HighContrast;
        allowBackdrop=QuickMenu.NativeBackdrop.Enabled;
        mica=sourceReady && QuickMenu.NativeBackdrop.Apply(this,light);
        if(!mica)Background=highContrast?SystemColors.WindowBrush:Paint(light?"#F3F3F3":"#202020");
        var ink=highContrast?SystemColors.WindowTextBrush:Paint(light?"#1A1A1A":"#FAFAFA");
        var edge=highContrast?ink:Paint(light?"#23000000":"#28FFFFFF");
        var fill=highContrast?SystemColors.WindowBrush:Paint(light?"#B3FFFFFF":"#16FFFFFF");
        Resources["ToolHover"]=highContrast?fill:Paint(light?"#75FFFFFF":"#26FFFFFF");
        Resources["ToolPressed"]=highContrast?fill:Paint(light?"#11000000":"#10FFFFFF");
        Foreground=ink;status.Foreground=ink;
        message.Foreground=highContrast?ink:Paint(light?"#505050":"#D0D0D0");
        marker.BorderBrush=ink;canvas.BorderBrush=edge;
        foreach(var b in new[]{select,theme,previous,pick,reset}){
            b.Foreground=ink;b.Background=fill;b.BorderBrush=edge;
        }
        foreach(var menu in new[]{list,themes}){
            menu.Background=highContrast?SystemColors.WindowBrush:Paint(light?"#FAFAFA":"#2C2C2C");
            menu.Foreground=ink;menu.BorderBrush=edge;
            foreach(var item in menu.Items.OfType<MenuItem>()){
                item.Foreground=ink;item.Template=menuChoice;
            }
        }
        SetStatus(status.Text,statusOK);
    }
    static string ThemeLabel(bool? mode){return !mode.HasValue?"System":mode.Value?"Light":"Dark";}
    void ToggleLight(){SetTheme(!light);}
    void SetTheme(bool? mode){
        themeOverride=mode;
        theme.Content=ThemeLabel(mode)+" \u25BE";
        RefreshTheme();
    }
    static int? WindowsValue(string key,string value){
        try{return Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\"+key,value,null) as int?;}
        catch{return null;}
    }
    void RefreshTheme(){
        bool next=themeOverride ?? ((WindowsValue(@"Themes\Personalize","AppsUseLightTheme") ?? 1)!=0);
        // The preview starts at -1 and stores Palette.SystemStyle (5) once selected.
        bool useAccent=data[0]<0 || data[0]==5;
        int? accent=useAccent?WindowsValue(@"Explorer\Accent","AccentColorMenu"):systemAccent;
        bool changed=next!=light;
        bool hostChanged=changed || highContrast!=SystemParameters.HighContrast || allowBackdrop!=QuickMenu.NativeBackdrop.Enabled || !Resources.Contains("ToolHover");
        if(!hostChanged && accent==systemAccent)return;
        light=next;systemAccent=accent;
        if(hostChanged)ApplyHostTheme();
        if(latest==null)return;
        if(showBefore && prior==null){if(changed)ShowOriginal();return;}
        Navigate(page);
    }
    void ShowOriginal(){
        if(!File.Exists(OriginalPath)){showBefore=false;Navigate(page);return;}
        var bitmap=new BitmapImage();
        bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.UriSource=new Uri(OriginalPath,UriKind.Absolute);bitmap.EndInit();bitmap.Freeze();
        var original=new Image{Source=bitmap,Width=bitmap.PixelWidth,Height=bitmap.PixelHeight};
        AutomationProperties.SetName(original,"Original Quick Menu dashboard");
        Release();slot.MinHeight=0;slot.Child=original;Inspect(false);pick.IsEnabled=false;
        previous.Content="Latest";

        SetStatus("Original");
        Note("Original layout   /   Select Latest to try the tabs");
    }
    void Compare(){
        if(latest==null)return;
        showBefore=!showBefore;
        if(showBefore && prior==null)ShowOriginal();else Navigate(page);
    }
    void AddCategory(int to){
        if(Array.IndexOf(categories,to)<0){Navigate(to);return;}
        if(Array.IndexOf(categories,page)<0)Navigate(ParentScreen());
        var button=FindButton(slot.Child,b=>TabId(b)==to);
        if(button!=null && AutomationProperties.GetItemStatus(button)!="Open")button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    void Navigate(int to){
        if(latest==null)return;
        if(to==-1)to=ParentScreen();
        if(to<0 || to>=pages.Length)return;
        if(prior==null)showBefore=false;
        try{Render(showBefore && prior!=null?prior:latest,to);UpdateStatus();}
        catch(Exception ex){ShowError(ex);}
    }
    void SetStatus(string value,bool? ok=null){
        statusOK=ok;status.Text=value;
        lamp.Background=highContrast?SystemColors.WindowTextBrush:
            Paint(ok==true?(light?"#417255":"#9AC6AB"):ok==false?(light?"#A03432":"#F3ABA6"):(light?"#846229":"#D9BC8B"));
    }
    void UpdateStatus(){
        if(error!=null){SetStatus("Edit error",false);Note(error);return;}
        SetStatus(showBefore?"Before   "+(revision-1):"Live   "+revision,showBefore?(bool?)null:true);
    }
    void Release(){
        if(surface==null)return;
        slot.Child=null;
        ((IDisposable)surface).Dispose();surface=null;
    }
    void Render(Assembly app,int to){
        bool restoreTab=InputManager.Current.MostRecentInputDevice is KeyboardDevice && TabId(Keyboard.FocusedElement as DependencyObject)>=0;
        if(surface!=null)surface.GetType().GetMethod("Remember").Invoke(surface,null);
        var next=Activator.CreateInstance(app.GetType("QuickMenu.Surface",true));
        var copy=(int[])data.Clone();
        try{
            var setMica=next.GetType().GetMethod("SetMica",new[]{typeof(bool)});
            if(setMica!=null)setMica.Invoke(next,new object[]{mica});
            var view=(FrameworkElement)next.GetType().GetMethod("Make").Invoke(next,new object[]{to,light,copy,
                new Action<int>(p=>Dispatcher.BeginInvoke(new Action(()=>Navigate(p)))),new Action<string>(Note)});
            view.VerticalAlignment=VerticalAlignment.Top;
            view.Measure(new Size(view.Width,Double.PositiveInfinity));
            view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();
            if(view.ActualWidth<1 || view.ActualHeight<1)throw new InvalidOperationException("Empty view");
            Release();
            bool primary=Array.IndexOf(categories,to)>=0;
            if(primary)lastPrimary=to;
            surface=next;slot.Child=view;data=copy;page=to;pick.IsEnabled=true;
            FitPanel();
            previous.Content=showBefore?"Latest":"Before";

            Inspect(false);
            if(restoreTab && primary)FocusTab(to);
        }catch{((IDisposable)next).Dispose();throw;}
    }
    void ShowError(Exception e){
        error=e.GetBaseException().Message;UpdateStatus();
    }
    void observe(){
        if(loading || closing)return;
        try {
            string stamp=LiveCompilerStamp();
            if(stamp!=observed){observed=stamp;settled.Restart();if(latest!=null)SetStatus("Updating");return;}
            if(stamp!=applied && settled.ElapsedMilliseconds>=235)Compile(stamp);
        }catch(Exception e){ShowError(e);}
    }
    static string LiveCompilerStamp(){
        var inputs=Directory.GetFiles(Path.Combine(root,"source"),"*.cs").Concat(new[]{Path.Combine(root,"preview","Fixtures.cs"),Path.Combine(root,"preview","Surface.cs")});
        return String.Join("|",inputs.OrderBy(f=>f).Select(f=>Path.GetFileName(f)+File.GetLastWriteTimeUtc(f).Ticks));
    }
    async void Compile(string stamp){
        loading=true;applied=stamp;
        try {
            var assembled=await Task.Run(()=>LiveCompiler.Compile(root));
            if(closing || LiveCompilerStamp()!=stamp)return;
            if(Mouse.Captured!=null){applied=null;return;}
            showBefore=false;Render(assembled,page);prior=latest;latest=assembled;
            previous.IsEnabled=prior!=null || File.Exists(OriginalPath);revision++;error=null;UpdateStatus();
            Title="QuickMenu   /   Settings preview   "+revision;
        }catch(Exception ex){ShowError(ex);}
        finally{loading=false;}
    }
    [STAThread] public static int Main(string[] args){
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        var window=new LiveWindow();app.MainWindow=window;
        app.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e){
            e.Handled=true;window.ShowError(e.Exception);
        };
        return app.Run(window);
    }
}
