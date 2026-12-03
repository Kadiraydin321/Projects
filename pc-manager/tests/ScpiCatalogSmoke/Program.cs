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
            Console.WriteLine("SCPI catalog smoke passed for "+models.Count+" unique selections and all four model families.");
        }
    }
}
