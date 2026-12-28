using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QuickMenu {
    internal static class LayoutStore {
        const int MaxLength=4096;
        static readonly Dictionary<string,string> snapshots=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

        // AppData.Folder also redirects both files in isolated test runs.
        static string MetricFile(bool preview){return preview?"preview-metric-shortcuts.txt":"metric-shortcuts.txt";}
        internal static bool ReadMetricHidden(bool preview){return Read(MetricFile(preview))=="1";}
        internal static bool SaveMetricHidden(bool preview,bool hide){return Write(MetricFile(preview),hide?"1":"0");}
        static string BarFile(bool preview){return preview?"preview-section-bar.txt":"section-bar.txt";}
        internal static bool BarHidden(bool preview){return Read(BarFile(preview))=="1";}
        internal static bool SaveBar(bool preview,bool hidden){return Write(BarFile(preview),hidden?"1":"0");}
        static string UsageFile(bool preview){return preview?"preview-usage-view.txt":"usage-view.txt";}
        internal static bool ReadTotal(bool preview){return Read(UsageFile(preview))=="1";}
        internal static bool SaveTotal(bool preview,bool total){return Write(UsageFile(preview),total?"1":"0");}
        // Preserve the original action order for a return to 2.4.4.
        const string DesktopLayout="layout-245.txt";
        internal static string Load(){
            var saved=Read(DesktopLayout);
            if(saved!=null || File.Exists(Path.Combine(AppData.Folder,DesktopLayout)))return saved;
            return Read("layout.txt");
        }
        internal static bool Save(string serialized){return Write(DesktopLayout,serialized);}
        internal static int ReadLook(){
            int id;
            return Int32.TryParse(Read("app-style.txt"),out id) && id>=0 && id<=2?id:0;
        }
        internal static bool SaveLook(int id){return id>=0 && id<=2 && Write("app-style.txt",id.ToString());}
        internal static int ReadDot(){
            int id;
            return Int32.TryParse(Read("dot-color.txt"),out id) && (id==0 || (id>=2 && id<=6))?id:6;
        }
        internal static bool SaveDot(int id){return Write("dot-color.txt",id.ToString());}
        internal static string LoadPreview(){return Read("preview-layout.txt");}
        internal static int ReadPreviewDot(){
            int value;
            return Int32.TryParse(Read("preview-dot-color.txt"),out value) && (value==0 || (value>=2 && value<=6))?value:6;
        }
        internal static bool SavePreviewDot(int id){return Write("preview-dot-color.txt",id.ToString());}
        internal static bool SavePreview(string serialized){return Write("preview-layout.txt",serialized);}

        static bool Valid(string text){
            if(String.IsNullOrEmpty(text) || text.Length>MaxLength)return false;
            bool digit=false;
            foreach(char c in text){
                if(c>='0' && c<='9')digit=true;
                else if(c!='-' && c!=',' && c!=':' && c!='|')return false;
            }
            return digit;
        }
        // Only a missing file counts as a new profile. Keep the original line
        // ending in the snapshot so even an external formatting edit is detected.
        static string Snapshot(string path){
            try {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(stream.Length>MaxLength+2)throw new InvalidDataException();
                    byte[] bytes=new byte[(int)stream.Length];
                    int offset=0;
                    while(offset<bytes.Length){
                        int n=stream.Read(bytes,offset,bytes.Length-offset);
                        if(n==0)throw new EndOfStreamException();
                        offset+=n;
                    }
                    return Encoding.ASCII.GetString(bytes);
                }
            } catch(FileNotFoundException){return null;}
              catch(DirectoryNotFoundException){return null;}
        }
        static string Read(string name){
            lock(snapshots){
                try {
                    string path=Path.Combine(AppData.Folder,name);
                    snapshots.Remove(path);
                    string raw=Snapshot(path);
                    if(raw==null){snapshots[path]=null;return null;}
                    int end=raw.Length;
                    if(end>0 && raw[end-1]=='\n'){
                        end--;
                        if(end>0 && raw[end-1]=='\r')end--;
                    }
                    string line=raw.Substring(0,end);
                    if(!Valid(line))return null;
                    snapshots[path]=raw;
                    return line;
                } catch(IOException){} catch(InvalidDataException){}
                  catch(UnauthorizedAccessException){} catch(System.Security.SecurityException){}
                return null;
            }
        }
        static bool Write(string name,string line){
            if(!Valid(line))return false;
            lock(snapshots){
                try {
                    string path=Path.Combine(AppData.Folder,name);
                    string prior;
                    snapshots.TryGetValue(path,out prior);
                    if(Snapshot(path)!=prior)return false;
                    if(prior==null)PreferencesFile.WriteNew(path,new[]{line});
                    else PreferencesFile.WriteAtomic(path,new[]{line});
                    snapshots[path]=line+Environment.NewLine;
                    return true;
                } catch(IOException){} catch(InvalidDataException){}
                  catch(UnauthorizedAccessException){} catch(System.Security.SecurityException){}
                return false;
            }
        }
    }
}
