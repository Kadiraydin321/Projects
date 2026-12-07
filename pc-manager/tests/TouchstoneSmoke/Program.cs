using System;
using System.IO;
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
