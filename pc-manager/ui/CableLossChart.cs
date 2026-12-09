using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCManager {
    internal sealed class CableLossChart : FrameworkElement {
        static readonly Typeface Face=new Typeface("Segoe UI");
        readonly DrawingVisual marker=new DrawingVisual(),hoverLayer=new DrawingVisual();
        readonly DispatcherTimer hoverTimer;
        readonly PlotRectangleDrag drag;
        internal readonly PlotViewport Viewport=new PlotViewport();
        System.Windows.Point pendingHover;
        int hoverIndex=-1,firstVisible,endVisible;
        CableLossReader.Point[] data=Array.Empty<CableLossReader.Point>();
        DrawingGroup layer;
        string heading="Kablo kaybı (dB)";
        int[] gaps=Array.Empty<int>();
        double min,max;
        Size size;
        double dpi;
        Rect plot=Rect.Empty;
        double start,end;
        IntegerYAxis yAxis;
        int selected=-1;
        internal event Action<int> Picked;
        internal CableLossChart(){
            AddVisualChild(marker);AddVisualChild(hoverLayer);ClipToBounds=true;
            drag=new PlotRectangleDrag(this,()=>plot,ClearHover,ZoomToRectangle,PickPoint);
            AddVisualChild(drag.Layer);
            hoverTimer=new DispatcherTimer(DispatcherPriority.Background,Dispatcher){Interval=TimeSpan.FromMilliseconds(24)};
            hoverTimer.Tick+=(s,e)=>{hoverTimer.Stop();UpdateHover(pendingHover);};
            Viewport.Changed+=()=>{ClearHover();plot=Rect.Empty;DrawMarker();Restyle();};
            Unloaded+=(s,e)=>ClearHover();
            System.Windows.Automation.AutomationProperties.SetName(this,"Kablo kaybı grafiği");
        }
        protected override int VisualChildrenCount=>marker==null?0:drag==null?2:3;
        protected override Visual GetVisualChild(int index){
            if(index==0&&marker!=null)return marker;
            if(index==1&&hoverLayer!=null)return hoverLayer;
            if(index==2&&drag!=null)return drag.Layer;
            throw new ArgumentOutOfRangeException(nameof(index));
        }
        static bool Finite(double value)=>!double.IsInfinity(value)&&!double.IsNaN(value);
        internal void Set(CableLossReader.Point[] points,string title){
            ClearHover();data=points;heading=title;gaps=new int[points.Length+1];
            min=double.PositiveInfinity;max=double.NegativeInfinity;
            for(int i=0;i<data.Length;i++){
                var value=data[i].Loss;bool finite=Finite(value);
                gaps[i+1]=gaps[i]+(finite?0:1);
                if(finite){min=Math.Min(min,value);max=Math.Max(max,value);}
            }
            System.Windows.Automation.AutomationProperties.SetName(this,heading+" grafiği");
            selected=-1;plot=Rect.Empty;
            Viewport.Reset();
            Viewport.SetDomain(points.Length==0?0:points[0].Frequency,points.Length==0?0:points[points.Length-1].Frequency);
            DrawMarker();Restyle();
        }
        internal void Restyle(){drag.Cancel();ClearHover();layer=null;InvalidateVisual();}
        internal void Select(int index){selected=index;DrawMarker();}
        Brush GetBrush(string key,Brush fallback)=>TryFindResource(key) as Brush??fallback;
        double X(double value)=>plot.Left+plot.Width*((value-start)/(end-start));
        double Y(double value)=>plot.Bottom-plot.Height*yAxis.Fraction(value);
        System.Windows.Point XY(CableLossReader.Point p)=>new System.Windows.Point(X(p.Frequency),Y(p.Loss));
        FormattedText Text(string text,Brush ink,double scale,double font=12)=>new FormattedText(text,
            CableLossReader.Turkish,FlowDirection.LeftToRight,Face,font,ink,scale);
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);if(ActualWidth<=0||ActualHeight<=0)return;
            var nextDpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(layer==null||size!=RenderSize||dpi!=nextDpi){
                var drawing=new DrawingGroup();
                using(var context=drawing.Open())Paint(context,nextDpi);
                drawing.Freeze();layer=drawing;size=RenderSize;dpi=nextDpi;ClearHover();DrawMarker();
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
            void Title(string suffix=""){
                var title=Text(heading+suffix+(Viewport.IsZoomed?" · Yakınlaştırıldı":""),ink,scale,15);
                title.MaxTextWidth=Math.Max(1,ActualWidth-26);title.MaxLineCount=1;title.Trimming=TextTrimming.CharacterEllipsis;
                dc.DrawText(title,new System.Windows.Point(13,9));
            }
            if(data.Length==0){
                Title();
                dc.DrawText(Text("Grafiği görmek için bir XML, .s1p veya .s2p dosyası aç.",subdued,scale),new System.Windows.Point(13,35));
                return;
            }
            if(!Finite(min)){
                Title();
                dc.DrawText(Text("Çizilebilen dB değeri yok. Ölçümler tabloda.",subdued,scale),new System.Windows.Point(13,35));
                return;
            }
            plot=new Rect(70,36,ActualWidth-90,ActualHeight-81);
            start=Viewport.IsXZoomed?Viewport.Min:data[0].Frequency;
            end=Viewport.IsXZoomed?Viewport.Max:data[data.Length-1].Frequency;
            firstVisible=CableLossReader.Bound(data,start);endVisible=CableLossReader.Bound(data,end,true);
            bool single=start==end;
            if(single){start-=1;end+=1;}
            double floor=min,ceiling=max;
            if(Viewport.IsZoomed&&firstVisible<endVisible){
                floor=double.PositiveInfinity;ceiling=double.NegativeInfinity;
                for(int i=firstVisible;i<endVisible;i++)if(Finite(data[i].Loss)){
                    floor=Math.Min(floor,data[i].Loss);ceiling=Math.Max(ceiling,data[i].Loss);
                }
                if(!Finite(floor)){floor=min;ceiling=max;}
            }
            yAxis=Viewport.Low.HasValue?IntegerYAxis.Exact(Viewport.Low.Value,Viewport.High.Value,plot.Height):IntegerYAxis.Fit(floor,ceiling,plot.Height,.08);
            Title(yAxis.Exponent==0?"":" · dB"+yAxis.ScaleSuffix);
            for(int i=0;i<yAxis.Count;i++){
                double y=plot.Bottom-yAxis.TickFraction(i)*plot.Height;
                dc.DrawLine(edge,new System.Windows.Point(plot.Left,y),new System.Windows.Point(plot.Right,y));
                if(!yAxis.ShowLabel(i,plot.Height))continue;
                var label=Text(yAxis.Label(i,CableLossReader.Turkish),subdued,scale,11);
                dc.DrawText(label,new System.Windows.Point(Math.Max(3,plot.Left-label.Width-6),y-label.Height/2));
            }
            int ticks=Math.Max(1,Math.Min(7,(int)(plot.Width/85)));
            double labelRight=-10;
            for(int i=0;i<=ticks;i++){
                double value=start+(end-start)*i/ticks,x=X(value);
                if(single){if(i!=0)continue;value=data[0].Frequency;x=X(value);}
                dc.DrawLine(edge,new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
                var label=Text(single?data[0].Mhz:CableLossReader.FrequencyLabel(value,(end-start)/ticks),subdued,scale,11);
                double labelX=Math.Max(3,Math.Min(x-label.Width/2,ActualWidth-3-label.Width));
                if(labelX<labelRight+4)continue;
                dc.DrawText(label,new System.Windows.Point(labelX,plot.Bottom+5));
                labelRight=labelX+label.Width;
            }
            var xlabel=Text("Frekans (MHz)",subdued,scale,11);
            dc.DrawText(xlabel,new System.Windows.Point(plot.Left+(plot.Width-xlabel.Width)/2,plot.Bottom+23));
            if(firstVisible>=endVisible||gaps[endVisible]-gaps[firstVisible]==endVisible-firstVisible){
                var hint=Text("Bu görünümde çizilebilen ölçüm yok. Uzaklaştırın veya Sığdır’ı kullanın.",subdued,scale);
                hint.MaxTextWidth=Math.Max(1,plot.Width-12);
                dc.DrawText(hint,new System.Windows.Point(plot.Left+6,plot.Top+8));return;
            }
            dc.PushClip(new RectangleGeometry(new Rect(plot.Left-4,plot.Top-4,plot.Width+8,plot.Height+8)));
            var path=new StreamGeometry();
            using(var outline=path.Open()){
                int previous=-1;
                foreach(int i in CableLossReader.Envelope(data,(int)Math.Ceiling(plot.Width),firstVisible,endVisible)){
                    if(!Finite(data[i].Loss)){previous=-1;continue;}
                    var point=XY(data[i]);
                    bool split=previous<0||gaps[i]!=gaps[previous+1];
                    if(split)outline.BeginFigure(point,false,false);
                    else outline.LineTo(point,true,false);
                    if(endVisible-firstVisible<=100||split&&gaps[gaps.Length-1]>0)dc.DrawEllipse(accent,null,point,2.1,2.1);
                    previous=i;
                }
            }
            path.Freeze();dc.DrawGeometry(null,new Pen(accent,1.7),path);dc.Pop();
        }
        void DrawMarker(){
            using(var dc=marker.RenderOpen()){
                if(plot.IsEmpty||selected<firstVisible||selected>=endVisible||!Finite(data[selected].Loss))return;
                if(Viewport.Low.HasValue&&!yAxis.Contains(data[selected].Loss))return;
                var accent=GetBrush("PingAccent",SystemColors.HighlightBrush);
                dc.DrawEllipse(null,new Pen(accent,1.5),XY(data[selected]),5,5);
            }
        }
        double AtX(System.Windows.Point p)=>start+(p.X-plot.Left)/plot.Width*(end-start);
        int AtPoint(System.Windows.Point p,bool exactLoss){
            int index=CableLossReader.Nearest(data,AtX(p),firstVisible,endVisible);
            if(index<0)return index;
            var frequency=data[index].Frequency;
            int first=CableLossReader.Bound(data,frequency);
            int end=CableLossReader.Bound(data,frequency,true);
            // During hover, large stacks do not trigger an O(n) repeated scan.
            if(!exactLoss&&end-first>48)return index;
            double target=(plot.Bottom-p.Y)/plot.Height,best=double.PositiveInfinity;
            for(int i=first;i<end;i++)if(Finite(data[i].Loss)){
                double distance=Math.Abs(yAxis.Fraction(data[i].Loss)-target);
                if(distance<best){index=i;best=distance;}
            }
            return index;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            pendingHover=e.GetPosition(this);
            if(!plot.Contains(pendingHover)){ClearHover();return;}
            if(!hoverTimer.IsEnabled)hoverTimer.Start();
        }
        protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);ClearHover();}
        void ClearHover(){
            hoverTimer.Stop();
            if(hoverIndex<0)return;
            hoverIndex=-1;using(hoverLayer.RenderOpen()){}
        }
        void UpdateHover(System.Windows.Point p){
            if(!plot.Contains(p)){ClearHover();return;}
            int index=AtPoint(p,false);
            if(index<0){ClearHover();return;}
            if(index==hoverIndex)return;
            hoverIndex=index;
            var sample=data[index];double x=X(sample.Frequency);
            var ink=GetBrush("PingInk",SystemColors.WindowTextBrush);
            var accent=GetBrush("PingAccent",SystemColors.HighlightBrush);
            var edge=GetBrush("PingEdge",SystemColors.ActiveBorderBrush);
            var fill=GetBrush("PingSoft",SystemColors.WindowBrush);
            using(var dc=hoverLayer.RenderOpen()){
                dc.DrawLine(new Pen(edge,1){DashStyle=DashStyles.Dot},new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
                if(Finite(sample.Loss)&&yAxis.Contains(sample.Loss))dc.DrawEllipse(accent,null,XY(sample),3,3);
                var note=Text("#"+sample.Measurement+" · "+sample.Mhz+" MHz · "+sample.Db+" dB",ink,dpi,11);
                note.MaxTextWidth=Math.Max(1,Math.Min(290,ActualWidth-26));
                note.MaxLineCount=1;note.Trimming=TextTrimming.CharacterEllipsis;
                double w=note.Width+14,left=Math.Max(6,Math.Min(p.X+12,ActualWidth-w-6)),top=plot.Top+5;
                dc.DrawRoundedRectangle(fill,new Pen(edge,1),new Rect(left,top,w,note.Height+8),5,5);
                dc.DrawText(note,new System.Windows.Point(left+7,top+4));
            }
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e){
            base.OnMouseWheel(e);
            if(e.Delta==0||(Keyboard.Modifiers&ModifierKeys.Control)==0||!Viewport.CanZoom)return;
            var p=e.GetPosition(this);if(!plot.Contains(p))return;
            drag.Cancel();e.Handled=true;Viewport.Zoom(Math.Sign(e.Delta),AtX(p));
        }
        internal void ZoomToRectangle(Rect box){
            if(plot.IsEmpty||plot.Width<=0||plot.Height<=0)return;
            var area=PlotRectangleDrag.ToValues(box,plot,Viewport.Min,Viewport.Max,yAxis);
            Viewport.Select(area.Left,area.Right,area.Low,area.High);
        }
        void PickPoint(Point p){
            int index=AtPoint(p,true);
            if(index>=0)Picked?.Invoke(index);
        }
    }
}
