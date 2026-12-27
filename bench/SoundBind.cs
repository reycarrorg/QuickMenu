// CheckSoundBind.ps1 injects the exact BindAudio body. Read-only endpoint work.
// No display, metadata logging, playback, volume modification or real app launch.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Linq;
namespace QuickMenu {
#if SYNTHETIC
    internal static class Audio {
        internal static bool Denied,Offline;
        internal static int Attempts,Opens,Live;
        internal class Level {public int Percent=55;public bool Muted=false;}
        internal class Bank:IDisposable{
            internal readonly Dictionary<string,Level> Rows=new Dictionary<string,Level>();
            internal Bank(string id,bool inspect){
                Opens++;
                if(inspect)Attempts++;
                if(Offline || (inspect&&Denied))throw new UnauthorizedAccessException();
                Live++;
                Rows["@"]=new Level();if(inspect)Rows["session"]=new Level();
            }
            public void Dispose(){Live--;}
        }
    }
#endif
    static class Master {internal static int Read(){throw new InvalidOperationException();}}
    internal class SoundBind {
        string mixDevice;bool? mixerAvailable;int knownStreams;
        bool testing=true;
        bool ExampleMode {get{return false;}}
        /* PROBE */
        Audio.Bank bank;
        Audio.Bank ExampleAudio(){throw new InvalidOperationException();}
        void Health(int status){throw new InvalidOperationException();}
        /* BIND */
        void Release(){if(bank!=null)bank.Dispose();bank=null;}
        static void Check(bool ok){if(!ok)throw new Exception("Binding mismatch");}
#if SYNTHETIC
        static void Matrix(bool deferred){
            foreach(bool denied in new[]{false,true}){
                var page=new SoundBind();
                Audio.Denied=denied;Audio.Opens=Audio.Attempts=0;
                page.BindAudio(null,false);Check(page.bank==null && Audio.Opens==0);
                page.BindAudio("A",false);
                Check(page.mixDevice=="A" && page.bank.Rows.ContainsKey("@") &&
                    Audio.Attempts==(deferred?0:1) && Audio.Opens==(deferred||!denied?1:2));
                if(deferred)Check(page.bank.Rows.Count==1);
                page.Release();
                int calls=Audio.Attempts;
                page.BindAudio("A",true);
                Check(Audio.Attempts==calls+1 && page.bank.Rows.ContainsKey("@") &&
                    page.mixerAvailable==!denied && page.knownStreams==(denied?0:1));
                page.Release();
                Audio.Denied=false;page.BindAudio("B",true);
                Check(page.mixDevice=="B" && page.mixerAvailable==true && page.knownStreams==1);
                page.Release();
                Audio.Offline=true;page.BindAudio("B",true);Check(page.bank==null && page.mixerAvailable==false);
                Audio.Offline=false;page.BindAudio("B",false);Check(page.bank.Rows.ContainsKey("@"));
                page.Release();
                page.BindAudio("B",true);Check(page.bank.Rows.ContainsKey("session"));
                page.Release();Check(Audio.Live==0);
            }
            Console.WriteLine("Synthetic no-device, first bind, denial, fallback, explicit mixer, switch and recovery passed.");
        }
#else
        static void Measure(int n,bool mixer) {
            string endpoint=Audio.Current();
            Check(endpoint!=null);
            int available=0;var timer=new double[n];var proc=Process.GetCurrentProcess();
            TimeSpan cpu=proc.TotalProcessorTime;
            for(int i=-2;i<n;i++){
                var p=new SoundBind();
                long t=Stopwatch.GetTimestamp();
                p.BindAudio(endpoint,mixer);
                long dt=Stopwatch.GetTimestamp()-t;
                Check(p.mixDevice==endpoint && p.bank!=null && p.bank.Rows.ContainsKey("@"));
                if(i>=0){timer[i]=dt*1e3/Stopwatch.Frequency;if(p.mixerAvailable==true)available++;}
                p.Release();
            }
            Check(Audio.Current()==endpoint);
            double duration=(proc.TotalProcessorTime-cpu).TotalMilliseconds;
            Array.Sort(timer);
            Console.WriteLine("{0},{1},{2},{3:F4},{4:F4},{5:F2}",mixer?"mixer":"plain",n,available,
                timer[(n-1)/2],timer[(int)Math.Ceiling(n*.95)-1],duration);
        }
#endif
        [STAThread]
        static int Main(string[] args){
            CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
            try{
#if SYNTHETIC
                Matrix(args[1]=="1");
#else
                Console.WriteLine("mode,samples,mixer_ready,p50_ms,p95_ms,cpu_with_warmup_ms");
                Measure(int.Parse(args[0]),false);
                Measure(int.Parse(args[0]),true);
#endif
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+" "+e.HResult.ToString("X8"));return 1;}
        }
    }
}
