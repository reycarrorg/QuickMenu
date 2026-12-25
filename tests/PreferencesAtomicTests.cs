using System;
using System.IO;
using System.Linq;
using QuickMenu;

internal static class PreferencesAtomicTests {
    static int count;
    static void Check(bool condition,string name) {
        if(!condition)throw new Exception("FAIL: "+name);
        Console.WriteLine("PASS: "+name);count++;
    }
    static void SimulateInterrupt(StreamWriter writer) {
        writer.WriteLine("55");writer.Flush();throw new IOException("synthetic write interruption");
    }
    static bool Failed(Action action) {try {action();return false;} catch(IOException){return true;}}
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
            Console.WriteLine("Passed "+count+" checks");return 0;
        } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        finally {if(File.Exists(path))File.Delete(path);if(Directory.Exists(root)&&Directory.GetFileSystemEntries(root).Length==0)Directory.Delete(root);}
    }
}
