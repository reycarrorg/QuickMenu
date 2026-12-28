using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QuickMenu {
    internal partial class Palette {
        // 2:last|sections:slots:added:right:more:mixer[:pins[:groups[:actions[:more order]]]]|...
        // Lists preserve reading order. A right-hand card follows its partner.
        sealed class TabLayout {
            internal Category[] Sections;
            internal PanelKind[] Slots,Added,Right;
            internal Destination[] Pins=new Destination[0];
            internal HomeGroup[] Groups=new HomeGroup[0];
            internal int[] Actions=new int[0],MoreOrder=new int[0];
            internal bool More,Mixer;

            internal TabLayout(Category tab) {
                Sections=tab==Category.System?new[]{tab,Category.QuickActions}:new[]{tab};
                Slots=(PanelKind[])Enum.GetValues(typeof(PanelKind));
                Added=Right=new PanelKind[0];
            }
            static string Ids<T>(IEnumerable<T> values) where T:struct {
                return String.Join(",",values.Select(v=>Convert.ToInt32(v).ToString(CultureInfo.InvariantCulture)));
            }
            internal string Encode(){
                string row=String.Join(":",Ids(Sections),Ids(Slots),Ids(Added),Ids(Right),More?"1":"0",Mixer?"1":"0");
                bool ordered=Actions.Length!=0 || MoreOrder.Length!=0;
                if(Pins.Length!=0 || Groups.Length!=0 || ordered)row+=":"+Ids(Pins);
                if(Groups.Length!=0 || ordered)row+=":"+Ids(Groups);
                if(ordered)row+=":"+Ids(Actions);
                if(MoreOrder.Length!=0)row+=":"+Ids(MoreOrder);
                return row;
            }
            static bool ReadIds<T>(string text,out T[] values) where T:struct {
                values=new T[0];
                if(text.Length==0)return true;
                var parts=text.Split(',');
                if(parts.Length>Enum.GetValues(typeof(T)).Length)return false;
                var result=new List<T>();
                foreach(string part in parts){
                    int id;
                    if(!Int32.TryParse(part,NumberStyles.None,CultureInfo.InvariantCulture,out id) ||
                        !Enum.IsDefined(typeof(T),id))return false;
                    var value=(T)Enum.ToObject(typeof(T),id);
                    if(result.Contains(value))return false;
                    result.Add(value);
                }
                values=result.ToArray();return true;
            }
            static bool ReadNumbers(string text,out int[] values){
                values=new int[0];
                if(text.Length==0)return true;
                var ids=new List<int>();
                foreach(string part in text.Split(',')){
                    int n;
                    if(ids.Count>=64 || !Int32.TryParse(part,NumberStyles.None,CultureInfo.InvariantCulture,out n) ||
                        n>Int32.MaxValue-LauncherStart || ids.Contains(n))return false;
                    ids.Add(n);
                }
                values=ids.ToArray();return true;
            }
            internal static TabLayout Decode(string text,int[] available,bool split){
                var fields=text.Split(':');
                var tab=new TabLayout(Category.System);
                int count=tab.Slots.Length;
                int[] sections;
                if(fields.Length<6 || fields.Length>10 ||
                    !ReadNumbers(fields[0],out sections) || sections.Length==0 || sections.Any(v=>v>3) ||
                    !ReadIds(fields[1],out tab.Slots) || (tab.Slots.Length!=count && tab.Slots.Length!=count-1) ||
                    !ReadIds(fields[2],out tab.Added) || tab.Added.Contains(tab.Slots[0]) ||
                    !ReadIds(fields[3],out tab.Right) || tab.Right.Except(tab.Added).Any() ||
                    (fields[4]!="0" && fields[4]!="1") || (fields[5]!="0" && fields[5]!="1"))return null;
                // Five-slot menus predate the Mic panel. Preserve panel groups
                // and the user's ordering while removing the retired launchers.
                bool legacy=tab.Slots.Length==count-1;
                if(legacy){
                    if(tab.Slots.Contains(PanelKind.Mic) || tab.Added.Contains(PanelKind.Mic))return null;
                    tab.Slots=tab.Slots.Concat(new[]{PanelKind.Mic}).ToArray();
                }
                int[] pins,groups,main,more;
                if(!ReadNumbers(fields.Length>=7?fields[6]:"",out pins) ||
                    !ReadNumbers(fields.Length>=8?fields[7]:"",out groups) ||
                    !ReadNumbers(fields.Length>=9?fields[8]:"",out main) ||
                    !ReadNumbers(fields.Length==10?fields[9]:"",out more) ||
                    groups.Any(n=>n>9) ||
                    pins.Any(n=>n>14 && n<100) ||
                    (fields.Length==7 && pins.Length==0) || (fields.Length==9 && main.Length==0) ||
                    (fields.Length==10 && more.Length==0))return null;
                // Before version 2 the System section also owned its action row.
                var sectionList=sections.Select(n=>!split && n==1?Category.Shortcuts:(Category)n).Distinct().ToList();
                if(!split && sectionList.Contains(Category.System))
                    sectionList.Insert(sectionList.IndexOf(Category.System)+1,Category.QuickActions);
                tab.Sections=sectionList.ToArray();
                tab.Groups=groups.Where(n=>!legacy || n<8).Select(n=>n==9?HomeGroup.Shortcuts:
                    (HomeGroup)(legacy && n>=5?n+1:n)).Distinct().ToArray();
                var rawPins=pins.Select(id=>(Destination)id).ToArray();
                tab.Pins=rawPins.Where(p=>available.Contains(LauncherId(p))).ToArray();
                if(main.Length>0){
                    var before=MainIds(legacy?count-2:count-1,rawPins);
                    if(!new HashSet<int>(split?before:before.Where(n=>n!=PrimaryTile)).SetEquals(main))return null;
                    var keep=MainIds(count-1,tab.Pins).ToArray();
                    tab.Actions=main.Where(keep.Contains).Concat(keep.Except(main)).ToArray();
                }
                if(more.Length>0){
                    if(more.Any(n=>n<1 || (n>PrimaryTile && n<LauncherStart) || (n>24 && n<110)))return null;
                    if(legacy){
                        if((more.Length!=12 && more.Length!=15) ||
                            !new HashSet<int>(Enumerable.Range(LauncherStart,more.Length)).SetEquals(more))return null;
                    }else if(builtInActions.Any(a=>!more.Contains(LauncherId(a.Target))))return null;
                    // Custom shortcuts are committed independently. Reconcile only
                    // added or removed IDs, keeping every other tile in place.
                    tab.MoreOrder=more.Where(n=>n<=PrimaryTile || available.Contains(n)).Concat(available.Except(more)).ToArray();
                    // The old drawer always included the retired folder launcher (15).
                    // Migrate built-ins only once. Keep user shortcuts, sections and large cards.
                    if(more.Contains(15)){
                        tab.Pins=tab.Pins.Where(p=>(int)p>=100).ToArray();
                        tab.Actions=tab.MoreOrder=new int[0];
                    }
                }
                bool previousRight=false;
                foreach(var card in tab.Added){
                    bool right=tab.Right.Contains(card);
                    if(right && previousRight)return null;
                    previousRight=right;
                }
                tab.More=fields[4]=="1";tab.Mixer=fields[5]=="1";
                if(tab.More && !tab.Sections.Contains(Category.QuickActions))return null;
                if(tab.Mixer && !tab.Sections.Contains(Category.System))return null;
                if(tab.Mixer && tab.Slots[0]!=PanelKind.Sound && !tab.Added.Contains(PanelKind.Sound))return null;
                return tab;
            }
        }
        readonly Dictionary<Category,TabLayout> viewLayouts=new Dictionary<Category,TabLayout>();
        Category LastLayout {get;set;}
        bool layoutsOnDisk,previewLayouts;
        string layoutBaseline;
        string ReadLayoutFile(){return previewLayouts?LayoutStore.LoadPreview():LayoutStore.Load();}

        void LoadLayouts(bool preview){
            previewLayouts=preview;layoutsOnDisk=false;
            actionStore=ActionStore.Load(preview);storeAttached=true;
            layoutBaseline=ReadLayoutFile();
            var loaded=new Dictionary<Category,TabLayout>();
            Category last=Category.System;
            if(layoutBaseline!=null){
                var rows=layoutBaseline.Split('|');
                var header=rows[0].Split(':');
                int id;
                if(header.Length!=2 || (header[0]!="1" && header[0]!="2") ||
                    !Int32.TryParse(header[1],NumberStyles.None,CultureInfo.InvariantCulture,out id) ||
                    id>3)return;
                bool split=header[0]=="2";
                last=!split && id==1?Category.Shortcuts:(Category)id;
                foreach(string row in rows.Skip(1)){
                    var tab=TabLayout.Decode(row,MoreIds().ToArray(),split);
                    if(tab==null)return;
                    if(loaded.ContainsKey(tab.Sections[0])){
                        if(split || (!row.StartsWith("3,",StringComparison.Ordinal) && !row.StartsWith("3:",StringComparison.Ordinal)))return;
                        if(id!=3)continue;
                    }
                    loaded[tab.Sections[0]]=tab;
                }
                if(loaded.Count==0?last!=Category.System:!loaded.ContainsKey(last))return;
            }
            // Never import only a prefix of a malformed or newer file.
            viewLayouts.Clear();
            foreach(var pair in loaded)viewLayouts.Add(pair.Key,pair.Value);
            LastLayout=last;layoutsOnDisk=true;
        }
        void RestoreShortcutPins(Category target){
            TabLayout tab;
            pinnedShortcuts.Clear();groupOrder.Clear();actionOrder.Clear();moreOrder.Clear();
            if(!viewLayouts.TryGetValue(target,out tab))return;
            pinnedShortcuts.AddRange(tab.Pins);groupOrder.AddRange(tab.Groups);
            actionOrder.AddRange(tab.Actions);moreOrder.AddRange(tab.MoreOrder);
        }
        bool RestoreLayout(Category target){
            TabLayout tab;
            bool saved=viewLayouts.TryGetValue(target,out tab);
            if(!saved)tab=new TabLayout(target);
            sections.Clear();sections.AddRange(tab.Sections);
            Array.Copy(tab.Slots,slots,slots.Length);
            addedPanels.Clear();addedPanels.AddRange(tab.Added);
            rightPanels.Clear();rightPanels.UnionWith(tab.Right);
            NormalizeSoundRow();
            moreOpen=tab.More;inlineMixer=tab.Mixer;openPicker=null;
            RestoreShortcutPins(target);
            return saved;
        }
        void SaveLayout(){
            if(sections.Count==0)return;
            bool system=sections.Contains(Category.System);
            var tab=new TabLayout(sections[0]){
                Sections=sections.ToArray(),Slots=(PanelKind[])slots.Clone(),
                Added=addedPanels.ToArray(),Right=addedPanels.Where(rightPanels.Contains).ToArray(),
                Pins=pinnedShortcuts.Distinct().ToArray(),
                Groups=groupOrder.Distinct().ToArray(),
                Actions=actionOrder.ToArray(),MoreOrder=moreOrder.ToArray(),
                More=HasSection(Category.QuickActions) && moreOpen,
                Mixer=system && inlineMixer && (slots[0]==PanelKind.Sound || addedPanels.Contains(PanelKind.Sound))
            };
            LastLayout=sections[0];viewLayouts[LastLayout]=tab;
            WriteLayouts();
        }
        void ClearLayouts(){
            viewLayouts.Clear();LastLayout=Category.System;
            RestoreLayout(LastLayout);WriteLayouts();
        }
        void WriteLayouts(){
            if(!layoutsOnDisk)return;
            string line="2:"+((int)LastLayout).ToString(CultureInfo.InvariantCulture);
            foreach(var pair in viewLayouts.OrderBy(entry=>entry.Key))line+="|"+pair.Value.Encode();
            if(line==layoutBaseline)return;
            // A second preview instance may have loaded or saved a newer layout.
            if(ReadLayoutFile()!=layoutBaseline){layoutsOnDisk=false;return;}
            if(previewLayouts?LayoutStore.SavePreview(line):LayoutStore.Save(line))layoutBaseline=line;
        }
    }
}
