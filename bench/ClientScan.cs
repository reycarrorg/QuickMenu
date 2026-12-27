// Compile only with CheckClientScan.ps1. Fake process properties stand in for Windows.
// No real user processes, windows, file opens, profile writes or native actions.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace QuickMenu {
    internal static class AppData { internal static bool Isolated {get{return true;}} internal const string Folder=""; }
    internal static class Metrics {internal static string AppName(string x){return x;} }
    internal sealed class Process:IDisposable {
        internal static Process[] List;
        internal static int Disposed,Paths;
        internal string ProcessName,FileName;
        internal int SessionId;
        internal bool Refused;
        internal Process(string name,string file,int session=7,bool refused=false) {
            ProcessName=name;FileName=file;SessionId=session;Refused=refused;
        }
        internal Process MainModule {get {Paths++;if(Refused)throw new UnauthorizedAccessException();return this;}}
        internal static Process[] GetProcesses(){return List;}
        internal static Process GetCurrentProcess(){return new Process("Owner","",7);}
        public void Dispose(){Disposed++;}
    }
    internal static class ClientScan {
        static void Run(string tag,int count,int slots,int children,bool collision,int n) {
            var paths=Enumerable.Range(0,slots).Select(i=>@"C:\QMDemo\"+i+@"\"+(collision?"Worker":"App"+i)+".exe").ToArray();
            var rows=new List<Process>();
            for(int i=0;i<count;i++)rows.Add(new Process("Other"+i,""));
            int target=0;
            if(tag!="no-match"){
                rows[0]=new Process("Discord",Path.Combine(Desktop.Local,@"Discord\app-1.0\Discord.exe"));
                rows[1]=new Process("ChatGPT",@"C:\Demo\ChatGPT.exe");
                rows[2]=new Process("Steam",Desktop.SteamPath);
                rows[3]=new Process("upc",@"C:\Apps\Ubisoft\upc.exe");
                target=15;
                for(int i=0;i<children;i++){
                    int k=i%(tag=="partial"?2:slots);
                    rows[4+i]=new Process(Path.GetFileNameWithoutExtension(paths[k]).ToLowerInvariant(),paths[k].ToUpperInvariant());
                    target|=1<<(4+k);
                }
            }
            if(tag=="partial"){rows[2]=new Process("Steam",Desktop.SteamPath,8);target&=~(1<<3);}
            var rng=new Random(22);
            for(int i=count-1;i>0;i--){int j=rng.Next(i+1);var row=rows[i];rows[i]=rows[j];rows[j]=row;}
            Process.List=rows.ToArray();
            for(int i=0;i<6;i++)Check(paths,target);
            long[] times=new long[n];
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            long startBytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            for(int i=0;i<n;i++){
                long start=Stopwatch.GetTimestamp();
                Check(paths,target);
                times[i]=Stopwatch.GetTimestamp()-start;
            }
            long bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-startBytes;
            Array.Sort(times);
            Console.WriteLine("{0},{1},{2},{3},{4},{5:F3},{6:F3},{7},{8}",tag,count,slots,n,target,times[(n-1)/2]*1e6/Stopwatch.Frequency,times[(int)Math.Ceiling(n*.95)-1]*1e6/Stopwatch.Frequency,bytes/n,Process.Paths);
        }
        static void Check(string[] paths,int expected){
            Process.Disposed=Process.Paths=0;
            int actual=Desktop.Clients(paths);
            if(actual!=expected || Process.Disposed!=Process.List.Length)throw new Exception("wrong mask or disposal: "+actual+" vs "+expected);
        }
        static void Verify(){
            string[] custom={@"C:\X\Editor.exe",@"C:\Y\Editor.exe",@"C:\Y\SteamWebHelper.exe",@"C:\Z\UbisoftExtension.exe"};
            Process.List=new[]{
                new Process("Discord",@"C:\Else\Discord.exe"),new Process("ChatGPT",@"C:\Else\other.exe"),
                new Process("upc",@"C:\Unrelated\upc.exe"),new Process("steam",@"C:\Unrelated\steam.exe"),
                new Process("editor",custom[0],8),new Process("editor",@"C:\Z\Editor.exe"),
                new Process("Editor",custom[0],7,true),new Process("OTHER",custom[0]),
                new Process("SteamWebHelper",custom[2]),new Process("UbisoftExtension",custom[3]),
                new Process("EDITOR",custom[1]),new Process("UbisoftExtension",@"C:\Ubisoft\UbisoftExtension.exe")
            };
            Check(custom,(1<<5)|(1<<7)|1);
            Process.List=new Process[0];Check(new string[0],0);
            string[] dual={@"C:\Ubisoft\UbisoftExtension.exe"};
            Process.List=new[]{new Process("UbisoftExtension",dual[0])};
            Check(dual,17);
            // Build an independent expected mask while constructing each process table.
            var rng=new Random(20261227);
            for(int t=0;t<160;t++){
                int slots=rng.Next(1,25),count=rng.Next(1,90),mask=0;
                var names=Enumerable.Range(0,slots).Select(i=>"Tool"+(i%4)).ToArray();
                var paths=Enumerable.Range(0,slots).Select(i=>@"C:\App"+i+@"\"+names[i]+".exe").ToArray();
                var rows=new Process[count];
                for(int i=0;i<count;i++){
                    int k=rng.Next(slots),choice=rng.Next(6);
                    switch(choice){
                        case 0:rows[i]=new Process(names[k],paths[k],8);break;
                        case 1:rows[i]=new Process(names[k],paths[k],7,true);break;
                        case 2:rows[i]=new Process(names[k],@"C:\Other\"+names[k]+".exe");break;
                        case 3:rows[i]=new Process("UplayWebCore",@"C:\Ubisoft Connect\UplayWebCore.exe");mask|=1;break;
                        case 4:rows[i]=new Process("wrongName",paths[k]);break;
                        default:rows[i]=new Process(names[k],paths[k]);mask|=1<<(4+k);break;
                    }
                }
                Process.List=rows;Check(paths,mask);
            }
        }
        public static void Main(){
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            AppDomain.MonitoringIsEnabled=true;
            Verify();
            Console.WriteLine("scenario,pids,custom,repeats,mask,p50_us,p95_us,allocated_bytes,module_reads");
            Run("stock",300,0,0,false,500);
            Run("no-match",300,8,0,false,500);
            Run("partial",300,8,20,false,300);
            Run("desktop",300,8,20,false,300);
            Run("multi-process",1400,24,240,false,100);
            Run("shared-name",2000,24,1200,true,32);
            Run("scale",10000,24,400,false,32);
        }
    }
}
