using System;

namespace PCManager {
    // Independent of display units: the RF charts use native Hz or MHz.
    internal sealed class PlotViewport {
        readonly double minimumSpan;
        double domainMin,domainMax;
        internal double Min{get;private set;}
        internal double Max{get;private set;}
        internal bool IsZoomed=>Min!=domainMin||Max!=domainMax;
        internal bool CanZoom=>domainMax>domainMin;
        internal bool CanZoomIn=>CanZoom&&Max-Min>Limit*(1+1e-9);
        double Limit=>Math.Min(domainMax-domainMin,Math.Max(minimumSpan,(domainMax-domainMin)/1000000));
        internal event Action Changed;
        internal PlotViewport(double minimumSpan=0){this.minimumSpan=Math.Max(0,minimumSpan);}
        internal void SetDomain(double min,double max){
            if(double.IsNaN(min)||double.IsInfinity(min)||double.IsNaN(max)||double.IsInfinity(max)||
                max<min||double.IsInfinity(max-min)){min=max=0;}
            if(domainMin==min&&domainMax==max)return;
            domainMin=min;domainMax=max;Min=min;Max=max;Changed?.Invoke();
        }
        internal void Reset(){
            if(!IsZoomed)return;
            Min=domainMin;Max=domainMax;Changed?.Invoke();
        }
        internal bool Zoom(int direction,double? anchor=null){
            if(direction==0||!CanZoom)return false;
            if(direction>0&&!CanZoomIn)return false;
            if(direction<0&&!IsZoomed)return false;
            double full=domainMax-domainMin,span=Max-Min;
            double next=Math.Max(Limit,span*(direction>0?.6:1/.6));
            if(next>=full*(1-1e-10)){Reset();return true;}
            double at=anchor??(Min+span/2);
            if(double.IsNaN(at)||double.IsInfinity(at))at=Min+span/2;
            var fraction=Math.Max(0,Math.Min(1,(at-Min)/span));
            double left=Math.Max(domainMin,Math.Min(domainMax-next,at-next*fraction));
            double right=Math.Min(domainMax,left+next);
            if(right<=left||left==Min&&right==Max)return false;
            Min=left;Max=right;Changed?.Invoke();return true;
        }
    }
}
