using System;
using System.Globalization;

namespace PCManager {
    // Labels and grid positions use the same integer ticks. Measurements and
    // hover values stay unrounded and use the same screen transform.
    internal readonly struct IntegerYAxis {
        internal readonly double Low,High,Step,Divisor;
        internal readonly int Exponent,Count;
        const int MaximumIntervals=25;
        IntegerYAxis(double low,double high,double step,int exponent,double divisor,int count,double? first=null){
            Low=low;High=high;Step=step;Exponent=exponent;Divisor=divisor;Count=count;firstTick=first??low;
        }
        internal static IntegerYAxis Fit(double min,double max,double height,double padding=0){
            if(double.IsNaN(min)||double.IsNaN(max)||double.IsInfinity(min)||double.IsInfinity(max)||max<min){min=0;max=1;}
            double magnitude=Math.Max(Math.Abs(min),Math.Abs(max));
            int exponent=magnitude>=1e8?(int)Math.Floor(Math.Log10(magnitude))-5:0;
            double divisor=Math.Pow(10,exponent);
            double lo=min/divisor,hi=max/divisor;
            var pad=(hi-lo)*padding;
            lo=Math.Floor(lo-pad);hi=Math.Ceiling(hi+pad);
            if(lo==hi){lo-=1;hi+=1;}
            var intervals=double.IsNaN(height)?1:Math.Max(1,Math.Min(MaximumIntervals,Math.Floor(height/20)));
            double desired=(hi-lo)/intervals;
            double unit=Math.Max(1,Math.Pow(10,Math.Floor(Math.Log10(Math.Max(1,desired)))));
            double step=unit;
            foreach(var multiple in new[]{1.0,2.0,2.5,5.0,10.0}){
                step=Math.Ceiling(unit*multiple);
                if(step>=desired)break;
            }
            double first=Math.Floor(lo/step)*step,last=Math.Ceiling(hi/step)*step;
            int count=(int)Math.Round((last-first)/step)+1;
            return new IntegerYAxis(first,last,step,exponent,divisor,count);
        }
        internal static IntegerYAxis Exact(double min,double max,double height){
            if(!PlotViewport.ValidY(min,max))return Fit(min,max,height);
            var fitted=Fit(min,max,height);
            double low=min/fitted.Divisor,high=max/fitted.Divisor;
            double first=Math.Ceiling(low/fitted.Step)*fitted.Step;
            double last=Math.Floor(high/fitted.Step)*fitted.Step;
            int count=last<first?0:(int)Math.Round((last-first)/fitted.Step)+1;
            return new IntegerYAxis(low,high,fitted.Step,fitted.Exponent,fitted.Divisor,count,first);
        }
        readonly double firstTick;
        internal double Tick(int index)=>firstTick+index*Step;
        internal double ValueAt(double fraction)=>PlotViewport.Interpolate(Low,High,fraction)*Divisor;
        internal bool Contains(double value)=>value/Divisor>=Low&&value/Divisor<=High;
        internal double Fraction(double value)=>((value/Divisor)-Low)/(High-Low);
        internal double TickFraction(int index)=>(Tick(index)-Low)/(High-Low);
        internal bool ShowLabel(int index,double height)=>index==0||index==Count-1||
            height/(Count-1)>=15;
        internal string Label(int index,CultureInfo culture)=>Tick(index).ToString("0",culture);
        internal string ScaleSuffix=>Exponent==0?"":" × 10^"+Exponent.ToString(CultureInfo.InvariantCulture);
    }
}
