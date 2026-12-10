using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PCManager;

static class Program {
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    static void Put(ZipArchive z,string name,string xml){
        using(var writer=new StreamWriter(z.CreateEntry(name).Open(),new UTF8Encoding(false)))writer.Write(xml);
    }
    static string Row(int i,string f,string a,string b,string v,string width="",string pri="",string applied="")=>string.Format(CultureInfo.InvariantCulture,
        "<row r='{0}'>{7}<c r='AA{0}' t='inlineStr'><is><t>ignored</t></is></c><c r='F{0}'><v>{1}</v></c><c r='FA{0}'><v>9000</v></c><c r='H{0}'/><c r='G{0}'><v>{5}</v></c><c r='I{0}'><v>{6}</v></c><c r='J{0}'><v>{2}</v></c><c r='K{0}'><v>{3}</v></c><c r='V{0}' t='s'><v>{4}</v></c></row>",i,f,a,b,v,width,pri,applied);
    static string Applied(int i,string f,string a,string w,string r)=>string.Format(CultureInfo.InvariantCulture,
        "<c r='B{0}'><v>{1}</v></c><c r='C{0}'><v>{2}</v></c><c r='D{0}'><v>{3}</v></c><c r='E{0}'><v>{4}</v></c>",i,f,a,w,r);
    static void LargeSweep(){
        // Approximate the user's 121 frequencies x 120 readings and a larger sheet.
        foreach(int repeats in new[]{120,800}){
            var group=new MeasurementWorkbook.Group{Name="Örnek"};
            for(int k=0;k<121;k++)for(int r=0;r<repeats;r++)group.Points.Add(new MeasurementWorkbook.Point{
                Frequency=1000+25*k,PA1=-20+Math.Sin(k*.1)+r*.001,PA2=-21+Math.Sin(k*.13)+r*.002,Row=group.Points.Count+2
            });
            var channels=new[]{new MeasurementPlotData.Request(group,0,MeasurementPlotData.Channel.PA1),
                               new MeasurementPlotData.Request(group,0,MeasurementPlotData.Channel.PA2)};
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var t=System.Threading.CancellationToken.None;
            var frame=MeasurementPlotData.Prepare(channels,true,null,t);
            var cold=watch.Elapsed.TotalMilliseconds;
            Check(frame.Series.All(s=>s.Sweep.Tracks.Length==repeats&&s.Sweep.Tracks.All(a=>a.Length==120)),
                "large sweep preserves every PA1 and PA2 segment");
            const int runs=30;
            watch.Restart();
            for(int i=0;i<runs;i++)foreach(var c in channels){
                // v0.7.24's redraw regenerated all steps and grouped them by repeat.
                var old=MeasurementWorkbook.FrequencyTrace.Build(group,c.Read);
                var oldTracks=old.Steps().GroupBy(step=>step.Repeat).ToArray();
                Check(oldTracks.Length==repeats,"reference sweep track count");
            }
            var legacy=watch.Elapsed.TotalMilliseconds/runs;
            watch.Restart();
            for(int i=0;i<runs;i++)Check(ReferenceEquals(frame.Series[1].Sweep,
                MeasurementPlotData.Prepare(channels,true,null,t).Series[1].Sweep),"large sweep uses cached traces");
            var warm=watch.Elapsed.TotalMilliseconds/runs;
            Console.WriteLine("{0} rows (2 PA series): fresh old data planning {1:F2} ms, new initial {2:F2} ms, new cached filter {3:F2} ms; excludes WPF rendering.",
                group.Points.Count,legacy,cold,warm);
        }
    }
    static void LargeWorkbook(){
        const long mib=1024*1024;
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xlsx");
        int rows=Environment.Is64BitProcess?165000:90000;
        const string header="<row r='1'><c r='F1' t='str'><v>MHz</v></c><c r='J1' t='str'><v>PA1</v></c><c r='K1' t='str'><v>PA2</v></c><c r='V1' t='str'><v>Alan</v></c></row>";
        string ignored=new string('p',1700);
        const string sheet="xl/worksheets/a.xml";
        try{
            using(var z=ZipFile.Open(path,ZipArchiveMode.Create)){
                Put(z,"xl/workbook.xml","<workbook xmlns:r='urn:r'><sheet name='Büyük ölçüm' r:id='r1'/></workbook>");
                Put(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Type='urn:x/worksheet' Target='worksheets/a.xml'/></Relationships>");
                Put(z,"xl/sharedStrings.xml","<sst><si><r><rPr><b/></rPr><t>Dinamik </t></r><rPh><t>ignored</t></rPh><r><t>Alan</t></r></si></sst>");
                using(var writer=new StreamWriter(z.CreateEntry(sheet,CompressionLevel.Fastest).Open(),new UTF8Encoding(false))){
                    writer.Write("<worksheet><sheetData>");writer.Write(header);
                    for(int j=0;j<rows;j++){
                        int index=j+2;int frequency=1000+j/500*25;
                        writer.Write(FormattableString.Invariant($"<row r='{index}'><c r='AA{index}' t='inlineStr'><is><t>"));
                        writer.Write(ignored);
                        writer.Write(FormattableString.Invariant($"</t></is></c><c r='F{index}'><v>{frequency}</v></c><c r='J{index}'><f>-19-1</f><v>-20</v></c><c r='K{index}'><v>-21</v></c><c r='V{index}' t='s'><v>0</v></c></row>"));
                    }
                    writer.Write("</sheetData></worksheet>");
                }
            }
            long expanded;
            using(var z=ZipFile.OpenRead(path))expanded=z.GetEntry(sheet).Length;
            Check(expanded>128*mib,"fixture genuinely exceeds the old uncompressed limit");
            var sw=System.Diagnostics.Stopwatch.StartNew();
            var workbook=MeasurementWorkbook.Read(path);
            var area=workbook.Groups.Single();
            Check(area.Name=="Dinamik Alan"&&area.Points.Count==rows&&area.Points[rows-1].Row==rows+1&&
                area.Points[0].PA1==-20&&area.Points[rows-1].PA2==-21,"large workbook values retained through end-of-file; formula cached value and rich text");
            Console.WriteLine("Large XLSX: {0:N0} rows, {1:F1} MiB expanded, {2:F2}s import.",rows,expanded/(double)mib,sw.Elapsed.TotalSeconds);
            var frame=MeasurementPlotData.Prepare(new[]{new MeasurementPlotData.Request(area,0,MeasurementPlotData.Channel.PA1)},true,null,default);
            var series=frame.Series.Single();
            Check(series.Sweep.Tracks.Length==500&&series.Sweep.Tracks.All(t=>t.Length==rows/500-1),"large workbook keeps every PA repeat");
            var summary=MeasurementPlotData.ScreenColumns(series,frame.From,frame.To,false,20);
            Check(frame.CompactDisplay&&summary.Length==20&&summary.All(c=>c.Measured&&c.Min==-20&&c.Max==-20),"dense display is pixel-bounded and retains measured extrema");
            using(var cancel=new System.Threading.CancellationTokenSource(40)){
                try{MeasurementWorkbook.Read(path,cancel.Token);throw new Exception("large import should support cancellation");}
                catch(OperationCanceledException){}
            }
            Console.WriteLine("PASS large XML and cancellation.");
        }finally{File.Delete(path);}
    }
    static void VerifySweepCache(){
        var cache=new MeasurementPlotData.SweepCache(2,1024*1024);
        var groups=new[]{"a","b","c"}.Select(name=>new MeasurementWorkbook.Group{Name=name}).ToArray();
        foreach(var group in groups)for(int i=0;i<5;i++)group.Points.Add(new MeasurementWorkbook.Point{Frequency=1000+25*i,PA1=i});
        var k=MeasurementPlotData.Channel.PA1;
        var a=cache.Get(groups[0],k,default);
        var b=cache.Get(groups[1],k,default);
        Check(ReferenceEquals(a,cache.Get(groups[0],k,default)),"hot trace returns the same object");
        cache.Get(groups[2],k,default);
        Check(cache.Count==2&&cache.Bytes<=1024*1024&&ReferenceEquals(a,cache.Get(groups[0],k,default))&&
            !ReferenceEquals(b,cache.Get(groups[1],k,default)),"least recently used trace is evicted");
        var tiny=new MeasurementPlotData.SweepCache(8,24);
        Check(tiny.Get(groups[0],k,default).Blocks.Count==5&&tiny.Count==0&&tiny.Bytes==0,"a trace that exceeds the cache budget is still usable but not retained");
        cache.Clear();
        Check(cache.Count==0&&cache.Bytes==0&&!ReferenceEquals(a,cache.Get(groups[0],k,default)),"new workbook clears cache");
        using(var cts=new System.Threading.CancellationTokenSource()){
            int n=0;
            try{
                MeasurementWorkbook.FrequencyTrace.Build(groups[0],p=>{if(++n==2)cts.Cancel();return p.PA1;},cts.Token);
                throw new Exception("canceled trace work did not stop");
            }catch(OperationCanceledException){}
        }
        Console.WriteLine("PASS bounded sweep cache, eviction and canceled trace preparation.");
    }
    static void CheckConnectedPreview(){
        var data=new MeasurementWorkbook.Group{Name="Dalga"};
        for(int k=0;k<60;k++)for(int j=0;j<20;j++)
            data.Points.Add(new MeasurementWorkbook.Point{Frequency=1000+k*25,PA1=-18+(k%3)*2.5+j*.025,PRI=10+k%4+j,Row=data.Points.Count+2});
        var frame=MeasurementPlotData.Prepare(new[]{new MeasurementPlotData.Request(data,0,MeasurementPlotData.Channel.PA1)},true,null,default);
        var graph=MeasurementPlotData.ConnectedPreview(frame.Series.Single(),frame.From,frame.To,false,900);
        var source=frame.Series.Single().Sweep.Tracks.SelectMany(t=>t).ToArray();
        Check(graph.Count<=900&&graph.Any(p=>!p.Start)&&graph.Select(p=>p.Y).Distinct().Count()>3&&
            graph.All(p=>source.Any(e=>(e.LeftFrequency==p.X&&e.StartValue==p.Y)||(e.RightFrequency==p.X&&e.EndValue==p.Y))),
            "dense connected PA overview follows actual changes within the drawing budget");
        var pulse=MeasurementPlotData.Prepare(new[]{new MeasurementPlotData.Request(data,0,MeasurementPlotData.Channel.PRI)},false,null,default);
        var runs=MeasurementPlotData.ConnectedPreview(pulse.Series.Single(),pulse.From,pulse.To,false,1200);
        Check(runs.Count<=1200&&runs.Zip(runs.Skip(1),(a,b)=>b.Start||b.X>a.X).All(ok=>ok)&&runs.Any(p=>!p.Start),
            "repeated pulse connects corresponding lanes without vertical joins");
        var single=new MeasurementWorkbook.Group{Name="Boşluk"};
        for(int i=0;i<640;i++)single.Points.Add(new MeasurementWorkbook.Point{Frequency=1000,PA1=i>=280&&i<360?double.NaN:Math.Sin(i/7.0),Row=i+2});
        var f=MeasurementPlotData.Prepare(new[]{new MeasurementPlotData.Request(single,0,MeasurementPlotData.Channel.PA1)},true,1000,default);
        var selected=MeasurementPlotData.ConnectedPreview(f.Series.Single(),f.From,f.To,true,150);
        Check(selected.Count<=150&&selected.Any(p=>p.X>=361&&p.Start)&&selected.All(p=>p.X<=280||p.X>=361),
            "the overview never joins across a missing measurement run");
        bool linksCanceled=false,columnsCanceled=false;
        using(var cancel=new System.Threading.CancellationTokenSource()){
            cancel.Cancel();
            try{MeasurementPlotData.ConnectedPreview(f.Series.Single(),f.From,f.To,true,150,cancel.Token);}
            catch(OperationCanceledException){linksCanceled=true;}
            try{MeasurementPlotData.ScreenColumns(f.Series.Single(),f.From,f.To,true,120,cancel.Token);}
            catch(OperationCanceledException){columnsCanceled=true;}
        }
        Check(linksCanceled&&columnsCanceled,"obsolete line and column preparation honors cancellation");
        Console.WriteLine("PASS connected preview keeps real variations, bounded geometry and gaps.");
    }
    static void VerifyPaDifference(){
        var a=new MeasurementWorkbook.Group{Name="A"};
        var b=new MeasurementWorkbook.Group{Name="B"};
        void Add(MeasurementWorkbook.Group g,int mhz,double pa1,double pa2)=>
            g.Points.Add(new MeasurementWorkbook.Point{Frequency=mhz,PA1=pa1,PA2=pa2});
        Add(a,1000,-20,-21);Add(a,1000,double.NaN,-20);Add(a,1000,-23,-21);
        Add(a,1025,-20,-20);Add(a,1025,-21,-22);Add(a,1025,-25,-22);
        Add(b,1000,-16,-20);Add(b,1025,-17,-20);
        var req=new MeasurementPlotData.Request(a,0,MeasurementPlotData.Channel.Difference);
        var two=new MeasurementPlotData.Request(b,1,MeasurementPlotData.Channel.Difference);
        var f=MeasurementPlotData.Prepare(new[]{req,two},true,null,default);
        Check(f.HasDifference&&!f.HasPA1&&!f.HasPA2&&!f.HasEstimates&&f.Series.Count==2,
            "difference is independent of the individual channels and retains area groups");
        Check(f.DifferenceMax?.Value==4&&f.DifferenceMax?.Frequency==1000&&
            f.DifferenceMin?.Value==-3&&f.DifferenceMin?.Frequency==1025,
            "extrema use signed readings and actual nominal frequency across selected groups");
        var sweep=f.Series[0].Sweep;
        Check(sweep.Blocks[1000].Raw.SequenceEqual(new[]{1.0,-2.0})&&
            sweep.Blocks[1025].Raw.SequenceEqual(new[]{0.0,1.0,-3.0})&&
            f.Series[1].Sweep.Blocks[1000].Raw.Single()==4,"signed PA1 minus PA2 from the same row");
        Check(sweep.Tracks.Select(t=>t[0].Repeat).OrderBy(x=>x).SequenceEqual(new[]{1,3}),
            "an unpaired reading breaks only its own lane without shifting or filling rows");
        f=MeasurementPlotData.Prepare(new[]{req},true,1000,default);
        Check(f.Series.Count==1&&f.Series[0].Sweep==null&&f.From==1&&f.To==3&&
            double.IsNaN(req.Read(a.Points[1])),"single frequency keeps the gap in source order");
        f=MeasurementPlotData.Prepare(new[]{two},true,null,default,1025,1025);
        Check(f.Series.Single().Sweep.Blocks.Single().Key==1025&&f.Low<0&&f.High>3,
            "inclusive range and visible zero even if all differences are positive");
        Check(f.DifferenceMin?.Value==3&&f.DifferenceMax?.Value==3&&f.DifferenceMin?.Frequency==1025,
            "extrema respect frequency bounds and selected area");
        var positive=new MeasurementPlotData.Request(a,0,MeasurementPlotData.Channel.AbsoluteDifference);
        var cache=new MeasurementPlotData.SweepCache();
        var signed=MeasurementPlotData.Prepare(new[]{req},true,null,default,null,null,cache);
        f=MeasurementPlotData.Prepare(new[]{positive},true,null,default,null,null,cache);
        var absoluteSweep=f.Series.Single().Sweep;
        Check(f.HasDifference&&f.HasAbsoluteDifference&&f.Low==0&&!f.HasEstimates&&
            f.DifferenceMin?.Value==0&&f.DifferenceMin?.Frequency==1025&&
            f.DifferenceMax?.Value==3&&f.DifferenceMax?.Frequency==1025,"absolute mode: range and extrema come from transformed samples");
        Check(absoluteSweep.Blocks[1000].Raw.SequenceEqual(new[]{1.0,2.0})&&
            absoluteSweep.Blocks[1025].Raw.SequenceEqual(new[]{0.0,1.0,3.0})&&
            signed.Series.Single().Sweep.Blocks[1000].Raw.SequenceEqual(new[]{1.0,-2.0})&&cache.Count==2,
            "absolute mode folds negative values only and separate cache keys preserve signed values");
        Check(absoluteSweep.Tracks.Select(t=>t[0].Repeat).OrderBy(x=>x).SequenceEqual(new[]{1,3}),
            "absolute mode keeps the original repeat alignment and missing-pair gap");
        f=MeasurementPlotData.Prepare(new[]{positive},true,1000,default,1000,1000,cache);
        Check(f.From==1&&f.To==3&&f.DifferenceMin?.Value==1&&f.DifferenceMax?.Value==2&&
            double.IsNaN(positive.Read(a.Points[1])),"absolute mode also works on one frequency without filling missing values");
        Check(!MeasurementPlotData.Prepare(new[]{positive},true,1000,default,1025,1025,cache).Series.Any(),
            "absolute mode respects an excluding frequency filter");
        Add(a,1050,-20,double.NaN);
        f=MeasurementPlotData.Prepare(new[]{req},true,1050,default);
        Check(f.Series.Count==0&&!f.DifferenceMin.HasValue&&!f.DifferenceMax.HasValue,"unpaired selections do not produce a plot");
        Console.WriteLine("PASS PA1 − PA2: signed same-row pairs, gaps, independent areas, MHz filtering and zero line");
    }
    static void VerifyAutomaticLineDetection(){
        var single=new MeasurementWorkbook.Group{Name="Tek"};
        var mixed=new MeasurementWorkbook.Group{Name="Karma"};
        var onlyTwo=new MeasurementWorkbook.Group{Name="PA2"};
        void Add(MeasurementWorkbook.Group g,double f,double a,double b){
            g.Points.Add(new MeasurementWorkbook.Point{Frequency=f,PA1=a,PA2=b,Row=g.Points.Count+2});
        }
        Add(single,1000,-28,-100);Add(single,1000,-29,double.NaN);Add(single,1025,-25,-1000);
        Add(mixed,1000,-25,-100);Add(mixed,1025,-25,-60);Add(mixed,1025,-26,-99.8);Add(mixed,1025,-26,-1000);
        Add(onlyTwo,1000,double.NaN,-99.9);
        foreach(var group in new[]{single,mixed,onlyTwo})group.IndexPaChannels(default);
        Check(!MeasurementPlotData.HasUsablePa2(single,null,null,null),"placeholder-only PA2 hidden");
        Check(!MeasurementPlotData.HasUsablePa2(mixed,1000,null,null)&&MeasurementPlotData.HasUsablePa2(mixed,1025,null,null),
            "selection-specific detection restores a real PA2 trace");
        Check(!MeasurementPlotData.HasUsablePa2(mixed,null,1000,1010)&&MeasurementPlotData.HasUsablePa2(mixed,null,1000,1025),
            "range filtering has the same detection rule");
        Check(MeasurementPlotData.HasUsablePa2(onlyTwo,null,null,null),"a PA2-only dataset is not discarded");
        var one=new MeasurementPlotData.Request(single,0,MeasurementPlotData.Channel.PA1);
        var fake=new MeasurementPlotData.Request(single,0,MeasurementPlotData.Channel.PA2);
        var delta=new MeasurementPlotData.Request(single,0,MeasurementPlotData.Channel.Difference);
        var real=new MeasurementPlotData.Request(mixed,1,MeasurementPlotData.Channel.PA2);
        var singleFrame=MeasurementPlotData.Prepare(new[]{one,fake,delta},true,null,default);
        Check(singleFrame.Series.Count==1&&singleFrame.HasPA1&&!singleFrame.HasPA2&&!singleFrame.HasDifference&&singleFrame.Low>-90,
            "a placeholder changes neither axis, legend, nor PA difference");
        var dualFrame=MeasurementPlotData.Prepare(new[]{one,fake,real},true,1025,default);
        var sweep=MeasurementPlotData.Prepare(new[]{real},true,null,default);
        var block=sweep.Series.Single().Sweep.Blocks[1025];
        Check(!block.TryValue(2,3,out _,out _),"intentional out-of-range slots cannot be filled by an estimate");
        Check(dualFrame.Series.Count==2&&dualFrame.HasPA1&&dualFrame.HasPA2&&dualFrame.Low<=-99.8&&dualFrame.Low>-150&&mixed.Points[3].PA2==-1000&&double.IsNaN(real.Read(mixed.Points[3])),
            "keep PA2 just above the threshold and exclude even mixed-in -1000 samples");
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xlsx");
        try{
            using(var z=ZipFile.Open(path,ZipArchiveMode.Create)){
                Put(z,"xl/workbook.xml","<workbook xmlns:r='urn:r'><sheets><sheet name='Tek hat' r:id='r1'/></sheets></workbook>");
                Put(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Type='urn:x/worksheet' Target='worksheets/sheet1.xml'/></Relationships>");
                Put(z,"xl/worksheets/sheet1.xml","<worksheet><sheetData><row r='1'><c r='F1'><v>MHz</v></c><c r='J1'><v>PA 1</v></c><c r='V1'><v>Alan</v></c></row>"+
                    "<row r='2'><c r='F2'><v>1000</v></c><c r='J2'><v>-25</v></c><c r='V2'><v>Tek</v></c></row></sheetData></worksheet>");
            }
            var imported=MeasurementWorkbook.Read(path).Groups.Single();
            Check(imported.Points.Single().PA1==-25&&!MeasurementPlotData.HasUsablePa2(imported,null,null,null),
                "Excel without a PA2 header or column loads in single-line mode");
        }finally{File.Delete(path);}
        Console.WriteLine("PASS single/dual PA detection: missing K, -100 and -1000 cutoff, filters, mixed areas, genuine lows.");
    }
    static void VerifyAntennaGroups(){
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xlsx");
        try{
            using(var z=ZipFile.Open(path,ZipArchiveMode.Create)){
                Put(z,"xl/workbook.xml","<workbook xmlns:r='urn:r'><sheet name='Antenler' r:id='r1'/></workbook>");
                Put(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Type='urn:x/worksheet' Target='worksheets/a.xml'/></Relationships>");
                Put(z,"xl/sharedStrings.xml","<sst><si><t>Alan A</t></si><si><t>Alan B</t></si></sst>");
                var rows=new StringBuilder("<worksheet><sheetData><row r='1'><c r='F1' t='str'><v>MHz</v></c><c r='J1' t='str'><v>PA1</v></c><c r='Q1' t='str'><v>Anten</v></c><c r='V1' t='str'><v>Alan</v></c></row>");
                void Add(int r,string mhz,string ap,string level,string area="0",string b="-25"){
                    rows.Append(Row(r,mhz,level,b,area,applied:"<c r='Q"+r+"'><v>"+ap+"</v></c>"));
                }
                Add(2,"999.98","2","-20");
                Add(3,"999.98","1","-10");
                Add(4,"999.98","2","-21");
                Add(5,"999.98","6","-50");
                Add(6,"999.98","1","-55","1");
                Add(7,"1024.98","1","-11");
                Add(8,"1024.98","2","-22");
                Add(9,"1024.98","7","-70");
                Add(10,"1024.98","","-75");
                Add(11,"1024.98","2.5","-80");
                Add(12,"1024.98","3","-30");
                Add(13,"1024.98","4","-40");
                Add(14,"1024.98","5","-45");
                Put(z,"xl/worksheets/a.xml",rows.Append("</sheetData></worksheet>").ToString());
            }
            var data=MeasurementWorkbook.Read(path);
            Check(data.HasAntennas&&data.UnassignedAntennaRows==3&&data.Groups.Count==8,"valid Q activates AP grouping; invalid/missing values counted separately");
            var normal=data.PlotGroups(false);
            Check(normal.Count==2&&normal[0].Name=="Alan A"&&normal[0].Points.Select(p=>p.Row).SequenceEqual(new[]{2,3,4,5,7,8,9,10,11,12,13,14}),
                "AP-off restores original row order and includes unknown AP without rereading");
            Check(ReferenceEquals(data.PlotGroups(true),data.Groups)&&ReferenceEquals(normal[0].Points[1],data.Groups[0].Points[0]),
                "both modes share source points while maintaining independent repeat sequences");
            var a=data.Groups.Where(g=>g.Area=="Alan A").ToArray();
            Check(a.Select(g=>g.Antenna).SequenceEqual(new[]{1,2,3,4,5,6,0}),"ordered AP labels, then unassigned");
            Check(a[0].Name=="Alan A · AP 1"&&a[0].Points.Select(p=>p.Row).SequenceEqual(new[]{3,7}),"groups follow Q even when interleaved");
            Check(a[1].Points.Select(p=>p.Row).SequenceEqual(new[]{2,4,8})&&a[1].Points[0].Frequency==1000,
                "repeats kept with their antenna and original row order");
            Check(a[6].Points.Select(p=>p.Row).SequenceEqual(new[]{9,10,11})&&data.Groups[7].Name=="Alan B · AP 1",
                "unknown antenna data retained without mixing equal antenna IDs from different areas");
            var kind=MeasurementPlotData.Channel.PA1;
            var plot=MeasurementPlotData.Prepare(a.Take(2).Select((g,i)=>new MeasurementPlotData.Request(g,i,kind)).ToArray(),true,null,default);
            Check(plot.Series.Count==2&&plot.Series[0].Sweep.Tracks.Single().Single().EndValue==-11&&
                plot.Series[1].Sweep.Tracks.Single().Single().EndValue==-22&&plot.Series[1].Sweep.Blocks[1000].Raw.Count==2,
                "overlay builds tracks independently for each antenna");
            Console.WriteLine("PASS antenna grouping, unequal/interleaved repeats and independent sweep tracks.");
        }finally{File.Delete(path);}
    }
    static void Main(){
        VerifyAntennaGroups();
        CheckConnectedPreview();
        VerifySweepCache();
        VerifyPaDifference();
        VerifyAutomaticLineDetection();
        LargeWorkbook();
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xlsx");
        try{
            using(var z=ZipFile.Open(path,ZipArchiveMode.Create)){
                Put(z,"xl/workbook.xml","<workbook xmlns:r='urn:r'><sheets><sheet name='Başka' r:id='r1'/><sheet name='Ölçümler' r:id='r2'/></sheets></workbook>");
                Put(z,"xl/_rels/workbook.xml.rels","<Relationships><Relationship Id='r1' Type='urn:x/worksheet' Target='worksheets/a.xml'/><Relationship Id='r2' Type='urn:x/worksheet' Target='/xl/worksheets/b.xml'/></Relationships>");
                Put(z,"xl/worksheets/a.xml","<worksheet><sheetData><row r='1'><c r='A1'><v>diğer</v></c></row></sheetData></worksheet>");
                Put(z,"xl/sharedStrings.xml","<sst><si><r><t>Alan </t></r><r><t>A</t></r></si><si><t>Alan B</t></si><si><t>Dinamik alan</t></si></sst>");
                var rows=new StringBuilder("<worksheet><sheetData><row r='1'><c r='B1' t='str'><v>Uygulanan frekans (MHz)</v></c><c r='C1' t='str'><v>Genlik [dBm]</v></c><c r='D1' t='str'><v>Pulse Width µs</v></c><c r='E1' t='str'><v>PRI (ms)</v></c><c r='F1' t='inlineStr'><is><t>Frekans</t></is></c><c r='G1' t='str'><v>Pulse Width (us)</v></c><c r='I1' t='str'><v>PRI (ms)</v></c><c r='J1' t='str'><v>PA 1</v></c><c r='K1' t='str'><v>PA 2</v></c><c r='V1' t='s'><v>2</v></c></row>");
                rows.Append(Row(2,"1024.98","-6.3","-7.1","0")).Append(Row(3,"999.98","-8","-9","0","0.125","7.5",Applied(3,"1000","-12","0.2","8")));
                rows.Append(Row(4,"999.98","-35","-40","1",applied:Applied(4,"1000","-24","0.2","8"))).Append(Row(5,"999.98","x","x","1"));
                for(int i=0;i<125;i++)rows.Append(Row(i+6,(1050.02+25*i).ToString("0.00",CultureInfo.InvariantCulture),"-4,5","-3.2","0"));
                for(int i=0;i<120;i++)rows.Append(Row(i+200,"999.98",(-20-i).ToString(CultureInfo.InvariantCulture),"-2","0","0.125","7.5",Applied(i+200,"1000.0","-12","0,2","8")));
                rows.Append("</sheetData></worksheet>");Put(z,"xl/worksheets/b.xml",rows.ToString());
            }
            var result=MeasurementWorkbook.Read(path);
            Check(result.Sheet=="Ölçümler"&&!result.HasAntennas&&result.Groups.Count==2&&result.Skipped==1,"sheet selection and skipped count");
            var a=result.Groups[0];var b=result.Groups[1];
            Check(a.Name=="Alan A"&&a.Points.Count==247&&b.Points.Count==2,"variable lengths and independent dynamic fields");
            Check(a.Points.Select(p=>p.Frequency).Distinct().Take(3).SequenceEqual(new double[]{1000,1025,1050}),"25 MHz rounded and sorted");
            Check(a.Points.First(p=>p.Frequency==1050).PA1==-4.5&&b.Points[0].PA1==-35&&b.Points[0].PA2==-40,"preserve PA and separate overlapping frequencies");
            Check(a.Points[0].PulseWidth==0.125&&a.Points[0].PRI==7.5&&double.IsNaN(b.Points[0].PRI)&&result.PulseWidthLabel=="Pulse Width (us)"&&result.PRILabel=="PRI (ms)","G and I readings, header units, missing values");
            MeasurementWorkbook.AxisY(-9,-3.2,true,out var low,out var high,out var step);
            Check(low<-9&&high>-3.2&&step>0,"automatic bounds with breathing room");
            MeasurementWorkbook.AxisY(-40,-35,true,out var lowB,out var highB,out _);
            Check(lowB<-40&&highB>-35&&highB<low,"group-specific axis");
            MeasurementWorkbook.AxisY(-5,-5,true,out var flatLow,out var flatHigh,out _);
            Check(flatLow<-5&&flatHigh>-5,"constant series axis");
            MeasurementWorkbook.AxisY(0.00012,0.000125,false,out var pwLow,out var pwHigh,out _);
            Check(pwLow>0&&pwLow<0.00012&&pwHigh>0.000125&&pwHigh<0.0002,"small pulse-width values retain meaningful scale");
            var same=MeasurementWorkbook.AtFrequency(a.Points,1000);
            Check(same.Count==121&&same[0].Row==3&&same[1].Row==200&&same[120].Row==319&&
                same[120].PA1==-139&&MeasurementWorkbook.AtFrequency(b.Points,1000).Count==2,
                "preserve all repeated frequencies in each group and original order");
            Check(b.Points[1].Row==5&&!b.Points[1].HasMeasurement&&double.IsNaN(b.Points[1].PA2),
                "an entirely blank/invalid measurement row still reserves its original repeat slot");
            var trailingBlank=MeasurementPlotData.Prepare(
                new[]{new MeasurementPlotData.Request(b,0,MeasurementPlotData.Channel.PA1)},true,1000,default);
            Check(trailingBlank.Series.Count==1&&trailingBlank.From==1&&trailingBlank.To==2&&trailingBlank.Series[0].End==2,
                "a leading/trailing blank still occupies its original repeat axis position");
            Check(MeasurementWorkbook.AtFrequency(a.Points,1030).Count==0,"no nearest replacement for missing nominal frequency");
            var at1=MeasurementWorkbook.AppliedAt(new[]{a},1000);
            Check(at1[MeasurementWorkbook.Setting.Frequency].Value==1000&&at1[MeasurementWorkbook.Setting.Amplitude].Value==-12&&
                at1[MeasurementWorkbook.Setting.PulseWidth].Value==0.2&&at1[MeasurementWorkbook.Setting.PRI].Value==8,
                "B-E applied values separate from F-I and PA");
            Check(!at1[MeasurementWorkbook.Setting.PulseWidth].Conflicting&&!at1[MeasurementWorkbook.Setting.Amplitude].Conflicting,
                "deduplicate repeated values with equivalent Turkish decimal text");
            var both=MeasurementWorkbook.AppliedAt(new[]{a,b},1000);
            Check(both[MeasurementWorkbook.Setting.Amplitude].Conflicting&&!both[MeasurementWorkbook.Setting.PulseWidth].Conflicting,
                "different settings surface only in their own fields");
            Check(!MeasurementWorkbook.AppliedAt(new[]{a},1025)[MeasurementWorkbook.Setting.Amplitude].Value.HasValue&&
                !MeasurementWorkbook.AppliedAt(new[]{a,b},1030)[MeasurementWorkbook.Setting.Frequency].Value.HasValue,
                "missing values do not borrow from neighboring frequencies");
            Check(result.AppliedUnits.SequenceEqual(new[]{"MHz","dBm","µs","ms"}),"read units from applied headers");
            var trace=new MeasurementWorkbook.Group{Name="Tekrar testi"};
            void AddTrace(double frequency,int count,double amplitude,int blank=-1){
                for(int i=0;i<count;i++)trace.Points.Add(new MeasurementWorkbook.Point{
                    Frequency=frequency,Row=trace.Points.Count+2,PA1=i==blank?double.NaN:amplitude+(i%2)*2,
                    PA2=amplitude-2
                });
            }
            AddTrace(1000,120,-10);
            AddTrace(1025,119,-12);
            AddTrace(1050,121,-14);
            AddTrace(1075,120,-16,3);
            AddTrace(1125,120,-20);
            AddTrace(1200,120,-30);
            var freq=MeasurementWorkbook.FrequencyTrace.Build(trace,p=>p.PA1);
            Check(freq.Expected==120,"expected count inferred from dominant sample count");
            Check(freq.Blocks[1000].Raw.Count==120&&freq.Blocks[1000].Raw.Take(4).SequenceEqual(new[]{-10d,-8,-10,-8}),
                "keep all actual values at the same nominal frequency in Excel order");
            Check(freq.Blocks[1025].EstimatedCount==1&&Math.Abs(freq.Blocks[1025].Estimate.Value-(-12+118d/119))<1e-12,
                "missing repeat is marked and uses same-frequency average");
            Check(freq.Blocks[1050].Raw.Count==121&&freq.Blocks[1050].ExtraCount==1&&!freq.Blocks[1050].Estimate.HasValue,
                "extras remain actual measurements and don't generate imputed points");
            Check(freq.Blocks[1075].Raw.Count==119&&freq.Blocks[1075].EstimatedCount==1&&
                  MeasurementWorkbook.FrequencyTrace.Build(trace,p=>p.PA2).Blocks[1075].EstimatedCount==0,
                "imputation remains separate per PA series");
            Check(freq.Blocks[1100].EstimatedCount==120&&freq.Blocks[1100].Raw.Count==0&&
                  !freq.Blocks.ContainsKey(1150)&&!freq.Blocks.ContainsKey(1175),
                "isolated 25 MHz gaps are marked; don't fill longer gaps");
            Check(trace.Points.Count==720&&trace.Points.Count(p=>double.IsNaN(p.PA1))==1,"original data unchanged");
            var sample=new MeasurementWorkbook.Group{Name="Kullanıcı örneği"};
            sample.Points.AddRange(new[]{
                new MeasurementWorkbook.Point{Frequency=1000,PA1=-20,PA2=-21,Row=2},
                new MeasurementWorkbook.Point{Frequency=1000,PA1=-20.1,PA2=-21.2,Row=3},
                new MeasurementWorkbook.Point{Frequency=1025,PA1=-19.8,PA2=-20.9,Row=4},
                new MeasurementWorkbook.Point{Frequency=1025,PA1=-20.4,PA2=-21.35,Row=5},
                new MeasurementWorkbook.Point{Frequency=1050,PA1=double.NaN,PA2=-21.05,Row=6},
                new MeasurementWorkbook.Point{Frequency=1050,PA1=-20.15,PA2=-21.3,Row=7}
            });
            var pa=MeasurementWorkbook.FrequencyTrace.Build(sample,p=>p.PA1);
            var edges=pa.Steps().ToArray();
            Check(edges.Length==4&&edges[0].Repeat==1&&edges[0].StartValue==-20&&edges[0].EndValue==-19.8&&
                edges[1].Repeat==2&&edges[1].StartValue==-20.1&&edges[1].EndValue==-20.4,
                "same ordinal connects to next frequency for both PA1 values");
            var pa2=MeasurementWorkbook.FrequencyTrace.Build(sample,p=>p.PA2).Steps().ToArray();
            Check(pa2[0].StartValue==-21&&pa2[0].EndValue==-20.9&&pa2[1].StartValue==-21.2&&pa2[1].EndValue==-21.35,
                "PA2 has its own exact ordinal mapping");
            Check(edges[2].EndEstimated&&!edges[3].EndEstimated&&edges[3].EndValue==-20.15&&edges[3].Repeat==2,
                "missing first cell is estimated without shifting the second real repeat");
            var crowded=freq.Steps().Where(t=>t.LeftFrequency==1025&&t.RightFrequency==1050).ToArray();
            Check(crowded.Length==120&&crowded.Last().StartEstimated&&crowded.All(t=>t.Repeat<=120)&&
                freq.Blocks[1050].Raw.Count==121,"unmatched extra remains a real point, not falsely paired");
            var hole=new MeasurementWorkbook.Group{Name="Yalnızca tahmini frekans"};
            hole.Points.AddRange(new[]{
                new MeasurementWorkbook.Point{Frequency=1000,PA1=-12,PA2=-13,Row=2},
                new MeasurementWorkbook.Point{Frequency=1050,PA1=-16,PA2=-17,Row=3}
            });
            var estimates=MeasurementPlotData.Prepare(new[]{new MeasurementPlotData.Request(hole,0,MeasurementPlotData.Channel.PA1)},
                true,null,default,1025,1025);
            Check(estimates.Series.Count==1&&estimates.HasEstimates&&estimates.Series[0].Sweep.Estimates[0].Estimate== -14&&
                estimates.Series[0].Sweep.Blocks[1025].Raw.Count==0,
                "a range with just one estimable hole renders as estimated, never as a real observation");
            var wide=new MeasurementWorkbook.Group{Name="1000–4000 MHz"};
            for(int hz=1000;hz<=4000;hz+=25){
                for(int r=0;r<2;r++)wide.Points.Add(new MeasurementWorkbook.Point{
                    Frequency=hz,PA1=-20+(hz-1000)/1000.0-r*0.1,Row=wide.Points.Count+2
                });
            }
            var longTraces=MeasurementWorkbook.FrequencyTrace.Build(wide,p=>p.PA1).Steps().GroupBy(x=>x.Repeat).ToArray();
            Check(longTraces.Length==2&&longTraces.All(g=>g.Count()==120&&g.First().LeftFrequency==1000&&g.Last().RightFrequency==4000),
                "two independent connected traces across 121 frequencies");
            Check(longTraces[0].First().StartValue==-20&&longTraces[1].First().StartValue==-20.1&&
                longTraces[1].All(e=>!e.StartEstimated&&!e.EndEstimated),"tenths of a dB preserved across a wide sweep");
            using(var cancelled=new System.Threading.CancellationTokenSource()){
                var firstPa=new MeasurementPlotData.Request(trace,0,MeasurementPlotData.Channel.PA1);
                var secondPa=new MeasurementPlotData.Request(trace,0,MeasurementPlotData.Channel.PA2);
                var requests=new[]{firstPa,secondPa};
                var sweep=MeasurementPlotData.Prepare(requests,true,null,cancelled.Token);
                var oldTrack=freq.Steps().GroupBy(t=>t.Repeat).SelectMany(t=>t);
                var newTrack=sweep.Series[0].Sweep.Tracks.SelectMany(t=>t);
                Check(oldTrack.SequenceEqual(newTrack),"cached sweep keeps the original segments, repeat order and estimates");
                Check(sweep.Series[0].Sweep.Blocks[1050].Raw.Count==121&&sweep.HasEstimates&&sweep.HasPA1&&sweep.HasPA2,
                    "both PA series and unmatched measurements survive preparation");
                var filtered=MeasurementPlotData.Prepare(requests,true,1025,cancelled.Token);
                Check(filtered.Series[0].Sweep==null&&filtered.Series[0].First==120&&filtered.Series[0].End==239&&filtered.From==1&&filtered.To==119,
                    "single-frequency indices use the original Excel-order slices");
                Check(ReferenceEquals(sweep.Series[0].Sweep,MeasurementPlotData.Prepare(requests,true,null,cancelled.Token).Series[0].Sweep),
                    "returning to the full sweep reuses its prepared trace");
                var pulses=MeasurementPlotData.Prepare(new[]{new MeasurementPlotData.Request(a,0,MeasurementPlotData.Channel.PulseWidth)},false,null,cancelled.Token);
                Check(pulses.Series.Count==1&&pulses.Series[0].Sweep==null&&!pulses.HasPA1&&!pulses.HasPA2,
                    "pulse data prepares independently of PA");
                cancelled.Cancel();
                bool stopped=false;
                try{MeasurementPlotData.Prepare(requests,true,null,cancelled.Token);}catch(OperationCanceledException){stopped=true;}
                Check(stopped,"superseded graph preparation can be cancelled");
            }
            var picks=new[]{0,1000,1025,1050,1075,1100,999975,1000000000};
            Check(FrequencyLookup.TryQuery(" 1025 MHz ",out int selected,out bool unit)&&selected==1025&&unit,"typed MHz accepted");
            Check(FrequencyLookup.TryQuery(" 100 ",out selected,out unit)&&selected==100&&!unit&&
                !FrequencyLookup.TryQuery("1,025",out _,out _)&&!FrequencyLookup.TryQuery("2 GHz",out _,out _),"require unambiguous integer MHz");
            Check(FrequencyLookup.Suggest(picks,10,7).SequenceEqual(new[]{1000,1025,1050,1075,1000000000}),"prefix covers variable-length frequencies");
            Check(FrequencyLookup.Suggest(picks,10,2).SequenceEqual(new[]{1000,1025})&&FrequencyLookup.Suggest(picks,0,7).SequenceEqual(new[]{0}),"bounded and zero prefix");
            Check(FrequencyLookup.Suggest(picks,101,7).Length==0&&!FrequencyLookup.Contains(picks,1010)&&FrequencyLookup.Contains(picks,1000),"do not guess missing frequencies");
            var many=Enumerable.Range(0,100000).Select(i=>i*25).ToArray();
            Check(FrequencyLookup.Suggest(many,1,7).Length==7&&FrequencyLookup.Suggest(many,24999,7).Length>0,"large frequency table remains searchable");
            Console.WriteLine("Excel measurements: signed and absolute difference checks passed along with the workbook regressions.");
            LargeSweep();

        }finally{if(File.Exists(path))File.Delete(path);}
    }
}
