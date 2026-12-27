using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace QuickMenu {
    internal static partial class Audio {
        [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface Endpoint {
            void Register(); void Unregister(); void Channels(); void SetDb();
            void SetMasterVolumeLevelScalar(float value,ref Guid context);
            void GetDb(); void GetMasterVolumeLevelScalar(out float value);
            void SetChannelDb();void SetChannelScalar();void GetChannelDb();void GetChannelScalar();
            void SetMute([MarshalAs(UnmanagedType.Bool)]bool value,ref Guid context);
            void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
        }
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Manager {
            void GetAudioSessionControl();void GetSimpleAudioVolume();
            void GetSessionEnumerator(out Sessions list);
        }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Sessions {
            void GetCount(out int count);
            void GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object control);
        }
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Session {
            void GetState(out int state);
            void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();
            void GetGroupingParam();void SetGroupingParam();void Register();void Unregister();
            void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
            void GetSessionInstanceIdentifier();
            [PreserveSig] int GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
        }
        [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface Simple {
            void SetMasterVolume(float value,ref Guid context);
            void GetMasterVolume(out float value);
            void SetMute([MarshalAs(UnmanagedType.Bool)]bool value,ref Guid context);
            void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
        }
        internal sealed class Level {
            internal string Key,Name,Executable;
            internal bool Muted,Active;
            internal int Percent;
            internal Endpoint Output;
            internal List<Simple> Streams=new List<Simple>();
            internal static float Scalar(int value) {return Math.Min(100,Math.Max(0,value))/100f;}
            internal static int Number(float value) {return (int)Math.Round(Math.Max(0,Math.Min(1,value))*100);}
            internal void ReadEndpoint() {
                float value;bool mute;
                Output.GetMasterVolumeLevelScalar(out value);Output.GetMute(out mute);
                Percent=Number(value);Muted=mute;
            }
            internal void Set(int percent) {
                var context=Guid.Empty;float v=Scalar(percent);
                if(Output!=null)Output.SetMasterVolumeLevelScalar(v,ref context);
                else foreach(var stream in Streams)stream.SetMasterVolume(v,ref context);
                Percent=Number(v);
            }
            internal void Mute(bool value) {
                var context=Guid.Empty;
                if(Output!=null)Output.SetMute(value,ref context);
                else foreach(var stream in Streams)stream.SetMute(value,ref context);
                Muted=value;
            }
        }
        internal sealed class Bank:IDisposable {
            internal readonly string DeviceId;
            readonly bool masterOnly;
            internal bool RefreshMaster() {
                // Let the normal rebinding path release any session objects, even on a silent output.
                Level row;
                if(!masterOnly || !Rows.TryGetValue("@",out row))return false;
                try {row.ReadEndpoint();return true;}
                catch(COMException){return false;}
                catch(InvalidComObjectException){return false;}
                catch(UnauthorizedAccessException){return false;}
            }
            internal readonly Dictionary<string,Level> Rows=new Dictionary<string,Level>(StringComparer.OrdinalIgnoreCase);
            readonly List<object> owned=new List<object>();
            internal string[] Keys {get {return Rows.Keys.OrderBy(k=>k=="@"?"":Rows[k].Name,StringComparer.OrdinalIgnoreCase).ThenBy(k=>k).ToArray();}}
            internal Bank(params Level[] examples) {
                DeviceId="Test device";
                foreach(var row in examples)Rows.Add(row.Key,row);
            }
            T Bind<T>(Device d) {
                var id=typeof(T).GUID;object service;
                Marshal.ThrowExceptionForHR(d.Activate(ref id,23,IntPtr.Zero,out service));
                owned.Add(service);return (T)service;
            }
            internal Bank(string id,bool includeSessions) {
                masterOnly=!includeSessions;
                DeviceId=id;Devices devices=null;Device dev=null;
                try {
                    devices=(Devices)new DeviceEnumerator();
                    Marshal.ThrowExceptionForHR(devices.GetDevice(id,out dev));
                    var level=new Level{Key="@",Name="Output volume",Output=Bind<Endpoint>(dev),Active=true};
                    level.ReadEndpoint();Rows["@"]=level;
                    if(includeSessions)LoadSessions(dev);
                } catch {Dispose();throw;}
                finally {Release(dev);Release(devices);}
            }
            sealed class ResolvedApp {
                internal string Identifier,Name,Executable;
            }
            void LoadSessions(Device dev) {
                var manager=Bind<Manager>(dev);
                Sessions sessions;manager.GetSessionEnumerator(out sessions);owned.Add(sessions);
                int count;sessions.GetCount(out count);
                // Multiple streams can describe the same app. Reuse only successful
                // lookups with matching PID and session ID during this enumeration.
                var apps=count>1?new Dictionary<uint,ResolvedApp>():null;
                for(int i=0;i<count;i++)try {
                    object o;sessions.GetSession(i,out o);owned.Add(o);
                    var ctl=(Session)o;int state;ctl.GetState(out state);
                    if(state==2)continue;
                    var stream=(Simple)o; uint pid;
                    if(ctl.GetProcessId(out pid)<0)continue;
                    string key,name,executable=null;
                    if(ctl.IsSystemSoundsSession()==0) {key="#system";name="System sounds";}
                    else {
                        string identifier;ctl.GetSessionIdentifier(out identifier);
                        name="";key="";
                        ResolvedApp app;
                        if(apps!=null && apps.TryGetValue(pid,out app) && app.Identifier==identifier) {
                            name=app.Name;key=executable=app.Executable;
                        } else if(pid!=0)try {
                            using(var p=Process.GetProcessById((int)pid)) {
                                name=Metrics.AppName(p.ProcessName);
                                try{key=executable=p.MainModule.FileName;}catch{key="pid:"+pid;}
                            }
                            if(apps!=null && !String.IsNullOrWhiteSpace(identifier) &&
                                !String.IsNullOrWhiteSpace(name) && !String.IsNullOrWhiteSpace(executable))
                                apps[pid]=new ResolvedApp{Identifier=identifier,Name=name,Executable=executable};
                        }catch{}
                        if(String.IsNullOrWhiteSpace(name)) {
                            // The audio engine can outlive a process. Only the executable basename is shown.
                            int end=(identifier??"").IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
                            if(end<=0)continue;
                            string part=identifier.Substring(0,end);
                            name=Metrics.AppName(part.Substring(part.LastIndexOf('\\')+1));
                            if(name.Length>60 || name.Length==0)continue;
                            key=identifier;
                        }
                    }
                    float value;bool mute;stream.GetMasterVolume(out value);stream.GetMute(out mute);
                    Level row;
                    if(!Rows.TryGetValue(key,out row)) {
                        row=new Level{Key=key,Name=name,Executable=executable,Muted=true};Rows.Add(key,row);
                    }
                    row.Streams.Add(stream);row.Muted&=mute;
                    row.Percent=Math.Max(row.Percent,Level.Number(value));row.Active|=state==1;
                }catch(COMException){}catch(InvalidCastException){}catch(ArgumentException){}
            }
            public void Dispose() {
                for(int i=owned.Count-1;i>=0;i--)Release(owned[i]);
                owned.Clear();Rows.Clear();
            }
        }
    }
}
