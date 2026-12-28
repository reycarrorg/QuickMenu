using System;
using System.IO;
using System.Linq;
using QuickMenu;

internal static class QuickMenuRegression {
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static void MixerSelection(){
        using(var bank=new Audio.Bank(new Audio.Level{Key="@",Active=true},
            new Audio.Level{Key="c",Name="C"},new Audio.Level{Key="b",Name="B",Active=true},
            new Audio.Level{Key="a",Name="A",Active=true})){
            var keys=bank.Keys;
            Check(bank.InlineKeys.SequenceEqual(new[]{"a","b"}),"Active apps lead the two mixer slots");
            bank.Rows["a"].Active=false;
            bank.Rows["c"].Active=true;
            Check(bank.Keys.SequenceEqual(keys) && bank.InlineKeys.SequenceEqual(new[]{"b","c"}),
                "Mixer changes with activity and fixed session IDs");
        }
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
            if(args[0]=="shots")return ShotTests.Main();
            if(args[0]=="catalog"){CatalogStaleTests.Main();return 0;}
            if(args[0]!="logic")return 64;
            // No Palette instance, endpoint, frame collector, tray or keyboard registration.
            LayoutMigrationTests.Main();
            Palette.CheckPinReadings();
            Console.WriteLine("PASS Ambiguous pin readings and distinct keys");
            MixerSelection();
            Appearance();
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
