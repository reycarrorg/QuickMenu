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
        internal static uint SelectTarget(uint last,uint id,uint menu,bool shellOrMissing){
            if(shellOrMissing)return 0;
            return id==menu?last:id;
        }
        internal static uint Foreground(uint last){
            var window=GetForegroundWindow();
            bool shellOrMissing=window==IntPtr.Zero || window==GetShellWindow();
            uint id=0;
            if(!shellOrMissing)GetWindowThreadProcessId(window,out id);
            return SelectTarget(last,id,self,shellOrMissing);
        }
        internal static int Parse(string line){
            double value;
            return line!=null && line.StartsWith("FPS ",StringComparison.Ordinal) &&
                double.TryParse(line.Substring(4),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) &&
                value>0 && value<=9999?Math.Max(1,(int)Math.Round(value,MidpointRounding.AwayFromZero)):-1;
        }
        // Keep a sample and its age tied to one PID. A null reply ends this collector session.
        internal struct Reading {
            internal readonly uint Target;
            internal readonly int Fps;
            readonly long sampledAt;
            internal Reading(uint target):this(target,-1,0){}
            Reading(uint target,int fps,long now){Target=target;Fps=fps;sampledAt=now;}
            internal Reading Select(uint current){
                return current!=0 && current==Target?this:new Reading(current);
            }
            internal Reading? Reply(uint current,string line,long now){
                if(line==null || line.StartsWith("ERROR ",StringComparison.Ordinal))return null;
                // A response for the previous app must never follow focus to the new app.
                if(current!=Target || current==0)return new Reading(current);
                int fps=Parse(line);
                if(fps>0)return new Reading(current,fps,now);
                return now-sampledAt<1800?this:new Reading(current);
            }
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
            var reading=new Reading(initial);
            var clock=Stopwatch.StartNew();
            var token=stop.Token;
            while(!token.IsCancellationRequested){
                using(var child=new Process()){
                    bool launched=false;
                    try{
                        child.StartInfo=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,
                            WorkingDirectory=folder,RedirectStandardInput=true,RedirectStandardOutput=true};
                        while(!token.IsCancellationRequested){
                            uint id=Foreground(reading.Target);
                            var selected=reading.Select(id);
                            if(selected.Fps!=reading.Fps)publish(selected.Fps);
                            reading=selected;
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
                            var reply=reading.Reply(Foreground(id),read.Result,clock.ElapsedMilliseconds);
                            if(!reply.HasValue)break;
                            if(reply.Value.Fps!=reading.Fps && !token.IsCancellationRequested)publish(reply.Value.Fps);
                            reading=reply.Value;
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
                reading=new Reading(reading.Target);publish(-1);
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
