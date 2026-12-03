using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace PCManager {
    public sealed class Ipv4DeviceTemplate {
        public string Name {get;set;}
        public string Pattern {get;set;}
        public override string ToString()=>Name+"  ·  "+Pattern;
    }

    internal static class DevicePackage {
        internal const int MaxDevices=2000,MaxTemplates=100;
        const int MaxBytes=1024*1024;
        const string Schema="pc-manager.device-package";

        internal sealed class Import {
            internal readonly List<Device> Devices=new List<Device>();
            internal readonly List<Ipv4DeviceTemplate> Templates=new List<Ipv4DeviceTemplate>();
            internal int Invalid;
        }
        internal sealed class Merge {
            internal readonly List<Device> Devices=new List<Device>();
            internal readonly List<Ipv4DeviceTemplate> Templates=new List<Ipv4DeviceTemplate>();
            internal int DuplicateDevices,DuplicateTemplates,Overflow;
        }
        internal static bool TryOctet(string text,out string normalized){
            normalized=null;string s=(text??"").Trim();
            if(s.Length<1||s.Length>3||s.Any(c=>c<'0'||c>'9')||!byte.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out byte n))return false;
            normalized=n.ToString(CultureInfo.InvariantCulture);
            return true;
        }
        internal static bool TryAddress(string raw,out string address){
            address=null;string[] p=(raw??"").Trim().Split('.');
            if(p.Length!=4)return false;
            for(int i=0;i<4;i++)if(!TryOctet(p[i],out p[i]))return false;
            address=string.Join(".",p);return true;
        }
        static bool TryMac(string text,out string mac){
            mac=(text??"").Trim();
            if(mac.Length==0)return true;
            if(mac.Length==17){
                char sep=mac[2];
                if(sep!=':'&&sep!='-')return false;
                var groups=mac.Split(sep);
                if(groups.Length!=6||groups.Any(g=>g.Length!=2))return false;
                mac=string.Concat(groups);
            }
            if(mac.Length!=12||mac.Any(c=>!Uri.IsHexDigit(c)))return false;
            mac=mac.ToUpperInvariant();return true;
        }
        static bool ValidName(string name,int max)=>name.Length<=max&&!name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format);
        internal static bool TryDevice(string name,string rawAddress,string rawMac,out Device device,out string error){
            device=null;error=null;name=(name??"").Trim();
            if(!TryAddress(rawAddress,out string addr)){error="Geçerli bir IPv4 adresi girin.";return false;}
            if(!TryMac(rawMac,out string mac)){error="Geçerli bir MAC adresi girin (ör. 00:11:22:33:44:55).";return false;}
            if(!ValidName(name,120)){error="Cihaz adı en fazla 120 karakter olmalı ve kontrol karakteri içermemeli.";return false;}
            device=new Device{Name=name.Length==0?addr:name,Address=addr,Mac=mac,State="Ölçülmedi",IsChecked=false};
            return true;
        }
        internal static bool TryTemplate(string name,string raw,out Ipv4DeviceTemplate template){
            template=null;name=(name??"").Trim();string[] p=(raw??"").Trim().Split('.');
            if(name.Length==0||!ValidName(name,60)||p.Length!=4)return false;
            for(int i=0;i<4;i++){
                string cell=p[i].Trim();
                if(string.Equals(cell,"x",StringComparison.OrdinalIgnoreCase))p[i]="x";
                else if(!TryOctet(cell,out p[i]))return false;
            }
            if(!p.Contains("x"))return false;
            template=new Ipv4DeviceTemplate{Name=name,Pattern=string.Join(".",p)};return true;
        }
        internal static List<Ipv4DeviceTemplate> NormalizeTemplates(IEnumerable<Ipv4DeviceTemplate> templates){
            var result=new List<Ipv4DeviceTemplate>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var t in templates??Enumerable.Empty<Ipv4DeviceTemplate>())
                if(t!=null&&TryTemplate(t.Name,t.Pattern,out var next)&&names.Add(next.Name)){
                    result.Add(next);if(result.Count>=MaxTemplates)break;
                }
            return result;
        }
        internal static Merge Plan(Import package,IEnumerable<Device> devices,IEnumerable<Ipv4DeviceTemplate> templates){
            var merge=new Merge();
            var addresses=new HashSet<string>(StringComparer.Ordinal);
            int deviceCount=0,templateCount=0;
            foreach(var d in devices){
                deviceCount++;
                if(d!=null&&TryAddress(d.Address,out var ip))addresses.Add(ip);
            }
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var t in templates){templateCount++;if(t!=null)names.Add(t.Name);}
            foreach(var d in package.Devices){
                if(!addresses.Add(d.Address)){merge.DuplicateDevices++;continue;}
                if(deviceCount+merge.Devices.Count>=MaxDevices){merge.Overflow++;continue;}
                merge.Devices.Add(d);
            }
            foreach(var t in package.Templates){
                if(!names.Add(t.Name)){merge.DuplicateTemplates++;continue;}
                if(templateCount+merge.Templates.Count>=MaxTemplates){merge.Overflow++;continue;}
                merge.Templates.Add(t);
            }
            return merge;
        }
        static IEnumerable<XmlElement> Children(XmlElement element)=>element.ChildNodes.OfType<XmlElement>();
        static bool Type(XmlElement e,string type)=>e!=null&&e.NamespaceURI.Length==0&&e.GetAttribute("type")==type;
        static bool Fields(XmlElement e,IEnumerable<string> allowed,out Dictionary<string,XmlElement> values){
            values=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
            if(!Type(e,"object"))return false;
            var legal=new HashSet<string>(allowed,StringComparer.Ordinal);
            foreach(var child in Children(e)){
                if(child.NamespaceURI.Length!=0||!legal.Contains(child.Name)||values.ContainsKey(child.Name))return false;
                values.Add(child.Name,child);
            }
            return true;
        }
        static bool Text(Dictionary<string,XmlElement> fields,string name,bool required,out string text){
            text=null;
            if(!fields.TryGetValue(name,out var e))return !required;
            if(!Type(e,"string")||Children(e).Any())return false;
            text=e.InnerText;return true;
        }
        static bool DeviceRow(XmlElement child,out Device device){
            device=null;
            return child.Name=="item"&&Fields(child,new[]{"name","address","mac"},out var fields)
                &&Text(fields,"name",true,out string name)&&Text(fields,"address",true,out string address)&&Text(fields,"mac",false,out string mac)
                &&TryDevice(name,address,mac,out device,out _);
        }
        static bool TemplateRow(XmlElement child,out Ipv4DeviceTemplate template){
            template=null;
            return child.Name=="item"&&Fields(child,new[]{"name","pattern"},out var fields)
                &&Text(fields,"name",true,out string name)&&Text(fields,"pattern",true,out string pattern)&&TryTemplate(name,pattern,out template);
        }
        static XmlElement Root(string path){
            byte[] bytes;
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(file.Length<=0||file.Length>MaxBytes)throw new InvalidDataException("Paket 1 MB sınırını aşıyor veya boş.");
                bytes=new byte[(int)file.Length];int copied=0;
                while(copied<bytes.Length){
                    int n=file.Read(bytes,copied,bytes.Length-copied);
                    if(n==0)throw new IOException("Paket okunurken değişti.");
                    copied+=n;
                }
                if(file.ReadByte()!=-1)throw new IOException("Paket okunurken değişti.");
            }
            int offset=bytes.Length>=3&&bytes[0]==0xef&&bytes[1]==0xbb&&bytes[2]==0xbf?3:0;
            var utf8=new UTF8Encoding(false,true);
            // Do not silently replace invalid UTF-8 or allow alternate encodings.
            utf8.GetCharCount(bytes,offset,bytes.Length-offset);
            var quota=new XmlDictionaryReaderQuotas{MaxDepth=10,MaxStringContentLength=4096,MaxArrayLength=4096,MaxNameTableCharCount=32768,MaxBytesPerRead=16384};
            var xml=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};
            using(var reader=JsonReaderWriterFactory.CreateJsonReader(bytes,offset,bytes.Length-offset,utf8,quota,null))xml.Load(reader);
            return xml.DocumentElement;
        }
        internal static Import Read(string path){
            var root=Root(path);
            if(root?.Name!="root"||!Fields(root,new[]{"schema","version","devices","templates"},out var fields)
                ||!Text(fields,"schema",true,out string schema)||schema!=Schema
                ||!fields.TryGetValue("version",out var version)||!Type(version,"number")||version.InnerText!="1"
                ||!fields.TryGetValue("devices",out var devices)||!Type(devices,"array")
                ||fields.TryGetValue("templates",out var templates)&&!Type(templates,"array"))
                throw new InvalidDataException("Geçersiz PC Manager cihaz paketi (şema v1 bekleniyor).");
            var data=new Import();int counter=0;
            foreach(var child in Children(devices)){
                if(++counter>MaxDevices)throw new InvalidDataException("Paket en fazla "+MaxDevices+" cihaz içerebilir.");
                if(DeviceRow(child,out var d))data.Devices.Add(d);else data.Invalid++;
            }
            if(templates!=null){
                counter=0;
                foreach(var child in Children(templates)){
                    if(++counter>MaxTemplates)throw new InvalidDataException("Paket en fazla "+MaxTemplates+" şablon içerebilir.");
                    if(TemplateRow(child,out var t))data.Templates.Add(t);else data.Invalid++;
                }
            }
            if(data.Devices.Count==0&&data.Templates.Count==0&&data.Invalid==0)throw new InvalidDataException("Paket boş.");
            return data;
        }
        static void Value(XmlDictionaryWriter w,string key,string type,string value){
            w.WriteStartElement(key);w.WriteAttributeString("type",type);w.WriteString(value);w.WriteEndElement();
        }
        internal sealed class Export {
            internal int Devices,Templates,Skipped;
        }
        internal static Export Write(string path,IEnumerable<Device> devices,IEnumerable<Ipv4DeviceTemplate> templates,bool replace){
            var summary=new Export();
            var rows=new List<Device>();var unique=new HashSet<string>(StringComparer.Ordinal);
            foreach(var d in devices){
                if(d!=null&&rows.Count<MaxDevices&&TryDevice(d.Name,d.Address,d.Mac,out var next,out _)&&unique.Add(next.Address))rows.Add(next);
                else summary.Skipped++;
            }
            var saved=templates.ToList();var patterns=NormalizeTemplates(saved);
            summary.Skipped+=saved.Count-patterns.Count;
            summary.Devices=rows.Count;summary.Templates=patterns.Count;
            if(rows.Count==0&&patterns.Count==0)throw new InvalidDataException("Dışa aktarılacak geçerli cihaz veya şablon yok.");
            string target=Path.GetFullPath(path),tmp=Path.Combine(Path.GetDirectoryName(target),".pcmanager-package-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var w=JsonReaderWriterFactory.CreateJsonWriter(file,new UTF8Encoding(false),false,true,"  ")){
                    w.WriteStartElement("root");w.WriteAttributeString("type","object");
                    Value(w,"schema","string",Schema);Value(w,"version","number","1");
                    w.WriteStartElement("devices");w.WriteAttributeString("type","array");
                    foreach(var d in rows){
                        w.WriteStartElement("item");w.WriteAttributeString("type","object");
                        Value(w,"name","string",d.Name);Value(w,"address","string",d.Address);Value(w,"mac","string",d.Mac);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    w.WriteStartElement("templates");w.WriteAttributeString("type","array");
                    foreach(var t in patterns){
                        w.WriteStartElement("item");w.WriteAttributeString("type","object");
                        Value(w,"name","string",t.Name);Value(w,"pattern","string",t.Pattern);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();w.WriteEndElement();w.Flush();
                    if(file.Length>MaxBytes)throw new InvalidDataException("Dışa aktarılan paket 1 MB sınırını aşıyor.");
                }
                if(replace)File.Replace(tmp,target,null);else File.Move(tmp,target);
                return summary;
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
}
