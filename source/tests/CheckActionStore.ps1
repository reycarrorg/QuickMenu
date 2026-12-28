$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Compile the actual profile and atomic-write helpers in memory, without the WPF host.
function Get-ActionStoreDependency([string]$file,[string]$typeName) {
    $source = [IO.File]::ReadAllText((Join-Path $root $file))
    $match = [regex]::Match($source,'(?ms)^    internal static class '+$typeName+' \{.*?^    \}\r?$')
    if (-not $match.Success) { throw "Missing dependency $typeName in $file." }
    return $match.Value
}

$store = [IO.File]::ReadAllText((Join-Path $root 'ActionStore.cs'))
$profile = Get-ActionStoreDependency 'Program.cs' 'AppData'
$writer = Get-ActionStoreDependency 'Controls.cs' 'PreferencesFile'
$checks = @'
namespace QuickMenu {
    public static class ActionStoreChecks {
        static int count;
        static void Check(bool ok,string label){
            if(!ok)throw new Exception("FAIL "+label);
            count++;
        }
        static void Append(ActionStore store,string title,string target){
            store.Items.Add(new CustomAction{Id=store.NextId++,Title=title,Target=target});
        }
        static void CheckTargets(){
            foreach(var path in new[]{@"C:\",@"D:\Games and Tools",@"C:\Users\name.test\",
                @"C:\Missing\My App.EXE","https://example.org/a%20b?q=2&sort=abc#part"}){
                Check(ActionStore.Validate("My \"action\"",path)==null,"accept "+path);
            }
            foreach(var path in new[]{null,"",@".\foo.exe",@"\\server\folder",@"\\?\C:\foo.exe",@"C:foo.exe",
                @"C:\folder\..\bad.exe",@"C:\bad.exe --arg","\"C:\\bad.exe\" /arg",@"C:\bad.exe:extra",
                @"C:\run.cmd",@"C:\run.bat",@"C:\run.ps1",@"C:\link.lnk",@"C:\run.js",@"C:\nul.exe",
                "C:\\bad\nname","http://example.org","file:///C:/foo.exe","javascript:alert(1)","ms-settings:",
                "https://user:pwd@example.org/","https://","https://example.org/\" x","https:\\\\server\\folder"}){
                Check(ActionStore.Validate("Action",path)!=null,"reject "+path);
            }
            foreach(var name in new[]{null,""," ","line\nbreak","tab\tfield",new string('x',25)})
                Check(ActionStore.Validate(name,@"C:\Folder")!=null,"bad title");
            Check(ActionStore.Validate(new string('x',24),@"C:\Folder")==null,"24-character title");
        }
        public static int Run(){
            CheckTargets();
            string root=Path.Combine(Path.GetTempPath(),"QuickMenuActions-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string path=Path.Combine(root,"actions.txt"),preview=Path.Combine(root,"preview-actions.txt");
            try {
                AppData.UseTestFolder(root);
                var local=new ActionStore();
                Check(local.CanEdit && !local.Save() && Directory.GetFiles(root).Length==0,"detached menu");
                var first=ActionStore.Load(false);
                var competing=ActionStore.Load(false);
                Check(first.CanEdit && first.NextId==100 && first.Items.Count==0,"fresh profile");
                Append(first,"My \"app\" \u2605",@"C:\Missing App\My App.exe");
                Append(first,"Files",@"D:\Files with spaces");
                Append(first,"Site","https://example.org/?a=1&b=2");
                first.Hidden.UnionWith(new[]{0,5,10,24,110});
                Check(first.Save() && first.Save(),"write and no-op save");
                Check(!competing.Save() && !competing.CanEdit,"first save race");
                var copy=ActionStore.Load(false);
                Check(copy.CanEdit && copy.NextId==103 && copy.Hidden.SetEquals(first.Hidden) &&
                    copy.Items.Select(x=>x.Title).SequenceEqual(first.Items.Select(x=>x.Title)) &&
                    copy.Items.Select(x=>x.Target).SequenceEqual(first.Items.Select(x=>x.Target)),"round trip missing app, folder, site");
                var demo=ActionStore.Load(true);
                Check(demo.Items.Count==0 && demo.Hidden.Count==0 && demo.Save() && File.Exists(preview),"separate preview profile");
                first.Hidden.Remove(110);first.Items.RemoveAt(0);
                Check(first.Save() && !copy.Save(),"stale writer");
                var next=ActionStore.Load(false);
                Check(next.NextId==103 && next.Items.First().Id==101,"deleted ID remains retired");
                next.Items.Add(new CustomAction{Id=100,Title="Reuse",Target=@"C:\Reuse"});
                Check(!next.Save(),"reject ID reuse");next.Items.RemoveAt(2);
                next.Hidden.Add(7);Check(!next.Save(),"reserved ID");next.Hidden.Remove(7);
                next.Hidden.Add(110);Check(!next.Save(),"unknown hidden shortcut");next.Hidden.Remove(110);
                next.NextId=102;Check(!next.Save(),"counter rollback");next.NextId=103;
                next.Items[0].Target="unsafe:launch";
                Check(!next.Save() && ActionStore.Load(false).Items[0].Target==@"D:\Files with spaces","bad target on save");
                next.Items[0].Target=@"D:\Files with spaces";
                while(next.Items.Count<20)Append(next,"Test "+next.NextId,@"D:\Folder "+next.NextId);
                Check(next.Save() && ActionStore.Load(false).Items.Count==20,"20 shortcuts");
                Append(next,"Overflow",@"D:\Overflow");
                Check(!next.Save() && ActionStore.Load(false).Items.Count==20,"21 shortcuts blocked");
                next.Items.RemoveAt(20);
                using(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)){
                    Check(!ActionStore.Load(false).CanEdit && !next.Save(),"locked profile");
                }
                Check(next.Save(),"retry after lock released");
                foreach(var raw in new[]{"","2\t100\t0\t\n","1\t102\t2\t\n100\tTest\tC:\\Folder\n",
                    "1\t101\t1\t\n100\tTest\tC:\\bad.cmd\n","1\t100\t0\t6\n",
                    "1\t101\t2\t\n100\tOne\tC:\\One\n100\tTwo\tC:\\Two\n"}){
                    File.WriteAllText(path,raw);
                    var bad=ActionStore.Load(false);
                    Check(!bad.CanEdit && bad.Items.Count==0 && !bad.Save() && File.ReadAllText(path)==raw,"preserve invalid profile");
                }
                File.WriteAllBytes(path,new byte[]{255,254,253});
                Check(!ActionStore.Load(false).CanEdit,"malformed UTF-8");
                Check(Directory.GetFiles(root).Length==2,"no temporary files");
                return count;
            }finally{
                File.Delete(path);File.Delete(preview);
                if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);
            }
        }
    }
}
'@
$source = $store + "`nnamespace QuickMenu {`n$profile`n$writer`n}`n" + $checks
Add-Type -TypeDefinition $source -Language CSharp
$passed = [QuickMenu.ActionStoreChecks]::Run()
Write-Output "PASS $passed isolated action store checks"
