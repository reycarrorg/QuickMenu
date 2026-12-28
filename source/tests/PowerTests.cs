using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using QuickMenu;

internal static class PowerTests {
    static int count;
    static void Check(bool ok,string message) {
        if(!ok)throw new Exception(message);
        ++count; Console.WriteLine("PASS "+message);
    }
    static Power.Reply Response(string path,string id,double? pct) {
        return new Power.Reply{path=path,payload=new Power.Payload{deviceId=id,percentage=pct}};
    }
    [STAThread] static int Main() {
        var mouse=new Power.Device{id="m",deviceType="Mouse"};
        var headset=new Power.Device{id="h",deviceType="Headset"};
        var poll=new Power.Poll(new[]{null,mouse,mouse,new Power.Device{id="x\n",deviceType="Mouse"},
            new Power.Device{id="z",deviceType="Headset",state="OFFLINE"},headset});
        var result=new Power();
        Check(poll.Devices.Length==2,"Only distinct eligible devices are queried");
        Check(!poll.Accept(result,null) && !poll.Accept(result,new Power.Reply()),"Empty messages ignored");
        var first=Response("/battery/m/state","m",42);
        Check(!poll.Accept(result,first) && result.Mouse==42,"Initial mouse reply leaves headset pending");
        Check(!poll.Accept(result,first),"Duplicate mouse reply cannot complete headset request");
        Check(!poll.Accept(result,Response("/battery/bad/state","h",11)) && result.Headset==null,"Unrecognized paths cannot set a known device");
        Check(!poll.Accept(result,Response("/battery/h/state","m",11)) && result.Headset==null,"Mismatched ID ignored");
        foreach(double? pct in new double?[]{null,Double.NaN,Double.PositiveInfinity,-1,101})
            Check(!poll.Accept(result,Response("/battery/h/state","h",pct)) && result.Headset==null,"Invalid percentage leaves request pending");
        var unknown=Response("/battery/h/state","h",0);unknown.payload.level="UNKNOWN";
        Check(!poll.Accept(result,unknown) && result.Headset==null,"Unknown level not reported as empty battery");
        var last=Response("/battery/h/state",null,75);last.payload.charging=true;
        Check(poll.Accept(result,last) && result.Headset==75 && result.HeadsetCharging,"Delayed headset reading accepted by exact path");
        result=new Power();poll=new Power.Poll(new[]{mouse,headset});
        Check(!poll.Accept(result,Response("/battery/state/changed","m",0)) && result.Mouse==0,"Subscription accepts a real zero");
        Check(poll.Accept(result,Response("/battery/h/state","h",62)) && result.Headset==62,"Both device groups now have data");
        var keyboard=new Power.Device{id="k",deviceType="Keyboard"};
        result=new Power();poll=new Power.Poll(new[]{mouse,headset,keyboard});
        Check(!poll.Accept(result,first) && !poll.Accept(result,last),"Keyboard is still pending after both other reports");
        var keys=Response("/battery/k/state","k",18);keys.payload.charging=true;
        Check(poll.Accept(result,keys) && result.Keyboard==18 && result.KeyboardCharging &&
            result.Mouse==42 && result.Headset==75,"Charging keyboard tracked separately from mouse and headset");
        var many=Enumerable.Range(0,12).Select(n=>new Power.Device{id="m"+n,deviceType="Mouse"}).ToArray();
        Check(new Power.Poll(many).Devices.Length==8,"Device limit maintained");
        var targets=GHub.Candidates().ToArray();
        Check(targets.Length>=2 && targets.All(p=>Path.IsPathRooted(p) &&
            (p.EndsWith(@"\LGHUB\system_tray\lghub_system_tray.exe") || p.EndsWith(@"\LGHUB\lghub.exe"))),
            "Only the installed desktop launcher and G HUB executable are candidates");
        Check(targets[0].EndsWith(@"\LGHUB\system_tray\lghub_system_tray.exe"),"Start menu launcher is preferred");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        try {
            var palette=new Palette(true);
            try {palette.CheckPowerButtons(Check);}
            finally {palette.Quit();}
        } finally {app.Shutdown();}
        Console.WriteLine("Passed "+count+" battery checks.");return 0;
    }
}

namespace QuickMenu {
    internal partial class Palette {
        // Detached controls only. Do not open a window, query devices or launch G HUB.
        internal void CheckPowerButtons(Action<bool,string> check) {
            if(!testing)throw new InvalidOperationException();
            example=true;SectionFooter();
            var buttons=batteryBox.Children.OfType<Button>().ToArray();
            check(buttons.Length==2 && buttons.All(b=>b.Focusable && b.IsEnabled && b.IsTabStop),
                "Each battery is one keyboard-accessible button");
            check(AutomationProperties.GetName(buttons[0]).StartsWith("Open Logitech G HUB for Mouse, 84%") &&
                AutomationProperties.GetName(buttons[1]).StartsWith("Open Logitech G HUB for Headset, 67%"),
                "Button names announce the action, device and battery percentage");
            examplePower.Mouse=0;examplePower.Keyboard=100;examplePower.KeyboardCharging=true;ShowPower();
            var keys=(Button)batteryBox.Children[2];
            check(buttons[0]==batteryBox.Children[0] && buttons[1]==batteryBox.Children[1] &&
                AutomationProperties.GetName(buttons[0]).Contains("0% battery, low battery"),
                "Refreshing values keeps the same focus targets and updates the low state");
            check(AutomationProperties.GetName(keys)=="Open Logitech G HUB for Keyboard, 100% battery, charging" &&
                ((StackPanel)keys.Content).Children.OfType<TextBlock>().Any(t=>t.Text=="100%"),
                "Keyboard reading and charging status share the same button");
            examplePower.Mouse=null;ShowPower();
            check(batteryBox.Children.Count==2 && buttons[1]==batteryBox.Children[0] && keys==batteryBox.Children[1],
                "Unavailable device disappears without replacing peers");
            int subscriptions=plateUpdates.Count;
            examplePower.Mouse=50;ShowPower();
            check(buttons[0]==batteryBox.Children[0] && plateUpdates.Count==subscriptions,
                "Reconnection reuses the button and its theme subscription");
        }
    }
}
