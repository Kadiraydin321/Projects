using System;
using System.Collections.Generic;

namespace PCManager {
    internal sealed class PlotZoomHistory<T> {
        readonly List<T> steps=new List<T>();
        internal bool CanUndo=>steps.Count!=0;
        internal void Push(T state){
            if(steps.Count==32)steps.RemoveAt(0);
            steps.Add(state);
        }
        internal bool TryUndo(out T state){
            if(!CanUndo){state=default(T);return false;}
            int last=steps.Count-1;state=steps[last];steps.RemoveAt(last);return true;
        }
        internal void Clear()=>steps.Clear();
    }

    // Independent of display units: RF charts can use Hz or MHz.
    internal sealed class PlotViewport {
        readonly double minimumSpan;
        readonly PlotZoomHistory<(double Min,double Max,double? Low,double? High)> history=
            new PlotZoomHistory<(double,double,double?,double?)>();
        double domainMin,domainMax;
        internal double Min{get;private set;}
        internal double Max{get;private set;}
        internal double? Low{get;private set;}
        internal double? High{get;private set;}
        internal bool IsXZoomed=>Min!=domainMin||Max!=domainMax;
        internal bool IsZoomed=>IsXZoomed||Low.HasValue;
        internal bool CanUndo=>history.CanUndo;
        internal bool CanZoom=>domainMax>domainMin;
        internal bool CanZoomIn=>CanZoom&&Max-Min>Limit*(1+1e-9);
        double Limit=>Math.Min(domainMax-domainMin,Math.Max(minimumSpan,(domainMax-domainMin)/1000000));
        internal event Action Changed;
        internal PlotViewport(double minimumSpan=0){this.minimumSpan=Math.Max(0,minimumSpan);}
        static bool Finite(double x)=>!double.IsNaN(x)&&!double.IsInfinity(x);
        internal void SetDomain(double min,double max){
            if(!Finite(min)||!Finite(max)||max<min||!Finite(max-min)){min=max=0;}
            if(domainMin==min&&domainMax==max)return;
            domainMin=min;domainMax=max;history.Clear();Apply(min,max,null,null);
        }
        void Apply(double min,double max,double? low,double? high){
            Min=min;Max=max;Low=low;High=high;Changed?.Invoke();
        }
        bool Commit(double min,double max,double? low,double? high){
            if(min==Min&&max==Max&&low==Low&&high==High)return false;
            history.Push((Min,Max,Low,High));Apply(min,max,low,high);return true;
        }
        internal void Reset(){
            if(!IsZoomed&&!CanUndo)return;
            history.Clear();Apply(domainMin,domainMax,null,null);
        }
        internal void Undo(){
            if(history.TryUndo(out var previous))Apply(previous.Min,previous.Max,previous.Low,previous.High);
        }
        internal static bool ValidY(double low,double high)=>
            Finite(low)&&Finite(high)&&Finite(high-low)&&high-low>Math.Max(1e-12,Math.Max(Math.Abs(low),Math.Abs(high))*1e-12);
        internal static double Interpolate(double min,double max,double fraction){
            fraction=Math.Max(0,Math.Min(1,fraction));
            return fraction==0?min:fraction==1?max:min*(1-fraction)+max*fraction;
        }
        internal bool Select(double left,double right,double low,double high){
            if(!Finite(left)||!Finite(right)||!ValidY(low,high))return false;
            double min=Math.Max(Min,left),max=Math.Min(Max,right);
            if(CanZoom&&max<=min)return false;
            return Commit(CanZoom?min:Min,CanZoom?max:Max,low,high);
        }
        internal bool Zoom(int direction,double? anchor=null){
            if(direction==0||!CanZoom)return false;
            if(direction>0&&!CanZoomIn)return false;
            if(direction<0&&!IsXZoomed)return false;
            double full=domainMax-domainMin,span=Max-Min;
            double next=Math.Max(Limit,span*(direction>0?.6:1/.6));
            if(next>=full*(1-1e-10))return Commit(domainMin,domainMax,Low,High);
            double at=anchor??(Min+span/2);
            if(!Finite(at))at=Min+span/2;
            var fraction=Math.Max(0,Math.Min(1,(at-Min)/span));
            double left=Math.Max(domainMin,Math.Min(domainMax-next,at-next*fraction));
            double right=Math.Min(domainMax,left+next);
            return right>left&&Commit(left,right,Low,High);
        }
    }
}
