using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PCManager {
    public sealed class EthernetAddress {
        public string Address { get; set; }
        public string Mask { get; set; } = EthernetPlatform.DefaultMask;
    }
    public sealed class EthernetSnapshot {
        public bool Dhcp { get; set; }
        public string[] Addresses { get; set; } = new string[0];
        public string[] Masks { get; set; } = new string[0];
        public string[] Gateways { get; set; } = new string[0];
        public ushort[] GatewayCosts { get; set; } = new ushort[0];
    }
    internal sealed class SpeedSetting {
        public string Key, Label;
        public override string ToString() => Label;
    }
    internal sealed class EthernetAdapter {
        public Guid Id;
        public uint Index;
        public string Name, Hardware, LinkSpeed;
        public bool HasWmi, Configurable, BackupAvailable;
        public bool? Enabled;
        public string CurrentSpeedKey;
        public List<SpeedSetting> Speeds = new List<SpeedSetting>();
        public EthernetSnapshot Snapshot;
        public override string ToString() => Name;
    }
    internal static class EthernetPlatform {
        internal const string DefaultMask = "255.255.255.0";
        const string NetworkClass = @"SYSTEM\CurrentControlSet\Control\Class\{4D36E972-E325-11CE-BFC1-08002BE10318}";
        const string BackupKey = @"SOFTWARE\PC Manager\EthernetBackups";
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        static ManagementObjectSearcher Query(string query) => new ManagementObjectSearcher(
            @"root\cimv2", query, new EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(8) });
        static string Text(ManagementBaseObject value, string property) => Convert.ToString(value[property], Invariant);
        static string[] List(ManagementBaseObject value, string property) => value[property] as string[] ?? new string[0];
        static bool IsEthernet(NetworkInterfaceType t) => t == NetworkInterfaceType.Ethernet || t == NetworkInterfaceType.Ethernet3Megabit ||
            t == NetworkInterfaceType.FastEthernetFx || t == NetworkInterfaceType.FastEthernetT || t == NetworkInterfaceType.GigabitEthernet;
        static bool IsV4(string s) => IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork;
        static string First(params string[] names) => names.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? "Ethernet";
        static string FormatSpeed(NetworkInterface item) {
            if (item == null || item.OperationalStatus != OperationalStatus.Up) return "Bağlantı yok veya hız bildirilmiyor";
            try {
                long rate = item.Speed;
                if (rate <= 0) return "Hız bildirilmiyor";
                return rate >= 1000000000 ? (rate / 1000000000.0).ToString("0.##", CultureInfo.CurrentCulture) + " Gbps" :
                    (rate / 1000000.0).ToString("0.##", CultureInfo.CurrentCulture) + " Mbps";
            } catch (NetworkInformationException) { return "Hız bildirilmiyor"; }
        }
        static EthernetSnapshot FromManaged(NetworkInterface item) {
            try {
                var props = item.GetIPProperties();
                var ip4 = props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).ToArray();
                return new EthernetSnapshot {
                    Dhcp = props.GetIPv4Properties()?.IsDhcpEnabled ?? false,
                    Addresses = ip4.Select(a => a.Address.ToString()).ToArray(),
                    Masks = ip4.Select(a => a.IPv4Mask?.ToString() ?? DefaultMask).ToArray(),
                    Gateways = props.GatewayAddresses.Select(a => a.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToArray()
                };
            } catch (NetworkInformationException) { return new EthernetSnapshot(); }
        }
        static EthernetSnapshot FromWmi(ManagementBaseObject item) {
            var all = List(item, "IPAddress");
            var masks = List(item, "IPSubnet");
            var gateways = List(item, "DefaultIPGateway");
            var costs = item["GatewayCostMetric"] as ushort[] ?? new ushort[0];
            var indices = Enumerable.Range(0, all.Length).Where(i => IsV4(all[i])).ToArray();
            var gatewayIndices = Enumerable.Range(0, gateways.Length).Where(i => IsV4(gateways[i])).ToArray();
            return new EthernetSnapshot {
                Dhcp = item["DHCPEnabled"] is bool && (bool)item["DHCPEnabled"],
                Addresses = indices.Select(i => all[i]).ToArray(),
                Masks = indices.Select(i => i < masks.Length && IsV4(masks[i]) ? masks[i] : "").ToArray(),
                Gateways = gatewayIndices.Select(i => gateways[i]).ToArray(),
                GatewayCosts = gatewayIndices.Select(i => i < costs.Length && costs[i] >= 1 && costs[i] <= 9999 ? costs[i] : (ushort)1).ToArray()
            };
        }
        internal static List<EthernetAdapter> ListAdapters() {
            var nicById = new Dictionary<Guid, NetworkInterface>();
            try {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    if (Guid.TryParse(n.Id, out var key)) nicById[key] = n;
            } catch (NetworkInformationException) { }
            var rows = new Dictionary<Guid, EthernetAdapter>();
            foreach (var kv in nicById.Where(kv => IsEthernet(kv.Value.NetworkInterfaceType))) {
                var n = kv.Value;
                rows[kv.Key] = new EthernetAdapter { Id = kv.Key, Name = First(n.Name, n.Description),
                    Hardware = n.Description, LinkSpeed = FormatSpeed(n), Snapshot = FromManaged(n) };
            }
            try {
                using (var q = Query("SELECT Index, GUID, NetConnectionID, Name, AdapterTypeID, NetEnabled FROM Win32_NetworkAdapter"))
                using (var results = q.Get()) {
                    foreach (ManagementObject item in results) using (item) {
                        if (!Guid.TryParse(Text(item,"GUID"), out var id)) continue;
                        if (!rows.TryGetValue(id,out var row)) {
                            if (nicById.ContainsKey(id)) continue; // e.g. an active Wi-Fi interface that WMI calls 802.3
                            if (item["AdapterTypeID"] == null || Convert.ToInt32(item["AdapterTypeID"],Invariant) != 0) continue;
                            if (string.IsNullOrWhiteSpace(Text(item,"NetConnectionID"))) continue;
                            row=new EthernetAdapter { Id=id, LinkSpeed="Bağlantı yok veya hız bildirilmiyor", Snapshot=new EthernetSnapshot() };
                            rows.Add(id,row);
                        }
                        if (item["Index"] == null) continue;
                        row.Index=Convert.ToUInt32(item["Index"],Invariant);row.HasWmi=true;
                        row.Name=First(Text(item,"NetConnectionID"),row.Name,Text(item,"Name"));
                        row.Hardware=First(Text(item,"Name"),row.Hardware);
                        row.Enabled=item["NetEnabled"] is bool ? (bool?)((bool)item["NetEnabled"]) : null;
                    }
                }
                using (var q = Query("SELECT Index, SettingID, IPEnabled, DHCPEnabled, IPAddress, IPSubnet, DefaultIPGateway, GatewayCostMetric FROM Win32_NetworkAdapterConfiguration"))
                using (var results = q.Get()) {
                    foreach (ManagementObject item in results) using (item) {
                        if (!Guid.TryParse(Text(item,"SettingID"),out var id) || !rows.TryGetValue(id,out var row)) continue;
                        if (!row.HasWmi || item["Index"]==null || Convert.ToUInt32(item["Index"],Invariant)!=row.Index) continue;
                        row.Snapshot=FromWmi(item);
                        bool ipEnabled=item["IPEnabled"] is bool && (bool)item["IPEnabled"];
                        // A bound Ethernet NIC may be disconnected. Let the OS accept/reject the change;
                        // only exclude truly disabled/unbound adapters rather than requiring an active cable.
                        bool ipv4Bound=false;
                        try {ipv4Bound=nicById.TryGetValue(id,out var live) && live.Supports(NetworkInterfaceComponent.IPv4);}
                        catch(NetworkInformationException){}
                        row.Configurable=ipEnabled||(row.Enabled!=false&&ipv4Bound);
                    }
                }
            } catch (ManagementException) { } catch (UnauthorizedAccessException) { } catch (System.Runtime.InteropServices.COMException) { }
            foreach (var row in rows.Values) {
                try {
                    using (var driver = DriverKey(row.Id,false))
                    using (var p = SpeedParameter(driver, out var keyword)) {
                        if (p!=null) {
                            row.Speeds=SpeedChoices(p);
                            row.CurrentSpeedKey=Convert.ToString(driver.GetValue(keyword)??p.GetValue("default"),Invariant);
                        }
                    }
                    using (var backup=Registry.LocalMachine.OpenSubKey(BackupKey,false))
                        row.BackupAvailable=backup?.GetValue(BackupName(row.Id)) is string;
                } catch (UnauthorizedAccessException) { } catch (System.Security.SecurityException) { } catch (System.IO.IOException) { }
            }
            return rows.Values.OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(r=>r.Id).ToList();
        }
        static RegistryKey DriverKey(Guid id,bool write) {
            using (var root = Registry.LocalMachine.OpenSubKey(NetworkClass,false)) {
                if (root==null) return null;
                foreach (var key in root.GetSubKeyNames()) {
                    if (key.Length!=4 || key.Any(c=>c<'0'||c>'9')) continue;
                    using(var entry=root.OpenSubKey(key,false)) {
                        if(entry==null || !Guid.TryParse(entry.GetValue("NetCfgInstanceId") as string,out var found)||found!=id) continue;
                        return root.OpenSubKey(key,write);
                    }
                }
            }
            return null;
        }
        static RegistryKey SpeedParameter(RegistryKey driver,out string keyword) {
            // The installed INF is the source of valid speed/duplex values. Do not invent standard or vendor speed entries.
            foreach (var candidate in new[]{"*SpeedDuplex","SpeedDuplex"}) {
                var p=driver?.OpenSubKey(@"Ndi\params\"+candidate,false);
                if(p==null)continue;
                using(var options=p.OpenSubKey("enum",false)) {
                    if(options!=null && options.ValueCount>0){keyword=candidate;return p;}
                }
                p.Dispose();
            }
            keyword=null;return null;
        }
        static List<SpeedSetting> SpeedChoices(RegistryKey param) {
            using (var e=param.OpenSubKey("enum",false)) {
                if(e==null) return new List<SpeedSetting>();
                return e.GetValueNames().Where(k=>k.Length>0&&k.Length<=128&&!k.Any(char.IsControl))
                    .Select(k=>new SpeedSetting{Key=k,Label=Convert.ToString(e.GetValue(k),Invariant)})
                    .Where(v=>!string.IsNullOrWhiteSpace(v.Label))
                    .OrderBy(v=>string.Equals(v.Key,Convert.ToString(param.GetValue("default"),Invariant),StringComparison.Ordinal)?0:1)
                    .ThenBy(v=>int.TryParse(v.Key,out var x)?x:int.MaxValue).ThenBy(v=>v.Label,StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }

        internal static string CanonicalAddress(string text,bool mask = false) {
            var items=(text??"").Trim().Split('.');
            var octets=new byte[4];
            if (items.Length!=4)throw new FormatException(mask?"Geçerli bir alt ağ maskesi gir.":"Geçerli bir IPv4 adresi gir.");
            for(int i=0;i<4;i++) {
                if(items[i].Length<1 || items[i].Length>3 || items[i].Any(c=>c<'0'||c>'9') ||
                    !byte.TryParse(items[i],NumberStyles.None,Invariant,out octets[i]))
                    throw new FormatException(mask?"Geçerli bir alt ağ maskesi gir.":"Geçerli bir IPv4 adresi gir: "+text);
            }
            if (mask) {
                uint m=((uint)octets[0]<<24)|((uint)octets[1]<<16)|((uint)octets[2]<<8)|octets[3];
                uint inverse=~m;
                if(m==0 || (inverse & unchecked(inverse+1))!=0) throw new FormatException("Alt ağ maskesi bitleri kesintisiz olmalı: "+text);
            } else if (octets[0]==0 || octets[0]==127 || octets[0]>=224) {
                throw new FormatException("Ethernet için bir tekil IPv4 adresi gir: "+text);
            }
            return new IPAddress(octets).ToString();
        }
        internal static EthernetSnapshot Validate(EthernetSnapshot requested) {
            if(requested==null)throw new ArgumentException("Ağ yapılandırması eksik.");
            if(requested.Dhcp)return new EthernetSnapshot{Dhcp=true};
            var ip=requested.Addresses??new string[0];
            var mask=requested.Masks??new string[0];
            var gateways=requested.Gateways??new string[0];
            var costs=requested.GatewayCosts??new ushort[0];
            if(ip.Length==0||ip.Length>64||ip.Length!=mask.Length)throw new ArgumentException("1–64 IPv4 adresi ve her biri için bir maske gerekli.");
            if(gateways.Length>5)throw new ArgumentException("En fazla beş IPv4 ağ geçidi eklenebilir.");
            ip=ip.Select(x=>CanonicalAddress(x)).ToArray();
            if(ip.Distinct(StringComparer.Ordinal).Count()!=ip.Length)throw new ArgumentException("Aynı IPv4 adresini bir kez ekle.");
            var uniqueGateways=gateways.Select(x=>CanonicalAddress(x)).ToArray();
            if(uniqueGateways.Distinct(StringComparer.Ordinal).Count()!=uniqueGateways.Length)throw new ArgumentException("Aynı ağ geçidini bir kez ekle.");
            return new EthernetSnapshot{Addresses=ip,Masks=mask.Select(m=>CanonicalAddress(string.IsNullOrWhiteSpace(m)?DefaultMask:m,true)).ToArray(),
                Gateways=uniqueGateways,GatewayCosts=Enumerable.Range(0,gateways.Length).Select(i=>i<costs.Length&&costs[i]>=1&&costs[i]<=9999?costs[i]:(ushort)1).ToArray()};
        }

        static string BackupName(Guid id)=>id.ToString("D");
        static EthernetSnapshot ReadBackup(Guid id) {
            using (var k = Registry.LocalMachine.OpenSubKey(BackupKey,false)) {
                var json=k?.GetValue(BackupName(id)) as string;
                if(string.IsNullOrWhiteSpace(json))throw new InvalidOperationException("Bu Ethernet adaptörü için kayıtlı yedek yok.");
                return Validate(new JavaScriptSerializer().Deserialize<EthernetSnapshot>(json));
            }
        }
        static void WriteBackup(Guid id,EthernetSnapshot value) {
            using (var k=Registry.LocalMachine.CreateSubKey(BackupKey))
                k.SetValue(BackupName(id),new JavaScriptSerializer().Serialize(value),RegistryValueKind.String);
        }
        internal static void RunElevated(string[] args) {
            if (args==null||args.Length<2||!Guid.TryParse(args[1],out var id))throw new ArgumentException("Ethernet adaptörü kimliği geçersiz.");
            var row=ListAdapters().SingleOrDefault(r=>r.Id==id);
            if(row==null || !row.HasWmi)throw new InvalidOperationException("Seçilen Ethernet adaptörü artık kullanılabilir değil.");
            switch(args[0]) {
                case "eth-speed" when args.Length==3:
                    ChangeSpeed(row,args[2]);return;
                case "eth-apply" when args.Length==3:
                    if(args[2].Length>24000)throw new ArgumentException("Ağ yapılandırması çok uzun.");
                    UpdateAddresses(row,Validate(new JavaScriptSerializer().Deserialize<EthernetSnapshot>(args[2])),false);return;
                case "eth-restore" when args.Length==2:
                    UpdateAddresses(row,ReadBackup(id),true);return;
                default: throw new ArgumentException("Bilinmeyen Ethernet işlemi.");
            }
        }
        static ManagementObject Load(string className,uint index) {
            var obj=new ManagementObject(@"root\cimv2",className+".Index="+index.ToString(Invariant),null);
            try{obj.Get();return obj;}catch {obj.Dispose();throw;}
        }
        static bool Configure(ManagementObject cfg,string method, params KeyValuePair<string,object>[] values) {
            using(var arguments=values.Length==0?null:cfg.GetMethodParameters(method)) {
                foreach(var pair in values)arguments[pair.Key]=pair.Value;
                using(var result=cfg.InvokeMethod(method,arguments,new InvokeMethodOptions { Timeout=TimeSpan.FromSeconds(15) })) {
                    if(result==null || result["ReturnValue"]==null)throw new InvalidOperationException(method+" sonucu alınamadı.");
                    var code=Convert.ToUInt32(result["ReturnValue"],Invariant);
                    if(code>1)throw new InvalidOperationException(method+" işlemini Windows kabul etmedi (kod "+code+").");
                    return code==1;
                }
            }
        }
        static KeyValuePair<string,object> Arg(string k,object v)=>new KeyValuePair<string,object>(k,v);
        static bool ApplySnapshot(ManagementObject cfg,EthernetSnapshot target,EthernetSnapshot original) {
            if(target.Dhcp)return Configure(cfg,"EnableDHCP");
            bool reboot=Configure(cfg,"EnableStatic",Arg("IPAddress",target.Addresses),Arg("SubnetMask",target.Masks));
            if(target.Gateways.Length!=0) {
                reboot|=Configure(cfg,"SetGateways",Arg("DefaultIPGateway",target.Gateways),Arg("GatewayCostMetric",target.GatewayCosts));
            } else if(!original.Dhcp && original.Gateways.Length!=0) {
                // The provider may reject clearing routes on some drivers; surface the error and restore the pre-change snapshot.
                reboot|=Configure(cfg,"SetGateways",Arg("DefaultIPGateway",new string[0]),Arg("GatewayCostMetric",new ushort[0]));
            }
            return reboot;
        }
        static void UpdateAddresses(EthernetAdapter row,EthernetSnapshot target,bool restoring) {
            if(!row.Configurable)throw new InvalidOperationException("Bu adaptör IPv4 yapılandırmasına açık değil. Windows ağ ayarından Ethernet/IPv4’ü etkinleştir.");
            using (var cfg=Load("Win32_NetworkAdapterConfiguration",row.Index)) {
                if(!Guid.TryParse(Text(cfg,"SettingID"),out var actual)||actual!=row.Id)throw new InvalidOperationException("Adaptör eşleşmesi değişti; listeyi yenile.");
                var before=FromWmi(cfg);
                if(!before.Dhcp && (before.Addresses.Length==0 || before.Masks.Any(string.IsNullOrWhiteSpace)))
                    throw new InvalidOperationException("Windows mevcut statik IPv4 ayarlarını tam bildirmediği için güvenli yedek alınamadı; değişiklik yapılmadı.");
                before=Validate(before);
                if(!restoring)WriteBackup(row.Id,before);
                bool reboot;
                try{reboot=ApplySnapshot(cfg,target,before);}
                catch(Exception applyError) {
                    try{ApplySnapshot(cfg,before,target);}
                    catch(Exception undoError){throw new InvalidOperationException("IPv4 uygulanamadı ve otomatik geri alma tamamlanamadı. Yedek korundu. "+applyError.Message+" Geri alma: "+undoError.Message);}
                    throw new InvalidOperationException("IPv4 uygulanamadı; ilk ayarlara dönüldü. "+applyError.Message);
                }
                if(restoring) {
                    try {WriteBackup(row.Id,before);}
                    catch(Exception){System.Windows.MessageBox.Show("Önceki ayar geri yüklendi, ancak bunun için yeni bir geri alma yedeği oluşturulamadı.","PC Manager");}
                }
                if(reboot)System.Windows.MessageBox.Show("Windows bu değişiklik için yeniden başlatma istiyor.","PC Manager");
            }
        }
        static void SwitchAdapter(ManagementObject adapter,string method) {
            var code=adapter.InvokeMethod(method,(object[])null);
            if(code==null || Convert.ToUInt32(code,Invariant)!=0)throw new InvalidOperationException("Windows adaptörün "+method+" işlemini kabul etmedi ("+code+").");
        }
        static void ChangeSpeed(EthernetAdapter row,string value) {
            if(value==null||value.Length>128||row.Enabled==null)throw new InvalidOperationException("Adaptörün hızı uygulanabilir durumda değil.");
            using(var driver=DriverKey(row.Id,true))
            using(var setting=SpeedParameter(driver,out var keyword))
            using(var adapter=Load("Win32_NetworkAdapter",row.Index)) {
                if(setting==null||!SpeedChoices(setting).Any(s=>string.Equals(s.Key,value,StringComparison.Ordinal)))
                    throw new InvalidOperationException("Bu hız/dupleks değerini yüklü sürücü sunmuyor.");
                if(!Guid.TryParse(Text(adapter,"GUID"),out var actual)||actual!=row.Id)throw new InvalidOperationException("Adaptör eşleşmesi değişti; listeyi yenile.");
                var previous=driver.GetValue(keyword,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                var kind=previous==null?RegistryValueKind.String:driver.GetValueKind(keyword);
                object next=value;
                if(kind==RegistryValueKind.DWord) {
                    if(!int.TryParse(value,NumberStyles.None,Invariant,out var numeric))throw new InvalidOperationException("Sürücü hız ayarı sayısal değer bekliyor.");
                    next=numeric;
                }else if(kind!=RegistryValueKind.String && kind!=RegistryValueKind.ExpandString){
                    throw new InvalidOperationException("Sürücünün hız ayarı desteklenmeyen bir kayıt türü kullanıyor.");
                }
                if(string.Equals(Convert.ToString(previous,Invariant),value,StringComparison.Ordinal))return;
                driver.SetValue(keyword,next,kind);
                if(row.Enabled!=true)return; // already disabled: driver reads its value on next enable
                bool disabled=false;
                try {
                    SwitchAdapter(adapter,"Disable");disabled=true;
                    Thread.Sleep(450);
                    SwitchAdapter(adapter,"Enable");
                } catch(Exception e) {
                    bool restored=true;
                    try{if(previous==null)driver.DeleteValue(keyword,false);else driver.SetValue(keyword,previous,kind);}
                    catch(Exception){restored=false;}
                    if(disabled){try{SwitchAdapter(adapter,"Enable");}catch(Exception){restored=false;}}
                    if(!restored)throw new InvalidOperationException("Hız değişikliği tamamlanmadı; adaptörün ayarını ve açık olduğunu Windows’tan kontrol et. "+e.Message);
                    throw new InvalidOperationException("Hız değişikliği tamamlanmadı; önceki ayar geri yüklendi. "+e.Message);
                }
            }
        }
    }
}
