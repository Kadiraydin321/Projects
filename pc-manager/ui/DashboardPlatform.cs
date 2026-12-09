using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Threading;

namespace PCManager {
    sealed class DashboardReading {
        public double? Cpu, Ram;
        public ulong RamUsed, RamTotal;
        public string Ip, Remote, Firewall;
        public bool HasIp;
        public bool? PrivateFirewall;
        public int FirewallActiveProfileMask, FirewallOffProfileMask;
        public bool FirewallEditable, FirewallAllOn, FirewallAllOff, FirewallProfilesKnown, WifiActive;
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
        long? lastCpuTimestamp;
        internal double? Cpu(){
            if(!GetSystemTimes(out var idle,out var kernel,out var user)){lastCpuTimestamp=null;return null;}
            // CPU use is a counter delta; do not average a long gap while the Dashboard was hidden.
            long now=Stopwatch.GetTimestamp();
            bool valid=lastCpuTimestamp.HasValue&&now>=lastCpuTimestamp.Value&&
                (now-lastCpuTimestamp.Value)/(double)Stopwatch.Frequency<=12;
            var result=valid?CpuPercent(lastIdle,lastKernel,lastUser,idle.Value,kernel.Value,user.Value):null;
            lastIdle=idle.Value;lastKernel=kernel.Value;lastUser=user.Value;lastCpuTimestamp=now;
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
            NetworkInterface[] adapters=null;
            try {
                var ips=new List<string>();
                adapters=NetworkInterface.GetAllNetworkInterfaces();
                foreach(var nic in adapters.Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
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
                    int active=(int)Property(p,"CurrentProfileTypes");
                    d.PrivateFirewall=FirewallEnabled(p);
                    d.FirewallEditable=!HasManagedState(PrivateProfile)&&(int)Property(p,"LocalPolicyModifyState")!=1;
                    var profiles=FirewallProfilePlan.All.ToDictionary(x=>x,x=>x==PrivateProfile?d.PrivateFirewall.Value:FirewallEnabled(p,x));
                    d.FirewallProfilesKnown=true;
                    d.FirewallActiveProfileMask=active;
                    d.FirewallOffProfileMask=profiles.Where(x=>!x.Value).Aggregate(0,(mask,x)=>mask|x.Key);
                    d.FirewallAllOn=profiles.Values.All(v=>v);d.FirewallAllOff=profiles.Values.All(v=>!v);
                    d.Firewall=string.Join("   ·   ",FirewallProfilePlan.All.Select(x=>FirewallProfilePlan.Label(x)+": "+
                        (profiles[x]?"Açık":"Kapalı")+((active&x)!=0?" (etkin)":"")));
                    d.WifiActive=adapters==null?IsWiFiActive():adapters.Any(IsActiveWifi);
                });
            } catch {d.Firewall="Windows güvenlik duvarının durumu okunamadı.";d.PrivateFirewall=null;d.FirewallEditable=false;d.FirewallProfilesKnown=false;}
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
        const int PrivateProfile=FirewallProfilePlan.Private;
        internal const string AllFirewallCommand="--dashboard-firewall-all";
        internal const int FirewallPolicyBlocked=4, FirewallPartial=6, FirewallBusy=7, FirewallWifiActive=8;

        static bool HasManagedState(int profile){
            string path=@"SOFTWARE\Policies\Microsoft\WindowsFirewall\"+FirewallProfilePlan.RegistryName(profile);
            using(var key=Registry.LocalMachine.OpenSubKey(path))return key?.GetValue("EnableFirewall")!=null;
        }
        static bool IsActiveWifi(NetworkInterface n)=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211&&n.OperationalStatus==OperationalStatus.Up;
        internal static bool IsWiFiActive()=>NetworkInterface.GetAllNetworkInterfaces().Any(IsActiveWifi);
        static void UsePolicy(Action<object> action){
            var type=Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if(type==null)throw new PlatformNotSupportedException();
            var policy=Activator.CreateInstance(type);
            try{action(policy);}
            finally{if(Marshal.IsComObject(policy))Marshal.FinalReleaseComObject(policy);}
        }
        static object Property(object policy,string key,params object[] args)=>policy.GetType().InvokeMember(key,BindingFlags.GetProperty,null,policy,args);
        static bool FirewallEnabled(object policy,int profile=PrivateProfile)=>(bool)Property(policy,"FirewallEnabled",profile);
        static void WriteFirewall(object policy,int profile,bool value)=>
            policy.GetType().InvokeMember("FirewallEnabled",BindingFlags.SetProperty,null,policy,new object[]{profile,value});
        internal static int RunFirewall(string[] args){
            if(args.Length!=2||(args[1]!="on"&&args[1]!="off"))return 2;
            bool all=args[0]==AllFirewallCommand;
            if(!all&&args[0]!="--dashboard-firewall-private")return 2;
            if(!AdminSession.IsAdministrator())return 3;
            try{
                using(var mutex=new Mutex(false,@"Global\PCManager_Dashboard_Firewall_Profiles_37845B4BCF674206A143C673DAD02163")){
                    try{if(!mutex.WaitOne(TimeSpan.FromSeconds(5)))return FirewallBusy;}
                    catch(AbandonedMutexException){}
                    try{
                        bool enable=args[1]=="on";
                        var profiles=all?FirewallProfilePlan.All:new[]{PrivateProfile};
                        UsePolicy(p=>{
                            int modify=(int)Property(p,"LocalPolicyModifyState");
                            FirewallProfilePlan.Apply(profiles,enable,all&&!enable&&IsWiFiActive(),x=>FirewallEnabled(p,x),
                                x=>(enable?modify!=1:modify==0)&&!HasManagedState(x),(x,value)=>WriteFirewall(p,x,value));
                        });
                        return 0;
                    }finally{mutex.ReleaseMutex();}
                }
            }catch(FirewallWifiActiveException){return FirewallWifiActive;}
            catch(DeviceFirewallRollbackException){return FirewallPartial;}
            catch(UnauthorizedAccessException){return FirewallPolicyBlocked;}
            catch(COMException e) when(unchecked((uint)e.HResult)==0x80070005u){return FirewallPolicyBlocked;}
            catch(Exception e){Console.Error.WriteLine(e);return FirewallPolicyBlocked;}
        }
    }
}
