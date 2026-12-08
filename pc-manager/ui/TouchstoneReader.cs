using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace PCManager {
    internal static class TouchstoneReader {
        internal const int MaxPoints=100000;
        internal const int MaxBytes=16*1024*1024;
        // Legacy Touchstone order: S11, S21, S12, S22 (IBIS §1-port and 2-port networks).
        internal enum Parameter { S11,S21,S12,S22 }
        internal static bool Reflection(Parameter parameter)=>parameter==Parameter.S11||parameter==Parameter.S22;
        internal struct Value {
            internal readonly double Db,Phase;
            internal double ReturnLoss=>-Db;
            internal double Vswr {
                get {
                    if(Db>0)return double.NaN;
                    if(Db==0)return double.PositiveInfinity;
                    // Near 0 dB, converting to a linear reflection rounds to 1
                    // before the actual VSWR becomes infinite. Expand 1-exp(-x)
                    // directly to avoid cancellation in that range.
                    double x=-Db*(Math.Log(10)/20);
                    if(x==0)return double.PositiveInfinity; // finite result no longer representable
                    double gap=x<1e-4?x*(1+x*(-.5+x*(1.0/6-x/24))):1-Math.Exp(-x);
                    return 2/gap-1;
                }
            }
            internal Value(double db,double phase){Db=db;Phase=phase;}
        }
        internal sealed class Point {
            internal readonly double Hz;
            readonly Value s11,s21,s12,s22;
            internal double S11=>s11.Db;
            internal double ReturnLoss=>s11.ReturnLoss;
            internal double Vswr=>s11.Vswr;
            internal Point(double hz,Value s11,Value s21,Value s12,Value s22){
                Hz=hz;this.s11=s11;this.s21=s21;this.s12=s12;this.s22=s22;
            }
            internal Value At(Parameter parameter){
                switch(parameter){
                    case Parameter.S11:return s11;
                    case Parameter.S21:return s21;
                    case Parameter.S12:return s12;
                    case Parameter.S22:return s22;
                    default:throw new ArgumentOutOfRangeException(nameof(parameter));
                }
            }
        }
        internal sealed class Sweep {
            internal readonly double Ohms,Port2Ohms;
            internal readonly int Ports,NoiseRows;
            internal readonly IReadOnlyList<Point> Points;
            readonly Point[] best=new Point[4],worst=new Point[4];
            internal Point Best=>best[0];
            internal Point Worst=>worst[0];
            internal Point Lowest(Parameter parameter)=>best[(int)parameter];
            internal Point Highest(Parameter parameter)=>worst[(int)parameter];
            internal Sweep(double ohms,double port2Ohms,int ports,int noiseRows,List<Point> points){
                Ohms=ohms;Port2Ohms=port2Ohms;Ports=ports;NoiseRows=noiseRows;Points=points.AsReadOnly();
                int count=ports==1?1:4;
                for(int i=0;i<count;i++){
                    var parameter=(Parameter)i;best[i]=worst[i]=points[0];
                    foreach(var point in points){
                        double db=point.At(parameter).Db;
                        if(db<best[i].At(parameter).Db)best[i]=point;
                        if(db>worst[i].At(parameter).Db)worst[i]=point;
                    }
                }
            }
            internal int Nearest(double hz){
                int lo=0,hi=Points.Count;
                while(lo<hi){int mid=lo+(hi-lo)/2;if(Points[mid].Hz<hz)lo=mid+1;else hi=mid;}
                if(lo==0||lo==Points.Count)return Math.Min(lo,Points.Count-1);
                return hz-Points[lo-1].Hz<=Points[lo].Hz-hz?lo-1:lo;
            }
        }
        // Keep the first, last and both extrema in every screen column. Output
        // indices remain in measurement order; no frequency or value is averaged.
        internal static IReadOnlyList<int> Envelope(IReadOnlyList<Point> points,int columns,Parameter parameter=Parameter.S11,bool phase=false){
            int n=points.Count;columns=Math.Max(1,Math.Min(columns,4096));
            var kept=new List<int>(Math.Min(n,columns*4));
            if(n==0)return kept;
            double from=points[0].Hz,span=points[n-1].Hz-from;
            int first=0,min=0,max=0;
            int Bucket(int i)=>span<=0?0:Math.Min(columns-1,(int)(((points[i].Hz-from)/span)*columns));
            void Flush(int last){
                kept.Add(first);
                if(min>max){int swap=min;min=max;max=swap;}
                if(min>first&&min<last)kept.Add(min);
                if(max>first&&max<last&&max!=min)kept.Add(max);
                if(last>first)kept.Add(last);
            }
            double Y(int index){var v=points[index].At(parameter);return phase?v.Phase:v.Db;}
            int pixel=Bucket(0);
            for(int i=1;i<n;i++){
                int next=Bucket(i);
                if(next!=pixel){Flush(i-1);first=min=max=i;pixel=next;}
                else{
                    if(!double.IsNaN(Y(i))&&(double.IsNaN(Y(min))||Y(i)<Y(min)))min=i;
                    if(!double.IsNaN(Y(i))&&(double.IsNaN(Y(max))||Y(i)>Y(max)))max=i;
                }
            }
            Flush(n-1);
            return kept;
        }
        internal struct PlotSample {
            internal readonly int Index;
            internal readonly bool Connect;
            internal PlotSample(int index,bool connect){Index=index;Connect=connect;}
        }
        // An extrema envelope can omit an undefined sample between two selected
        // finite samples in the same pixel. Never invent a line through that gap.
        internal static IReadOnlyList<PlotSample> PlotSamples(IReadOnlyList<Point> points,int columns,
            Parameter parameter,bool phase){
            var indices=Envelope(points,columns,parameter,phase);
            var output=new List<PlotSample>(indices.Count);
            int last=-1;
            bool Connected(int i){
                var value=points[i].At(parameter);
                return Finite(phase?value.Phase:value.Db);
            }
            foreach(int index in indices){
                bool continuous=last>=0&&Connected(last)&&Connected(index);
                for(int i=last+1;continuous&&i<index;i++)continuous=Connected(i);
                output.Add(new PlotSample(index,continuous));
                last=index;
            }
            return output;
        }
        // A fixed precision would label every tick identically on narrow sweeps.
        internal static string[] AxisLabels(double[] values,IFormatProvider culture){
            var labels=new string[values.Length];
            for(int precision=5;precision<=17;precision++){
                string format="G"+precision.ToString(CultureInfo.InvariantCulture);
                bool distinct=true;
                for(int i=0;i<values.Length;i++){
                    labels[i]=(values[i]==0?0:values[i]).ToString(format,culture);
                    if(i>0&&values[i]!=values[i-1]&&labels[i]==labels[i-1])distinct=false;
                }
                if(distinct)return labels;
            }
            return labels;
        }
        internal static Sweep Read(string path,CancellationToken cancel){
            string extension=Path.GetExtension(path);
            int ports=string.Equals(extension,".s1p",StringComparison.OrdinalIgnoreCase)?1:
                string.Equals(extension,".s2p",StringComparison.OrdinalIgnoreCase)?2:0;
            if(ports==0)throw new InvalidDataException("Bir .s1p veya .s2p dosyası seç.");
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,16384,FileOptions.SequentialScan)){
                if(stream.Length>MaxBytes)throw new InvalidDataException("Dosya 16 MB sınırını aşıyor.");
                using(var reader=new StreamReader(stream))return Parse(reader,cancel,ports);
            }
        }
        static InvalidDataException Error(int line,string issue)=>new InvalidDataException("Satır "+line+": "+issue);
        static bool TryNumber(string token,out double value)=>double.TryParse(token,NumberStyles.Float,
            CultureInfo.InvariantCulture,out value)&&Finite(value);
        static bool Finite(double value)=>!double.IsInfinity(value)&&!double.IsNaN(value);
        static Value Decode(double a,double b,string mode,int line){
            if(mode=="DB")return new Value(a,b);
            if(mode=="MA"){
                if(a<0)throw Error(line,"S-parametresi büyüklüğü negatif olamaz.");
                return new Value(a==0?double.NegativeInfinity:20*Math.Log10(a),b);
            }
            double scale=Math.Max(Math.Abs(a),Math.Abs(b));
            if(scale==0)return new Value(double.NegativeInfinity,double.NaN);
            var ratio=Math.Min(Math.Abs(a),Math.Abs(b))/scale;
            // Compute dB in the logarithmic domain without overflowing hypot(a,b).
            return new Value(20*Math.Log10(scale)+10*Math.Log10(1+ratio*ratio),Math.Atan2(b,a)*(180/Math.PI));
        }
        internal static Sweep Parse(TextReader reader,CancellationToken cancel=default(CancellationToken),int ports=1){
            if(ports!=1&&ports!=2)throw new ArgumentOutOfRangeException(nameof(ports));
            var points=new List<Point>();
            bool options=false;
            int line=0,noiseRows=0;
            long chars=0;
            double unit=1e9,ohms=50,port2Ohms=50,lastNoise=-1;
            string mode="MA",row;
            while((row=reader.ReadLine())!=null){
                cancel.ThrowIfCancellationRequested();
                ++line;chars+=row.Length+1;
                if(chars>MaxBytes||row.Length>16384)throw Error(line,"Dosya veya satır boyutu sınırı aşıldı.");
                int comment=row.IndexOf('!');
                if(comment>=0)row=row.Substring(0,comment);
                row=row.Trim();
                if(row.Length==0)continue;
                if(row[0]=='[')throw Error(line,"Yalnız Touchstone 1.x .s1p ve .s2p desteklenir; anahtar sözcüklü Touchstone 2.x dosyaları desteklenmez.");
                if(row[0]=='#'){
                    if(options)continue; // IBIS: additional option lines are ignored.
                    var tokens=row.Substring(1).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                    bool seenUnit=false,seenParameter=false,seenMode=false,seenOhms=false;
                    for(int i=0;i<tokens.Length;i++){
                        switch(tokens[i].ToUpperInvariant()){
                            case "HZ":case "KHZ":case "MHZ":case "GHZ":
                                if(seenUnit)throw Error(line,"Birden fazla frekans birimi var.");
                                seenUnit=true;string name=tokens[i].ToUpperInvariant();
                                unit=name=="HZ"?1:name=="KHZ"?1e3:name=="MHZ"?1e6:1e9;break;
                            case "S":
                                if(seenParameter)throw Error(line,"S-parametresi birden fazla belirtildi.");
                                seenParameter=true;break;
                            case "RI":case "MA":case "DB":
                                if(seenMode)throw Error(line,"Birden fazla ölçüm biçimi var.");
                                seenMode=true;mode=tokens[i].ToUpperInvariant();break;
                            case "R":
                                if(seenOhms||++i==tokens.Length||!TryNumber(tokens[i],out ohms)||ohms<=0)
                                    throw Error(line,"Referans direnci pozitif bir sayı olmalı.");
                                seenOhms=true;port2Ohms=ohms;
                                if(ports==2&&i+1<tokens.Length&&TryNumber(tokens[i+1],out double reference2)){
                                    if(reference2<=0)throw Error(line,"İkinci portun referans direnci de pozitif olmalı.");
                                    ++i;port2Ohms=reference2;
                                }
                                break;
                            default:throw Error(line,"Seçenek satırı desteklenmiyor. S-parametresi ve RI, MA veya DB kullan.");
                        }
                    }
                    options=true;continue;
                }
                if(!options)throw Error(line,"Ölçümlerden önce # seçenek satırı bulunmalı.");
                var fields=row.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(ports==2&&fields.Length==5&&points.Count>0){
                    double noiseHz=0;
                    if(!TryNumber(fields[0],out double noise)||!Finite(noiseHz=noise*unit)||noise<0||
                        (noiseRows==0?noiseHz>points[points.Count-1].Hz:noiseHz<=lastNoise))
                        throw Error(line,"Gürültü bloğundaki frekans sırası geçersiz.");
                    for(int i=1;i<fields.Length;i++)
                        if(!TryNumber(fields[i],out _))throw Error(line,"Gürültü bloğunda geçersiz değer var.");
                    lastNoise=noiseHz;noiseRows++;continue;
                }
                if(noiseRows>0)throw Error(line,"Gürültü bloğundan sonra S-parametresi verisi bulunamaz.");
                if(fields.Length!=(ports==1?3:9)||!TryNumber(fields[0],out double f))
                    throw Error(line,ports==1?"Bir frekans ve iki S11 değeri bekleniyor.":
                        "Bir frekans ve S11, S21, S12, S22 için dört değer çifti bekleniyor.");
                double hz=f*unit;
                if(f<0||!Finite(hz)||(points.Count>0&&hz<=points[points.Count-1].Hz))
                    throw Error(line,"Frekanslar sıfır veya pozitif olmalı ve kesin artan sırada bulunmalı.");
                if(points.Count>=MaxPoints)throw Error(line,"100.000 nokta sınırı aşıldı.");
                Value ReadPair(int index){
                    if(!TryNumber(fields[index],out double a)||!TryNumber(fields[index+1],out double b))
                        throw Error(line,"Ölçüm değeri geçersiz. Ondalık ayırıcı olarak nokta kullan.");
                    return Decode(a,b,mode,line);
                }
                var s11=ReadPair(1);
                var missing=new Value(double.NaN,double.NaN);
                points.Add(ports==1?new Point(hz,s11,missing,missing,missing):
                    new Point(hz,s11,ReadPair(3),ReadPair(5),ReadPair(7)));
            }
            cancel.ThrowIfCancellationRequested();
            if(points.Count==0)throw new InvalidDataException("Dosyada S-parametresi ölçümü bulunamadı.");
            return new Sweep(ohms,port2Ohms,ports,noiseRows,points);
        }
    }
}
