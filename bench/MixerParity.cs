// Read-only playback endpoint probe. Never logs or saves names, IDs, volume or paths.
// Compile original and proposed sources into isolated namespaces for an alternating comparison.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Proposed {
    internal static partial class Audio {
        public static int[] Census(string endpoint) {
            var found=new Dictionary<uint,string>();
            int streams=0, eligible=0, repeated=0, errors=0, system=0;
            var all=new List<object>();
            try {
                var d=(Devices)new DeviceEnumerator();all.Add(d);
                Device dev;Marshal.ThrowExceptionForHR(d.GetDevice(endpoint,out dev));all.Add(dev);
                var m=typeof(Manager).GUID;object obj;
                Marshal.ThrowExceptionForHR(dev.Activate(ref m,23,IntPtr.Zero,out obj));all.Add(obj);
                var manager=(Manager)obj;
                Sessions sessions;manager.GetSessionEnumerator(out sessions);all.Add(sessions);
                int count;sessions.GetCount(out count);
                for(int i=0;i<count;i++)try {
                    object o;sessions.GetSession(i,out o);all.Add(o);
                    var s=(Session)o;int state;s.GetState(out state);
                    if(state==2)continue;
                    uint pid;if(s.GetProcessId(out pid)<0){errors++;continue;}
                    if(s.IsSystemSoundsSession()==0){system++;continue;}
                    streams++;
                    string id;s.GetSessionIdentifier(out id);
                    if(pid==0 || String.IsNullOrWhiteSpace(id))continue;
                    eligible++;
                    string prior;
                    if(found.TryGetValue(pid,out prior) && id==prior)repeated++;
                    found[pid]=id;
                } catch(COMException){errors++;} catch(InvalidCastException){errors++;}
                return new[]{streams,eligible,repeated,errors,system};
            } finally {for(int i=all.Count-1;i>=0;i--)Release(all[i]);}
        }
    }
}
internal static class MixerParity {
    // Use equality only in memory. Compare shell identity, row order, aggregation and session states.
    static object[] Read(string endpoint,bool useNew,List<double> timings){
        long t=Stopwatch.GetTimestamp();
        object[] rows;
        if(useNew) {
            using(var b=new Proposed.Audio.Bank(endpoint,true)){
                rows=b.Keys.Select(k=>{var r=b.Rows[k];
                    return (object)new {r.Name,r.Key,r.Executable,r.Percent,r.Muted,r.Active,r.Streams.Count};}).ToArray();
            }
        }else {
            using(var b=new Prior.Audio.Bank(endpoint,true)){
                rows=b.Keys.Select(k=>{var r=b.Rows[k];
                    return (object)new {r.Name,r.Key,r.Executable,r.Percent,r.Muted,r.Active,r.Streams.Count};}).ToArray();
            }
        }
        if(timings!=null)timings.Add((Stopwatch.GetTimestamp()-t)*1000.0/Stopwatch.Frequency);
        return rows;
    }
    static double Quantile(List<double> t,double fraction){
        if(t.Count==0)return 0;
        return t.OrderBy(x=>x).ElementAt((int)Math.Ceiling(t.Count*fraction)-1);
    }
    [STAThread]
    static int Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;string stage="enumerate";
        try {
            int n=int.Parse(args[0]);bool gate=args[1]=="1";
            var devices=Prior.Audio.List().Select(x=>x.Id).ToArray();
            if(devices.Length==0){Console.WriteLine("No active audio endpoints");return 2;}
            int matched=0,churn=0,errors=0,repeated=0,unresolved=0,paused=0,sessionPairs=0;
            int min=int.MaxValue,max=0,system=0;
            var before=new List<double>();var after=new List<double>();
            stage="default";var endpoint=Prior.Audio.Current();
            stage="process";var process=Process.GetCurrentProcess();stage="session";
            int denied=0,other=0,bankDenied=0,observed=0,masterPairs=0;
            var eligible=new List<string>();
            foreach(var id in devices){
                stage="master";
                try {
                    using(var left=new Prior.Audio.Bank(id,false))
                    using(var right=new Proposed.Audio.Bank(id,false)){
                        var a=left.Rows["@"];var b=right.Rows["@"];
                        if(a.Muted==b.Muted && a.Percent==b.Percent)masterPairs++;
                    }
                }catch(Exception){other++;}
                stage="census";
                bool ok=false;
                try {Proposed.Audio.Census(id);ok=true;observed++;}
                catch(UnauthorizedAccessException){denied++;}
                catch(COMException){other++;}
                stage="bank";
                foreach(bool arm in new[]{false,true}) {
                    try{Read(id,arm,null);}
                    catch(UnauthorizedAccessException){ok=false;bankDenied++;}
                    catch(COMException){ok=false;other++;}
                }
                if(ok)eligible.Add(id);
            }
            Console.WriteLine("endpoints={0},master_match={1},census_ok={2},census_access_denied={3},bank_access_denied={4},other_errors={5}",devices.Length,masterPairs,observed,denied,bankDenied,other);
            if(eligible.Count==0)return 6;
            stage="cpu";TimeSpan cpu=process.TotalProcessorTime;stage="compare";
            for(int i=0;i<n;i++){
                foreach(var id in eligible)try {
                    var c=Proposed.Audio.Census(id);
                    min=Math.Min(min,c[0]);max=Math.Max(max,c[0]);
                    repeated+=c[2];sessionPairs+=c[1];unresolved+=c[3];system+=c[4];
                    object[] a,b;
                    if(i%2==0){a=Read(id,false,before);b=Read(id,true,after);}
                    else {b=Read(id,true,after);a=Read(id,false,before);}
                    if(a.SequenceEqual(b)){matched++;continue;}
                    var c1=Read(id,false,null);var c2=Read(id,true,null);
                    if(c1.SequenceEqual(c2))churn++;else errors++;
                }catch(COMException){errors++;}
                if(i+1<n)Thread.Sleep(160);
            }
            if(Prior.Audio.Current()!=endpoint)paused++;
            double used=(process.TotalProcessorTime-cpu).TotalMilliseconds;
            Console.WriteLine("devices,passes,matching_pairs,changed_pairs,errors,min_apps,max_apps,eligible_reads,repeat_candidates,session_errors,system_reads,endpoint_changed,baseline_p50_ms,candidate_p50_ms,baseline_p95_ms,candidate_p95_ms,cpu_ms");
            Console.WriteLine("{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12:F4},{13:F4},{14:F4},{15:F4},{16:F2}",
                eligible.Count,n,matched,churn,errors,min,max,sessionPairs,repeated,unresolved,system,paused,
                Quantile(before,.50),Quantile(after,.50),Quantile(before,.95),Quantile(after,.95),used);
            if(errors>0 || matched==0 || paused>0 || unresolved>0 || eligible.Count!=devices.Length || other>0)return 3;
            if(gate && repeated==0)return 4;
            return 0;
        }catch(Exception e){
            Console.Error.WriteLine("Audio probe blocked at "+stage+": "+e.GetType().Name+" "+e.HResult.ToString("X8"));return 5;
        }
    }
}
