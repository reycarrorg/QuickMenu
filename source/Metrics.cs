using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Globalization;

namespace QuickMenu {
    internal sealed class Usage {
        internal string Name;
        // Fractions of current use, not fractions of machine capacity.
        internal double[] Share={-1,-1,-1};
        internal long Bytes;
        internal int Instances;
    }
    internal sealed class Sample {
        internal double[] Load={-1,-1,-1};
        internal long RamUsed, RamTotal;
        internal string Engine="";
        internal bool GpuShares;
        internal Dictionary<string,Usage> Apps=new Dictionary<string,Usage>(StringComparer.OrdinalIgnoreCase);
        internal Usage Row(string name) {
            Usage row;
            if(!Apps.TryGetValue(name,out row))Apps.Add(name,row=new Usage{Name=name});
            return row;
        }
    }
    internal sealed class Metrics:IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Memory {
            public uint size,load;
            public long total,available,page,freePage,virt,freeVirt,unused;
        }
        [StructLayout(LayoutKind.Explicit,Size=96)] struct ProcessMemory {
            [FieldOffset(0)]public uint size;
            [FieldOffset(80)]public long resident;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h,out long start,out long end,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool K32GetProcessMemoryInfo(IntPtr h,ref ProcessMemory m,uint size);

        struct Stamp {internal long Start,Busy;}
        Dictionary<int,Stamp> previous=new Dictionary<int,Stamp>();
        long lastTotal,lastIdle;
        readonly GpuSample graphics=new GpuSample();
        readonly HashSet<string> watchedFiles,watchedNames;
        internal Metrics(params string[] paths) {
            watchedFiles=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);
            watchedNames=new HashSet<string>(paths.Select(System.IO.Path.GetFileNameWithoutExtension),StringComparer.OrdinalIgnoreCase);
        }
        internal static string AppName(string name) {
            switch(name.ToLowerInvariant()) {
                case "discord": return "Discord";
                case "brave":return "Brave";
                case "msedge":return "Edge";
                case "chrome":return "Chrome";
                case "firefox":return "Firefox";
                case "upc":case "ubisoftconnect":case "ubisoftgamelauncher":case "ubisoftgamelauncher64":case "uplaywebcore":case "ubisoftextension":return "Ubisoft";
                case "steam":case "steamwebhelper":case "gameoverlayui":return "Steam";
                case "chatgpt":return "ChatGPT";
                case "obs64":return "OBS Studio";
                case "dwm":return "Desktop Window Manager";
                case "explorer":return "Windows Explorer";
                case "audiodg":return "Windows Audio";
                case "svchost":return "Windows services";
                case "quickmenu":return "Quick Menu";
                case "huntsmanlocal":return "Huntsman Local";
                default:return name;
            }
        }
        internal static double Share(double used,double total) {return total<=0?0:Math.Min(100,Math.Max(0,100*used/total));}
        static void Accumulate(Usage row,int i,double value) {row.Share[i]=Math.Max(0,row.Share[i])+value;}
        internal Sample Read(bool includeApps=true) {
            var sample=new Sample();
            long idle,kernel,user,elapsed=0,busy=0;
            if(GetSystemTimes(out idle,out kernel,out user)) {
                long total=kernel+user;
                if(lastTotal>0 && total>lastTotal) {
                    elapsed=total-lastTotal;busy=Math.Max(0,elapsed-(idle-lastIdle));
                    sample.Load[0]=Share(busy,elapsed);
                }
                lastTotal=total;lastIdle=idle;
            }
            var ram=new Memory{size=64};
            if(GlobalMemoryStatusEx(ref ram)) {
                sample.RamTotal=ram.total;sample.RamUsed=ram.total-ram.available;
                sample.Load[1]=Share(sample.RamUsed,ram.total);
            }
            if(!includeApps){
                // Invalidate deltas if per-app sampling resumes on this same meter.
                previous.Clear();
                graphics.Fill(sample,null);
                return sample;
            }
            var procNames=new Dictionary<int,string>();
            var stamps=new Dictionary<int,Stamp>();
            foreach(var p in Process.GetProcesses())using(p) {
                IntPtr h=IntPtr.Zero;
                try {
                    int pid=p.Id;if(pid==0)continue;
                    string raw=p.ProcessName;
                    var name=AppName(raw);
                    if(watchedNames.Contains(raw))try{
                        string path=p.MainModule.FileName;
                        if(watchedFiles.Contains(path))name=path;
                    }catch{}
                    procNames[pid]=name;
                    var row=sample.Row(name);row.Instances++;
                    h=OpenProcess(0x1000,false,pid);
                    if(h==IntPtr.Zero)continue;
                    var m=new ProcessMemory{size=96};
                    if(K32GetProcessMemoryInfo(h,ref m,m.size) && m.resident>=0 && sample.RamUsed>0) {
                        row.Bytes+=m.resident; Accumulate(row,1,m.resident);
                    }
                    long born,ended,k,u;
                    if(GetProcessTimes(h,out born,out ended,out k,out u)) {
                        var stamp=new Stamp{Start=born,Busy=k+u};stamps[pid]=stamp;
                        Stamp last;
                        if(elapsed>0 && previous.TryGetValue(pid,out last) && born==last.Start)
                            Accumulate(row,0,Math.Max(0,stamp.Busy-last.Busy));
                    }
                } catch(InvalidOperationException){} catch(System.ComponentModel.Win32Exception){}
                finally {if(h!=IntPtr.Zero)CloseHandle(h);}
            }
            previous=stamps;
            // Small sampling skew is possible when processes start or exit inside a sample.
            double denominator=Math.Max((double)busy,sample.Apps.Values.Sum(x=>Math.Max(0,x.Share[0])));
            foreach(var row in sample.Apps.Values) {
                if(row.Share[0]>=0)row.Share[0]=Share(row.Share[0],denominator);
                if(row.Share[1]>=0)row.Share[1]=Share(row.Share[1],sample.RamUsed);
            }
            graphics.Fill(sample,procNames);
            return sample;
        }
        public void Dispose(){graphics.Dispose();}
    }

    internal sealed class GpuSample:IDisposable {
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQuery(string data,IntPtr context,out IntPtr handle);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query,string path,IntPtr context,out IntPtr handle);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddCounter(IntPtr query,string path,IntPtr context,out IntPtr handle);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter,uint format,ref uint size,out uint count,IntPtr data);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        [StructLayout(LayoutKind.Explicit,Size=24)] struct Count {
            [FieldOffset(0)]internal IntPtr key;
            [FieldOffset(8)]internal uint status;
            [FieldOffset(16)]internal double value;
        }
        // NVML is optional. Restrict dynamic loading to the Windows driver location.
        [StructLayout(LayoutKind.Sequential)] struct Rates {public uint gpu,memory;}
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern int nvmlInit_v2();
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Rates rates);
        [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.System32)]static extern int nvmlShutdown();
        IntPtr query,counter,card;
        bool started,nvTried,nvReady;
        int samples;
        internal sealed class Engine {
            internal string Name;
            internal double Sum;
            internal Dictionary<int,double> ByPid=new Dictionary<int,double>();
        }
        // PDH normally supplies unsigned decimal PIDs. Preserve TryParse semantics for
        // unusual input while avoiding a substring on each ordinary counter.
        static bool ReadPid(string key,int end,out int pid) {
            pid=0;
            for(int i=4;i<end;i++){
                int digit=key[i]-'0';
                if((uint)digit>9 || pid>214748363)return int.TryParse(key.Substring(4,end-4),out pid);
                pid=pid*10+digit;
            }
            return true;
        }
        internal static void Add(Dictionary<string,Engine> engines,string key,double value,bool includeApps=true) {
            if(String.IsNullOrEmpty(key)||!key.StartsWith("pid_",StringComparison.OrdinalIgnoreCase)||value<0||double.IsNaN(value)||double.IsInfinity(value))return;
            int end=key.IndexOf('_',4),kind=key.IndexOf("_engtype_",StringComparison.OrdinalIgnoreCase);
            int pid;if(end<5 || kind<end || !ReadPid(key,end,out pid))return;
            Engine engine=null;
            // A typical adapter has just a few engines repeated across hundreds of
            // processes. Compare slices directly, bounding the linear search.
            if(engines.Count<=16)foreach(var pair in engines){
                if(pair.Key.Length==kind-end && string.CompareOrdinal(key,end,pair.Key,0,kind-end)==0){
                    engine=pair.Value;break;
                }
            }
            if(engine==null){
                string name=key.Substring(end,kind-end);
                if(!engines.TryGetValue(name,out engine))engines[name]=engine=new Engine{Name=key.Substring(kind+9).Split('#')[0]};
            }
            if(value==0)return;
            engine.Sum+=value;
            if(!includeApps)return;
            double old;engine.ByPid.TryGetValue(pid,out old);engine.ByPid[pid]=old+value;
        }
        internal static bool Assign(Sample sample,Dictionary<int,string> apps,IEnumerable<Engine> engines) {
            Engine peak=null;
            foreach(Engine e in engines)if(peak==null || e.Sum>peak.Sum)peak=e;
            if(peak==null)return false;
            sample.Load[2]=Math.Min(100,peak.Sum);
            sample.Engine=peak.Name;
            if(apps==null)return true;
            sample.GpuShares=true;
            foreach(var a in sample.Apps.Values)a.Share[2]=0;
            foreach(var part in peak.ByPid) {
                string name;if(!apps.TryGetValue(part.Key,out name))continue;
                var row=sample.Row(name);
                row.Share[2]=Math.Min(100,Math.Max(0,row.Share[2])+Metrics.Share(part.Value,peak.Sum));
            }
            return true;
        }
        bool FromWindows(Sample sample,Dictionary<int,string> apps) {
            if(!started) {
                started=true;
                if(PdhOpenQuery(null,IntPtr.Zero,out query)!=0)return false;
                const string path=@"\GPU Engine(*)\Utilization Percentage";
                if(PdhAddEnglishCounter(query,path,IntPtr.Zero,out counter)!=0 &&
                   PdhAddCounter(query,path,IntPtr.Zero,out counter)!=0){counter=IntPtr.Zero;return false;}
            }
            if(counter==IntPtr.Zero)return false;
            if(PdhCollectQueryData(query)!=0){samples=0;return false;}
            if(++samples<2)return false;
            uint size=0,count;
            uint status=PdhGetFormattedCounterArray(counter,0x8200,ref size,out count,IntPtr.Zero);
            if((status!=0x800007D2 && status!=0)||size==0 || size>32*1024*1024)return false;
            var buf=Marshal.AllocHGlobal((int)size);
            var engines=new Dictionary<string,Engine>(StringComparer.OrdinalIgnoreCase);
            try {
                if(PdhGetFormattedCounterArray(counter,0x8200,ref size,out count,buf)!=0 || count>size/24)return false;
                for(int i=0;i<count;i++) {
                    var c=(Count)Marshal.PtrToStructure(IntPtr.Add(buf,i*24),typeof(Count));
                    if(c.status==0 || c.status==1)Add(engines,Marshal.PtrToStringUni(c.key),c.value,apps!=null);
                }
            } finally {Marshal.FreeHGlobal(buf);}
            return Assign(sample,apps,engines.Values);
        }
        internal void Fill(Sample sample,Dictionary<int,string> apps) {
            try {if(FromWindows(sample,apps))return;} catch(Exception){}
            if(samples==1 && counter!=IntPtr.Zero)return;
            try {
                if(!nvTried) {
                    nvTried=true;
                    nvReady=nvmlInit_v2()==0;
                    if(nvReady && nvmlDeviceGetHandleByIndex_v2(0,out card)!=0)card=IntPtr.Zero;
                }
                Rates rates;
                if(card!=IntPtr.Zero && nvmlDeviceGetUtilizationRates(card,out rates)==0 && rates.gpu<=100) {
                    sample.Load[2]=rates.gpu;sample.Engine="NVIDIA";
                }
            }catch(Exception){}
        }
        public void Dispose() {
            if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;}
            if(nvReady) {try{nvmlShutdown();}catch{}nvReady=false;}
        }
    }
}
