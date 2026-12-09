using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PCManager {
    internal sealed class LiveCableVaunix:LiveCableSweep.Source {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string filename,IntPtr reserved,uint flags);
        [DllImport("kernel32.dll",ExactSpelling=true)]
        static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr module,string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Count();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Test([MarshalAs(UnmanagedType.I1)]bool state);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Info([Out]uint[] active);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Ansi)] delegate int Model(uint id,[Out]StringBuilder model);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint GetU(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetInt(uint id,int val);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetU(uint id,uint val);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetFlag(uint id,[MarshalAs(UnmanagedType.I1)]bool flag);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Pulse(uint id,float on,float repeat,[MarshalAs(UnmanagedType.I1)]bool enabled);
        IntPtr handle;
        readonly bool lsg;
        readonly uint id;
        bool opened;
        readonly string prefix;
        internal LiveCableVaunix(string path,string model,int? serial,bool open,CancellationToken t){
            bool auto=model=="Otomatik";
            lsg=auto?string.Equals(Path.GetFileName(path),"vnx_fsynth.dll",StringComparison.OrdinalIgnoreCase):
                model.StartsWith("LSG",StringComparison.OrdinalIgnoreCase);
            prefix=lsg?"fnLSG_":"fnLMS_";
            if(!Path.IsPathRooted(path)||path.StartsWith(@"\\",StringComparison.Ordinal)||
                !string.Equals(Path.GetFileName(path),lsg?"vnx_fsynth.dll":"vnx_fmsynth.dll",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
                throw new InvalidDataException("Vaunix SDK içindeki doğru Windows DLL dosyasını seç.");
            // Use the manufacturer SDK of the matching architecture, not PATH or the current directory.
            handle=LoadLibraryEx(Path.GetFullPath(path),IntPtr.Zero,0x1100);
            if(handle==IntPtr.Zero)throw new IOException("Vaunix DLL yüklenemedi. Programla aynı "+(Environment.Is64BitProcess?"64":"32")+" bit SDK dosyasını seç. Windows hata kodu: "+Marshal.GetLastWin32Error());
            try {
                t.ThrowIfCancellationRequested();Fn<Test>("SetTestMode")(false);
                int count=Fn<Count>("GetNumDevices")();
                if(count<=0||count>64)throw new InvalidDataException("USB’de Vaunix jeneratör bulunamadı.");
                var ids=new uint[64];int n=Fn<Info>("GetDevInfo")(ids);
                if(n<1||n>ids.Length)throw new InvalidDataException("Vaunix cihaz listesi alınamadı.");
                int matches=0;
                for(int i=0;i<n;i++){
                    var name=new StringBuilder(64);
                    Fn<Model>("GetModelNameA")(ids[i],name);
                    var sn=Fn<Get>("GetSerialNumber")(ids[i]);
                    string actual=LiveCableScpi.Normal(name.ToString());
                    bool matching=auto?(lsg?actual.StartsWith("LSG",StringComparison.Ordinal):
                        actual.StartsWith("LMS",StringComparison.Ordinal)||actual.StartsWith("BLX",StringComparison.Ordinal)):
                        string.Equals(actual,LiveCableScpi.Normal(model),StringComparison.Ordinal);
                    if(sn<=0||!matching||serial.HasValue&&sn!=serial.Value)continue;
                    id=ids[i];Identity="Vaunix "+name+" · "+sn;matches++;
                }
                if(matches!=1)throw new InvalidDataException(matches==0?"Seçilen Vaunix model/seri USB’de bulunamadı.":"Aynı modelden birden fazla cihaz var. Seri numarasını gir.");
                if(open){Ok(Fn<Get>("InitDevice")(id),"başlatılamadı");opened=true;}
            }catch{Dispose();throw;}
        }
        public string Identity{get;}
        T Fn<T>(string name) where T:Delegate{
            var f=GetProcAddress(handle,prefix+name);
            if(f==IntPtr.Zero)throw new IOException("Bu Vaunix SDK sürümünde eksik işlev: "+name+".");
            return Marshal.GetDelegateForFunctionPointer<T>(f);
        }
        static void Ok(int result,string action){
            if(result!=0)throw new IOException("Vaunix "+action+" (0x"+unchecked((uint)result).ToString("X8")+").");
        }
        uint Units(long hz){
            long unit=lsg?100000:10;
            if(hz%unit!=0||hz/unit>uint.MaxValue)throw new InvalidDataException("Bu Vaunix modelinde frekans adımı "+unit+" Hz’in katı olmalı.");
            return (uint)(hz/unit);
        }
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){
            t.ThrowIfCancellationRequested();
            uint min=lsg?(uint)Math.Max(0,Fn<Get>("GetMinFreq")(id)):Fn<GetU>("GetMinFreqEx")(id);
            uint max=lsg?(uint)Math.Max(0,Fn<Get>("GetMaxFreq")(id)):Fn<GetU>("GetMaxFreqEx")(id);
            foreach(long f in p.Hz){uint u=Units(f);if(min==0||max<min||u<min||u>max)throw new InvalidDataException("Tarama aralığı Vaunix jeneratörün bildirdiği frekans sınırlarının dışında.");}
            Ok(Fn<SetFlag>("StartSweep")(id,false),"tarama modu durdurulamadı");
            // LMS pulse status includes external or internal pulsing. Don't measure a pulsed carrier.
            if(!lsg&&Fn<Get>("GetPulseMode")(id)!=0){
                Ok(Fn<SetFlag>("SetUseExternalPulseMod")(id,false),"dış darbe modu kapatılamadı");
                if(Fn<Get>("GetHasFastPulseMode")(id)==1)Ok(Fn<Pulse>("SetFastPulsedOutput")(id,0.001f,0.01f,false),"darbe modu kapatılamadı");
                if(Fn<Get>("GetPulseMode")(id)!=0)throw new InvalidDataException("Vaunix darbe modu açık. Üretici uygulamasında sürekli taşıyıcı (CW) seç.");
            }
            int power=p.PowerQuarterDbm;
            if(power<Fn<Get>("GetMinPwr")(id)||power>Fn<Get>("GetMaxPwr")(id))
                throw new InvalidDataException("Seçilen jeneratör bu RF seviyesini desteklemiyor: "+LiveCableScpi.N((double)p.PowerDbm)+" dBm.");
            Ok(Fn<SetInt>("SetPowerLevel")(id,power),"güç ayarlanamadı");
            if(Fn<Get>(lsg?"GetPowerLevelAbs":"GetAbsPowerLevel")(id)!=power)
                throw new InvalidDataException("Vaunix çıkış gücü doğrulanamadı.");
        }
        public void Tune(long hz,CancellationToken t){
            t.ThrowIfCancellationRequested();uint f=Units(hz);
            Ok(lsg?Fn<SetInt>("SetFrequency")(id,(int)f):Fn<SetU>("SetFrequencyEx")(id,f),"frekans ayarlanamadı");
            uint actual=lsg?(uint)Fn<Get>("GetFrequency")(id):Fn<GetU>("GetFrequencyEx")(id);
            if(actual!=f)throw new InvalidDataException("Vaunix istenen frekansı doğrulamadı.");
        }
        public void Output(bool on,CancellationToken t){
            t.ThrowIfCancellationRequested();
            Ok(Fn<SetFlag>("SetRFOn")(id,on),"RF çıkışı değiştirilemedi");
            if(Fn<Get>("GetRF_On")(id)!=(on?1:0))throw new IOException("Vaunix RF çıkış durumu doğrulanamadı.");
        }
        public void Dispose(){
            if(handle==IntPtr.Zero)return;
            try{if(opened)Fn<Get>("CloseDevice")(id);}
            finally{opened=false;FreeLibrary(handle);handle=IntPtr.Zero;}
        }
    }
}
