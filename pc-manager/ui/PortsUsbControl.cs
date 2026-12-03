using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PCManager {
    internal static partial class PortsPlatform {
        static readonly StringComparer UsbKey=StringComparer.OrdinalIgnoreCase;
        const uint AllClasses=4, DevRegistryDriver=9, DevRegistryClass=7, DevLocationPaths=0x23;
        const uint ProblemDisabled=22, DnDisableable=0x2000, DifPropertyChange=0x12;
        internal sealed class HubIdentity {
            internal string Path;
            internal string[] Locations;
        }
        sealed class UsbNode {
            internal string Instance,Friendly,Driver,VidPid;
            internal string[] Locations;
            internal bool Disabled,Disableable,EligibleClass;
        }
        sealed class UsbNodes {
            readonly Dictionary<string,List<UsbNode>> drivers=new Dictionary<string,List<UsbNode>>(UsbKey);
            readonly Dictionary<string,List<UsbNode>> locations=new Dictionary<string,List<UsbNode>>(UsbKey);
            internal void Add(UsbNode n){
                AddKey(drivers,n.Driver,n);
                foreach(string path in n.Locations.Distinct(UsbKey))AddKey(locations,path,n);
            }
            static void AddKey(Dictionary<string,List<UsbNode>> index,string key,UsbNode value){
                if(string.IsNullOrWhiteSpace(key))return;
                if(!index.TryGetValue(key,out var list)){list=new List<UsbNode>();index.Add(key,list);}
                list.Add(value);
            }
            internal UsbNode WithDriver(string driver)=>!string.IsNullOrEmpty(driver)&&drivers.TryGetValue(driver,out var candidates)&&candidates.Count==1?candidates[0]:null;
            internal UsbNode At(HubIdentity hub,int port){
                var possible=new HashSet<UsbNode>();
                foreach(string p in hub.Locations)
                    if(locations.TryGetValue(LocationFor(p,port),out var values))
                        foreach(var node in values)possible.Add(node);
                return possible.Count==1?possible.First():null;
            }
        }
        static string LocationFor(string hub,int port)=>hub+"#USB("+port.ToString(CultureInfo.InvariantCulture)+")";
        [DllImport("setupapi.dll",EntryPoint="SetupDiGetClassDevsW",ExactSpelling=true,SetLastError=true)]
        static extern IntPtr SetupAllClasses(IntPtr classGuid,IntPtr enumerator,IntPtr hwnd,uint flags);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiOpenDeviceInfo(IntPtr list,string deviceInstance,IntPtr parent,uint flags,ref DevInfo item);
        [DllImport("cfgmgr32.dll",ExactSpelling=true)]
        static extern uint CM_Get_DevNode_Status(out uint status,out uint problem,uint inst,uint flags);
        [StructLayout(LayoutKind.Sequential)] struct InstallHeader {public uint Size,Function;}
        [StructLayout(LayoutKind.Sequential)] struct ChangeState {public InstallHeader Header;public uint Change,Scope,HwProfile;}
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiSetClassInstallParams(IntPtr list,ref DevInfo info,ref ChangeState state,uint bytes);
        [DllImport("setupapi.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool SetupDiCallClassInstaller(uint function,IntPtr list,ref DevInfo info);
        static string[] MultiProperty(IntPtr list,ref DevInfo item,uint code){
            byte[] b=new byte[4096];
            if(!SetupDiGetDeviceRegistryProperty(list,ref item,code,out uint kind,b,(uint)b.Length,out uint n)||
                (kind!=1&&kind!=7)||n<2||n>b.Length)return new string[0];
            return Encoding.Unicode.GetString(b,0,(int)n).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        }
        static string IdFromInstance(string instance){
            if(string.IsNullOrEmpty(instance)||!instance.StartsWith(@"USB\VID_",StringComparison.OrdinalIgnoreCase))return null;
            int p=instance.IndexOf('\\',4);
            if(p<=4)return null;
            string hardware=instance.Substring(4,p-4);
            var parts=hardware.Split('&');
            // Match the USB device's port PDO only, never a child interface (MI_).
            if(parts.Length!=2||parts[0].Length!=8||parts[1].Length!=8||
                !parts[0].StartsWith("VID_",StringComparison.OrdinalIgnoreCase)||!parts[1].StartsWith("PID_",StringComparison.OrdinalIgnoreCase))return null;
            if(!ushort.TryParse(parts[0].Substring(4),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out ushort v)
                ||!ushort.TryParse(parts[1].Substring(4),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out ushort pId))return null;
            return v.ToString("X4",CultureInfo.InvariantCulture)+":"+pId.ToString("X4",CultureInfo.InvariantCulture);
        }
        static UsbNode InspectNode(IntPtr list,ref DevInfo item){
            var id=new StringBuilder(512);
            if(!SetupDiGetDeviceInstanceId(list,ref item,id,(uint)id.Capacity,out _))return null;
            string instance=id.ToString(),vid=IdFromInstance(instance);
            if(vid==null)return null;
            string cls=Property(list,ref item,DevRegistryClass);
            string friendly=Property(list,ref item,12);
            if(string.IsNullOrWhiteSpace(friendly))friendly=Property(list,ref item,0);
            bool statusOk=CM_Get_DevNode_Status(out uint status,out uint problem,item.DeviceInstance,0)==0;
            return new UsbNode{Instance=instance,VidPid=vid,Driver=Property(list,ref item,DevRegistryDriver),
                Locations=MultiProperty(list,ref item,DevLocationPaths),Friendly=friendly,
                EligibleClass=UsbKey.Equals(cls,"Camera")||UsbKey.Equals(cls,"Image")||UsbKey.Equals(cls,"Printer"),
                Disableable=statusOk&&problem==0&&(status&DnDisableable)!=0,
                Disabled=statusOk&&problem==ProblemDisabled};
        }
        static UsbNodes ReadUsbNodes(){
            var nodes=new UsbNodes();
            IntPtr list=SetupAllClasses(IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,Present|AllClasses);
            if(list==Invalid)return nodes; // Device names can still come from USB descriptors.
            try{
                for(uint i=0;;i++){
                    var item=DevInfo.Make();if(!SetupDiEnumDeviceInfo(list,i,ref item))break;
                    UsbNode node=InspectNode(list,ref item);if(node!=null)nodes.Add(node);
                }
            }finally{SetupDiDestroyDeviceInfoList(list);}
            return nodes;
        }
        static string UsbDriverKey(SafeFileHandle h,int port){
            byte[] data=new byte[1024];StorePort(data,port);
            if(!Control(h,264,data,out int result)||result<10)return "";
            int size=(int)Math.Min(BitConverter.ToUInt32(data,4),(uint)Math.Min(result,data.Length));
            return size>=10?Encoding.Unicode.GetString(data,8,(size-8)&~1).TrimEnd('\0'):"";
        }
        static void SetUsbNodeState(string instance,string id,HubIdentity hub,int port,bool enable){
            IntPtr list=SetupAllClasses(IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,Present|AllClasses);
            if(list==Invalid)throw new Win32Exception(Marshal.GetLastWin32Error());
            try{
                var item=DevInfo.Make();
                if(!SetupDiOpenDeviceInfo(list,instance,IntPtr.Zero,0,ref item))throw new Win32Exception(Marshal.GetLastWin32Error());
                UsbNode node=InspectNode(list,ref item);
                if(node==null||!node.EligibleClass||!UsbKey.Equals(node.VidPid,id)||
                    !(enable?node.Disabled:node.Disableable)||!hub.Locations.Any(p=>node.Locations.Contains(LocationFor(p,port),UsbKey)))
                    throw new InvalidOperationException("Aygıt artık seçilen fiziksel porta bağlı değil veya işlemi desteklemiyor.");
                var state=new ChangeState{Header=new InstallHeader{Size=(uint)Marshal.SizeOf(typeof(InstallHeader)),Function=DifPropertyChange},
                    Change=enable?1u:2u,Scope=1,HwProfile=0};
                if(!SetupDiSetClassInstallParams(list,ref item,ref state,(uint)Marshal.SizeOf(typeof(ChangeState)))||
                    !SetupDiCallClassInstaller(DifPropertyChange,list,ref item))throw new Win32Exception(Marshal.GetLastWin32Error());
            }finally{SetupDiDestroyDeviceInfoList(list);}
        }
    }
}
