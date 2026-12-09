using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace PCManager {
    // Text-table PRN subset. Magnitude inputs are dB, phase inputs are degrees.
    // Column order in the mapping and written Touchstone: F, S11, S21, S12, S22,
    // then the corresponding optional phase source indices (-1 means absent).
    internal static class PrnTouchstone {
        internal const int MaxBytes=16*1024*1024, MaxRows=100000;
        const int MaxLine=16384,MaxColumns=256;
        static readonly string[] Channels={"S11","S21","S12","S22"};
        static readonly string[] UnitNames={"Hz","kHz","MHz","GHz"};
        internal sealed class Header {
            internal readonly string[] Names;
            internal readonly int[] Columns;
            internal readonly string FrequencyUnit;
            internal readonly int SkipLines;
            internal readonly bool HasHeader;
            internal Header(string[] names,int[] columns,string unit,int skipLines,bool hasHeader){
                Names=names;Columns=columns;FrequencyUnit=unit;SkipLines=skipLines;HasHeader=hasHeader;
            }
        }
        internal struct Row {
            internal readonly double Mhz;
            readonly double d11,d21,d12,d22,p11,p21,p12,p22;
            internal Row(double mhz,double d11,double d21,double d12,double d22,double p11,double p21,double p12,double p22){
                Mhz=mhz;this.d11=d11;this.d21=d21;this.d12=d12;this.d22=d22;
                this.p11=p11;this.p21=p21;this.p12=p12;this.p22=p22;
            }
            internal double Db(int parameter){
                switch(parameter){
                    case 0:return d11;case 1:return d21;case 2:return d12;case 3:return d22;
                    default:throw new ArgumentOutOfRangeException(nameof(parameter));
                }
            }
            internal double Phase(int parameter){
                switch(parameter){
                    case 0:return p11;case 1:return p21;case 2:return p12;case 3:return p22;
                    default:throw new ArgumentOutOfRangeException(nameof(parameter));
                }
            }
        }

        internal static Header Inspect(string path,char delimiter='\t',int skipLines=0,CancellationToken ct=default){
            ValidateFormat(delimiter,skipLines);
            using(var reader=Open(path)){
                string line;int lineNumber=0;
                while((line=reader.ReadLine())!=null){
                    ++lineNumber;ct.ThrowIfCancellationRequested();
                    if(lineNumber<=skipLines||Ignored(line,delimiter,lineNumber))continue;
                    var names=Fields(line,delimiter,lineNumber);
                    // Keysight active-trace PRN labels the first line, then names a
                    // frequency column and a generic dB column. This identifies
                    // only the declared trace; the other magnitudes remain unmapped.
                    if(delimiter==','&&names.Length>=1&&Array.TrueForAll(names,i=>i==names[0]||i.Length==0)){
                        int active=Array.FindIndex(Channels,ch=>Canonical(names[0])==ch+"LOGMAG");
                        if(active>=0){
                            string second;
                            int row=lineNumber;
                            while((second=reader.ReadLine())!=null){
                                row++;ct.ThrowIfCancellationRequested();
                                if(Ignored(second,delimiter,row))continue;
                                var headings=Fields(second,delimiter,row);
                                if(headings.Length>=2&&Role(headings[0],out _)==0&&Canonical(headings[1])=="DB"){
                                    headings[1]=Channels[active]+" (dB)";
                                    names=headings;lineNumber=row;
                                }
                                break;
                            }
                        }
                    }
                    var columns=new int[9];
                    for(int i=0;i<columns.Length;i++)columns[i]=-1;
                    string unit=null;
                    bool numeric=false,known=false;
                    for(int i=0;i<names.Length;i++){
                        numeric|=TryNumber(names[i],out _);
                        int use=Role(names[i],out var namedUnit);
                        if(use<0)continue;
                        known=true;
                        if(columns[use]==-1){columns[use]=i;if(use==0)unit=namedUnit;}
                        else{columns[use]=-2;if(use==0)unit=null;}
                    }
                    bool hasHeader=known||!numeric;
                    if(!hasHeader)
                        for(int i=0;i<names.Length;i++)names[i]="Sütun "+(i+1).ToString(CultureInfo.InvariantCulture);
                    for(int i=0;i<columns.Length;i++)if(columns[i]==-2)columns[i]=-1;
                    return new Header(names,columns,unit,hasHeader?lineNumber:lineNumber-1,hasHeader);
                }
            }
            throw new InvalidDataException("PRN dosyasında tablo bulunamadı.");
        }
        internal static IReadOnlyList<Row> Read(string path,int[] columns,string frequencyUnit,char delimiter='\t',
            int skipLines=1,CancellationToken ct=default){
            return ReadMapped(path,columns,frequencyUnit,delimiter,skipLines,false,ct);
        }
        internal sealed class Plot {
            internal readonly TouchstoneReader.Sweep Sweep;
            internal readonly TouchstoneReader.Parameter[] Parameters;
            readonly bool[] hasPhase;
            internal Plot(TouchstoneReader.Sweep sweep,TouchstoneReader.Parameter[] parameters,bool[] phases){
                Sweep=sweep;Parameters=parameters;hasPhase=phases;
            }
            internal bool HasPhase(TouchstoneReader.Parameter parameter)=>hasPhase[(int)parameter];
        }
        internal static Plot ReadPlot(string path,int[] columns,string frequencyUnit,char delimiter,int skipLines,CancellationToken ct=default){
            var rows=ReadMapped(path,columns,frequencyUnit,delimiter,skipLines,true,ct);
            var points=new List<TouchstoneReader.Point>(rows.Count);
            var parameters=new List<TouchstoneReader.Parameter>(4);var phases=new bool[4];
            for(int i=0;i<4;i++)if(columns[i+1]>=0){parameters.Add((TouchstoneReader.Parameter)i);phases[i]=columns[i+5]>=0;}
            foreach(var row in rows){
                ct.ThrowIfCancellationRequested();
                TouchstoneReader.Value Value(int i)=>new TouchstoneReader.Value(row.Db(i),row.Phase(i));
                points.Add(new TouchstoneReader.Point(row.Mhz*1e6,Value(0),Value(1),Value(2),Value(3)));
            }
            // PRN does not report reference impedance. The graph only uses the selected measured traces.
            return new Plot(new TouchstoneReader.Sweep(double.NaN,double.NaN,2,0,points),parameters.ToArray(),phases);
        }
        static IReadOnlyList<Row> ReadMapped(string path,int[] columns,string frequencyUnit,char delimiter,int skipLines,bool plot,CancellationToken ct){
            ValidateFormat(delimiter,skipLines);
            var mapping=ValidateMapping(columns,plot);
            double scale=MhzScale(frequencyUnit);
            var result=new List<Row>();
            using(var reader=Open(path)){
                string line;int lineNumber=0;
                while((line=reader.ReadLine())!=null){
                    ++lineNumber;ct.ThrowIfCancellationRequested();
                    if(lineNumber<=skipLines||Ignored(line,delimiter,lineNumber))continue;
                    if(result.Count>=MaxRows)throw new InvalidDataException("PRN en fazla 100.000 ölçüm satırı içerebilir.");
                    var fields=Fields(line,delimiter,lineNumber);
                    var mhz=Cell(fields,mapping[0],lineNumber,"Frekans")*scale;
                    if(!Finite(mhz)||mhz<=0||!Finite(mhz*1e6))throw LineError(lineNumber,"Frekans pozitif ve sonlu olmalı.");
                    double Magnitude(int i)=>mapping[i+1]<0?double.NaN:Cell(fields,mapping[i+1],lineNumber,Channels[i]+" (dB)");
                    double Phase(int i)=>plot&&mapping[i+5]<0?double.NaN:PhaseCell(fields,mapping[i+5],lineNumber,Channels[i]);
                    result.Add(new Row(mhz,Magnitude(0),Magnitude(1),Magnitude(2),Magnitude(3),Phase(0),Phase(1),Phase(2),Phase(3)));
                }
            }
            if(result.Count==0)throw new InvalidDataException("PRN dosyasında ölçüm satırı bulunamadı.");
            result.Sort((a,b)=>a.Mhz.CompareTo(b.Mhz));
            double priorHz=0;
            for(int i=0;i<result.Count;i++){
                var hz=result[i].Mhz*1e6;
                if(hz<=priorHz)throw new InvalidDataException("Aynı frekans birden fazla kez geçiyor; tek bir ölçüm taraması seç.");
                priorHz=hz;
            }
            ct.ThrowIfCancellationRequested();
            return result.AsReadOnly();
        }

        internal static void Write(string path,IReadOnlyList<Row> rows,bool overwrite,CancellationToken ct=default){
            if(rows==null||rows.Count==0||rows.Count>MaxRows)
                throw new InvalidDataException("Geçerli bir tarama olmadan .s2p kaydedilemez.");
            string target=Path.GetFullPath(path);
            if(!string.Equals(Path.GetExtension(target),".s2p",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Dosya uzantısı .s2p olmalı.",nameof(path));
            ct.ThrowIfCancellationRequested();
            string temp=Path.Combine(Path.GetDirectoryName(target),".pc-manager-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false))){
                    writer.NewLine="\n";
                    writer.WriteLine("# MHz S DB R 50");
                    double priorHz=0;
                    for(int i=0;i<rows.Count;i++){
                        ct.ThrowIfCancellationRequested();
                        var row=rows[i];
                        var hz=row.Mhz*1e6;
                        if(!Finite(hz)||hz<=priorHz)throw new InvalidDataException("Frekanslar pozitif, sonlu ve artan olmalı.");
                        priorHz=hz;
                        writer.Write(Number(row.Mhz));
                        for(int j=0;j<4;j++){
                            var db=row.Db(j);var phase=row.Phase(j);
                            if(!Finite(db)||!Finite(phase))throw new InvalidDataException("Genlik ve faz değerleri sonlu olmalı.");
                            writer.Write(' ');writer.Write(Number(db));writer.Write(' ');writer.Write(Number(phase));
                        }
                        writer.WriteLine();
                        if((i&255)==0&&stream.Position>MaxBytes)
                            throw new InvalidDataException("Oluşan .s2p dosyası 16 MB sınırını aşıyor.");
                    }
                    writer.Flush();
                    if(stream.Position>MaxBytes)throw new InvalidDataException("Oluşan .s2p dosyası 16 MB sınırını aşıyor.");
                }
                ct.ThrowIfCancellationRequested();
                if(overwrite)File.Replace(temp,target,null);
                else File.Move(temp,target);
            }finally{
                try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        static StreamReader Open(string path){
            var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length>MaxBytes){stream.Dispose();throw new InvalidDataException("PRN dosyası 16 MB sınırını aşıyor.");}
            try{return new StreamReader(stream,new UTF8Encoding(false,true),true);}
            catch{stream.Dispose();throw;}
        }
        static bool Ignored(string line,char delimiter,int number){
            if(line.Length>MaxLine)throw LineError(number,"Satır çok uzun.");
            var s=line.Trim();
            return s.Length==0||s[0]=='!'||s[0]=='#'||(delimiter!=';'&&s[0]==';')||s.StartsWith("//",StringComparison.Ordinal);
        }
        static void ValidateFormat(char delimiter,int skipLines){
            if(delimiter!='\t'&&delimiter!=','&&delimiter!=';'&&delimiter!=' ')
                throw new ArgumentException("Ayırıcı olarak sekme, virgül, noktalı virgül veya boşluk seç.");
            if(skipLines<0||skipLines>MaxRows)throw new ArgumentOutOfRangeException(nameof(skipLines),"Atlanacak satır sayısı geçersiz.");
        }
        static int[] ValidateMapping(int[] columns,bool plot){
            if(columns==null||columns.Length!=9)throw new ArgumentException("Frekans ile dört S parametresinin sütununu seç.");
            var copy=(int[])columns.Clone();var used=new HashSet<int>();
            for(int i=0;i<copy.Length;i++){
                int c=copy[i];
                if(c==-1&&(i>=5||plot&&i>=1))continue;
                if(plot&&i>=5&&copy[i-4]<0)throw new ArgumentException("Faz seçilen parametrenin genlik sütunu da gerekli.");
                if(c<0||c>=MaxColumns)
                    throw new ArgumentException(i<5?"Frekans ile S11, S21, S12 ve S22 genlik sütunlarının tümü gerekli.":"Faz sütunu geçersiz.");
                if(!used.Add(c))throw new ArgumentException("Her ölçüm alanı için farklı bir sütun seç.");
            }
            if(plot&&Array.TrueForAll(new[]{copy[1],copy[2],copy[3],copy[4]},i=>i<0))
                throw new ArgumentException("Grafik için en az bir ölçülmüş genlik sütunu seç.");
            return copy;
        }
        static string[] Fields(string line,char delimiter,int number){
            string[] fields;
            if(delimiter==' ')fields=line.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            else if(line.IndexOf('"')<0)fields=line.Split(delimiter);
            else{
                var list=new List<string>();var cell=new StringBuilder();
                bool quoted=false,quotedEnd=false;
                for(int i=0;i<line.Length;i++){
                    char c=line[i];
                    if(quoted){
                        if(c!='"'){cell.Append(c);continue;}
                        if(i+1<line.Length&&line[i+1]=='"'){cell.Append('"');i++;continue;}
                        quoted=false;quotedEnd=true;continue;
                    }
                    if(c==delimiter){list.Add(cell.ToString());cell.Clear();quotedEnd=false;continue;}
                    if(quotedEnd){
                        if(char.IsWhiteSpace(c))continue;
                        throw LineError(number,"Tırnaktan sonra sütun ayırıcı bekleniyor.");
                    }
                    if(c=='"'){
                        if(cell.ToString().Trim().Length!=0)throw LineError(number,"Hücre içinde beklenmeyen tırnak.");
                        cell.Clear();quoted=true;continue;
                    }
                    cell.Append(c);
                }
                if(quoted)throw LineError(number,"Hücrenin kapanış tırnağı eksik.");
                list.Add(cell.ToString());fields=list.ToArray();
            }
            if(fields.Length>MaxColumns)throw LineError(number,"En fazla 256 sütun okunabilir.");
            for(int i=0;i<fields.Length;i++)fields[i]=fields[i].Trim();
            return fields;
        }
        static string Canonical(string label){
            var key=new StringBuilder();
            foreach(char c in label.Replace('ı','i').Normalize(NormalizationForm.FormD)){
                if(char.IsLetterOrDigit(c))key.Append(char.ToUpperInvariant(c));
                else if(c=='°')key.Append("DEG");
            }
            return key.ToString();
        }
        static int Role(string label,out string frequencyUnit){
            frequencyUnit=null;
            string n=Canonical(label);
            foreach(string stem in new[]{"F","FREQ","FREQUENCY","FREKANS"}){
                if(n==stem)return 0;
                foreach(var unit in UnitNames)if(n==stem+unit.ToUpperInvariant()){frequencyUnit=unit;return 0;}
            }
            for(int i=0;i<Channels.Length;i++){
                var ch=Channels[i];
                if(n==ch||n==ch+"DB"||n=="DB"+ch||n==ch+"MAGDB"||n==ch+"GENLIKDB"||
                    n=="MAGDB"+ch||n=="GENLIKDB"+ch||n==ch+"MAGNITUDEDB"||n=="MAGNITUDEDB"+ch)
                    return i+1;
                foreach(string phase in new[]{"PHASE","ANGLE","FAZ","DEG","PHASEDEG","ANGLEDEG","FAZDEG"})
                    if(n==ch+phase||n==phase+ch)return i+5;
            }
            return -1;
        }
        static double MhzScale(string unit){
            switch((unit??"").Trim().ToUpperInvariant()){
                case "HZ":return 1e-6;case "KHZ":return 1e-3;case "MHZ":return 1;case "GHZ":return 1e3;
                default:throw new ArgumentException("Frekans birimi seçilmeli (Hz, kHz, MHz veya GHz).");
            }
        }
        static double PhaseCell(string[] fields,int index,int line,string parameter)=>
            index==-1?0:Cell(fields,index,line,parameter+" fazı (°)");
        static double Cell(string[] fields,int index,int line,string label){
            if(index>=fields.Length||!TryNumber(fields[index],out var value))
                throw LineError(line,label+" değeri eksik veya geçersiz.");
            return value;
        }
        static bool TryNumber(string input,out double result){
            // With a comma delimiter a comma can survive Fields only inside
            // a quoted cell. Accept those decimal commas as well.
            if(input.IndexOf(',')>=0&&input.IndexOf('.')<0)input=input.Replace(',','.');
            return double.TryParse(input,NumberStyles.Float,CultureInfo.InvariantCulture,out result)&&Finite(result);
        }
        static bool Finite(double x)=>!double.IsNaN(x)&&!double.IsInfinity(x);
        static string Number(double n)=>n==0?"0":n.ToString("G17",CultureInfo.InvariantCulture);
        static InvalidDataException LineError(int line,string message)=>
            new InvalidDataException("PRN satır "+line.ToString(CultureInfo.InvariantCulture)+": "+message);
    }
}
