using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace QuickMenu {
    internal sealed class CustomAction {
        public int Id;
        public string Title,Target;
    }

    internal sealed class ActionStore {
        const int FirstId=100,MaxItems=20,LauncherStart=10;
        const int MaxBytes=256*1024;
        static readonly UTF8Encoding utf8=new UTF8Encoding(false,true);
        static readonly CultureInfo invariant=CultureInfo.InvariantCulture;
        internal readonly HashSet<int> Hidden=new HashSet<int>();
        internal readonly List<CustomAction> Items=new List<CustomAction>();
        internal int NextId=FirstId;
        internal bool CanEdit {get;private set;}

        string path,baseline;
        int savedNext=FirstId;
        readonly HashSet<int> savedIds=new HashSet<int>();

        // A detached preview can edit a temporary menu without accessing any profile.
        internal ActionStore(){CanEdit=true;}

        static bool Plain(string text){
            if(String.IsNullOrWhiteSpace(text) || text.Trim()!=text)return false;
            foreach(char c in text)
                if(Char.IsControl(c) || (c>='\u2028' && c<='\u202e') || (c>='\u2066' && c<='\u2069'))return false;
            try {utf8.GetByteCount(text);return true;}
            catch(EncoderFallbackException){return false;}
        }
        static bool LocalPath(string target){
            if(target.Length<3 || target[1]!=':' || target[2]!='\\' ||
                !((target[0]>='A' && target[0]<='Z') || (target[0]>='a' && target[0]<='z')))return false;
            string relative=target.Substring(3);
            if(relative.IndexOfAny(new[]{':','/','<','>','|','*','?'})>=0)return false;
            var parts=relative.Split('\\');
            for(int i=0;i<parts.Length;i++){
                string part=parts[i];
                if(part.Length==0)return i==parts.Length-1; // Drive root or explicit folder.
                if(part.Length>255 || part.EndsWith(".") || part.EndsWith(" "))return false;
                string stem=part.Split('.')[0].TrimEnd().ToUpperInvariant();
                if(stem=="CON" || stem=="NUL" || stem=="AUX" || stem=="PRN" || stem=="CONIN$" || stem=="CONOUT$" ||
                    (stem.Length==4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && Char.IsDigit(stem[3])))return false;
            }
            // A folder with a dotted name is stored with its final backslash.
            // Launchers must still check the target's current type and existence.
            string leaf=parts[parts.Length-1];
            return !leaf.Contains(".") || (leaf.Length>4 && leaf.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
                && leaf.IndexOf(".exe ",StringComparison.OrdinalIgnoreCase)<0);
        }
        internal static string Validate(string title,string target){
            if(title==null || title.Length>24 || !Plain(title))return "Enter a name of 1 to 24 characters.";
            if(target==null || target.Length>4096 || !Plain(target) || target.Contains("\""))
                return "Enter the full path or web address without quotes.";
            if(target.StartsWith("https://",StringComparison.OrdinalIgnoreCase)){
                Uri uri;
                if(!target.Contains("\\") && Uri.TryCreate(target,UriKind.Absolute,out uri) &&
                    uri.Scheme==Uri.UriSchemeHttps && uri.Host.Length>0 && uri.UserInfo.Length==0 &&
                    uri.IsWellFormedOriginalString())return null;
                return "Enter an HTTPS address without sign-in details.";
            }
            if(LocalPath(target))return null;
            return "Choose a local .exe, a folder or an HTTPS website.";
        }

        bool Valid(){
            if(NextId<savedNext || NextId>Int32.MaxValue-LauncherStart || Items.Count>MaxItems)return false;
            var ids=new HashSet<int>();
            foreach(var item in Items){
                if(item==null || item.Id<FirstId || item.Id>=NextId || !ids.Add(item.Id) ||
                    (item.Id<savedNext && !savedIds.Contains(item.Id)) || Validate(item.Title,item.Target)!=null)return false;
            }
            // Panel IDs are stored directly. Launchers use their destination ID plus ten.
            foreach(int id in Hidden)
                if((id<0 || id>5) && (id<LauncherStart || id>LauncherStart+14) &&
                    (id<LauncherStart+FirstId || !ids.Contains(id-LauncherStart)))return false;
            return true;
        }
        void Remember(string text){
            baseline=text;savedNext=NextId;savedIds.Clear();
            foreach(var item in Items)savedIds.Add(item.Id);
        }
        static bool Number(string s,out int value){
            return Int32.TryParse(s,NumberStyles.None,invariant,out value);
        }
        // The versioned header includes a row count so a truncated file cannot
        // silently remove items. Tabs and newlines are forbidden in both fields.
        bool Decode(string raw){
            string[] lines=raw.Replace("\r\n","\n").Split('\n');
            if(lines.Length<2 || lines.Length>MaxItems+2 || lines[lines.Length-1]!="")return false;
            var header=lines[0].Split('\t');
            int count,id;
            if(header.Length!=4 || header[0]!="1" || !Number(header[1],out NextId) ||
                !Number(header[2],out count) || count!=lines.Length-2)return false;
            if(header[3]!="")foreach(var s in header[3].Split(','))
                if(!Number(s,out id) || !Hidden.Add(id))return false;
            for(int i=1;i<=count;i++){
                string[] row=lines[i].Split('\t');
                if(row.Length!=3 || !Number(row[0],out id))return false;
                Items.Add(new CustomAction{Id=id,Title=row[1],Target=row[2]});
            }
            return Valid();
        }
        string[] Encode(){
            string hidden=String.Join(",",Hidden.OrderBy(id=>id).Select(id=>id.ToString(invariant)));
            var lines=new List<string>{"1\t"+NextId.ToString(invariant)+"\t"+Items.Count.ToString(invariant)+"\t"+hidden};
            foreach(var item in Items)lines.Add(item.Id.ToString(invariant)+"\t"+item.Title+"\t"+item.Target);
            return lines.ToArray();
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
        internal static ActionStore Load(bool preview){
            try {
                var store=new ActionStore{path=Path.Combine(AppData.Folder,preview?"preview-actions.txt":"actions.txt")};
                string raw=Snapshot(store.path);
                if(raw==null || store.Decode(raw)){
                    store.Remember(raw);return store;
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
              catch(System.Security.SecurityException){} catch(ArgumentException){}
            // Never expose or overwrite a partial, newer or unreadable profile.
            return new ActionStore{CanEdit=false};
        }
        internal bool Save(){
            if(!CanEdit || path==null || !Valid())return false;
            try {
                string[] lines=Encode();
                string text=String.Join(Environment.NewLine,lines)+Environment.NewLine;
                if(utf8.GetByteCount(text)>MaxBytes)return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // Serialize the comparison and publication across preview hosts.
                using(var guard=new FileStream(path+".lock",FileMode.CreateNew,FileAccess.Write,
                    FileShare.None,1,FileOptions.DeleteOnClose)){
                    if(Snapshot(path)!=baseline){CanEdit=false;return false;}
                    if(text==baseline)return true;
                    if(baseline==null)PreferencesFile.WriteNew(path,lines);
                    else PreferencesFile.WriteAtomic(path,lines);
                    Remember(text);
                    return true;
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
              catch(System.Security.SecurityException){} catch(ArgumentException){}
            return false;
        }
    }
}
