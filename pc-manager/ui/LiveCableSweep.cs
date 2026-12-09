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
            internal readonly decimal PowerDbm;
            internal int PowerQuarterDbm => (int)(PowerDbm*4m);
            internal Plan(decimal start,decimal stop,decimal step,decimal rbw,decimal powerDbm=DefaultPowerDbm,
                int impedanceOhms=50,bool matchingConfirmed=false,decimal? fixtureMaxDbm=null) {
                if(powerDbm<MinPowerDbm||powerDbm>MaxPowerDbm||powerDbm*4m!=decimal.Truncate(powerDbm*4m))
                    throw new InvalidDataException("RF genliği −100 ile +40 dBm arasında ve 0,25 dB adımlı olmalı.");
                if(powerDbm>0&&(!fixtureMaxDbm.HasValue||fixtureMaxDbm.Value<powerDbm||fixtureMaxDbm.Value>MaxPowerDbm))
                    throw new InvalidDataException("0 dBm üstü için düzeneğin doğrulanmış güvenli jeneratör sınırını gir. Seçilen güç bu sınırı aşamaz.");
                if(impedanceOhms!=50&&impedanceOhms!=75)throw new InvalidDataException("Hat empedansını 50 veya 75 Ω seç.");
                if(impedanceOhms==75&&!matchingConfirmed)
                    throw new InvalidDataException("75 Ω ölçümden önce hattın fiziksel empedans uyumunu doğrula.");
                PowerDbm=powerDbm;ImpedanceOhms=impedanceOhms;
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
        internal sealed class Capture {
            internal readonly Plan Plan;
            internal readonly string Source,Analyzer;
            internal readonly double[] Power,Noise;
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
