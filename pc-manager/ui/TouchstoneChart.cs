using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    internal sealed class TouchstoneChart : FrameworkElement {
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        static readonly Typeface Font=new Typeface("Segoe UI");
        readonly DrawingVisual selection=new DrawingVisual();
        TouchstoneReader.Sweep sweep;
        TouchstoneReader.Parameter parameter;
        bool phase,hasFiniteScale,noMatches;
        double scale=1;
        DrawingGroup cachedDrawing;
        Rect plot;
        Size cachedSize;
        double cachedDpi,lo,hi;
        int selected=-1;
        internal event Action<int> PointPicked;
        internal TouchstoneChart(){
            AddVisualChild(selection);
            ClipToBounds=true;Focusable=false;
            System.Windows.Automation.AutomationProperties.SetName(this,"S11 frekans grafiği");
        }
        protected override int VisualChildrenCount=>1;
        protected override Visual GetVisualChild(int index)=>index==0?selection:throw new ArgumentOutOfRangeException(nameof(index));
        internal void SetSweep(TouchstoneReader.Sweep value,bool emptyRange=false){
            sweep=value;noMatches=emptyRange;selected=-1;plot=Rect.Empty;DrawSelection();Restyle();
        }
        internal void SetMetric(TouchstoneReader.Parameter value,bool drawPhase){
            if(parameter==value&&phase==drawPhase)return;
            parameter=value;phase=drawPhase;plot=Rect.Empty;DrawSelection();Restyle();
            System.Windows.Automation.AutomationProperties.SetName(this,parameter+(phase?" faz grafiği":" büyüklük grafiği"));
        }
        double YValue(TouchstoneReader.Point point){var value=point.At(parameter);return phase?value.Phase:value.Db;}
        internal void SetSelected(int index){if(index==selected)return;selected=index;DrawSelection();}
        internal void Restyle(){cachedDrawing=null;InvalidateVisual();}
        protected override void OnRender(DrawingContext context){
            base.OnRender(context);
            if(ActualWidth<=0||ActualHeight<=0)return;
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if(cachedDrawing==null||RenderSize!=cachedSize||dpi!=cachedDpi){
                var graph=new DrawingGroup();
                using(var dc=graph.Open())DrawGraph(dc,dpi);
                graph.Freeze();cachedDrawing=graph;cachedSize=RenderSize;cachedDpi=dpi;
                DrawSelection();
            }
            context.DrawDrawing(cachedDrawing);
        }
        Brush Ink(string resource,Brush fallback)=>TryFindResource(resource) as Brush??fallback;
        double X(double hz){
            double first=sweep.Points[0].Hz,last=sweep.Points[sweep.Points.Count-1].Hz;
            return first==last?plot.Left+plot.Width/2:plot.Left+plot.Width*((hz-first)/(last-first));
        }
        double Y(double db)=>double.IsNegativeInfinity(db)?plot.Bottom+5:
            plot.Bottom-plot.Height*((db/scale-lo)/(hi-lo));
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
            dc.DrawText(Label(parameter+(phase?" faz (°)":" (dB)")+" · Frekans (MHz)",ink,dpi,13),new Point(12,9));
            if(sweep==null){
                var hint=Label(noMatches?"Seçili aralıkta ölçüm yok. Aralığı değiştir veya temizle.":
                    "Grafiği görmek için .s1p veya .s2p dosyası aç.",muted,dpi);
                hint.MaxTextWidth=Math.Max(1,ActualWidth-24);
                dc.DrawText(hint,new Point(12,33));return;
            }
            plot=new Rect(68,33,ActualWidth-90,ActualHeight-61);
            var points=sweep.Points;
            bool infinity=!phase&&double.IsNegativeInfinity(sweep.Lowest(parameter).At(parameter).Db);
            hasFiniteScale=false;scale=1;
            lo=double.PositiveInfinity;hi=double.NegativeInfinity;
            foreach(var point in points){
                double y=YValue(point);
                if(double.IsNaN(y)||double.IsInfinity(y))continue;
                hasFiniteScale=true;lo=Math.Min(lo,y);hi=Math.Max(hi,y);
            }
            if(!hasFiniteScale){lo=-1;hi=0;}
            else{
                if(hi==lo){
                    double padding=Math.Max(1,Math.Abs(hi)*.005);
                    lo=Math.Max(-double.MaxValue,lo-padding);hi=Math.Min(double.MaxValue,hi+padding);
                }
                // Normalize only very large values. The raw span could overflow.
                if(double.IsInfinity(hi-lo))scale=Math.Max(Math.Abs(lo),Math.Abs(hi));
                lo/=scale;hi/=scale;
            }
            if(phase&&!hasFiniteScale){
                dc.DrawText(Label("Bu ölçümlerde faz tanımsız.",muted,dpi),new Point(12,33));
                plot=Rect.Empty;return;
            }
            var gridPen=new Pen(grid,1);
            const int yTicks=3;
            var yValues=new double[yTicks+1];
            for(int i=0;i<=yTicks;i++){
                double f=(double)i/yTicks;
                yValues[i]=(lo*(1-f)+hi*f)*scale;
            }
            var yLabels=TouchstoneReader.AxisLabels(yValues,Turkish);
            double gutter=68;
            foreach(string yLabel in yLabels)gutter=Math.Max(gutter,Label(yLabel,muted,dpi).Width+9);
            gutter=Math.Min(gutter,ActualWidth*.48);
            plot=new Rect(gutter,plot.Y,ActualWidth-gutter-22,plot.Height);
            for(int i=0;i<=yTicks;i++){
                double f=(double)i/yTicks,y=plot.Bottom-f*plot.Height;
                dc.DrawLine(gridPen,new Point(plot.Left,y),new Point(plot.Right,y));
                if(hasFiniteScale){
                    var label=Label(yLabels[i],muted,dpi);
                    dc.DrawText(label,new Point(Math.Max(2,plot.Left-6-label.Width),y-label.Height/2));
                }
            }
            double start=points[0].Hz,end=points[points.Count-1].Hz;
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
            if(infinity){
                var note=Label("−∞: eksenin altında",muted,dpi);
                if(note.Width+220<ActualWidth)dc.DrawText(note,new Point(ActualWidth-note.Width-12,10));
            }
        }
        void DrawSelection(){
            using(var dc=selection.RenderOpen()){
                if(sweep==null||plot.IsEmpty||selected<0||selected>=sweep.Points.Count)return;
                var p=sweep.Points[selected];
                var brush=Ink("PingAccent",SystemColors.HighlightBrush);double x=X(p.Hz);
                dc.DrawLine(new Pen(brush,1){DashStyle=DashStyles.Dash},new Point(x,plot.Top),new Point(x,plot.Bottom));
                var value=YValue(p);
                if(!double.IsNaN(value))
                    dc.DrawEllipse(Ink("PingSoft",SystemColors.WindowBrush),new Pen(brush,2),new Point(x,Y(value)),4,4);
            }
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
            base.OnMouseLeftButtonDown(e);
            var p=e.GetPosition(this);
            if(sweep==null||plot.IsEmpty||p.X<plot.Left||p.X>plot.Right||p.Y<plot.Top||p.Y>plot.Bottom+6)return;
            double f=(p.X-plot.Left)/plot.Width;
            double hz=sweep.Points[0].Hz*(1-f)+sweep.Points[sweep.Points.Count-1].Hz*f;
            PointPicked?.Invoke(sweep.Nearest(hz));
            e.Handled=true;
        }
    }
}
