using System;
using PCManager;

internal static class Program {
    static void Need(bool ok,string text){if(!ok)throw new InvalidOperationException(text);Console.WriteLine("PASS "+text);}
    static void Main(){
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
