using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCManager {
    internal static partial class NPortMapping {
        const RegexOptions IniRxOptions=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Multiline;
        static readonly Regex SummaryRx=new Regex(@"^[\uFEFF \t]*\[summary\][ \t]*\r?$",IniRxOptions);
        static readonly Regex CountRx=new Regex(@"^[ \t]*Total_Server[ \t]*=",IniRxOptions);
        static readonly Regex ServerRx=new Regex(@"^Server([1-9][0-9]{0,3})\z",IniRxOptions);
        static readonly Regex SlotRx=new Regex(@"^Port([1-9][0-9]{0,2})\z",IniRxOptions);
        static readonly Regex HardwareId=new Regex(@"\A0x[0-9a-f]{1,16}\z",IniRxOptions);

        sealed class ServerSection {
            internal readonly Dictionary<string,string> Values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Duplicates=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal void Put(string key,string value){
                if(Values.TryGetValue(key,out var old)&&!string.Equals(old,value,StringComparison.OrdinalIgnoreCase))Duplicates.Add(key);
                else Values[key]=value;
            }
            internal string Get(string key)=>Duplicates.Contains(key)?null:Values.TryGetValue(key,out var value)?value:null;
        }
        static Result ParseAdministrator(string text){
            if(!SummaryRx.IsMatch(text)||!CountRx.IsMatch(text))return null;
            var sections=new Dictionary<string,ServerSection>(StringComparer.OrdinalIgnoreCase);
            var ambiguousSections=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ServerSection section=null;
            foreach(string row in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string line=row.Trim().TrimStart('\uFEFF');
                if(line.Length==0||line.Length>8192||line[0]==';'||line[0]=='#')continue;
                if(line[0]=='['&&line[line.Length-1]==']'){
                    string header=line.Substring(1,line.Length-2).Trim();
                    section=null;
                    if(!header.Equals("Summary",StringComparison.OrdinalIgnoreCase)&&!ServerRx.IsMatch(header))continue;
                    if(sections.ContainsKey(header)){ambiguousSections.Add(header);continue;}
                    section=new ServerSection();sections.Add(header,section);
                    continue;
                }
                if(section==null)continue;
                int split=line.IndexOf('=');if(split<1)continue;
                string key=line.Substring(0,split).Trim(),value=line.Substring(split+1);
                int comment=value.IndexOfAny(new[]{';','#'});
                if(comment>=0)value=value.Substring(0,comment);
                section.Put(key,value.Trim().Trim('"','\'').Trim());
            }
            if(!sections.TryGetValue("Summary",out var summary)||ambiguousSections.Contains("Summary")||
               !int.TryParse(summary.Get("Total_Server"),NumberStyles.None,CultureInfo.InvariantCulture,out int count)||
               count<1||count>2048)return null;
            var validSections=sections.Where(p=>ServerRx.IsMatch(p.Key)&&
                HardwareId.IsMatch(p.Value.Get("APID")??"")&&HardwareId.IsMatch(p.Value.Get("HWID")??"")).ToArray();
            if(validSections.Length==0)return null; // no evidence this is a Moxa export
            var result=new Result{AdministratorExport=true};
            foreach(var entry in validSections){
                var server=entry.Value;
                bool duplicate=ambiguousSections.Contains(entry.Key);
                var primary=Ip(server.Get("IP")??"");
                var secondary=server.Get("Enable_DualLan")=="0"?null:Ip(server.Get("IP2")??"");
                foreach(string key in server.Values.Keys){
                    var slot=SlotRx.Match(key);
                    if(!slot.Success)continue;
                    var values=(server.Get(key)??"").Split(',').Select(v=>v.Trim()).ToArray();
                    if(duplicate||primary==null||values.Length<13||values.Length>32){result.Skipped++;continue;}
                    if(values[0]=="0")continue; // do not guess the COM assignment for a disabled row
                    if(values[0]!="1"||!int.TryParse(values[1],NumberStyles.None,CultureInfo.InvariantCulture,out int com)||
                        com<1||com>4096){result.Skipped++;continue;}
                    int physical=int.Parse(slot.Groups[1].Value,CultureInfo.InvariantCulture);
                    Add(result,"COM"+com.ToString(CultureInfo.InvariantCulture),primary,secondary,physical);
                }
            }
            return result;
        }
    }
}
