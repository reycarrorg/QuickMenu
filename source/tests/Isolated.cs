using System;
using System.IO;
using System.Linq;
using QuickMenu;

internal static class QuickMenuRegression {
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void Appearance(){
        string path=Path.Combine(Path.GetTempPath(),"q-review-"+Guid.NewGuid().ToString("N")+".txt");
        try {
            PreferencesFile.WriteNew(path,new[]{"85","55","1"});
            var initial=File.ReadAllBytes(path);
            File.WriteAllLines(path,new[]{"95","60","2"});
            var fresh=File.ReadAllBytes(path);
            bool declined=false;
            try {PreferencesFile.ReplaceUnchanged(path,new[]{"75","45","1"},initial);}
            catch(IOException){declined=true;}
            Check(declined && fresh.SequenceEqual(File.ReadAllBytes(path)),"Stale appearance save preserves restored values");
            PreferencesFile.ReplaceUnchanged(path,new[]{"75","45","1"},fresh);
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"75","45","1"}),"Current appearance snapshot permits save");
        }finally{File.Delete(path);}
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length!=1)return 64;
        try {
            if(args[0]=="preferences")return PreferencesAtomicTests.Main();
            if(args[0]=="placement"){PreferencesPlacementTests.Run();return 0;}
            if(args[0]=="shots")return ShotTests.Main();
            if(args[0]=="catalog"){CatalogStaleTests.Main();return 0;}
            if(args[0]!="logic")return 64;
            // No Palette instance, endpoint, frame collector, tray or keyboard registration.
            LayoutMigrationTests.Main();
            Palette.CheckPinReadings();
            Console.WriteLine("PASS Ambiguous pin readings and distinct keys");
            InlineMixerTests.Run();
            FrameMonitorTests.Run();
            Appearance();
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
