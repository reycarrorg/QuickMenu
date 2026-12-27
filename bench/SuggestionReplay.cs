// Stand-ins for process, window and filesystem APIs. No desktop or files inspected.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
namespace QuickMenu {
    internal enum Client {Ubisoft,ChatGPT,Discord,Steam}
    internal static class AppData {internal const string Folder="";}
    internal static class Desktop {internal const string Local=@"C:\Fixture";}
    internal static class File {
        internal static int Reads;
        internal static bool Exists(string path){
            Reads++;
            return path.StartsWith(@"C:\Apps\") && !path.EndsWith("Removed.exe");
        }
    }
    internal class Win {
        internal int Pid;
        internal bool Visible,Owned;
        internal Win(int pid,bool visible,bool owned){Pid=pid;Visible=visible;Owned=owned;}
    }
    internal static class Native {
        internal static Win[] Table;
        internal static bool Fail;
        internal static int Visits,Passes;
        internal delegate bool EnumWindowsProc(IntPtr hwnd,IntPtr parameter);
        internal static bool EnumWindows(EnumWindowsProc callback,IntPtr parameter){
            Passes++;
            for(int i=0;i<Table.Length;i++){
                Visits++;
                if(Fail && i>=Table.Length/2)return false;
                if(!callback((IntPtr)(i+1),parameter))return false;
            }
            return true;
        }
        internal static bool IsWindowVisible(IntPtr h){return Table[h.ToInt32()-1].Visible;}
        internal static IntPtr GetWindow(IntPtr h,uint kind){
            if(kind!=4)throw new ArgumentException();
            return Table[h.ToInt32()-1].Owned?(IntPtr)123:IntPtr.Zero;
        }
        internal static uint GetWindowThreadProcessId(IntPtr h,out uint pid){
            pid=(uint)Table[h.ToInt32()-1].Pid;return pid==0?0u:10u;
        }
    }
    internal class Process:IDisposable {
        internal static Process[] Rows;
        internal static int Disposed,Paths;
        internal int Id,SessionId=3;
        internal bool Denied;
        internal string FileName;
        internal Process MainModule{get{Paths++;if(Denied)throw new UnauthorizedAccessException();return this;}}
        internal IntPtr MainWindowHandle {
            get {
                // Model the Framework MainWindowFinder search. A direct loop deliberately
                // omits the native callback overhead for the baseline.
                Native.Passes++;
                for(int i=0;i<Native.Table.Length;i++){
                    Native.Visits++;
                    var w=Native.Table[i];
                    if(w.Pid==Id && !w.Owned && w.Visible)return (IntPtr)(i+1);
                }
                return IntPtr.Zero;
            }
        }
        internal static Process GetCurrentProcess(){return new Process();}
        internal static Action OnRead;
        internal static Process[] GetProcesses(){
            var action=OnRead;OnRead=null;
            if(action!=null)action();
            return Rows;
        }
        public void Dispose(){Disposed++;}
    }
    internal static class SuggestionReplay {
        static string[] expected;
        static void Fixture(int count,int windows,int active,int seed,bool unique=false) {
            var rand=new Random(seed);
            var rows=Process.Rows=new Process[count];
            var table=Native.Table=new Win[windows];
            for(int i=0;i<count;i++){
                string name="Editor"+(unique?i:i%29).ToString("D2");
                if(i==1)name="Removed";
                if(i==2)name="Discord";
                if(i==3)name="brave";
                rows[i]=new Process{Id=i+1,FileName=@"C:\Apps\"+name+".exe",Denied=i==4,SessionId=i%5==0?4:3};
            }
            for(int i=0;i<windows;i++){
                int pid=i<active?(seed==99?i+1:rand.Next(count+3)):rand.Next(count+3);
                table[i]=new Win(pid,i<active||i%3==1,i>=active&&i%3==1);
            }
            for(int i=windows-1;i>0;i--){int j=rand.Next(i+1);var tmp=table[i];table[i]=table[j];table[j]=tmp;}
            Catalog.Saved(@"C:\Apps\Editor06.exe");
            var allowed=new HashSet<int>(table.Where(w=>w.Visible&&!w.Owned).Select(w=>w.Pid));
            expected=rows.Where(p=>p.SessionId==3&&!p.Denied&&allowed.Contains(p.Id))
              .Select(p=>p.FileName).Where(path=>!path.EndsWith("Discord.exe")&&!path.EndsWith("Removed.exe")&&!path.EndsWith("Editor06.exe"))
              .Distinct().OrderBy(Catalog.Display).Take(8).ToArray();
        }
        static void Check(){
            Process.Disposed=Process.Paths=Native.Passes=Native.Visits=File.Reads=0;
            var actual=Catalog.Suggestions().ToArray();
            if(!actual.SequenceEqual(expected)||Process.Disposed!=Process.Rows.Length+1)
                throw new Exception("wrong suggestions or disposal");
        }
        static void Run(string tag,int count,int windows,int active,int repeats){
            Fixture(count,windows,active,99,tag=="distinct");
            for(int i=0;i<5;i++)Check();
            var times=new long[repeats];
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            long bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            for(int i=0;i<repeats;i++){
                long start=Stopwatch.GetTimestamp();Check();
                times[i]=Stopwatch.GetTimestamp()-start;
            }
            bytes=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-bytes;
            Array.Sort(times);
            Console.WriteLine("{0},{1},{2},{3},{4},{5:F3},{6:F3},{7},{8},{9},{10},{11}",
                tag,count,windows,active,repeats,times[(repeats-1)/2]*1e6/Stopwatch.Frequency,
                times[(int)Math.Ceiling(.95*repeats)-1]*1e6/Stopwatch.Frequency,
                bytes/repeats,Native.Passes,Native.Visits,Process.Paths,File.Reads);
        }
        static void WindowChurn(){
            // Invalidate a cached owner before checking process metadata.
            // An alternate ownerless window for that PID must remain sufficient.
            for(int test=0;test<5;test++){
                var path=@"C:\Apps\NewApp.exe";
                Process.Rows=new[]{new Process{Id=19,SessionId=3,FileName=path}};
                Native.Table=new[]{new Win(19,true,false),new Win(19,test==3,false)};
                Process.OnRead=delegate{
                    if(test==0)Native.Table[0].Pid=20;   // handle recycled to another PID
                    if(test==1)Native.Table[0].Owned=true;
                    if(test>=2)Native.Table[0].Visible=false;
                    if(test==4)Process.Rows[0].Denied=true;
                };
                expected=test==3?new[]{path}:new string[0];
                Check();
            }
        }
        static void Main(){
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            AppDomain.MonitoringIsEnabled=true;
            WindowChurn();
            var rand=new Random(11);
            for(int i=0;i<120;i++){
                int count=rand.Next(200),windows=rand.Next(300);
                Fixture(count,windows,rand.Next(Math.Min(count,windows)+1),i);
                Native.Fail=true;Check();Native.Fail=false;Check();
            }
            Console.WriteLine("scenario,pids,windows,visible,repeats,p50_us,p95_us,allocated_bytes,window_passes,visits,module_reads,file_checks");
            Run("tiny",15,9,4,700);
            Run("desktop",300,250,21,300);
            Run("busy",1200,1000,55,100);
            Run("hidden",4000,2000,0,26);
            Run("all-visible",300,300,300,80);
            Run("distinct",300,300,300,80);
        }
    }
}
