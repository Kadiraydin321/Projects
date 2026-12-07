using System;
using System.Collections.Generic;
using System.Globalization;

namespace PCManager {
    internal static class FrequencyLookup {
        internal const int Maximum=1000000000;
        internal static bool TryQuery(string text,out int value,out bool explicitUnit){
            value=0;explicitUnit=false;
            text=(text??"").Trim();
            if(text.EndsWith("MHz",StringComparison.OrdinalIgnoreCase)){
                explicitUnit=true;text=text.Substring(0,text.Length-3).TrimEnd();
            }
            if(text.Length==0||text.Length>10)return false;
            foreach(char c in text)if(c<'0'||c>'9')return false;
            return int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value<=Maximum;
        }
        internal static bool Contains(int[] values,int frequency)=>Array.BinarySearch(values,frequency)>=0;

        // The array is sorted and unique. For a prefix p with k trailing digits,
        // candidate values lie in [p*10^k, (p+1)*10^k). Search only those bounds.
        internal static int[] Suggest(int[] values,int prefix,int limit){
            var found=new List<int>();
            for(long width=1;prefix*width<=Maximum && width<=Maximum;width*=10){
                int first=(int)(prefix*width);
                long next=(prefix+1L)*width;
                int index=Array.BinarySearch(values,first);
                if(index<0)index=~index;
                while(index<values.Length&&values[index]<next){
                    found.Add(values[index++]);
                    if(found.Count==limit)return found.ToArray();
                }
                if(prefix==0)break;
            }
            return found.ToArray();
        }
    }
}
