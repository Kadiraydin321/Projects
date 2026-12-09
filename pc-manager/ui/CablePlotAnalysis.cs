using System;
using System.IO;
using System.Text;
using System.Threading;

namespace PCManager {
    static class CablePlotAnalysis {
        internal static (int MinIndex,int MaxIndex,int FiniteCount,double Mean,double Spread) Summarize(CableLossReader.Point[] points){
            int min=-1,max=-1,count=0;
            double sum=0;
            for(int i=0;i<points.Length;i++){
                double value=points[i].Loss;
                if(double.IsNaN(value)||double.IsInfinity(value))continue;
                if(min<0||value<points[min].Loss)min=i;
                if(max<0||value>points[max].Loss)max=i;
                sum+=value;count++;
            }
            return (min,max,count,count==0?double.NaN:sum/count,count==0?double.NaN:points[max].Loss-points[min].Loss);
        }

        internal static void SaveCsv(string path,CableLossReader.Point[] points,string column,bool replace,CancellationToken token){
            path=Path.GetFullPath(path);
            if(!string.Equals(Path.GetExtension(path),".csv",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("CSV uzantılı bir hedef seç.");
            if(points.Length==0)throw new ArgumentException("Seçili aralıkta dışa aktarılacak nokta yok.");
            switch(column){
                case "S11 (dB)":case "S21 (dB)":case "S12 (dB)":break;
                default:column="Kayıp (dB)";break;
            }
            var tr=CableLossReader.Turkish;
            string temp=Path.Combine(Path.GetDirectoryName(path),".pcm-kayip-"+Guid.NewGuid().ToString("N")+".tmp");
            token.ThrowIfCancellationRequested();
            try{
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(file,new UTF8Encoding(true))){
                    writer.WriteLine("Ölçüm;Frekans (MHz);"+column);
                    for(int i=0;i<points.Length;i++){
                        if((i&255)==0)token.ThrowIfCancellationRequested();
                        var p=points[i];
                        string value=double.IsNegativeInfinity(p.Loss)?"−∞":double.IsPositiveInfinity(p.Loss)?"∞":
                            double.IsNaN(p.Loss)?"":p.Loss.ToString("G17",tr);
                        writer.WriteLine(p.Measurement+";"+p.Frequency.ToString("G17",tr)+";"+value);
                    }
                }
                token.ThrowIfCancellationRequested();
                if(replace)File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{
                try{File.Delete(temp);}catch(Exception ex) when(CableLossArchive.StorageError(ex)){}
            }
        }
    }
}
