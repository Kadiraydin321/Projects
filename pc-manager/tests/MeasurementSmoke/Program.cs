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
        "<row r='{0}'>{7}<c r='F{0}'><v>{1}</v></c><c r='G{0}'><v>{5}</v></c><c r='I{0}'><v>{6}</v></c><c r='J{0}'><v>{2}</v></c><c r='K{0}'><v>{3}</v></c><c r='V{0}' t='s'><v>{4}</v></c></row>",i,f,a,b,v,width,pri,applied);
    static string Applied(int i,string f,string a,string w,string r)=>string.Format(CultureInfo.InvariantCulture,
        "<c r='B{0}'><v>{1}</v></c><c r='C{0}'><v>{2}</v></c><c r='D{0}'><v>{3}</v></c><c r='E{0}'><v>{4}</v></c>",i,f,a,w,r);
    static void Main(){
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
            Check(result.Sheet=="Ölçümler"&&result.Groups.Count==2&&result.Skipped==1,"sheet selection and skipped count");
            var a=result.Groups[0];var b=result.Groups[1];
            Check(a.Name=="Alan A"&&a.Points.Count==247&&b.Points.Count==1,"variable lengths and independent dynamic fields");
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
                same[120].PA1==-139&&MeasurementWorkbook.AtFrequency(b.Points,1000).Count==1,
                "preserve all repeated frequencies in each group and original order");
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
            Console.WriteLine("Excel measurements: 16 checks passed.");
        }finally{if(File.Exists(path))File.Delete(path);}
    }
}
