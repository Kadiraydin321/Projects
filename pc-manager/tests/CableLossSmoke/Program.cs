using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PCManager;

static class Program {
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static void TouchstoneCases(string basePath){
        string s2p=Path.ChangeExtension(basePath,".S2P"),s1p=Path.ChangeExtension(basePath,".s1p");
        try{
            File.WriteAllText(s2p,"# GHz S DB R 50\n1 -20 0 -2 0 -9 0 -11 0\n2 -15 0 3 0 -7 0 -14 0\n");
            var two=CableLossInput.Read(s2p,CancellationToken.None);
            Check(two.First.Heading.StartsWith("S21")&&two.First.Points[1].Loss==3&&two.First.Points[1].Frequency==2000,"default S21, sign, uppercase extension and GHz to MHz");
            Check(two.Reverse.Heading.StartsWith("S12")&&two.Reverse.Points[0].Loss==-9,"reverse trace retains S12 data");
            File.WriteAllText(s1p,"# MHz S MA R 50\n1000 0 0\n1025 0.1 0\n");
            var one=CableLossInput.Read(s1p,CancellationToken.None);
            Check(one.Reverse==null&&one.First.Heading.Contains("Yansıma")&&one.First.Points[0].Db=="−∞"&&one.First.NonFinite==1&&one.First.Points[1].Loss==-20,
                "one-port S11 is reflection; zero magnitude preserved as negative infinity");
        }finally{File.Delete(s2p);File.Delete(s1p);}
    }
    static void ArchiveCases(){
        string root=Path.Combine(Path.GetTempPath(),"pcm-archive-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var time=new DateTime(2026,12,9,17,30,10,1);
        var points=new[]{new CableLossReader.Point(1,1000,1.175),new CableLossReader.Point(2,1025,2.75)};
        try{
            var first=CableLossArchive.SaveAutomatic(root,root,points,time);
            var before=File.ReadAllBytes(first);
            var second=CableLossArchive.SaveAutomatic(root,root,new[]{new CableLossReader.Point(1,1000,4.5)},time);
            Check(Path.GetDirectoryName(first)==Path.Combine(root,"Kablo Kayıpları")&&
                Path.GetFileName(first)=="Kablo Kaybı - 2026-12-09 17-30-10-001.xml","automatically creates cable-loss folder and named XML");
            Check(second!=first&&Path.GetFileName(second).EndsWith(" (2).xml")&&File.ReadAllBytes(first).SequenceEqual(before),
                "same-time measurements never overwrite and get a distinct name");
            var read=CableLossReader.Read(first,CancellationToken.None);
            Check(read.Points.Length==2&&read.Points[0].Frequency==1000&&read.Points[0].Loss==1.175&&read.Points[1].Loss==2.75,
                "saved result round-trips through the numbered cable-loss XML reader");
            Check(!Directory.EnumerateFiles(root,"*.tmp",SearchOption.AllDirectories).Any(),"archive leaves no partial files");
            var blocked=Path.Combine(root,"not-a-directory");
            File.WriteAllText(blocked,"occupied");
            var alternate=Path.Combine(root,"user-data");
            var fallback=CableLossArchive.SaveAutomatic(blocked,alternate,points,time);
            Check(Path.GetDirectoryName(fallback)==Path.Combine(alternate,"Kablo Kayıpları"),"installed fallback goes to its own user data folder");
            bool denied=false;
            try{CableLossArchive.SaveAutomatic(blocked,blocked,points,time);}
            catch(Exception ex) when(CableLossArchive.StorageError(ex)){denied=true;}
            Check(denied,"an unwritable portable path is reported instead of being redirected silently");
            CableLossArchive.SaveManual(first,new[]{new CableLossReader.Point(1,1000,2.25)});
            Check(CableLossReader.Read(first,CancellationToken.None).Points.Single().Loss==2.25,"manual confirmed replacement remains available");
        }finally{Directory.Delete(root,true);}
    }
    static void PlotAnalysisCases(){
        var points=new[]{new CableLossReader.Point(1,1000.25,-8.125),new CableLossReader.Point(2,1000.25,double.NegativeInfinity),
            new CableLossReader.Point(3,1050,-4.625)};
        var stats=CablePlotAnalysis.Summarize(points);
        Check(stats.MinIndex==0&&stats.MaxIndex==2&&stats.FiniteCount==2&&stats.Mean==-6.375&&stats.Spread==3.5,
            "signed range stats ignore infinity without removing original measurements");
        var none=CablePlotAnalysis.Summarize(new[]{points[1]});
        Check(none.FiniteCount==0&&none.MinIndex<0&&double.IsNaN(none.Mean),"no finite measurement is not zero loss");
        string dir=Path.Combine(Path.GetTempPath(),"pcm-csv-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        string path=Path.Combine(dir,"range.csv");
        try{
            CablePlotAnalysis.SaveCsv(path,points,"S21 (dB)",false,CancellationToken.None);
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"Ölçüm;Frekans (MHz);S21 (dB)","1;1000,25;-8,125","2;1000,25;−∞","3;1050;-4,625"})
                &&File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[]{0xEF,0xBB,0xBF}),
                "Turkish CSV preserves channel, signs, duplicated frequencies and special values");
            bool raced=false;
            try{CablePlotAnalysis.SaveCsv(path,points,"S12 (dB)",false,CancellationToken.None);}
            catch(IOException){raced=true;}
            Check(raced&&File.ReadAllText(path).Contains("S21 (dB)")&&Directory.GetFiles(dir).Length==1,"unapproved replacement preserves existing CSV");
            bool canceled=false;
            try{CablePlotAnalysis.SaveCsv(path,points,"S12 (dB)",true,new CancellationToken(true));}
            catch(OperationCanceledException){canceled=true;}
            Check(canceled&&File.ReadAllText(path).Contains("S21 (dB)")&&Directory.GetFiles(dir).Length==1,
                "canceled export leaves existing target and no temporary file");
            CablePlotAnalysis.SaveCsv(path,new[]{points[2]},"S12 (dB)",true,CancellationToken.None);
            Check(File.ReadAllLines(path).SequenceEqual(new[]{"Ölçüm;Frekans (MHz);S12 (dB)","3;1050;-4,625"}),"approved replacement uses just the selected range");
        }finally{Directory.Delete(dir,true);}
    }
    static void Main(){
        PlotAnalysisCases();
        ArchiveCases();
        string path=Path.Combine(Path.GetTempPath(),"pcm-cable-"+Guid.NewGuid().ToString("N")+".xml");
        try{
            CableLossReader.Result Parse(string xml){
                File.WriteAllText(path,xml,new UTF8Encoding(false));
                return CableLossReader.Read(path,CancellationToken.None);
            }
            string Wrap(string xml)=>"<?xml version=\"1.0\" encoding=\"utf-8\"?><Kablo_Kaybı>"+xml+"</Kablo_Kaybı>";
            void Reject(string xml,string label){
                try{Parse(xml);}catch(InvalidDataException){Check(true,label);return;}
                throw new Exception("Accepted invalid XML: "+label);
            }
            var basic=Parse(Wrap("<Frekans0>900.25</Frekans0><Kayıp0>-12.375081</Kayıp0>"));
            Check(basic.Points[0].Frequency==900.25&&basic.Points[0].Loss==-12.375081&&basic.Points[0].Db=="-12,375081","preserve fractional MHz, sign and decimal magnitude");
            var varied=Parse(Wrap("<Kayıp42>-2,75</Kayıp42><Frekans2>1450</Frekans2><Frekans42>800</Frekans42>"+
                "<Frekans19>800</Frekans19><Kayıp19>0.3</Kayıp19><Kayıp2>-1.01</Kayıp2><Frekans4>1900</Frekans4><Not>ignore</Not>"));
            Check(varied.Points.Select(p=>p.Index).SequenceEqual(new[]{19,42,2})&&varied.Unmatched==1,"pair by index, report incomplete pair, preserve simultaneous readings");
            Check(varied.Points[1].Loss==-2.75&&varied.Points[0].Loss==.3,"Turkish decimal format and positive loss survive");
            Check(CableLossReader.Nearest(varied.Points,810)==1&&CableLossReader.Nearest(varied.Points,1300)==2,"numeric frequency lookup");
            Check(Parse("<Kablo_Kaybi xmlns='urn:sample'><Frekans8>0</Frekans8><Kayip8>-0.25</Kayip8></Kablo_Kaybi>").Points[0].Frequency==0,"ASCII spelling, namespace and zero frequency");
            Reject("<Kablo_Kaybı><Frekans0>2</Frekans0><Kayıp0>-1</Kayıp0>","reject truncated XML");
            Reject("<!DOCTYPE Kablo_Kaybı [<!ENTITY x '22'>]><Kablo_Kaybı><Frekans0>&x;</Frekans0><Kayıp0>-1</Kayıp0></Kablo_Kaybı>","declared entities disabled");
            Reject("<Wrong><Frekans0>2</Frekans0><Kayıp0>-1</Kayıp0></Wrong>","reject wrong root");
            Reject(Wrap("<Frekans0>800</Frekans0><Kayıp0>NaN</Kayıp0>"),"reject nonfinite data");
            Reject(Wrap("<Frekans0>800</Frekans0><Kayıp0>-1</Kayıp0><Kayıp0>-2</Kayıp0>"),"reject ambiguous duplicate index");
            Reject(Wrap("<Frekans0>800</Frekans0><Kayıp1>-1</Kayıp1>"),"do not pair different indexes");
            using(var cts=new CancellationTokenSource()){
                cts.Cancel();bool cancelled=false;
                try{CableLossReader.Read(path,cts.Token);}catch(OperationCanceledException){cancelled=true;}
                Check(cancelled,"honors cancellation");
            }
            TouchstoneCases(path);
            var repeated=new[]{
                new CableLossReader.Point(0,799,-5),
                new CableLossReader.Point(1,800,double.NegativeInfinity),
                new CableLossReader.Point(2,800,-12),
                new CableLossReader.Point(3,800,-27),
                new CableLossReader.Point(4,801,-5)};
            Check(CableLossReader.Nearest(repeated,799.9,-20)==3&&
                  CableLossReader.Nearest(repeated,800.1,-9)==2&&
                  CableLossReader.Nearest(repeated,801,-12)==4,
                  "click picks the closest drawable dB among repeated frequencies only");
            Check(CableLossReader.FrequencyLabel(1000.0001,.0001)=="1000,0001"&&
                  CableLossReader.FrequencyLabel(1000.0002,.0001)=="1000,0002",
                  "narrow sub-kHz sweeps keep distinct MHz labels");
            var gapped=Enumerable.Range(0,240).Select(i=>new CableLossReader.Point(i,1000+i,
                i<10||i==97||i>=230?double.NegativeInfinity:i==71?-90:i==161?4:-3)).ToArray();
            Check(CableLossReader.Envelope(gapped,1).SequenceEqual(new[]{10,71,161,229}),
                  "finite edge samples and real peaks survive infinite gaps in one pixel");
            var noFinite=Enumerable.Range(0,240).Select(i=>new CableLossReader.Point(i,1000+i,double.NegativeInfinity)).ToArray();
            Check(!CableLossReader.Envelope(noFinite,2).Any(),
                  "a downsampled all-gap sweep adds no fake drawable values");
            var sweep=Enumerable.Range(0,50000).Select(i=>new CableLossReader.Point(i,800+i/10d,i==3000?-90:i==2000?6:-3)).ToArray();
            var envelope=CableLossReader.Envelope(sweep,100).ToArray();
            Check(envelope.Length<=400&&envelope.First()==0&&envelope.Last()==49999&&envelope.Contains(3000)&&envelope.Contains(2000),"large graphs retain dips and peaks in bounded geometry");
            int lower=CableLossReader.Bound(sweep,950),upper=CableLossReader.Bound(sweep,1150,true);
            var zoomed=CableLossReader.Envelope(sweep,24,lower,upper).ToArray();
            Check(zoomed.Length<=96&&zoomed[0]==lower&&zoomed.Last()==upper-1&&zoomed.Contains(2000)&&zoomed.Contains(3000),
                "visible interval uses original indices and preserves extrema at a bounded cost");
            Check(CableLossReader.Nearest(sweep,850,lower,upper)==lower&&CableLossReader.Nearest(sweep,1500,lower,upper)==upper-1&&
                CableLossReader.Nearest(sweep,850,upper,upper)==-1,"zoom hover and picks cannot select outside the visible region");
            Check(CableLossReader.Bound(repeated,800)==1&&CableLossReader.Bound(repeated,800,true)==4,
                "inclusive viewport limits retain all repeated frequency samples");
        }finally{File.Delete(path);}
    }
}
