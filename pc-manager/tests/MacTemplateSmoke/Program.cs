using System;
using System.Linq;
using PCManager;

static class Program {
    static int passed;
    static void Check(bool value,string what){if(!value)throw new Exception(what);passed++;}
    static void Main(){
        const string pattern="00:1A:xx:xx:CC:xx";
        Check(MacTemplate.TryTemplate(" Şasi ","00:1a:XX:xX:cc:xx",out var item)&&item.Name=="Şasi"&&item.Pattern==pattern,
            "normalized display name, fixed bytes and wildcards");
        foreach(var invalid in new[]{"00:AA:00:00:00:00","00:AA:00:xx:00","00:AA:00:xx:00:00:00","00-AA-00-xx-00-00","00:AA:00:x:00:00","00:AA:00:xx:GG:00","00:AA:00:xx:０１:00","00:AA:00:xx:00:"})
            Check(!MacTemplate.TryPattern(invalid,out _),"reject malformed pattern "+invalid);
        Check(MacTemplate.Compose(pattern,new[]{"0a","0B","ff"},out var mac)&&mac=="00:1A:0A:0B:CC:FF","compose in wildcard order");
        Check(MacTemplate.Compose("xx:xx:xx:xx:xx:xx",new[]{"11","22","33","44","55","66"},out var all)&&all=="11:22:33:44:55:66","allow six variable bytes");
        foreach(var invalid in new[]{new[]{"00","01"},new[]{"00","01","02","03"},new[]{"","01","02"},new[]{"0","01","02"},new[]{" 00","01","02"},new[]{"0G","01","02"},new[]{null,"01","02"}})
            Check(!MacTemplate.Compose(pattern,invalid,out _),"reject missing, extra and invalid supplied bytes");
        foreach(var full in new[]{"00:1a:0a:0b:cc:ff","00-1a-0a-0b-cc-ff","001a0a0bccff"})
            Check(MacTemplate.TryExtract(pattern,full,out var bytes)&&bytes.SequenceEqual(new[]{"0A","0B","FF"}),"extract wildcard bytes from "+full);
        foreach(var invalid in new[]{"",null,"00:1b:0a:0b:cc:ff","00-1a:0a:0b:cc:ff","11:1a:0a:0b:cc:ff"})
            Check(!MacTemplate.TryExtract(pattern,invalid,out _),"reject mismatches and invalid full MACs");
        foreach(var name in new[]{null,"  ","\tName","N\u200Bame","Name\uD800","\uDC00Name",new string('X',61)})
            Check(!MacTemplate.TryTemplate(name,pattern,out _),"reject blank, control, invisible and overlong names");
        var normalized=MacTemplate.NormalizeTemplates(new[]{null,item,new MacTemplate{Name="ŞASİ ",Pattern=pattern},
            new MacTemplate{Name="şasi ",Pattern=pattern},new MacTemplate{Name="Diğer",Pattern="gg"},new MacTemplate{Name="Yeni",Pattern="aa:bb:cc:dd:ee:xx"}});
        Check(normalized.Count==3&&normalized[0].Name=="Şasi"&&!ReferenceEquals(item,normalized[0])&&normalized[2].Pattern=="AA:BB:CC:DD:EE:xx",
            "normalization preserves first valid case-insensitive name and does not mutate input");
        Check(MacTemplate.NormalizeTemplates(Enumerable.Range(0,101).Select(i=>new MacTemplate{Name="A"+i,Pattern=pattern})).Count==MacTemplate.MaxTemplates,
            "enforce template count bound");
        Console.WriteLine(passed+" MAC template checks passed.");
    }
}
