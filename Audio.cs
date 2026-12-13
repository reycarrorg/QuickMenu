using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QuickMenu {
    internal sealed class Output {
        internal string Id, Name, Adapter;
        internal bool IsHeadset { get { return (Name+" "+Adapter).IndexOf("head",StringComparison.OrdinalIgnoreCase) >= 0 || Adapter.IndexOf("PRO X",StringComparison.OrdinalIgnoreCase)>=0; } }
        internal bool IsSpeakers { get { return Name.StartsWith("Speakers",StringComparison.OrdinalIgnoreCase) && !IsHeadset; } }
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
            Devices d=(Devices)new DeviceEnumerator();
            try { Device dev; return d.GetDefaultAudioEndpoint(0,role,out dev)<0 ? null : Id(dev); }
            finally { Release(d); }
        }
        static Output Describe(string id) {
            string guid=id.Substring(id.LastIndexOf('{'));
            using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\"+guid+@"\Properties")) {
                return new Output {Id=id,Name=key==null?"Audio output":(string)key.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2","Audio output"),
                    Adapter=key==null?"Windows audio":(string)key.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6","Windows audio")};
            }
        }
        internal static List<Output> List() {
            var result=new List<Output>();
            Devices d=(Devices)new DeviceEnumerator(); Collection c=null;
            try {
                Marshal.ThrowExceptionForHR(d.EnumAudioEndpoints(0,1,out c));
                uint count; Marshal.ThrowExceptionForHR(c.GetCount(out count));
                for(uint n=0;n<count;n++) {
                    Device dev; if(c.Item(n,out dev)>=0) result.Add(Describe(Id(dev)));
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

