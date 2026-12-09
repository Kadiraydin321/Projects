using System;
using System.Linq;
using System.Threading;

namespace PCManager {
    internal static class ScpiCatalogSmoke {
        static void Require(bool condition,string description) {
            if(!condition)throw new InvalidOperationException(description);
        }

        static void Main() {
            Thread.CurrentThread.CurrentCulture=new System.Globalization.CultureInfo("tr-TR");
            var models=ScpiCatalog.Models;
            var previous=new[]{
                "E5071C","E5063A","N5221B","N5222B","N5231B","N5242B","P9374A",
                "N9000B","N9010B","N9020A","N9020B","N9030B","N9038A","N9320B",
                "N5171B","N5172B","N5181B","N5182B","E8257D","33500B","N5166B"
            };
            Require(models.Count>=85,"Expected wider model catalog");
            Require(models.Select(m=>m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()==models.Count,"Duplicate model ID");
            Require(previous.All(id=>models.Any(m=>m.Id==id)),"Existing profile model removed");

            var groups=new[]{
                ScpiModel.Family.Network,ScpiModel.Family.Spectrum,ScpiModel.Family.Generator,ScpiModel.Family.Waveform
            };
            var examples=new[]{"E5081A","N9042B","N5186A","33622A"};
            var english=new[]{"Network Analyzer","Spectrum Analyzer","Signal Generator","Waveform Generator"};
            for(var i=0;i<groups.Length;i++) {
                var group=groups[i];
                var model=models.Single(x=>x.Id==examples[i]);
                Require(model.Kind==group,"Wrong family: "+model.Id);
                Require(ScpiCatalog.FamilyLabel(group)==english[i]&&model.ToString().EndsWith(english[i],StringComparison.Ordinal),"English model label missing");
                var state=ScpiPlatform.Validate("127.0.0.1","5025",model.Id.ToLowerInvariant());
                var instrument=new ScpiInstrument(state.Model);
                Require(instrument.ProcessLine("*IDN?").Split(',')[1]==model.Id,"Identity did not reflect selected model");
                if(group==ScpiModel.Family.Network||group==ScpiModel.Family.Spectrum) {
                    instrument.ProcessLine("SWE:POIN 5");
                    var trace=instrument.ProcessLine(group==ScpiModel.Family.Network?"CALC:DATA? SDATA":"TRAC:DATA? TRACE1");
                    Require(trace.Split(',').Length==(group==ScpiModel.Family.Network?10:5),"Shared analyzer trace failed");
                } else {
                    instrument.ProcessLine("FREQ 2500;OUTP ON");
                    Require(instrument.ProcessLine("FREQ?;OUTP?")=="2500;1\n","Shared generator state failed");
                }
            }
            Require(ScpiPlatform.Validate("127.0.0.1","5025","33500B").Model.Id=="33500B","Legacy series alias failed");
            var sg=new ScpiInstrument(models.Single(x=>x.Id=="N5182B"));
            Require(sg.ProcessLine("FREQ:MODE CW;SOUR:FREQ:CW 1.25 GHz;POW -20 dBm;OUTP:MOD OFF;OUTP ON")==null,"SG setup must not return query data.");
            Require(sg.ProcessLine("FREQ:CW?;POW?;OUTP:MOD?;OUTP?;SYST:ERR?")=="1250000000;-20;0;1;0,\"No error\"\n","SG frequency, level, and RF state must round-trip.");
            Require(sg.ProcessLine("POW? MIN;POW? MAX")=="-160;30\n","SG simulated power range.");
            sg.ProcessLine("FREQ 12DBM");
            Require(sg.ProcessLine("SYST:ERR?").StartsWith("-222",StringComparison.Ordinal)&&sg.ProcessLine("FREQ?")=="1250000000\n",
                "Invalid unit must not change SG state.");
            var sa=new ScpiInstrument(models.Single(x=>x.Id=="N9020B"));
            sa.ProcessLine("INIT:CONT OFF;TRIG:SOUR IMM;TRAC1:TYPE WRIT;CALC:MARK1:STAT ON;CALC:MARK1:TRAC 1;UNIT:POW DBM;BAND:AUTO OFF");
            Require(sa.ProcessLine("FREQ:CENT 1 GHz;FREQ:SPAN 120kHz;BAND:RES 10 kHz;INIT:IMM;*OPC?;SYST:ERR?")==
                "1;0,\"No error\"\n","SA setup, units and sweep synchronization.");
            Require(sa.ProcessLine("UNIT:POW?;BAND:RES?;FREQ:CENT?;FREQ:SPAN?")=="DBM;10000;1000000000;120000\n","SA settings round-trip.");
            sa.ProcessLine("CALC:MARK1:MAX");
            double Parse(string value)=>double.Parse(value,System.Globalization.CultureInfo.InvariantCulture);
            var peak=sa.ProcessLine("CALC:MARK1:X?;CALC:MARK1:Y?").Trim().Split(';');
            Require(Math.Abs(Parse(peak[0])-1e9)<=600&&Math.Abs(Parse(peak[1])+30)<1.5,"SA marker must read simulated trace peak.");
            Require(sa.ProcessLine("TRAC:DATA? TRACE1").Split(',').Length==201,"SA marker setup must leave trace available.");
            var na=new ScpiInstrument(models.Single(x=>x.Id=="N5222B"));
            Require(na.ProcessLine("CALC:DATA? SDATA").Split(',').Length==402,"NA complex data regression.");
            Require(sa.ProcessLine("*IDN?").Contains("PCMANAGER-"),"Simulator identity keeps its simulation marker.");
            Console.WriteLine("SCPI catalog smoke passed for "+models.Count+" unique selections and all four model families.");
        }
    }
}
