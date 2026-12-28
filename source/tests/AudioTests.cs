using System;
using System.Linq;
using QuickMenu;

internal static class AudioTests {
    static int count;
    static void Check(bool value,string description) {
        if(!value)throw new Exception(description);
        count++;Console.WriteLine("PASS "+description);
    }
    static string[] Defaults(){return Enumerable.Range(0,3).Select(i=>Audio.Current(i)).ToArray();}
    [STAThread]
    public static int Main() {
        try {
            var blank=new Output{Name=" ",Adapter=null};
            Check(blank.Label=="Audio output" && blank.Detail=="Windows audio" && !blank.IsHeadset && !blank.IsSpeakers,"Fallback for missing properties");
            var opaque=Audio.Describe("opaque");
            Check(opaque.Id=="opaque" && opaque.Label=="Audio output","Opaque endpoint ID retained");
            var headset=new Output{Name=null,Adapter="Logitech PRO X Wireless"};
            Check(headset.IsHeadset && headset.Label=="Headphones","Headset without a name");
            Check(!Audio.CanEditOutput(null,null,true),"No endpoint");
            Check(!Audio.CanEditOutput("a","b",true) && !Audio.CanEditOutput("a","b",false),"Stale bank denied");
            var before=Defaults();
            Check(!Audio.CanEditOutput("nonexistent","nonexistent",true),"Unknown endpoint denied");
            var list=Audio.List();
            Console.WriteLine("Read-only endpoint count "+list.Count);
            if(list.Count>0) {
                Check(list.All(x=>Audio.CanEditOutput(x.Id,x.Id,true)),"Direct state lookup matches active render endpoints");
                Check(list.All(x=>Audio.CanEditOutput(x.Id,x.Id,false)==(x.Id==before[0])),"Home accepts only the default render endpoint");
                Check(list.All(x=>!String.IsNullOrWhiteSpace(x.Label) && !String.IsNullOrWhiteSpace(x.Detail)),"All outputs have display text");
            } else Console.WriteLine("SKIP No active endpoints");
            Check(before.SequenceEqual(Defaults()),"All three default roles unchanged");
            Console.WriteLine("Passed "+count+" audio checks.");return 0;
        } catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
