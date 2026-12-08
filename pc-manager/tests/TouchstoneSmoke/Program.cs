using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using PCManager;
static class Program {
    static void Check(bool okay,string name){if(!okay)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static TouchstoneReader.Sweep Read(string text)=>TouchstoneReader.Parse(new StringReader(text));
    static bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
    static bool Bad(string text){try{Read(text);return false;}catch(InvalidDataException){return true;}}
    static void Main(){
        var read=Read("! test\n# MHz S RI R 75\n100 0.3 0.4 ! inline comment\n200 0 0\n300 1 0");
        Check(read.Ohms==75&&read.Points.Count==3&&read.Points[0].Hz==1e8,"comments, reference, MHz and RI");
        Check(Near(read.Points[0].S11,-6.020599913)&&Near(read.Points[0].Vswr,3),"RI magnitude and VSWR");
        Check(read.Best.Hz==2e8&&double.IsPositiveInfinity(read.Best.ReturnLoss)&&read.Worst.Hz==3e8&&double.IsPositiveInfinity(read.Worst.Vswr),"extrema and infinite endpoints");
        Check(read.Nearest(1.5e8)==0&&read.Nearest(2.6e8)==2&&read.Nearest(0)==0&&read.Nearest(1e10)==2,"nearest with lower tie and boundary points");
        read=Read("# DB s KHz r 50\n2 -20 -45\n5 1 25");
        Check(read.Points[0].Hz==2000&&read.Points[0].S11==-20&&Near(read.Points[0].Vswr,1.222222222)&&double.IsNaN(read.Points[1].Vswr),"DB units and no VSWR above unity");
        read=Read("# Hz S MA\n0 .25 90\n2e3 .5 -90");
        Check(read.Points[0].Hz==0&&read.Points[1].Hz==2000&&Near(read.Points[1].Vswr,3),"Hz, MA, scientific notation and DC");
        read=Read("#\n1.2 0.1 -5\n# HZ S RI R 75\n1.21 0.1 -5");
        Check(read.Points[0].Hz==1.2e9&&read.Ohms==50&&Near(read.Points[0].S11,-20)&&read.Points[1].Hz==1.21e9,"option defaults and ignore subsequent option line");
        foreach(string invalid in new[]{"1 0 0","#\n1 2","#\n1 0 0 0","#\n1 nan 0","#\n1 -2 0","#\n1 0 0\n1 0 0",
            "#\n1 0 0\n.7 0 0","#\n1 0 0\n-2 0 0","# GHz Y RI R 50\n1 0 0","# R 0\n1 0 0","# R\n1 0 0",
            "[Version] 2.0\n#\n1 0 0","#\n1 1,2 0","# MHz kHz\n1 0 0","#\n1e308 0 0","#\n!" + new string('X',16385),"#\n! empty"})
            Check(Bad(invalid),"malformed record rejected");
        var two=TouchstoneReader.Parse(new StringReader("# GHz S DB R 50 75\n1 -10 12 20 -47 -4 77 -30 -151\n2 -11 0 23 0 -3 0 -22 0"),ports:2);
        Check(two.Ports==2&&two.Ohms==50&&two.Port2Ohms==75&&two.Points[0].Hz==1e9,"two ports and distinct references");
        var parameters=new[]{TouchstoneReader.Parameter.S11,TouchstoneReader.Parameter.S21,TouchstoneReader.Parameter.S12,TouchstoneReader.Parameter.S22};
        Check(parameters.Select(p=>two.Points[0].At(p).Db).SequenceEqual(new[]{-10d,20d,-4d,-30d}),"standard S11/S21/S12/S22 order preserves positive transmission");
        Check(parameters.Select(p=>two.Points[0].At(p).Phase).SequenceEqual(new[]{12d,-47d,77d,-151d}),"phase retained for all four parameters");
        Check(two.Lowest(TouchstoneReader.Parameter.S21).Hz==1e9&&two.Highest(TouchstoneReader.Parameter.S21).Hz==2e9&&
            Near(two.Points[0].At(TouchstoneReader.Parameter.S22).ReturnLoss,30)&&TouchstoneReader.Reflection(TouchstoneReader.Parameter.S22)&&
            !TouchstoneReader.Reflection(TouchstoneReader.Parameter.S21),"selected parameter extrema and reflection semantics");
        two=TouchstoneReader.Parse(new StringReader("# kHz S MA R 75\n10 0.5 -30 2 390 .2 100 1 25"),ports:2);
        Check(two.Port2Ohms==75&&two.Points[0].Hz==10000&&Near(two.Points[0].At(TouchstoneReader.Parameter.S21).Db,6.020599913)&&
            two.Points[0].At(TouchstoneReader.Parameter.S21).Phase==390,"MA conversion keeps positive gain and unwrapped phase");
        two=TouchstoneReader.Parse(new StringReader("# MHz S RI\n10 .5 .5 0 -2 -3 0 0 0\n5 .7 .6 60 .4\n9 .8 .4 20 .4"),ports:2);
        Check(two.NoiseRows==2&&two.Points.Count==1&&Near(two.Points[0].At(TouchstoneReader.Parameter.S11).Phase,45)&&
            Near(two.Points[0].At(TouchstoneReader.Parameter.S21).Phase,-90)&&Near(two.Points[0].At(TouchstoneReader.Parameter.S12).Phase,180)&&
            double.IsNaN(two.Points[0].At(TouchstoneReader.Parameter.S22).Phase),"RI conversion, undefined zero phase, ignored legacy noise block");
        two=TouchstoneReader.Parse(new StringReader("# Hz S RI\n1 1.7e308 1.7e308 0 0 0 0 0 0"),ports:2);
        Check(two.Points[0].S11>6000&&!double.IsInfinity(two.Points[0].S11),"RI hypot avoids overflow for large finite values");
        foreach(var invalid in new[]{"#\n1 0 0","#\n1 0 0 0 0 0 0 0","#\n1 0 0 0 0 0 0 0 0 0",
            "#\n1 0 0 0 0 0 0 0 0\n2 0 0 0 0","# MHz S RI R 50 -2\n1 0 0 0 0 0 0 0 0",
            "#\n1 0 0 0 0 0 0 0 0\n0 0 0 0 0\n2 0 0 0 0 0 0 0 0","[Version] 2.0\n#\n1 0 0 0 0 0 0 0 0"}){
            bool rejected=false;
            try{TouchstoneReader.Parse(new StringReader(invalid),ports:2);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"malformed/unsupported two-port rejected");
        }
        two=TouchstoneReader.Parse(new StringReader("# Hz S DB\n0 -20 0 0 0 -1 0 -20 0\n1 -99 0 40 -80 -1 0 -20 0\n2 -20 0 -5 80 -1 0 -20 0\n3 -20 0 0 0 -1 0 -20 0"),ports:2);
        Check(TouchstoneReader.Envelope(two.Points,1,TouchstoneReader.Parameter.S21).SequenceEqual(new[]{0,1,2,3})&&
            TouchstoneReader.Envelope(two.Points,1,TouchstoneReader.Parameter.S21,true).SequenceEqual(new[]{0,1,2,3}),"envelope retains selected magnitude and phase extrema");
        var reflection=Read("# Hz S DB\n0 -1e-17 0\n1 0 0\n2 1e-17 0");
        var expectedVswr=40/(Math.Log(10)*1e-17);
        Check(Math.Abs(reflection.Points[0].Vswr/expectedVswr-1)<1e-12&&
            double.IsPositiveInfinity(reflection.Points[1].Vswr)&&double.IsNaN(reflection.Points[2].Vswr),
            "near-zero negative dB retains finite VSWR; unity and active reflection remain distinct");
        var gap=Read("# Hz S RI\n0 1 0\n1 0 0\n2 1 1\n3 1 2\n4 1 1");
        var samples=TouchstoneReader.PlotSamples(gap.Points,1,TouchstoneReader.Parameter.S11,true);
        Check(samples.Select(x=>x.Index).SequenceEqual(new[]{0,3,4})&&
            samples.Select(x=>x.Connect).SequenceEqual(new[]{false,false,true}),
            "pixel envelope must not connect phase line across omitted undefined RI samples");
        gap=Read("# Hz S MA\n0 .1 0\n1 0 0\n2 .1 0\n3 .4 0\n4 0 0\n5 .1 0");
        samples=TouchstoneReader.PlotSamples(gap.Points,1,TouchstoneReader.Parameter.S11,false);
        Check(samples.Select(x=>x.Index).SequenceEqual(new[]{0,1,3,5})&&!samples[3].Connect,
            "a second zero-magnitude point must break the line even if only one is retained as a pixel extremum");
        var axis=TouchstoneReader.AxisLabels(new[]{1000.00001,1000.00002,1000.00003},CultureInfo.GetCultureInfo("tr-TR"));
        Check(axis.Distinct().Count()==3&&axis.All(x=>x.Contains(",")),
            "narrow frequency axis retains distinct localized labels");
        axis=TouchstoneReader.AxisLabels(new[]{-20.000001,-20.000002,-20.000003},CultureInfo.InvariantCulture);
        Check(axis.Distinct().Count()==3,"narrow magnitude axis retains distinct labels");
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".S2P");
        try{
            File.WriteAllText(path,"# Hz S DB\n1 -10 0 12 0 -30 0 -15 0");
            Check(TouchstoneReader.Read(path,CancellationToken.None).Points[0].At(TouchstoneReader.Parameter.S21).Db==12,"file import detects .S2P extension");
        }finally{File.Delete(path);}
        var many=new StringBuilder("# Hz S DB\n");
        for(int i=0;i<100000;i++)many.Append(i).Append(" -23 0\n");
        read=Read(many.ToString());
        Check(read.Points.Count==100000&&read.Nearest(75500)==75500,"bounded large sweep keeps every row");
        many.Append("100000 -23 0");
        Check(Bad(many.ToString()),"reject more than 100.000 points");
        var narrow=Read("# Hz S DB\n0 -20 0\n1 -80 0\n2 -1 0\n3 -10 0\n4 -11 0\n5 -21 0\n6 -30 0");
        var envelope=TouchstoneReader.Envelope(narrow.Points,1);
        Check(envelope.SequenceEqual(new[]{0,1,2,6}),"one column retains endpoints, peaks, and source order");
        narrow=Read("# Hz S DB\n0 -20 0\n1 -1 0\n2 -80 0\n3 -10 0\n4 -15 0");
        Check(TouchstoneReader.Envelope(narrow.Points,1).SequenceEqual(new[]{0,1,2,4}),"peak before trough preserves order");
        narrow=Read("# Hz S MA\n0 .1 0\n1 0 0\n2 .1 0");
        Check(TouchstoneReader.Envelope(narrow.Points,1).SequenceEqual(new[]{0,1,2}),"negative-infinity reflection retained");
        envelope=TouchstoneReader.Envelope(read.Points,480);
        Check(envelope.Count<=1920&&envelope[0]==0&&envelope[envelope.Count-1]==99999&&
            envelope.Zip(envelope.Skip(1),(a,b)=>a<b).All(x=>x),"100.000 points bounded by screen columns");
        using(var cancel=new CancellationTokenSource()){
            cancel.Cancel();
            bool stopped=false;
            try{TouchstoneReader.Parse(new StringReader("#\n1 0 0"),cancel.Token);}catch(OperationCanceledException){stopped=true;}
            Check(stopped,"cancellable import");
        }
    }
}
