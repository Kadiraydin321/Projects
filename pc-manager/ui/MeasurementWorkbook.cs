using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PCManager {
    internal static class MeasurementWorkbook {
        internal sealed class Point {
            public double Frequency, PA1, PA2, PulseWidth=double.NaN, PRI=double.NaN;
            public int Row;
            internal bool HasMeasurement=>!double.IsNaN(PA1)||UsablePa2(PA2)||
                !double.IsNaN(PulseWidth)||!double.IsNaN(PRI);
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
            internal string Area;
            internal int Antenna, AreaOrder;
            internal string AntennaLabel=>Antenna==0?"Anten belirsiz":"AP "+Antenna;
            internal string AreaName=>Area??Name;
            public readonly List<Point> Points=new List<Point>();
            internal readonly Dictionary<double,TestSettings> Applied=new Dictionary<double,TestSettings>();
            int[] pa1Rows,pa2Rows;
            static bool Present(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
            internal void IndexPaChannels(CancellationToken token){
                var one=new List<int>();var two=new List<int>();
                for(int i=0;i<Points.Count;i++){
                    if((i&1023)==0)token.ThrowIfCancellationRequested();
                    var p=Points[i];
                    if(Present(p.PA1))one.Add(i);
                    if(UsablePa2(p.PA2))two.Add(i);
                }
                pa1Rows=one.ToArray();pa2Rows=two.ToArray();
            }
            static bool InSlice(int[] rows,int first,int end){
                int at=Array.BinarySearch(rows,first);
                if(at<0)at=~at;
                return at<rows.Length&&rows[at]<end;
            }
            internal bool HasPa1(int first,int end){
                if(pa1Rows!=null)return InSlice(pa1Rows,first,end);
                for(int i=first;i<end;i++)if(Present(Points[i].PA1))return true;
                return false;
            }
            internal bool HasUsablePa2(int first,int end,CancellationToken token=default(CancellationToken)){
                if(pa2Rows!=null)return InSlice(pa2Rows,first,end);
                for(int i=first;i<end;i++){
                    if((i&1023)==0)token.ThrowIfCancellationRequested();
                    if(UsablePa2(Points[i].PA2))return true;
                }
                return false;
            }
        }
        internal static bool MissingPa2Code(double value)=>value<=-100;
        internal static bool UsablePa2(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value)&&!MissingPa2Code(value);
        internal sealed class Result {
            public string Sheet,PulseWidthLabel,PRILabel;
            public int Skipped;
            internal int UnassignedAntennaRows;
            internal bool HasAntennas;
            internal readonly string[] AppliedUnits=new string[4];
            public readonly List<Group> Groups=new List<Group>();
            internal List<Group> StandardGroups;
            internal List<Group> PlotGroups(bool byAntenna)=>byAntenna?Groups:StandardGroups??Groups;
        }

        const long MiB=1024*1024, MaxMetadata=8*MiB;
        internal static readonly long MaxPart=(Environment.Is64BitProcess?512:256)*MiB;
        internal static readonly long MaxWorkbook=(Environment.Is64BitProcess?512:256)*MiB;
        static readonly long MaxXmlTotal=(Environment.Is64BitProcess?1024:512)*MiB;
        static readonly long MaxStringChars=(Environment.Is64BitProcess?32:12)*MiB;
        static readonly int MaxStrings=Environment.Is64BitProcess?1000000:350000;
        internal static readonly int MaxPoints=Environment.Is64BitProcess?250000:100000;
        const int MaxCellChars=32767,MaxAreas=1024;
        sealed class ReadBudget {
            internal readonly CancellationToken Token;
            long left=MaxXmlTotal;
            internal ReadBudget(CancellationToken token){Token=token;}
            internal void Charge(int count){
                left-=count;
                if(left<0)throw new InvalidDataException("Okunan Excel bölümlerinin toplam boyutu "+(MaxXmlTotal/MiB)+" MiB sınırını aşıyor.");
            }
        }
        sealed class XmlStream : Stream {
            readonly Stream input;
            readonly ReadBudget budget;
            readonly long limit;
            long seen;
            internal XmlStream(Stream input,ReadBudget budget,long limit){this.input=input;this.budget=budget;this.limit=limit;}
            public override int Read(byte[] buffer,int offset,int count){
                budget.Token.ThrowIfCancellationRequested();
                int read=input.Read(buffer,offset,count);seen+=read;budget.Charge(read);
                if(seen>limit)throw new InvalidDataException("Açılan Excel bölümü "+(limit/MiB)+" MiB sınırını aşıyor.");
                return read;
            }
            public override bool CanRead=>true;
            public override bool CanSeek=>false;
            public override bool CanWrite=>false;
            public override long Length=>throw new NotSupportedException();
            public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
            public override void Flush(){}
            public override long Seek(long off,SeekOrigin origin)=>throw new NotSupportedException();
            public override void SetLength(long value)=>throw new NotSupportedException();
            public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
            protected override void Dispose(bool disposing){if(disposing)input.Dispose();base.Dispose(disposing);}
        }
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");

        internal static Result Read(string path,CancellationToken cancellation=default(CancellationToken)){
            cancellation.ThrowIfCancellationRequested();
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
                if(file.Length>MaxWorkbook)throw new InvalidDataException("Excel dosyası "+(MaxWorkbook/MiB)+" MiB sınırını aşıyor.");
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                    var budget=new ReadBudget(cancellation);
                    var book=Load(zip.GetEntry("xl/workbook.xml"),budget);
                    var relationships=Load(zip.GetEntry("xl/_rels/workbook.xml.rels"),budget);
                    var shared=zip.GetEntry("xl/sharedStrings.xml");
                    var buffer=new char[256];
                    var strings=shared==null?Array.Empty<string>():ReadStrings(shared,budget,buffer);
                    foreach(var sheet in book.Descendants().Where(e=>e.Name.LocalName=="sheet")){
                        cancellation.ThrowIfCancellationRequested();
                        if((string)sheet.Attribute("state")=="hidden"||(string)sheet.Attribute("state")=="veryHidden")continue;
                        var id=sheet.Attributes().FirstOrDefault(a=>a.Name.LocalName=="id")?.Value;
                        var rel=relationships.Root.Elements().FirstOrDefault(e=>id!=null&&(string)e.Attribute("Id")==id);
                        if(rel==null||(string)rel.Attribute("TargetMode")=="External"||
                            !(((string)rel.Attribute("Type")??"").EndsWith("/worksheet",StringComparison.Ordinal)))continue;
                        if(!Uri.TryCreate(new Uri("https://local.invalid/xl/workbook.xml"),(string)rel.Attribute("Target"),out var uri)
                            ||uri.Host!="local.invalid")continue;
                        var entry=zip.GetEntry(Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')));
                        if(entry==null)continue;
                        var parsed=ReadSheet(entry,strings,(string)sheet.Attribute("name"),budget,buffer);
                        if(parsed!=null&&parsed.Groups.Count>0)return parsed;
                    }
                }
            }
            throw new InvalidDataException("F, J ve V sütunlarında başlık ve çizilebilir ölçüm bulunan bir sayfa bulunamadı. PA 2 (K) isteğe bağlıdır.");
        }

        static XmlReader Open(ZipArchiveEntry entry,ReadBudget budget,long limit){
            if(entry==null)throw new InvalidDataException("Geçerli bir .xlsx çalışma kitabı değil.");
            if(entry.Length>limit)throw new InvalidDataException("Açılan Excel bölümü "+(limit/MiB)+" MiB sınırını aşıyor.");
            return XmlReader.Create(new XmlStream(entry.Open(),budget,limit),new XmlReaderSettings{
                CloseInput=true,DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=limit
            });
        }
        static XDocument Load(ZipArchiveEntry entry,ReadBudget budget){
            using(var reader=Open(entry,budget,MaxMetadata))return XDocument.Load(reader);
        }
        // Leave reader on the following node; keep only bounded cell text. Numeric
        // cells avoid materializing an XML tree or creating a StringBuilder.
        static string Leaf(XmlReader reader,char[] buffer,int limit){
            if(reader.IsEmptyElement){reader.Read();return "";}
            int depth=reader.Depth;
            string first=null;StringBuilder more=null;
            int length=0;
            reader.Read();
            while(!reader.EOF&&reader.Depth>depth){
                if(reader.NodeType==XmlNodeType.Element)throw new InvalidDataException("Excel hücresi geçersiz XML içeriyor.");
                if(reader.NodeType==XmlNodeType.Text||reader.NodeType==XmlNodeType.CDATA||
                   reader.NodeType==XmlNodeType.Whitespace||reader.NodeType==XmlNodeType.SignificantWhitespace){
                    int n;
                    while((n=reader.ReadValueChunk(buffer,0,buffer.Length))>0){
                        length+=n;
                        if(length>limit)throw new InvalidDataException("Excel hücresi metin sınırını aşıyor.");
                        if(first==null)first=new string(buffer,0,n);
                        else{if(more==null)more=new StringBuilder(first);more.Append(buffer,0,n);}
                    }
                }
                reader.Read();
            }
            if(!reader.EOF)reader.Read();
            return more?.ToString()??first??"";
        }
        // Shared/inline strings may use runs; ignore phonetic text and formatting.
        static string Rich(XmlReader reader,char[] buffer){
            if(reader.IsEmptyElement){reader.Read();return "";}
            int depth=reader.Depth;
            string first=null;StringBuilder more=null;int length=0;
            reader.Read();
            while(!reader.EOF&&reader.Depth>depth){
                if(reader.NodeType!=XmlNodeType.Element){reader.Read();continue;}
                bool direct=reader.Depth==depth+1;
                if(reader.LocalName=="t"&&(direct||reader.Depth==depth+2)){
                    var part=Leaf(reader,buffer,MaxCellChars-length);length+=part.Length;
                    if(first==null)first=part;else{if(more==null)more=new StringBuilder(first);more.Append(part);}
                }else if(direct&&reader.LocalName=="r"&&!reader.IsEmptyElement)reader.Read();
                else reader.Skip();
            }
            if(!reader.EOF)reader.Read();
            return more?.ToString()??first??"";
        }
        static string[] ReadStrings(ZipArchiveEntry entry,ReadBudget budget,char[] buffer){
            var strings=new List<string>();long chars=0;
            using(var reader=Open(entry,budget,MaxPart))while(!reader.EOF){
                if(reader.NodeType==XmlNodeType.Element&&reader.Depth==1&&reader.LocalName=="si"){
                    budget.Token.ThrowIfCancellationRequested();
                    if(strings.Count==MaxStrings)throw new InvalidDataException("Excel ortak metin öğesi sınırını aşıyor.");
                    var item=Rich(reader,buffer);chars+=item.Length;
                    if(chars>MaxStringChars)throw new InvalidDataException("Excel ortak metin belleği sınırını aşıyor.");
                    strings.Add(item);
                }else reader.Read();
            }
            return strings.ToArray();
        }
        static string Cell(XmlReader reader,string[] shared,char[] buffer){
            var kind=reader.GetAttribute("t");
            if(reader.IsEmptyElement||kind=="e"||kind=="b"||kind=="d"){reader.Skip();return "";}
            int depth=reader.Depth;string raw=null;
            reader.Read();
            while(!reader.EOF&&reader.Depth>depth){
                if(reader.NodeType!=XmlNodeType.Element){reader.Read();continue;}
                if(raw==null&&reader.Depth==depth+1){
                    if(kind=="inlineStr"&&reader.LocalName=="is"){raw=Rich(reader,buffer);continue;}
                    if(kind!="inlineStr"&&reader.LocalName=="v"){
                        raw=Leaf(reader,buffer,kind=="str"?MaxCellChars:256);continue;
                    }
                }
                reader.Skip();
            }
            if(!reader.EOF)reader.Read();
            if(kind!="s")return raw??"";
            return int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out var i)&&i>=0&&i<shared.Length?shared[i]:"";
        }
        static int ColumnPosition(string address){
            if(string.IsNullOrEmpty(address)||address.Length>1&&(address[1]<'0'||address[1]>'9'))return -1;
            switch(address[0]){
                case 'F':return 0;case 'J':return 1;case 'K':return 2;case 'V':return 3;
                case 'G':return 4;case 'I':return 5;case 'B':return 6;case 'C':return 7;
                case 'D':return 8;case 'E':return 9;case 'Q':return 10;default:return -1;
            }
        }
        static Result ReadSheet(ZipArchiveEntry entry,string[] strings,string sheet,ReadBudget budget,char[] buffer){
            var result=new Result{Sheet=sheet};
            var groups=new Dictionary<string,Group[]>(StringComparer.OrdinalIgnoreCase);
            int count=0;
            bool hasHeaders=false;
            var data=new string[11];
            var applied=new double[4];
            using(var reader=Open(entry,budget,MaxPart)){
                while(reader.Read()){
                    if(reader.NodeType!=XmlNodeType.Element||reader.LocalName!="row")continue;
                    budget.Token.ThrowIfCancellationRequested();
                    using(var sub=reader.ReadSubtree()){
                        if(!sub.Read()||!int.TryParse(sub.GetAttribute("r"),NumberStyles.None,CultureInfo.InvariantCulture,out var index))continue;
                        Array.Clear(data,0,data.Length);
                        sub.Read();
                        while(!sub.EOF){
                            if(sub.NodeType!=XmlNodeType.Element||sub.Depth!=1||sub.LocalName!="c"){sub.Read();continue;}
                            int pos=ColumnPosition(sub.GetAttribute("r"));
                            if(pos<0){sub.Skip();continue;}
                            data[pos]=Cell(sub,strings,buffer).Trim();
                        }
                        if(index==1){hasHeaders=!string.IsNullOrWhiteSpace(data[0])&&!string.IsNullOrWhiteSpace(data[1])&&!string.IsNullOrWhiteSpace(data[3]);if(!hasHeaders)return null;
                            result.PulseWidthLabel=string.IsNullOrWhiteSpace(data[4])?"Pulse Width":data[4];
                            result.PRILabel=string.IsNullOrWhiteSpace(data[5])?"PRI":data[5];
                            for(int i=0;i<4;i++)result.AppliedUnits[i]=UnitFromHeader(data[6+i],i==0?"MHz":"");
                            continue;}
                        if(!hasHeaders)return null;
                        if(data.All(string.IsNullOrWhiteSpace))continue;
                        var a=Measurement(data[1]); var b=Measurement(data[2]); var width=Measurement(data[4]); var pri=Measurement(data[5]);
                        if(!Number(data[0],out var f)||f<=0||f>1000000000||string.IsNullOrWhiteSpace(data[3])){result.Skipped++;continue;}
                        var plotted=!(double.IsNaN(a)&&!UsablePa2(b)&&double.IsNaN(width)&&double.IsNaN(pri));
                        bool hasApplied=false;
                        for(int i=0;i<applied.Length;i++){applied[i]=Measurement(data[6+i]);hasApplied|=!double.IsNaN(applied[i]);}
                        if(!plotted)result.Skipped++;
                        if(++count>MaxPoints)throw new InvalidDataException("Çalışma sayfası "+MaxPoints.ToString("N0",Turkish)+" ölçüm satırı sınırını aşıyor.");
                        int ap=Number(data[10],out var antenna)&&antenna>=1&&antenna<=6&&antenna==Math.Truncate(antenna)?(int)antenna:0;
                        if(!groups.TryGetValue(data[3],out var antennaGroups)){
                            if(groups.Count>=MaxAreas)throw new InvalidDataException("Çalışma sayfası dinamik alan sınırını aşıyor.");
                            antennaGroups=new Group[7];
                            antennaGroups[0]=new Group{Name=data[3],Area=data[3],AreaOrder=groups.Count};
                            groups.Add(data[3],antennaGroups);
                            result.Groups.Add(antennaGroups[0]);
                        }
                        var group=antennaGroups[ap];
                        if(group==null){
                            var area=antennaGroups[0];
                            group=new Group{Name=area.Name,Area=area.Area,AreaOrder=area.AreaOrder,Antenna=ap};
                            antennaGroups[ap]=group;
                            result.Groups.Add(group);
                        }
                        if(plotted){
                            if(ap>0)result.HasAntennas=true;
                            else result.UnassignedAntennaRows++;
                        }
                        var nominal=Nominal(f);
                        if(hasApplied){
                            if(!group.Applied.TryGetValue(nominal,out var set))group.Applied.Add(nominal,set=new TestSettings());
                            for(int i=0;i<applied.Length;i++)set.Add((Setting)i,applied[i]);
                        }
                        // With a valid frequency and area the row belongs to the repeat sequence,
                        // even if every channel is missing. Never shift the following observations.
                        group.Points.Add(new Point{Frequency=nominal,PA1=a,PA2=b,PulseWidth=width,PRI=pri,Row=index});
                    }
                }
            }
            if(result.HasAntennas){
                var standard=new SortedDictionary<int,Group>();
                foreach(var g in result.Groups){
                    budget.Token.ThrowIfCancellationRequested();
                    if(!standard.TryGetValue(g.AreaOrder,out var merged)){
                        merged=new Group{Name=g.Area,Area=g.Area,AreaOrder=g.AreaOrder};
                        standard.Add(g.AreaOrder,merged);
                    }
                    // Share immutable readings; only the group/list and per-mode
                    // indices are different. Fold settings from every source row.
                    merged.Points.AddRange(g.Points);
                    foreach(var pair in g.Applied){
                        if(!merged.Applied.TryGetValue(pair.Key,out var settings))
                            merged.Applied.Add(pair.Key,settings=new TestSettings());
                        settings.Merge(pair.Value);
                    }
                }
                result.StandardGroups=standard.Values.Where(g=>g.Points.Any(p=>p.HasMeasurement)).ToList();
                foreach(var g in result.StandardGroups)IndexGroup(g);
            }
            result.Groups.RemoveAll(g=>!g.Points.Any(p=>p.HasMeasurement));
            if(result.HasAntennas)result.Groups.Sort((a,b)=>a.AreaOrder!=b.AreaOrder?a.AreaOrder.CompareTo(b.AreaOrder):
                (a.Antenna==0?7:a.Antenna).CompareTo(b.Antenna==0?7:b.Antenna));
            foreach(var g in result.Groups){
                if(result.HasAntennas)g.Name=g.Area+" · "+g.AntennaLabel;
                IndexGroup(g);
            }
            return result;
            void IndexGroup(Group g){
                budget.Token.ThrowIfCancellationRequested();
                g.Points.Sort((a,b)=>a.Frequency==b.Frequency?a.Row.CompareTo(b.Row):a.Frequency.CompareTo(b.Frequency));
                g.IndexPaChannels(budget.Token);
            }
        }
        internal static TestSettings AppliedAt(IEnumerable<Group> selected,double frequency){
            var combined=new TestSettings();
            foreach(var group in selected)
                if(group.Applied.TryGetValue(frequency,out var set))combined.Merge(set);
            return combined;
        }
        internal sealed class FrequencyTrace {
            internal sealed class Block {
                internal double Frequency;
                internal readonly List<double> Raw=new List<double>();
                internal double Minimum=double.PositiveInfinity,Maximum=double.NegativeInfinity;
                double sum;
                internal double Mean=>sum/Raw.Count;
                internal void AddReading(double value){
                    Raw.Add(value);sum+=value;Minimum=Math.Min(Minimum,value);Maximum=Math.Max(Maximum,value);
                }
                // Keep blank cells in the sequence. Otherwise the next measured
                // value could be paired with the preceding repeat by mistake.
                internal readonly List<double> Samples=new List<double>();
                HashSet<int> skipEstimate;
                internal int ExcludedCount=>skipEstimate?.Count??0;
                internal void ExcludeEstimate(int index){if(skipEstimate==null)skipEstimate=new HashSet<int>();skipEstimate.Add(index);}
                internal int SourceRows,EstimatedCount,ExtraCount;
                internal double? Estimate;
                internal int Count(int expected)=>Estimate.HasValue?Math.Max(Samples.Count,expected):Samples.Count;
                internal bool TryValue(int index,int expected,out double value,out bool estimated){
                    estimated=false;
                    if(index<0||index>=Count(expected)){value=0;return false;}
                    if(index<Samples.Count&&!double.IsNaN(Samples[index])){value=Samples[index];return true;}
                    if(Estimate.HasValue&&(skipEstimate==null||!skipEstimate.Contains(index))){value=Estimate.Value;estimated=true;return true;}
                    value=0;return false;
                }
            }
            internal struct Step {
                internal int Repeat;
                internal double LeftFrequency,RightFrequency,StartValue,EndValue;
                internal bool StartEstimated,EndEstimated;
            }
            internal readonly SortedDictionary<double,Block> Blocks=new SortedDictionary<double,Block>();
            internal int Expected {get;private set;}
            internal static FrequencyTrace Build(Group area,Func<Point,double> value,CancellationToken token=default(CancellationToken),bool estimateMissing=true,Func<Point,bool> neverEstimate=null){
                var trace=new FrequencyTrace();int checkedRows=0;
                foreach(var point in area.Points){ // ordered by MHz, then Excel row
                    if((checkedRows++&255)==0)token.ThrowIfCancellationRequested();
                    if(!trace.Blocks.TryGetValue(point.Frequency,out var block))
                        trace.Blocks.Add(point.Frequency,block=new Block{Frequency=point.Frequency});
                    block.SourceRows++;
                    double measured=value(point);
                    if(neverEstimate!=null&&neverEstimate(point))block.ExcludeEstimate(block.Samples.Count);
                    block.Samples.Add(measured);
                    if(!double.IsNaN(measured))block.AddReading(measured);
                }
                var histogram=new Dictionary<int,int>();
                var measuredBlocks=new List<Block>();
                int typicalCount=0;
                foreach(var block in trace.Blocks.Values){
                    token.ThrowIfCancellationRequested();
                    histogram.TryGetValue(block.SourceRows,out int n);histogram[block.SourceRows]=++n;
                    if(n>typicalCount||n==typicalCount&&block.SourceRows<trace.Expected){
                        typicalCount=n;trace.Expected=block.SourceRows;
                    }
                    if(block.Raw.Count>0)measuredBlocks.Add(block);
                }
                if(!estimateMissing)return trace;
                // A frequency with no values can be estimated only when both
                // immediate neighbors on the 25 MHz grid have real measurements.
                for(int i=1;i<measuredBlocks.Count;i++){
                    token.ThrowIfCancellationRequested();
                    var before=measuredBlocks[i-1];var after=measuredBlocks[i];
                    if(after.Frequency-before.Frequency!=50)continue;
                    double gap=before.Frequency+25;
                    if(!trace.Blocks.TryGetValue(gap,out var block))
                        trace.Blocks.Add(gap,block=new Block{Frequency=gap});
                    if(block.ExcludedCount>0)continue;
                    block.Estimate=before.Mean/2+after.Mean/2;
                    block.EstimatedCount=Math.Max(trace.Expected,block.SourceRows);
                }
                foreach(var block in trace.Blocks.Values){
                    token.ThrowIfCancellationRequested();
                    if(block.Raw.Count==0)continue;
                    block.ExtraCount=Math.Max(0,block.Raw.Count-trace.Expected);
                    int missing=Math.Max(trace.Expected,block.SourceRows)-block.Raw.Count-block.ExcludedCount;
                    if(missing<=0)continue;
                    block.Estimate=block.Mean;
                    block.EstimatedCount=missing;
                }
                return trace;
            }
            internal IEnumerable<Step> Steps(CancellationToken token=default(CancellationToken)){
                Block left=null;
                foreach(var right in Blocks.Values){
                    token.ThrowIfCancellationRequested();
                    if(left!=null){
                        int count=Math.Min(left.Count(Expected),right.Count(Expected));
                        int realSlots=Math.Max(left.Samples.Count,right.Samples.Count);
                        for(int i=0;i<count;i++){
                            if((i&255)==0)token.ThrowIfCancellationRequested();
                            if(left.TryValue(i,Expected,out var a,out var aEstimated)&&right.TryValue(i,Expected,out var b,out var bEstimated)){
                                yield return new Step{Repeat=i+1,LeftFrequency=left.Frequency,RightFrequency=right.Frequency,
                                    StartValue=a,EndValue=b,StartEstimated=aEstimated,EndEstimated=bEstimated};
                            }
                            // Beyond both Excel row counts, any additional estimated
                            // paths coincide exactly. Render that geometry once.
                            if(i>=realSlots)break;
                        }
                    }
                    left=right;
                }
            }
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
        internal static void FrequencyRange(List<Point> points,double frequency,out int first,out int end){
            first=LowerFrequency(points,frequency);
            int lo=first,hi=points.Count;
            while(lo<hi){int m=lo+(hi-lo)/2;if(points[m].Frequency<=frequency)lo=m+1;else hi=m;}
            end=lo;
        }
        internal static List<Point> AtFrequency(List<Point> points,double frequency){
            FrequencyRange(points,frequency,out int first,out int end);
            return points.GetRange(first,end-first);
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
