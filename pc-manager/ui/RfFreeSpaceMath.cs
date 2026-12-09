using System;

namespace PCManager {
    internal static class RfFreeSpaceMath {
        const double SpeedOfLightMetresPerSecond=299792458;

        static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
        static bool Positive(double value)=>value>0&&Finite(value);

        internal static bool TryMetres(double distance,string unit,out double metres){
            metres=0;
            if(!Positive(distance))return false;
            double converted;
            switch(unit){
                case "cm":converted=distance*.01;break;
                case "m":converted=distance;break;
                case "km":converted=distance*1000;break;
                default:return false;
            }
            if(!Positive(converted))return false;
            metres=converted;return true;
        }

        internal static bool TryCalculate(double frequencyMhz,double metres,double txGainDbi,double rxGainDbi,
            out double freeSpaceLossDb,out double netLinkLossDb)=>
            TryCalculate(frequencyMhz,metres,txGainDbi,rxGainDbi,0,out freeSpaceLossDb,out netLinkLossDb);

        internal static bool TryCalculate(double frequencyMhz,double metres,double txGainDbi,double rxGainDbi,double otherLossDb,
            out double freeSpaceLossDb,out double netLinkLossDb){
            freeSpaceLossDb=netLinkLossDb=0;
            if(!Positive(frequencyMhz)||!Positive(metres)||!Finite(txGainDbi)||!Finite(rxGainDbi)||
                !Finite(otherLossDb)||otherLossDb<0)return false;
            // ITU-R P.525-5 section 2.2, eq. (5). Evaluate the logarithm in
            // separate terms so an extreme input pair cannot overflow 4*pi*d*f.
            double raw=20*(Math.Log10(4*Math.PI*1000000/SpeedOfLightMetresPerSecond)
                +Math.Log10(frequencyMhz)+Math.Log10(metres));
            double net=raw+otherLossDb-txGainDbi-rxGainDbi;
            if(!Finite(raw)||!Finite(net))return false;
            freeSpaceLossDb=raw;netLinkLossDb=net;return true;
        }
    }
}
