using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PCManager {
    internal sealed class LiveCableScpi:IDisposable {
        readonly TcpClient client=new TcpClient(AddressFamily.InterNetwork);
        NetworkStream stream;
        internal LiveCableScpi(string host,int port,CancellationToken t,int timeout=4000){
            IPAddress address;
            if(!IPAddress.TryParse(host,out address)||address.AddressFamily!=AddressFamily.InterNetwork||address.Equals(IPAddress.Any)||
                address.Equals(IPAddress.Broadcast)||address.GetAddressBytes()[0]>=224||port<1||port>65535)
                throw new InvalidDataException("Cihazın geçerli IPv4 adresini ve TCP portunu gir.");
            try {
                var pending=client.BeginConnect(address,port,null,null);
                using(var ready=pending.AsyncWaitHandle){
                    int answer=WaitHandle.WaitAny(new[]{ready,t.WaitHandle},timeout);
                    t.ThrowIfCancellationRequested();
                    if(answer!=0)throw new IOException("Cihaz bağlantısı zaman aşımına uğradı.");
                    client.EndConnect(pending);
                }
                client.NoDelay=true;stream=client.GetStream();stream.ReadTimeout=400;stream.WriteTimeout=2000;
            }catch{client.Close();throw;}
        }
        internal void Set(string command,CancellationToken t){
            t.ThrowIfCancellationRequested();
            byte[] bytes=Encoding.ASCII.GetBytes(command+"\n");stream.Write(bytes,0,bytes.Length);
        }
        internal string Ask(string command,CancellationToken t,int timeout=4500){
            Set(command,t);
            var sb=new StringBuilder();var sw=Stopwatch.StartNew();
            while(sw.ElapsedMilliseconds<timeout){
                t.ThrowIfCancellationRequested();
                int b;
                try{b=stream.ReadByte();}
                catch(IOException e) when(e.InnerException is SocketException se&&(se.SocketErrorCode==SocketError.TimedOut||se.SocketErrorCode==SocketError.WouldBlock)){continue;}
                if(b<0)throw new IOException("Cihaz bağlantıyı kapattı.");
                if(b==10)return sb.ToString().Trim();
                if(b!=13){
                    if(b<32||b>126||sb.Length>=1024)throw new InvalidDataException("Cihaz, desteklenen SCPI metin yanıtı vermedi.");
                    sb.Append((char)b);
                }
            }
            throw new IOException("Cihaz yanıt vermedi: "+command);
        }
        internal string ReadError(CancellationToken t,out int? code){
            string raw=Ask("SYST:ERR?",t);
            string value=raw.Trim('"');
            int comma=value.IndexOf(',');
            code=comma>=0&&int.TryParse(value.Substring(0,comma),NumberStyles.Integer,CultureInfo.InvariantCulture,out int parsed)
                ?(int?)parsed:null;
            return raw;
        }
        internal void Check(CancellationToken t,string context=null){
            string raw=ReadError(t,out int? code);
            if(code!=0)throw new InvalidDataException((context??"Cihaz komutu kabul etmedi")+": "+raw);
        }
        internal static string N(double number)=>number.ToString("0.########",CultureInfo.InvariantCulture);
        internal static string Label(string id){var fields=id.Trim('"').Split(',');if(fields.Length<3||string.IsNullOrWhiteSpace(fields[2]))throw new InvalidDataException("Cihazın model/seri bilgisi okunamadı.");return fields[0].Trim()+" "+fields[1].Trim();}
        internal static string Normal(string s)=>s.Replace("-","").Replace(" ","").Replace("&","").ToUpperInvariant();
        internal static void Verify(string id,string brand,string model){
            var fields=id.Trim('"').Split(',');
            Label(id);
            if(id.IndexOf("PCMANAGER-",StringComparison.OrdinalIgnoreCase)>=0)throw new InvalidDataException("Bu bağlantı simülatöre ait; kablo ölçümü için fiziksel cihaz seç.");
            if(brand=="Harogic"){
                if(!Normal(fields[0]).Contains("HTRA")&&!Normal(fields[0]).Contains("HAROGIC"))
                    throw new InvalidDataException("Bu adres HAROGIC SCPI sunucusu değil: "+Label(id));
                // HTRA can report an internal board ID instead of the commercial label.
                if(Normal(fields[1]).StartsWith("NXN",StringComparison.Ordinal)&&!Normal(fields[1]).StartsWith(Normal(model),StringComparison.Ordinal))
                    throw new InvalidDataException("Bağlanan HAROGIC modeli seçilen modelle eşleşmiyor: "+Label(id));
                return;
            }
            string vendor=Normal(fields[0]);bool ok=brand=="Keysight"?(vendor.Contains("KEYSIGHT")||vendor.Contains("AGILENT")):vendor.Contains("ROHDESCHWARZ");
            if(!ok||!LiveCableIdentity.MatchesModel(brand,model,fields[1]))
                throw new InvalidDataException("Seçilen cihaz ile bağlanan cihaz eşleşmiyor: "+Label(id));
        }
        public void Dispose()=>client.Close();
    }

    internal sealed class LiveScpiSource:LiveCableSweep.Source {
        readonly LiveCableScpi scpi;
        readonly string host,deviceId;readonly int port;readonly bool keysight;
        internal LiveScpiSource(LiveCableScpi connection,string identity,string host,int port,string deviceId,bool keysight){
            scpi=connection;Identity=identity;this.host=host;this.port=port;this.deviceId=deviceId;this.keysight=keysight;
        }
        public string Identity{get;}
        internal string DeviceId=>deviceId;
        decimal? positivePower;
        internal double ReadMaximum(CancellationToken t,out double hz){
            hz=LiveCableSweep.Parse(scpi.Ask(":FREQ?",t,1500));
            double max=LiveCableSweep.Parse(scpi.Ask(keysight?":POW? MAX":":POW:RANG:MAX?",t,1500));
            double min=LiveCableSweep.Parse(scpi.Ask(keysight?":POW? MIN":":POW:RANG:MIN?",t,1500));
            scpi.Check(t);
            if(hz<=0||max<=min||max>60||min< -200)
                throw new InvalidDataException("Jeneratör anlamlı bir güç aralığı bildirmedi.");
            return max;
        }
        void SetPower(decimal power,CancellationToken t){
            scpi.Set(":POW "+LiveCableScpi.N((double)power)+" DBM",t);scpi.Check(t);
            double actual=LiveCableSweep.Parse(scpi.Ask(":POW?",t));
            if(Math.Abs(actual-(double)power)>(power>0?0.001:0.125))
                throw new InvalidDataException("Jeneratör istenen RF seviyesini doğrulamadı: "+LiveCableScpi.N((double)power)+" dBm.");
        }
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){
            positivePower=p.PowerDbm>0?p.PowerDbm:(decimal?)null;
            scpi.Set(":FREQ:MODE CW",t);if(keysight)scpi.Set(":OUTP:MOD OFF",t);
            if(positivePower.HasValue){
                scpi.Set(":POW:MODE CW",t);scpi.Check(t);
                string mode=scpi.Ask(":POW:MODE?",t).Trim('"').ToUpperInvariant();
                if(mode!="CW"&&mode!="FIX"&&mode!="FIXED")
                    throw new InvalidDataException("Jeneratör sabit güç modunu doğrulamadı.");
            }else SetPower(p.PowerDbm,t);
            Tune(p.Hz[0],t);Tune(p.Hz[p.Hz.Length-1],t);
        }
        public void Tune(long hz,CancellationToken t){
            scpi.Set(":FREQ "+LiveCableScpi.N(hz)+" Hz",t);
            if(Math.Abs(LiveCableSweep.Parse(scpi.Ask(":FREQ?",t))-hz)>1)
                throw new InvalidDataException("Jeneratör bu frekansı ayarlayamadı: "+LiveCableScpi.N(hz)+" Hz.");
            scpi.Check(t);
            if(positivePower.HasValue){
                if(Math.Abs(LiveCableSweep.Parse(scpi.Ask(":POW:OFFS?",t)))>0.001)
                    throw new InvalidDataException("0 dBm üstü için jeneratörün genlik ofsetini 0 dB yap.");
                SetPower(positivePower.Value,t);
            }
        }
        public void Output(bool on,CancellationToken t){
            if(on)t.ThrowIfCancellationRequested();
            try{Switch(scpi,on);}
            catch(Exception e) when(!on&&(e is IOException||e is SocketException||e is InvalidDataException)){
                using(var retry=new LiveCableScpi(host,port,CancellationToken.None,1800)){
                    if(retry.Ask("*IDN?",CancellationToken.None,1800)!=deviceId)throw new IOException("RF çıkışı doğrulanamadı: cihaz kimliği değişti.",e);
                    Switch(retry,false);
                }
            }
        }
        static void Switch(LiveCableScpi link,bool on){
            link.Set(on?":OUTP ON":":OUTP OFF",CancellationToken.None);
            string reply=link.Ask(":OUTP?",CancellationToken.None,2200);
            if(on?(reply!="1"&&reply!="ON"):(reply!="0"&&reply!="OFF"))
                throw new IOException("Jeneratör RF çıkış durumunu doğrulamadı.");
        }
        public void Dispose()=>scpi.Dispose();
    }
    internal sealed class LiveScpiAnalyzer:LiveCableSweep.Analyzer,LiveCableSweep.InputGuard {
        readonly LiveCableScpi scpi;readonly bool harogic,rohde;
        int pause;
        readonly string verifiedModel;
        internal LiveScpiAnalyzer(LiveCableScpi connection,string identity,bool h,bool r=false,string model=null){scpi=connection;Identity=identity;harogic=h;rohde=r;verifiedModel=model;}
        public string CheckBeforeRf(LiveCableSweep.Plan plan,long hz,CancellationToken t){
            if(!harogic)return null; // No unverified vendor-specific queries or inferred ratings.
            var preamp=scpi.Ask("INP:GAIN:STAT?",t,1500);
            double attenuation=LiveCableSweep.Parse(scpi.Ask("INP:ATT?",t,1500));
            double reference=LiveCableSweep.Parse(scpi.Ask("DISP:TRAC:Y:SCAL:RLEV?",t,1500));
            scpi.Check(t);
            return LiveCableSweep.CheckHarogicInput(plan,hz,verifiedModel,preamp,attenuation,reference);
        }
        void HarogicSet(string command,CancellationToken t){
            scpi.Set(command,t);
            scpi.Check(t,"HAROGIC • "+command);
        }
        string HarogicAsk(string command,CancellationToken t){
            var reply=scpi.Ask(command,t);
            scpi.Check(t,"HAROGIC • "+command);
            return reply;
        }
        public string Identity{get;}
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){
            if(harogic){
                foreach(string command in new[]{"INST:SEL SWP","DISP:GRAP:UNIT DBM","INIT:MODE CONT",
                    "TRIG:SOUR FREE","TRAC 1,ON","TRAC:FREE 1,OFF","TRAC:AVER 1,OFF","TRAC:TYPE WRIT","BAND:AUTO MANU"})
                    HarogicSet(command,t);
            }else{
                scpi.Set(":INIT:CONT OFF",t);scpi.Set(":TRIG:SOUR IMM",t);
                if(rohde){
                    scpi.Set(":DISP:WIND:TRAC1:MODE WRIT",t);scpi.Set(":CALC:MARK1:STAT ON",t);
                }else{
                    scpi.Set(":TRAC1:TYPE WRIT",t);scpi.Set(":CALC:MARK1:STAT ON",t);scpi.Set(":CALC:MARK1:TRAC 1",t);
                }
                scpi.Set(":UNIT:POW DBM",t);scpi.Set(":BAND:AUTO OFF",t);
            }
            var unit=(harogic?HarogicAsk("DISP:GRAP:UNIT?",t):scpi.Ask(":UNIT:POW?",t)).Trim('"');
            if(!unit.Equals("DBM",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Analizör dBm birimini doğrulamadı.");
            if(!harogic)scpi.Check(t);
        }
        // HAROGIC's documented syntax attaches the SI unit to the number.
        // Only a data-type rejection permits a different encoding of the same window.
        static string HarogicFrequency(double hz)=>hz%1000000==0?LiveCableScpi.N(hz/1000000)+"MHz":
            hz%1000==0?LiveCableScpi.N(hz/1000)+"kHz":LiveCableScpi.N(hz)+"Hz";
        int spanFormat;
        void HarogicSpan(long center,double span,CancellationToken t){
            bool TrySpan(string value){
                string command="FREQ:SPAN "+value;
                scpi.Set(command,t);
                var raw=scpi.ReadError(t,out int? code);
                if(code==0)return true;
                if(code==-104)return false;
                throw new InvalidDataException("HAROGIC • "+command+": "+raw);
            }
            if(spanFormat==0&&TrySpan(HarogicFrequency(span)))return;
            if(spanFormat!=2&&TrySpan(LiveCableScpi.N(span))){spanFormat=1;return;}
            // Both direct forms refused the parameter. Set identical boundaries instead.
            HarogicSet("FREQ:STAR "+HarogicFrequency(center-span/2),t);
            HarogicSet("FREQ:STOP "+HarogicFrequency(center+span/2),t);
            spanFormat=2;
        }
        public void Tune(long hz,int rbw,CancellationToken t){
            double span=Math.Min(12.0*rbw,2.0*(hz-1));
            if(span<2.0*rbw)throw new InvalidDataException("Bu frekans için RBW çok geniş.");
            string unitSuffix=harogic?"":" Hz";
            void TuneValue(string header,double value){
                string command=header+" "+LiveCableScpi.N(value)+unitSuffix;
                if(harogic)HarogicSet(command,t);else scpi.Set(command,t);
            }
            TuneValue("FREQ:CENT",hz);
            if(harogic)HarogicSpan(hz,span,t);else TuneValue("FREQ:SPAN",span);
            TuneValue("BAND:RES",rbw);
            if(!harogic)scpi.Check(t,"Analizör • merkez frekansı / span / RBW");
            double actual=LiveCableSweep.Parse(harogic?HarogicAsk("BAND:RES?",t):scpi.Ask("BAND:RES?",t));
            if(Math.Abs(actual-rbw)>Math.Max(1,rbw*.02))
                throw new InvalidDataException("Cihaz seçilen RBW’yi desteklemiyor. Cihazın bildirdiği değer: "+LiveCableScpi.N(actual)+" Hz.");
            var center=LiveCableSweep.Parse(harogic?HarogicAsk("FREQ:CENT?",t):scpi.Ask("FREQ:CENT?",t));
            if(Math.Abs(center-hz)>Math.Max(1,rbw*.05))throw new InvalidDataException("Analizör istenen merkez frekansına ayarlanamadı.");
            if(harogic){
                var actualSpan=LiveCableSweep.Parse(HarogicAsk("FREQ:SPAN?",t));
                if(Math.Abs(actualSpan-span)>Math.Max(1,span*.001))
                    throw new InvalidDataException("HAROGIC istenen spanı doğrulamadı: "+LiveCableScpi.N(actualSpan)+" Hz.");
                double seconds=LiveCableSweep.Parse(HarogicAsk("SWE:TIME?",t));
                if(seconds<=0||seconds>8)throw new InvalidDataException("HAROGIC tarama süresi doğrulanamadı. BW’yi artır veya cihazda tarama süresini kontrol et.");
                pause=(int)Math.Ceiling(2*seconds*1000)+160;
            }
        }
        public LiveCableSweep.Reading Read(CancellationToken t){
            if(harogic){
                if(t.WaitHandle.WaitOne(pause))t.ThrowIfCancellationRequested();
                var pair=HarogicAsk("CALC:MARK:MAX?",t).Trim('"').Split(',');
                if(pair.Length!=2)throw new InvalidDataException("HAROGIC tepe frekansını ve gücü bildirmedi.");
                return new LiveCableSweep.Reading(LiveCableSweep.Parse(pair[0]),LiveCableSweep.Parse(pair[1]));
            }
            if(scpi.Ask(":INIT:IMM;*OPC?",t,12000)!="1")throw new InvalidDataException("Analizör yeni taramanın tamamlandığını doğrulamadı.");
            scpi.Set(":CALC:MARK1:MAX",t);
            var hz=LiveCableSweep.Parse(scpi.Ask(":CALC:MARK1:X?",t));
            var db=LiveCableSweep.Parse(scpi.Ask(":CALC:MARK1:Y?",t));
            scpi.Check(t);
            return new LiveCableSweep.Reading(hz,db);
        }
        public void Dispose()=>scpi.Dispose();
    }
}
