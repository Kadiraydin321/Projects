using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PCManager {
    public sealed class InventoryRow {
        public string Category {get;}
        public string Item {get;}
        public string Value {get;}
        internal InventoryRow(string category,string item,string value){
            Category=InventoryReport.Clean(category);Item=InventoryReport.Clean(item);Value=InventoryReport.Clean(value);
            if(Value.Length==0)Value="Okunamadı";
        }
    }
    internal static class InventoryReport {
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        internal static readonly string[] SectionNames={"Windows","Bilgisayar ve BIOS","İşlemci","Bellek","Grafik ve ekran",
            "Fiziksel diskler","Yerel depolama","Ağ bağdaştırıcıları","Pil","Kurulu uygulamalar"};
        internal static IEnumerable<InventoryRow> Order(IEnumerable<InventoryRow> rows)=>rows.OrderBy(row=>{
            int index=Array.IndexOf(SectionNames,row.Category);
            return index<0?int.MaxValue:index;
        }).ThenBy(row=>row.Category,StringComparer.Create(Turkish,true)).ThenBy(row=>row.Item,StringComparer.Create(Turkish,true));
        internal static bool Matches(InventoryRow row,string section,string search){
            if(!string.IsNullOrEmpty(section)&&row.Category!=section)return false;
            search=(search??"").Trim();
            return search.Length==0||new[]{row.Category,row.Item,row.Value}.Any(value=>
                Turkish.CompareInfo.IndexOf(value,search,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0||
                CultureInfo.InvariantCulture.CompareInfo.IndexOf(value,search,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0);
        }
        internal static string MemoryType(ulong kind){
            switch(kind){
                case 20:return "DDR";case 21:return "DDR2";case 24:return "DDR3";
                case 26:return "DDR4";case 27:return "LPDDR";case 28:return "LPDDR2";case 29:return "LPDDR3";
                case 30:return "LPDDR4";case 34:return "DDR5";case 35:return "LPDDR5";default:return null;
            }
        }
        internal static string Clean(string value){
            if(string.IsNullOrWhiteSpace(value))return "";
            var text=new StringBuilder();
            bool space=false;
            foreach(char c in value){
                if(char.IsWhiteSpace(c)||char.IsControl(c)){space=text.Length>0;continue;}
                if(char.GetUnicodeCategory(c)==UnicodeCategory.Format)continue;
                if(space){text.Append(' ');space=false;}
                text.Append(c);
                if(text.Length>=240){
                    if(char.IsHighSurrogate(text[text.Length-1]))text.Length--;
                    break;
                }
            }
            return text.ToString();
        }
        internal static string Bytes(ulong number)=>(number/(1024d*1024*1024)).ToString("0.##",Turkish)+" GiB";
        internal static string Text(IEnumerable<InventoryRow> items,DateTimeOffset capturedAt){
            var report=new StringBuilder();
            report.AppendLine("PC Manager · Sistem envanteri");
            report.AppendLine("Ölçüm: "+capturedAt.ToString("yyyy-MM-dd HH:mm:ss zzz",CultureInfo.InvariantCulture));
            report.AppendLine();
            foreach(var section in items.GroupBy(i=>i.Category)){
                report.AppendLine("["+section.Key+"]");
                foreach(var row in section)report.AppendLine(row.Item+": "+row.Value);
                report.AppendLine();
            }
            return report.ToString();
        }
    }
}
