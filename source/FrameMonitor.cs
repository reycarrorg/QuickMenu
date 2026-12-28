using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace QuickMenu {
    // One background reader for the detached Metrics panel.
    // The native collector only returns the requested PID's average render FPS.
    internal sealed class FrameMonitor {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint id);
        static readonly uint self=CurrentId();
        static uint CurrentId(){using(var p=Process.GetCurrentProcess())return (uint)p.Id;}
        internal static uint Foreground(uint last){
            var window=GetForegroundWindow();
            if(window==IntPtr.Zero || window==GetShellWindow())return 0;
            uint id;
            GetWindowThreadProcessId(window,out id);
            return id==self?last:id;
        }
        internal static int Parse(string line){
            double value;
            return line!=null && line.StartsWith("FPS ",StringComparison.Ordinal) &&
                double.TryParse(line.Substring(4),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) &&
                value>0 && value<=9999?Math.Max(1,(int)Math.Round(value,MidpointRounding.AwayFromZero)):-1;
        }
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly Action<int> publish;
        readonly uint initial;
        internal FrameMonitor(uint target,Action<int> changed){initial=target;publish=changed;}
        internal void Begin(){Task.Run((Action)Watch);}
        internal void End(){stop.Cancel();}
        void Watch(){
            string folder=AppDomain.CurrentDomain.BaseDirectory;
            string exe=Path.Combine(folder,"QuickMenu-FPS.exe");
            if(!File.Exists(exe))return;
            uint target=initial;
            int displayed=-1;
            var freshness=new Stopwatch();
            var token=stop.Token;
            while(!token.IsCancellationRequested){
                using(var child=new Process()){
                    bool launched=false;
                    try{
                        child.StartInfo=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,
                            WorkingDirectory=folder,RedirectStandardInput=true,RedirectStandardOutput=true};
                        while(!token.IsCancellationRequested){
                            uint id=Foreground(target);
                            if(id!=target || id==0){
                                if(displayed!=-1){displayed=-1;publish(-1);}
                                target=id;freshness.Reset();
                            }
                            if(id==0){if(token.WaitHandle.WaitOne(300))break;continue;}
                            if(!launched){
                                launched=child.Start();
                                if(!launched)break;
                                child.StandardInput.NewLine="\n";
                            }
                            child.StandardInput.WriteLine(id.ToString(CultureInfo.InvariantCulture));
                            child.StandardInput.Flush();
                            var read=child.StandardOutput.ReadLineAsync();
                            if(!read.Wait(3000,token))break;
                            string line=read.Result;
                            if(line==null || line.StartsWith("ERROR ",StringComparison.Ordinal))break;
                            int fps=Parse(line);
                            if(fps>0)freshness.Restart();
                            if(fps<0 && freshness.IsRunning && freshness.ElapsedMilliseconds<1800)fps=displayed;
                            // If Quick Menu takes focus before the next poll, keep the
                            // latest observed app (or no app), never the stale request PID.
                            uint current=Foreground(id);
                            if(current!=id){target=current;freshness.Reset();fps=-1;}
                            if(fps!=displayed && !token.IsCancellationRequested){publish(fps);displayed=fps;}
                            if(token.WaitHandle.WaitOne(300))break;
                        }
                    }catch(OperationCanceledException){return;}
                    catch(IOException){}catch(InvalidOperationException){}catch(AggregateException){}
                    catch(System.ComponentModel.Win32Exception){return;}
                    catch(UnauthorizedAccessException){return;}
                    finally{
                        if(launched){
                            try{child.StandardInput.Close();}catch{}
                            // Only this child is owned by Quick Menu. Give its session time to release.
                            try{if(!child.WaitForExit(2500))child.Kill();}catch{}
                        }
                    }
                }
                if(token.IsCancellationRequested)break;
                freshness.Reset();displayed=-1;publish(-1);
                if(token.WaitHandle.WaitOne(10000))break;
            }
        }
    }

    internal partial class Palette {
        FrameMonitor frames;
        uint recentTarget;
        int lastFps=-1;
        void WatchFrames(bool enable){
            if(testing || AppData.Isolated || compact!=Compact.Metrics)return;
            if(!enable){
                var previous=frames;frames=null;lastFps=-1;
                if(previous!=null)previous.End();
                return;
            }
            if(frames!=null){PaintFps(lastFps);return;}
            FrameMonitor reader=null;
            reader=new FrameMonitor((mainMenu??this).recentTarget,delegate(int value){
                if(Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(frames!=reader)return;
                    lastFps=value;PaintFps(value);
                }));
            });
            frames=reader;reader.Begin();
        }
    }
}
