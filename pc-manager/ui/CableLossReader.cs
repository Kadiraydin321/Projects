using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;

namespace PCManager {
    internal static class CableLossReader {
        internal const int MaxPoints=100000;
        const int MaxSize=16*1024*1024;
        internal static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        internal sealed class Point {
            internal readonly int Index;
            internal readonly double Frequency,Loss;
            internal Point(int index,double frequency,double loss){Index=index;Frequency=frequency;Loss=loss;}
            public string Measurement=>Index.ToString(CultureInfo.InvariantCulture);
            public string Mhz=>Format(Frequency);
            public string Db=>double.IsNegativeInfinity(Loss)?"−∞":Format(Loss);
        }
        internal sealed class Result {
            internal readonly Point[] Points;
            internal readonly int Unmatched;
            internal Result(Point[] points,int unmatched){Points=points;Unmatched=unmatched;}
        }
        sealed class Pair {internal double? Frequency,Loss;}
        static string Normalize(string name)=>name.Replace('ı','i').Replace('İ','I');
        static string Format(double value)=>value.ToString("G",Turkish);
        internal static Result Read(string path,CancellationToken token){
            token.ThrowIfCancellationRequested();
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(file.Length>MaxSize)throw new InvalidDataException("Kablo kaybı XML dosyası 16 MB sınırını aşıyor.");
                using(var xml=XmlReader.Create(file, new XmlReaderSettings{
                    DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxSize
                })){
                    try {return Parse(xml,token);}
                    catch(XmlException e){throw new InvalidDataException("XML tamamlanmamış veya geçersiz. Dosyada açılış ve kapanış etiketlerini kontrol et.",e);}
                }
            }
        }
        static Result Parse(XmlReader xml,CancellationToken token){
            token.ThrowIfCancellationRequested();
            if(xml.MoveToContent()!=XmlNodeType.Element||
                !Normalize(xml.LocalName).Equals("Kablo_Kaybi",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("XML kökü <Kablo_Kaybı> olmalı.");
            var points=new Dictionary<int,Pair>();
            using(var body=xml.ReadSubtree()){
                body.Read();body.Read();
                while(!body.EOF){
                    token.ThrowIfCancellationRequested();
                    if(body.Depth!=1||body.NodeType!=XmlNodeType.Element){body.Read();continue;}
                    var name=Normalize(body.LocalName);
                    bool isFrequency=name.StartsWith("Frekans",StringComparison.OrdinalIgnoreCase),
                         isLoss=name.StartsWith("Kayip",StringComparison.OrdinalIgnoreCase);
                    if(!isFrequency&&!isLoss){body.Skip();continue;}
                    string key=name.Substring(isFrequency?7:5);
                    if(!int.TryParse(key,NumberStyles.None,CultureInfo.InvariantCulture,out int index))
                        throw new InvalidDataException("Frekans veya kayıp etiketinin sonunda ölçüm numarası eksik ya da geçersiz.");
                    var value=body.ReadElementContentAsString().Trim();
                    if(!TryNumber(value,out var number)||Math.Abs(number)>1e9||isFrequency&&number<0)
                        throw new InvalidDataException((isFrequency?"Frekans":"Kayıp")+index+" için geçerli bir sayı bulunamadı.");
                    if(!points.TryGetValue(index,out var pair)){
                        if(points.Count>=MaxPoints)throw new InvalidDataException("XML 100.000 ölçüm sınırını aşıyor.");
                        points.Add(index,pair=new Pair());
                    }
                    if(isFrequency?pair.Frequency.HasValue:pair.Loss.HasValue)
                        throw new InvalidDataException((isFrequency?"Frekans":"Kayıp")+index+" etiketi birden fazla kez yazılmış.");
                    if(isFrequency)pair.Frequency=number;else pair.Loss=number;
                }
            }
            while(xml.Read())token.ThrowIfCancellationRequested();
            var data=points.Where(x=>x.Value.Frequency.HasValue&&x.Value.Loss.HasValue)
                .Select(x=>new Point(x.Key,x.Value.Frequency.Value,x.Value.Loss.Value))
                .OrderBy(p=>p.Frequency).ThenBy(p=>p.Index).ToArray();
            if(data.Length==0)throw new InvalidDataException("Aynı numarayı taşıyan Frekans ve Kayıp çifti bulunamadı.");
            return new Result(data,points.Count-data.Length);
        }
        internal static bool TryNumber(string s,out double value)=>
            (double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||
             double.TryParse(s,NumberStyles.Float,Turkish,out value))&&!double.IsNaN(value)&&!double.IsInfinity(value);
        internal static int Bound(Point[] data,double f,bool after=false){
            int lo=0,hi=data.Length;
            while(lo<hi){
                int mid=lo+(hi-lo)/2;double x=data[mid].Frequency;
                if(x<f||after&&x==f)lo=mid+1;else hi=mid;
            }
            return lo;
        }
        internal static int Nearest(Point[] data,double f)=>Nearest(data,f,0,data.Length);
        internal static int Nearest(Point[] data,double f,int first,int end){
            if(first>=end)return -1;
            int at=Bound(data,f);
            if(at<=first)return first;
            if(at>=end)return end-1;
            return f-data[at-1].Frequency<=data[at].Frequency-f?at-1:at;
        }
        internal static string FrequencyLabel(double value,double tickSpacing){
            if(value==0)return "0";
            double magnitude=Math.Floor(Math.Log10(Math.Abs(value)));
            // Keep one significant place beyond the spacing, up to round-trip
            // precision, without lengthening labels on an ordinary GHz sweep.
            double needed=tickSpacing>0?magnitude-Math.Floor(Math.Log10(tickSpacing))+2:6;
            int digits=(int)Math.Max(6,Math.Min(17,needed));
            return value.ToString("G"+digits.ToString(CultureInfo.InvariantCulture),Turkish);
        }

        // A graph click can distinguish stacked XML readings by their dB position.
        // Search only the nearest frequency group; a keyboard MHz search keeps
        // its existing frequency-only semantics.
        internal static int Nearest(Point[] data,double f,double loss){
            int best=Nearest(data,f);
            if(best<0||!Finite(loss))return best;
            double frequency=data[best].Frequency;
            int first=Nearest(data,frequency);
            double distance=double.PositiveInfinity;
            for(int i=first;i<data.Length&&data[i].Frequency==frequency;i++){
                if(!Finite(data[i].Loss))continue;
                double next=Math.Abs(data[i].Loss-loss);
                if(next<distance){best=i;distance=next;}
            }
            return best;
        }
        static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);

        // Keep the first, last and both local finite extrema per screen column.
        // The chart uses a raw-data gap index to avoid connecting across omitted
        // non-finite samples. Letting -∞ compete here would hide a real dip.
        internal static IEnumerable<int> Envelope(Point[] points,int columns)=>Envelope(points,columns,0,points.Length);
        internal static IEnumerable<int> Envelope(Point[] points,int columns,int firstIndex,int endIndex){
            if(firstIndex>=endIndex)yield break;
            columns=Math.Max(1,Math.Min(10000,columns));
            if(endIndex-firstIndex<=columns*4){for(int i=firstIndex;i<endIndex;i++)yield return i;yield break;}
            double start=points[firstIndex].Frequency,span=points[endIndex-1].Frequency-start;
            int at=firstIndex;
            while(at<endIndex){
                int first=-1,last=-1,min=-1,max=-1;
                int Pixel(int index)=>span==0?0:Math.Min(columns-1,(int)((points[index].Frequency-start)/span*columns));
                int pixel=Pixel(at);
                do{
                    int index=at++;
                    if(!Finite(points[index].Loss))continue;
                    if(first<0)first=min=max=index;
                    last=index;
                    if(points[index].Loss<points[min].Loss)min=index;
                    if(points[index].Loss>points[max].Loss)max=index;
                }while(at<endIndex&&Pixel(at)==pixel);
                if(first<0)continue;
                int low=Math.Min(min,max),high=Math.Max(min,max);
                yield return first;
                if(low>first&&low<last)yield return low;
                if(high>low&&high<last)yield return high;
                if(last>first)yield return last;
            }
        }
    }
}
