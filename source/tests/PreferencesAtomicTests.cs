using System;
using System.IO;
using System.Linq;
using QuickMenu;

internal static class PreferencesAtomicTests {
    static int count;
    internal static void Check(bool condition,string name) {
        if(!condition)throw new Exception("FAIL: "+name);
        Console.WriteLine("PASS: "+name);count++;
    }
    static void SimulateInterrupt(StreamWriter writer) {
        writer.WriteLine("55");writer.Flush();throw new IOException("synthetic write interruption");
    }
    static bool Failed(Action action) {try {action();return false;} catch(IOException){return true;}}
    [STAThread]
    public static int Main() {
        string root=Path.Combine(Path.GetTempPath(),"quickmenu-pref-test-"+Guid.NewGuid().ToString("N"));
        string path=Path.Combine(root,"opacity.txt");
        try {
            // Demonstrate why writing directly is unsafe using synthetic data only.
            Directory.CreateDirectory(root);
            AppData.UseTestFolder(root);
            File.WriteAllLines(path,new[]{"85","40","2"});
            Check(Failed(()=>{using(var writer=new StreamWriter(path,false))SimulateInterrupt(writer);}),"baseline interrupted write throws");
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"55"}),"baseline truncates last valid settings");
            File.Delete(path);
            Check(Failed(()=>PreferencesFile.WriteAtomic(path,SimulateInterrupt)),"initial interrupted atomic save throws");
            Check(!File.Exists(path)&&Directory.GetFiles(root).Length==0,"failed initial save publishes nothing and cleans temporary");
            PreferencesFile.WriteAtomic(path,new[]{"85","40","2"});
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"85","40","2"}),"initial save round-trips all settings");
            Check(Failed(()=>PreferencesFile.WriteAtomic(path,SimulateInterrupt)),"interrupted overwrite reports failure");
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"85","40","2"}),"previous complete preferences survive interruption");
            PreferencesFile.WriteAtomic(path,new[]{"55","75","1"});
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"55","75","1"}),"successful atomic overwrite reads new values");
            Check(Directory.GetFiles(root).Length==1,"no temporary files remain");
            var workers=new System.Threading.Tasks.Task[4];
            for(int i=0;i<workers.Length;i++) {
                int id=i;
                workers[i]=System.Threading.Tasks.Task.Factory.StartNew(delegate {
                    for(int n=0;n<20;n++) {
                        string stamp=id+"-"+n;
                        PreferencesFile.WriteAtomic(path,new[]{stamp,stamp,stamp});
                    }
                });
            }
            System.Threading.Tasks.Task.WaitAll(workers);
            var complete=File.ReadAllLines(path);
            Check(complete.Length==3 && complete.Distinct().Count()==1,"concurrent saves publish a single complete snapshot");
            Check(Directory.GetFiles(root).Length==1,"concurrent saves leave no temporary files");
            var app=new Palette(true);
            try {
                Check(AppData.Isolated && !app.IsVisible && !app.Registered,"isolated hidden palette has no Menu hotkey");
                app.TestAppearanceRetry(path);app.TestSavedAppearance(path);
            }
            finally { app.Quit(); }
            Console.WriteLine("Passed "+count+" checks");return 0;
        } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        finally {if(File.Exists(path))File.Delete(path);if(Directory.Exists(root)&&Directory.GetFileSystemEntries(root).Length==0)Directory.Delete(root);}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        internal void TestSavedAppearance(string path) {
            if(!testing)throw new InvalidOperationException();
            Action<bool,string> check=PreferencesAtomicTests.Check;
            File.WriteAllLines(path,new[]{"90","45","1"});
            LoadStyleFrom(path);
            check(!appearanceReadBlocked && opacityPercent==90 && buttonOpacity==45 && styleIndex==1,"saved appearance reloads");
            foreach(string invalid in new[]{"","49","90\n14","90\n55\n9999","75\n60\n1\n88","95\nbad"}) {
                File.WriteAllText(path,invalid);
                LoadStyleFrom(path);
                ApplyOpacity(100,true);ApplyButtonOpacity(100,true);
                SaveAppearanceTo(path);
                check(appearanceReadBlocked && opacityPercent==90 && buttonOpacity==45 &&
                      File.ReadAllText(path)==invalid,"invalid file protected without partial load");
            }
            File.WriteAllText(path,"65");
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
                LoadStyleFrom(path);
                check(appearanceReadBlocked,"locked file pauses edits");
            }
            LoadStyleFrom(path);
            check(!appearanceReadBlocked && opacityPercent==65,"retry accepts legacy single value");
            File.WriteAllLines(path,new[]{"80","50"});
            LoadStyleFrom(path);
            check(!appearanceReadBlocked && opacityPercent==80 && buttonOpacity==50,"legacy pair loads");
            File.Delete(path);
            LoadStyleFrom(path);
            check(appearanceMissing && !appearanceReadBlocked,"first launch can save");
            AddAppearanceRetry(delegate {SaveAppearanceTo(path);});
            File.WriteAllText(path,"85");
            SaveAppearanceTo(path);
            check(appearanceUnsaved && File.ReadAllText(path)=="85","restored file wins first-save race");
            check(System.Windows.Automation.AutomationProperties.GetHelpText(retryAppearance).Contains("appeared"),
                "first-save conflict explains how to load an intervening file");
            File.Delete(path);
            SaveAppearanceTo(path);
            check(!appearanceUnsaved && !appearanceMissing && File.ReadAllLines(path).Length==3,"first save retries successfully");
            File.Delete(path);
            SaveAppearanceTo(path);
            check(appearanceUnsaved && !File.Exists(path) &&
                System.Windows.Automation.AutomationProperties.GetHelpText(retryAppearance).Contains("deleted"),
                "after first save, a deletion gets the current recovery guidance");
        }
        internal void TestAppearanceRetry(string path) {
            if(!testing)throw new InvalidOperationException();
            Action<bool,string> check=PreferencesAtomicTests.Check;
            File.WriteAllLines(path,new[]{"90","60","1"});
            LoadStyleFrom(path);
            var original=File.ReadAllBytes(path);
            onPreferences=true;
            Appearance();
            check(retryAppearance.Visibility==System.Windows.Visibility.Collapsed,"normal appearance page has no extra row");
            using(var blocked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                ApplyOpacity(85,false);ApplyButtonOpacity(45,false);
                SaveAppearanceTo(path);
                check(retryAppearance.Visibility==System.Windows.Visibility.Visible,"blocked replace offers a retry");
                check(opacityText.Text=="85%" && buttonPercent.Text=="45%","both current values stay readable");
                check(File.ReadAllBytes(path).SequenceEqual(original),"failed replace leaves last saved bytes intact");
                body.Children.Clear();onPreferences=false;
                ApplyOpacity(75,false);SaveAppearanceTo(path);
            }
            onPreferences=true;
            AddAppearanceRetry(delegate {SaveAppearanceTo(path);});
            check(retryAppearance.Visibility==System.Windows.Visibility.Visible,"retry survives navigation");
            check(System.Windows.Automation.AutomationProperties.GetName(retryAppearance).Contains("Retry"),"retry has an accessible name");
            retryAppearance.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            check(retryAppearance.Visibility==System.Windows.Visibility.Collapsed,"successful retry clears warning");
            check(File.ReadAllLines(path).SequenceEqual(new[]{"75","45",styleIndex.ToString()}),"retry saves latest appearance");
            ApplyOpacity(70,false);
            SaveAppearanceTo(path);
            check(!appearanceUnsaved && File.ReadAllLines(path)[0]=="70","own save advances the snapshot");
            using(var blocked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                ApplyOpacity(65,false);SaveAppearanceTo(path);
                check(appearanceUnsaved,"save blocked before restore");
            }
            File.WriteAllLines(path,new[]{"55","75","2"});
            var restored=File.ReadAllBytes(path);
            retryAppearance.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            check(appearanceUnsaved && File.ReadAllBytes(path).SequenceEqual(restored),"retry protects an externally restored file");
            string help=System.Windows.Automation.AutomationProperties.GetHelpText(retryAppearance);
            check(System.Windows.Controls.ToolTipService.GetIsEnabled(retryAppearance) &&
                help==(string)retryAppearance.ToolTip && help.Contains("restart") && help.Contains("lost"),
                "pointer and screen reader explain recovery and loss of unsaved edits");
            File.Delete(path);
            SaveAppearanceTo(path);
            check(appearanceUnsaved && !File.Exists(path),"save respects an external deletion");
        }
    }
}
