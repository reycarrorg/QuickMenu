using System;
using System.IO;
using System.Linq;
using QuickMenu;

internal static class CatalogStaleTests {
    static void Check(bool ok,string text){
        if(!ok)throw new Exception(text);
        Console.WriteLine("PASS "+text);
    }
    static bool Refused(Action apply){
        try{apply();return false;}catch(IOException){return true;}
    }
    static void ChangeDuringWrite(string file,string original,string restored,string added){
        string dir=Path.GetDirectoryName(file);
        var expected=new[]{original};
        File.WriteAllText(file,original);
        // No timing dependency. Mutate the destination from inside the real staging writer.
        byte[] replacement=System.Text.Encoding.UTF8.GetBytes(restored);
        bool refused=Refused(()=>PreferencesFile.ReplaceRowsUnchanged(file,writer=>{
            writer.WriteLine(original);
            writer.Flush();
            File.WriteAllBytes(file,replacement);
            writer.WriteLine(added);
        },expected));
        Check(refused && File.ReadAllBytes(file).SequenceEqual(replacement) && Directory.GetFiles(dir).Length==1,
            "A restore during staging survives and the temporary file is removed");

        File.WriteAllText(file,original);
        refused=Refused(()=>PreferencesFile.ReplaceRowsUnchanged(file,writer=>{
            writer.WriteLine(original);
            writer.Flush();
            File.Delete(file);
            writer.WriteLine(added);
        },expected));
        Check(refused && !Directory.GetFiles(dir).Any(),"A deletion during staging stays absent");
        Check(Refused(()=>PreferencesFile.ReplaceRowsUnchanged(file,writer=>writer.WriteLine(added),expected)) &&
            !Directory.GetFiles(dir).Any(),"Retry with the stale snapshot cannot recreate a deleted list");
    }
    [STAThread] public static void Main(){
        string dir=Path.Combine(Path.GetTempPath(),"QuickMenuList-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"apps.txt"), guard=file+".lock";
        // Synthetic catalog rows only. The temp folder may be under Windows or on a share.
        const string a=@"C:\QuickMenuTest\Alfa.exe", b=@"C:\QuickMenuTest\Bravo.exe",
                     c=@"C:\QuickMenuTest\Charlie.exe";
        try {
            AppData.UseTestFolder(dir);
            ChangeDuringWrite(file,a,b,c);
            Catalog.Load();
            Check(!Catalog.ReadBlocked && !Catalog.Snapshot().Any() && !File.Exists(file),
                "Missing list loads empty without creating a file");
            File.WriteAllText(file,a);
            var restored=File.ReadAllBytes(file);
            Check(Refused(()=>Catalog.Append(c,true)) && Catalog.ReadBlocked &&
                !Catalog.Snapshot().Any() && Catalog.Order.Count==4 &&
                File.ReadAllBytes(file).SequenceEqual(restored) && Directory.GetFiles(dir).Length==1,
                "A restored list survives the first save without a leftover lock or temporary file");
            Catalog.Load();
            Check(!Catalog.ReadBlocked && Catalog.Snapshot().SequenceEqual(new[]{a}) &&
                File.ReadAllBytes(file).SequenceEqual(restored),"Reload reads the restored list without rewriting it");

            using(var owner=new FileStream(guard,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owner.WriteByte(42);
                Check(Refused(()=>Catalog.Append(c,true)) && Catalog.ReadBlocked &&
                    Catalog.Snapshot().SequenceEqual(new[]{a}) && File.ReadAllBytes(file).SequenceEqual(restored),
                    "A concurrent writer blocks the add without changing memory or disk");
            }
            Check(File.ReadAllBytes(guard).SequenceEqual(new byte[]{42}),"The other writer keeps its lock file");
            File.Delete(guard);
            Catalog.Load();
            Check(!Catalog.ReadBlocked && Catalog.Snapshot().SequenceEqual(new[]{a}) &&
                File.ReadAllBytes(file).SequenceEqual(restored),"Reload after lock release preserves the list");
            File.WriteAllLines(file,new[]{a,b});
            Check(Refused(()=>Catalog.Append(c,true)) && Catalog.ReadBlocked &&
                File.ReadAllLines(file).SequenceEqual(new[]{a,b}) && Catalog.Snapshot().SequenceEqual(new[]{a}),
                "An intervening append survives a stale add");
            Catalog.Load();
            File.WriteAllLines(file,new[]{b,a});
            Check(Refused(()=>Catalog.Remove((Client)4,true)) && Catalog.ReadBlocked &&
                File.ReadAllLines(file).SequenceEqual(new[]{b,a}) && Catalog.Snapshot().SequenceEqual(new[]{a,b}),
                "A reordered list survives a stale removal");
            Catalog.Load();
            File.Delete(file);
            Check(Refused(()=>Catalog.Append(c,true)) && Catalog.ReadBlocked && !File.Exists(file),
                "Deleted list stays absent");
            File.WriteAllLines(file,new[]{a});
            Catalog.Load();
            File.WriteAllBytes(file,new byte[]{255,0,255});
            Check(Refused(()=>Catalog.Append(c,true)) && Catalog.ReadBlocked &&
                File.ReadAllBytes(file).SequenceEqual(new byte[]{255,0,255}),"Unreadable update stays intact");
            File.WriteAllLines(file,new[]{b,a});
            Catalog.Load();Catalog.Append(c,true);Catalog.Remove((Client)4,true);
            Check(!Catalog.ReadBlocked && File.ReadAllLines(file).SequenceEqual(new[]{a,c}) &&
                !File.Exists(guard),"Reload permits fresh edits and releases the lock");
        } finally {
            File.Delete(guard);
            File.Delete(file);
            if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
    }
}
