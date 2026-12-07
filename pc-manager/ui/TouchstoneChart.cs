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
        internal void SetSweep(TouchstoneReader.Sweep value){sweep=value;selected=-1;plot=Rect.Empty;DrawSelection();Restyle();}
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
            plot.Bottom-plot.Height*((db-lo)/(hi-lo));
        static string F(double n)=>n.ToString("G5",Turkish);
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
            dc.DrawText(Label("S11 (dB) · Frekans (MHz)",ink,dpi,13),new Point(12,9));
            if(sweep==null){dc.DrawText(Label("Grafiği görmek için .s1p dosyası aç.",muted,dpi),new Point(12,33));return;}
            plot=new Rect(68,33,ActualWidth-90,ActualHeight-61);
            var points=sweep.Points;
            bool infinity=double.IsNegativeInfinity(sweep.Best.S11),finite=false;
            lo=double.PositiveInfinity;hi=double.NegativeInfinity;
            foreach(var point in points)if(!double.IsNegativeInfinity(point.S11)){
                finite=true;lo=Math.Min(lo,point.S11);hi=Math.Max(hi,point.S11);
            }
            if(!finite){lo=-1;hi=0;}
            else if(hi==lo){
                double padding=Math.Max(1,Math.Abs(hi)*.005);
                lo=Math.Max(-double.MaxValue,lo-padding);hi+=padding;
            }
            var gridPen=new Pen(grid,1);
            for(int i=0;i<=3;i++){
                double f=i/3.0,y=plot.Bottom-f*plot.Height;
                dc.DrawLine(gridPen,new Point(plot.Left,y),new Point(plot.Right,y));
                if(finite){
                    var label=Label(F(lo*(1-f)+hi*f),muted,dpi);
                    dc.DrawText(label,new Point(Math.Max(2,plot.Left-6-label.Width),y-label.Height/2));
                }
            }
            double start=points[0].Hz,end=points[points.Count-1].Hz;
            int ticks=start==end?0:Math.Max(2,Math.Min(6,(int)plot.Width/110));
            for(int i=0;i<=ticks;i++){
                double f=ticks==0?.5:(double)i/ticks;
                double x=plot.Left+plot.Width*f;
                dc.DrawLine(gridPen,new Point(x,plot.Top),new Point(x,plot.Bottom));
                var label=Label(F((start*(1-f)+end*f)/1e6),muted,dpi);
                dc.DrawText(label,new Point(Math.Max(3,Math.Min(x-label.Width/2,ActualWidth-3-label.Width)),plot.Bottom+9));
            }
            var indices=TouchstoneReader.Envelope(points,(int)Math.Ceiling(plot.Width));
            var line=new StreamGeometry();
            using(var path=line.Open()){
                bool active=false;
                foreach(int i in indices){
                    var p=points[i];
                    if(double.IsNegativeInfinity(p.S11)){active=false;continue;}
                    var physical=new Point(X(p.Hz),Y(p.S11));
                    if(active)path.LineTo(physical,true,false);
                    else{path.BeginFigure(physical,false,false);active=true;}
                }
            }
            line.Freeze();
            dc.DrawGeometry(null,new Pen(accent,1.4),line);
            if(indices.Count<=120||infinity){
                foreach(int i in indices){
                    var p=points[i];bool negativeInfinity=double.IsNegativeInfinity(p.S11);
                    if(negativeInfinity||indices.Count<=120)dc.DrawEllipse(accent,null,
                        new Point(X(p.Hz),Y(p.S11)),negativeInfinity?1.6:2,negativeInfinity?1.6:2);
                }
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
                dc.DrawEllipse(Ink("PingSoft",SystemColors.WindowBrush),new Pen(brush,2),new Point(x,Y(p.S11)),4,4);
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
