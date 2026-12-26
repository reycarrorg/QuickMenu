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
            try { app.TestAppearanceRetry(path); }
            finally { app.Quit(); }
            Console.WriteLine("Passed "+count+" checks");return 0;
        } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        finally {if(File.Exists(path))File.Delete(path);if(Directory.Exists(root)&&Directory.GetFileSystemEntries(root).Length==0)Directory.Delete(root);}
    }
}

namespace QuickMenu {
    internal partial class Palette {
        internal void TestAppearanceRetry(string path) {
            if(!testing)throw new InvalidOperationException();
            Action<bool,string> check=PreferencesAtomicTests.Check;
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
        }
    }
}
