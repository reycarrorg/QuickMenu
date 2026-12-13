using System;
using System.Linq;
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
        internal int? Mouse,Headset;
        internal bool MouseCharging,HeadsetCharging;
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
            if(device==null || device.id==null || !Regex.IsMatch(device.id,@"^[a-zA-Z0-9_-]{1,48}$"))return "";
            string name=(device.deviceType+" "+device.deviceModel+" "+device.extendedDisplayName).ToLowerInvariant();
            string status=(device.state??"").ToUpperInvariant();
            if(status=="DISCONNECTED" || status=="INACTIVE" || status=="OFFLINE" || status=="NOT_PRESENT")return "";
            if(name.Contains("mouse")||name.Contains("superlight"))return "mouse";
            if(name.Contains("headset")||name.Contains("headphone"))return "headset";
            return "";
        }
        internal void Update(Device device,Payload data) {
            if(data==null || !data.percentage.HasValue || (!String.IsNullOrEmpty(data.deviceId) && device.id.Trim()!=data.deviceId.Trim()))return;
            double value=data.percentage.Value;
            if(Double.IsNaN(value) || value<0 || value>100 || data.level=="UNKNOWN" && value==0)return;
            int n=(int)Math.Round(value);
            if(Kind(device)=="mouse"){Mouse=n;MouseCharging=data.charging;}
            else if(Kind(device)=="headset"){Headset=n;HeadsetCharging=data.charging;}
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
                if(part.EndOfMessage)return Decode(bytes,offset);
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
                    Device[] devices=null;
                    int pending=0;
                    for(int i=0;i<32;i++){
                        var reply=await Receive(ws,bytes,token).ConfigureAwait(false);
                        if(reply==null || reply.path==null)continue;
                        var data=reply.payload;
                        if(reply.path=="/devices/list" && data!=null && data.deviceInfos!=null && devices==null) {
                            devices=data.deviceInfos.Where(d=>Kind(d)!="").Take(8).ToArray();
                            pending=devices.Length;
                            result.Status=pending>0?"Devices found":"No active devices";
                            foreach(var d in devices)await Send(ws,"GET","/battery/"+d.id+"/state",token).ConfigureAwait(false);
                            if(pending==0)break;
                        } else if(devices!=null && reply.path.StartsWith("/battery/",StringComparison.Ordinal)) {
                            var device=devices.FirstOrDefault(d=>reply.path=="/battery/"+d.id+"/state");
                            if(device!=null)pending--;
                            else if(data!=null)device=devices.FirstOrDefault(d=>d.id==data.deviceId);
                            if(device!=null)result.Update(device,data);
                            if(pending<=0 || result.Mouse.HasValue && result.Headset.HasValue)break;
                        }
                    }
                    if(ws.State==WebSocketState.Open)await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",token).ConfigureAwait(false);
                }catch(OperationCanceledException){}catch(WebSocketException){}catch(SerializationException){result.Status="Unsupported response";}catch(Exception){}
            }
            return result;
        }
        internal string Summary {get {return Status+" · mouse "+(Mouse.HasValue?"OK":"unavailable")+" · headset "+(Headset.HasValue?"OK":"unavailable");}}
    }
    internal partial class Palette {
        StackPanel batteryBox;
        Power power;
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
            batteryBox.Children.Clear();
            var sample=ExampleMode?new Power{Mouse=84,Headset=67}:power;
            if(sample==null || !ExampleMode && DateTime.UtcNow>nextPower.AddSeconds(45))return;
            PowerBadge("mouse","Mouse",sample.Mouse,sample.MouseCharging);
            PowerBadge("headset","Headset",sample.Headset,sample.HeadsetCharging);
        }
        void PowerBadge(string icon,string name,int? value,bool charging) {
            if(!value.HasValue)return;
            string color=charging?Mint:value<=15?Rose:Dim;
            var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Center};
            row.Children.Add(Glyph(icon,color,17));
            row.Children.Add(Label(" "+value+"%",12.5,charging||value<=15?color:White,true));
            if(charging)row.Children.Add(Glyph("bolt",Mint,14));
            row.ToolTip=name+" · "+value+"%"+(charging?" · Charging":"")+" · Logitech G HUB";
            AutomationProperties.SetName(row,(string)row.ToolTip);
            batteryBox.Children.Add(row);
        }
    }
}
