using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    internal sealed class CableLossChart : FrameworkElement {
        static readonly Typeface Face=new Typeface("Segoe UI");
        readonly DrawingVisual marker=new DrawingVisual();
        CableLossReader.Point[] data=Array.Empty<CableLossReader.Point>();
        DrawingGroup layer;
        Size size;
        double dpi;
        Rect plot=Rect.Empty;
        double start,end,low,high;
        int selected=-1;
        internal event Action<int> Picked;
        internal CableLossChart(){
            AddVisualChild(marker);ClipToBounds=true;
            System.Windows.Automation.AutomationProperties.SetName(this,"Kablo kaybı grafiği");
        }
        protected override int VisualChildrenCount=>marker==null?0:1;
        protected override Visual GetVisualChild(int index)=>index==0&&marker!=null?marker:throw new ArgumentOutOfRangeException(nameof(index));
        internal void Set(CableLossReader.Point[] points){
            data=points;selected=-1;plot=Rect.Empty;DrawMarker();Restyle();
        }
        internal void Restyle(){layer=null;InvalidateVisual();}
        internal void Select(int index){selected=index;DrawMarker();}
        Brush GetBrush(string key,Brush fallback)=>TryFindResource(key) as Brush??fallback;
        double X(double value)=>plot.Left+plot.Width*((value-start)/(end-start));
        double Y(double value)=>plot.Bottom-plot.Height*((value-low)/(high-low));
        System.Windows.Point XY(CableLossReader.Point p)=>new System.Windows.Point(X(p.Frequency),Y(p.Loss));
        FormattedText Text(string text,Brush ink,double scale,double font=12)=>new FormattedText(text,
            CableLossReader.Turkish,FlowDirection.LeftToRight,Face,font,ink,scale);
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);if(ActualWidth<=0||ActualHeight<=0)return;
            var nextDpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(layer==null||size!=RenderSize||dpi!=nextDpi){
                var drawing=new DrawingGroup();
                using(var context=drawing.Open())Paint(context,nextDpi);
                drawing.Freeze();layer=drawing;size=RenderSize;dpi=nextDpi;DrawMarker();
            }
            dc.DrawDrawing(layer);
        }
        void Paint(DrawingContext dc,double scale){
            var ink=GetBrush("PingInk",SystemColors.WindowTextBrush);
            var subdued=GetBrush("PingMuted",SystemColors.WindowTextBrush);
            var accent=GetBrush("PingAccent",SystemColors.HighlightBrush);
            var edge=new Pen(GetBrush("PingEdge",SystemColors.ActiveBorderBrush),1);
            dc.DrawRoundedRectangle(GetBrush("PingSoft",SystemColors.WindowBrush),edge,new Rect(RenderSize),8,8);
            plot=Rect.Empty;if(ActualWidth<180||ActualHeight<105)return;
            dc.DrawText(Text("Kablo kaybı (dB)",ink,scale,15),new System.Windows.Point(13,9));
            if(data.Length==0){
                dc.DrawText(Text("Grafiği görmek için bir kablo kaybı XML dosyası aç.",subdued,scale),new System.Windows.Point(13,35));
                return;
            }
            plot=new Rect(70,36,ActualWidth-90,ActualHeight-81);
            start=data[0].Frequency;end=data[data.Length-1].Frequency;
            if(start==end){start-=1;end+=1;}
            double min=data.Min(p=>p.Loss),max=data.Max(p=>p.Loss),pad=min==max?.5:Math.Max(.02,(max-min)*.08);
            low=min-pad;high=max+pad;
            for(int i=0;i<=4;i++){
                double value=low+(high-low)*i/4,y=Y(value);
                dc.DrawLine(edge,new System.Windows.Point(plot.Left,y),new System.Windows.Point(plot.Right,y));
                var label=Text(value.ToString("G5",CableLossReader.Turkish),subdued,scale,11);
                dc.DrawText(label,new System.Windows.Point(Math.Max(3,plot.Left-label.Width-6),y-label.Height/2));
            }
            int ticks=Math.Max(1,Math.Min(7,(int)(plot.Width/85)));
            for(int i=0;i<=ticks;i++){
                double value=start+(end-start)*i/ticks,x=X(value);
                if(data.Length==1){if(i!=0)continue;value=data[0].Frequency;x=X(value);}
                dc.DrawLine(edge,new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
                var label=Text(value.ToString("G6",CableLossReader.Turkish),subdued,scale,11);
                dc.DrawText(label,new System.Windows.Point(Math.Max(3,Math.Min(x-label.Width/2,ActualWidth-3-label.Width)),plot.Bottom+5));
            }
            var xlabel=Text("Frekans (MHz)",subdued,scale,11);
            dc.DrawText(xlabel,new System.Windows.Point(plot.Left+(plot.Width-xlabel.Width)/2,plot.Bottom+23));
            dc.PushClip(new RectangleGeometry(new Rect(plot.Left-4,plot.Top-4,plot.Width+8,plot.Height+8)));
            var path=new StreamGeometry();
            using(var outline=path.Open()){
                bool first=true;
                foreach(int i in CableLossReader.Envelope(data,(int)Math.Ceiling(plot.Width))){
                    var point=XY(data[i]);
                    if(first){outline.BeginFigure(point,false,false);first=false;}
                    else outline.LineTo(point,true,false);
                    if(data.Length<=100)dc.DrawEllipse(accent,null,point,2.1,2.1);
                }
            }
            path.Freeze();dc.DrawGeometry(null,new Pen(accent,1.7),path);dc.Pop();
        }
        void DrawMarker(){
            using(var dc=marker.RenderOpen()){
                if(plot.IsEmpty||selected<0||selected>=data.Length)return;
                var accent=GetBrush("PingAccent",SystemColors.HighlightBrush);
                dc.DrawEllipse(null,new Pen(accent,1.5),XY(data[selected]),5,5);
            }
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
            base.OnMouseLeftButtonDown(e);
            var p=e.GetPosition(this);
            if(!plot.Contains(p))return;
            double f=start+(p.X-plot.Left)/plot.Width*(end-start);
            int index=CableLossReader.Nearest(data,f);
            if(index>=0)Picked?.Invoke(index);
        }
    }
}
