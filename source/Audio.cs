using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QuickMenu {
    internal sealed class Output {
        internal string Id;
        string name,adapter;
        internal string Name {get{return String.IsNullOrWhiteSpace(name)?"Audio output":name;}set{name=value;}}
        internal string Adapter {get{return String.IsNullOrWhiteSpace(adapter)?"Windows audio":adapter;}set{adapter=value;}}
        internal bool IsHeadset { get { return (Name+" "+Adapter).IndexOf("head",StringComparison.OrdinalIgnoreCase) >= 0 || Adapter.IndexOf("PRO X",StringComparison.OrdinalIgnoreCase)>=0; } }
        internal bool IsSpeakers { get { return Name.StartsWith("Speakers",StringComparison.OrdinalIgnoreCase) && !IsHeadset; } }
        internal string Symbol { get { return IsHeadset?"headset":IsSpeakers?"desktopSpeaker":"screen"; } }
        internal string Label { get { return IsHeadset?"Headphones":IsSpeakers?"Speakers":Name; } }
        internal string Detail { get {
            if (Adapter.Contains("Logitech PRO X Wireless")) return "Logitech PRO X Wireless";
            return Adapter.Replace("(R)","").Replace("High Definition Audio","HD Audio");
        } }
    }

    internal static partial class Audio {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator {}
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Devices {
            [PreserveSig] int EnumAudioEndpoints(int flow,uint state,out Collection result);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out Device device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Device device);
        }
        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Collection {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index,out Device device);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Device {
            [PreserveSig] int Activate(ref Guid iid,uint flags,IntPtr options,[MarshalAs(UnmanagedType.IUnknown)]out object service);
            void OpenPropertyStore();
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
            [PreserveSig] int GetState(out uint state);
        }
        // Windows' policy interface is undocumented. Check each HRESULT and read back each role.
        [ComImport,Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyClient {}
        [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface Policy {
            void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat();
            void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode();
            void GetPropertyValue(); void SetPropertyValue();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
        }
        static void Release(object obj) { if(obj!=null) Marshal.ReleaseComObject(obj); }
        static string Id(Device dev) {
            if(dev==null) return null;
            try { string id; Marshal.ThrowExceptionForHR(dev.GetId(out id)); return id; }
            finally { Release(dev); }
        }
        internal static string Current(int role=0) {
            return DefaultEndpoint(0,role);
        }
        internal static string CurrentInput(){
            return DefaultEndpoint(1,0);
        }
        static string DefaultEndpoint(int flow,int role) {
            Devices d=(Devices)new DeviceEnumerator();
            try { Device dev; return d.GetDefaultAudioEndpoint(flow,role,out dev)<0 ? null : Id(dev); }
            finally { Release(d); }
        }
        // Drag updates target the selected mixer endpoint, which need not be
        // the default. Never enumerate every endpoint or read metadata here.
        internal static bool CanEditOutput(string selected,string bound,bool mixer) {
            if(String.IsNullOrWhiteSpace(selected) || selected!=bound)return false;
            Devices devices=null;Device endpoint=null;
            const uint Active=1;
            try {
                if(!mixer)return Current(0)==selected;
                devices=(Devices)new DeviceEnumerator();
                uint state;
                return devices.GetDevice(selected,out endpoint)==0 && endpoint!=null &&
                    endpoint.GetState(out state)==0 && state==Active;
            } catch(COMException){return false;}
            finally {Release(endpoint);Release(devices);}
        }
        static Output DescribeEndpoint(string id,bool input) {
            var result=new Output {Id=id,Name=input?"Default microphone":null};
            // Endpoint IDs are opaque. Missing metadata must not hide a valid endpoint.
            int start=String.IsNullOrEmpty(id)?-1:id.LastIndexOf('{');
            Guid guid;
            if(start<0 || !Guid.TryParseExact(id.Substring(start),"B",out guid))return result;
            try {
                string folder=input?@"Capture\":@"Render\";
                using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\"+folder+guid.ToString("B")+@"\Properties")) {
                    if(key!=null) {
                        var name=key.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string;
                        result.Adapter=key.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string;
                        if(input){
                            var friendly=key.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},14") as string;
                            if(!String.IsNullOrWhiteSpace(friendly))name=friendly;
                            else if(!String.IsNullOrWhiteSpace(name) && result.Adapter!="Windows audio")name+=" ("+result.Adapter+")";
                        }
                        if(!String.IsNullOrWhiteSpace(name))result.Name=name;
                    }
                }
            } catch(System.Security.SecurityException) {}
              catch(UnauthorizedAccessException) {}
              catch(System.IO.IOException) {}
            return result;
        }
        internal static Output Describe(string id){return DescribeEndpoint(id,false);}
        internal static string InputName(string id){return DescribeEndpoint(id,true).Name;}
        internal static List<Output> List() {
            var result=new List<Output>();
            Devices d=(Devices)new DeviceEnumerator(); Collection c=null;
            try {
                Marshal.ThrowExceptionForHR(d.EnumAudioEndpoints(0,1,out c));
                uint count; Marshal.ThrowExceptionForHR(c.GetCount(out count));
                for(uint n=0;n<count;n++) {
                    Device dev; if(c.Item(n,out dev)<0)continue;
                    try {
                        string id=Id(dev);
                        if(!String.IsNullOrWhiteSpace(id))result.Add(Describe(id));
                    } catch(COMException) { /* An endpoint disappeared during enumeration. */ }
                }
            } finally { Release(c); Release(d); }
            return result.OrderBy(x=>x.IsSpeakers && x.Adapter.Contains("Realtek") ? 0 :
                x.IsHeadset && x.Adapter.Contains("PRO X") ? 1 : x.IsSpeakers ? 2 : x.IsHeadset ? 3 : 4)
                .ThenBy(x=>x.Name).ThenBy(x=>x.Id).ToList();
        }
        internal static void Switch(Output item,bool calls) {
            if(!List().Any(x=>x.Id==item.Id)) throw new Exception("That audio device disconnected.");
            string[] before={Current(0),Current(1),Current(2)};
            string[] after={item.Id,item.Id,calls?item.Id:before[2]};
            Policy pc=(Policy)new PolicyClient();
            try {
                for(int i=0;i<3;i++) if(after[i]!=null && Current(i)!=after[i])
                    Marshal.ThrowExceptionForHR(pc.SetDefaultEndpoint(after[i],i));
                for(int i=0;i<3;i++) if(after[i]!=null && Current(i)!=after[i])
                    throw new Exception("Windows did not confirm that output.");
            } catch {
                bool restored=true;
                for(int i=0;i<3;i++) if(before[i]!=null && Current(i)!=before[i])
                    if(pc.SetDefaultEndpoint(before[i],i)<0) restored=false;
                throw new Exception(restored?"Windows could not switch audio.":"Check your audio defaults in Windows.");
            } finally { Release(pc); }
        }
        internal static bool CanSet() {
            var pc=(Policy)new PolicyClient(); Release(pc); return true;
        }
    }
}

