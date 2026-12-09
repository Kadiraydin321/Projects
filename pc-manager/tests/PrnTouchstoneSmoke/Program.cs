using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using PCManager;

internal static class Program {
    static int count;
    static readonly int[] basic={0,1,2,3,4,-1,-1,-1,-1};
    static void Check(bool ok,string purpose){
        if(!ok)throw new Exception(purpose);
        count++;
    }
    static void Fails<T>(Action run,string purpose,string match=null) where T:Exception{
        try{run();}catch(T e){Check(match==null||e.Message.Contains(match),purpose+": "+e.Message);return;}
        throw new Exception("Unexpected success: "+purpose);
    }
    static void Main(){
        var folder=Path.Combine(Path.GetTempPath(),"pcm-prn-smoke-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("tr-TR");
            string prn=Path.Combine(folder,"in.prn"),s2p=Path.Combine(folder,"out.s2p");
            File.WriteAllText(prn,"! example\nFrekans (GHz);dB(S22);S 11 dB;S12 BÜYÜKLÜK;S21 (dB);S11 Faz (°)\n"+
                "1,05;-26,5;-17,25;-59,5;2,625;-35,5\n1;-25;-12;-60;3;27\n");
            var h=PrnTouchstone.Inspect(prn,';');
            Check(h.HasHeader&&h.SkipLines==2&&h.FrequencyUnit=="GHz"&&h.Columns[1]==2&&h.Columns[2]==4&&h.Columns[4]==1&&h.Columns[5]==5,"known reordered channels, unit and phase");
            Check(h.Columns[3]==-1,"ambiguous magnitude is not guessed");
            Fails<ArgumentException>(()=>PrnTouchstone.Read(prn,h.Columns,h.FrequencyUnit,';',h.SkipLines),"unmapped magnitude");
            h.Columns[3]=3;
            var data=PrnTouchstone.Read(prn,h.Columns,h.FrequencyUnit,';',h.SkipLines);
            Check(data.Count==2&&data[0].Mhz==1000&&data[1].Mhz==1050,"ascending order preserving converted GHz");
            Check(data[1].Db(0)==-17.25&&data[1].Db(1)==2.625&&data[1].Db(2)==-59.5&&data[1].Db(3)==-26.5,"all four magnitudes unchanged");
            Check(data[1].Phase(0)==-35.5&&data[1].Phase(1)==0&&data[1].Phase(2)==0&&data[1].Phase(3)==0,"only absent phases use zero");
            PrnTouchstone.Write(s2p,data,false);
            var text=File.ReadAllLines(s2p);
            Check(text[0]=="# MHz S DB R 50","Touchstone 1.x header");
            Check(text[2]=="1050 -17.25 -35.5 2.625 0 -59.5 0 -26.5 0","invariant standard S11 S21 S12 S22 pair order");
            var sweep=TouchstoneReader.Read(s2p,CancellationToken.None);
            Check(sweep.Ports==2&&sweep.Ohms==50&&sweep.Points[1].At(TouchstoneReader.Parameter.S21).Db==2.625&&
                sweep.Points[1].At(TouchstoneReader.Parameter.S11).Phase==-35.5,"read dual-port output in the existing app engine");
            Fails<IOException>(()=>PrnTouchstone.Write(s2p,data,false),"reject unapproved overwrite");
            File.WriteAllText(s2p,"before");
            Fails<InvalidDataException>(()=>PrnTouchstone.Write(s2p,new[]{new PrnTouchstone.Row(1,1,2,double.NaN,3,0,0,0,0)},true),
                "reject nonfinite magnitude, even at writer");
            Check(File.ReadAllText(s2p)=="before","invalid output leaves approved prior file untouched");
            PrnTouchstone.Write(s2p,data,true);
            Check(File.ReadLines(s2p).First()=="# MHz S DB R 50","approved existing file was atomically replaced");
            Check(!Directory.EnumerateFiles(folder,"*.tmp").Any(),"no partial temporary output");
            File.WriteAllText(prn,"\"S 11 Log Mag\"\n\"Frequency (Hz)\",\"dB\"\n3.000000e+005,-3.528682e+001,\n");
            h=PrnTouchstone.Inspect(prn,',');
            Check(h.FrequencyUnit=="Hz"&&h.HasHeader&&h.SkipLines==2&&h.Columns[1]==1&&h.Columns.Skip(2).All(x=>x<0),
                "documented single active-trace headers identify S11 only");
            Fails<ArgumentException>(()=>PrnTouchstone.Read(prn,h.Columns,h.FrequencyUnit,',',h.SkipLines),"single trace cannot be expanded into fabricated s2p");
            var direct=PrnTouchstone.ReadPlot(prn,h.Columns,h.FrequencyUnit,',',h.SkipLines);
            Check(direct.Parameters.SequenceEqual(new[]{TouchstoneReader.Parameter.S11})&&
                direct.Sweep.Points[0].Hz==300000&&direct.Sweep.Points[0].At(TouchstoneReader.Parameter.S11).Db==-35.28682&&
                double.IsNaN(direct.Sweep.Points[0].At(TouchstoneReader.Parameter.S21).Db)&&
                double.IsNaN(direct.Sweep.Points[0].At(TouchstoneReader.Parameter.S11).Phase)&&!direct.HasPhase(TouchstoneReader.Parameter.S11),
                "direct single trace never fabricates other parameters or phase");
            File.WriteAllText(prn,"Frequency (MHz);S21 (dB);S21 Phase;S22 (dB)\n1000;-2;90;-23\n1025;-3;88;-24\n");
            h=PrnTouchstone.Inspect(prn,';');
            direct=PrnTouchstone.ReadPlot(prn,h.Columns,h.FrequencyUnit,';',h.SkipLines);
            Check(direct.Parameters.SequenceEqual(new[]{TouchstoneReader.Parameter.S21,TouchstoneReader.Parameter.S22})&&
                direct.HasPhase(TouchstoneReader.Parameter.S21)&&!direct.HasPhase(TouchstoneReader.Parameter.S22)&&
                direct.Sweep.Lowest(TouchstoneReader.Parameter.S21).Hz==1025000000,
                "direct partial sweep preserves exact phase and extrema");
            File.AppendAllText(prn,"1050;-2;;-23\n");
            Fails<InvalidDataException>(()=>PrnTouchstone.ReadPlot(prn,h.Columns,h.FrequencyUnit,';',h.SkipLines),
                "mapped phase with a missing measurement fails instead of inserting zero","fazı");
            Fails<ArgumentException>(()=>PrnTouchstone.ReadPlot(prn,new[]{0,-1,-1,-1,-1,-1,-1,-1,-1},"MHz",';',1),
                "plot rejects zero measured channels");

            File.WriteAllText(prn,"\"Frequency (kHz)\",\"S11 (dB)\",S21,S12,S22,\n1000000,-12,3,-60,-25,\n");
            h=PrnTouchstone.Inspect(prn,',');
            data=PrnTouchstone.Read(prn,h.Columns,h.FrequencyUnit,',',h.SkipLines);
            Check(data[0].Mhz==1000&&data[0].Db(2)==-60,"comma table with quotes, trailing separator and kHz");
            File.WriteAllText(prn,"Frequency (MHz),S11,S21,S12,S22\n\"1000,25\",\"-12,5\",3,-60,-25\n");
            h=PrnTouchstone.Inspect(prn,',');
            data=PrnTouchstone.Read(prn,h.Columns,h.FrequencyUnit,',',h.SkipLines);
            Check(data[0].Mhz==1000.25&&data[0].Db(0)==-12.5,"quoted Turkish decimals in comma-delimited PRN");
            File.WriteAllText(prn,"\"1000,25\",\"-12,5\",3,-60,-25\n");
            h=PrnTouchstone.Inspect(prn,',');
            Check(!h.HasHeader&&h.SkipLines==0,"quoted decimal row is not mistaken for a header");
            File.WriteAllText(prn,"1000000000  -12\t3  -60  -25\n");
            h=PrnTouchstone.Inspect(prn,' ');
            Check(!h.HasHeader&&h.SkipLines==0&&h.FrequencyUnit==null&&h.Columns.All(x=>x==-1),"headerless files require explicit inputs");
            Check(PrnTouchstone.Read(prn,basic,"Hz",' ',0)[0].Mhz==1000,"explicit whitespace table");
            Fails<ArgumentException>(()=>PrnTouchstone.Read(prn,basic,null,' ',0),"frequency unit cannot be inferred from values");
            File.WriteAllText(prn,"1000;-12;3;;-25\n");
            Fails<InvalidDataException>(()=>PrnTouchstone.Read(prn,basic,"MHz",';',0),"missing measured value is corrupt","satır 1: S12");
            File.WriteAllText(prn,"1000;-12;3;-60;-25;\n");
            var phase=(int[])basic.Clone();phase[5]=5;
            Fails<InvalidDataException>(()=>PrnTouchstone.Read(prn,phase,"MHz",';',0),"column exists but phase value missing is corrupt","fazı");
            File.WriteAllText(prn,"1000;-12;3;-60;-25\n1000;-13;4;-50;-23\n");
            Fails<InvalidDataException>(()=>PrnTouchstone.Read(prn,basic,"MHz",';',0),"ambiguous duplicate frequency");
            var same=(int[])basic.Clone();same[2]=1;
            Fails<ArgumentException>(()=>PrnTouchstone.Read(prn,same,"MHz",';',0),"duplicate mapping rejected");
            Fails<OperationCanceledException>(()=>PrnTouchstone.Read(prn,basic,"MHz",';',0,new CancellationToken(true)),"cancellation");
            File.WriteAllText(prn,"Frequency (MHz);S11;S11;S21;S12;S22\n1000;-12;-13;3;-60;-25\n");
            Check(PrnTouchstone.Inspect(prn,';').Columns[1]==-1,"duplicate header role is not guessed");
            using(var large=File.Create(prn))large.SetLength(PrnTouchstone.MaxBytes+1);
            Fails<InvalidDataException>(()=>PrnTouchstone.Inspect(prn,';'),"input size bound");
            Console.WriteLine("PASS PRN and Touchstone conversion: "+count+" checks");
        }finally{Directory.Delete(folder,true);}
    }
}
