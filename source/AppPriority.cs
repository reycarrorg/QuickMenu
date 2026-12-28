using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace QuickMenu {
    internal sealed class AppPriority {
        internal const int Slots=5;
        const int MaxApps=28,MaxBytes=64*1024;
        static readonly StringComparer identities=StringComparer.OrdinalIgnoreCase;
        static readonly UTF8Encoding utf8=new UTF8Encoding(false,true);
        List<string> order=new List<string>();
        HashSet<string> pins=new HashSet<string>(identities);
        string path,baseline;
        internal bool CanEdit {get;private set;}

        // Detached previews use the same selection logic without touching a profile.
        internal AppPriority(){CanEdit=true;}

        // Custom Client values are temporary indices. Only the full path is stable.
        static string Key(Client app){return Catalog.Custom(app)?Catalog.PathFor(app):app.ToString();}
        internal List<Client> Ordered(){
            var available=new Dictionary<string,Client>(identities);
            foreach(var app in Catalog.Order)available[Key(app)]=app;
            var current=new List<Client>();
            foreach(var id in order){
                Client app;
                if(!available.TryGetValue(id,out app))continue;
                current.Add(app);available.Remove(id);
            }
            // Newly added apps follow saved ones in catalog order.
            foreach(var app in Catalog.Order)if(available.Remove(Key(app)))current.Add(app);
            return current;
        }
        internal bool Pinned(Client app){return Catalog.Order.Contains(app) && pins.Contains(Key(app));}
        internal List<Client> Visible(int clients){
            var current=Ordered();
            Func<Client,bool> running=app=>(clients&(1<<(int)app))!=0;
            return current.Where(running).Concat(current.Where(app=>!running(app) && pins.Contains(Key(app))))
                .Take(Slots).ToList();
        }
        internal bool Move(Client app,int delta){
            if(!CanEdit || delta==0)return false;
            var current=Ordered();
            int index=current.IndexOf(app);
            if(index<0 || delta < -index || delta>=current.Count-index)return false;
            current.RemoveAt(index);current.Insert(index+delta,app);
            return Commit(current,null);
        }
        internal bool TogglePin(Client app){
            if(!CanEdit || !Catalog.Order.Contains(app))return false;
            return Commit(Ordered(),Key(app));
        }
        bool Commit(List<Client> current,string toggle){
            var next=current.Select(Key).ToList();
            var selected=new HashSet<string>(pins,identities);
            selected.IntersectWith(next);
            if(toggle!=null && !selected.Remove(toggle))selected.Add(toggle);
            if(selected.Count>Slots || next.Count>MaxApps || !next.All(ValidKey))return false;
            if(path!=null){
                var lines=new List<string>{"1\t"+next.Count.ToString(CultureInfo.InvariantCulture)};
                foreach(string id in next)lines.Add((selected.Contains(id)?"1\t":"0\t")+id);
                if(!Write(lines.ToArray()))return false;
            }
            order=next;pins=selected;return true;
        }

        static bool ValidKey(string id){
            return !String.IsNullOrEmpty(id) && !id.Any(Char.IsControl) &&
                (Enum.GetNames(typeof(Client)).Contains(id,identities) || Catalog.Allowed(id));
        }
        // Each ordered row holds one pin flag and its identity. The count detects
        // truncation even when an interrupted file ends at a complete row.
        bool Decode(string text){
            string[] rows=text.Replace("\r\n","\n").Split('\n');
            if(rows.Length<3 || rows.Length>MaxApps+2 || rows[rows.Length-1]!="" ||
                rows[0]!="1\t"+(rows.Length-2).ToString(CultureInfo.InvariantCulture))return false;
            var seen=new HashSet<string>(identities);
            for(int i=1;i<rows.Length-1;i++){
                string[] fields=rows[i].Split('\t');
                if(fields.Length!=2 || (fields[0]!="0" && fields[0]!="1") ||
                    !ValidKey(fields[1]) || !seen.Add(fields[1]))return false;
                if(fields[0]=="1")pins.Add(fields[1]);
                order.Add(fields[1]);
            }
            return pins.Count<=Slots;
        }
        static string Snapshot(string file){
            try {
                if((File.GetAttributes(Path.GetDirectoryName(file))&FileAttributes.ReparsePoint)!=0 ||
                    (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(stream.Length>MaxBytes)throw new IOException();
                    using(var reader=new BinaryReader(stream)){
                        int size=(int)stream.Length;
                        byte[] bytes=reader.ReadBytes(size);
                        if(bytes.Length!=size)throw new EndOfStreamException();
                        return utf8.GetString(bytes);
                    }
                }
            } catch(FileNotFoundException){return null;}
              catch(DirectoryNotFoundException){return null;}
        }
        internal static AppPriority Load(bool preview){
            try {
                var result=new AppPriority{path=Path.Combine(AppData.Folder,preview?"preview-app-priority.txt":"app-priority.txt")};
                result.baseline=Snapshot(result.path);
                if(result.baseline==null || result.Decode(result.baseline))return result;
            } catch(IOException){} catch(UnauthorizedAccessException){}
              catch(System.Security.SecurityException){} catch(ArgumentException){}
            return new AppPriority{CanEdit=false};
        }
        bool Write(string[] lines){
            try {
                string text=String.Join(Environment.NewLine,lines)+Environment.NewLine;
                if(utf8.GetByteCount(text)>MaxBytes)return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var guard=new FileStream(path+".lock",FileMode.CreateNew,FileAccess.Write,
                    FileShare.None,1,FileOptions.DeleteOnClose)){
                    if(Snapshot(path)!=baseline){CanEdit=false;return false;}
                    if(baseline==null)PreferencesFile.WriteNew(path,lines);
                    else PreferencesFile.WriteAtomic(path,lines);
                    baseline=text;return true;
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
              catch(System.Security.SecurityException){} catch(ArgumentException){}
            return false;
        }
    }
}
