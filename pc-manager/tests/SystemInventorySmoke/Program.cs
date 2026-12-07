using System;
using PCManager;
static class Program {
    static void Check(bool valid,string name){if(!valid)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static void Main(){
        Check(InventoryReport.Bytes(1610612736)=="1,5 GiB","Turkish size and binary units");
        Check(InventoryReport.Clean("  Model\r\n\t X\u202E  ")=="Model X","hardware labels cannot inject new lines or bidi order");
        Check(InventoryReport.Clean(new string('x',239)+"😀").Length==239,"bounded label does not split a surrogate pair");
        Check(new InventoryRow("Grafik","Sürücü",null).Value=="Okunamadı","missing values remain explicit");
        var text=InventoryReport.Text(new[]{new InventoryRow("Windows","Mimari","64 bit"),
            new InventoryRow("Windows","Sürüm","11"),new InventoryRow("Yerel depolama","C:\\","NTFS")},
            new DateTimeOffset(2026,12,7,11,0,0,TimeSpan.FromHours(3)));
        Check(text.Contains("2026-12-07 11:00:00 +03:00"),"capture timestamp retains its offset");
        Check(text.IndexOf("[Windows]",StringComparison.Ordinal)==text.LastIndexOf("[Windows]",StringComparison.Ordinal)&&
            text.Contains("Sürüm: 11")&&text.Contains("[Yerel depolama]")&&text.Contains("C:\\: NTFS"),"export groups rows and preserves Turkish");
    }
}
