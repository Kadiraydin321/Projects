using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

        static string Value(ManagementBaseObject item,string key)=>
            InventoryReport.Clean(Convert.ToString(item[key],CultureInfo.InvariantCulture));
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
                        if(rows.Count-first>=32)break;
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
                new InventoryRow("Windows","Mimari",Environment.Is64BitOperatingSystem?"64 bit":"32 bit")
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
        internal static List<InventoryRow> ReadDetails(CancellationToken cancellation){
            var rows=new List<InventoryRow>();
            Query(rows,"Windows","SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem",cancellation,obj=>
                new InventoryRow("Windows",Value(obj,"Caption"),"Sürüm "+Value(obj,"Version")+" · Derleme "+Value(obj,"BuildNumber")));
            Query(rows,"İşlemci","SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor",cancellation,obj=>
                new InventoryRow("İşlemci",Value(obj,"Name"),Value(obj,"NumberOfCores")+" çekirdek · "+
                    Value(obj,"NumberOfLogicalProcessors")+" mantıksal işlemci"));
            Query(rows,"Grafik","SELECT Name, DriverVersion FROM Win32_VideoController",cancellation,obj=>
                new InventoryRow("Grafik",Value(obj,"Name"),"Sürücü sürümü: "+Value(obj,"DriverVersion")));
            return rows;
        }
    }
}
