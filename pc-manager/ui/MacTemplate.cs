using System;
using System.Collections.Generic;
using System.Globalization;

namespace PCManager {
    public sealed class MacTemplate {
        public string Name {get;set;}
        public string Pattern {get;set;}
        public override string ToString()=>Name+"  ·  "+Pattern;

        internal const int MaxTemplates=100;

        static bool TryByte(string raw,out string value){
            value=null;
            if(raw==null||raw.Length!=2||!Uri.IsHexDigit(raw[0])||!Uri.IsHexDigit(raw[1]))return false;
            value=raw.ToUpperInvariant();return true;
        }

        static bool TryCells(string raw,out string[] cells){
            cells=(raw??"").Trim().Split(':');
            if(cells.Length!=6)return false;
            bool wildcard=false;
            for(int i=0;i<cells.Length;i++){
                string cell=cells[i].Trim();
                if(string.Equals(cell,"xx",StringComparison.OrdinalIgnoreCase)){
                    cells[i]="xx";wildcard=true;
                }else if(!TryByte(cell,out cells[i]))return false;
            }
            return wildcard;
        }

        internal static bool TryPattern(string raw,out string pattern){
            pattern=null;
            if(!TryCells(raw,out string[] cells))return false;
            pattern=string.Join(":",cells);
            return true;
        }

        internal static bool TryTemplate(string name,string raw,out MacTemplate template){
            template=null;
            if(name==null)return false;
            for(int i=0;i<name.Length;i++){
                char c=name[i];
                if(char.IsControl(c)||char.IsLowSurrogate(c)||CharUnicodeInfo.GetUnicodeCategory(name,i)==UnicodeCategory.Format)return false;
                if(char.IsHighSurrogate(c)){
                    if(i+1>=name.Length||!char.IsLowSurrogate(name[i+1]))return false;
                    i++;
                }
            }
            name=name.Trim();
            if(name.Length==0||name.Length>60||!TryPattern(raw,out string pattern))return false;
            template=new MacTemplate{Name=name,Pattern=pattern};
            return true;
        }

        internal static List<MacTemplate> NormalizeTemplates(IEnumerable<MacTemplate> templates){
            var result=new List<MacTemplate>();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(templates==null)return result;
            foreach(var existing in templates){
                if(existing==null||!TryTemplate(existing.Name,existing.Pattern,out var template)||!names.Add(template.Name))continue;
                result.Add(template);
                if(result.Count==MaxTemplates)break;
            }
            return result;
        }

        internal static bool Compose(string pattern,IEnumerable<string> variableBytes,out string mac){
            mac=null;
            if(variableBytes==null||!TryCells(pattern,out string[] cells))return false;
            using(var entered=variableBytes.GetEnumerator()){
                for(int i=0;i<cells.Length;i++){
                    if(cells[i]!="xx")continue;
                    if(!entered.MoveNext()||!TryByte(entered.Current,out cells[i]))return false;
                }
                if(entered.MoveNext())return false;
            }
            mac=string.Join(":",cells);
            return true;
        }

        internal static bool TryExtract(string pattern,string fullMac,out string[] variableBytes){
            variableBytes=null;
            if(!TryCells(pattern,out string[] cells)||!DeviceMac.Normalize(fullMac,out var compact)||compact.Length!=12)return false;
            var result=new List<string>();
            for(int i=0;i<cells.Length;i++){
                var value=compact.Substring(i*2,2);
                if(cells[i]=="xx")result.Add(value);
                else if(cells[i]!=value)return false;
            }
            variableBytes=result.ToArray();
            return true;
        }
    }
}
