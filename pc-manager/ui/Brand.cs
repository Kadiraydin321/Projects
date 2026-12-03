using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCManager {
    internal static class Brand {
        internal static ImageSource Icon(){
            using(var stream=typeof(Brand).Assembly.GetManifestResourceStream("PCManager.BrandIcon")){
                if(stream==null)return null;
                try{
                    var decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                    var frame=decoder.Frames.OrderByDescending(f=>f.PixelWidth).FirstOrDefault();
                    if(frame?.CanFreeze==true)frame.Freeze();
                    return frame;
                }catch(ArgumentException){return null;}catch(NotSupportedException){return null;}catch(IOException){return null;}
            }
        }
    }
}
