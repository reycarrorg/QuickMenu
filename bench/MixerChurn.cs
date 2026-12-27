// Input to CheckMixerChurn.ps1. No device or process access.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Globalization;
internal sealed class Sim:IDisposable {
    internal static int State,Calls,Open;
    internal static int[] Sequence;
    internal static Sim GetProcessById(int pid){
        Calls++;
        if(State==2)throw new ArgumentException();
        if(State==3)throw new UnauthorizedAccessException();
        Open++;
        return new Sim();
    }
    public void Dispose(){Open--;}
    public Sim MainModule {get{if(State==4)throw new UnauthorizedAccessException();return this;}}
    public string ProcessName {get{return State==1?"Recycled":"Demo";}}
    public string FileName {get{return @"C:\Fake\"+ProcessName+".exe";}}
}
internal static class MixerChurn {
    static int issues,cases;
    static void Check(string label,int[] states,bool unique=false){
        var a=Prior.Audio.Case(states,unique);int earlier=Sim.Calls;
        var b=Proposed.Audio.Case(states,unique);
        bool same=a==b;
        if(!same)issues++;
        cases++;
        Console.WriteLine("{0},{1},{2},{3},{4}",label,states.Length,earlier,Sim.Calls,same);
    }
    public static int Main(){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var clock=Stopwatch.StartNew();
        Console.WriteLine("case,streams,original_process_reads,candidate_process_reads,same_rows");
        Check("stable",new[]{0,0,0});
        Check("restart_next_enumeration",new[]{1,1,1});
        Check("returned_after_restart",new[]{0,0});
        Check("first_denied_then_allowed",new[]{3,0});
        Check("first_missing_then_running",new[]{2,0});
        Check("first_module_denied_then_allowed",new[]{4,0});
        Check("first_volume_read_failure",new[]{5,0});
        Check("all_denied",new[]{3,3});
        Check("restart_different_identifiers",new[]{0,1},true);
        Check("exit_mid_pass",new[]{0,2});
        Check("permission_loss_mid_pass",new[]{0,3});
        Check("module_loss_mid_pass",new[]{0,4});
        Check("pid_reuse_mid_pass",new[]{0,1});
        Check("late_exit",Enumerable.Repeat(0,63).Concat(new[]{2}).ToArray());
        Check("first_volume_failure_then_exit",new[]{5,2});
        Console.Error.WriteLine("Cases={0} mismatches={1} elapsed_ms={2:F1}",cases,issues,clock.Elapsed.TotalMilliseconds);
        return issues==0?0:1;
    }
}
// MIXERTEST
namespace VARIANT {
    internal static partial class Audio {
        /* TEST FIXTURE */
        internal static string Case(int[] states,bool unique){
            Sim.Sequence=states;
            Sim.Calls=0;
            var dev=new Fixture{Items=Enumerable.Range(0,states.Length).Select(i=>new Stream {
                Pid=123, Fail=false, SystemSound=false, Id=@"C:\Fake\Demo.exe%"+(unique?i:0),
                Muted=i==0,State=i==0?0:1,Value=i==0?.1f:.9f
            }).ToArray()};
            var bank=new Bank(new Level[0]);Load(bank,dev);
            if(Sim.Open!=0)throw new Exception("Mock process handle leaked");
            return String.Join("|",bank.Keys.Select(k=>{var r=bank.Rows[k];return String.Join(",",new[]{
                r.Key,r.Name,r.Executable,r.Percent.ToString(),r.Muted.ToString(),r.Active.ToString(),r.Streams.Count.ToString()});}));
        }
    }
}
