using System;
using System.Linq;
using PCManager;

static class Program {
    static void Check(bool okay,string name) {if(!okay)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static bool Near(double l,double r)=>Math.Abs(l-r)<=1e-8*Math.Max(1,Math.Abs(r));
    static bool Reject(Action call) {try {call();return false;}catch(ArgumentException){return true;}}
    static void VerifyCableCatalog(){
        RfCableLossMath.Model Model(string name)=>RfCableLossMath.Models.Single(m=>m.Name==name);
        var suco=Model("SUCOFLEX 104");
        var budget=RfCableLossMath.Budget(suco.LossPerMetre(18000),7,0,0,suco.Ohms,false);
        Check(Math.Abs(budget.CableDb-7.70)<.02&&Near(budget.OutputDbm,-budget.CableDb),"7 m SUCOFLEX 104 at 18 GHz: typical 7.7 dB and power loss");
        var reverse=RfCableLossMath.Budget(suco.LossPerMetre(18000),7,.8,-20,50,true);
        Check(Near(reverse.TotalDb,budget.CableDb+.8)&&Near(reverse.InputDbm,-20+reverse.TotalDb)&&Near(reverse.OutputVrms,Math.Sqrt(50e-5)),"reverse required input, connector allowance and RMS conversion");
        Check(Math.Abs(Model("SUCOFLEX 106").LossPerMetre(18000)*7-5.35)<.01,
            "SUCOFLEX 106 is not substituted for another family model");
        var lmr=Model("LMR-400");
        Check(Math.Abs(lmr.LossPerMetre(5800)*30.48-10.82)<.04&&
            Math.Abs(Model("LMR-240").LossPerMetre(5800)*30.48-20.35)<.06,"manufacturer MHz coefficients are dB per 100 ft, converted to dB/m");
        var belden=Model("1694A");
        Check(belden.Ohms==75&&Near(belden.LossPerMetre(3000)*30.48,11.5)&&Near(belden.LossPerMetre(3750)*30.48,13),"75 ohm model uses published table and linear interpolation");
        Check(Near(belden.LossPerMetre(1)*30.48,.24)&&Near(belden.LossPerMetre(6000)*30.48,17.7)&&
            Reject(()=>belden.LossPerMetre(6000.01))&&Reject(()=>belden.LossPerMetre(.99))&&
            Reject(()=>suco.LossPerMetre(double.NaN))&&Reject(()=>lmr.LossPerMetre(18000)),"published endpoints only; no catalog extrapolation");
        Check(Near(RfCableLossMath.Budget(.2,10,.5,-3,75,false).OutputDbm,-5.5)&&
            Reject(()=>RfCableLossMath.Budget(-.1,10,0,0,50,false))&&
            Reject(()=>RfCableLossMath.Budget(.1,-1,0,0,50,false))&&
            Reject(()=>RfCableLossMath.Budget(.1,1,-1,0,50,false))&&
            Reject(()=>RfCableLossMath.Budget(double.MaxValue,2,0,0,50,false)),"manual dB per metre and invalid negative/overflow input");
        Check(RfCableLossMath.Models.All(model=>Uri.TryCreate(model.Source,UriKind.Absolute,out var source)&&source.Scheme=="https"),
            "every built-in cable includes a manufacturer source");
    }
    static void VerifySignalMath(){
        var pulse=RfSignalMath.Pulse(10e-6,100e-6,false,0,false);
        Check(Near(pulse.DutyPercent,10)&&Near(pulse.PrfHz,10000)&&Near(pulse.OffSeconds,90e-6)&&Near(pulse.AverageDbm.Value,-10),
            "10 us / 100 us yields 10 percent, 10 kHz and -10 dBm average");
        var fromRate=RfSignalMath.Pulse(10e-6,10000,true,-10,true);
        Check(Near(fromRate.PriSeconds,100e-6)&&Near(fromRate.OnDbm.Value,0),"PRF input and reverse average-to-on power");
        var continuous=RfSignalMath.Pulse(1e-6,1e6,true,15,false);
        Check(Near(continuous.DutyPercent,100)&&continuous.OffSeconds==0&&Near(continuous.AverageDbm.Value,15),"100 percent duty has no power correction");
        Check(!RfSignalMath.Pulse(1e-9,1e-6,false,null,false).OnDbm.HasValue,"power remains optional");
        Check(Reject(()=>RfSignalMath.Pulse(2e-6,1e-6,false,null,false))&&
            Reject(()=>RfSignalMath.Pulse(1e-6,0,true,null,false))&&Reject(()=>RfSignalMath.Pulse(1e-6,1,false,double.NaN,false))&&
            Reject(()=>RfSignalMath.Pulse(1e-6,double.Epsilon,false,null,false)),"invalid timing and power rejected");
        var quarter=RfSignalMath.ElectricalLength(299792458,.165,.66);
        Check(Near(quarter.FreeMetres,1)&&Near(quarter.CableMetres,.66)&&Near(quarter.PhaseDegrees,90)&&
            Near(quarter.Wavelengths,.25),"quarter-wave at known velocity factor");
        var multiple=RfSignalMath.ElectricalLength(299792458,1.485,.66);
        Check(Near(multiple.PhaseDegrees,810)&&Near(multiple.WrappedDegrees,90),"unwrapped and modulo phase remain distinct");
        Check(RfSignalMath.ElectricalLength(1e9,0,.66).PhaseDegrees==0&&
            Reject(()=>RfSignalMath.ElectricalLength(0,1,.66))&&Reject(()=>RfSignalMath.ElectricalLength(1e9,1,1.1)),
            "zero cable length is valid, invalid frequency and VF rejected");
    }
    static void Main() {
        VerifyCableCatalog();VerifySignalMath();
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
        Check(Math.Abs(RfCalculatorMath.Match(20,RfCalculatorMath.MatchUnit.Vswr).ReflectedPercent-81.85941043)<1e-7,
            "20:1 VSWR is not -20 dB S11");
        var visibleExample=RfCalculatorMath.Cable(10,true,.66,false);
        Check(Math.Round(visibleExample.OneWayNs,1)==50.5&&Math.Round(visibleExample.RoundTripNs)==101,
            "on-screen example: 10 m with VF 0.66");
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
