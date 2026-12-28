using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Drawing;
using QuickMenu;

internal static class ShotTests {
    static int count=0;
    static void Check(bool result,string name){
        if(!result)throw new Exception("FAIL "+name);
        Console.WriteLine("PASS "+name);
        count++;
    }
    [STAThread] public static int Main(){
        string root=Path.Combine(Path.GetTempPath(),"QuickMenuShots-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string file=Path.Combine(root,"screenshots.txt");
        AppData.UseTestFolder(root);
        try {
            var opts=new ShotOptions();
            opts.Load();
            Check(!opts.Blocked && opts.Save && opts.Copy,"first use defaults");
            var restored=new[]{root,"0","1"};
            File.WriteAllLines(file,restored);
            Check(!opts.TryToggle(true) && opts.Blocked && File.ReadAllLines(file).SequenceEqual(restored),"restored destinations preserved");
            opts.Load();
            Check(!opts.Blocked && !opts.Copy && opts.Save && opts.Folder==root,"settings reloaded");
            using(var handle=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                Check(!opts.TryToggle(false) && opts.Save && !opts.Copy,"locked save leaves active destinations unchanged");
                Check(File.ReadAllLines(file).SequenceEqual(restored),"old settings preserved");
            }
            Check(opts.TryToggle(false) && opts.Copy && !opts.Save,"retry switches to clipboard only");
            var reloaded=new ShotOptions();
            reloaded.Load();
            Check(!reloaded.Blocked && reloaded.Copy && !reloaded.Save,"clipboard selection persists");
            string selected=Path.Combine(root,"Selected");
            Check(reloaded.TryChangeFolder(selected) && reloaded.Folder==selected && reloaded.Copy && !reloaded.Save,
                "changing folders keeps clipboard only");
            var changed=new ShotOptions();
            changed.Load();
            Check(!changed.Blocked && changed.Folder==selected && changed.Copy && !changed.Save,
                "folder and clipboard-only choice survive restart");
            File.WriteAllLines(file,new[]{root,"wrong","0"});
            reloaded.Load();
            Check(reloaded.Blocked && !reloaded.TryToggle(true) && File.ReadAllLines(file)[1]=="wrong","invalid settings protected");
            File.WriteAllLines(file,restored);
            using(var locked=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                reloaded.Load();Check(reloaded.Blocked,"unreadable settings protected");
            }
            reloaded.Load();
            Check(!reloaded.Blocked && reloaded.Save && !reloaded.Copy,"retry recovers after unlock");
            var area=FramePicker.Area(new Point(21,13),new Point(-4,5),new Size(17,19));
            Check(area==new Rectangle(0,5,17,8),"reverse selection clipped");
            using(var bitmap=new Bitmap(17,8)){
                bitmap.SetPixel(1,1,Color.Blue);
                var a=reloaded.SaveImage(bitmap);
                try {
                    using(var image=new Bitmap(a))
                        Check(image.Width==17 && image.Height==8 && image.GetPixel(1,1).ToArgb()==Color.Blue.ToArgb(),"published PNG decodes");
                    var b=reloaded.SaveImage(bitmap);
                    try{Check(a!=b && File.Exists(a),"back-to-back saves are unique");}
                    finally{File.Delete(b);}
                }finally{File.Delete(a);}
            }
            Check(Directory.GetFiles(root).SequenceEqual(new[]{file}),"no partial files");
            Console.WriteLine("Passed "+count+" screenshot checks.");
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally {
            File.Delete(file);
            if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);
        }
    }
}
