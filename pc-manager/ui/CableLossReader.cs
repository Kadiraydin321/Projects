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
        internal static int Nearest(Point[] data,double f){
            if(data.Length==0)return -1;
            int lo=0,hi=data.Length;
            while(lo<hi){int mid=lo+(hi-lo)/2;if(data[mid].Frequency<f)lo=mid+1;else hi=mid;}
            if(lo==0)return 0;
            if(lo==data.Length)return lo-1;
            return f-data[lo-1].Frequency<=data[lo].Frequency-f?lo-1:lo;
        }
        // Keep first, last and both local extrema per screen column.
        internal static IEnumerable<int> Envelope(Point[] points,int columns){
            if(points.Length==0)yield break;
            columns=Math.Max(1,Math.Min(10000,columns));
            if(points.Length<=columns*4){for(int i=0;i<points.Length;i++)yield return i;yield break;}
            double start=points[0].Frequency,span=points[points.Length-1].Frequency-start;
            int at=0;
            while(at<points.Length){
                int first=at,min=at,max=at;
                int Pixel(int index)=>span==0?0:Math.Min(columns-1,(int)((points[index].Frequency-start)/span*columns));
                int pixel=Pixel(at++);
                while(at<points.Length&&Pixel(at)==pixel){
                    if(points[at].Loss<points[min].Loss)min=at;
                    if(points[at].Loss>points[max].Loss)max=at;
                    at++;
                }
                int low=Math.Min(min,max),high=Math.Max(min,max),last=at-1;
                yield return first;
                if(low>first&&low<last)yield return low;
                if(high>low&&high<last)yield return high;
                if(last>first)yield return last;
            }
        }
    }
}
