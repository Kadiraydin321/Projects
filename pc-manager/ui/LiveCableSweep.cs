using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PCManager {
    internal static class LiveCableSweep {
        internal const decimal DefaultPowerDbm=-20, MinPowerDbm=-100, MaxPowerDbm=40;
        internal const int Limit=1001;
        internal enum Quality { Quick, Standard, Precision }
        internal sealed class Plan {
            internal readonly long[] Hz;
            internal readonly int Rbw, ImpedanceOhms;
            internal readonly decimal PowerDbm, ExternalPadDb;
            internal readonly Quality Mode;
            internal int Samples=>Mode==Quality.Quick?1:Mode==Quality.Standard?3:5;
            internal double MinimumMargin=>Mode==Quality.Precision?15:10;
            internal double MaximumSpread=>Mode==Quality.Precision?0.5:1;
            internal int PowerQuarterDbm => (int)(PowerDbm*4m);
            internal Plan(decimal start,decimal stop,decimal step,decimal rbw,decimal powerDbm=DefaultPowerDbm,
                int impedanceOhms=50,bool matchingConfirmed=false,decimal? fixtureMaxDbm=null,decimal externalPadDb=0,Quality mode=Quality.Quick) {
                if(mode!=Quality.Quick&&mode!=Quality.Standard&&mode!=Quality.Precision)throw new InvalidDataException("Geçerli bir ölçüm kalitesi seç.");
                Mode=mode;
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
            internal readonly double[] Power,Noise,Margin,Spread;
            internal readonly double[][] RawCarrier,RawNoise,RawFrequency;
            internal readonly DateTime StartedUtc=DateTime.UtcNow;
            internal string InputState;
            internal Capture(Plan plan,string source,string analyzer){
                Plan=plan;Source=source;Analyzer=analyzer;
                int n=plan.Hz.Length;
                Power=new double[n];Noise=new double[n];Margin=new double[n];Spread=new double[n];
                RawCarrier=new double[n][];RawNoise=new double[n][];RawFrequency=new double[n][];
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
                    var noise=new double[plan.Samples];
                    var carrier=new double[plan.Samples];
                    var measuredHz=new double[plan.Samples];
                    string point=(hz/1000000.0).ToString("0.######",CultureInfo.CurrentCulture)+" MHz";
                    for(int sample=0;sample<noise.Length;sample++){
                        token.ThrowIfCancellationRequested();
                        noise[sample]=analyzer.Read(token).Dbm;
                        if(!ValidDb(noise[sample]))
                            throw new InvalidDataException(point+": gürültü ölçümü geçersiz. RF açılmadı.");
                    }
                    if(plan.PowerDbm>0&&analyzer is InputGuard guard){
                        string state=guard.CheckBeforeRf(plan,hz,token);
                        if(reference!=null&&reference.InputState!=state||i>0&&result.InputState!=state)
                            throw new InvalidDataException("Analizörün giriş ayarları değişti. RF açılmadı; yeni referans al.");
                        result.InputState=state;
                    }
                    source.Output(true,token);
                    if(token.WaitHandle.WaitOne(100))token.ThrowIfCancellationRequested();
                    for(int sample=0;sample<carrier.Length;sample++){
                        token.ThrowIfCancellationRequested();
                        var r=analyzer.Read(token);
                        if(!ValidDb(r.Dbm)||double.IsNaN(r.Hz)||double.IsInfinity(r.Hz)||Math.Abs(r.Hz-hz)>Math.Max(plan.Rbw,100))
                            throw new InvalidDataException(point+": "+(sample+1)+". okumada taşıyıcı doğrulanamadı. Cihaz ayarını ve RBW’yi kontrol et.");
                        carrier[sample]=r.Dbm;measuredHz[sample]=r.Hz;
                    }
                    source.Output(false,token);
                    double floor=noise.Max(),min=carrier.Min(),max=carrier.Max(),margin=min-floor,spread=max-min;
                    if(margin<plan.MinimumMargin)
                        throw new InvalidDataException(point+": sinyal payı "+margin.ToString("0.##",CultureInfo.CurrentCulture)+
                            " dB, gereken en az "+plan.MinimumMargin+" dB. Bağlantıyı veya RBW’yi kontrol et.");
                    if(carrier.Length>1&&spread>plan.MaximumSpread+1e-9)
                        throw new InvalidDataException(point+": taşıyıcı okumaları kararsız (yayılım "+spread.ToString("0.##",CultureInfo.CurrentCulture)+
                            " dB, sınır "+plan.MaximumSpread.ToString("0.##",CultureInfo.CurrentCulture)+" dB). Bu koşuda kayıp üretilmedi.");
                    result.Noise[i]=floor;result.Margin[i]=margin;result.Spread[i]=spread;
                    result.RawNoise[i]=noise;result.RawCarrier[i]=carrier;result.RawFrequency[i]=measuredHz;
                    var sorted=(double[])carrier.Clone();Array.Sort(sorted);
                    result.Power[i]=sorted[sorted.Length/2];
                    progress?.Invoke(i+1,plan.Hz.Length);
                }
                return result;
            } finally {
                try{source.Output(false,CancellationToken.None);}
                catch(Exception e){throw new IOException("RF çıkışının kapandığı doğrulanamadı. Kabloya dokunmadan önce jeneratörün RF çıkışını cihaz üzerinden kapat.",e);}
            }
        }
        internal sealed class Report {
            readonly Capture reference,cable;
            internal readonly int MinLossIndex,MaxLossIndex,WorstMarginIndex;
            internal readonly double MinLoss,MaxLoss,WorstMargin,MaxSpread;
            internal const double DriftThreshold=0.5;
            internal Capture ReferenceCheck {get;private set;}
            internal int WorstDriftIndex {get;private set;}
            internal double WorstDrift {get;private set;}
            internal bool DriftFailed=>ReferenceCheck!=null&&WorstDrift>DriftThreshold+1e-9;
            internal void CheckReference(Capture check){
                if(check==null||!ReferenceEquals(check.Plan,reference.Plan)||check.Source!=reference.Source||
                    check.Analyzer!=reference.Analyzer||check.InputState!=reference.InputState)
                    throw new InvalidDataException("Referans kontrolü aynı plan, cihaz ve giriş ayarlarıyla yapılmalı.");
                double worst=-1;int index=0;
                for(int i=0;i<check.Power.Length;i++){
                    if(check.RawCarrier[i]==null)throw new InvalidDataException("Referans kontrolünde eksik ölçüm var.");
                    double drift=Math.Abs(check.Power[i]-reference.Power[i]);
                    if(drift>worst){worst=drift;index=i;}
                }
                WorstDrift=worst;WorstDriftIndex=index;ReferenceCheck=check;
            }
            internal bool HasSpread=>reference.Plan.Samples>1;
            internal Report(Capture reference,Capture cable){
                if(reference==null||cable==null||!ReferenceEquals(reference.Plan,cable.Plan)||
                    reference.Source!=cable.Source||reference.Analyzer!=cable.Analyzer)
                    throw new InvalidDataException("Rapor için eşleşen iki tamamlanmış ölçüm gerekiyor.");
                this.reference=reference;this.cable=cable;
                double min=double.PositiveInfinity,max=double.NegativeInfinity,worst=double.PositiveInfinity,spread=0;
                for(int i=0;i<reference.Power.Length;i++){
                    if(reference.RawCarrier[i]==null||cable.RawCarrier[i]==null)
                        throw new InvalidDataException("Eksik ölçümden rapor oluşturulamaz.");
                    double loss=LossAt(i),margin=Math.Min(reference.Margin[i],cable.Margin[i]);
                    if(loss<min){min=loss;MinLossIndex=i;}
                    if(loss>max){max=loss;MaxLossIndex=i;}
                    if(margin<worst){worst=margin;WorstMarginIndex=i;}
                    spread=Math.Max(spread,Math.Max(reference.Spread[i],cable.Spread[i]));
                }
                MinLoss=min;MaxLoss=max;WorstMargin=worst;MaxSpread=spread;
            }
            internal double LossAt(int i)=>reference.Power[i]-cable.Power[i];
            static readonly CultureInfo Tr=CultureInfo.GetCultureInfo("tr-TR");
            static string N(double n)=>n.ToString("0.######",Tr);
            static string Cell(string raw){
                var leading=raw.TrimStart();
                if(leading.Length>0&&"=+-@".IndexOf(leading[0])>=0)raw="'"+raw;
                return "\""+raw.Replace("\"","\"\"")+"\"";
            }
            internal void WriteCsv(TextWriter w){
                var plan=reference.Plan;
                w.Write("Hedef MHz;Referans dBm (ortanca);Kablo dBm (ortanca);Kayıp dB;Referans gürültü dBm (tepe);Kablo gürültü dBm (tepe);Referans sinyal payı dB;Kablo sinyal payı dB;Referans yayılım dB;Kablo yayılım dB;RBW Hz;RF ayarı dBm;Hat ohm;Tekrar;Referans UTC;Kablo UTC;Jeneratör;Analizör;Referans kontrolü;Tekrar referans dBm;Referans sapması dB;Referans kontrolü UTC");
                for(int n=1;n<=plan.Samples;n++)
                    w.Write(";Referans taşıyıcı "+n+" dBm;Referans gürültü "+n+" dBm;Referans frekans "+n+" Hz;Kablo taşıyıcı "+n+" dBm;Kablo gürültü "+n+" dBm;Kablo frekans "+n+" Hz");
                w.WriteLine();
                for(int i=0;i<plan.Hz.Length;i++){
                    w.Write(string.Join(";",N(plan.Hz[i]/1e6),N(reference.Power[i]),N(cable.Power[i]),N(LossAt(i)),N(reference.Noise[i]),N(cable.Noise[i]),
                        N(reference.Margin[i]),N(cable.Margin[i]),HasSpread?N(reference.Spread[i]):"",HasSpread?N(cable.Spread[i]):"",
                        N(plan.Rbw),N((double)plan.PowerDbm),N(plan.ImpedanceOhms),N(plan.Samples),
                        reference.StartedUtc.ToString("o",CultureInfo.InvariantCulture),cable.StartedUtc.ToString("o",CultureInfo.InvariantCulture),
                        Cell(reference.Source),Cell(reference.Analyzer),
                        ReferenceCheck==null?"Yapılmadı":DriftFailed?"Eşik aşıldı":"Geçti",
                        ReferenceCheck==null?"":N(ReferenceCheck.Power[i]),
                        ReferenceCheck==null?"":N(ReferenceCheck.Power[i]-reference.Power[i]),
                        ReferenceCheck==null?"":ReferenceCheck.StartedUtc.ToString("o",CultureInfo.InvariantCulture)));
                    for(int j=0;j<plan.Samples;j++)
                        w.Write(";"+string.Join(";",N(reference.RawCarrier[i][j]),N(reference.RawNoise[i][j]),N(reference.RawFrequency[i][j]),
                            N(cable.RawCarrier[i][j]),N(cable.RawNoise[i][j]),N(cable.RawFrequency[i][j])));
                    w.WriteLine();
                }
            }
            internal void SaveCsv(string path){
                string dest=Path.GetFullPath(path);
                string temp=Path.Combine(Path.GetDirectoryName(dest),".pcmanager-"+Guid.NewGuid().ToString("N")+".tmp");
                try{
                    using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using(var w=new StreamWriter(f,new UTF8Encoding(true)))WriteCsv(w);
                    if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
                }finally{if(File.Exists(temp))File.Delete(temp);}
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
