using System;
using System.Collections.Generic;

namespace PCManager {
    internal static class ScpiCatalog {
        // Catalog IDs are actual Keysight models unless marked as a compatibility alias.
        // The family selects shared simulator behavior, not hardware/firmware parity.
        // Sources:
        // https://helpfiles.keysight.com/kmsic/English/keysight_mcp_for_instrument_control/Content/supported-instruments.html
        // https://www.keysight.com/gw/en/assets/9923-01306/release-notes/LatestCommandSets022023.htm
        // https://www.keysight.com/in/en/assets/7018-05928/data-sheets/5992-2572.pdf
        internal static readonly IReadOnlyList<ScpiModel> Models=Build();

        static IReadOnlyList<ScpiModel> Build(){
            var list=new List<ScpiModel>();
            Add(list,ScpiModel.Family.Network,
                "E5071C", "E5061B", "E5063A", "E5080B", "E5081A",
                "N5221A", "N5222A", "N5224A", "N5225A", "N5227A",
                "N5221B", "N5222B", "N5224B", "N5225B", "N5227B",
                "N5231B", "N5232B", "N5239B", "N5241B", "N5242B", "N5244B", "N5245B", "N5247B", "N5249B",
                "N5290A", "N5291A", "P9374A", "M9800A", "M9804A");
            Add(list,ScpiModel.Family.Spectrum,
                "N9000A", "N9000B", "N9010A", "N9010B", "N9020A", "N9020B", "N9021B",
                "N9030A", "N9030B", "N9032B", "N9038A", "N9038B", "N9040B",
                "N9041B", "N9042B", "N9048B", "N9320B", "M9290A");
            Add(list,ScpiModel.Family.Generator,
                "N5166B", "N5171B", "N5172B", "N5173B", "N5181B", "N5182B", "N5183B",
                "N5185A", "N5186A", "E8257D", "E8267D", "E8663D", "N5193A", "M9383B", "M9384B", "M9484C");
            Add(list,ScpiModel.Family.Waveform,
                "33210A", "33220A", "33250A", "33521A", "33522A",
                "33509B", "33510B", "33511B", "33512B", "33519B", "33520B", "33521B", "33522B",
                "33609A", "33610A", "33611A", "33612A", "33619A", "33620A", "33621A", "33622A",
                "33500B"); // Series alias retained for profiles saved by older versions.
            return list.AsReadOnly();
        }
        static void Add(List<ScpiModel> list,ScpiModel.Family family,params string[] ids){
            foreach(var id in ids)list.Add(new ScpiModel(id,family));
        }
        internal static string FamilyLabel(ScpiModel.Family family){
            switch(family){
                case ScpiModel.Family.Network:return "Network Analyzer";
                case ScpiModel.Family.Spectrum:return "Spectrum Analyzer";
                case ScpiModel.Family.Generator:return "Signal Generator";
                case ScpiModel.Family.Waveform:return "Waveform Generator";
                default:throw new ArgumentOutOfRangeException(nameof(family));
            }
        }
    }
}
