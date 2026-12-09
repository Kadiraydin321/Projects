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
        Need(view.Select(2530,2640,-22.3,-18.6)&&view.Min==2530&&view.Max==2640&&view.Low==-22.3&&view.High==-18.6,
            "rectangle preserves exact two-axis bounds");
        Need(view.Zoom(1,2570)&&view.Low==-22.3&&view.High==-18.6,"wheel zoom preserves selected vertical bounds");
        view.Undo();
        Need(view.Min==2530&&view.Max==2640&&view.Low==-22.3,"undo restores the exact rectangle after wheel zoom");
        view.Undo();
        Need(!view.IsZoomed&&!view.CanUndo&&view.Min==2500&&view.Max==2700,"undo rectangle restores unzoomed view");
        Need(!view.Select(2500,2600,double.NaN,2)&&!view.Select(2600,2500,-10,-9)&&!view.CanUndo,
            "invalid selection does not modify history");
        view.Select(2530,2640,-22.3,-18.6);
        view.Reset();
        Need(!view.IsZoomed&&!view.CanUndo&&view.Low==null,"fit clears zoom and history");
        var cropped=IntegerYAxis.Exact(-22.3,-18.6,420);
        Need(Math.Abs(cropped.Fraction(-22.3))<1e-10&&Math.Abs(cropped.Fraction(-18.6)-1)<1e-10&&
            Math.Abs(cropped.ValueAt(.5)+20.45)<1e-10&&cropped.Tick(0)==-22,"crop keeps exact edges and integer ticks");
        var subUnit=IntegerYAxis.Exact(-20.3,-20.2,420);
        Need(subUnit.Count==0&&subUnit.Fraction(-20.25)>.49&&subUnit.Fraction(-20.25)<.51,
            "sub-unit crop does not expand the selected Y range to invent ticks");
        var stack=new PlotZoomHistory<int>();
        for(int i=0;i<55;i++)stack.Push(i);
        for(int i=54;i>=23;i--)Need(stack.TryUndo(out var found)&&found==i,"bounded history step "+i);
        Need(!stack.CanUndo,"history retains at most 32 steps");
        view.SetDomain(10,10);
        Need(!view.CanZoom&&!view.Zoom(1),"single-point graph stays valid");
        Need(view.Select(10,10,-10,10)&&view.Min==10&&view.Max==10&&view.IsZoomed,"single frequency supports vertical zoom");
        view.SetDomain(double.NaN,500);
        Need(!view.CanZoom&&!view.IsZoomed,"invalid input cannot reach the renderer");
    }
}
