using System;
using System.Linq;
using QuickMenu;

internal static class InlineMixerTests {
    static void Check(bool ok,string name) {
        if(!ok)throw new InvalidOperationException(name);
        Console.WriteLine("PASS "+name);
    }
    static Audio.Bank Sample(bool switched,string idleKey=null) {
        var bank=new Audio.Bank(new Audio.Level{Key="@",Active=true},
            new Audio.Level{Key="c",Name="C",Active=switched},
            new Audio.Level{Key="b",Name="B",Active=true},
            new Audio.Level{Key="a",Name="A",Active=!switched});
        if(idleKey!=null)bank.Rows.Add(idleKey,new Audio.Level{Key=idleKey,Name="Idle"});
        return bank;
    }
    internal static void Run() {
        using(var initial=Sample(false))
        using(var changed=Sample(true))
        using(var later=Sample(true))
        using(var added=Sample(false,"d"))
        using(var replaced=Sample(false,"e")) {
            var rendered=initial.InlineKeys;
            Check(rendered.SequenceEqual(new[]{"a","b"}) && changed.Keys.SequenceEqual(initial.Keys) &&
                changed.InlineKeys.SequenceEqual(new[]{"b","c"}),"Activity changes the pair with fixed session IDs");
            Check(changed.NeedsInlineRebuild(initial,rendered,false),"Activity refreshes the visible apps");
            Check(!changed.NeedsInlineRebuild(initial,rendered,true) &&
                !later.NeedsInlineRebuild(changed,rendered,true),"Keyboard editing defers reordering across ticks");
            Check(later.NeedsInlineRebuild(changed,rendered,false),"Leaving focus applies the deferred reorder");
            later.Rows["b"].Percent=35;
            Check(!later.NeedsInlineRebuild(changed,changed.InlineKeys,false),"Stable pair keeps its controls");
            Check(!initial.NeedsInlineRebuild(changed,rendered,false),"Activity returning to the rendered pair cancels the reorder");
            Check(initial.NeedsInlineRebuild(null,rendered,true),"Missing bank requires a rebuild");
            Check(added.NeedsInlineRebuild(initial,rendered,true),"New session rebuilds even while editing");
            Check(initial.NeedsInlineRebuild(added,rendered,true),"Removed session rebuilds even while editing");
            Check(replaced.NeedsInlineRebuild(added,rendered,true),"Changed session key rebuilds at the same count");
        }
    }
}
