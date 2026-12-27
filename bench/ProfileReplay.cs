// Compile via CheckProfileReplay.ps1. Hidden STA sessions, synthetic clients, disposable files.
// No launches, browser, device changes, tray, physical input, or production preference paths.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickMenu;

internal static class ProfileReplay {
    [STAThread]
    static int Main(string[] args) {
        if(args.Length!=2 || !Path.GetFileName(args[1]).StartsWith("profile-check-") ||
           !File.Exists(Path.Combine(args[1],"ProfileReplay.exe")))return 2;
        AppData.UseTestFolder(args[1]);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var menu=new Palette(true);
        try {menu.ReplayProfile(args[0]);return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {menu.Quit();app.Shutdown();}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        int profileChecks;
        void VerifyProfile(bool ok,string note){
            if(!ok)throw new InvalidOperationException(note);
            profileChecks++;
        }
        void LayoutProfile(){
            var root=(FrameworkElement)Content;
            root.Measure(new Size(Width,double.PositiveInfinity));
            root.Arrange(new Rect(0,0,Width,root.DesiredSize.Height));
            root.UpdateLayout();
            VerifyProfile(!IsVisible && !registered && testing && example && AppData.Isolated,"Fixture isolation");
        }
        void MenuCommand(Button button,string title){
            var item=button.ContextMenu.Items.OfType<MenuItem>().Single(x=>(string)x.Header==title);
            VerifyProfile(item.IsEnabled && item.Command!=null && item.Command.CanExecute(null),"Disabled "+title);
            item.Command.Execute(null);
            LayoutProfile();
        }
        void VerifySlots(int mask,params int[] ids){
            exampleClients=mask;Home();LayoutProfile();
            VerifyProfile(shown.Select(c=>(int)c).SequenceEqual(ids),"Wrong shortcut order for "+mask);
            VerifyProfile(appButtons.Count==ids.Length && ids.Length<=5,"Wrong slot count");
            for(int i=0;i<ids.Length;i++){
                var app=(Client)ids[i];
                Button tile=appButtons[app];
                VerifyProfile(Grid.GetColumn(tile)==i*2,"Visual priority");
                VerifyProfile(((Grid)tile.Parent).Children.Count==5,"Placeholder count");
                VerifyProfile(AutomationProperties.GetName(tile)==(((mask&(1<<ids[i]))!=0?"Quit ":"Open ")+Launcher.Name(app)),"App command state");
            }
        }
        void VerifyTabs(bool hidden){
            VerifyProfile(sections.SequenceEqual(new[]{Category.Shortcuts,Category.System,Category.QuickActions,Category.Performance}),"Restored section order");
            VerifyProfile(visibleGroups.SequenceEqual(new[]{HomeGroup.Shortcuts,HomeGroup.Sound,HomeGroup.Actions,HomeGroup.Performance}),"Content order");
            VerifyProfile(categoryButtons.All(b=>AutomationProperties.GetItemStatus(b)=="Open"),"Section highlights");
            VerifyProfile(barHidden==hidden && ((Grid)categoryButtons[0].Parent).Visibility==(hidden?Visibility.Collapsed:Visibility.Visible),"Bar visibility");
        }
        internal void ReplayProfile(string stage){
            VerifyProfile(testing && AppData.Isolated && !IsVisible && !Registered,"Isolated start");
            example=true;pinned=true;
            Catalog.Load();
            if(stage=="create"){
                Catalog.Append(@"C:\ProfileFixture\Orbit.exe",true);
                Catalog.Append(@"C:\ProfileFixture\Nova.exe",true);
            }
            VerifyProfile(Catalog.Order.Count==6 && !Catalog.ReadBlocked,"Catalog reload");
            var cache=(Dictionary<Client,BitmapSource>)typeof(Launcher).GetField("pictures",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            foreach(Client c in Catalog.Order)cache[c]=null;
            priority=AppPriority.Load(false);
            // The section bar save chooses the preview key on a hidden palette.
            LoadSectionBar(true);LoadLayouts(false);RestoreLayout(LastLayout);
            VerifyProfile(priority.CanEdit && layoutsOnDisk && actionStore.CanEdit,"Read failure");
            exampleClients=63;
            Home();LayoutProfile();
            const string target="https://example.invalid/inert";
            var key=(Destination)100;
            int id=LauncherId(key);
            Client high=(Client)5;
            if(stage=="create"){
                VerifyProfile(ChangeSection(Category.Performance,true) && ChangeSection(Category.Shortcuts,true),"Add tabs");
                VerifyProfile(MoveSection(Category.Shortcuts,Category.System),"Move tab");
                VerifyTabs(false);
                VerifySlots(63,0,1,2,3,4);
                AppSettingsPage();
                for(int i=0;i<5;i++)ChangePriority(high,-1);
                VerifySlots(63,5,0,1,2,3);
                MenuCommand(appButtons[high],"Pin to Shortcuts");
                VerifyProfile(priority.Pinned(high),"App pin");
                VerifySlots(31,0,1,2,3,4);
                VerifySlots(15,0,1,2,3,5);
                VerifySlots(0,5);
                PickApp();
                VerifyProfile(choosingApp,"Chooser open");
                CancelPinApp();
                VerifyProfile(!choosingApp && priority.Pinned(high),"Canceled chooser");
                OpenActionManager();
                VerifyProfile(TryCreateAction("Website","Inert",target)==null,"Create action");
                VerifyProfile(TryCreateAction("Website","Inert",target)!=null,"Duplicate action rejected");
                CloseActionManager();
                MenuCommand(shortcutButtons[key],"Pin to Quick actions");
                VerifyProfile(!IsMoreAction(id) && orderTiles.ContainsKey(id),"Action pin");
                MenuCommand(shortcutButtons[key],"Hide action");
                VerifyProfile(HiddenAction(id) && !orderTiles.ContainsKey(id),"Hidden action");
                SetSectionBar(true);VerifyTabs(true);
            } else if(stage=="restore"){
                VerifyTabs(true);
                VerifyProfile(moreOpen && pinnedShortcuts.Contains(key) && HiddenAction(id) && !orderTiles.ContainsKey(id),"Hidden pin restore");
                VerifyProfile(actionStore.Items.Single().Target==target,"Saved custom target");
                VerifySlots(63,5,0,1,2,3);
                VerifySlots(0,5);
                MenuCommand(appButtons[high],"Unpin from Shortcuts");
                VerifySlots(0);
                VerifySlots(32,5);
                VerifySlots(0);
                SetSectionBar(false);VerifyTabs(false);
                OpenActionManager();SetActionHidden(id,false);CloseActionManager();
                VerifyProfile(!HiddenAction(id) && !IsMoreAction(id) && orderTiles.ContainsKey(id),"Unhide pinned action");
                MenuCommand(shortcutButtons[key],"Unpin from Quick actions");
                VerifyProfile(IsMoreAction(id) && orderTiles.ContainsKey(id),"Return to drawer");
            } else if(stage=="reopen"){
                VerifyTabs(false);
                VerifyProfile(moreOpen && IsMoreAction(id) && !HiddenAction(id) && orderTiles.ContainsKey(id),"Drawer restore");
                VerifyProfile(!priority.Pinned(high),"Unpin restore");
                VerifySlots(63,5,0,1,2,3);
                VerifySlots(0);
                PickApp();PinCatalogApp(high,AppIdentity(high));
                VerifyProfile(!choosingApp && priority.Pinned(high),"Chooser pin");
                VerifySlots(0,5);
                for(int i=0;i<4;i++)VerifyProfile(priority.TogglePin((Client)i),"Pin fill");
                VerifyProfile(!priority.TogglePin((Client)4) && !priority.Pinned((Client)4),"Sixth pin rejected");
                VerifySlots(0,5,0,1,2,3);
                foreach(var section in new[]{Category.System,Category.QuickActions,Category.Performance})
                    VerifyProfile(ChangeSection(section,false),"Remove section");
                VerifyProfile(ChangeSection(Category.Shortcuts,false) && sections.Count==1,"Last tab close");
            }else if(stage=="last"){
                VerifyProfile(sections.Count==1 && category==Category.Shortcuts,"Last tab restored");
                VerifyProfile(priority.Ordered().Count(priority.Pinned)==5 && !priority.Pinned((Client)4),"Pin cap persisted");
                VerifySlots(0,5,0,1,2,3);
                VerifySlots(16,4,5,0,1,2);
            }else throw new Exception("Unknown stage");
            Console.WriteLine("Profile replay {0} passed {1} assertions",stage,profileChecks);
        }
    }
}
