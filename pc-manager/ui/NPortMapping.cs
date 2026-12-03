using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace PCManager {
    internal static partial class NPortMapping {
        const int Limit=1024*1024;
        static readonly Regex PortRx=new Regex(@"^COM([1-9][0-9]{0,8})$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex SimpleRx=new Regex(@"^\s*(COM[1-9][0-9]{0,8})\s*(?:[=,;]|\s)\s*([0-9A-Fa-f.:\[\]]+)\s*$",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
        static readonly Regex CombinedHeaders=new Regex(@"\b(COM\s+port|(?:IP\s+)?address\s*[12]|IP\s+(?:address|adresi))\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal sealed class Result {
            internal readonly Dictionary<string,string> Addresses=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string,string> Secondary=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            internal readonly Dictionary<string,int> Physical=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            internal bool AdministratorExport;
            internal int Skipped;
            internal readonly HashSet<string> Ambiguous=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        internal static Result Read(string path,bool requireNPortExport=false) {
            byte[] raw;
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(requireNPortExport){
                    var prefix=new byte[(int)Math.Min(f.Length,4096)];
                    int read=0;while(read<prefix.Length){int got=f.Read(prefix,read,prefix.Length-read);if(got==0)break;read+=got;}
                    if(!LooksLikeExportPrefix(prefix,read))return new Result();
                    f.Position=0;
                }
                if(f.Length>Limit)throw new InvalidDataException("NPort eşleme metni 1 MB sınırını aşıyor.");
                raw=new byte[(int)f.Length];int n=0;
                while(n<raw.Length){int next=f.Read(raw,n,raw.Length-n);if(next==0)break;n+=next;}
                if(n!=raw.Length||f.Length!=raw.Length)throw new IOException("Eşleme dosyası okunurken değişti.");
            }
            string decoded;
            if(raw.Length>=2&&raw[0]==0xff&&raw[1]==0xfe)decoded=new UnicodeEncoding(false,true,true).GetString(raw,2,raw.Length-2);
            else if(raw.Length>=2&&raw[0]==0xfe&&raw[1]==0xff)decoded=new UnicodeEncoding(true,true,true).GetString(raw,2,raw.Length-2);
            else{
                try{decoded=new UTF8Encoding(false,true).GetString(raw);}
                catch(DecoderFallbackException){decoded=Encoding.GetEncoding(1254).GetString(raw);}
            }
            if(decoded.IndexOf('\0')>=0)throw new InvalidDataException("NPort eşlemesi INI, düz metin veya CSV olmalıdır.");
            var result=Parse(decoded);
            return !requireNPortExport||result.AdministratorExport?result:new Result();
        }
        static bool LooksLikeExportPrefix(byte[] data,int length){
            if(length<10)return false;
            string prefix=data[0]==0xff&&data[1]==0xfe?Encoding.Unicode.GetString(data,2,(length-2)&~1):
                data[0]==0xfe&&data[1]==0xff?Encoding.BigEndianUnicode.GetString(data,2,(length-2)&~1):
                Encoding.UTF8.GetString(data,0,length);
            return SummaryRx.IsMatch(prefix)&&CountRx.IsMatch(prefix);
        }
        static string Header(string value)=>new string(value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()).Replace("ı","i");
        static bool PortHeader(string key)=>key=="com"||key=="comport"||key=="comportu"||key=="combağlantınoktası"||key=="combaglantinoktasi";
        static bool AddressHeader(string key)=>key=="ip"||key=="ipaddress"||key=="ipaddress1"||key=="address1"||key=="ipadresi"||key=="ipv4"||key=="ipv6";
        static string Ip(string input){
            string s=input.Trim();
            if(s.Length==0||s.Length>64)return null;
            // Modern exports may include a TCP endpoint, not just the address.
            // A bare IPv6 value is never split at its colons; IPv6 endpoint suffixes
            // are recognized only with brackets.
            if(s[0]=='['){
                int bracket=s.IndexOf(']');
                if(bracket<2||bracket+2>=s.Length||s[bracket+1]!=':'||!TcpPort(s.Substring(bracket+2)))return null;
                s=s.Substring(1,bracket-1);
                if(s.IndexOf(':')<0)return null;
            }else{
                int colon=s.IndexOf(':');
                if(colon>0&&colon==s.LastIndexOf(':')&&s.Substring(0,colon).IndexOf('.')>=0){
                    if(!TcpPort(s.Substring(colon+1)))return null;
                    s=s.Substring(0,colon);
                }
            }
            if(s.IndexOf(':')>=0){
                if(s.Any(c=>!Uri.IsHexDigit(c)&&c!=':'&&c!='.'))return null;
                return IPAddress.TryParse(s,out var ip)&&ip.AddressFamily==AddressFamily.InterNetworkV6&&!ip.Equals(IPAddress.IPv6Any)?ip.ToString():null;
            }
            string[] octets=s.Split('.');
            if(octets.Length!=4)return null;
            var bytes=new byte[4];
            for(int i=0;i<4;i++){
                var chunk=octets[i];
                if(chunk.Length<1||chunk.Length>3||chunk.Any(c=>c<'0'||c>'9')||
                    !byte.TryParse(chunk,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out bytes[i]))return null;
            }
            var addr=new IPAddress(bytes);
            return addr.Equals(IPAddress.Any)?null:addr.ToString();
        }
        static bool TcpPort(string input)=>input.Length>0&&input.All(c=>c>='0'&&c<='9')
            &&ushort.TryParse(input,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out ushort port)&&port!=0;
        static void MarkAmbiguous(Result target,string port){
            target.Addresses.Remove(port);target.Secondary.Remove(port);target.Physical.Remove(port);
            target.Ambiguous.Add(port);
        }
        static void Add(Result result,string port,string ip,string secondary=null,int physical=0){
            port=port.Trim().ToUpperInvariant();string addr=Ip(ip);
            if(!PortRx.IsMatch(port)||addr==null||result.Ambiguous.Contains(port))return;
            secondary=secondary==null?null:Ip(secondary);
            if(secondary==addr)secondary=null;
            if((result.Addresses.TryGetValue(port,out string current)&&current!=addr)||
               (secondary!=null&&result.Secondary.TryGetValue(port,out string oldSecondary)&&oldSecondary!=secondary)||
               (physical>0&&result.Physical.TryGetValue(port,out int oldPhysical)&&oldPhysical!=physical)){
                MarkAmbiguous(result,port);return;
            }
            result.Addresses[port]=addr;
            if(secondary!=null)result.Secondary[port]=secondary;
            if(physical>0)result.Physical[port]=physical;
        }
        static string[] Split(string line,char separator){
            if(separator==' ')return Regex.Split(line.Trim(),@"\s+");
            var fields=new List<string>();var value=new StringBuilder();
            bool quoted=false, closed=false;
            for(int i=0;i<line.Length;i++){
                char c=line[i];
                if(quoted){
                    if(c!='"'){value.Append(c);continue;}
                    if(i+1<line.Length&&line[i+1]=='"'){value.Append('"');i++;continue;}
                    quoted=false;closed=true;continue;
                }
                if(c==separator){fields.Add(value.ToString().Trim());value.Clear();closed=false;continue;}
                if(c=='"'){
                    if(closed||value.ToString().Trim().Length!=0)return null;
                    value.Clear();quoted=true;continue;
                }
                if(closed){if(!char.IsWhiteSpace(c))return null;}
                else value.Append(c);
            }
            if(quoted)return null;
            fields.Add(value.ToString().Trim());return fields.ToArray();
        }
        static void TrySimple(Result output,string line,char rowSeparator,string[] probe){
            var simple=SimpleRx.Match(line);
            if(simple.Success){Add(output,simple.Groups[1].Value,simple.Groups[2].Value);return;}
            if(rowSeparator!=' '&&probe!=null&&probe.Length==2)Add(output,probe[0],probe[1]);
        }
        internal static Result Parse(string text){
            var output=ParseAdministrator(text)??ParseIni(text);
            if(output.AdministratorExport)return output;
            char separator='\0';
            int portIndex=-1,addressIndex=-1, width=0;
            bool trailingParameter=false;
            foreach(var row in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string line=row.Trim().TrimStart('\uFEFF');
                if(line.Length==0||line.Length>8192||line.StartsWith("#",StringComparison.Ordinal)||line.StartsWith(";",StringComparison.Ordinal))continue;
                if(line[0]=='['&&line[line.Length-1]==']'){separator='\0';portIndex=addressIndex=-1;width=0;trailingParameter=false;continue;}
                char rowSeparator=line.Contains("\t")?'\t':line.Contains(";")?';':line.Contains(",")?',':' ';
                var probe=Split(rowSeparator==' '?CombinedHeaders.Replace(line,m=>Regex.Replace(m.Value,@"\s+","_")):line,rowSeparator);
                if(probe!=null){
                    var headers=probe.Select(Header).ToArray();
                    var ports=Enumerable.Range(0,headers.Length).Where(i=>PortHeader(headers[i])).ToArray();
                    var addresses=Enumerable.Range(0,headers.Length).Where(i=>AddressHeader(headers[i])).ToArray();
                    // Never guess between several address or COM columns.
                    if(ports.Length==1&&addresses.Length==1){
                        separator=rowSeparator;portIndex=ports[0];addressIndex=addresses[0];width=headers.Length;
                        trailingParameter=separator==' '&&Math.Max(portIndex,addressIndex)<width-1
                            &&(headers[width-1]=="parameter"||headers[width-1]=="parameters"||headers[width-1]=="parametre");
                        continue;
                    }
                    if(ports.Length>0&&addresses.Length>0){
                        separator='\0';portIndex=addressIndex=-1;width=0;trailingParameter=false;continue;
                    }
                }
                if(separator!='\0'){
                    var values=Split(line,separator);
                    if(values!=null&&(values.Length==width||trailingParameter&&values.Length>width))
                        Add(output,values[portIndex],values[addressIndex]);
                    else{
                        // A two-field record is still explicit; do not correlate partial records.
                        TrySimple(output,line,rowSeparator,probe);
                    }
                }else{
                    TrySimple(output,line,rowSeparator,probe);
                }
            }
            return output;
        }
    }
}
