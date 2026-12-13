using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using F=System.Windows.Forms;

namespace QuickMenu {
    internal enum Compact { Full, Metrics, Apps }
    internal partial class Palette {
        readonly Compact compact;
        Palette widget,mainMenu;
        int selectedMetric=1;
        readonly Dictionary<Client,TextBlock> appShares=new Dictionary<Client,TextBlock>();
        readonly List<ColumnDefinition> bands=new List<ColumnDefinition>();
        readonly List<Border> segments=new List<Border>();
        readonly List<Client> shown=new List<Client>();
        static readonly string[] ShareColors={"#B1A3FF","#68E3C0","#6BBEFF","#FFB970","#F78EB5","#CEDE77"};
        TextBlock shareTitle,otherLabel;
        int displayedClients;
        void ClearShares(){appShares.Clear();bands.Clear();segments.Clear();shown.Clear();shareTitle=otherLabel=null;}
        void PinPart(Compact choice) {
            if(testing || compact!=Compact.Full)return;
            if(widget!=null && widget.busy)return;
            if(widget!=null && widget.IsVisible && widget.compact==choice) {
                widget.Dismiss();Home();return;
            }
            if(widget!=null)widget.Quit();
            if(pinned)ChangePin();
            var top=PointToScreen(new Point(0,0));
            widget=new Palette(false,choice,this);
            widget.parked=new System.Drawing.Point((int)top.X,(int)top.Y);
            widget.selectedMetric=selectedMetric;widget.appPage=appPage;
            Dismiss();widget.Open();
        }
        void RefreshWidget() {
            if(widget==null || !widget.IsVisible || widget.busy)return;
            widget.ApplyOpacity(opacityPercent,false);widget.ApplyButtonOpacity(buttonOpacity,false);
            widget.ApplySurface();widget.StopMeters();widget.Home();
        }
        void MiniHome(string notice) {
            Start(true);
            pinned=true;surface.BorderBrush=B("#4C9B85");
            var bar=Columns(0,-1,35,35);bar.Height=33;bar.Margin=new Thickness(0,-4,0,8);
            var drag=Columns(24,0);drag.Background=Brushes.Transparent;drag.Cursor=Cursors.SizeAll;
            drag.MouseLeftButtonDown+=DragTitle;drag.ToolTip="Drag to move · Double-click to unpin";
            Place(drag,0,Glyph("grip",Dim,18));Place(drag,1,Label(compact==Compact.Apps?"Apps":"Metrics",16,White,true));
            Place(bar,0,drag);
            if(compact==Compact.Apps){
                var pick=Columns(45,45,45);
                for(int i=0;i<3;i++){int k=i;Place(pick,k,TextAction(ResourceNames[k],"Select "+ResourceNames[k],()=>SelectMetric(k),k==selectedMetric));}
                Place(bar,1,pick);
            }
            Place(bar,2,Small("pin","Unpin and return to Quick Menu",ChangePin));
            Place(bar,3,Small("close","Close pinned panel",Dismiss));body.Children.Add(bar);
            displayedClients=ExampleMode?15:Desktop.Clients();
            if(compact==Compact.Metrics)ResourceStrip();else DrawApps(displayedClients);
            if(!String.IsNullOrWhiteSpace(notice))body.Children.Add(Label(notice,12,Mint));
            signature=displayedClients.ToString();PaintSample();Finish();
        }
        void SelectMetric(int index) {
            selectedMetric=index;
            if(mainMenu!=null)mainMenu.selectedMetric=index;
            if(widget!=null && widget.IsVisible && !widget.busy && !widget.askingQuit && widget.selectedMetric!=index)widget.SelectMetric(index);
            if(compact==Compact.Apps){Home();return;}
            if(gauges!=null)for(int i=0;i<3;i++)gauges[i].Tile.BorderBrush=B(i==index?ResourceTints[i]:Line);
            PaintSample();RestartTimeout();
        }
        Button PartButton(Compact kind) {
            bool on=widget!=null && widget.IsVisible && widget.compact==kind;
            var label=Columns(21,-1);label.HorizontalAlignment=HorizontalAlignment.Center;
            Place(label,0,Glyph("pin",Mint,15));Place(label,1,Label(on?"Unpin":"Pin "+kind.ToString().ToLowerInvariant(),12,Mint,true));
            var b=ActionButton(label,"Pin only "+kind.ToString().ToLowerInvariant(),()=>PinPart(kind),Panel,Panel);
            b.Height=25;b.ToolTip="Keep just this section on top";return b;
        }
        void AppSection(int clients) {
            var header=Columns(0,100,83,66);header.Height=26;header.Margin=new Thickness(1,7,0,5);
            Place(header,0,Label("APPS",11.5,Dim,true));Place(header,1,PartButton(Compact.Metrics));
            Place(header,2,PartButton(Compact.Apps));Place(header,3,TextAction("＋ Add","Manage apps",AppSettingsPage));
            body.Children.Add(header);ResourceStrip();DrawApps(clients);
        }
        void AppSettingsPage(){AppSettings();}
        void DrawApps(int clients) {
            displayedClients=clients;
            int count=(Catalog.Order.Count+PageSize-1)/PageSize;
            appPage=Math.Max(0,Math.Min(appPage,count-1));
            shown.AddRange(Catalog.Order.Skip(appPage*PageSize).Take(PageSize));
            var caption=count>1?Columns(0,-1,92):Columns(0,-1);caption.Height=21;
            shareTitle=Label("",11.5,Dim,true);Place(caption,0,shareTitle);
            otherLabel=Label("",11.5,Dim,true);Place(caption,1,otherLabel);
            if(count>1){
                var controls=Columns(28,36,28);
                var prev=Small("back","Previous apps",()=>{appPage=(appPage+count-1)%count;Home();});
                var next=Small("next","Next apps",()=>{appPage=(appPage+1)%count;Home();});
                prev.Width=next.Width=24;prev.Height=next.Height=21;
                Place(controls,0,prev);Place(controls,2,next);
                var pages=Label((appPage+1)+" / "+count,11,White,true);pages.TextAlignment=TextAlignment.Center;
                Place(controls,1,pages);Place(caption,2,controls);
            }
            body.Children.Add(caption);
            var bar=new Grid{Height=7,Margin=new Thickness(0,3,0,8),ClipToBounds=true};
            for(int i=0;i<=shown.Count;i++){
                var column=new ColumnDefinition{Width=new GridLength(i==shown.Count?1:0,GridUnitType.Star)};
                var band=new Border{Background=B(i<shown.Count?ShareColors[i]:"#425467"),CornerRadius=new CornerRadius(2)};
                bar.ColumnDefinitions.Add(column);bands.Add(column);segments.Add(band);Place(bar,i,band);
            }
            body.Children.Add(bar);
            var tiles=new Grid();
            int index=0;
            foreach(Client key in shown) {
                int k=index++;var app=key;
                if(k>0)tiles.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(7)});
                tiles.ColumnDefinitions.Add(new ColumnDefinition());
                bool running=(clients&(1<<(int)app))!=0;
                string title=(running?"Quit ":"Open ")+Launcher.Name(app);
                var face=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                face.Children.Add(ClientIcon(app,26));
                var line=Columns(12,-1);line.HorizontalAlignment=HorizontalAlignment.Center;line.Margin=new Thickness(0,3,0,0);
                var dot=new Border{Width=7,Height=7,Background=B(ShareColors[k]),CornerRadius=new CornerRadius(4)};
                if(running)Place(line,0,dot);
                var pct=Label(running?"–":"Open",11.5,running?White:Dim,true);
                if(!running){line.ColumnDefinitions[0].Width=new GridLength(0);}
                Place(line,1,pct);face.Children.Add(line);appShares[app]=pct;
                var tile=ActionButton(face,title,()=>AppPressed(app),running?"#16352F":Cell,running?"#377866":Line,running?"#1B463D":"#293341");
                tile.Height=60;tile.ToolTip=title;ToolTipService.SetInitialShowDelay(tile,240);
                appButtons[app]=tile;Place(tiles,2*k,tile);
            }
            body.Children.Add(tiles);
        }
        static string PercentPart(double value){
            if(value<0 || Double.IsNaN(value))return "–";
            if(value>0 && value<.1)return "<0.1%";
            return value.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"%";
        }
        internal static double[] Portions(double[] raw) {
            double scale=Math.Max(100,raw.Sum(x=>Math.Max(0,x)));
            double[] result=new double[raw.Length+1];
            for(int i=0;i<raw.Length;i++)result[i]=100*Math.Max(0,raw[i])/scale;
            result[raw.Length]=Math.Max(0,100-result.Sum());
            return result;
        }
        void PaintShares(Sample data) {
            if(shareTitle==null)return;
            int k=selectedMetric;
            bool available=data.Load[k]>0 && (k!=2 || data.GpuShares);
            string name=ResourceNames[k];
            var raw=new double[shown.Count];
            for(int i=0;i<shown.Count;i++){
                Client app=shown[i];Usage row;
                string key=Catalog.Custom(app)?Catalog.PathFor(app):app.ToString();
                raw[i]=available && data.Apps.TryGetValue(key,out row) && (displayedClients&(1<<(int)app))!=0 ? row.Share[k] : -1;
            }
            var parts=Portions(raw);
            string help=k==1?"Private resident memory divided by all RAM in use":k==0?"Share of busy CPU time":"Share of the busiest GPU engine · "+data.Engine;
            shareTitle.Text=available?"Share of "+name+" in use":data.Load[k]<0?(recent==null?"Measuring "+name+"…":name+" sample pending"):data.Load[k]==0?"No measurable "+name+" activity":"Per-app "+name+" unavailable";
            shareTitle.ToolTip=help;
            otherLabel.Text=available?"Other  "+PercentPart(parts.Last()):"";
            string otherHelp="Windows, apps off this page and unattributed use"+(k==1?", including shared memory":"");
            if(available) {
                var mapped=new HashSet<string>(shown.Where(app=>(displayedClients&(1<<(int)app))!=0)
                    .Select(app=>Catalog.Custom(app)?Catalog.PathFor(app):app.ToString()),StringComparer.OrdinalIgnoreCase);
                var largest=data.Apps.Values.Where(app=>!mapped.Contains(app.Name) && app.Share[k]>=.1)
                    .OrderByDescending(app=>app.Share[k]).Take(4).Select(app=>
                        (System.IO.Path.IsPathRooted(app.Name)?Catalog.Display(app.Name):app.Name)+"   "+PercentPart(app.Share[k])).ToArray();
                if(largest.Length>0)otherHelp+="\n\nLargest measured contributors\n"+String.Join("\n",largest);
            }
            otherLabel.ToolTip=otherHelp;ToolTipService.SetInitialShowDelay(otherLabel,200);
            for(int i=0;i<parts.Length;i++) {
                bands[i].Width=new GridLength(parts[i],GridUnitType.Star);
                if(i==shown.Count){segments[i].ToolTip=otherLabel.ToolTip;continue;}
                var app=shown[i];string pct=PercentPart(raw[i]<0?-1:parts[i]);
                string label=Launcher.Name(app);
                bool running=(displayedClients&(1<<(int)app))!=0;
                if(running)appShares[app].Text=pct;
                segments[i].ToolTip=label+" · "+pct;
                string key=Catalog.Custom(app)?Catalog.PathFor(app):app.ToString();
                Usage usage;
                string detail=k==1 && data.Apps.TryGetValue(key,out usage) && usage.Bytes>0?"   ·   "+Bytes(usage.Bytes):"";
                string tip=running?"Quit "+label+(raw[i]<0?"":"\n"+pct+" of "+name+" in use"+detail):"Open "+label;
                appButtons[app].ToolTip=tip;AutomationProperties.SetName(appButtons[app],tip);
            }
        }
    }
}
