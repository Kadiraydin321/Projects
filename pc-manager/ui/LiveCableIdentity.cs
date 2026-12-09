using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace PCManager {
    internal static class LiveCableIdentity {
        internal sealed class Device {
            internal readonly string Vendor,Model,Name,Host,Raw;
            internal readonly int Port;
            internal readonly bool Source;
            internal Device(string vendor,string model,string name,string host,int port,bool source,string raw){
                Vendor=vendor;Model=model;Name=name;Host=host;Port=port;Source=source;Raw=raw;
            }
            public override string ToString()=>Name+" · "+Host+":"+Port;
        }
        internal static string[] Models(bool generator,string brand){
            if(generator){
                if(brand=="Vaunix")return new[]{"Otomatik","LMS-123","LMS-163","LMS-203","LMS-232D","LMS-271D","LMS-402D","LMS-602D","LMS-802","LMS-802DX","LSG-121","LSG-152","LSG-222","LSG-251","LSG-402","LSG-602"};
                if(brand=="Keysight")return new[]{"N5166B","N5171B","N5172B","N5173B","N5181B","N5182B","N5183B","E8257D","E8267D"};
                if(brand=="Rohde & Schwarz")return new[]{"SMA100A","SMA100B","SMB100A","SMB100B","SMC100A","SGS100A"};
            }else{
                if(brand=="Harogic")return new[]{"NXN-400","NXN-45","NXN-60","NXM-60","NXM-80","SAN-400","SAM-80"};
                if(brand=="Keysight")return new[]{"N9000A","N9000B","N9010A","N9010B","N9020A","N9020B","N9030A","N9030B","N9040B"};
                if(brand=="Rohde & Schwarz")return new[]{"FSV","FSVA","FSVA3000","FSV3000","FSVR","FSW","FPL1000","FPL1003","FPL1007","FPL1014","FPL1026","FPC"};
            }
            return new string[0];
        }
        // Published conditional input ratings are informational, not values used to enable RF.
        internal static string InputRating(string brand,string model,int ohms){
            if(brand=="Harogic"&&Models(false,brand).Contains(model)){
                string band=model=="NXN-400"||model=="SAN-400"?"50 MHz":"30 MHz";
                return "Maks. RF giriş: +23 dBm (CW, "+band+" ve üstü, preamp kapalı); alt bantta veya preamp açıkken +10 dBm.";
            }
            if(brand=="Rohde & Schwarz"&&(model.StartsWith("FPL10",StringComparison.Ordinal)||model=="FSV3000"||model=="FSVA3000"))
                return "Maks. RF giriş: +20/+30 dBm (CW, preamp kapalı, 0/≥10 dB zayıflatma); preamp açıkken +13/+23 dBm.";
            if(brand=="Rohde & Schwarz"&&model=="FSW")
                return "Maks. RF giriş: +20 dBm (CW, 0 dB zayıflatma); +30 dBm yalnızca mekanik ≥10 dB ve B25 opsiyonuyla.";
            if(brand=="Rohde & Schwarz"&&model=="FPC")
                return "Maks. RF giriş: +33 dBm (CW, RF INPUT; ölçüm hedefi değil).";
            if(brand=="Keysight"&&(model=="N9000A"||model=="N9000B"))
                return ohms==75?"Maks. RF giriş: 75 Ω port/opsiyonu ve zayıflatmayı kılavuzdan doğrula.":
                    "Maks. RF giriş: +30 dBm (ana RF girişi; modele/opsiyona göre ≥10 veya ≥20 dB zayıflatma).";
            if(brand=="Keysight"&&new[]{"N9010B","N9020A","N9020B","N9030A","N9030B","N9040B"}.Contains(model))
                return "Maks. RF giriş: +30 dBm (ana RF girişi, toplam ortalama; ölçüm hedefi değil).";
            return "Maks. RF giriş: bu model için kılavuzdan doğrula.";
        }
        internal static bool MatchesModel(string vendor,string model,string reported){
            string label=reported.Trim(), actual=LiveCableScpi.Normal(label);
            if(actual==LiveCableScpi.Normal(model)||label.StartsWith(model+".",StringComparison.OrdinalIgnoreCase))
                return true;
            if(vendor!="Rohde & Schwarz")return false;
            if(model=="FSVR")return actual=="FSVR7"||actual=="FSVR13"||actual=="FSVR30"||actual=="FSVR40";
            return label.StartsWith(model+"-",StringComparison.OrdinalIgnoreCase);
        }
        internal static Device Classify(string raw,string host,int port){
            if(string.IsNullOrWhiteSpace(raw)||raw.IndexOf("PCMANAGER-",StringComparison.OrdinalIgnoreCase)>=0)return null;
            var fields=raw.Trim().Trim('"').Split(',');
            if(fields.Length<3||string.IsNullOrWhiteSpace(fields[0])||string.IsNullOrWhiteSpace(fields[1])||string.IsNullOrWhiteSpace(fields[2]))
                return null;
            string brand=LiveCableScpi.Normal(fields[0]),label=fields[1].Trim();
            if(brand=="HTRA"||brand.StartsWith("HAROGIC",StringComparison.Ordinal)){
                // Only a documented spectrum endpoint is eligible. An HTRA board ID
                // isn't necessarily the instrument's retail model; show it as returned.
                var model=Models(false,"Harogic").FirstOrDefault(x=>LiveCableScpi.Normal(x)==LiveCableScpi.Normal(label));
                bool receiver=brand=="HTRA"||model!=null;
                return receiver?new Device("Harogic",model??label,"Harogic "+label,host,port,false,raw):null;
            }
            string vendor=brand.Contains("KEYSIGHT")||brand.Contains("AGILENT")?"Keysight":
                brand.Contains("ROHDESCHWARZ")?"Rohde & Schwarz":null;
            if(vendor==null)return null;
            foreach(bool role in new[]{true,false}){
                string model=Models(role,vendor).FirstOrDefault(x=>MatchesModel(vendor,x,label));
                if(model!=null)return new Device(vendor,model,vendor+" "+label,host,port,role,raw);
            }
            return null;
        }
        // Firmware can change without changing the physical instrument. Never match by IP alone.
        internal static string LanGeneratorKey(Device device){
            if(device==null||!device.Source||(device.Vendor!="Keysight"&&device.Vendor!="Rohde & Schwarz"))return null;
            var fields=device.Raw.Trim().Trim('"').Split(',');
            string serial=fields[2].Trim();
            if(serial.Length>80||!serial.Any(char.IsLetterOrDigit)||serial.All(c=>c=='0'||c=='-')||
                new[]{"NA","N/A","NONE","UNKNOWN","NOTAVAILABLE"}.Contains(LiveCableScpi.Normal(serial)))return null;
            return device.Vendor+"|"+device.Model+"|"+serial.ToUpperInvariant();
        }
        internal static Device[] ReconnectGenerators(IEnumerable<Device> devices,string rememberedKey){
            return devices.Where(d=>d.Source&&(string.IsNullOrEmpty(rememberedKey)||
                string.Equals(LanGeneratorKey(d),rememberedKey,StringComparison.Ordinal))).ToArray();
        }
        internal sealed class Inventory {
            internal readonly Device[] Devices;
            internal readonly string[] Unknown;
            internal Inventory(Device[] devices,string[] unknown){Devices=devices;Unknown=unknown;}
        }
        internal static Inventory Discover(IEnumerable<Tuple<string,int>> addresses,CancellationToken token){
            var endpoints=addresses.Distinct().Take(24).ToArray();
            var devices=new Device[endpoints.Length];
            var unknown=new string[endpoints.Length];
            Parallel.For(0,endpoints.Length,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=token},i=>{
                var endpoint=endpoints[i];
                try{
                    using(var link=new LiveCableScpi(endpoint.Item1,endpoint.Item2,token,550)){
                        string id=link.Ask("*IDN?",token,650); // Discovery never writes settings or enables RF.
                        var d=devices[i]=Classify(id,endpoint.Item1,endpoint.Item2);
                        if(d==null&&!string.IsNullOrWhiteSpace(id)&&id.IndexOf(',')>=0&&id.IndexOf("PCMANAGER-",StringComparison.OrdinalIgnoreCase)<0){
                            string name=string.Join(" ",id.Split(',').Take(2)).Trim();
                            unknown[i]=endpoint.Item1+":"+endpoint.Item2+" · "+name.Substring(0,Math.Min(72,name.Length));
                        }
                    }
                }catch(Exception e) when(e is IOException||e is SocketException||e is InvalidDataException){}
            });
            return new Inventory(devices.Where(x=>x!=null).ToArray(),unknown.Where(x=>x!=null).ToArray());
        }
    }
}
