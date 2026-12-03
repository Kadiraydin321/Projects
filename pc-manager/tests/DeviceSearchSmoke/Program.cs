using System;
using System.Linq;

namespace PCManager {
    static class DeviceSearchSmoke {
        static void Assert(bool ok,string scenario) {
            if(!ok)throw new Exception(scenario);
        }

        static void Main() {
            string[][] screenshot={
                new[]{"EH SUNUCU BİRİMİ","192.168.1.50","AA:BB:CC:DD:EE:10","Yanıt var"},
                new[]{"Test Bilgisayarı","192.168.1.51","AA:BB:CC:DD:EE:11","Yanıt yok"}
            };
            Assert(screenshot.Where(r=>DeviceSearch.Matches("sunucu",r)).Single()==screenshot[0],"Only the server matches sunucu");
            Assert(screenshot.Where(r=>DeviceSearch.Matches(" SUNUCU ",r)).Single()==screenshot[0],"Trims and ignores case");
            Assert(screenshot.Where(r=>DeviceSearch.Matches("birimi",r)).Single()==screenshot[0],"Turkish dotted I");
            Assert(screenshot.Where(r=>DeviceSearch.Matches("BİLGİSAYARI",r)).Single()==screenshot[1],"Turkish dotless I");
            Assert(screenshot.Where(r=>DeviceSearch.Matches("1.51",r)).Single()==screenshot[1],"IPv4 field");
            Assert(screenshot.Where(r=>DeviceSearch.Matches("ee:10",r)).Single()==screenshot[0],"MAC field");
            Assert(screenshot.Where(r=>DeviceSearch.Matches("YANIT YOK",r)).Single()==screenshot[1],"State field");
            Assert(!screenshot.Any(r=>DeviceSearch.Matches("sunucus",r)),"No results for unknown text");
            Assert(!screenshot.Any(r=>DeviceSearch.Matches("sunucu 192",r)),"Do not match across fields");
            Assert(screenshot.All(r=>DeviceSearch.Matches("  ",r)),"Blank restores all");
            Assert(!DeviceSearch.Matches("sunucu",null,null),"Null fields don't match");
            Assert(DeviceSearch.Matches(null,Array.Empty<string>()),"Null query is clear");
            Console.WriteLine("Device search: 12 checks passed.");
        }
    }
}
