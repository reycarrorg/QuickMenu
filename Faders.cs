using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;

namespace QuickMenu {
    internal partial class Palette {

        int mixerPage;
        void BindAudio(string id,bool sessions) {
            mixDevice=id;
            if(ExampleMode) {bank=ExampleAudio();mixerAvailable=true;return;}
            if(id==null)return;
            try {
                bool inspect=sessions||!hasProbed;
                bank=new Audio.Bank(id,inspect);
                if(inspect) {
                    hasProbed=true;mixerAvailable=true;knownStreams=Math.Max(0,bank.Rows.Count-1);
                    if(!testing)Health(Master.Read());
                }
            }catch{
                mixerAvailable=false;knownStreams=0;hasProbed=true;
                try {bank=new Audio.Bank(id,false);}catch{}
            }
        }
        void TickAudio() {
            if(testing||!IsVisible||busy||dragging||askingQuit||(!home && !showMixer)||Mouse.Captured!=null||Mouse.LeftButton==MouseButtonState.Pressed)return;
            if(home && compact!=Compact.Full)return;
            if(home)RefreshPower();
            string id=showMixer?mixDevice:DefaultId(0);
            if(id==null)return;
            if(id!=mixDevice){Home();return;}
            Audio.Bank next=null;
            try {
                next=new Audio.Bank(id,showMixer);
                if(showMixer && (bank==null || mixerAvailable!=true || !next.Keys.SequenceEqual(bank.Keys))) {
                    next.Dispose();next=null;MixerPage(id,mixerPage);return;
                }
                if(bank!=null)bank.Dispose();
                bank=next;next=null;UpdateFaders();
            }catch {
                if(next!=null)next.Dispose();
                if(showMixer && !AudioChoices().Any(x=>x.Id==id))MixerPage();
                else if(showMixer && mixerAvailable==true)MixerPage(id,mixerPage);
            }
        }
        void UpdateFaders() {
            if(bank==null)return;
            syncing=true;
            try {
                foreach(var pair in faders) {
                    Audio.Level level;if(!bank.Rows.TryGetValue(pair.Key,out level))continue;
                    var f=pair.Value;
                    f.Slider.Value=level.Percent;
                    f.Slider.Foreground=B(level.Muted?Dim:Mint);
                    f.Percent.Text=level.Percent+"%";
                    string action=level.Muted?"Unmute ":"Mute ";
                    f.Mute.ToolTip=action+level.Name;
                    AutomationProperties.SetName(f.Mute,action+level.Name);
                    if(f.Mute.Tag==null || (bool)f.Mute.Tag!=level.Muted) {
                        f.Mute.Content=Glyph(level.Muted?"mute":"speakers",level.Muted?Rose:Mint,20);
                        f.Mute.Tag=level.Muted;
                    }
                    if(f.State!=null) {
                        f.State.Text=level.Muted?"Muted":level.Active?"Playing":"Idle";
                        f.State.Foreground=B(level.Muted?Rose:level.Active?Mint:Dim);
                    }
                }
            } finally {syncing=false;}
        }
        void EditVolume(string key,int? value) {
            if(syncing || (testing && !ExampleMode) || bank==null || busy)return;
            Audio.Level row;if(!bank.Rows.TryGetValue(key,out row))return;
            try {
                if(!testing && !showMixer && Mouse.Captured==null && DefaultId(0)!=mixDevice){Home("Output changed. Volume left alone.");return;}
                if(value.HasValue)row.Set(value.Value);else row.Mute(!row.Muted);
                if(Mouse.Captured==null)UpdateFaders();RestartTimeout();
            }catch(Exception) {
                if(Mouse.Captured!=null)Mouse.Capture(null);
                Failure(new Exception("That audio session changed. Reopen the mixer."));
            }
        }
        FrameworkElement FaderLine(string key,bool direct) {
            Audio.Level level=null;
            if(bank!=null)bank.Rows.TryGetValue(key,out level);
            bool master=key=="@";
            var row=direct?Columns(36,0,52,80):Columns(36,142,0,53);
            row.Height=direct?42:54;
            string name=level!=null?level.Name:"Output volume";
            var mute=ActionButton(Glyph("speakers",Mint,20),"Mute "+name,()=>EditVolume(key,null),Panel,Panel);
            mute.Width=mute.Height=32;
            Place(row,0,mute);
            var text=Label(level==null?"–":level.Percent+"%",13,White,true);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            var slider=TrackSlider(name+" volume",0,level==null?0:level.Percent,1);
            slider.IsEnabled=mute.IsEnabled=level!=null;
            var f=new Fader{Key=key,Mute=mute,Slider=slider,Percent=text};
            faders[key]=f;
            if(!direct) {
                var names=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,7,0)};
                var lab=Label(name,13.5,White,true);lab.ToolTip=name;names.Children.Add(lab);
                if(!master){f.State=Label("",11,Dim);names.Children.Add(f.State);}
                Place(row,1,names);
            }
            Place(row,direct?1:2,slider);Place(row,direct?2:3,text);
            slider.ValueChanged+=delegate {QueueVolume(f);};
            slider.GotMouseCapture+=delegate{StopTimeout();};
            slider.LostMouseCapture+=delegate{CommitVolume();RestartTimeout();};
            if(direct) {
                var txt=Label("Mixer  ›",13,Mint,true);txt.HorizontalAlignment=HorizontalAlignment.Center;
                var mix=ActionButton(txt,"Open volume mixer (V)",()=>MixerPage(),Cell,Line);
                mix.Height=30;mix.ToolTip="Volume mixer (V)";Place(row,3,mix);
            }
            return row;
        }
        void MasterFader(string id) {
            BindAudio(id,false);body.Children.Add(FaderLine("@",true));UpdateFaders();
        }
        internal void MixerPage(string device=null,int page=0) {
            Start();showMixer=true;Header("Volume mixer",true);
            var devices=AudioChoices();string current=DefaultId(0);
            var target=devices.FirstOrDefault(o=>o.Id==(device??current))??devices.FirstOrDefault();
            if(target==null){Paragraph("No connected playback devices.");Finish();return;}

            Group("VIEW OUTPUT","Windows mixer",()=>SystemPage("ms-settings:apps-volume"));
            for(int from=0;from<devices.Count;from+=4) {
                var slice=devices.Skip(from).Take(4).ToArray();var g=Columns(new int[slice.Length]);
                g.Margin=new Thickness(0,0,0,5);
                for(int i=0;i<slice.Length;i++) {
                    var dev=slice[i];bool selected=target.Id==dev.Id;
                    var txt=Label(dev.Label,12.5,selected?Mint:White,true);txt.HorizontalAlignment=HorizontalAlignment.Center;
                    var btn=ActionButton(txt,"View "+dev.Label,()=>MixerPage(dev.Id),selected?"#16352F":Cell,selected?"#377866":Line);
                    btn.Margin=new Thickness(2,0,2,0);btn.Height=35;btn.ToolTip=dev.Detail;
                    Place(g,i,btn);
                }
                body.Children.Add(g);
            }
            BindAudio(target.Id,true);
            body.Children.Add(FaderLine("@",false));
            var keys=bank==null?new string[0]:bank.Keys.Where(k=>k!="@").ToArray();
            int last=Math.Max(0,(keys.Length-1)/7);mixerPage=Math.Max(0,Math.Min(page,last));
            Group("APPLICATIONS",keys.Length==0?"":keys.Length+" available");
            if(mixerAvailable!=true)Paragraph("Windows could not share app sessions. Try the Windows mixer.");
            else if(keys.Length==0)Paragraph("Play something on this output to see its app here.");
            foreach(string k in keys.Skip(mixerPage*7).Take(7))body.Children.Add(FaderLine(k,false));
            if(last>0)Pair(Command("Previous",()=>MixerPage(target.Id,mixerPage==0?last:mixerPage-1)),Command("Next",()=>MixerPage(target.Id,mixerPage==last?0:mixerPage+1)));
            Footer("Viewing a device leaves playback routing unchanged");UpdateFaders();Finish();
        }
    }
}

