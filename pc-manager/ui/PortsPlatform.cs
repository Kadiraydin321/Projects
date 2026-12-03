using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace PCManager {
    internal static partial class PortsPlatform {
        static readonly Guid UsbHub=new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8");
        static readonly Guid PortSetupClass=new Guid("4d36e978-e325-11ce-bfc1-08002be10318");
        static readonly Guid ComInterface=new Guid("86e0d1e0-8089-11d0-9ce4-08003e301f73");
        static readonly IntPtr Invalid=new IntPtr(-1);
        const uint Present=2, DeviceInterface=0x10, NoMoreItems=259;
        [StructLayout(LayoutKind.Sequential)] struct DevInterface {
            public uint Size; public Guid ClassId; public uint Flags; public IntPtr Reserved;
            public static DevInterface Make()=>new DevInterface{Size=(uint)Marshal.SizeOf(typeof(DevInterface))};
        }
        [StructLayout(LayoutKind.Sequential)] struct DevInfo {
            public uint Size; public Guid ClassId; public uint DeviceInstance; public IntPtr Reserved;
            public static DevInfo Make()=>new DevInfo{Size=(uint)Marshal.SizeOf(typeof(DevInfo))};
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct WindowsVersion {
            public uint Size,Major,Minor,Build,Platform;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string ServicePack;
        }
        [StructLayout(LayoutKind.Sequential)] struct DeviceFilter {
            public int Size,DeviceType,Reserved;public Guid ClassGuid;public short Name;
        }
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid guid,string enumerator,IntPtr window,uint flags);
        [DllImport("setupapi.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr list,IntPtr device,ref Guid guid,uint index,ref DevInterface result);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr list,ref DevInterface info,IntPtr detail,uint length,out uint needed,IntPtr device);
        [DllImport("setupapi.dll",EntryPoint="SetupDiGetDeviceInterfaceDetailW",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DetailWithDevice(IntPtr list,ref DevInterface info,IntPtr detail,uint length,out uint needed,ref DevInfo device);
        [DllImport("setupapi.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr list,uint index,ref DevInfo result);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiGetDeviceRegistryProperty(IntPtr list,ref DevInfo info,uint property,out uint kind,
            [Out] byte[] buffer,uint length,out uint needed);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiGetDeviceInstanceId(IntPtr list,ref DevInfo info,StringBuilder id,uint capacity,out uint needed);
        [DllImport("setupapi.dll",SetLastError=true)]
        static extern SafeRegistryHandle SetupDiOpenDevRegKey(IntPtr list,ref DevInfo info,uint scope,uint hardwareProfile,uint keyType,uint access);
        [DllImport("setupapi.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr attrs,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DeviceIoControl(SafeFileHandle handle,uint control,IntPtr input,int inputLength,IntPtr output,int outputLength,out int count,IntPtr overlapped);
        [DllImport("ntdll.dll",CharSet=CharSet.Unicode)]
        static extern int RtlGetVersion(ref WindowsVersion v);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr RegisterDeviceNotification(IntPtr recipient,ref DeviceFilter filter,uint flags);
        [DllImport("user32.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterDeviceNotification(IntPtr registration);

        internal static IntPtr SubscribeCom(IntPtr window){
            var filter=new DeviceFilter{Size=Marshal.SizeOf(typeof(DeviceFilter)),DeviceType=5,ClassGuid=ComInterface};
            return RegisterDeviceNotification(window,ref filter,0);
        }
        internal sealed class UsbEntry {
            public int Hub {get;set;}
            public int Port {get;set;}
            public string Placement=>Hub.ToString(CultureInfo.InvariantCulture)+" - "+Port.ToString(CultureInfo.InvariantCulture);
            public string Product {get;set;}
            public string Id {get;set;}
            public string Status=>Disabled?"Devre dışı":"Bağlı";
            internal string Path,InstanceId;
            internal bool Disabled,CanDisable,CanEnable;
            internal bool CanReset;
            internal string Key=>Path+"|"+Port.ToString(CultureInfo.InvariantCulture);
        }
        internal sealed class UsbScan {
            internal List<UsbEntry> Entries=new List<UsbEntry>();
            internal int UnreadableHubs;
        }
        static List<HubIdentity> Hubs(){
            Guid guid=UsbHub;
            IntPtr list=SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,Present|DeviceInterface);
            if(list==Invalid)throw new Win32Exception();
            try {
                var paths=new List<HubIdentity>();
                for(uint index=0;;index++){
                    var item=DevInterface.Make();
                    if(!SetupDiEnumDeviceInterfaces(list,IntPtr.Zero,ref guid,index,ref item)){
                        int error=Marshal.GetLastWin32Error();if(error==NoMoreItems)break;throw new Win32Exception(error);
                    }
                    SetupDiGetDeviceInterfaceDetail(list,ref item,IntPtr.Zero,0,out uint bytes,IntPtr.Zero);
                    if(bytes<8||bytes>65536)continue;
                    IntPtr buffer=Marshal.AllocHGlobal((int)bytes);
                    try {
                        Marshal.WriteInt32(buffer,IntPtr.Size==8?8:6);
                        var dev=DevInfo.Make();
                        if(DetailWithDevice(list,ref item,buffer,bytes,out _,ref dev)){
                            string path=Marshal.PtrToStringUni(IntPtr.Add(buffer,4));
                            if(!string.IsNullOrEmpty(path))paths.Add(new HubIdentity{Path=path,Locations=MultiProperty(list,ref dev,0x23)});
                        }
                    }finally{Marshal.FreeHGlobal(buffer);}
                }
                return paths.OrderBy(hub=>hub.Path,StringComparer.OrdinalIgnoreCase).ToList();
            }finally{SetupDiDestroyDeviceInfoList(list);}
        }
        static SafeFileHandle OpenHub(string path,bool write)=>CreateFile(path,write?0x40000000u:0u,3,IntPtr.Zero,3,0,IntPtr.Zero);
        static bool Control(SafeFileHandle hub,uint function,byte[] buffer,out int count){
            GCHandle pin=GCHandle.Alloc(buffer,GCHandleType.Pinned);
            try {
                IntPtr p=pin.AddrOfPinnedObject();
                return DeviceIoControl(hub,0x220000|(function<<2),p,buffer.Length,p,buffer.Length,out count,IntPtr.Zero);
            }finally{pin.Free();}
        }
        static void StorePort(byte[] b,int port){
            b[0]=(byte)port;b[1]=(byte)(port>>8);b[2]=(byte)(port>>16);b[3]=(byte)(port>>24);
        }
        static bool CycleSupported(){
            var version=new WindowsVersion{Size=(uint)Marshal.SizeOf(typeof(WindowsVersion)),ServicePack=""};
            return RtlGetVersion(ref version)==0&&(version.Major>6||version.Major==6&&version.Minor>=2);
        }
        static byte[] Descriptor(SafeFileHandle h,int port,int type,int index,int language,int length){
            var buffer=new byte[12+length];StorePort(buffer,port);
            buffer[4]=0x80;buffer[5]=6;buffer[6]=(byte)index;buffer[7]=(byte)type;
            buffer[8]=(byte)language;buffer[9]=(byte)(language>>8);buffer[10]=(byte)length;buffer[11]=(byte)(length>>8);
            if(!Control(h,260,buffer,out int returned)||returned<=12)return null;
            int size=Math.Min(returned,buffer.Length)-12;
            var output=new byte[size];Buffer.BlockCopy(buffer,12,output,0,size);return output;
        }
        static string Product(SafeFileHandle h,int port,int index){
            if(index==0)return null;
            byte[] languages=Descriptor(h,port,3,0,0,255);
            int lang=languages!=null&&languages.Length>=4&&languages[1]==3?BitConverter.ToUInt16(languages,2):0x0409;
            byte[] value=Descriptor(h,port,3,index,lang,255);
            if(value==null||value.Length<2||value[1]!=3)return null;
            int n=Math.Min(value[0],value.Length);
            if(n<4)return null;
            string result=Encoding.Unicode.GetString(value,2,(n-2)&~1);
            return new string(result.Select(ch=>char.IsControl(ch)?' ':ch).ToArray()).Trim();
        }
        static bool SafeInterfaces(SafeFileHandle h,int port,int cls,bool isHub,int configs,bool forReset){
            if(isHub||configs!=1||(cls!=0&&cls!=0xef&&cls!=0x0e&&(forReset||cls!=0x06&&cls!=0x07)))return false;
            byte[] header=Descriptor(h,port,2,0,0,9);
            if(header==null||header.Length<9||header[1]!=2)return false;
            int size=BitConverter.ToUInt16(header,2);
            if(size<9||size>4096)return false;
            byte[] data=Descriptor(h,port,2,0,0,size);
            if(data==null||data.Length!=size||data[1]!=2)return false;
            int i=0;bool video=false;
            while(i+2<=size){
                int length=data[i];if(length<2||i+length>size)return false;
                if(data[i+1]==4){if(length<9||data[i+5]!=0x0e&&(forReset||data[i+5]!=0x06&&data[i+5]!=0x07))return false;video=true;}
                i+=length;
            }
            return i==size&&video;
        }
        static UsbEntry ReadPort(SafeFileHandle h,int index,int port,HubIdentity hub,UsbNodes nodes,bool allowCycle){
            var b=new byte[1024];StorePort(b,port);
            bool known=Control(h,274,b,out int count)&&count>=35;
            bool connected=known&&BitConverter.ToUInt32(b,31)==1;
            string id=connected?string.Format(CultureInfo.InvariantCulture,"{0:X4}:{1:X4}",BitConverter.ToUInt16(b,12),BitConverter.ToUInt16(b,14)):null;
            string driver=connected?UsbDriverKey(h,port):"";
            var location=nodes.At(hub,port);
            var byDriver=nodes.WithDriver(driver);
            var node=byDriver??location;
            // SetupAPI's PRESENT set and the exact USB location keep a logically
            // disabled but still-plugged device actionable even without a live driver key.
            if(!connected&&(location==null||!location.Disabled||!location.EligibleClass))return null;
            if(!connected){ node=location;id=node.VidPid; }
            bool mapped=node!=null&&location==node&&id!=null&&string.Equals(node.VidPid,id,StringComparison.OrdinalIgnoreCase);
            bool safe=mapped&&node.EligibleClass;
            bool enabledSafety=connected&&safe&&!node.Disabled&&node.Disableable
                &&SafeInterfaces(h,port,b[8],b[24]!=0,b[21],false);
            bool allowEnable=safe&&node.Disabled;
            string product=node?.Friendly;
            if(string.IsNullOrWhiteSpace(product)&&connected)product=Product(h,port,b[19]);
            if(string.IsNullOrWhiteSpace(product))product=(connected&&b[24]!=0?"USB hub":"USB aygıtı")+(string.IsNullOrEmpty(id)?"":" ("+id+")");
            return new UsbEntry{Hub=index,Port=port,Path=hub.Path,Id=id??"",Product=product,InstanceId=mapped?node.Instance:null,
                Disabled=mapped&&node.Disabled,CanDisable=enabledSafety,CanEnable=allowEnable,
                CanReset=connected&&allowCycle&&!(mapped&&node.Disabled)&&SafeInterfaces(h,port,b[8],b[24]!=0,b[21],true)};
        }
        internal static UsbScan SnapshotUsb(){
            var output=new UsbScan();var hubs=Hubs();var nodes=ReadUsbNodes();bool allowCycle=CycleSupported();
            for(int i=0;i<hubs.Count;i++){
                using(var handle=OpenHub(hubs[i].Path,false)){
                    if(!handle.IsInvalid)ReadHub(handle,i+1,hubs[i],nodes,allowCycle,output);
                    else using(var other=OpenHub(hubs[i].Path,true)){
                        if(other.IsInvalid)output.UnreadableHubs++;
                        else ReadHub(other,i+1,hubs[i],nodes,allowCycle,output);
                    }
                }
            }
            return output;
        }
        static void ReadHub(SafeFileHandle handle,int index,HubIdentity hub,UsbNodes nodes,bool allowCycle,UsbScan output){
            var raw=new byte[80];
            if(!Control(handle,258,raw,out int n)||n<7){output.UnreadableHubs++;return;}
            for(int port=1;port<=raw[6];port++){
                UsbEntry entry=ReadPort(handle,index,port,hub,nodes,allowCycle);
                if(entry!=null)output.Entries.Add(entry);
            }
        }
        internal static void RunElevated(string[] args){
            if(args==null||args.Length<4||!int.TryParse(args[2],NumberStyles.None,CultureInfo.InvariantCulture,out int port)||port<1||port>255)
                throw new ArgumentException("Geçersiz USB portu.");
            bool reset=args[0]=="usb-reset",enable=args[0]=="usb-enable",disable=args[0]=="usb-disable";
            if((!reset&&!enable&&!disable)||(reset?args.Length!=4:args.Length!=5))
                throw new ArgumentException("Geçersiz USB işlemi.");
            if(reset&&!CycleSupported())throw new InvalidOperationException("Bu Windows sürümü USB portu sıfırlamayı desteklemiyor.");
            var hub=Hubs().FirstOrDefault(p=>string.Equals(p.Path,args[1],StringComparison.OrdinalIgnoreCase));
            if(hub==null)throw new InvalidOperationException("USB hub artık mevcut değil.");
            var nodes=ReadUsbNodes();
            using(var handle=OpenHub(hub.Path,true)){
                if(handle.IsInvalid)throw new Win32Exception();
                var current=ReadPort(handle,0,port,hub,nodes,reset);
                if(current==null||!string.Equals(current.Id,args[3],StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Aygıt değişti veya güvenli biçimde doğrulanamadı.");
                if(!reset){
                    if(!(enable?current.CanEnable:current.CanDisable)||current.InstanceId==null
                        ||!string.Equals(current.InstanceId,args[4],StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Bağlı aygıt değişti veya Windows bu aygıtın güvenli yönetimini desteklemiyor.");
                    SetUsbNodeState(current.InstanceId,current.Id,hub,port,enable);
                    return;
                }
                if(!current.CanReset)throw new InvalidOperationException("Bu port güvenli biçimde sıfırlanamıyor.");
                var b=new byte[8];StorePort(b,port);
                // The documented cycle request has an input structure, but no output buffer.
                GCHandle pin=GCHandle.Alloc(b,GCHandleType.Pinned);
                try {
                    if(!DeviceIoControl(handle,0x220000|(273u<<2),pin.AddrOfPinnedObject(),b.Length,IntPtr.Zero,0,out _,IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                }finally{pin.Free();}
            }
        }

        internal sealed class ComEntry {
            public string Port {get;set;}
            public string Product {get;set;}
            public string Vendor {get;set;}
            internal string Identity;
        }
        static bool ComPort(string port){
            if(port==null||port.Length<4||!port.StartsWith("COM",StringComparison.OrdinalIgnoreCase))return false;
            return port.Skip(3).All(ch=>ch>='0'&&ch<='9');
        }
        static string Property(IntPtr list,ref DevInfo item,uint code){
            byte[] b=new byte[4096];
            return SetupDiGetDeviceRegistryProperty(list,ref item,code,out uint kind,b,(uint)b.Length,out uint n)
                &&kind==1&&n>=2&&n<=b.Length ? Encoding.Unicode.GetString(b,0,(int)n).TrimEnd('\0') : "";
        }
        static void AddCom(IntPtr list,ref DevInfo item,Dictionary<string,ComEntry> entries){
            string port=null,nick=Property(list,ref item,12),description=Property(list,ref item,0);
            // DIREG_DEV, DICS_FLAG_GLOBAL, KEY_QUERY_VALUE.
            using(var key=SetupDiOpenDevRegKey(list,ref item,1,0,1,1)){
                if(!key.IsInvalid)using(var managed=RegistryKey.FromHandle(key)){
                    port=managed.GetValue("PortName") as string;
                }
            }
            if(!ComPort(port)){
                int start=nick.LastIndexOf("(COM",StringComparison.OrdinalIgnoreCase);
                if(start>=0&&nick.EndsWith(")",StringComparison.Ordinal))port=nick.Substring(start+1,nick.Length-start-2);
            }
            if(!ComPort(port))return;
            port=port.ToUpperInvariant();
            var identity=new StringBuilder(512);
            string id=SetupDiGetDeviceInstanceId(list,ref item,identity,(uint)identity.Capacity,out _)?identity.ToString():"";
            var entry=new ComEntry{Port=port,Product=!string.IsNullOrWhiteSpace(nick)?nick:!string.IsNullOrWhiteSpace(description)?description:"Seri bağlantı noktası",
                Vendor=Property(list,ref item,11),Identity=id};
            if(!entries.TryGetValue(port,out var old)||(old.Identity.Length==0&&id.Length>0))entries[port]=entry;
        }
        static void ScanComClass(Dictionary<string,ComEntry> entries){
            Guid guid=PortSetupClass;IntPtr list=SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,Present);
            if(list==Invalid)return;
            try{
                for(uint i=0;;i++){
                    var item=DevInfo.Make();if(!SetupDiEnumDeviceInfo(list,i,ref item))break;
                    AddCom(list,ref item,entries);
                }
            }finally{SetupDiDestroyDeviceInfoList(list);}
        }
        static void ScanComInterfaces(Dictionary<string,ComEntry> entries){
            Guid guid=ComInterface;IntPtr list=SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,Present|DeviceInterface);
            if(list==Invalid)return;
            try{
                for(uint i=0;;i++){
                    var item=DevInterface.Make();
                    if(!SetupDiEnumDeviceInterfaces(list,IntPtr.Zero,ref guid,i,ref item))break;
                    SetupDiGetDeviceInterfaceDetail(list,ref item,IntPtr.Zero,0,out uint bytes,IntPtr.Zero);
                    if(bytes<8||bytes>65536)continue;
                    IntPtr buffer=Marshal.AllocHGlobal((int)bytes);
                    try{
                        Marshal.WriteInt32(buffer,IntPtr.Size==8?8:6);
                        var device=DevInfo.Make();
                        if(DetailWithDevice(list,ref item,buffer,bytes,out _,ref device))AddCom(list,ref device,entries);
                    }finally{Marshal.FreeHGlobal(buffer);}
                }
            }finally{SetupDiDestroyDeviceInfoList(list);}
        }
        static int SortPort(string port)=>int.TryParse(port.Substring(3),NumberStyles.None,CultureInfo.InvariantCulture,out int n)?n:int.MaxValue;
        internal static List<ComEntry> SnapshotCom(){
            var entries=new Dictionary<string,ComEntry>(StringComparer.OrdinalIgnoreCase);
            ScanComInterfaces(entries);ScanComClass(entries);
            foreach(string name in SerialPort.GetPortNames()){
                if(!ComPort(name)||entries.ContainsKey(name))continue;
                string port=name.ToUpperInvariant();
                entries.Add(port,new ComEntry{Port=port,Product="Seri bağlantı noktası",Vendor="",Identity=""});
            }
            return entries.Values.OrderBy(v=>SortPort(v.Port)).ThenBy(v=>v.Port,StringComparer.Ordinal).ToList();
        }
    }
}
