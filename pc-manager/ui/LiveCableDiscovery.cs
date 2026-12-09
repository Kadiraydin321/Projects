using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace PCManager {
    internal static class LiveCableDiscovery {
        [DllImport("iphlpapi.dll")]
        static extern int GetIpNetTable(IntPtr table,ref int size,bool order);
        internal static IEnumerable<string> Candidates(bool harogic){
            if(harogic)yield return "127.0.0.1";
            int size=0;
            if(GetIpNetTable(IntPtr.Zero,ref size,false)!=122||size<4||size>1024*1024)yield break;
            var current=CurrentNetworks();
            var seen=new HashSet<string>();
            IntPtr buffer=Marshal.AllocHGlobal(size);
            try{
                if(GetIpNetTable(buffer,ref size,false)!=0)yield break;
                int entries=Math.Min(Marshal.ReadInt32(buffer),(size-4)/24);
                for(int i=0;i<entries&&seen.Count<12;i++){
                    int row=4+24*i,index=Marshal.ReadInt32(buffer,row),kind=Marshal.ReadInt32(buffer,row+20);
                    if(kind!=3&&kind!=4)continue;
                    byte[] ip=BitConverter.GetBytes(Marshal.ReadInt32(buffer,row+16));
                    if(ip[0]==0||ip[0]==127||ip[0]>=224)continue;
                    if(!current.Any(x=>x.Item1==index&&OnLink(x.Item2,x.Item3,ip)))continue;
                    var address=new IPAddress(ip).ToString();
                    if(seen.Add(address))yield return address;
                }
            }finally{Marshal.FreeHGlobal(buffer);}
        }
        static List<Tuple<int,byte[],byte[]>> CurrentNetworks(){
            var current=new List<Tuple<int,byte[],byte[]>>();
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback||
                    nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
                try{
                    var p=nic.GetIPProperties();var ipv4=p.GetIPv4Properties();
                    if(ipv4==null)continue;
                    int index=ipv4.Index;
                    foreach(var a in p.UnicastAddresses.Where(x=>x.Address.AddressFamily==AddressFamily.InterNetwork&&x.IPv4Mask!=null))
                        current.Add(Tuple.Create(index,a.Address.GetAddressBytes(),a.IPv4Mask.GetAddressBytes()));
                }catch(NetworkInformationException){}
            }
            return current;
        }
        internal static IEnumerable<string> OnLocalNetwork(IEnumerable<string> input){
            var networks=CurrentNetworks();
            foreach(string s in input){
                if(!IPAddress.TryParse(s,out var ip)||ip.AddressFamily!=AddressFamily.InterNetwork)continue;
                var bytes=ip.GetAddressBytes();
                if(bytes[0]==0||bytes[0]==127||bytes[0]>=224)continue;
                if(networks.Any(x=>OnLink(x.Item2,x.Item3,bytes)))yield return ip.ToString();
            }
        }
        internal static bool OnLink(byte[] self,byte[] mask,byte[] target){
            if(self.SequenceEqual(target)||mask.All(b=>b==0))return false;
            bool host=false,other=false;
            for(int j=0;j<4;j++){
                if((self[j]&mask[j])!=(target[j]&mask[j]))return false;
                int bits=target[j]&~mask[j];
                host|=bits!=0;other|=bits!=(255&~mask[j]);
            }
            return host&&other;
        }
    }
}
