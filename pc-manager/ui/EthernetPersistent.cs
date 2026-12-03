using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace PCManager {
    // Registry is read only here. Changes use the documented NetTCPIP persistent store.
    internal static class EthernetPersistent {
        const string Interfaces=@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;

        [DllImport("iphlpapi.dll", ExactSpelling=true)]
        static extern uint ConvertInterfaceGuidToLuid(ref Guid interfaceGuid,out ulong interfaceLuid);
        [DllImport("iphlpapi.dll", ExactSpelling=true)]
        static extern uint ConvertInterfaceLuidToIndex(ref ulong interfaceLuid,out uint interfaceIndex);

        internal static bool TryIndex(Guid id,out uint index) {
            index=0;
            return id!=Guid.Empty && ConvertInterfaceGuidToLuid(ref id,out var luid)==0 &&
                ConvertInterfaceLuidToIndex(ref luid,out index)==0 && index>0;
        }
        static string[] Values(object value) {
            if(value is string[] strings)return strings.Select(x=>x?.Trim()??"").ToArray();
            if(value is string text)return text.Split(new[]{',',';',' ','\t'},StringSplitOptions.RemoveEmptyEntries);
            if(value is int number)return new[]{number.ToString(Invariant)};
            return new string[0];
        }
        static bool Placeholder(string value)=>string.IsNullOrWhiteSpace(value)||value=="0.0.0.0";
        internal static EthernetSnapshot Decode(object dhcpValue,object ipValue,object maskValue,object gatewayValue,object costValue) {
            var dhcpFlag=Convert.ToString(dhcpValue,Invariant);
            if(dhcpFlag=="1")return new EthernetSnapshot{Dhcp=true};
            if(dhcpFlag!="0")return null;
            if(ipValue==null)return null; // absence is unknown, not a known empty static configuration
            var addresses=Values(ipValue);var masks=Values(maskValue);
            var gateways=Values(gatewayValue);var costs=Values(costValue);
            var ipList=new List<string>();var maskList=new List<string>();
            var gatewayList=new List<string>();var costList=new List<ushort>();
            try {
                for(int i=0;i<addresses.Length;i++){
                    if(Placeholder(addresses[i]))continue;
                    if(i>=masks.Length||Placeholder(masks[i]))return null;
                    ipList.Add(EthernetPlatform.CanonicalAddress(addresses[i]));
                    maskList.Add(EthernetPlatform.CanonicalAddress(masks[i],true));
                }
                for(int i=0;i<gateways.Length;i++){
                    if(Placeholder(gateways[i]))continue;
                    gatewayList.Add(EthernetPlatform.CanonicalAddress(gateways[i]));
                    costList.Add(i<costs.Length&&ushort.TryParse(costs[i],NumberStyles.None,Invariant,out var c)&&c>=1&&c<=9999?c:(ushort)1);
                }
                if(ipList.Count==0&&gatewayList.Count!=0)return null;
                if(ipList.Distinct(StringComparer.Ordinal).Count()!=ipList.Count||
                    gatewayList.Distinct(StringComparer.Ordinal).Count()!=gatewayList.Count)return null;
                return new EthernetSnapshot{Addresses=ipList.ToArray(),Masks=maskList.ToArray(),Gateways=gatewayList.ToArray(),GatewayCosts=costList.ToArray()};
            } catch(FormatException){return null;}
        }
        static EthernetSnapshot ReadRegistry(Guid id) {
            try {
                using(var key=Registry.LocalMachine.OpenSubKey(Interfaces+"\\"+id.ToString("B").ToUpperInvariant(),false)) {
                    return key==null?null:Decode(key.GetValue("EnableDHCP"),key.GetValue("IPAddress"),key.GetValue("SubnetMask"),
                        key.GetValue("DefaultGateway"),key.GetValue("DefaultGatewayMetric"));
                }
            }catch(UnauthorizedAccessException){return null;}catch(System.Security.SecurityException){return null;}catch(IOException){return null;}
        }
        // Modern Windows can expose the selected adapter through the documented WMIv2 Persistent store.
        // Windows 7 has no NetTCPIP provider; the exact-GUID registry snapshot remains its read path.
        static ManagementObjectSearcher QueryPersistent(string fields,string wmiClass,uint index,string filter="") =>
            new ManagementObjectSearcher(@"root\StandardCimv2","SELECT "+fields+" FROM "+wmiClass+
                " WHERE AddressFamily=2 AND Store=0 AND InterfaceIndex="+index.ToString(Invariant)+filter,
                new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromSeconds(3)});
        static string MaskForPrefix(byte prefix) {
            if(prefix==0||prefix>32)throw new FormatException("Geçersiz IPv4 önek uzunluğu.");
            uint bits=uint.MaxValue<<(32-prefix);
            return ((bits>>24)&255).ToString(Invariant)+"."+((bits>>16)&255).ToString(Invariant)+"."+
                ((bits>>8)&255).ToString(Invariant)+"."+(bits&255).ToString(Invariant);
        }
        static EthernetSnapshot ReadCim(Guid id) {
            if(!TryIndex(id,out var index))return null;
            try{
                string dhcp=null;
                using(var q=QueryPersistent("Dhcp","MSFT_NetIPInterface",index))
                using(var rows=q.Get()){
                    foreach(ManagementObject row in rows)using(row){
                        var next=Convert.ToString(row["Dhcp"],Invariant);
                        if(dhcp!=null&&dhcp!=next)return null;
                        dhcp=next;
                    }
                }
                if(dhcp=="1")return new EthernetSnapshot{Dhcp=true};
                if(dhcp!="0")return null;
                var ips=new List<string>();
                var masks=new List<string>();
                var gateways=new List<string>();
                var costs=new List<string>();
                using(var q=QueryPersistent("IPAddress,PrefixLength","MSFT_NetIPAddress",index))
                using(var rows=q.Get()){
                    foreach(ManagementObject row in rows)using(row){
                        var ip=Convert.ToString(row["IPAddress"],Invariant);
                        if(Placeholder(ip))continue;
                        ips.Add(ip);masks.Add(MaskForPrefix(Convert.ToByte(row["PrefixLength"],Invariant)));
                    }
                }
                // If the provider exposes only the interface, do not infer that a saved IP is absent.
                if(ips.Count==0)return null;
                using(var q=QueryPersistent("NextHop,RouteMetric","MSFT_NetRoute",index," AND DestinationPrefix='0.0.0.0/0'"))
                using(var rows=q.Get()){
                    foreach(ManagementObject row in rows)using(row){
                        var ip=Convert.ToString(row["NextHop"],Invariant);
                        if(Placeholder(ip))continue;
                        gateways.Add(ip);costs.Add(Convert.ToString(row["RouteMetric"],Invariant));
                    }
                }
                if(!TryIndex(id,out var current)||current!=index)return null;
                return Decode(dhcp,ips.ToArray(),masks.ToArray(),gateways.ToArray(),costs.ToArray());
            }catch(ManagementException){return null;}catch(UnauthorizedAccessException){return null;}catch(COMException){return null;}
            catch(FormatException){return null;}catch(OverflowException){return null;}
        }
        internal static EthernetSnapshot Read(Guid id)=>ReadRegistry(id)??ReadCim(id);
        internal static bool Same(EthernetSnapshot a,EthernetSnapshot b) {
            if(a==null||b==null||a.Dhcp!=b.Dhcp)return false;
            if(a.Dhcp)return true;
            if(a.Addresses.Length!=b.Addresses.Length||a.Masks.Length!=b.Masks.Length||a.Gateways.Length!=b.Gateways.Length)return false;
            return a.Addresses.Zip(a.Masks,(ip,mask)=>ip+"/"+mask).OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(
                b.Addresses.Zip(b.Masks,(ip,mask)=>ip+"/"+mask).OrderBy(x=>x,StringComparer.Ordinal),StringComparer.Ordinal)
                && a.Gateways.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(b.Gateways.OrderBy(x=>x,StringComparer.Ordinal),StringComparer.Ordinal);
        }
        static string CommandPrefix(uint index,string verb)=>"interface ipv4 "+verb+" address name="+index.ToString(Invariant);
        internal static string[] Arguments(uint index,EthernetSnapshot target) {
            if(index==0)throw new ArgumentException("Geçersiz Ethernet arayüz numarası.");
            string prefix=CommandPrefix(index,"set");
            if(target.Dhcp)return new[]{prefix+" source=dhcp store=persistent"};
            if(target.Addresses.Length==0)
                throw new InvalidOperationException("Windows bu adaptörde boş bir manuel IPv4 yapılandırması bildirdi. Bu durum güvenle geri yüklenemediği için değişiklik yapılmadı; önce Windows üzerinden tek bir IPv4 adresi kaydet veya DHCP’ye geç.");
            target=EthernetPlatform.Validate(target);
            if(target.Gateways.Length>target.Addresses.Length)
                throw new InvalidOperationException("Windows’a güvenli geri yükleme için ağ geçidi sayısı IPv4 adresi sayısını aşmamalı.");
            var commands=new List<string>();
            for(int i=0;i<target.Addresses.Length;i++){
                string cmd=i==0?prefix+" source=static":CommandPrefix(index,"add");
                cmd+=" address="+target.Addresses[i]+" mask="+target.Masks[i];
                if(i<target.Gateways.Length)cmd+=" gateway="+target.Gateways[i]+" gwmetric="+target.GatewayCosts[i].ToString(Invariant);
                else if(i==0)cmd+=" gateway=none";
                commands.Add(cmd+" store=persistent");
            }
            return commands.ToArray();
        }
        static void Invoke(string args) {
            var netsh=Path.Combine(Environment.SystemDirectory,"netsh.exe");
            if(!File.Exists(netsh))throw new FileNotFoundException("Windows netsh.exe bulunamadı.",netsh);
            var encoding=Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            using(var p=Process.Start(new ProcessStartInfo(netsh,args){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=encoding,StandardErrorEncoding=encoding,WorkingDirectory=Environment.SystemDirectory
            })){
                if(p==null)throw new InvalidOperationException("Windows ağ ayar aracı başlatılamadı.");
                var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(12000)){
                    try{if(!p.HasExited)p.Kill();}catch(InvalidOperationException){}
                    p.WaitForExit(500);
                    throw new TimeoutException("Windows ağ ayar aracı yanıt vermedi.");
                }
                if(p.ExitCode==0)return;
                var reason=(stderr.GetAwaiter().GetResult()+" "+stdout.GetAwaiter().GetResult()).Trim();
                if(reason.Length>550)reason=reason.Substring(0,550);
                throw new InvalidOperationException("Windows IPv4 değişikliğini kabul etmedi (netsh "+p.ExitCode+"). "+reason);
            }
        }
        internal static void Apply(Guid id,uint index,EthernetSnapshot target) {
            foreach(var command in Arguments(index,target)){
                // Check the exact GUID still maps to this index immediately before every individual command.
                if(!TryIndex(id,out var mapped)||mapped!=index)throw new InvalidOperationException("Adaptör eşleşmesi değişti; listeyi yenile.");
                Invoke(command);
            }
            for(int wait=0;wait<12;wait++) {
                if(Same(ReadRegistry(id),target))return;
                Thread.Sleep(180);
            }
            if(Same(ReadCim(id),target))return;
            throw new InvalidOperationException("Ayar komutu tamamlandı, ancak kayıtlı IPv4 ayarları geri okunarak doğrulanamadı.");
        }
    }
}
