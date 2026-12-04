using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        public uint Index, Ipv4Index;
        public string Name, Hardware, LinkSpeed;
        public bool HasWmi, Configurable, BackupAvailable;
        public bool? Enabled;
        public string CurrentSpeedKey;
        public List<SpeedSetting> Speeds = new List<SpeedSetting>();
        public EthernetSnapshot Snapshot;
        public EthernetSnapshot Active;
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
        internal static bool IsEthernet(NetworkInterfaceType t) => t == NetworkInterfaceType.Ethernet || t == NetworkInterfaceType.Ethernet3Megabit ||
            t == NetworkInterfaceType.FastEthernetFx || t == NetworkInterfaceType.FastEthernetT || t == NetworkInterfaceType.GigabitEthernet;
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
        internal static (EthernetSnapshot Active,string LinkSpeed) ReadActive(Guid id){
            try {
                var n=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x=>Guid.TryParse(x.Id,out var found)&&found==id);
                return (n?.OperationalStatus==OperationalStatus.Up?FromManaged(n):null,FormatSpeed(n));
            }catch(NetworkInformationException){return (null,"Bağlantı yok veya hız bildirilmiyor");}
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
                    Hardware = n.Description, LinkSpeed = FormatSpeed(n), Active = n.OperationalStatus==OperationalStatus.Up?FromManaged(n):null };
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
                            row=new EthernetAdapter { Id=id, LinkSpeed="Bağlantı yok veya hız bildirilmiyor" };
                            rows.Add(id,row);
                        }
                        if (item["Index"] == null) continue;
                        row.Index=Convert.ToUInt32(item["Index"],Invariant);row.HasWmi=true;
                        row.Name=First(Text(item,"NetConnectionID"),row.Name,Text(item,"Name"));
                        row.Hardware=First(Text(item,"Name"),row.Hardware);
                        row.Enabled=item["NetEnabled"] is bool ? (bool?)((bool)item["NetEnabled"]) : null;
                    }
                }
            } catch (ManagementException) { } catch (UnauthorizedAccessException) { } catch (System.Runtime.InteropServices.COMException) { }
            foreach (var row in rows.Values) {
                row.Snapshot=EthernetPersistent.Read(row.Id);
                row.Configurable=row.Snapshot!=null&&EthernetPersistent.TryIndex(row.Id,out row.Ipv4Index);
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
            if(row==null)throw new InvalidOperationException("Seçilen Ethernet adaptörü artık kullanılabilir değil.");
            switch(args[0]) {
                case "eth-speed" when args.Length==3:
                    if(!row.HasWmi)throw new InvalidOperationException("Windows sürücü ayarı bu adaptörde kullanılamıyor.");
                    ChangeSpeed(row,args[2]);return;
                case "eth-apply" when args.Length==3:
                    if(args[2].Length>24000)throw new ArgumentException("Ağ yapılandırması çok uzun.");
                    UpdateAddresses(row,Validate(new JavaScriptSerializer().Deserialize<EthernetSnapshot>(args[2])),false);return;
                case "eth-restore" when args.Length==2:
                    UpdateAddresses(row,ReadBackup(id),true);return;
                default: throw new ArgumentException("Bilinmeyen Ethernet işlemi.");
            }
        }
        static void UpdateAddresses(EthernetAdapter row,EthernetSnapshot target,bool restoring) {
            if(!row.Configurable || !EthernetPersistent.TryIndex(row.Id,out var index) || index!=row.Ipv4Index)
                throw new InvalidOperationException("Bu adaptörün kayıtlı IPv4 ayarları veya arayüz kimliği şu anda okunamadı. Listeyi yenile; kablonun bağlı olması gerekmez.");
            var before=EthernetPersistent.Read(row.Id);
            if(before==null)throw new InvalidOperationException("Önceki ayarlar güvenli biçimde okunamadı; değişiklik yapılmadı.");
            // Before touching networking, confirm both forward and rollback requests can be represented.
            EthernetPersistent.Arguments(index,before);
            EthernetPersistent.Arguments(index,target);
            if(EthernetPersistent.Same(before,target))return;
            if(!restoring)WriteBackup(row.Id,before);
            try{EthernetPersistent.Apply(row.Id,index,target);}
            catch(Exception applyError) {
                if(EthernetPersistent.Same(EthernetPersistent.Read(row.Id),before))
                    throw new InvalidOperationException("IPv4 uygulanamadı; önceki kayıtlı ayarlar değişmedi. "+applyError.Message);
                try{EthernetPersistent.Apply(row.Id,index,before);}
                catch(Exception undoError) {
                    // A failed restore must not leave the new starting state without a recovery snapshot.
                    if(restoring)try{WriteBackup(row.Id,before);}catch(Exception){}
                    throw new InvalidOperationException("IPv4 uygulanamadı ve otomatik geri alma doğrulanamadı. "+applyError.Message+" Geri alma: "+undoError.Message);
                }
                throw new InvalidOperationException("IPv4 uygulanamadı; önceki kayıtlı ayarlar geri yüklendi. "+applyError.Message);
            }
            if(restoring) {
                try{WriteBackup(row.Id,before);}
                catch(Exception){System.Windows.MessageBox.Show("Önceki ayar geri yüklendi, ancak yeni geri alma yedeği yazılamadı.","PC Manager");}
            }
        }
        sealed class AdapterIdentity {
            public string DeviceId, PnpId;
        }
        internal static string AdapterSpeedQuery(uint index) =>
            "SELECT * FROM Win32_NetworkAdapter WHERE Index="+index.ToString(Invariant);
        internal static bool MatchesSpeedAdapter(Guid wanted,string observedGuid,string deviceId,string pnpId,
            string expectedDeviceId=null,string expectedPnpId=null) {
            if(wanted==Guid.Empty)return false;
            if(!string.IsNullOrWhiteSpace(observedGuid))
                return Guid.TryParse(observedGuid,out var seen)&&seen==wanted&&
                    (string.IsNullOrWhiteSpace(expectedPnpId)||string.IsNullOrWhiteSpace(pnpId)||
                     string.Equals(pnpId,expectedPnpId,StringComparison.OrdinalIgnoreCase));
            // Some drivers briefly omit GUID during an adapter restart. A match is safe only with BOTH
            // provider identities captured before Disable; a nonempty but different GUID always fails.
            return !string.IsNullOrWhiteSpace(expectedDeviceId)&&!string.IsNullOrWhiteSpace(expectedPnpId)&&
                string.Equals(deviceId,expectedDeviceId,StringComparison.Ordinal)&&
                string.Equals(pnpId,expectedPnpId,StringComparison.OrdinalIgnoreCase);
        }
        static ManagementObject FindSpeedAdapter(string query,Guid guid,AdapterIdentity restartIdentity) {
            using(var search=Query(query))
            using(var matches=search.Get()) {
                foreach(ManagementObject item in matches) {
                    bool keep=false;
                    try {
                        if(item.Path==null||!item.Path.IsInstance||!MatchesSpeedAdapter(guid,Text(item,"GUID"),
                            Text(item,"DeviceID"),Text(item,"PNPDeviceID"),restartIdentity?.DeviceId,restartIdentity?.PnpId))
                            continue;
                        // Do not synthesize Win32_NetworkAdapter.Index=...; Index is not the WMI instance key.
                        // Invoke on the actual returned management instance, whose path contains DeviceID.
                        keep=true;
                        return item;
                    }finally{if(!keep)item.Dispose();}
                }
            }
            return null;
        }
        static ManagementObject ResolveSpeedAdapter(EthernetAdapter row,AdapterIdentity restarting=null) {
            try {
                var match=FindSpeedAdapter(AdapterSpeedQuery(row.Index),row.Id,restarting);
                if(match!=null)return match;
                if(restarting!=null) {
                    match=FindSpeedAdapter("SELECT * FROM Win32_NetworkAdapter",row.Id,restarting);
                    if(match!=null)return match;
                }
            }catch(ManagementException e){
                throw new InvalidOperationException("Windows Ethernet aygıtı WMI üzerinden çözülemedi ("+e.ErrorCode+").",e);
            }catch(System.Runtime.InteropServices.COMException e){
                throw new InvalidOperationException("Windows Ethernet sürücü sağlayıcısı yanıt vermedi (0x"+e.ErrorCode.ToString("X8",Invariant)+").",e);
            }
            throw new InvalidOperationException("Seçili Ethernet aygıtı Windows’ta doğrulanamadı. Listeyi yenile ve tekrar dene.");
        }
        static ManagementObject ResolveRestartedSpeedAdapter(EthernetAdapter row,AdapterIdentity identity) {
            var timer=Stopwatch.StartNew();
            while(true){
                try{return ResolveSpeedAdapter(row,identity);}
                catch(InvalidOperationException) when(timer.ElapsedMilliseconds<1800){Thread.Sleep(300);}
            }
        }
        static bool? EnabledState(ManagementObject adapter) =>
            adapter["NetEnabled"] is bool ? (bool?)((bool)adapter["NetEnabled"]) : null;
        static void SwitchAdapter(ManagementObject adapter,string method) {
            string action=method=="Disable"?"devre dışı bırakma":"yeniden etkinleştirme";
            try {
                using(var result=adapter.InvokeMethod(method,null,new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(10)})){
                    var code=result?["ReturnValue"];
                    if(code==null||Convert.ToUInt32(code,Invariant)!=0)
                        throw new InvalidOperationException("Windows Ethernet "+action+" isteğini kabul etmedi ("+(code??"sonuç alınamadı")+").");
                }
            }catch(ManagementException e){
                throw new InvalidOperationException("Ethernet "+action+" işlemi başlatılamadı ("+e.ErrorCode+").",e);
            }catch(System.Runtime.InteropServices.COMException e){
                throw new InvalidOperationException("Ethernet "+action+" için Windows yanıt vermedi (0x"+e.ErrorCode.ToString("X8",Invariant)+").",e);
            }
        }
        static void EnableAfterRestart(EthernetAdapter row,AdapterIdentity identity,bool reloadIfAlreadyEnabled) {
            // Disable can cause the provider to recreate its object; never reuse that prior instance for Enable.
            using(var current=ResolveRestartedSpeedAdapter(row,identity)) {
                if(EnabledState(current)==true) {
                    if(!reloadIfAlreadyEnabled)return;
                    SwitchAdapter(current,"Disable");
                } else {
                    SwitchAdapter(current,"Enable");
                    return;
                }
            }
            Thread.Sleep(450);
            using(var fresh=ResolveRestartedSpeedAdapter(row,identity))SwitchAdapter(fresh,"Enable");
        }
        static void ChangeSpeed(EthernetAdapter row,string value) {
            if(string.IsNullOrWhiteSpace(value)||value.Length>128)
                throw new InvalidOperationException("Geçerli bir Ethernet hız/dupleks seçeneği seç.");
            using(var driver=DriverKey(row.Id,true))
            using(var setting=SpeedParameter(driver,out var keyword))
            using(var adapter=ResolveSpeedAdapter(row)) {
                if(setting==null||!SpeedChoices(setting).Any(s=>string.Equals(s.Key,value,StringComparison.Ordinal)))
                    throw new InvalidOperationException("Bu hız/dupleks değerini yüklü sürücü sunmuyor.");
                var enabled=EnabledState(adapter);
                if(!enabled.HasValue)
                    throw new InvalidOperationException("Windows bu adaptörün etkinlik durumunu bildirmedi; hız ayarı değiştirilmedi.");
                var identity=new AdapterIdentity{DeviceId=Text(adapter,"DeviceID"),PnpId=Text(adapter,"PNPDeviceID")};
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
                if(!enabled.Value)return; // already disabled: driver reads its value on next enable
                bool mayHaveReloaded=false;
                try {
                    SwitchAdapter(adapter,"Disable");
                    mayHaveReloaded=true;
                    Thread.Sleep(450);
                    using(var fresh=ResolveRestartedSpeedAdapter(row,identity))SwitchAdapter(fresh,"Enable");
                } catch(Exception e) {
                    var recovery=new List<string>();
                    try{
                        if(previous==null)driver.DeleteValue(keyword,false);
                        else driver.SetValue(keyword,previous,kind);
                    }catch(Exception restoreError){recovery.Add("Önceki sürücü değeri geri yazılamadı: "+restoreError.Message);}
                    // A failing Disable can still take effect, so probe the original device on every failure.
                    try{EnableAfterRestart(row,identity,mayHaveReloaded&&recovery.Count==0);}
                    catch(Exception enableError){recovery.Add("Adaptörün yeniden etkinleştirilmesi doğrulanamadı: "+enableError.Message);}
                    if(recovery.Count>0)throw new InvalidOperationException("Hız değişikliği tamamlanmadı. "+e.Message+" "+string.Join(" ",recovery),e);
                    throw new InvalidOperationException("Hız değişikliği tamamlanmadı; önceki sürücü ayarı geri yüklendi. "+e.Message,e);
                }
            }
        }
    }
}
