using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using QuickMenu;
using RectPx=System.Drawing.Rectangle;
using PointPx=System.Drawing.Point;

internal static class PreferencesPlacementTests {
    internal static void Check(bool ok,string what) {
        if(!ok)throw new InvalidOperationException(what);
    }
    internal static void Fits(RectPx area,Point origin,double width,double height,string what) {
        var usable=PaletteBounds.Usable(area);
        Check(origin.X>=usable.Left && origin.Y>=usable.Top && origin.X+Math.Ceiling(width)<=usable.Right &&
            origin.Y+Math.Ceiling(height)<=usable.Bottom,what+": "+origin+", "+width+" x "+height+" in "+usable);
    }
    internal static void Run() {
        AppData.UseTestFolder(Directory.GetCurrentDirectory());
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var palette=new Palette(true);
        try {palette.CheckPreferencesPlacement();}
        finally {palette.Quit();app.Shutdown();}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        void ArrangePlacementTest() {
            var root=(FrameworkElement)Content;
            root.Measure(new Size(Width,double.PositiveInfinity));
            root.Arrange(new Rect(0,0,Width,root.DesiredSize.Height));
            root.UpdateLayout();
        }
        void LayoutPlacementTest() {
            ArrangePlacementTest();
            Dispatcher.Invoke(DispatcherPriority.Background,new Action(delegate {}));
            ArrangePlacementTest();
        }
        void RequirePreferenceControlInView(Control target) {
            double y=target.TranslatePoint(new Point(),viewport).Y;
            PreferencesPlacementTests.Check(y>=-1 && y+target.ActualHeight<=viewport.ViewportHeight+1,
                AutomationProperties.GetName(target)+" outside viewport at "+y);
        }
        static IEnumerable<Control> PreferencePageControls(DependencyObject root) {
            foreach(var element in LogicalTreeHelper.GetChildren(root).OfType<FrameworkElement>()) {
                if(element.Visibility!=Visibility.Visible)continue;
                if(element is Button || element is Slider)yield return (Control)element;
                else foreach(var control in PreferencePageControls(element))yield return control;
            }
        }

        internal void CheckPreferencesPlacement() {
            var upper=new RectPx(-240,-1040,1600,1040);
            var lower=new RectPx(-610,30,1920,970);
            var shortArea=new RectPx(45,-430,720,392);
            int cases=0,scrollCases=0;
            bool initialExample=example;
            example=true;
            int originalLook=desktopLook;
            try {
                PreferencesPlacementTests.Check(desktopLook==0 && selections[0]==6 && styleIndex==SystemStyle &&
                    opacityPercent==100 && buttonOpacity==100 && !barHidden,"fresh palette appearance defaults");
                Home();
                PreferencesPlacementTests.Check(slots[0]==PanelKind.Sound && shortcuts.ContainsKey(PanelKind.Display) &&
                    shortcuts.ContainsKey(PanelKind.Mic) && shortcuts.ContainsKey(PanelKind.Screenshot) &&
                    shortcutButtons.ContainsKey(Destination.Tasks),"fresh palette quick actions");
                foreach(int look in new[]{0,1,2})
                foreach(double factor in new[]{1.0,1.25,1.5,1.75,2.0})
                foreach(var area in new[]{upper,lower,shortArea}) {
                    desktopLook=look;
                    var scale=new Matrix(factor,0,0,factor,0,0);
                    parked=new PointPx(area.Right-6,area.Bottom-6);
                    Home();
                    MeasurePlacement(area,scale);
                    LayoutPlacementTest();
                    var gear=footerPreferences;
                    PreferencesPlacementTests.Check(gear!=null && gear.IsEnabled,"Home needs the Preferences gear");
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    PreferencesPlacementTests.Check(onPreferences && headerBack!=null && headerBack.IsEnabled,"gear opens Preferences with Back");
                    var origin=MeasurePlacement(area,scale);
                    double first=surface.DesiredSize.Height;
                    LayoutPlacementTest();
                    double arranged=surface.ActualHeight;
                    PreferencesPlacementTests.Check(Math.Abs(first-arranged)<1,
                        "Preferences grew after first measurement: "+first+" -> "+arranged+" at "+factor+" in "+area);
                    PreferencesPlacementTests.Fits(area,origin,Width*factor,arranged*factor,"first Preferences bounds");
                    foreach(var control in PreferencePageControls(body)) {
                        double x=control.TranslatePoint(new Point(),viewport).X;
                        PreferencesPlacementTests.Check(control.ActualWidth>0 && x>=-1 && x+control.ActualWidth<=viewport.ViewportWidth+1,
                            "horizontal Preferences clipping: "+AutomationProperties.GetName(control)+" at "+factor+" in "+area);
                    }
                    if(look==0 && factor==1 && area==upper)
                        Console.WriteLine("PASS upper work area: first Preferences {0} DIP, arranged {1} DIP, bottom {2}, usable bottom {3}",
                            first,arranged,origin.Y+arranged,PaletteBounds.Usable(area).Bottom);
                    RequirePreferenceControlInView(headerBack);
                    if(viewport.ScrollableHeight>0) {
                        scrollCases++;
                        var section=FindPreferenceControl(body,"section-bar");
                        PreferencesPlacementTests.Check(section!=null && section.IsEnabled,"Section bar must be usable");
                        viewport.ScrollToEnd();LayoutPlacementTest();
                        section.BringIntoView();
                        LayoutPlacementTest();
                        double offset=viewport.VerticalOffset;
                        PreferencesPlacementTests.Check(offset>0,"scroll to Section bar at "+factor+" in "+area);
                        RequirePreferenceControlInView(section);
                        var name=AutomationProperties.GetName(section);
                        section.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        MeasurePlacement(area,scale);
                        LayoutPlacementTest();
                        section=FindPreferenceControl(body,"section-bar");
                        PreferencesPlacementTests.Check(viewport.VerticalOffset==offset && name!=AutomationProperties.GetName(section),
                            "toggling Section bar should preserve offset and expose the replacement control");
                        RequirePreferenceControlInView(section);
                        viewport.ScrollToEnd();LayoutPlacementTest();
                        var last=body.Children.OfType<Grid>().Last().Children.OfType<Button>().Last();
                        PreferencesPlacementTests.Check(AutomationProperties.GetName(last)=="Exit Quick Menu","expected final Preferences action");
                        RequirePreferenceControlInView(last);
                    }
                    headerBack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    PreferencesPlacementTests.Check(home && !onPreferences && footerPreferences!=gear,"Back restores a new dashboard gear");
                    cases++;
                }

                // Feed the old window rectangle to the same reflow used after display notifications.
                // Shrink/move, change scale at a fixed work area, and restore the original work area.
                Settings();
                int changes=0;
                var bounds=new RectPx(950,535,512,835);
                foreach(var state in new[]{Tuple.Create(lower,1.0),Tuple.Create(shortArea,1.5),
                                           Tuple.Create(shortArea,2.0),Tuple.Create(upper,1.25),Tuple.Create(lower,1.0)}) {
                    var area=state.Item1;
                    double factor=state.Item2;
                    var scale=new Matrix(factor,0,0,factor,0,0);
                    var fit=FitVisibleBounds(area,scale,bounds);
                    LayoutPlacementTest();
                    bounds=new RectPx((int)fit.X,(int)fit.Y,(int)Math.Ceiling(Width*factor),(int)Math.Ceiling(surface.ActualHeight*factor));
                    PreferencesPlacementTests.Fits(area,fit,bounds.Width,bounds.Height,"recovered Preferences bounds");
                    PreferencesPlacementTests.Check(fit==FitVisibleBounds(area,scale,bounds),"settled recovery must remain stable");
                    changes++;
                }
                PreferencesPlacementTests.Check(MaxHeight==PaletteBounds.Usable(lower).Height,"restoring the work area restores the height budget");
                var tiny=new RectPx(-22,-15,13,19);
                var usable=PaletteBounds.Usable(tiny);
                var tinyFit=PaletteBounds.Clamp(tiny,new Point(20,30),usable.Width,usable.Height);
                PreferencesPlacementTests.Fits(tiny,tinyFit,usable.Width,usable.Height,"work area narrower than twice the normal inset");
                Console.WriteLine("PASS {0} gear-to-Preferences layouts ({1} scrollable), {2} display reflows and tight geometry",cases,scrollCases,changes);
            }
            finally {desktopLook=originalLook;example=initialExample;}
        }
    }
}
