// .NET Framework test fixture. Managed mocks stand in for Core Audio. Only our own
// benchmark processes are queried. No device, playback or settings APIs run.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using QuickMenu;

namespace QuickMenu {
    internal static partial class Audio {
        sealed class Fixture:Device,Manager,Sessions {
            internal Stream[] Items;
            public int Activate(ref Guid iid,uint flags,IntPtr options,out object service){
                if(iid!=typeof(Manager).GUID)throw new InvalidOperationException();
                service=this;return 0;
            }
            public void OpenPropertyStore(){throw new NotSupportedException();}
            public int GetId(out string id){throw new NotSupportedException();}
            public int GetState(out uint state){throw new NotSupportedException();}
            public void GetAudioSessionControl(){throw new NotSupportedException();}
            public void GetSimpleAudioVolume(){throw new NotSupportedException();}
            public void GetSessionEnumerator(out Sessions list){list=this;}
            public void GetCount(out int count){count=Items.Length;}
            public void GetSession(int index,out object control){control=Items[index];}
        }
        sealed class Stream:Session,Simple {
            internal uint Pid;
            internal int State=1;
            internal bool SystemSound,Fail;
            internal string Id=@"C:\Synthetic\Edge.exe%a";
            internal float Value=.7f;
            internal bool Muted;
            public void GetState(out int state){state=State;}
            public void GetDisplayName(){throw new NotSupportedException();}
            public void SetDisplayName(){throw new NotSupportedException();}
            public void GetIconPath(){throw new NotSupportedException();}
            public void SetIconPath(){throw new NotSupportedException();}
            public void GetGroupingParam(){throw new NotSupportedException();}
            public void SetGroupingParam(){throw new NotSupportedException();}
            public void Register(){throw new NotSupportedException();}
            public void Unregister(){throw new NotSupportedException();}
            public void GetSessionIdentifier(out string id){id=Id;}
            public void GetSessionInstanceIdentifier(){throw new NotSupportedException();}
            public int GetProcessId(out uint pid){pid=Pid;return Fail?-1:0;}
            public int IsSystemSoundsSession(){return SystemSound?0:1;}
            public void SetMasterVolume(float value,ref Guid context){throw new NotSupportedException();}
            public void GetMasterVolume(out float value){value=Value;}
            public void SetMute(bool value,ref Guid context){throw new NotSupportedException();}
            public void GetMute(out bool muted){muted=Muted;}
        }
        static readonly Action<Bank,Device> Load=(Action<Bank,Device>)Delegate.CreateDelegate(
            typeof(Action<Bank,Device>),typeof(Bank).GetMethod("LoadSessions",BindingFlags.NonPublic|BindingFlags.Instance));
        // The test uses managed mocks exclusively. Do not run the COM-release path on them.
        internal static void Exercise(int[] pids,int count,int n,bool unique){
            var device=new Fixture{Items=Enumerable.Range(0,count).Select(i=>new Stream{
                Id=@"C:\Synthetic\AudioApp.exe%"+(unique?i:i%pids.Length),
                Pid=(uint)pids[i%pids.Length],Value=i==count-1?.9f:.2f,Muted=i!=0,State=i==0?1:0
            }).ToArray()};
            var times=new double[n];
            for(int i=-3;i<n;i++){
                var bank=new Bank(new Level[0]);
                long start=Stopwatch.GetTimestamp();
                Load(bank,device);
                if(i>=0)times[i]=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
                if(count==0){if(bank.Rows.Count!=0)throw new InvalidOperationException();continue;}
                var row=bank.Rows.Values.Single();
                if(row.Key!=row.Executable || String.IsNullOrEmpty(row.Executable) || row.Percent!=90 ||
                   !row.Active || row.Muted || !row.Streams.SequenceEqual(device.Items) ||
                   row.Name!=Metrics.AppName(System.IO.Path.GetFileNameWithoutExtension(row.Executable)))
                   throw new InvalidOperationException("App grouping changed");
            }
            Array.Sort(times);
            Console.WriteLine("{0},{1},{2},{3},{4:F5},{5:F5}",count,Math.Min(count,pids.Length),unique?"unique":"per_pid",n,
                times[n/2],times[(int)Math.Ceiling(n*.95)-1]);
        }
        internal static void Check(int pid){
            var device=new Fixture{Items=new[]{
                new Stream{Pid=(uint)pid},new Stream{Pid=(uint)pid,State=2},new Stream{Pid=(uint)pid,Fail=true},
                new Stream{SystemSound=true},new Stream{SystemSound=true,Muted=true},
                new Stream{Muted=true},new Stream{Muted=true,Value=.9f},new Stream{Id=null},
                new Stream{Id="invalid"},new Stream{Id=@"C:\Synthetic\Other.exe%y",State=0},
                new Stream{Pid=uint.MaxValue,Id=@"C:\Synthetic\Unknown.exe%a"},
                new Stream{Pid=(uint)pid,Id=null},new Stream{Pid=(uint)pid,Id=""},
                new Stream{Pid=(uint)pid,Id="different"},

            }};
            var bank=new Bank(new Level[0]);Load(bank,device);
            if(bank.Rows.Count!=5 || bank.Rows[device.Items[10].Id].Streams.Count!=1 || bank.Rows["#system"].Streams.Count!=2 || bank.Rows["#system"].Muted ||
               !bank.Rows[device.Items[5].Id].Muted || bank.Rows[device.Items[5].Id].Percent!=90 ||
               bank.Rows[device.Items[9].Id].Active || bank.Rows.Values.Sum(x=>x.Streams.Count)!=10)
                throw new InvalidOperationException("Session fallback changed");
            Console.Error.WriteLine("Session fallback, aggregation, expiry and system checks passed");
        }
    }
}
internal static class MixerScale {
    static void Main(string[] args){
        if(args.Length==1 && args[0]=="--helper"){Console.WriteLine("ready");Console.ReadLine();return;}
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var helpers=new List<Process>(); var pids=new List<int>();
        try{
            string exe;
            using(var p=Process.GetCurrentProcess()){pids.Add(p.Id);exe=p.MainModule.FileName;}
            Audio.Check(pids[0]);
            for(int i=1;i<6;++i){
                var child=Process.Start(new ProcessStartInfo(exe,"--helper"){UseShellExecute=false,
                        CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true});
                helpers.Add(child);
                if(child.StandardOutput.ReadLine()!="ready")throw new Exception("Helper unavailable");
                pids.Add(child.Id);
            }
            Console.WriteLine("sessions,processes,identifiers,iterations,p50_ms,p95_ms");
            foreach(var spec in new[]{new[]{0,1},new[]{1,1},new[]{6,6},new[]{6,2},new[]{24,6},new[]{24,6,1},new[]{64,1},new[]{64,1,1}}){
                Audio.Exercise(pids.Take(spec[1]).ToArray(),spec[0],41,spec.Length==3);
            }
        } finally {
            foreach(var child in helpers)using(child){child.StandardInput.Close();child.WaitForExit(3000);}
        }
    }
}
