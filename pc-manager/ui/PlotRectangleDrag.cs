using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    // Only the selection overlay is redrawn while dragging; plot sampling waits for release.
    internal sealed class PlotRectangleDrag {
        internal readonly DrawingVisual Layer=new DrawingVisual();
        readonly FrameworkElement owner;
        readonly Func<Rect> bounds;
        readonly Action<Rect> selected;
        readonly Action<Point> clicked;
        readonly Action clearHover;
        Point start;
        Rect activeBounds;
        bool moved;
        internal bool Active{get;private set;}
        internal PlotRectangleDrag(FrameworkElement owner,Func<Rect> bounds,Action clearHover,Action<Rect> selected,Action<Point> clicked=null){
            this.owner=owner;this.bounds=bounds;this.clearHover=clearHover;this.selected=selected;this.clicked=clicked;
            owner.PreviewMouseLeftButtonDown+=Down;
            owner.PreviewMouseLeftButtonUp+=Up;
            owner.PreviewMouseMove+=Move;
            owner.LostMouseCapture+=(s,e)=>Cancel();
            owner.Unloaded+=(s,e)=>Cancel();
            owner.SizeChanged+=(s,e)=>Cancel();
            owner.IsVisibleChanged+=(s,e)=>{if(!owner.IsVisible)Cancel();};
        }
        internal static (double Left,double Right,double Low,double High) ToValues(Rect box,Rect plot,double min,double max,IntegerYAxis axis){
            return (PlotViewport.Interpolate(min,max,(box.Left-plot.Left)/plot.Width),
                PlotViewport.Interpolate(min,max,(box.Right-plot.Left)/plot.Width),
                axis.ValueAt((plot.Bottom-box.Bottom)/plot.Height),axis.ValueAt((plot.Bottom-box.Top)/plot.Height));
        }
        void Down(object sender,MouseButtonEventArgs e){
            var area=bounds();
            var point=e.GetPosition(owner);
            if(Active||area.IsEmpty||area.Width<=0||area.Height<=0||!area.Contains(point)||!owner.CaptureMouse())return;
            activeBounds=area;start=point;Active=true;moved=false;clearHover();e.Handled=true;
        }
        Rect Selection(Point p){
            p.X=Math.Min(activeBounds.Right,Math.Max(activeBounds.Left,p.X));
            p.Y=Math.Min(activeBounds.Bottom,Math.Max(activeBounds.Top,p.Y));
            return new Rect(start,p);
        }
        void Move(object sender,MouseEventArgs e){
            if(!Active)return;
            if(e.LeftButton!=MouseButtonState.Pressed){Cancel();return;}
            var box=Selection(e.GetPosition(owner));
            moved|=box.Width>=5||box.Height>=5;
            using(var dc=Layer.RenderOpen()){
                if(moved){
                    var brush=owner.TryFindResource("PingAccent") as Brush??SystemColors.HighlightBrush;
                    dc.PushOpacity(.2);dc.DrawRectangle(brush,null,box);dc.Pop();
                    dc.DrawRectangle(null,new Pen(brush,1){DashStyle=DashStyles.Dash},box);
                }
            }
            e.Handled=true;
        }
        void Up(object sender,MouseButtonEventArgs e){
            if(!Active)return;
            var point=e.GetPosition(owner);var box=Selection(point);
            bool click=!moved&&box.Width<5&&box.Height<5&&activeBounds.Contains(point);
            Cancel();e.Handled=true;
            if(box.Width>=5&&box.Height>=5)selected(box);
            else if(click)clicked?.Invoke(point);
        }
        internal void Cancel(){
            if(!Active)return;
            Active=false;using(Layer.RenderOpen()){}
            if(owner.IsMouseCaptured)owner.ReleaseMouseCapture();
        }
    }
}
