namespace QuickMenu {
    internal partial class Palette {
        // Called on a fresh preview palette before rendering any page.
        // ExampleMode also supplies the app's own battery and mixer fixtures.
        internal void PreviewFixtures() {
            if(!testing)throw new System.InvalidOperationException("A preview requires Palette(true).");
            example=true;
            // Only the preview assembly gets this fifth sample app. Never save its path.
            string browser=System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),@"BraveSoftware\Brave-Browser\Application\brave.exe");
            if(Catalog.Order.Count==4)Catalog.Append(browser);
            exampleClients=31;
            styleIndex=SystemStyle;
            selectedMetric=1;
            recent=new Sample {
                Load=new[]{24.0,46.0,32.0}, Engine="3D", GpuShares=true,
                RamTotal=34200000000L, RamUsed=15732000000L
            };
            recent.Row("Ubisoft").Share=new[]{2.1,3.5,0.0};
            recent.Row("ChatGPT").Share=new[]{11.2,13.3,6.0};
            recent.Row("Discord").Share=new[]{8.4,8.5,1.4};
            recent.Row("Steam").Share=new[]{4.6,6.7,1.0};
            recent.Row(browser).Share=new[]{3.2,9.8,1.2};
            foreach(var row in recent.Apps.Values)
                row.Bytes=(long)System.Math.Round(recent.RamUsed*row.Share[1]/100.0);
        }
    }
}
