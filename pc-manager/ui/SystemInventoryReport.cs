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
