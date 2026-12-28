$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Use the actual catalog, identity and persistence code without starting the WPF host.
function Get-PriorityDependency([string]$file,[string]$pattern) {
    $source = [IO.File]::ReadAllText((Join-Path $root $file))
    $match = [regex]::Match($source,$pattern)
    if (-not $match.Success) { throw "Missing priority dependency in $file." }
    return $match.Value
}
$store = [IO.File]::ReadAllText((Join-Path $root 'AppPriority.cs'))
$profile = Get-PriorityDependency 'Program.cs' '(?ms)^    internal static class AppData \{.*?^    \}\r?$'
$writer = Get-PriorityDependency 'Controls.cs' '(?ms)^    internal static class PreferencesFile \{.*?^    \}\r?$'
$clients = Get-PriorityDependency 'Desktop.cs' 'internal enum Client \{[^}]+\}'
$catalog = Get-PriorityDependency 'Catalog.cs' '(?ms)^    internal static class Catalog \{.*?(?=^        internal static IEnumerable<string> Suggestions\()'
$checks = @'
namespace QuickMenu {
    // The catalog's display formatting and icon cache are outside these tests.
    static class Metrics {internal static string AppName(string name){return name;}}
    static class Launcher {internal static void ClearCustomIcons(){}}
    public static class PriorityChecks {
        static int count;
        static void Check(bool ok,string label){
            if(!ok)throw new Exception("FAIL "+label);
            count++;
        }
        static int Mask(params Client[] apps){
            int mask=0;
            foreach(var app in apps)mask|=1<<(int)app;
            return mask;
        }
        static void Shows(AppPriority priority,int mask,params Client[] expected){
            var actual=priority.Visible(mask);
            Check(actual.SequenceEqual(expected),"visible "+String.Join(",",actual)+" expected "+String.Join(",",expected));
        }
        public static int Run(){
            string root=Path.Combine(Path.GetTempPath(),"QuickMenuPriority-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string path=Path.Combine(root,"app-priority.txt"),demo=Path.Combine(root,"preview-app-priority.txt");
            try {
                AppData.UseTestFolder(root);
                var defaults=Catalog.Order.ToArray();
                var local=new AppPriority();
                Check(local.CanEdit && local.Ordered().SequenceEqual(defaults) && !defaults.Any(local.Pinned),"default order without explicit pins");
                Shows(local,0);
                Shows(local,15,defaults);
                var first=Catalog.Append(@"C:\Priority Test\First\Orbit.exe");
                var second=Catalog.Append(@"C:\Priority Test\Second\Orbit.exe");
                var third=Catalog.Append(@"C:\Priority Test\Third\Nova.exe");
                var all=Catalog.Order.ToArray();
                int five=15|Mask(first),six=five|Mask(second);
                var firstFive=defaults.Concat(new[]{first}).ToArray();
                Shows(local,five,firstFive);
                Shows(local,six,firstFive);
                Check(local.Move(second,-5),"raise the sixth app above the five-slot cutoff");
                Shows(local,six,second,Client.Ubisoft,Client.ChatGPT,Client.Discord,Client.Steam);
                Check(local.Move(second,5),"restore order after testing overflow");
                Check(local.Move(first,-4),"move fifth app to first");
                Shows(local,five,first,Client.Ubisoft,Client.ChatGPT,Client.Discord,Client.Steam);
                Check(local.TogglePin(third) && local.TogglePin(second) && local.TogglePin(Client.Steam) &&
                    local.TogglePin(Client.Discord) && local.TogglePin(Client.ChatGPT),"pin five in reverse priority order");
                Check(!local.TogglePin(first) && !local.Pinned(first),"reject sixth explicit pin");
                Shows(local,0,Client.ChatGPT,Client.Discord,Client.Steam,second,third);
                Shows(local,Mask(first,Client.Steam),first,Client.Steam,Client.ChatGPT,Client.Discord,second);
                Shows(local,Mask(third),third,Client.ChatGPT,Client.Discord,Client.Steam,second);
                Shows(local,five,first,Client.Ubisoft,Client.ChatGPT,Client.Discord,Client.Steam);
                Check(local.TogglePin(second) && !local.Pinned(second),"unpin");
                Shows(local,Mask(Client.Discord),Client.Discord,Client.ChatGPT,Client.Steam,third);
                Check(!local.Move(first,-1) && !local.Move(first,0) && !local.Move(third,1) &&
                    !local.Move((Client)29,-1) && !local.TogglePin((Client)29),"reject invalid moves and unknown IDs");
                Check(local.Move(first,4) && local.Ordered().SequenceEqual(all) && Catalog.Order.SequenceEqual(all),"move back without changing catalog");
                Check(!Directory.EnumerateFileSystemEntries(root).Any(),"detached menu has no disk effects");

                var priority=AppPriority.Load(false);
                var competing=AppPriority.Load(false);
                Check(priority.Move(second,-5),"save priority order");
                Check(!competing.TogglePin(Client.Discord) && !competing.Pinned(Client.Discord) &&
                    competing.Ordered().SequenceEqual(all),"first-save conflict leaves memory unchanged");
                var stale=AppPriority.Load(false);
                Check(priority.TogglePin(first) && priority.TogglePin(second) && priority.TogglePin(Client.Discord) &&
                    priority.TogglePin(Client.ChatGPT) && priority.TogglePin(Client.Ubisoft),"persist all five pins");
                Check(!stale.Move(second,1) && stale.Ordered().First()==second,"stale writer cannot replace changes");
                var loaded=AppPriority.Load(false);
                Check(loaded.CanEdit && loaded.Ordered().SequenceEqual(priority.Ordered()),"order survives restart");
                Shows(loaded,0,second,Client.Ubisoft,Client.ChatGPT,Client.Discord,first);
                var preview=AppPriority.Load(true);
                Check(preview.Ordered().SequenceEqual(all) && preview.TogglePin(Client.Steam),"preview stores independent pins");
                Shows(AppPriority.Load(true),0,Client.Steam);

                string secondPath=Catalog.PathFor(second);
                Catalog.Remove(first);
                var reindexed=Catalog.Order.First(x=>Catalog.Custom(x) && Catalog.PathFor(x)==secondPath);
                Check(reindexed==first && loaded.Ordered().First()==reindexed && loaded.Pinned(reindexed) &&
                    !loaded.Pinned(second),"reindex by full path with identical file names");
                var rebuilt=AppPriority.Load(false);
                Shows(rebuilt,0,reindexed,Client.Ubisoft,Client.ChatGPT,Client.Discord);
                Check(rebuilt.TogglePin(Client.Steam),"removed app frees its pin");
                var added=Catalog.Append(@"C:\Priority Test\Fourth\Comet.exe");
                Check(rebuilt.Ordered().Last()==added && !rebuilt.Pinned(added),"new app follows existing order without inheriting a pin");
                Shows(AppPriority.Load(false),Mask(added),added,reindexed,Client.Ubisoft,Client.ChatGPT,Client.Discord);
                using(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)){
                    Check(!AppPriority.Load(false).CanEdit && !rebuilt.TogglePin(Client.Steam) && rebuilt.Pinned(Client.Steam),
                        "locked file preserves in-memory pins");
                }
                Check(rebuilt.TogglePin(Client.Steam) && !AppPriority.Load(false).Pinned(Client.Steam),"retry after unlock");
                foreach(var raw in new[]{"","2\t1\n0\tSteam\n","1\t2\n1\tDiscord\n","1\t2\n1\tSteam\n0\tsteam\n",
                    "1\t1\n3\tDiscord\n","1\t1\n0\t42\n","1\t1\n1\tC:\\bad.cmd\n",
                    "1\t6\n1\tSteam\n1\tChatGPT\n1\tDiscord\n1\tUbisoft\n1\tC:\\Foo.exe\n1\tC:\\Bar.exe\n"}){
                    File.WriteAllText(path,raw);
                    var bad=AppPriority.Load(false);
                    Check(!bad.CanEdit && !bad.Move(Client.Discord,1) && !bad.TogglePin(Client.Steam) &&
                        bad.Ordered().SequenceEqual(Catalog.Order) && bad.Visible(0).Count==0 &&
                        File.ReadAllText(path)==raw,"invalid file remains untouched");
                }
                File.WriteAllBytes(path,new byte[]{255,254,253});
                Check(!AppPriority.Load(false).CanEdit,"invalid UTF-8 blocked");
                Check(Directory.GetFiles(root).Length==2,"no leftover temporary files");
                return count;
            } finally {
                File.Delete(path);File.Delete(demo);
                if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);
            }
        }
    }
}
'@
$source = $store + "`nnamespace QuickMenu {`n$profile`n$writer`n$clients`n$catalog`n}}`n" + $checks
Add-Type -TypeDefinition $source -Language CSharp
$passed = [QuickMenu.PriorityChecks]::Run()
Write-Output "PASS $passed isolated app priority checks"
