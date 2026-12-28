using System;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Net.WebSockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

namespace QuickMenu {
    // A short, read-only connection to G HUB on this computer. Never writes to a device or changes a profile.
    internal sealed class Power {
        internal int? Mouse,Headset,Keyboard;
        internal bool MouseCharging,HeadsetCharging,KeyboardCharging;
        internal string Status="G HUB offline";
        [DataContract] internal sealed class Device {
            [DataMember] public string id {get;set;}
            [DataMember] public string deviceModel {get;set;}
            [DataMember] public string deviceType {get;set;}
            [DataMember] public string state {get;set;}
            [DataMember] public string extendedDisplayName {get;set;}
        }
        [DataContract] internal sealed class Payload {
            [DataMember] public Device[] deviceInfos {get;set;}
            [DataMember] public double? percentage {get;set;}
            [DataMember] public bool charging {get;set;}
            [DataMember] public string deviceId {get;set;}
            [DataMember] public string level {get;set;}
        }
        [DataContract] internal sealed class Reply {
            [DataMember] public string path {get;set;}
            [DataMember] public Payload payload {get;set;}
        }
        internal static Reply Decode(byte[] data,int length) {
            using(var input=new MemoryStream(data,0,length,false))
                return (Reply)new DataContractJsonSerializer(typeof(Reply)).ReadObject(input);
        }
        internal static string Kind(Device device) {
            if(device==null || device.id==null || !Regex.IsMatch(device.id,@"\A[a-zA-Z0-9_-]{1,48}\z"))return "";
            string name=(device.deviceType+" "+device.deviceModel+" "+device.extendedDisplayName).ToLowerInvariant();
            string status=(device.state??"").ToUpperInvariant();
            if(status=="DISCONNECTED" || status=="INACTIVE" || status=="OFFLINE" || status=="NOT_PRESENT")return "";
            if(name.Contains("mouse")||name.Contains("superlight"))return "mouse";
            if(name.Contains("headset")||name.Contains("headphone"))return "headset";
            if(name.Contains("keyboard"))return "keyboard";
            return "";
        }
        internal bool Update(Device device,Payload data) {
            string kind=Kind(device);
            if(kind=="" || data==null || !data.percentage.HasValue ||
                (!String.IsNullOrEmpty(data.deviceId) && device.id!=data.deviceId.Trim()))return false;
            double value=data.percentage.Value;
            if(Double.IsNaN(value) || value<0 || value>100 || value==0 &&
                String.Equals(data.level,"UNKNOWN",StringComparison.OrdinalIgnoreCase))return false;
            int n=(int)Math.Round(value);
            if(kind=="mouse"){Mouse=n;MouseCharging=data.charging;}
            else if(kind=="keyboard"){Keyboard=n;KeyboardCharging=data.charging;}
            else {Headset=n;HeadsetCharging=data.charging;}
            return true;
        }
        // G HUB can send unsolicited changes between GET responses. A device
        // completes its request once, and only after a valid direct reply.
        internal sealed class Poll {
            internal readonly Device[] Devices;
            readonly HashSet<string> pending=new HashSet<string>(StringComparer.Ordinal);
            internal Poll(Device[] devices) {
                Devices=devices.Where(d=>Kind(d)!="" && pending.Add(d.id)).Take(8).ToArray();
            }
            internal bool Accept(Power result,Reply reply) {
                if(reply!=null && reply.payload!=null) {
                    bool notification=reply.path=="/battery/state/changed";
                    var device=Devices.FirstOrDefault(d=>notification?
                        d.id==reply.payload.deviceId:reply.path=="/battery/"+d.id+"/state");
                    if(device!=null && result.Update(device,reply.payload) && !notification)
                        pending.Remove(device.id);
                }
                return pending.Count==0 || (result.Mouse.HasValue && result.Headset.HasValue &&
                    (result.Keyboard.HasValue || !Devices.Any(d=>Kind(d)=="keyboard")));
            }
        }
        static async Task Send(ClientWebSocket ws,string verb,string path,CancellationToken token) {
            var bytes=Encoding.UTF8.GetBytes("{\"verb\":\""+verb+"\",\"path\":\""+path+"\"}");
            await ws.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,token).ConfigureAwait(false);
        }
        static async Task<Reply> Receive(ClientWebSocket ws,byte[] bytes,CancellationToken token) {
            int offset=0;
            while(offset<bytes.Length) {
                var part=await ws.ReceiveAsync(new ArraySegment<byte>(bytes,offset,bytes.Length-offset),token).ConfigureAwait(false);
                if(part.MessageType!=WebSocketMessageType.Text)throw new IOException("No device data.");
                offset+=part.Count;
                if(part.EndOfMessage) {
                    try{return Decode(bytes,offset);}
                    catch(SerializationException){return null;}
                }
            }
            throw new IOException("Device response too large.");
        }
        internal static async Task<Power> Read() {
            var result=new Power();
            using(var ws=new ClientWebSocket())
            using(var limit=new CancellationTokenSource(2400)) {
                try {
                    var token=limit.Token;
                    ws.Options.Proxy=null;
                    ws.Options.AddSubProtocol("json");
                    ws.Options.SetRequestHeader("Origin","file://");
                    await ws.ConnectAsync(new Uri("ws://127.0.0.1:9010/"),token).ConfigureAwait(false);
                    result.Status="G HUB connected";
                    await Send(ws,"SUBSCRIBE","/battery/state/changed",token).ConfigureAwait(false);
                    await Send(ws,"GET","/devices/list",token).ConfigureAwait(false);
                    var bytes=new byte[262144];
                    Poll poll=null;
                    for(int i=0;i<32;i++){
                        var reply=await Receive(ws,bytes,token).ConfigureAwait(false);
                        if(reply==null || reply.path==null)continue;
                        var data=reply.payload;
                        if(poll==null && reply.path=="/devices/list" && data!=null && data.deviceInfos!=null) {
                            poll=new Poll(data.deviceInfos);
                            result.Status=poll.Devices.Length>0?"Devices found":"No active devices";
                            if(poll.Devices.Length==0)break;
                            foreach(var d in poll.Devices)await Send(ws,"GET","/battery/"+d.id+"/state",token).ConfigureAwait(false);
                        } else if(poll!=null && poll.Accept(result,reply))break;
                    }
                    if(ws.State==WebSocketState.Open)await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",token).ConfigureAwait(false);
                }catch(OperationCanceledException){}catch(WebSocketException){}catch(SerializationException){result.Status="Unsupported response";}catch(Exception){}
            }
            return result;
        }
        internal string Summary {get {return Status+" · mouse "+(Mouse.HasValue?"OK":"unavailable")+" · headset "+(Headset.HasValue?"OK":"unavailable")+(Keyboard.HasValue?" · keyboard OK":"");}}
    }
    // Reproduce the installed Start menu action. Never use G HUB response
    // data, device names, command-line arguments or PATH to resolve a target.
    internal static class GHub {
        internal static IEnumerable<string> Candidates() {
            foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}){
                string root=Environment.GetFolderPath(folder);
                if(String.IsNullOrEmpty(root) || !Path.IsPathRooted(root))continue;
                string dir=Path.Combine(root,"LGHUB");
                yield return Path.Combine(dir,"system_tray","lghub_system_tray.exe");
                yield return Path.Combine(dir,"lghub.exe");
            }
        }
        static bool Installed(string path) {
            try {
                if(!File.Exists(path))return false;
                for(FileSystemInfo item=new FileInfo(path);item!=null;item=Directory.GetParent(item.FullName)){
                    if((item.Attributes & FileAttributes.ReparsePoint)!=0)return false;
                    if(item.Name.Equals("LGHUB",StringComparison.OrdinalIgnoreCase))break;
                }
                var info=FileVersionInfo.GetVersionInfo(path);
                return (info.CompanyName=="Logitech, Inc." || info.CompanyName=="Logitech Inc") &&
                    (info.ProductName=="LGHUB" || info.ProductName=="G HUB" || info.ProductName=="Logitech G HUB");
            } catch(IOException){return false;} catch(UnauthorizedAccessException){return false;}
        }
        static IntPtr ExistingWindow(string[] paths) {
            IntPtr window=IntPtr.Zero;
            foreach(var process in Process.GetProcessesByName("lghub"))using(process) {
                if(window!=IntPtr.Zero)continue;
                try {
                    var handle=process.MainWindowHandle;
                    if(handle!=IntPtr.Zero && paths.Contains(process.MainModule.FileName,StringComparer.OrdinalIgnoreCase))
                        window=handle;
                } catch(InvalidOperationException){} catch(System.ComponentModel.Win32Exception){}
            }
            return window;
        }
        internal static void Open() {
            try {
                var paths=Candidates().Distinct(StringComparer.OrdinalIgnoreCase).Where(Installed).ToArray();
                if(paths.Length==0)throw new InvalidOperationException("Logitech G HUB is unavailable. Check its installation.");
                var window=ExistingWindow(paths);
                if(window!=IntPtr.Zero){Desktop.BringForward(window);return;}
                var start=new ProcessStartInfo(paths[0]){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(paths[0])};
                using(Process.Start(start)){}
            } catch(InvalidOperationException){throw;}
            catch(Exception ex){throw new InvalidOperationException("Could not open Logitech G HUB. Check its installation.",ex);}
        }
    }
    internal partial class Palette {
        StackPanel batteryBox;
        Power power;
        readonly Power examplePower=new Power{Mouse=84,Headset=67};
        DateTime nextPower;
        bool checkingPower;
        async void RefreshPower() {
            if(testing || !home || checkingPower || DateTime.UtcNow<nextPower)return;
            checkingPower=true;
            try {
                power=await Task.Run(()=>Power.Read());
                nextPower=DateTime.UtcNow.AddSeconds(power.Mouse.HasValue && power.Headset.HasValue?45:15);
                if(!closing){ShowPower();Health(Master.Read());}
            }catch{}finally {checkingPower=false;}
        }
        void ShowPower() {
            if(batteryBox==null)return;
            var sample=ExampleMode?examplePower:power;
            if(sample==null || !ExampleMode && DateTime.UtcNow>nextPower.AddSeconds(45))sample=new Power();
            // Retain the actual buttons, including the focused one, across polls.
            // Cache per footer so each style subscription is registered only once.
            var buttons=batteryBox.Tag as Dictionary<string,Button>;
            if(buttons==null)batteryBox.Tag=buttons=new Dictionary<string,Button>();
            bool hadFocus=batteryBox.IsKeyboardFocusWithin;
            int at=0;
            PowerBadge(buttons,ref at,"mouse","Mouse",sample.Mouse,sample.MouseCharging);
            PowerBadge(buttons,ref at,"headset","Headset",sample.Headset,sample.HeadsetCharging);
            PowerBadge(buttons,ref at,"keyboard","Keyboard",sample.Keyboard,sample.KeyboardCharging);
            if(hadFocus && !batteryBox.IsKeyboardFocusWithin){
                var next=batteryBox.Children.OfType<Button>().FirstOrDefault()??footerPreferences;
                if(next!=null && next.IsEnabled)next.Focus();
                else if(pinButton!=null)pinButton.Focus();
            }
        }
        void OpenGHub(Button sender) {
            if(sender==null || !sender.IsVisible || !sender.IsEnabled)return;
            var host=Window.GetWindow(sender);
            if(host==null || !host.IsVisible || !host.IsActive || (testing && (!ExampleMode || host==this)))return;
            GHub.Open();
            if(!testing && !pinned && IsVisible)Dismiss();
        }
        void PowerBadge(Dictionary<string,Button> buttons,ref int index,string icon,string name,int? value,bool charging) {
            Button button;
            buttons.TryGetValue(icon,out button);
            if(!value.HasValue || value<0 || value>100){
                if(button!=null && button.Parent==batteryBox)batteryBox.Children.Remove(button);
                return;
            }
            bool low=!charging && value<20;
            string color=charging?Mint:low?Rose:Dim;
            string state=charging?", charging":low?", low battery":"";
            string description=name+" battery, "+value+"%"+state;
            var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var symbol=Glyph(icon,color,16);
            symbol.Margin=new Thickness(0,0,5,0);
            row.Children.Add(symbol);
            var percent=Label(value+"%",13,charging||low?color:White);
            AutomationProperties.SetName(percent,description);
            row.Children.Add(percent);
            if(charging)row.Children.Add(Glyph("bolt",Mint,13));
            string title="Open Logitech G HUB for "+name;
            if(button==null){
                button=ActionButton(row,title,()=>OpenGHub(button),Panel,Panel);
                button.Height=28;button.Padding=new Thickness(4,0,4,0);button.Tag=icon;
                buttons.Add(icon,button);
            } else button.Content=row;
            if(button.Parent==null)batteryBox.Children.Insert(index,button);
            button.Margin=new Thickness(index++==0?0:6,0,0,0);
            button.ToolTip=title+"\n"+description+(ExampleMode?" · Preview":"");
            AutomationProperties.SetName(button,title+", "+value+"% battery"+state);
        }
    }
}
