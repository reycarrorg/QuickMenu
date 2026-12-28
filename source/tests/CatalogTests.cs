using System;
using System.IO;
using System.Linq;
using QuickMenu;

internal static class CatalogTests {
    static int count;
    static void Check(bool value,string test) {
        if(!value)throw new Exception(test);
        Console.WriteLine("PASS  "+test);count++;
    }
    static bool Blocked(Action a) {
        try {a();return false;}
        catch(IOException){return true;}
        catch(UnauthorizedAccessException){return true;}
        catch(InvalidOperationException){return true;}
    }
    static bool Same(params string[] entries) {
        return Catalog.Order.Count==4+entries.Length && Catalog.Snapshot().SequenceEqual(entries)
            && Catalog.Order.Skip(4).Select(Catalog.PathFor).SequenceEqual(entries);
    }
    [STAThread] public static int Main() {
        var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"QuickMenuCatalog-"+Guid.NewGuid().ToString("N"))).FullName;
        string file=Path.Combine(folder,"apps.txt");
        string a=Path.Combine(folder,"ExampleOne.exe"), b=Path.Combine(folder,"ExampleTwo.exe"), c=Path.Combine(folder,"ExampleThree.exe");
        try {
            AppData.UseTestFolder(folder);
            Catalog.Load();
            Check(!Catalog.ReadBlocked && Same(),"Missing catalog starts with four built-ins");
            File.WriteAllLines(file,new[]{b});
            Check(Blocked(()=>Catalog.Append(a,true)) && Same() && File.ReadAllLines(file).Single()==b,"Restored file wins first-save race");
            Catalog.Load();Catalog.Load();
            Check(Same(b) && !Catalog.ReadBlocked,"Repeated reload replaces the prior snapshot");
            var item=Catalog.Append(a,true);
            Check(Same(b,a) && File.ReadAllLines(file).SequenceEqual(new[]{b,a}),"Append publishes one complete list");
            Check(Blocked(()=>Catalog.Append(a.ToUpperInvariant(),true)) && Same(b,a),"Duplicate path rejected");
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                Check(Blocked(()=>Catalog.Remove(item,true)) && Same(b,a) && Catalog.ReadBlocked,"Failed removal retains IDs");
                Check(File.ReadAllLines(file).SequenceEqual(new[]{b,a}) && Directory.GetFiles(folder).Length==1,"Failed save leaves prior file and no temporary");
            }
            Catalog.Load();
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                Check(Blocked(()=>Catalog.Append(c,true)) && Same(b,a),"Failed append retains original list");
            }
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None)) {
                Catalog.Load();
                Check(Catalog.ReadBlocked && Same(b,a),"Locked load preserves previous snapshot");
            }
            foreach(string[] bad in new[]{new[]{a,"broken"},new[]{a,a},Enumerable.Range(0,25).Select(i=>Path.Combine(folder,"Example"+i+".exe")).ToArray()}) {
                File.WriteAllLines(file,bad);Catalog.Load();
                Check(Catalog.ReadBlocked && Same(b,a) && Blocked(()=>Catalog.Append(c,true)) && File.ReadAllLines(file).SequenceEqual(bad),"Invalid catalog prevents partial replacement");
            }
            File.WriteAllLines(file,new[]{a,b,c});Catalog.Load();
            Catalog.Remove((Client)4,true);
            Check(Same(b,c) && File.ReadAllLines(file).SequenceEqual(new[]{b,c}),"First removal reindexes the whole list after reload");
            Catalog.Remove((Client)4,true);Catalog.Remove((Client)4,true);Catalog.Load();
            Check(Same() && !Catalog.ReadBlocked && File.ReadAllLines(file).Length==0,"Empty catalog reloads successfully");
            File.Delete(file);Catalog.Load();Catalog.Append(c,true);
            Check(Same(c) && File.ReadAllLines(file).Single()==c,"First create after missing load");
            Console.WriteLine("Passed "+count+" catalog checks");return 0;
        } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
        finally {File.Delete(file);if(Directory.GetFileSystemEntries(folder).Length==0)Directory.Delete(folder);}
    }
}
