using System;
using PCManager;

static class Program {
    static void Check(bool okay,string name) {if(!okay)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static bool Near(double l,double r)=>Math.Abs(l-r)<=1e-8*Math.Max(1,Math.Abs(r));
    static bool Reject(Action call) {try {call();return false;}catch(ArgumentException){return true;}}
    static void Main() {
        var p=RfCalculatorMath.Power(0,RfCalculatorMath.PowerUnit.Dbm,50);
        Check(Near(p.Watts,.001)&&Near(p.Vrms,Math.Sqrt(.05)),"0 dBm across 50 ohms");
        p=RfCalculatorMath.Power(2.5,RfCalculatorMath.PowerUnit.VoltsRms,75);
        Check(Near(p.Watts,6.25/75)&&Near(p.Dbm,19.20818754),"RMS into 75 ohms");
        p=RfCalculatorMath.Power(1000,RfCalculatorMath.PowerUnit.Milliwatts,50);
        Check(Near(p.Dbm,30)&&Near(p.Watts,1),"1 W is 30 dBm");
        Check(Reject(()=>RfCalculatorMath.Power(0,RfCalculatorMath.PowerUnit.Watts,50))&&
            Reject(()=>RfCalculatorMath.Power(1,RfCalculatorMath.PowerUnit.Watts,0))&&
            Reject(()=>RfCalculatorMath.Power(1e6,RfCalculatorMath.PowerUnit.Dbm,50)),"invalid power inputs");
        var m=RfCalculatorMath.Match(-20,RfCalculatorMath.MatchUnit.S11);
        Check(Near(m.ReturnLoss,20)&&Near(m.Vswr,11d/9)&&Near(m.ReflectedPercent,1),"20 dB return loss is 1% reflected power");
        m=RfCalculatorMath.Match(2,RfCalculatorMath.MatchUnit.Vswr);
        Check(Near(m.Reflection,1d/3)&&Near(m.ReturnLoss,9.54242509),"2:1 match roundtrip");
        Check(double.IsPositiveInfinity(RfCalculatorMath.Match(1,RfCalculatorMath.MatchUnit.Vswr).ReturnLoss)&&
            double.IsPositiveInfinity(RfCalculatorMath.Match(0,RfCalculatorMath.MatchUnit.ReturnLoss).Vswr),"ideal and total reflection endpoints");
        Check(RfCalculatorMath.Match(1e-18,RfCalculatorMath.MatchUnit.ReturnLoss).Vswr>1e18 &&
            RfCalculatorMath.Match(1e20,RfCalculatorMath.MatchUnit.Vswr).ReturnLoss>0,"stable near full reflection");
        Check(Reject(()=>RfCalculatorMath.Match(.99,RfCalculatorMath.MatchUnit.Vswr))&&
            Reject(()=>RfCalculatorMath.Match(1,RfCalculatorMath.MatchUnit.S11)),"reject incompatible match sign");
        var cable=RfCalculatorMath.Cable(20,false,.66,true);
        Check(Near(cable.Metres,1.9786302228)&&Near(cable.OneWayNs,10),"divide TDR time by two");
        var reverse=RfCalculatorMath.Cable(cable.Metres,true,.66,false);
        Check(Near(reverse.RoundTripNs,20)&&Near(reverse.OneWayNs,10),"invert cable delay to length");
        Check(Reject(()=>RfCalculatorMath.Cable(10,false,1.1,false))&&
            Reject(()=>RfCalculatorMath.Cable(-1,true,.66,false)),"invalid cable inputs");
        Check(RfCalculatorMath.TryNumber("0,66",out var vf)&&vf==.66&&RfCalculatorMath.TryNumber("1.5e-3",out var n)&&n==.0015&&
            !RfCalculatorMath.TryNumber("Infinity",out _),"Turkish and invariant decimal parsing");
    }
}
