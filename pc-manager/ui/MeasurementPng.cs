using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCManager {
    static class MeasurementPng {
        const int MaxWidth=3200,MaxHeight=2000;
        const double Gap=12;
        // Reuse the chart's frozen drawing (without hover overlays) at its
        // current size and palette. Guard bitmap size for very large screens.
        internal static BitmapSource Capture(MeasurementChart[] charts,string background){
            if(charts==null||charts.Length==0)throw new InvalidOperationException("No visible measurement chart.");
            double width=Gap*(charts.Length-1),height=0;
            foreach(var chart in charts){
                if(chart.ActualWidth<140||chart.ActualHeight<135)
                    throw new InvalidOperationException("Measurement chart is too small.");
                width+=chart.ActualWidth;height=Math.Max(height,chart.ActualHeight);
            }
            double scale=Math.Min(2,Math.Min(MaxWidth/width,MaxHeight/height));
            int pixelsWide=Math.Min(MaxWidth,(int)Math.Ceiling(width*scale));
            int pixelsHigh=Math.Min(MaxHeight,(int)Math.Ceiling(height*scale));
            var visual=new DrawingVisual();
            using(var context=visual.RenderOpen()){
                context.PushTransform(new ScaleTransform(scale,scale));
                var fill=new SolidColorBrush((Color)ColorConverter.ConvertFromString(background));
                context.DrawRectangle(fill,null,new Rect(0,0,pixelsWide/scale,pixelsHigh/scale));
                double x=0;
                foreach(var chart in charts){
                    context.PushTransform(new TranslateTransform(x,0));
                    context.PushClip(new RectangleGeometry(new Rect(new Size(chart.ActualWidth,chart.ActualHeight))));
                    context.DrawDrawing(chart.SnapshotDrawing());
                    context.Pop();context.Pop();
                    x+=chart.ActualWidth+Gap;
                }
                context.Pop();
            }
            var bitmap=new RenderTargetBitmap(pixelsWide,pixelsHigh,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);bitmap.Freeze();return bitmap;
        }
        internal static void Save(BitmapSource bitmap,string path,bool replace){
            string target=Path.GetFullPath(path);
            if(!string.Equals(Path.GetExtension(target),".png",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Expected a PNG target.",nameof(path));
            // Don't truncate an existing file if encoding or disk IO fails.
            var temp=Path.Combine(Path.GetDirectoryName(target),".pc-manager-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    png.Save(stream);
                }
                if(replace)File.Replace(temp,target,null);
                else File.Move(temp,target);
            }finally{
                try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
