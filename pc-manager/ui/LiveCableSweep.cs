using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace PCManager {
    internal static class LiveCableSweep {
        internal const decimal DefaultPowerDbm=-20, MinPowerDbm=-100, MaxPowerDbm=40;
        internal const int Limit=1001;
        internal sealed class Plan {
            internal readonly long[] Hz;
            internal readonly int Rbw, ImpedanceOhms;
            internal readonly decimal PowerDbm, ExternalPadDb;
            internal int PowerQuarterDbm => (int)(PowerDbm*4m);
            internal Plan(decimal start,decimal stop,decimal step,decimal rbw,decimal powerDbm=DefaultPowerDbm,
                int impedanceOhms=50,bool matchingConfirmed=false,decimal? fixtureMaxDbm=null,decimal externalPadDb=0) {
                if(powerDbm<MinPowerDbm||powerDbm>MaxPowerDbm||powerDbm*4m!=decimal.Truncate(powerDbm*4m))
                    throw new InvalidDataException("RF genliği −100 ile +40 dBm arasında ve 0,25 dB adımlı olmalı.");
                if(powerDbm>0&&(!fixtureMaxDbm.HasValue||fixtureMaxDbm.Value<powerDbm||fixtureMaxDbm.Value>MaxPowerDbm))
                    throw new InvalidDataException("0 dBm üstü için düzeneğin doğrulanmış güvenli jeneratör sınırını gir. Seçilen güç bu sınırı aşamaz.");
                if(impedanceOhms!=50&&impedanceOhms!=75)throw new InvalidDataException("Hat empedansını 50 veya 75 Ω seç.");
                if(impedanceOhms==75&&!matchingConfirmed)
                    throw new InvalidDataException("75 Ω ölçümden önce hattın fiziksel empedans uyumunu doğrula.");
                if(externalPadDb<0||externalPadDb>100)throw new InvalidDataException("Sabit harici zayıflatma 0–100 dB olmalı.");
                PowerDbm=powerDbm;ImpedanceOhms=impedanceOhms;ExternalPadDb=externalPadDb;
                if(start<0.001m||stop<start||stop>44000||step<=0||step>44000||rbw<1||rbw>10000000||rbw!=decimal.Truncate(rbw))
                    throw new InvalidDataException("Frekansları MHz, bant genişliğini tam sayı Hz olarak gir. Bitiş başlangıçtan küçük olamaz.");
                decimal first=start*1000000m, last=stop*1000000m, stride=step*1000000m;
                if(first!=decimal.Truncate(first)||last!=decimal.Truncate(last)||stride!=decimal.Truncate(stride)||stride<1)
                    throw new InvalidDataException("Frekans ve adım en az 1 Hz çözünürlükte olmalı.");
                if((last-first)%stride!=0)throw new InvalidDataException("Bitiş frekansı, başlangıçtan seçilen adımın tam katı olmalı.");
                decimal n=(last-first)/stride+1;
                if(n>Limit)throw new InvalidDataException("En fazla "+Limit+" nokta ölçülebilir. Adımı büyüt veya aralığı daralt.");
                Hz=new long[(int)n];Rbw=(int)rbw;
                for(int i=0;i<Hz.Length;i++)Hz[i]=(long)(first+i*stride);
            }
        }
        internal sealed class Reading {
            internal readonly double Hz,Dbm;
            internal Reading(double hz,double dbm){Hz=hz;Dbm=dbm;}
        }
        internal interface Source:IDisposable {
            string Identity{get;}
            void Configure(Plan plan,CancellationToken token);
            void Tune(long hz,CancellationToken token);
            void Output(bool on,CancellationToken token);
        }
        internal interface Analyzer:IDisposable {
            string Identity{get;}
            void Configure(Plan plan,CancellationToken token);
            void Tune(long hz,int rbw,CancellationToken token);
            Reading Read(CancellationToken token);
        }
        internal interface InputGuard {
            string CheckBeforeRf(Plan plan,long hz,CancellationToken token);
        }
        internal static void VerifySelectedIdentity(string selected,string actual,string role){
            if(string.IsNullOrEmpty(selected)||!string.Equals(selected,actual,StringComparison.Ordinal))
                throw new InvalidDataException(role+" kimliği değişti. Ölçüm başlatılmadı; Bağlantı Ayarları’ndan yeniden doğrula.");
        }
        internal static string CheckHarogicInput(Plan plan,long hz,string model,string preamp,double attenuation,double referenceLevel){
            if(!string.Equals(preamp.Trim().Trim('"'),"OFF",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Pozitif RF için HAROGIC preamp kapalı olmalı; AUTO kapalı sayılmaz.");
            if(attenuation<0||attenuation>100||double.IsNaN(attenuation))
                throw new InvalidDataException("Pozitif RF için HAROGIC giriş zayıflatması sabit olmalı; AUTO kullanma.");
            if(referenceLevel< -180||referenceLevel>40||double.IsNaN(referenceLevel))
                throw new InvalidDataException("HAROGIC referans seviyesi doğrulanamadı.");
            bool wide=model=="NXN-400"||model=="SAN-400";
            bool lowerBreak=model=="NXN-45"||model=="NXN-60"||model=="NXM-60"||model=="NXM-80"||model=="SAM-80";
            // Internal attenuation earns no credit. Allow the higher rating only for a known model
            // and when the entire tuned analyzer span stays above the band boundary.
            long lower=hz-6L*plan.Rbw;
            bool higher=wide&&lower>50000000&&hz+6L*plan.Rbw<=40000000000L ||
                        lowerBreak&&lower>30000000&&hz+6L*plan.Rbw<=(model=="NXN-45"?4500000000L:
                            model=="NXN-60"||model=="NXM-60"?6300000000L:8500000000L);
            double estimated=(double)(plan.PowerDbm-plan.ExternalPadDb);
            double checkMax=(higher?23:10)-6;
            if(estimated>checkMax||estimated>referenceLevel-3)
                throw new InvalidDataException("HAROGIC giriş tahmini kontrol sınırını aşıyor. RF açılmadı. Jeneratör seviyesini düşür veya fiziksel düzeneği doğrula.");
            return attenuation.ToString("R",CultureInfo.InvariantCulture)+"/"+referenceLevel.ToString("R",CultureInfo.InvariantCulture);
        }
        internal sealed class Capture {
            internal readonly Plan Plan;
            internal readonly string Source,Analyzer;
            internal readonly double[] Power,Noise;
            internal string InputState;
            internal Capture(Plan plan,string source,string analyzer){
                Plan=plan;Source=source;Analyzer=analyzer;Power=new double[plan.Hz.Length];Noise=new double[plan.Hz.Length];
            }
        }
        internal static Capture Run(Plan plan,Source source,Analyzer analyzer,Capture reference,Action<int,int> progress,CancellationToken token){
            var result=new Capture(plan,source.Identity,analyzer.Identity);
            if(reference!=null&&(!ReferenceEquals(reference.Plan,plan)||reference.Source!=result.Source||reference.Analyzer!=result.Analyzer))
                throw new InvalidDataException("Cihaz veya tarama ayarı değişti. Önce yeni referans al.");
            try {
                source.Output(false,token);
                source.Configure(plan,token);
                analyzer.Configure(plan,token);
                for(int i=0;i<plan.Hz.Length;i++){
                    token.ThrowIfCancellationRequested();
                    long hz=plan.Hz[i];
                    source.Tune(hz,token);
                    analyzer.Tune(hz,plan.Rbw,token);
                    result.Noise[i]=analyzer.Read(token).Dbm;
                    if(plan.PowerDbm>0&&analyzer is InputGuard guard){
                        string state=guard.CheckBeforeRf(plan,hz,token);
                        if(reference!=null&&reference.InputState!=state||i>0&&result.InputState!=state)
                            throw new InvalidDataException("Analizörün giriş ayarları değişti. RF açılmadı; yeni referans al.");
                        result.InputState=state;
                    }
                    source.Output(true,token);
                    if(token.WaitHandle.WaitOne(100))token.ThrowIfCancellationRequested();
                    var r=analyzer.Read(token);
                    source.Output(false,token);
                    if(!ValidDb(result.Noise[i])||!ValidDb(r.Dbm)||r.Dbm-result.Noise[i]<10||
                        double.IsNaN(r.Hz)||Math.Abs(r.Hz-hz)>Math.Max(plan.Rbw,100))
                        throw new InvalidDataException(hz/1000000.0+" MHz: taşıyıcı doğrulanamadı (gürültüden en az 10 dB yüksek olmalı). Bağlantıyı ve RBW’yi kontrol et.");
                    result.Power[i]=r.Dbm;
                    progress?.Invoke(i+1,plan.Hz.Length);
                }
                return result;
            } finally {
                try{source.Output(false,CancellationToken.None);}
                catch(Exception e){throw new IOException("RF çıkışının kapandığı doğrulanamadı. Kabloya dokunmadan önce jeneratörün RF çıkışını cihaz üzerinden kapat.",e);}
            }
        }
        internal static bool ValidDb(double x)=>!double.IsNaN(x)&&!double.IsInfinity(x)&&x>=-220&&x<=40;
        internal static double Parse(string value) {
            double x;
            if(!double.TryParse(value.Trim().Trim('"'),NumberStyles.Float,CultureInfo.InvariantCulture,out x)||double.IsNaN(x)||double.IsInfinity(x)||Math.Abs(x)>1e15)
                throw new InvalidDataException("Cihaz geçerli sayısal yanıt vermedi.");
            return x;
        }
    }
}
