using System;
using System.Globalization;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCManager {
    internal sealed class TouchstoneChart : FrameworkElement {
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        static readonly Typeface Font=new Typeface("Segoe UI");
        readonly DrawingVisual selection=new DrawingVisual(),pointer=new DrawingVisual();
        readonly PlotRectangleDrag drag;
        internal readonly PlotViewport Viewport=new PlotViewport();
        int hovered=-1,firstVisible,afterVisible;
        readonly DispatcherTimer hoverTimer;
        Point? pendingHover;
        TouchstoneReader.Sweep sweep;
        TouchstoneReader.Parameter parameter;
        bool phase,hasFiniteScale,noMatches;
        IntegerYAxis yAxis;
        DrawingGroup cachedDrawing;
        Rect plot;
        Size cachedSize;
        double cachedDpi;
        int selected=-1;
        internal event Action<int> PointPicked;
        internal TouchstoneChart(){
            AddVisualChild(selection);
            AddVisualChild(pointer);
            drag=new PlotRectangleDrag(this,()=>plot,ClearHover,ZoomToRectangle,PickPoint);
            AddVisualChild(drag.Layer);
            Viewport.Changed+=Restyle;
            hoverTimer=new DispatcherTimer(DispatcherPriority.Background,Dispatcher){Interval=TimeSpan.FromMilliseconds(24)};
            hoverTimer.Tick+=(s,e)=>{
                hoverTimer.Stop();
                var point=pendingHover;pendingHover=null;
                if(point.HasValue)RenderHover(point.Value);
            };
            Unloaded+=(s,e)=>ClearHover();
            ClipToBounds=true;Focusable=false;
            System.Windows.Automation.AutomationProperties.SetName(this,"S11 frekans grafiği");
        }
        protected override int VisualChildrenCount=>drag==null?2:3;
        protected override Visual GetVisualChild(int index)=>index==0?selection:index==1?pointer:index==2?drag.Layer:throw new ArgumentOutOfRangeException(nameof(index));
        internal void SetSweep(TouchstoneReader.Sweep value,bool emptyRange=false){
            sweep=value;noMatches=emptyRange;selected=-1;
            Viewport.Reset();
            Viewport.SetDomain(value==null?0:value.Points[0].Hz,value==null?0:value.Points[value.Points.Count-1].Hz);
            Restyle();
        }
        internal void SetMetric(TouchstoneReader.Parameter value,bool drawPhase){
            if(parameter==value&&phase==drawPhase)return;
            parameter=value;phase=drawPhase;Viewport.Reset();plot=Rect.Empty;DrawSelection();Restyle();
            System.Windows.Automation.AutomationProperties.SetName(this,parameter+(phase?" faz grafiği":" büyüklük grafiği"));
        }
        double YValue(TouchstoneReader.Point point){var value=point.At(parameter);return phase?value.Phase:value.Db;}
        internal void SetSelected(int index){if(index==selected)return;selected=index;DrawSelection();}
        internal void Restyle(){drag.Cancel();cachedDrawing=null;plot=Rect.Empty;ClearHover();DrawSelection();InvalidateVisual();}
        sealed class PointSlice : IReadOnlyList<TouchstoneReader.Point> {
            readonly IReadOnlyList<TouchstoneReader.Point> source;
            readonly int first;
            public int Count{get;}
            internal PointSlice(IReadOnlyList<TouchstoneReader.Point> source,int first,int end){
                this.source=source;this.first=first;Count=end-first;
            }
            public TouchstoneReader.Point this[int index]=>source[first+index];
            public IEnumerator<TouchstoneReader.Point> GetEnumerator(){
                for(int i=0;i<Count;i++)yield return this[i];
            }
            IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
        }
        int Boundary(double hz,bool after){
            int low=0,high=sweep.Points.Count;
            while(low<high){
                int mid=low+(high-low)/2;
                double mhz=sweep.Points[mid].Hz;
                if(mhz<hz||(after&&mhz==hz))low=mid+1;else high=mid;
            }
            return low;
        }
        int NearestVisible(double hz)=>
            firstVisible<afterVisible?Math.Max(firstVisible,Math.Min(afterVisible-1,sweep.Nearest(hz))):-1;
        protected override void OnRender(DrawingContext context){
            base.OnRender(context);
            if(ActualWidth<=0||ActualHeight<=0)return;
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(cachedDrawing==null||RenderSize!=cachedSize||dpi!=cachedDpi){
                ClearHover();
                var graph=new DrawingGroup();
                using(var dc=graph.Open())DrawGraph(dc,dpi);
                graph.Freeze();cachedDrawing=graph;cachedSize=RenderSize;cachedDpi=dpi;
                DrawSelection();
            }
            context.DrawDrawing(cachedDrawing);
        }
        Brush Ink(string resource,Brush fallback)=>TryFindResource(resource) as Brush??fallback;
        double X(double hz){
            double first=Viewport.Min,last=Viewport.Max;
            return first==last?plot.Left+plot.Width/2:plot.Left+plot.Width*((hz-first)/(last-first));
        }
        double Y(double db)=>double.IsNegativeInfinity(db)?plot.Bottom+5:
            plot.Bottom-plot.Height*yAxis.Fraction(db);
        static FormattedText Label(string text,Brush ink,double dpi,double size=11)=>
            new FormattedText(text,Turkish,FlowDirection.LeftToRight,Font,size,ink,dpi);
        void DrawGraph(DrawingContext dc,double dpi){
            var ink=Ink("PingInk",SystemColors.ControlTextBrush);
            var muted=Ink("PingMuted",SystemColors.ControlTextBrush);
            var accent=Ink("PingAccent",SystemColors.HighlightBrush);
            var grid=Ink("PingEdge",SystemColors.ActiveBorderBrush);
            var bg=Ink("PingSoft",SystemColors.WindowBrush);
            var bounds=new Rect(RenderSize);
            dc.DrawRoundedRectangle(bg,new Pen(grid,1),bounds,8,8);
            plot=Rect.Empty;
            if(ActualWidth<210||ActualHeight<95)return;
            void Title(string suffix=""){
                var title=Label(parameter+(phase?" faz (°":" (dB")+suffix+") · MHz"+
                    (Viewport.IsZoomed?" · Yakın görünüm":""),ink,dpi,13);
                title.MaxTextWidth=Math.Max(1,ActualWidth-24);title.MaxLineCount=1;title.Trimming=TextTrimming.CharacterEllipsis;
                dc.DrawText(title,new Point(12,9));
            }
            if(sweep==null){
                Title();
                var hint=Label(noMatches?"Seçili aralıkta ölçüm yok. Aralığı değiştir veya temizle.":
                    "Grafiği görmek için .s1p veya .s2p dosyası aç.",muted,dpi);
                hint.MaxTextWidth=Math.Max(1,ActualWidth-24);
                dc.DrawText(hint,new Point(12,33));return;
            }
            plot=new Rect(68,33,ActualWidth-90,ActualHeight-61);
            firstVisible=Boundary(Viewport.Min,false);afterVisible=Boundary(Viewport.Max,true);
            if(firstVisible==afterVisible){
                Title();
                plot=Rect.Empty;
                dc.DrawText(Label("Bu yakın görünümde ölçüm yok. Sığdır ile tam aralığa dön.",muted,dpi),new Point(12,33));
                return;
            }
            IReadOnlyList<TouchstoneReader.Point> points=firstVisible==0&&afterVisible==sweep.Points.Count
                ?sweep.Points:new PointSlice(sweep.Points,firstVisible,afterVisible);
            bool infinity=false;
            hasFiniteScale=false;
            double lo=double.PositiveInfinity,hi=double.NegativeInfinity;
            foreach(var point in points){
                double y=YValue(point);
                if(double.IsNaN(y)||double.IsInfinity(y)){infinity|=!phase&&double.IsNegativeInfinity(y);continue;}
                hasFiniteScale=true;lo=Math.Min(lo,y);hi=Math.Max(hi,y);
            }
            if(!hasFiniteScale){lo=-1;hi=0;}
            if(phase&&!hasFiniteScale){
                Title();
                dc.DrawText(Label("Bu ölçümlerde faz tanımsız.",muted,dpi),new Point(12,33));
                plot=Rect.Empty;return;
            }
            var gridPen=new Pen(grid,1);
            yAxis=Viewport.Low.HasValue?IntegerYAxis.Exact(Viewport.Low.Value,Viewport.High.Value,plot.Height):IntegerYAxis.Fit(lo,hi,plot.Height,.04);
            var yLabels=Enumerable.Range(0,yAxis.Count).Select(i=>yAxis.Label(i,Turkish)).ToArray();
            Title(yAxis.ScaleSuffix);
            double gutter=68;
            foreach(string yLabel in yLabels)gutter=Math.Max(gutter,Label(yLabel,muted,dpi).Width+9);
            gutter=Math.Min(gutter,ActualWidth*.48);
            plot=new Rect(gutter,plot.Y,ActualWidth-gutter-22,plot.Height);
            for(int i=0;i<yAxis.Count;i++){
                double y=plot.Bottom-yAxis.TickFraction(i)*plot.Height;
                dc.DrawLine(gridPen,new Point(plot.Left,y),new Point(plot.Right,y));
                if(hasFiniteScale&&yAxis.ShowLabel(i,plot.Height)){
                    var label=Label(yLabels[i],muted,dpi);
                    dc.DrawText(label,new Point(Math.Max(2,plot.Left-6-label.Width),y-label.Height/2));
                }
            }
            double start=Viewport.Min,end=Viewport.Max;
            int ticks=start==end?0:Math.Max(1,Math.Min(6,(int)plot.Width/110));
            string[] xLabels;
            while(true){
                var xValues=new double[ticks+1];
                double widestLabel=0;
                for(int i=0;i<=ticks;i++){
                    double f=ticks==0?.5:(double)i/ticks;
                    xValues[i]=(start*(1-f)+end*f)/1e6;
                }
                xLabels=TouchstoneReader.AxisLabels(xValues,Turkish);
                foreach(string xLabel in xLabels)widestLabel=Math.Max(widestLabel,Label(xLabel,muted,dpi).Width);
                if(ticks<=1||widestLabel+10<=plot.Width/ticks)break;
                ticks--;
            }
            for(int i=0;i<=ticks;i++){
                double f=ticks==0?.5:(double)i/ticks;
                double x=plot.Left+plot.Width*f;
                dc.DrawLine(gridPen,new Point(x,plot.Top),new Point(x,plot.Bottom));
                var label=Label(xLabels[i],muted,dpi);
                dc.DrawText(label,new Point(Math.Max(3,Math.Min(x-label.Width/2,ActualWidth-3-label.Width)),plot.Bottom+9));
            }
            if(Viewport.Low.HasValue)dc.PushClip(new RectangleGeometry(plot));
            var samples=TouchstoneReader.PlotSamples(points,(int)Math.Ceiling(plot.Width),parameter,phase);
            var line=new StreamGeometry();
            using(var path=line.Open()){
                foreach(var sample in samples){
                    var p=points[sample.Index];
                    var value=YValue(p);
                    if(double.IsNaN(value)||double.IsInfinity(value))continue;
                    var physical=new Point(X(p.Hz),Y(value));
                    if(sample.Connect)path.LineTo(physical,true,false);
                    else path.BeginFigure(physical,false,false);
                }
            }
            line.Freeze();
            dc.DrawGeometry(null,new Pen(accent,1.4),line);
            for(int i=0;i<samples.Count;i++){
                var sample=samples[i];var p=points[sample.Index];double value=YValue(p);
                if(double.IsNaN(value)||double.IsPositiveInfinity(value))continue;
                bool negativeInfinity=double.IsNegativeInfinity(value);
                bool isolated=!sample.Connect&&(i+1==samples.Count||!samples[i+1].Connect);
                if(negativeInfinity||samples.Count<=120||isolated)dc.DrawEllipse(accent,null,
                    new Point(X(p.Hz),Y(value)),negativeInfinity?1.6:2,negativeInfinity?1.6:2);
            }
            if(Viewport.Low.HasValue)dc.Pop();
            if(infinity&&!Viewport.Low.HasValue){
                var note=Label("−∞: eksenin altında",muted,dpi);
                if(note.Width+220<ActualWidth)dc.DrawText(note,new Point(ActualWidth-note.Width-12,10));
            }
        }
        void DrawSelection(){
            using(var dc=selection.RenderOpen()){
                if(sweep==null||plot.IsEmpty||selected<firstVisible||selected>=afterVisible)return;
                var p=sweep.Points[selected];
                var brush=Ink("PingAccent",SystemColors.HighlightBrush);double x=X(p.Hz);
                dc.DrawLine(new Pen(brush,1){DashStyle=DashStyles.Dash},new Point(x,plot.Top),new Point(x,plot.Bottom));
                var value=YValue(p);
                if(!double.IsNaN(value))
                    dc.DrawEllipse(Ink("PingSoft",SystemColors.WindowBrush),new Pen(brush,2),new Point(x,Y(value)),4,4);
            }
        }
        double PointerHz(Point p){
            double f=(p.X-plot.Left)/plot.Width;
            return Viewport.Min*(1-f)+Viewport.Max*f;
        }
        internal void ZoomToRectangle(Rect box){
            if(plot.IsEmpty||plot.Width<=0||plot.Height<=0)return;
            var area=PlotRectangleDrag.ToValues(box,plot,Viewport.Min,Viewport.Max,yAxis);
            Viewport.Select(area.Left,area.Right,area.Low,area.High);
        }
        void PickPoint(Point p){
            int index=NearestVisible(PointerHz(p));
            if(index>=0)PointPicked?.Invoke(index);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e){
            base.OnMouseWheel(e);
            var p=e.GetPosition(this);
            if(e.Delta==0||!Viewport.CanZoom||plot.IsEmpty||!plot.Contains(p)||(Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            drag.Cancel();e.Handled=true;Viewport.Zoom(Math.Sign(e.Delta),PointerHz(p));
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            Point p=e.GetPosition(this);
            if(plot.IsEmpty||!plot.Contains(p)){ClearHover();return;}
            pendingHover=p;
            if(!hoverTimer.IsEnabled)hoverTimer.Start();
        }
        void RenderHover(Point p){
            int index=plot.IsEmpty||!plot.Contains(p)?-1:NearestVisible(PointerHz(p));
            if(index<0){ClearHover();return;}
            if(index==hovered)return;
            hovered=index;
            var point=sweep.Points[index];double value=YValue(point),x=X(point.Hz);
            var ink=Ink("PingInk",SystemColors.ControlTextBrush);
            var accent=Ink("PingAccent",SystemColors.HighlightBrush);
            var bg=Ink("PingSoft",SystemColors.WindowBrush);
            var border=Ink("PingEdge",SystemColors.ActiveBorderBrush);
            using(var dc=pointer.RenderOpen()){
                var pen=new Pen(accent,1){DashStyle=DashStyles.Dot};
                dc.DrawLine(pen,new Point(x,plot.Top),new Point(x,plot.Bottom));
                if(yAxis.Contains(value))
                    dc.DrawEllipse(bg,new Pen(accent,1.5),new Point(x,Y(value)),3,3);
                string number=double.IsNaN(value)?"—":double.IsNegativeInfinity(value)?"−∞":value.ToString("G8",Turkish);
                string caption=(point.Hz/1e6).ToString("G9",Turkish)+" MHz · "+number+(phase?"°":" dB");
                var label=Label(caption,ink,cachedDpi>0?cachedDpi:VisualTreeHelper.GetDpi(this).PixelsPerDip);
                label.MaxTextWidth=Math.Max(20,Math.Min(270,ActualWidth-24));
                label.MaxLineCount=1;label.Trimming=TextTrimming.CharacterEllipsis;
                double width=label.Width+12;
                double left=Math.Max(6,Math.Min(x+9,ActualWidth-width-6));
                if(x+9+width>ActualWidth-6)left=Math.Max(6,x-width-9);
                var box=new Rect(left,plot.Top+4,width,label.Height+8);
                dc.DrawRoundedRectangle(bg,new Pen(border,1),box,4,4);
                dc.DrawText(label,new Point(left+6,box.Y+4));
            }
        }
        protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);ClearHover();}
        void ClearHover(){
            hoverTimer.Stop();pendingHover=null;
            if(hovered<0)return;hovered=-1;
            using(pointer.RenderOpen()){}
        }
    }
}
