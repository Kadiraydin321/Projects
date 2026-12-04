using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        UIElement BuildMeasurement(){
            var root=new Grid();
            root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            var controls=new StackPanel{Margin=new Thickness(0,0,0,10)};
            root.Children.Add(controls);
            var bar=Buttons(); controls.Children.Add(bar);
            var choose=new Button{Content="Excel dosyasını aç…",Tag="primary",Margin=new Thickness(0,0,8,6)};
            bar.Children.Add(choose);
            var paView=new Button{Content="PA karşılaştırması",IsEnabled=false,Margin=new Thickness(0,0,6,6)};
            var pulseView=new Button{Content="Darbe ölçümleri",IsEnabled=false,Margin=new Thickness(0,0,6,6)};
            bar.Children.Add(paView);bar.Children.Add(pulseView);
            var notice=new InlineNotice("Başlamak için bir .xlsx dosyası seç.");controls.Children.Add(notice);
            var filters=new WrapPanel{Visibility=Visibility.Collapsed};controls.Children.Add(filters);
            var areas=new WrapPanel{Margin=new Thickness(0,0,12,0)};
            var areaBox=new ScrollViewer{Content=areas,MaxHeight=86,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var caption=Note("Dinamik alanlar · birden fazla seçebilirsin");controls.Children.Add(caption);
            caption.Visibility=Visibility.Collapsed;areaBox.Visibility=Visibility.Collapsed;controls.Children.Add(areaBox);
            var pa1=new CheckBox{Content="PA 1",IsChecked=true,Margin=new Thickness(0,2,16,0)};
            var pa2=new CheckBox{Content="PA 2",IsChecked=true,Margin=new Thickness(0,2,16,0)};
            filters.Children.Add(pa1);filters.Children.Add(pa2);
            var meta=Note("");meta.Margin=new Thickness(0,5,0,0);controls.Children.Add(meta);
            var plots=new Grid(); Grid.SetRow(plots,1);root.Children.Add(plots);
            var pa=new MeasurementChart(()=>Palette);plots.Children.Add(pa);
            var pulse=new Grid{Visibility=Visibility.Collapsed};
            pulse.ColumnDefinitions.Add(new ColumnDefinition());
            pulse.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
            pulse.ColumnDefinitions.Add(new ColumnDefinition());
            var width=new MeasurementChart(()=>Palette);
            var pri=new MeasurementChart(()=>Palette);
            Grid.SetColumn(pri,2);pulse.Children.Add(width);pulse.Children.Add(pri);plots.Children.Add(pulse);
            var items=new List<Tuple<CheckBox,MeasurementWorkbook.Group>>();
            MeasurementWorkbook.Result current=null;
            bool showPulse=false;
            void Refresh(){
                var chosen=items.Select((x,i)=>new{x,i}).Where(x=>x.x.Item1.IsChecked==true).ToList();
                var s=new List<MeasurementChart.Series>(); var w=new List<MeasurementChart.Series>();var r=new List<MeasurementChart.Series>();
                foreach(var item in chosen){
                    var g=item.x.Item2;var n=item.i;
                    if(pa1.IsChecked==true)s.Add(new MeasurementChart.Series(g,n,"PA 1",p=>p.PA1,false));
                    if(pa2.IsChecked==true)s.Add(new MeasurementChart.Series(g,n,"PA 2",p=>p.PA2,true));
                    w.Add(new MeasurementChart.Series(g,n,"",p=>p.PulseWidth,false));
                    r.Add(new MeasurementChart.Series(g,n,"",p=>p.PRI,false));
                }
                var hint=current==null?"Grafiği görmek için bir Excel dosyası aç.":chosen.Count==0?
                    "En az bir dinamik alan seç.":"Seçili ölçümlerde çizilebilir değer yok.";
                pa.Set("PA karşılaştırması","Genlik",s,true,s.Count==0&&chosen.Count>0?"PA 1 veya PA 2’yi seç.":hint);
                width.Set("Pulse Width", current?.PulseWidthLabel??"Pulse Width",w,false,hint);
                pri.Set("PRI", current?.PRILabel??"PRI",r,false,hint);
                plots.Visibility=Visibility.Visible;
                pa.Visibility=showPulse?Visibility.Collapsed:Visibility.Visible;
                pulse.Visibility=showPulse?Visibility.Visible:Visibility.Collapsed;
                paView.IsEnabled=current!=null&&showPulse;pulseView.IsEnabled=current!=null&&!showPulse;
                filters.Visibility=current!=null&&!showPulse?Visibility.Visible:Visibility.Collapsed;
                caption.Visibility=areaBox.Visibility=current!=null?Visibility.Visible:Visibility.Collapsed;
                meta.Text=chosen.Count==0?"":chosen.Count+" dinamik alan · "+chosen.Sum(x=>x.x.Item2.Points.Count)+" ölçüm satırı";
                foreach(var item in items.Select((x,i)=>new{x,i})){
                    item.x.Item1.Foreground=MeasurementChart.SeriesBrush(Palette,item.i);
                }
            }
            paView.Click+=(s,e)=>{showPulse=false;Refresh();};
            pulseView.Click+=(s,e)=>{showPulse=true;Refresh();};
            theme.SelectionChanged+=(s,e)=>Refresh();
            pa1.Checked+= (s,e)=>Refresh();pa1.Unchecked+=(s,e)=>Refresh();
            pa2.Checked+= (s,e)=>Refresh();pa2.Unchecked+=(s,e)=>Refresh();
            choose.Click+=async (s,e)=>{
                if(!choose.IsEnabled)return;
                var dialog=new Microsoft.Win32.OpenFileDialog{Title="Ölçüm Excel dosyasını seç",CheckFileExists=true,Filter="Excel çalışma kitabı (*.xlsx)|*.xlsx"};
                if(dialog.ShowDialog(this)!=true)return;
                choose.IsEnabled=false;notice.Text="Excel dosyası okunuyor…";
                try{
                    var result=await Task.Run(()=>MeasurementWorkbook.Read(dialog.FileName));
                    if(closing)return;
                    current=result; showPulse=false;
                    areas.Children.Clear();items.Clear();
                    foreach(var g in result.Groups){
                        var option=new CheckBox{Content=g.Name,IsChecked=items.Count==0,Margin=new Thickness(0,0,14,5),ToolTip=g.Name};
                        option.Checked+=(sender,eventArgs)=>Refresh();option.Unchecked+=(sender,eventArgs)=>Refresh();
                        items.Add(Tuple.Create(option,g));areas.Children.Add(option);
                    }
                    var label=Path.GetFileName(dialog.FileName)+" · "+result.Sheet;
                    if(result.Skipped>0)notice.Warn(label+" · Geçerli frekans, dinamik alan veya ölçüm içermeyen "+result.Skipped+" satır çizilmedi.");
                    else notice.Text=label;
                    Refresh();
                }catch(Exception ex){
                    if(closing)return;
                    current=null;showPulse=false;areas.Children.Clear();items.Clear();Refresh();
                    notice.Error(ex is InvalidDataException?ex.Message:"Excel dosyası okunamadı. Dosyanın geçerli bir .xlsx olduğundan ve erişilebildiğinden emin ol.");
                }finally{choose.IsEnabled=true;}
            };
            Refresh();return root;
        }
    }

    sealed class MeasurementChart : FrameworkElement {
        internal sealed class Series {
            internal readonly MeasurementWorkbook.Group Group;
            internal readonly string Name;
            internal readonly Func<MeasurementWorkbook.Point,double> Value;
            internal readonly int ColorIndex;
            internal readonly bool Dashed;
            internal Series(MeasurementWorkbook.Group group,int color,string name,Func<MeasurementWorkbook.Point,double> value,bool dashed){
                Group=group;Name=name;Value=value;ColorIndex=color;Dashed=dashed;
            }
        }
        static readonly CultureInfo Tr=CultureInfo.GetCultureInfo("tr-TR");
        static readonly Typeface Face=new Typeface("Segoe UI");
        static readonly string[] LightColors={"#2456D9","#9C4211","#157251","#8C3BC2","#A12E59","#246578","#77520F","#4C586F"};
        static readonly string[] DarkColors={"#94C4FF","#FFBD87","#82E2AF","#D3B0FF","#FFA5CB","#73DFE7","#F0D978","#C4CFE6"};
        readonly Func<ThemePalette> palette;
        List<Series> series=new List<Series>();
        string title="", axisTitle="",hint="";
        Rect plot;
        double from,to,low,high,step;
        double? hover;
        readonly ToolTip readout=new ToolTip{StaysOpen=true};
        readonly TextBlock readoutText=new TextBlock();
        internal MeasurementChart(Func<ThemePalette> palette){
            this.palette=palette;ClipToBounds=true;
            readout.Content=readoutText;readout.PlacementTarget=this;
            readout.Placement=System.Windows.Controls.Primitives.PlacementMode.Mouse;
        }
        internal static Brush SeriesBrush(ThemePalette p,int index)=>BrushOf((p.Id=="dark"?DarkColors:LightColors)[index%LightColors.Length]);
        internal void Set(string title,string axisTitle,List<Series> candidates,bool amplitude,string hint){
            ClearHover();
            this.title=title;this.axisTitle=axisTitle;this.hint=hint;
            System.Windows.Automation.AutomationProperties.SetName(this,title);
            series=new List<Series>();
            double fmin=double.PositiveInfinity,fmax=double.NegativeInfinity,min=fmin,max=fmax;
            foreach(var s in candidates){
                bool any=false;
                foreach(var point in s.Group.Points){
                    double v=s.Value(point);
                    if(double.IsNaN(v))continue;
                    any=true;min=Math.Min(min,v);max=Math.Max(max,v);
                    fmin=Math.Min(fmin,point.Frequency);fmax=Math.Max(fmax,point.Frequency);
                }
                if(any)series.Add(s);
            }
            if(series.Count>0){
                from=fmin;to=fmax;if(from==to){from-=25;to+=25;}
                MeasurementWorkbook.AxisY(min,max,amplitude,out low,out high,out step);
            }
            InvalidateVisual();
        }
        static Brush BrushOf(string value)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        FormattedText Format(string text,Brush brush,double size=12)=>new FormattedText(text,Tr,FlowDirection.LeftToRight,Face,size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        void DrawText(DrawingContext dc,string text,Brush brush,double x,double y,double size=12)=>dc.DrawText(Format(text,brush,size),new System.Windows.Point(x,y));
        double X(double value)=>plot.Left+(value-from)/(to-from)*plot.Width;
        double Y(double value)=>plot.Bottom-(value-low)/(high-low)*plot.Height;

        protected override void OnRender(DrawingContext dc){
            var p=palette();var ink=BrushOf(p.Ink);var muted=BrushOf(p.Muted);
            dc.DrawRoundedRectangle(BrushOf(p.Input),new Pen(BrushOf(p.Edge),1),new Rect(RenderSize),9,9);
            if(ActualWidth<140||ActualHeight<135)return;
            DrawText(dc,title,ink,17,10,16);
            if(series.Count==0){DrawText(dc,hint,muted,17,43);return;}
            int left=72;
            plot=new Rect(left,63,ActualWidth-left-18,ActualHeight-112);
            var grid=new Pen(BrushOf(p.GridLine),1);
            DrawText(dc,axisTitle,muted,14,39);
            if(series.Any(s=>s.Name=="PA 1"||s.Name=="PA 2")){
                var legend=new List<string>();
                if(series.Any(s=>s.Name=="PA 1"))legend.Add("PA 1: düz");
                if(series.Any(s=>s.Name=="PA 2"))legend.Add("PA 2: kesikli");
                var marks=Format(string.Join("   ·   ",legend),muted);
                dc.DrawText(marks,new System.Windows.Point(Math.Max(20,ActualWidth-18-marks.Width),40));
            }
            for(double tick=Math.Ceiling(low/step)*step;tick<=high+step/1000;tick+=step){
                double y=Y(tick);dc.DrawLine(grid,new System.Windows.Point(plot.Left,y),new System.Windows.Point(plot.Right,y));
                var mark=Format(AxisValue(tick),muted);dc.DrawText(mark,new System.Windows.Point(plot.Left-8-mark.Width,y-mark.Height/2));
            }
            var xstep=25*Math.Max(1,Math.Ceiling((to-from)/(25*Math.Max(1,Math.Floor(plot.Width/70)))));
            for(double tick=Math.Ceiling(from/xstep)*xstep;tick<=to;tick+=xstep){
                double x=X(tick);dc.DrawLine(grid,new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
                var mark=Format(tick.ToString("0",Tr),muted);dc.DrawText(mark,new System.Windows.Point(x-mark.Width/2,plot.Bottom+6));
            }
            dc.DrawLine(new Pen(muted,1),plot.BottomLeft,plot.BottomRight);
            dc.DrawLine(new Pen(muted,1),plot.TopLeft,plot.BottomLeft);
            var axis=Format("Frekans (MHz)",muted);
            dc.DrawText(axis,new System.Windows.Point(plot.Left+(plot.Width-axis.Width)/2,plot.Bottom+24));
            dc.PushClip(new RectangleGeometry(plot));
            foreach(var s in series)DrawSeries(dc,s,SeriesBrush(p,s.ColorIndex));
            if(hover.HasValue){
                var x=X(hover.Value);
                dc.DrawLine(new Pen(muted,1){DashStyle=DashStyles.Dot},new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
            }
            dc.Pop();
        }
        static string AxisValue(double x)=>x==0?"0":Math.Abs(x)<0.001||Math.Abs(x)>=100000?x.ToString("0.###E+0",Tr):x.ToString("0.###",Tr);
        void DrawSeries(DrawingContext dc,Series s,Brush brush){
            var geometry=new StreamGeometry();
            using(var ctx=geometry.Open()){
                bool start=true;
                foreach(var at in s.Group.Points){
                    double val=s.Value(at);if(double.IsNaN(val)){start=true;continue;}
                    var pt=new System.Windows.Point(X(at.Frequency),Y(val));
                    if(start){ctx.BeginFigure(pt,false,false);start=false;}else ctx.LineTo(pt,true,false);
                    if(s.Group.Points.Count<=300)dc.DrawEllipse(brush,null,pt,2.5,2.5);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null,new Pen(brush,2){DashStyle=s.Dashed?DashStyles.Dash:DashStyles.Solid},geometry);
        }
        static int Lower(List<MeasurementWorkbook.Point> points,double frequency){
            int lo=0,hi=points.Count;
            while(lo<hi){int m=lo+(hi-lo)/2;if(points[m].Frequency<frequency)lo=m+1;else hi=m;}
            return lo;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);var pointer=e.GetPosition(this);
            if(series.Count==0||!plot.Contains(pointer)){ClearHover();return;}
            var target=MeasurementWorkbook.Nominal(from+(pointer.X-plot.Left)/plot.Width*(to-from));
            if(target==hover)return;
            var rows=new List<string>();
            foreach(var s in series){
                var points=s.Group.Points;
                for(int i=Lower(points,target);i<points.Count&&points[i].Frequency==target;i++){
                    var value=s.Value(points[i]);if(double.IsNaN(value))continue;
                    if(rows.Count==12){rows.Add("…");break;}
                    rows.Add(s.Group.Name+(s.Name.Length==0?"":" · "+s.Name)+": "+value.ToString("G12",Tr));
                }
                if(rows.Count>12)break;
            }
            if(rows.Count==0){ClearHover();return;}
            hover=target;
            readout.IsOpen=false;
            readoutText.Text=target.ToString("0",Tr)+" MHz\n"+string.Join("\n",rows);
            readout.IsOpen=true;InvalidateVisual();
        }
        protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);ClearHover();}
        void ClearHover(){
            readout.IsOpen=false;
            if(hover.HasValue){hover=null;InvalidateVisual();}
        }
    }
}
