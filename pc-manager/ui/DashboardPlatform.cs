using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PCManager {
    sealed class DashboardReading {
        public double? Cpu, Ram;
        public ulong RamUsed, RamTotal;
        public string Ip, Remote, Firewall;
        public bool HasIp;
        public bool? PrivateFirewall;
        public bool FirewallEditable;
        public readonly List<DashboardDisk> Disks=new List<DashboardDisk>();
    }
    sealed class DashboardDisk {
        public string Name;
        public long Used, Total;
    }
    sealed class DashboardPlatform {
        [StructLayout(LayoutKind.Sequential)]
        struct NativeTime {
            internal uint Low, High;
            internal ulong Value=>((ulong)High<<32)|Low;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus {
            internal uint Size, Load;
            internal ulong TotalPhysical, FreePhysical, TotalPageFile, FreePageFile, TotalVirtual, FreeVirtual, FreeVirtualExtended;
        }
        [DllImport("kernel32.dll")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GetSystemTimes(out NativeTime idle,out NativeTime kernel,out NativeTime user);
        [DllImport("kernel32.dll")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        ulong lastIdle,lastKernel,lastUser;
        bool haveCpu;
        internal double? Cpu(){
            if(!GetSystemTimes(out var idle,out var kernel,out var user))return null;
            var result=haveCpu?CpuPercent(lastIdle,lastKernel,lastUser,idle.Value,kernel.Value,user.Value):null;
            lastIdle=idle.Value;lastKernel=kernel.Value;lastUser=user.Value;haveCpu=true;
            return result;
        }
        internal static double? CpuPercent(ulong oldIdle,ulong oldKernel,ulong oldUser,ulong idle,ulong kernel,ulong user){
            if(idle<oldIdle||kernel<oldKernel||user<oldUser)return null;
            double total=(double)(kernel-oldKernel)+(user-oldUser);
            if(total==0||idle-oldIdle>total)return null;
            return 100*(1-(idle-oldIdle)/total);
        }
        internal DashboardReading Read(){
            var d=new DashboardReading {Cpu=Cpu()};
            var mem=new MemoryStatus {Size=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
            if(GlobalMemoryStatusEx(ref mem)&&mem.TotalPhysical>0&&mem.FreePhysical<=mem.TotalPhysical){
                d.RamUsed=mem.TotalPhysical-mem.FreePhysical;d.RamTotal=mem.TotalPhysical;
                d.Ram=100*(double)d.RamUsed/d.RamTotal;
            }
            try {
                var ips=new List<string>();
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
                    try {
                        var text=nic.GetIPProperties().UnicastAddresses.Select(x=>x.Address)
                            .Where(a=>a.AddressFamily==AddressFamily.InterNetwork||a.AddressFamily==AddressFamily.InterNetworkV6)
                            .Select(a=>a.ToString()).Distinct().ToArray();
                        if(text.Length>0)ips.Add(nic.Name+": "+string.Join("  •  ",text));
                    } catch(NetworkInformationException){}
                }
                d.HasIp=ips.Count>0;
                d.Ip=ips.Count==0?"Etkin adaptör adresi yok.":string.Join(Environment.NewLine,ips);
            } catch {d.Ip="Adresler okunamadı.";}
            try {
                foreach(var drive in DriveInfo.GetDrives()){
                    try {
                        if(drive.DriveType!=DriveType.Fixed||!drive.IsReady)continue;
                        long size=drive.TotalSize,free=drive.TotalFreeSpace;
                        if(size>0&&free>=0&&free<=size)d.Disks.Add(new DashboardDisk{Name=drive.Name,Used=size-free,Total=size});
                    } catch(IOException){} catch(UnauthorizedAccessException){}
                }
            } catch(IOException){} catch(UnauthorizedAccessException){}
            try{d.Remote=RemoteStatus();}catch{d.Remote="RDP durumu okunamadı.";}
            try {
                UsePolicy(p=>{
                    d.PrivateFirewall=FirewallEnabled(p);
                    int active=(int)Property(p,"CurrentProfileTypes");
                    d.FirewallEditable=!HasManagedPrivateState()&&(int)Property(p,"LocalPolicyModifyState")==0;
                    string state=d.PrivateFirewall==true?"Açık":"Kapalı";
                    d.Firewall="Özel ağ profili: "+state+((active&PrivateProfile)!=0?" (etkin)":" (şu anda etkin değil)")+
                        (d.FirewallEditable?"":" • Windows/kurum ilkesi değişikliği engelliyor olabilir.");
                });
            } catch {d.Firewall="Windows güvenlik duvarının durumu okunamadı.";d.PrivateFirewall=null;d.FirewallEditable=false;}
            return d;
        }
        const string TerminalSettings=@"SYSTEM\CurrentControlSet\Control\Terminal Server";
        static string RemoteStatus(){
            using(var policy=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services"))
            using(var settings=Registry.LocalMachine.OpenSubKey(TerminalSettings))
            using(var transport=Registry.LocalMachine.OpenSubKey(TerminalSettings+@"\WinStations\RDP-Tcp")){
                object deny=policy?.GetValue("fDenyTSConnections")??settings?.GetValue("fDenyTSConnections");
                if(!(deny is int))return "RDP ayarı okunamadı.";
                if((int)deny!=0)return "Windows ayarlarında RDP kapalı.";
                object configuredPort=transport?.GetValue("PortNumber");
                if(!(configuredPort is int)||(int)configuredPort<1||(int)configuredPort>65535)
                    return "RDP açık; dinleme portu doğrulanamadı.";
                int port=(int)configuredPort;
                bool listening=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
                    .Any(ep=>ep.Port==port&&!System.Net.IPAddress.IsLoopback(ep.Address));
                return listening
                    ?"RDP açık • TCP "+port+" yerelde dinleniyor. Ağdan erişim doğrulanmadı."
                    :"RDP ayarı açık • TCP "+port+" için yerel dinleyici bulunamadı.";
            }
        }
        const int PrivateProfile=2;
        const string FirewallPolicy=@"SOFTWARE\Policies\Microsoft\WindowsFirewall\PrivateProfile";
        static bool HasManagedPrivateState(){
            using(var key=Registry.LocalMachine.OpenSubKey(FirewallPolicy))return key?.GetValue("EnableFirewall")!=null;
        }
        static void UsePolicy(Action<object> action){
            var type=Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if(type==null)throw new PlatformNotSupportedException();
            var policy=Activator.CreateInstance(type);
            try{action(policy);}
            finally{if(Marshal.IsComObject(policy))Marshal.FinalReleaseComObject(policy);}
        }
        static object Property(object policy,string key,params object[] args)=>policy.GetType().InvokeMember(key,BindingFlags.GetProperty,null,policy,args);
        static bool FirewallEnabled(object policy)=>(bool)Property(policy,"FirewallEnabled",PrivateProfile);
        internal static int RunFirewall(string[] args){
            if(args.Length!=2||(args[1]!="on"&&args[1]!="off"))return 2;
            if(!AdminSession.IsAdministrator())return 3;
            try{
                bool desired=args[1]=="on";
                UsePolicy(p=>{
                    if(HasManagedPrivateState()||(int)Property(p,"LocalPolicyModifyState")!=0)throw new UnauthorizedAccessException();
                    if(FirewallEnabled(p)!=desired)p.GetType().InvokeMember("FirewallEnabled",BindingFlags.SetProperty,null,p,new object[]{PrivateProfile,desired});
                    if(FirewallEnabled(p)!=desired)throw new UnauthorizedAccessException();
                });
                return 0;
            }catch{return 4;}
        }
    }
}
