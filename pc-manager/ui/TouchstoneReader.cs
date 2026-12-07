using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace PCManager {
    internal static class TouchstoneReader {
        internal const int MaxPoints=100000;
        internal const int MaxBytes=16*1024*1024;
        internal sealed class Point {
            internal readonly double Hz, S11, Vswr;
            internal double ReturnLoss=>-S11;
            internal Point(double hz,double db,double magnitude){
                Hz=hz;S11=db;
                Vswr=magnitude<1?(1+magnitude)/(1-magnitude):
                    magnitude==1?double.PositiveInfinity:double.NaN;
            }
        }
        internal sealed class Sweep {
            internal readonly double Ohms;
            internal readonly IReadOnlyList<Point> Points;
            internal readonly Point Best,Worst;
            internal Sweep(double ohms,List<Point> points){
                Ohms=ohms;Points=points.AsReadOnly();
                Best=Worst=points[0];
                foreach(var point in points){
                    if(point.S11<Best.S11)Best=point;
                    if(point.S11>Worst.S11)Worst=point;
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
        internal static IReadOnlyList<int> Envelope(IReadOnlyList<Point> points,int columns){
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
            int pixel=Bucket(0);
            for(int i=1;i<n;i++){
                int next=Bucket(i);
                if(next!=pixel){Flush(i-1);first=min=max=i;pixel=next;}
                else{
                    if(points[i].S11<points[min].S11)min=i;
                    if(points[i].S11>points[max].S11)max=i;
                }
            }
            Flush(n-1);
            return kept;
        }
        internal static Sweep Read(string path,CancellationToken cancel){
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,16384,FileOptions.SequentialScan)){
                if(stream.Length>MaxBytes)throw new InvalidDataException("Dosya 16 MB sınırını aşıyor.");
                using(var reader=new StreamReader(stream))return Parse(reader,cancel);
            }
        }
        static InvalidDataException Error(int line,string issue)=>new InvalidDataException("Satır "+line+": "+issue);
        static bool TryNumber(string token,out double value)=>double.TryParse(token,NumberStyles.Float,
            CultureInfo.InvariantCulture,out value)&&Finite(value);
        static bool Finite(double value)=>!double.IsInfinity(value)&&!double.IsNaN(value);
        static double Magnitude(double a,double b){
            a=Math.Abs(a);b=Math.Abs(b);
            double scale=Math.Max(a,b);
            if(scale==0)return 0;
            double ratio=Math.Min(a,b)/scale;
            return scale*Math.Sqrt(1+ratio*ratio);
        }
        // IBIS Touchstone 1.x single-port: one frequency and one complex value per row.
        internal static Sweep Parse(TextReader reader,CancellationToken cancel=default(CancellationToken)){
            var points=new List<Point>();
            bool options=false;
            int line=0;
            long chars=0;
            double unit=1e9,ohms=50;
            string mode="MA",row;
            while((row=reader.ReadLine())!=null){
                cancel.ThrowIfCancellationRequested();
                ++line;chars+=row.Length+1;
                if(chars>MaxBytes||row.Length>16384)throw Error(line,"Dosya veya satır boyutu sınırı aşıldı.");
                int comment=row.IndexOf('!');
                if(comment>=0)row=row.Substring(0,comment);
                row=row.Trim();
                if(row.Length==0)continue;
                if(row[0]=='[')throw Error(line,"Bu araç yalnızca Touchstone 1.x tek portlu S11 (.s1p) dosyalarını okur.");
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
                                seenOhms=true;break;
                            default:throw Error(line,"Seçenek satırı desteklenmiyor. S-parametresi ve RI, MA veya DB kullan.");
                        }
                    }
                    options=true;continue;
                }
                if(!options)throw Error(line,"Ölçümlerden önce # seçenek satırı bulunmalı.");
                var fields=row.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                if(fields.Length!=3||!TryNumber(fields[0],out double f)||!TryNumber(fields[1],out double a)||!TryNumber(fields[2],out double b))
                    throw Error(line,"Bir frekans ve iki ölçüm değeri bekleniyor. Ondalık ayırıcı olarak nokta kullan.");
                double hz=f*unit;
                if(f<0||!Finite(hz)||(points.Count>0&&hz<=points[points.Count-1].Hz))
                    throw Error(line,"Frekanslar sıfır veya pozitif olmalı ve kesin artan sırada bulunmalı.");
                double magnitude,db;
                if(mode=="DB"){db=a;magnitude=Math.Pow(10,db/20);}
                else{
                    magnitude=mode=="RI"?Magnitude(a,b):a;
                    if(magnitude<0||!Finite(magnitude))throw Error(line,"Yansıma büyüklüğü geçersiz.");
                    db=magnitude==0?double.NegativeInfinity:20*Math.Log10(magnitude);
                }
                if(!Finite(magnitude)||points.Count>=MaxPoints)throw Error(line,"Ölçüm aralığı veya 100.000 nokta sınırı aşıldı.");
                points.Add(new Point(hz,db,magnitude));
            }
            cancel.ThrowIfCancellationRequested();
            if(points.Count==0)throw new InvalidDataException("Dosyada S11 ölçümü bulunamadı.");
            return new Sweep(ohms,points);
        }
    }
}
