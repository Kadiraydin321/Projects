using System;
using PCManager;

internal static class Program {
    static void Need(bool ok,string text){if(!ok)throw new InvalidOperationException(text);Console.WriteLine("PASS "+text);}
    static void Main(){
        var shortAxis=IntegerYAxis.Fit(-25.9,13.1,77);
        var tallAxis=IntegerYAxis.Fit(-25.9,13.1,460);
        Need(tallAxis.Count>shortAxis.Count&&tallAxis.Step==2,"tall viewport adds integer Y steps");
        var fine=IntegerYAxis.Fit(-1.08,3.02,400);
        Need(fine.Step==1&&fine.Tick(2)==0&&fine.Tick(3)==1,"signed fine axis uses 1-unit ticks and true zero");
        var tr=System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
        foreach(var axis in new[]{fine,shortAxis,tallAxis,IntegerYAxis.Fit(-20.15,-20.14,310),
            IntegerYAxis.Fit(.00012,.000125,310),IntegerYAxis.Fit(3,3,85),
            IntegerYAxis.Fit(-double.MaxValue,double.MaxValue,500)}){
            Need(axis.Count>=2&&axis.Count<=28,"integer scales are bounded");
            for(int i=0;i<axis.Count;i++){
                if(!long.TryParse(axis.Label(i,tr),out var value)||value!=axis.Tick(i)||
                    (i>0&&axis.Tick(i-1)>=axis.Tick(i)))throw new Exception("Y tick labels must be distinct integers");
            }
        }
        var huge=IntegerYAxis.Fit(-double.MaxValue,double.MaxValue,500);
        Need(huge.Exponent>0&&huge.Fraction(-double.MaxValue)>=0&&huge.Fraction(double.MaxValue)<=1,
            "extreme values stay in bounds with an explicit scale multiplier");
        Need(fine.Fraction(-.75)!=fine.Fraction(-1),"measurement values are positioned without rounding");
        var view=new PlotViewport(25);
        int events=0;view.Changed+=()=>events++;
        view.SetDomain(1000,4000);
        Need(view.CanZoomIn&&!view.IsZoomed&&events==1,"frequency domain starts fitted");
        Need(view.Zoom(1,1750)&&view.IsZoomed&&Math.Abs((1750-view.Min)/(view.Max-view.Min)-.25)<1e-8,
            "zoom retains the pointer position");
        Need(view.Zoom(-1)&&!view.IsZoomed&&view.Min==1000&&view.Max==4000,"zoom out restores the full domain");
        view.Zoom(1,4000);
        Need(view.Max==4000,"zoom at right endpoint preserves domain bounds");
        for(int i=0;i<50;i++)view.Zoom(1,4000);
        Need(!view.CanZoomIn&&view.Max-view.Min>=25,"minimum span prevents runaway zoom");
        view.SetDomain(2500,2700);
        Need(!view.IsZoomed&&view.Min==2500&&view.Max==2700,"new measurements reset the viewport");
        view.SetDomain(10,10);
        Need(!view.CanZoom&&!view.Zoom(1),"single-point graph stays valid");
        view.SetDomain(double.NaN,500);
        Need(!view.CanZoom&&!view.IsZoomed,"invalid input cannot reach the renderer");
    }
}
