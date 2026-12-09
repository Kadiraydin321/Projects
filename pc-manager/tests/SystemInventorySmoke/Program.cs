using System;
using System.Linq;
using PCManager;
static class Program {
    static void Check(bool valid,string name){if(!valid)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static void Main(){
        Check(InventoryReport.Bytes(1610612736)=="1,5 GiB","Turkish size and binary units");
        Check(InventoryReport.Clean("  Model\r\n\t X\u202E  ")=="Model X","hardware labels cannot inject new lines or bidi order");
        Check(InventoryReport.Clean(new string('x',239)+"😀").Length==239,"bounded label does not split a surrogate pair");
        Check(new InventoryRow("Grafik","Sürücü",null).Value=="Okunamadı","missing values remain explicit");
        var row=new InventoryRow("Ağ bağdaştırıcıları","Wi-Fi bağdaştırıcısı","866 Mb/sn");
        Check(InventoryReport.Matches(row,null,"wifi")==false&&InventoryReport.Matches(row,null,"wi-fi")&&
            InventoryReport.Matches(row,"Ağ bağdaştırıcıları","866")&&!InventoryReport.Matches(row,"Windows","866"),"search and category compose without claiming an absent match");
        Check(InventoryReport.Matches(new InventoryRow("İşlemci","Çekirdek","8"),null,"cekirdek"),"Turkish accent-tolerant inventory search");
        var ordered=InventoryReport.Order(new[]{row,new InventoryRow("Kurulu uygulamalar","Örnek uygulama","1"),
            new InventoryRow("Windows","Sürüm","11"),new InventoryRow("Bilgisayar ve BIOS","BIOS","F.1")}).ToArray();
        Check(ordered.Select(x=>x.Category).SequenceEqual(new[]{"Windows","Bilgisayar ve BIOS","Ağ bağdaştırıcıları","Kurulu uygulamalar"}),"section order is stable");
        Check(InventoryReport.MemoryType(26)=="DDR4"&&InventoryReport.MemoryType(34)=="DDR5"&&
            InventoryReport.MemoryType(35)=="LPDDR5"&&InventoryReport.MemoryType(0)==null,"SMBIOS types do not invent unknown memory specs");
        var text=InventoryReport.Text(new[]{new InventoryRow("Windows","Mimari","64 bit"),
            new InventoryRow("Windows","Sürüm","11"),new InventoryRow("Yerel depolama","C:\\","NTFS")},
            new DateTimeOffset(2026,12,7,11,0,0,TimeSpan.FromHours(3)));
        Check(text.Contains("2026-12-07 11:00:00 +03:00"),"capture timestamp retains its offset");
        Check(text.IndexOf("[Windows]",StringComparison.Ordinal)==text.LastIndexOf("[Windows]",StringComparison.Ordinal)&&
            text.Contains("Sürüm: 11")&&text.Contains("[Yerel depolama]")&&text.Contains("C:\\: NTFS"),"export groups rows and preserves Turkish");
    }
}
