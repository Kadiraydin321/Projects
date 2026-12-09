using System;
using PCManager;

static class Program {
    static int passed;
    static void Require(bool value,string name){if(!value)throw new Exception(name);passed++;}
    static bool Near(double a,double b,double tolerance=1e-8)=>Math.Abs(a-b)<=tolerance;
    static void Main(){
        foreach(var item in new[]{(100000d,"cm"),(1000d,"m"),(1d,"km")}){
            Require(RfFreeSpaceMath.TryMetres(item.Item1,item.Item2,out var m)&&m==1000,"normalizes "+item.Item2);
            Require(RfFreeSpaceMath.TryCalculate(1000,m,0,0,out var fs,out var net)&&Near(fs,92.44778322188337)
                &&Near(fs,net),"1 GHz at 1 km agrees with ITU-R P.525-5 equation (5)");
        }
        Require(RfFreeSpaceMath.TryCalculate(1000,1,0,0,out var one,out _)&&Near(one,32.44778322188337),"1 GHz at 1 metre");
        Require(RfFreeSpaceMath.TryCalculate(2000,2,4,8,3,out var four,out var adjusted)
            &&Near(four-one,20*Math.Log10(4))&&Near(adjusted,four-9),"both antenna gains subtract; other losses add");
        Require(RfFreeSpaceMath.TryCalculate(1000,1,-3,-2,out var raw,out var negativeGains)&&Near(negativeGains,raw+5),
            "negative dBi gains are valid");
        Require(RfFreeSpaceMath.TryCalculate(1000,1,20,20,out _,out var negativeLoss)&&negativeLoss<0,
            "net link gain is not clamped to zero loss");
        foreach(var invalid in new[]{0,-1,double.NaN,double.NegativeInfinity,double.PositiveInfinity}){
            Require(!RfFreeSpaceMath.TryMetres(invalid,"m",out _),"reject invalid distance");
            Require(!RfFreeSpaceMath.TryCalculate(invalid,1,0,0,out _,out _),"reject invalid frequency");
            Require(!RfFreeSpaceMath.TryCalculate(1000,invalid,0,0,out _,out _),"reject invalid raw metres");
        }
        Require(!RfFreeSpaceMath.TryMetres(1,"ft",out _),"reject unknown units");
        Require(!RfFreeSpaceMath.TryMetres(double.MaxValue,"km",out _),"reject overflow");
        Require(!RfFreeSpaceMath.TryMetres(double.Epsilon,"cm",out _),"reject underflow to zero");
        Require(!RfFreeSpaceMath.TryCalculate(1000,1,double.PositiveInfinity,0,out _,out _),"reject infinite gain");
        Require(!RfFreeSpaceMath.TryCalculate(1000,1,0,double.NaN,out _,out _),"reject NaN gain");
        Require(!RfFreeSpaceMath.TryCalculate(1000,1,0,0,-1,out _,out _),"reject negative additional loss");
        Require(RfFreeSpaceMath.TryCalculate(double.MaxValue,double.MaxValue,0,0,out _,out _),"large pair does not overflow logarithm");
        Console.WriteLine(passed+" free-space path-loss checks passed.");
    }
}
