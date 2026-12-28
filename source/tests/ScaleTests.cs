using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QuickMenu;

internal static class ScaleTests {
    internal static int Cases;
    [STAThread] public static int Main() {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        try {
            var main=new Palette(true);
            try {
                main.CheckScaleLayouts();
                foreach(var mode in new[]{Compact.Apps,Compact.Metrics}){
                    var mini=new Palette(true,mode,main);
                    try {mini.CheckScaleLayouts();} finally {mini.Quit();}
                }
            }finally {main.Quit();}
            Console.WriteLine("Passed "+Cases+" simulated scale and viewport cases. No system DPI changes.");
            return 0;
        } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally {app.Shutdown();}
    }
}
namespace QuickMenu {
    internal partial class Palette {
        static IEnumerable<Control> ScaleControls(DependencyObject root) {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var node=VisualTreeHelper.GetChild(root,i);
                var element=node as FrameworkElement;
                if(element!=null && element.Visibility!=Visibility.Visible)continue;
                if(node is Button || node is Slider)yield return (Control)node;
                else foreach(var child in ScaleControls(node))yield return child;
            }
        }
        internal void CheckScaleLayouts(){
            if(!testing)throw new InvalidOperationException();
            example=true;
            recent=new Sample{Load=new[]{45.0,92.0,100.0},RamTotal=32000000000,RamUsed=24000000000};
            recent.Row("ChatGPT").Share=new[]{8.0,12.6,0};
            if(compact!=Compact.Full){
                Home();CheckScalePage("Pinned "+compact);return;
            }
            foreach(Category tab in new[]{Category.System,Category.QuickActions,Category.Performance,Category.Shortcuts}){
                category=tab;if(tab==Category.System)sections.Add(Category.QuickActions);Home();CheckScalePage(tab.ToString());
                if(tab==Category.System){
                    ToggleCaptureOptions();
                    if(!showCaptureOptions)throw new Exception("Screenshot options did not expand");
                    CheckScalePage("System with screenshot options");
                    ToggleCaptureOptions();
                    if(showCaptureOptions)throw new Exception("Screenshot options did not collapse");
                    ToggleInlineMixer();CheckScalePage("System with inline volume mixer",true);
                    ToggleInlineMixer();
                    if(!PromoteAction(PanelKind.Display))throw new Exception("Could not promote Display");
                    TogglePicker(PanelKind.Sound);CheckScalePage("Display with compact Sound");
                    if(!PromoteAction(PanelKind.Sound))throw new Exception("Could not restore Sound");
                }
            }
            category=Category.System;sections.Add(Category.QuickActions);Home();CheckScalePage("Footer preferences");
            ChangeSection(Category.Shortcuts,true);CheckScalePage("System + Shortcuts");
            ChangeSection(Category.Performance,true);CheckScalePage("System + Shortcuts + Performance");
            category=Category.Shortcuts;Home();ChangeSection(Category.System,true);CheckScalePage("Shortcuts + System");
            category=Category.System;
            Settings();CheckScalePage("Preferences");
            MixerPage();CheckScalePage("Mixer");
        }
        static bool HasOutputLabel(DependencyObject root,string name) {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var child=VisualTreeHelper.GetChild(root,i);
                var element=child as FrameworkElement;
                if(element!=null && element.Visibility!=Visibility.Visible)continue;
                var text=child as TextBlock;
                if(text!=null && text.Text==name && text.ActualWidth>0 && text.ActualHeight>0)return true;
                if(HasOutputLabel(child,name))return true;
            }
            return false;
        }
        void CheckCategoryGeometry(Control[] controls,Action<bool,string> require,bool expectInline) {
            require(categoryButtons.Length==4 && categoryButtons.All(b=>controls.Contains(b)),"missing category tabs");
            double right=0,bottom=0;
            foreach(var tab in categoryButtons){
                var p=tab.TranslatePoint(new Point(),body);
                require(p.X>=right,"overlapping category tabs");
                right=p.X+tab.ActualWidth;
                bottom=Math.Max(bottom,p.Y+tab.ActualHeight);
            }
            if(!HasSection(Category.System) || !HasSection(Category.QuickActions))return;
            // Promoting Display trades its shortcut for Sound. Mixer belongs solely to the volume row.
            var actions=new[]{slots[0]==PanelKind.Display?PanelKind.Sound:PanelKind.Display,
                PanelKind.Mic,PanelKind.Screenshot};
            require(shortcuts.Count==actions.Length && actions.All(k=>shortcuts.ContainsKey(k) && controls.Contains(shortcuts[k])) &&
                shortcutButtons.ContainsKey(Destination.Tasks) && controls.Contains(shortcutButtons[Destination.Tasks]),
                "expected three pickers and Task Manager");
            right=0;
            double actionTop=-1,rowEnd=0,firstLeft=0;
            int index=0;
            foreach(var action in actions.Select(k=>shortcuts[k]).Concat(new[]{shortcutButtons[Destination.Tasks]}).OrderBy(b=>b.TranslatePoint(new Point(),body).Y)
                .ThenBy(b=>b.TranslatePoint(new Point(),body).X)){
                var p=action.TranslatePoint(new Point(),body);
                if(index%4==0){
                    require(p.Y>=rowEnd,"wrapped row overlaps the preceding quick actions");
                    if(index==0)firstLeft=p.X;
                    else require(Math.Abs(firstLeft-p.X)<=1,"wrapped row must align with the first column");
                    actionTop=p.Y;right=0;
                }
                require(p.X>=right && Math.Abs(p.Y-actionTop)<=1,"quick actions must align four per row without overlap");
                right=p.X+action.ActualWidth;rowEnd=Math.Max(rowEnd,p.Y+action.ActualHeight);index++;
            }
            double outputsBottom=0;
            right=0;
            foreach(string name in new[]{"Speakers","Headphones"}){
                var matches=controls.OfType<Button>().Where(button=>
                    System.Windows.Automation.AutomationProperties.GetName(button).StartsWith(name+",",StringComparison.Ordinal)).ToArray();
                require(matches.Length==1,"expected one "+name+" output button");
                var b=matches[0];
                require(HasOutputLabel(b,name),"missing visible "+name+" label");
                require(b.ActualWidth>=2.5*b.ActualHeight,name+" must be at least 2.5:1, got "+b.ActualWidth+"x"+b.ActualHeight+" DIP");
                var p=b.TranslatePoint(new Point(),body);
                require(p.Y>=bottom && p.X>=right,name+" overlaps tabs or another shortcut");
                right=p.X+b.ActualWidth;
                outputsBottom=Math.Max(outputsBottom,p.Y+b.ActualHeight);
            }
            require(faders.ContainsKey("@"),"missing master volume");
            require(expectInline?faders.Count>1:faders.Count==1,"unexpected number of mixer faders");
            var volume=faders["@"];
            require(controls.Contains(volume.Mute) && controls.Contains(volume.Slider),"missing master volume controls");
            require(volume.Slider.ActualWidth>=200,"master slider narrower than 200 DIP");
            var mixers=controls.OfType<Button>().Where(b=>System.Windows.Automation.AutomationProperties.GetName(b)
                .StartsWith("Open volume mixer,",StringComparison.Ordinal)).ToArray();
            require(mixers.Length==1 && mixers[0].IsEnabled,"expected one usable volume mixer button");
            var mixer=mixers[0];
            right=0;
            double sliderCenter=volume.Slider.TranslatePoint(new Point(0,volume.Slider.ActualHeight/2),body).Y;
            foreach(var part in new FrameworkElement[]{volume.Mute,volume.Slider,volume.Percent,mixer}){
                var area=new Rect(part.TranslatePoint(new Point(),body),part.RenderSize);
                require(area.Width>0 && area.Height>0 && area.Top>=outputsBottom,"volume must sit below both audio outputs");
                require(area.Left>=right && area.Right<=body.ActualWidth+1,"volume controls overlap or extend outside the row");
                require(area.Top<=sliderCenter && area.Bottom>=sliderCenter,"volume controls must share one row");
                if(part==volume.Mute || part==mixer){
                    double size=part==volume.Mute?30:28;
                    require(Math.Abs(area.Width-size)<0.1 && Math.Abs(area.Height-size)<0.1,"Expected 30 DIP Mute and 28 DIP Mixer");
                    require(Math.Abs(area.Top+area.Height/2-sliderCenter)<=1,"Mute and Mixer must align with the master slider");
                }
                right=area.Right;
            }
            if(showCaptureOptions)require(destinations.All(b=>controls.Contains(b)),"missing screenshot destinations");
        }
        void CheckScalePage(string page,bool expectInline=false) {
            // Exercise the real WPF tree offscreen. Simulate viewport and raster
            // resolution, without assuming a physical monitor or moving a window.
            bool system=home && compact==Compact.Full && category==Category.System && HasSection(Category.QuickActions) && sections.Count==2;
            int scrollCases=0,fullCases=0;
            foreach(int h in new[]{768,1080})foreach(int percent in new[]{100,125,150,175,200}){
                int w=h==768?1366:1920;
                double scale=percent/100.0;
                int available=h-(int)Math.Ceiling(48*scale); // Visible taskbar
                string label=page+" "+w+"x"+h+" at "+percent+"%";
                Action<bool,string> require=(ok,why)=>{if(!ok)throw new Exception(label+" - "+why);};
                // Mirror Finish's 10px safe edges and vertical padding + borders.
                Width=Math.Min(PreferredWidth,Math.Floor((w-20)/scale));
                viewport.MaxHeight=Math.Floor((available-20)/scale)-VerticalInsets;
                var root=(FrameworkElement)Content;
                root.Width=Width;
                Action layout=delegate{
                    root.InvalidateMeasure();
                    root.Measure(new Size(Width,double.PositiveInfinity));
                    root.Arrange(new Rect(0,0,Width,root.DesiredSize.Height));
                    root.UpdateLayout();
                    Dispatcher.Invoke(DispatcherPriority.ContextIdle,new Action(delegate{}));
                    root.UpdateLayout();
                };
                viewport.ScrollToTop();layout();
                int px=(int)Math.Ceiling(Width*scale),py=(int)Math.Ceiling(root.ActualHeight*scale);
                require(px<=w-20 && py<=available-20 && py>0,"flyout outside available work area");
                double clipped=Math.Max(0,body.ActualHeight-viewport.ViewportHeight);
                bool overflow=clipped>.01;
                require((viewport.ScrollableHeight>.01)==overflow && Math.Abs(viewport.ScrollableHeight-clipped)<.01,
                    "vertical range "+viewport.ScrollableHeight+" does not match "+clipped+" clipped DIP");
                require(viewport.ScrollableWidth==0,"horizontal overflow");
                var controls=ScaleControls(body).ToArray();
                require(controls.Length>=5,"missing page controls");
                if(home && compact==Compact.Full)CheckCategoryGeometry(controls,require,expectInline);
                if(system){
                    bool scrollbar=viewport.ComputedVerticalScrollBarVisibility==Visibility.Visible;
                    require(scrollbar==overflow,"unexpected System scrollbar visibility");
                    if(scrollbar)scrollCases++;else fullCases++;
                }
                foreach(var c in controls) {
                    var pt=c.TranslatePoint(new Point(),body);
                    require(c.ActualWidth>0 && c.ActualHeight>0 && pt.X>=-1 &&
                        pt.X+c.ActualWidth<=body.ActualWidth+1 && pt.Y+c.ActualHeight<=body.ActualHeight+1,
                        "control clipped in page: "+System.Windows.Automation.AutomationProperties.GetName(c));
                }
                foreach(bool end in new[]{false,true}) {
                    if(end)viewport.ScrollToEnd();else viewport.ScrollToTop();
                    layout();
                    var control=end?controls.Last():controls.First();
                    var last=end?(FrameworkElement)body.Children[body.Children.Count-1]:control;
                    foreach(var target in new FrameworkElement[]{control,last}){
                        var pos=target.TranslatePoint(new Point(),viewport);
                        require(pos.Y>=-1 && pos.Y+target.ActualHeight<=viewport.ActualHeight+1,
                            end?"last control or footer unreachable":"first control unreachable");
                    }
                    // Confirm actual raster content at the specified target DPI.
                    var bitmap=new RenderTargetBitmap(px,py,96*scale,96*scale,PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var pixels=new byte[px*4];
                    bitmap.CopyPixels(new Int32Rect(0,py/2,px,1),pixels,px*4,0);
                    require(pixels[4*3+3]>0 && pixels[(px-4)*4+3]>0,"incomplete horizontal raster");
                    bitmap.CopyPixels(new Int32Rect(0,py-3,px,1),pixels,px*4,0);
                    require(pixels[(px/2)*4+3]>0,"incomplete bottom raster");
                }
                ScaleTests.Cases++;
                Console.WriteLine("PASS simulated "+label+" -> "+px+"x"+py+(overflow?" with scroll":" full"));
            }
            if(system){
                if(scrollCases==0 || fullCases==0)throw new Exception("Expected System layouts with and without a scrollbar");
                Console.WriteLine("PASS "+page+" volume row below both audio buttons, "+scrollCases+" with scrollbar, "+fullCases+" without.");
            }
        }
    }
}
