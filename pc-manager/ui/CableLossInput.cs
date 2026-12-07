using System;
using System.IO;
using System.Threading;

namespace PCManager {
    internal static class CableLossInput {
        internal sealed class Series {
            internal readonly CableLossReader.Point[] Points;
            internal readonly string Heading,Column,Detail;
            internal readonly int Unmatched,NonFinite;
            internal Series(CableLossReader.Point[] points,int unmatched,int nonFinite,string heading,string column,string detail){
                Points=points;Unmatched=unmatched;NonFinite=nonFinite;Heading=heading;Column=column;Detail=detail;
            }
        }
        internal sealed class Data {
            internal readonly Series First,Reverse;
            internal Data(Series first,Series reverse=null){First=first;Reverse=reverse;}
        }
        internal static Data Read(string path,CancellationToken token){
            token.ThrowIfCancellationRequested();
            var extension=Path.GetExtension(path);
            if(string.Equals(extension,".xml",StringComparison.OrdinalIgnoreCase)){
                var xml=CableLossReader.Read(path,token);
                return new Data(new Series(xml.Points,xml.Unmatched,0,"Kablo kaybı (dB)","Kayıp (dB)","XML · Kayıp"));
            }
            if(!string.Equals(extension,".s1p",StringComparison.OrdinalIgnoreCase)&&
                !string.Equals(extension,".s2p",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Bir .xml, .s1p veya .s2p dosyası seç.");
            var sweep=TouchstoneReader.Read(path,token);
            if(sweep.Ports==1)return new Data(Project(sweep,TouchstoneReader.Parameter.S11,token));
            return new Data(Project(sweep,TouchstoneReader.Parameter.S21,token),Project(sweep,TouchstoneReader.Parameter.S12,token));
        }
        static Series Project(TouchstoneReader.Sweep sweep,TouchstoneReader.Parameter parameter,CancellationToken token){
            var data=new CableLossReader.Point[sweep.Points.Count];
            int missing=0;
            for(int i=0;i<data.Length;i++){
                if((i&1023)==0)token.ThrowIfCancellationRequested();
                var point=sweep.Points[i];double db=point.At(parameter).Db;
                if(point.Hz>1e15||!double.IsInfinity(db)&&Math.Abs(db)>1e9)
                    throw new InvalidDataException("Bir ölçüm grafik aralığının dışında.");
                if(double.IsInfinity(db)||double.IsNaN(db))missing++;
                data[i]=new CableLossReader.Point(i+1,point.Hz/1000000.0,db);
            }
            bool reflected=parameter==TouchstoneReader.Parameter.S11;
            var kind=reflected?"Yansıma":"İletim";
            var detail=reflected?"S11 yansıması · İletim kaybı ölçümü değil":
                parameter+" iletimi · Negatif değer kayıp, pozitif değer kazanç";
            return new Series(data,0,missing,parameter+" · "+kind+" (dB)",parameter+" (dB)",detail);
        }
    }
}
