using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CSharp;

// Compile the same palette as the app, with display-only bindings, entirely in memory.
// No substitutions are written to the application source or the production build.
public static class LiveCompiler {
    static void Once(ref string code,string file,string before,string after) {
        int at=code.IndexOf(before,StringComparison.Ordinal);
        if(at<0 || code.IndexOf(before,at+before.Length,StringComparison.Ordinal)>=0)
            throw new InvalidOperationException(file+" changed. Check the preview binding for "+before.Split('(')[0]+".");
        code=code.Remove(at,before.Length).Insert(at,after);
    }
    static string Adapt(string path) {
        string name=Path.GetFileName(path);
        string code=File.ReadAllText(path,new UTF8Encoding(false,true));
        if(name=="Style.cs") {
            Once(ref code,name,"btn.Click+=delegate{Run(action);};","btn.Click+=delegate{PreviewClick(btn,title,action);};");
        } else if(name=="Palette.cs") {
            Once(ref code,name,"void RestartTimeout(int ms=IdleMs) {","void RestartTimeout(int ms=IdleMs) { if(testing)return;");
            Once(ref code,name,"internal bool Bind(bool on) {","internal bool Bind(bool on) { if(testing)return false;");
            Once(ref code,name,"var current=!PanelVisible(PanelKind.Sound)?null:ExampleMode?\"example-headset\":DefaultId(0);",
                 "var current=data[7]==0?\"example-headset\":\"example-speakers\";");
            Once(ref code,name,"hide=ExampleMode?false:Desktop.AutoHide;","hide=data[9]==1;");
            Once(ref code,name,"var master=ExampleMode?Master.State.Off:Master.Read();",
                 "var master=data[10]==1?Master.State.On:Master.State.Off;");
            Once(ref code,name,"startup=ExampleMode?false:Desktop.Startup;","startup=data[13]==1;");
            Once(ref code,name,"\"Menu key\",MenuStatus,","\"Menu key\",data[14]==1?\"Active  ·  Click to release the key\":\"Inactive  ·  Click to enable\",");
            Once(ref code,name,"Health(Master.Read());Settings();},registered));","Health(Master.Read());Settings();},data[14]==1));");
        } else if(name=="Apps.cs") {
            Once(ref code,name,"armed=confirm==acceptQuit && IsActive && e.ClickCount==1 &&",
                 "armed=confirm==acceptQuit && (testing || IsActive) && e.ClickCount==1 &&");
        } else if(name=="Catalog.cs") {
            Once(ref code,name,"Catalog.Suggestions().ToList()","new List<string>()");
        }
        if(Regex.IsMatch(code.Replace("btn.Click+=delegate{PreviewClick(btn,title,action);};",""),@"\.\s*Click\s*\+="))
            throw new InvalidOperationException(name+" contains an unreviewed click handler.");
        return "#line 1 \""+name+"\"\n"+code;
    }
    public static Assembly Compile(string root) {
        string src=Path.Combine(Path.GetFullPath(root),"source");
        string demo=Path.Combine(Path.GetFullPath(root),"preview");
        var files=Directory.GetFiles(src,"*.cs").OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToList();
        foreach(string name in new[]{"Style.cs","Palette.cs","Catalog.cs","Toolbox.cs"})
            if(!files.Contains(Path.Combine(src,name)))throw new InvalidOperationException(name+" is missing.");
        files.Add(Path.Combine(demo,"Fixtures.cs"));
        files.Add(Path.Combine(demo,"Surface.cs"));
        string[] sources=files.Select(Adapt).ToArray();
        var settings=new CompilerParameters {
            GenerateInMemory=true,GenerateExecutable=false,IncludeDebugInformation=false,
            CompilerOptions="/platform:x64 /optimize+ /codepage:65001 /utf8output"
        };
        string framework=RuntimeEnvironment.GetRuntimeDirectory();
        foreach(string name in new[]{"System.Windows.Forms","System.Xaml","System.Drawing","System.Core","System","System.Xml","System.Runtime.Serialization","Microsoft.CSharp"})
            settings.ReferencedAssemblies.Add(Path.Combine(framework,name+".dll"));
        foreach(string name in new[]{"WindowsBase","PresentationCore","PresentationFramework","UIAutomationTypes"})
            settings.ReferencedAssemblies.Add(Path.Combine(framework,"WPF",name+".dll"));
        using(var provider=new CSharpCodeProvider()){
            var result=provider.CompileAssemblyFromSource(settings,sources);
            foreach(CompilerError error in result.Errors)if(!error.IsWarning)
                throw new InvalidOperationException(Path.GetFileName(error.FileName)+" line "+error.Line+"  "+error.ErrorText);
            if(result.NativeCompilerReturnValue!=0 || result.CompiledAssembly==null)
                throw new InvalidOperationException("The preview compiler did not produce a build.");
            return result.CompiledAssembly;
        }
    }
}
