using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace PCManager {
    internal static class SystemInventoryPlatform {
        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus {
            internal uint Size, Load;
            internal ulong TotalPhysical, FreePhysical, TotalPageFile, FreePageFile, TotalVirtual, FreeVirtual, FreeVirtualExtended;
        }
        [DllImport("kernel32.dll")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        [DllImport("kernel32.dll")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GetFirmwareType(out uint type);
        static string FirmwareMode(){
            try{
                if(GetFirmwareType(out uint type))return type==1?"Eski BIOS":type==2?"UEFI":"Bildirilmedi";
            }catch(EntryPointNotFoundException){}
            return "Bildirilmedi";
        }

        static string Value(ManagementBaseObject item,string key){
            try{return InventoryReport.Clean(Convert.ToString(item[key],CultureInfo.InvariantCulture));}
            catch(ManagementException){return "";}
        }
        static ulong UInt(ManagementBaseObject item,string key)=>ulong.TryParse(Value(item,key),NumberStyles.None,
            CultureInfo.InvariantCulture,out ulong n)?n:0;
        static string Tag(string name,string value)=>string.IsNullOrWhiteSpace(value)?null:name+": "+value;
        static string Join(params string[] values)=>string.Join(" · ",values.Where(x=>!string.IsNullOrWhiteSpace(x)));
        static string Caption(string value,string fallback)=>string.IsNullOrWhiteSpace(value)?fallback:value;
        static string WmiDate(ManagementBaseObject item,string key){
            try{
                var value=Value(item,key);
                return value.Length==0?null:ManagementDateTimeConverter.ToDateTime(value).ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture);
            }catch(ArgumentException){return null;}
        }
        static void Query(List<InventoryRow> rows,string category,string statement,CancellationToken cancellation,Func<ManagementBaseObject,InventoryRow> map){
            cancellation.ThrowIfCancellationRequested();
            int first=rows.Count;
            try{
                using(var search=new ManagementObjectSearcher(@"root\cimv2",statement,
                    new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromSeconds(2)}))
                using(var result=search.Get()){
                    foreach(ManagementObject entry in result){
                        using(entry){
                            cancellation.ThrowIfCancellationRequested();
                            rows.Add(map(entry));
                        }
                        if(rows.Count-first>=64)break;
                    }
                }
            }catch(Exception e) when(e is ManagementException||e is COMException||e is UnauthorizedAccessException||
                e is System.Security.SecurityException||e is InvalidOperationException){
                rows.Add(new InventoryRow(category,"WMI","Ayrıntılar okunamadı."));
            }
            if(rows.Count==first)rows.Add(new InventoryRow(category,"WMI","Ayrıntı bulunamadı."));
        }
        internal static List<InventoryRow> Read(CancellationToken cancellation){
            var rows=new List<InventoryRow>{
                new InventoryRow("Windows","Mimari",Environment.Is64BitOperatingSystem?"64 bit":"32 bit"),
                new InventoryRow("Bilgisayar ve BIOS","Başlatma modu",FirmwareMode())
            };
            var mem=new MemoryStatus{Size=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
            rows.Add(new InventoryRow("Bellek","Windows’un gördüğü fiziksel RAM",
                GlobalMemoryStatusEx(ref mem)&&mem.TotalPhysical>0?InventoryReport.Bytes(mem.TotalPhysical):null));
            rows.Add(new InventoryRow("İşlemci","Uygulamaya açık mantıksal işlemci sayısı",Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture)));
            int diskStart=rows.Count;
            try{
                foreach(var drive in DriveInfo.GetDrives()){
                    cancellation.ThrowIfCancellationRequested();
                    try{
                        if(drive.DriveType!=DriveType.Fixed)continue;
                        rows.Add(new InventoryRow("Yerel depolama",drive.Name,drive.IsReady?
                            drive.DriveFormat+" · "+InventoryReport.Bytes((ulong)drive.TotalSize)+" toplam · "+
                            InventoryReport.Bytes((ulong)drive.AvailableFreeSpace)+" kullanılabilir":"Hazır değil"));
                    }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){
                        rows.Add(new InventoryRow("Yerel depolama",drive.Name,"Ayrıntılar okunamadı."));
                    }
                }
            }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){
                rows.Add(new InventoryRow("Yerel depolama","Sürücü listesi","Okunamadı"));
            }
            if(rows.Count==diskStart)rows.Add(new InventoryRow("Yerel depolama","Sürücüler","Yerel sabit sürücü bulunamadı."));
            return rows;
        }
        static void AddAdapters(List<InventoryRow> rows,CancellationToken token){
            try{
                foreach(var n in NetworkInterface.GetAllNetworkInterfaces().Take(64)){
                    token.ThrowIfCancellationRequested();
                    if(n.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                    try{
                        string type=n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?"Wi-Fi":
                            n.NetworkInterfaceType==NetworkInterfaceType.Ethernet||n.NetworkInterfaceType==NetworkInterfaceType.GigabitEthernet?"Ethernet":n.NetworkInterfaceType.ToString();
                        string state=n.OperationalStatus==OperationalStatus.Up?"Etkin":n.OperationalStatus==OperationalStatus.Down?"Bağlı değil":"Durum: "+n.OperationalStatus;
                        long speed=n.OperationalStatus==OperationalStatus.Up?n.Speed:0;
                        rows.Add(new InventoryRow("Ağ bağdaştırıcıları",n.Name,Join(n.Description,type,state,
                            speed>0?(speed/1000000d).ToString("0.##",CultureInfo.GetCultureInfo("tr-TR"))+" Mb/sn":null)));
                    }catch(NetworkInformationException){
                        rows.Add(new InventoryRow("Ağ bağdaştırıcıları",n.Name,"Ayrıntılar okunamadı."));
                    }
                }
            }catch(Exception ex) when(ex is NetworkInformationException||ex is System.Security.SecurityException||ex is UnauthorizedAccessException){
                rows.Add(new InventoryRow("Ağ bağdaştırıcıları","Bağdaştırıcı listesi","Okunamadı"));
            }
        }
        static void QuerySystem(List<InventoryRow> rows,CancellationToken token){
            Query(rows,"Windows","SELECT Caption, Version, BuildNumber, InstallDate, LastBootUpTime FROM Win32_OperatingSystem",token,obj=>
                new InventoryRow("Windows",Caption(Value(obj,"Caption"),"Windows"),Join(Tag("Sürüm",Value(obj,"Version")),
                    Tag("Derleme",Value(obj,"BuildNumber")),Tag("Kurulum",WmiDate(obj,"InstallDate")),Tag("Son açılış",WmiDate(obj,"LastBootUpTime")))));
            Query(rows,"Bilgisayar ve BIOS","SELECT Manufacturer, Model, SystemType FROM Win32_ComputerSystem",token,obj=>
                new InventoryRow("Bilgisayar ve BIOS","Bilgisayar",Join(Value(obj,"Manufacturer"),Value(obj,"Model"),Value(obj,"SystemType"))));
            Query(rows,"Bilgisayar ve BIOS","SELECT Manufacturer, Product, Version FROM Win32_BaseBoard",token,obj=>
                new InventoryRow("Bilgisayar ve BIOS","Anakart",Join(Value(obj,"Manufacturer"),Value(obj,"Product"),Tag("Revizyon",Value(obj,"Version")))));
            Query(rows,"Bilgisayar ve BIOS","SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS",token,obj=>
                new InventoryRow("Bilgisayar ve BIOS","BIOS / UEFI ürün yazılımı",Join(Value(obj,"Manufacturer"),
                    Tag("Sürüm",Value(obj,"SMBIOSBIOSVersion")),Tag("Tarih",WmiDate(obj,"ReleaseDate")))));
        }
        static void QueryCompute(List<InventoryRow> rows,CancellationToken token){
            Query(rows,"İşlemci","SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor",token,obj=>
                new InventoryRow("İşlemci",Caption(Value(obj,"Name"),"İşlemci"),Join(Tag("Çekirdek",Value(obj,"NumberOfCores")),
                    Tag("Mantıksal işlemci",Value(obj,"NumberOfLogicalProcessors")),
                    UInt(obj,"MaxClockSpeed")>0?"Bildirilen azami hız: "+Value(obj,"MaxClockSpeed")+" MHz":null)));
            InventoryRow Ram(ManagementBaseObject obj,bool extended){
                ulong cap=UInt(obj,"Capacity"),speed=extended?UInt(obj,"ConfiguredClockSpeed"):0;
                return new InventoryRow("Bellek",Caption(Value(obj,"DeviceLocator"),"RAM modülü"),Join(
                    cap>0?InventoryReport.Bytes(cap):null,InventoryReport.MemoryType(UInt(obj,extended?"SMBIOSMemoryType":"MemoryType")),
                    speed>0?"Bildirilen saat hızı: "+speed+" MHz":null,Value(obj,"Manufacturer"),Value(obj,"PartNumber")));
            }
            int start=rows.Count;
            Query(rows,"Bellek","SELECT DeviceLocator, Manufacturer, PartNumber, Capacity, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory",
                token,obj=>Ram(obj,true));
            if(rows.Count==start+1&&rows[start].Item=="WMI"){
                rows.RemoveAt(start);
                Query(rows,"Bellek","SELECT DeviceLocator, Manufacturer, PartNumber, Capacity, MemoryType FROM Win32_PhysicalMemory",
                    token,obj=>Ram(obj,false));
            }
        }
        static void QueryDevices(List<InventoryRow> rows,CancellationToken token){
            Query(rows,"Grafik ve ekran","SELECT Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution FROM Win32_VideoController",token,obj=>
                new InventoryRow("Grafik ve ekran",Caption(Value(obj,"Name"),"Grafik bağdaştırıcısı"),Join(
                    Tag("Sürücü",Value(obj,"DriverVersion")),UInt(obj,"CurrentHorizontalResolution")>0&&UInt(obj,"CurrentVerticalResolution")>0?
                    Value(obj,"CurrentHorizontalResolution")+" × "+Value(obj,"CurrentVerticalResolution"):null)));
            Query(rows,"Grafik ve ekran","SELECT Name, MonitorManufacturer FROM Win32_DesktopMonitor",token,obj=>
                new InventoryRow("Grafik ve ekran",Caption(Value(obj,"Name"),"Ekran"),Value(obj,"MonitorManufacturer")));
            Query(rows,"Fiziksel diskler","SELECT Model, Size, InterfaceType FROM Win32_DiskDrive",token,obj=>{
                ulong bytes=UInt(obj,"Size");
                return new InventoryRow("Fiziksel diskler",Caption(Value(obj,"Model"),"Fiziksel disk"),Join(
                    bytes>0?InventoryReport.Bytes(bytes):null,Tag("Bildirilen arabirim",Value(obj,"InterfaceType"))));
            });
            Query(rows,"Pil","SELECT Name, EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery",token,obj=>{
                var status=UInt(obj,"BatteryStatus");
                bool known=uint.TryParse(Value(obj,"EstimatedChargeRemaining"),NumberStyles.None,CultureInfo.InvariantCulture,out uint percent)&&percent<=100;
                return new InventoryRow("Pil",Caption(Value(obj,"Name"),"Pil"),Join(known?"Şarj: %"+percent:null,
                    status>=6&&status<=9?"Şarj oluyor":status==3?"Dolu":status==4?"Düşük":status==5?"Kritik":null));
            });
        }
        static void AddPrograms(List<InventoryRow> rows,CancellationToken token){
            const string uninstall=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            const int max=512;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool blocked=false;
            foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
                foreach(var view in Environment.Is64BitOperatingSystem?new[]{RegistryView.Registry64,RegistryView.Registry32}:new[]{RegistryView.Registry32}){
                    token.ThrowIfCancellationRequested();
                    try{
                        using(var root=RegistryKey.OpenBaseKey(hive,view))
                        using(var key=root.OpenSubKey(uninstall,false)){
                            if(key==null)continue;
                            foreach(var sub in key.GetSubKeyNames().Take(4096)){
                                token.ThrowIfCancellationRequested();
                                try{
                                    using(var app=key.OpenSubKey(sub,false)){
                                        if(app==null||Equals(app.GetValue("SystemComponent"),1))continue;
                                        var name=InventoryReport.Clean(app.GetValue("DisplayName") as string);
                                        if(name.Length==0)continue;
                                        var version=InventoryReport.Clean(app.GetValue("DisplayVersion") as string);
                                        var publisher=InventoryReport.Clean(app.GetValue("Publisher") as string);
                                        if(!seen.Add(name+"\n"+version+"\n"+publisher))continue;
                                        rows.Add(new InventoryRow("Kurulu uygulamalar",name,Caption(Join(Tag("Sürüm",version),publisher),"Sürüm bildirilmiyor")));
                                        if(rows.Count<max)continue;
                                        rows.Add(new InventoryRow("Kurulu uygulamalar","Liste sınırı","İlk "+max+" kayıt gösteriliyor."));return;
                                    }
                                }catch(Exception ex) when(ex is System.Security.SecurityException||ex is UnauthorizedAccessException||ex is IOException){blocked=true;}
                            }
                        }
                    }catch(Exception ex) when(ex is System.Security.SecurityException||ex is UnauthorizedAccessException||ex is IOException){blocked=true;}
                }
            if(rows.Count==0||blocked)
                rows.Add(new InventoryRow("Kurulu uygulamalar","Kayıt listesi",blocked?"Bazı kayıtlar okunamadı.":"Masaüstü uygulaması kaydı bulunamadı."));
        }
        static void QueryOther(List<InventoryRow> rows,CancellationToken token){
            AddAdapters(rows,token);AddPrograms(rows,token);
        }
        internal static async Task<List<InventoryRow>> ReadDetails(CancellationToken token,IProgress<List<InventoryRow>> partial=null){
            var jobs=new Action<List<InventoryRow>,CancellationToken>[]{QueryOther,QuerySystem,QueryCompute,QueryDevices};
            using(var gate=new SemaphoreSlim(3)){
                var result=await Task.WhenAll(jobs.Select(async job=>{
                    await gate.WaitAsync(token).ConfigureAwait(false);
                    try{return await Task.Run(()=>{
                        var set=new List<InventoryRow>();job(set,token);partial?.Report(set);return set;
                    },token).ConfigureAwait(false);}
                    finally{gate.Release();}
                })).ConfigureAwait(false);
                return result.SelectMany(x=>x).ToList();
            }
        }
    }
}
