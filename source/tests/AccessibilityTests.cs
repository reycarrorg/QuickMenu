using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using QuickMenu;

internal static class AccessibilityTests {
    static int passes,errors;
    internal static void Check(bool result,string label) {
        if(result)passes++;
        else {errors++; Console.Error.WriteLine("FAIL "+label);}
    }
    [STAThread] public static int Main() {
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        try {
            var palette=new Palette(true){ShowActivated=false,Topmost=false,Opacity=0,IsHitTestVisible=false};
            try {palette.CheckAccessiblePages();}
            finally {palette.Quit();}
            Console.WriteLine("Passed "+passes+" accessibility checks, "+errors+" failed.");
            return errors==0?0:1;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally {app.Shutdown();}
    }
}
namespace QuickMenu {
    internal partial class Palette {
        static IEnumerable<FrameworkElement> VisibleParts(DependencyObject parent) {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
                var part=VisualTreeHelper.GetChild(parent,i);
                var item=part as FrameworkElement;
                if(item!=null){
                    if(item.Visibility!=Visibility.Visible)continue;
                    yield return item;
                }
                foreach(var child in VisibleParts(part))yield return child;
            }
        }
        // Measure a second, unconstrained instance. DesiredSize of an ellipsized
        // TextBlock is already clipped by the width of its containing grid cell.
        static double TextWidth(TextBlock t){
            var probe=new TextBlock{Text=t.Text,FontFamily=t.FontFamily,FontWeight=t.FontWeight,
                FontStretch=t.FontStretch,FontStyle=t.FontStyle,FontSize=t.FontSize,UseLayoutRounding=t.UseLayoutRounding};
            TextOptions.SetTextFormattingMode(probe,TextOptions.GetTextFormattingMode(t));
            probe.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            return probe.DesiredSize.Width;
        }
        internal void CheckAccessiblePages(){
            if(!testing)throw new InvalidOperationException();
            example=true;styleIndex=SystemStyle;
            recent=new Sample{Load=new[]{98.0,100.0,100.0},RamTotal=32000000000,RamUsed=32000000000};
            // No keyboard focus, injected input, device changes or live preferences.
            Home();Show();
            foreach(bool mode in new[]{false,true}){
                lightMode=mode;
                foreach(double limit in new[]{double.PositiveInfinity,220.0}) {
                    viewport.MaxHeight=limit;
                    foreach(Category tab in new[]{Category.System,Category.QuickActions,Category.Performance,Category.Shortcuts}){
                        category=tab;Home();
                        CheckPage("Quick Menu",tab==Category.System?1:0,limit);
                    }
                    Settings();CheckPage("Preferences",2,limit);
                    MixerPage();CheckPage("Volume mixer",6,limit);
                }
            }
        }
        void CheckPage(string heading,int sliderCount,double limit){
            var shortPage=!double.IsInfinity(limit);
            var tag=(lightMode?"light ":"dark ")+heading+(home?" "+category:"")+(shortPage?" short":" full");
            viewport.ScrollToTop();UpdateLayout();PumpFor(45);UpdateLayout();
            var parts=VisibleParts(body).ToArray();
            var controls=parts.Where(x=>x is Button || x is Slider).Cast<Control>().ToList();
            Action<bool,string> check=(ok,name)=>AccessibilityTests.Check(ok,tag+" "+name);
            check(parts.OfType<TextBlock>().Any(t=>t.Text==heading),"heading present");
            if(home){
                check(categoryButtons.Length==4,"four category buttons");
                foreach(Category tab in Enum.GetValues(typeof(Category))){
                    var button=categoryButtons[(int)tab];
                    check(controls.Contains(button) && AutomationProperties.GetName(button)==TabName(tab)+" tab"+(category==tab?", selected":""),"tab state "+tab);
                }
            }
            check(controls.OfType<Slider>().Count()==sliderCount,"expected sliders");
            check(controls.OfType<Button>().Count()>=5,"expected command controls");
            check(KeyboardNavigation.GetTabNavigation((DependencyObject)viewport.Parent)==KeyboardNavigationMode.Cycle,"Tab scope cycles");
            check((viewport.ScrollableHeight>0)==shortPage,"scrollbar only on short view");
            check(pinButton.PredictFocus(FocusNavigationDirection.Right) is Button,"directional navigation from Pin");
            foreach(var c in controls){
                var peer=UIElementAutomationPeer.CreatePeerForElement(c);
                string name=AutomationProperties.GetName(c);
                check(!String.IsNullOrWhiteSpace(name) && peer!=null && peer.GetName()==name,"UI Automation name "+c.GetType().Name);
                check(peer!=null && peer.GetPattern(c is Slider?PatternInterface.RangeValue:PatternInterface.Invoke)!=null,"UI Automation action "+name);
                check(!c.IsEnabled || (c.Focusable && KeyboardNavigation.GetIsTabStop(c)),"keyboard reachable "+name);
                var point=c.TranslatePoint(new Point(0,0),body);
                check(c.ActualWidth>1 && c.ActualHeight>1 && point.X>=-1 && point.X+c.ActualWidth<=body.ActualWidth+1,"control width "+name);
            }
            foreach(var t in parts.OfType<TextBlock>()){
                if(t.TextWrapping!=TextWrapping.NoWrap || String.IsNullOrWhiteSpace(t.Text) || t.Text[0]>=0xE000)continue;
                double needed=TextWidth(t);
                check(t.ActualWidth+2>=needed,"label '"+t.Text+"' needs "+needed+" DIP, has "+t.ActualWidth);
            }
            if(shortPage){
                foreach(var el in new[]{(FrameworkElement)controls.Last(),controls.First()}){
                    el.BringIntoView();PumpFor(45);UpdateLayout();
                    double y=el.TranslatePoint(new Point(0,0),viewport).Y;
                    check(y>=-1 && y+el.ActualHeight<=viewport.ActualHeight+1,"scroll to "+AutomationProperties.GetName(el));
                }
            }
            Console.WriteLine(tag+" ("+controls.Count+" controls)");
        }
    }
}

