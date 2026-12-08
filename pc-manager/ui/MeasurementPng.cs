using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PCManager {
    static class MeasurementPng {
        const int MaxWidth=3200,MaxHeight=2000;
        const double Gap=12;
        internal struct Key {
            internal readonly string Area,Channel;
            internal readonly Color Color;
            internal Key(string area,string channel,Color color){Area=area;Channel=channel;Color=color;}
        }
        internal struct Plot {
            internal DrawingGroup Drawing;
            internal Size Size;
            internal Key[] Keys;
            internal Plot(DrawingGroup drawing,Size size,Key[] keys){
                if(drawing==null||!drawing.IsFrozen)throw new ArgumentException("Only a frozen drawing can leave the window thread.");
                Drawing=drawing;Size=size;Keys=keys;
            }
        }
        // WPF creates its off-screen render target on this STA, not on the main
        // dispatcher. No window, chart control or mutable brush crosses threads.
        internal static Task RunSta(Action action,CancellationToken token){
            if(token.IsCancellationRequested)return Task.FromCanceled(token);
            var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread=new Thread(()=>{
                Exception failure=null;bool canceled=false;
                try{token.ThrowIfCancellationRequested();action();}
                catch(OperationCanceledException){canceled=true;}
                catch(Exception ex){failure=ex;}
                finally{
                    var dispatcher=Dispatcher.FromThread(Thread.CurrentThread);
                    if(dispatcher!=null&&!dispatcher.HasShutdownStarted){
                        try{dispatcher.InvokeShutdown();}
                        catch(Exception ex){if(failure==null)failure=ex;}
                    }
                }
                if(failure!=null)done.TrySetException(failure);
                else if(canceled)done.TrySetCanceled();
                else done.TrySetResult(true);
            }){IsBackground=true,Name="PC Manager PNG",Priority=ThreadPriority.BelowNormal};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
            return done.Task;
        }
        internal static Task WriteAsync(Plot[] plots,string background,string ink,string path,CancellationToken token)=>
            RunSta(()=>{
                string target=Path.GetFullPath(path);
                if(!string.Equals(Path.GetExtension(target),".png",StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Expected a PNG target.",nameof(path));
                bool replace=File.Exists(target);
                token.ThrowIfCancellationRequested();
                Save(Render(plots,background,ink,token),target,replace,token);
            },token);
        static BitmapSource Render(Plot[] plots,string background,string ink,CancellationToken token){
            if(plots==null||plots.Length==0)throw new InvalidOperationException("No visible measurement chart.");
            double width=Gap*(plots.Length-1),height=0;
            foreach(var plot in plots){
                if(plot.Size.Width<140||plot.Size.Height<135)throw new InvalidOperationException("Measurement chart is too small.");
                width+=plot.Size.Width;height=Math.Max(height,plot.Size.Height);
            }
            var areas=plots.SelectMany(p=>p.Keys).GroupBy(k=>k.Area).ToArray();
            double chartHeight=height;
            int columns=Math.Max(1,Math.Min(3,(int)(width/214)));
            int count=areas.Length>1?Math.Min(areas.Length,columns*5):0;
            bool overflow=count>0&&areas.Length>count;
            if(count>0)height+=32+21*Math.Ceiling(count/(double)columns)+(overflow?20:0);
            double scale=Math.Min(2,Math.Min(MaxWidth/width,MaxHeight/height));
            int pixelsWide=Math.Min(MaxWidth,(int)Math.Ceiling(width*scale));
            int pixelsHigh=Math.Min(MaxHeight,(int)Math.Ceiling(height*scale));
            var visual=new DrawingVisual();
            using(var context=visual.RenderOpen()){
                context.PushTransform(new ScaleTransform(scale,scale));
                var fill=new SolidColorBrush((Color)ColorConverter.ConvertFromString(background));
                context.DrawRectangle(fill,null,new Rect(0,0,pixelsWide/scale,pixelsHigh/scale));
                double x=0;
                foreach(var plot in plots){
                    token.ThrowIfCancellationRequested();
                    context.PushTransform(new TranslateTransform(x,0));
                    context.PushClip(new RectangleGeometry(new Rect(plot.Size)));
                    context.DrawDrawing(plot.Drawing);
                    context.Pop();context.Pop();
                    x+=plot.Size.Width+Gap;
                }
                if(count>0){
                    var text=new SolidColorBrush((Color)ColorConverter.ConvertFromString(ink));
                    var tr=CultureInfo.GetCultureInfo("tr-TR");
                    var face=new Typeface("Segoe UI");
                    FormattedText Label(string value,Brush brush,double max){
                        var xLabel=new FormattedText(value,tr,FlowDirection.LeftToRight,face,11,brush,scale);
                        xLabel.MaxTextWidth=Math.Max(12,max);xLabel.MaxLineCount=1;xLabel.Trimming=TextTrimming.CharacterEllipsis;
                        return xLabel;
                    }
                    context.DrawText(Label("Dinamik alanlar",text,width-24),new Point(12,chartHeight+9));
                    double cell=(width-24)/columns;
                    for(int i=0;i<count;i++){
                        double lx=12+i%columns*cell,ly=chartHeight+30+i/columns*21;
                        var channels=areas[i].GroupBy(k=>k.Channel).Select(g=>g.First()).Take(2).ToArray();
                        double start=lx;
                        foreach(var ch in channels){
                            var keyBrush=new SolidColorBrush(ch.Color);
                            var pen=new Pen(keyBrush,1.8){DashStyle=ch.Channel=="PA 2"?DashStyles.Dash:DashStyles.Solid};
                            context.DrawLine(pen,new Point(start,ly+7),new Point(start+11,ly+7));
                            if(ch.Channel.Length>0){
                                context.DrawText(Label(ch.Channel,text,26),new Point(start+15,ly));start+=45;
                            }else start+=16;
                        }
                        context.DrawText(Label(areas[i].Key,text,cell-(start-lx)-5),new Point(start,ly));
                    }
                    if(overflow)context.DrawText(Label("+"+(areas.Length-count)+" alan",text,width-24),new Point(12,height-19));
                }
                context.Pop();
            }
            var bitmap=new RenderTargetBitmap(pixelsWide,pixelsHigh,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            token.ThrowIfCancellationRequested();
            return bitmap;
        }
        static void Save(BitmapSource bitmap,string target,bool replace,CancellationToken token){
            var temp=Path.Combine(Path.GetDirectoryName(target),".pc-manager-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                token.ThrowIfCancellationRequested();
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    png.Save(stream);
                }
                // A canceled/failed encode never truncates an existing export.
                token.ThrowIfCancellationRequested();
                if(replace)File.Replace(temp,target,null);
                else File.Move(temp,target);
            }finally{
                try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
