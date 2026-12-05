using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace PCManager {
    internal static class MeasurementWorkbook {
        internal sealed class Point {
            public double Frequency, PA1, PA2, PulseWidth=double.NaN, PRI=double.NaN;
            public int Row;
        }
        internal enum Setting { Frequency, Amplitude, PulseWidth, PRI }
        internal struct SettingValue {
            internal double? Value;
            internal bool Conflicting;
            internal void Merge(SettingValue other){
                Conflicting|=other.Conflicting;
                if(!other.Value.HasValue)return;
                if(Value.HasValue&&Value.Value!=other.Value.Value)Conflicting=true;
                else Value=other.Value;
            }
        }
        internal sealed class TestSettings {
            readonly SettingValue[] values=new SettingValue[4];
            internal SettingValue this[Setting field]=>values[(int)field];
            internal void Add(Setting field,double value){
                if(!double.IsNaN(value))values[(int)field].Merge(new SettingValue{Value=value});
            }
            internal void Merge(TestSettings other){
                for(int i=0;i<values.Length;i++)values[i].Merge(other.values[i]);
            }
        }
        internal sealed class Group {
            public string Name {get;set;}
            public readonly List<Point> Points=new List<Point>();
            internal readonly Dictionary<double,TestSettings> Applied=new Dictionary<double,TestSettings>();
        }
        internal sealed class Result {
            public string Sheet,PulseWidthLabel,PRILabel;
            public int Skipped;
            internal readonly string[] AppliedUnits=new string[4];
            public readonly List<Group> Groups=new List<Group>();
        }

        const long MaxPart=64L*1024*1024, MaxWorkbook=128L*1024*1024;
        const int MaxPoints=100000;
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");

        internal static Result Read(string path){
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
                if(file.Length>MaxWorkbook)throw new InvalidDataException("Excel dosyası 128 MB sınırını aşıyor.");
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                    var book=Load(zip.GetEntry("xl/workbook.xml"));
                    var relationships=Load(zip.GetEntry("xl/_rels/workbook.xml.rels"));
                    var shared=zip.GetEntry("xl/sharedStrings.xml");
                    var strings=shared==null?Array.Empty<string>():Load(shared).Root.Elements()
                        .Where(e=>e.Name.LocalName=="si").Select(Text).ToArray();
                    foreach(var sheet in book.Descendants().Where(e=>e.Name.LocalName=="sheet")){
                        if((string)sheet.Attribute("state")=="hidden"||(string)sheet.Attribute("state")=="veryHidden")continue;
                        var id=sheet.Attributes().FirstOrDefault(a=>a.Name.LocalName=="id")?.Value;
                        var rel=relationships.Root.Elements().FirstOrDefault(e=>id!=null&&(string)e.Attribute("Id")==id);
                        if(rel==null||(string)rel.Attribute("TargetMode")=="External"||
                            !(((string)rel.Attribute("Type")??"").EndsWith("/worksheet",StringComparison.Ordinal)))continue;
                        if(!Uri.TryCreate(new Uri("https://local.invalid/xl/workbook.xml"),(string)rel.Attribute("Target"),out var uri)
                            ||uri.Host!="local.invalid")continue;
                        var entry=zip.GetEntry(Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')));
                        if(entry==null)continue;
                        var parsed=ReadSheet(entry,strings,(string)sheet.Attribute("name"));
                        if(parsed!=null&&parsed.Groups.Count>0)return parsed;
                    }
                }
            }
            throw new InvalidDataException("F, J, K ve V sütunlarında başlık ve çizilebilir ölçüm bulunan bir sayfa bulunamadı.");
        }

        static XmlReader Open(ZipArchiveEntry entry){
            if(entry==null)throw new InvalidDataException("Geçerli bir .xlsx çalışma kitabı değil.");
            if(entry.Length>MaxPart)throw new InvalidDataException("Excel sayfası veya veri bölümü 64 MB sınırını aşıyor.");
            return XmlReader.Create(entry.Open(),new XmlReaderSettings{
                CloseInput=true,DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxPart
            });
        }
        static XDocument Load(ZipArchiveEntry entry){using(var reader=Open(entry))return XDocument.Load(reader);}
        static string Text(XElement element)=>string.Concat(element.Elements()
            .Where(e=>e.Name.LocalName=="t"||e.Name.LocalName=="r")
            .SelectMany(e=>e.Name.LocalName=="t"?new[]{e}:e.Elements().Where(t=>t.Name.LocalName=="t"))
            .Select(t=>t.Value));
        static string Cell(XElement cell,string[] shared){
            var kind=(string)cell.Attribute("t");
            if(kind=="e"||kind=="b"||kind=="d")return "";
            if(kind=="inlineStr"){
                var s=cell.Elements().FirstOrDefault(e=>e.Name.LocalName=="is");return s==null?"":Text(s);
            }
            var raw=cell.Elements().FirstOrDefault(e=>e.Name.LocalName=="v")?.Value??"";
            if(kind!="s")return raw;
            return int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var i)&&i>=0&&i<shared.Length?shared[i]:"";
        }
        static Result ReadSheet(ZipArchiveEntry entry,string[] strings,string sheet){
            var result=new Result{Sheet=sheet};
            var groups=new Dictionary<string,Group>(StringComparer.OrdinalIgnoreCase);
            int count=0;
            bool hasHeaders=false;
            using(var reader=Open(entry)){
                while(reader.Read()){
                    if(reader.NodeType!=XmlNodeType.Element||reader.LocalName!="row")continue;
                    using(var sub=reader.ReadSubtree()){
                        var row=XElement.Load(sub);
                        if(!int.TryParse((string)row.Attribute("r"),NumberStyles.None,CultureInfo.InvariantCulture,out var index))continue;
                        var data=new string[10];
                        foreach(var cell in row.Elements().Where(e=>e.Name.LocalName=="c")){
                            var col=(string)cell.Attribute("r")??"";
                            var name=col.TrimEnd('0','1','2','3','4','5','6','7','8','9');
                            int pos=name=="F"?0:name=="J"?1:name=="K"?2:name=="V"?3:name=="G"?4:name=="I"?5:name=="B"?6:name=="C"?7:name=="D"?8:name=="E"?9:-1;
                            if(pos>=0)data[pos]=Cell(cell,strings).Trim();
                        }
                        if(index==1){hasHeaders=data.Take(4).All(x=>!string.IsNullOrWhiteSpace(x));if(!hasHeaders)return null;
                            result.PulseWidthLabel=string.IsNullOrWhiteSpace(data[4])?"Pulse Width":data[4];
                            result.PRILabel=string.IsNullOrWhiteSpace(data[5])?"PRI":data[5];
                            for(int i=0;i<4;i++)result.AppliedUnits[i]=UnitFromHeader(data[6+i],i==0?"MHz":"");
                            continue;}
                        if(!hasHeaders)return null;
                        if(data.All(string.IsNullOrWhiteSpace))continue;
                        var a=Measurement(data[1]); var b=Measurement(data[2]); var width=Measurement(data[4]); var pri=Measurement(data[5]);
                        if(!Number(data[0],out var f)||f<=0||f>1000000000||string.IsNullOrWhiteSpace(data[3])){result.Skipped++;continue;}
                        var plotted=!(double.IsNaN(a)&&double.IsNaN(b)&&double.IsNaN(width)&&double.IsNaN(pri));
                        var applied=new[]{Measurement(data[6]),Measurement(data[7]),Measurement(data[8]),Measurement(data[9])};
                        var hasApplied=applied.Any(x=>!double.IsNaN(x));
                        if(!plotted)result.Skipped++;
                        if(!plotted&&!hasApplied)continue;
                        if(++count>MaxPoints)throw new InvalidDataException("Çalışma sayfası 100.000 ölçüm sınırını aşıyor.");
                        if(!groups.TryGetValue(data[3],out var group)){
                            group=new Group{Name=data[3]};groups.Add(group.Name,group);result.Groups.Add(group);
                        }
                        var nominal=Nominal(f);
                        if(hasApplied){
                            if(!group.Applied.TryGetValue(nominal,out var set))group.Applied.Add(nominal,set=new TestSettings());
                            for(int i=0;i<applied.Length;i++)set.Add((Setting)i,applied[i]);
                        }
                        if(plotted)group.Points.Add(new Point{Frequency=nominal,PA1=a,PA2=b,PulseWidth=width,PRI=pri,Row=index});
                    }
                }
            }
            result.Groups.RemoveAll(g=>g.Points.Count==0);
            foreach(var g in result.Groups)g.Points.Sort((a,b)=>a.Frequency==b.Frequency?a.Row.CompareTo(b.Row):a.Frequency.CompareTo(b.Frequency));
            return result;
        }
        internal static TestSettings AppliedAt(IEnumerable<Group> selected,double frequency){
            var combined=new TestSettings();
            foreach(var group in selected)
                if(group.Applied.TryGetValue(frequency,out var set))combined.Merge(set);
            return combined;
        }
        static string UnitFromHeader(string header,string fallback){
            if(string.IsNullOrWhiteSpace(header))return fallback;
            var s=header.Trim();
            char open=s.EndsWith(")",StringComparison.Ordinal)?'(':s.EndsWith("]",StringComparison.Ordinal)?'[':'\0';
            if(open!='\0'){
                var i=s.LastIndexOf(open);
                if(i>=0&&s.Length-i>2){
                    var unit=s.Substring(i+1,s.Length-i-2).Trim();
                    if(unit.Length>0&&unit.Length<=10&&unit.All(c=>char.IsLetterOrDigit(c)||c=='/'||c=='%'||c=='°'))return unit;
                }
            }
            var parts=s.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            var last=parts[parts.Length-1];
            foreach(var unit in new[]{"Hz","kHz","MHz","GHz","dB","dBm","dBW","V","mV","s","ms","µs","μs","us","ns","ps"})
                if(string.Equals(unit,last,StringComparison.Ordinal))return unit;
            return fallback;
        }
        static bool Number(string s,out double value)=>(
            double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||
            double.TryParse(s,NumberStyles.Float,Turkish,out value))&&!double.IsNaN(value)&&!double.IsInfinity(value);
        static double Measurement(string s)=>Number(s,out var x)&&Math.Abs(x)<=1e100?x:double.NaN;
        internal static int LowerFrequency(List<Point> points,double frequency){
            int lo=0,hi=points.Count;
            while(lo<hi){int m=lo+(hi-lo)/2;if(points[m].Frequency<frequency)lo=m+1;else hi=m;}
            return lo;
        }
        internal static List<Point> AtFrequency(List<Point> points,double frequency){
            var first=LowerFrequency(points,frequency);var last=first;
            while(last<points.Count&&points[last].Frequency==frequency)last++;
            return points.GetRange(first,last-first);
        }
        internal static double Nominal(double mhz)=>25*Math.Round(mhz/25,MidpointRounding.AwayFromZero);
        internal static double AxisStep(double extent,int divisions){
            var raw=extent/divisions;
            var scale=Math.Pow(10,Math.Floor(Math.Log10(raw)));
            var f=raw/scale;
            return (f<=1?1:f<=2?2:f<=2.5?2.5:f<=5?5:10)*scale;
        }
        internal static void AxisY(double min,double max,bool amplitude,out double low,out double high,out double step){
            var pad=amplitude?Math.Max(2,Math.Max(Math.Abs(min),Math.Abs(max))*1e-12):
                Math.Max((max-min)*0.08,Math.Max(Math.Abs(min),Math.Abs(max))*0.01);
            if(pad<1e-300)pad=amplitude?2:1;
            step=AxisStep(max-min+2*pad,6);
            low=min-pad;high=max+pad;
        }
    }
}
