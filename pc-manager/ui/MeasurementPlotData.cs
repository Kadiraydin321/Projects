using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PCManager {
    // Background preparation only. This file has no dependency on the window or WPF.
    internal static class MeasurementPlotData {
        internal enum Channel { PA1, PA2, PulseWidth, PRI }
        internal sealed class Request {
            internal readonly MeasurementWorkbook.Group Group;
            internal readonly int Color;
            internal readonly Channel Kind;
            internal Request(MeasurementWorkbook.Group group,int color,Channel kind){Group=group;Color=color;Kind=kind;}
            internal string Name=>Kind==Channel.PA1?"PA 1":Kind==Channel.PA2?"PA 2":"";
            internal bool Dashed=>Kind==Channel.PA2;
            internal double Read(MeasurementWorkbook.Point p){
                switch(Kind){case Channel.PA1:return p.PA1;case Channel.PA2:return p.PA2;
                    case Channel.PulseWidth:return p.PulseWidth;default:return p.PRI;}
            }
        }
        // Workbook frequencies are sorted by nominal MHz and then by source row.
        internal static void PointRange(List<MeasurementWorkbook.Point> points,double? frequency,double? start,double? end,
            out int first,out int afterLast){
            if(frequency.HasValue){
                if((start.HasValue&&frequency.Value<start.Value)||(end.HasValue&&frequency.Value>end.Value)){
                    first=afterLast=0;return;
                }
                MeasurementWorkbook.FrequencyRange(points,frequency.Value,out first,out afterLast);return;
            }
            first=start.HasValue?MeasurementWorkbook.LowerFrequency(points,start.Value):0;
            if(end.HasValue)MeasurementWorkbook.FrequencyRange(points,end.Value,out _,out afterLast);
            else afterLast=points.Count;
            if(afterLast<first)afterLast=first;
        }
        internal static bool TryBound(string text,out double? bound){
            bound=null;
            text=(text??"").Trim();
            if(text.Length==0)return true;
            if(text.EndsWith("MHz",StringComparison.OrdinalIgnoreCase))text=text.Substring(0,text.Length-3).TrimEnd();
            const NumberStyles style=NumberStyles.AllowDecimalPoint;
            if(!(double.TryParse(text,style,CultureInfo.InvariantCulture,out var value)||
                 double.TryParse(text,style,CultureInfo.GetCultureInfo("tr-TR"),out value))||
                double.IsNaN(value)||double.IsInfinity(value)||value<0||value>FrequencyLookup.Maximum)return false;
            bound=value;return true;
        }
        internal sealed class Overlay {
            internal readonly int Expected;
            internal readonly SortedDictionary<double,MeasurementWorkbook.FrequencyTrace.Block> Blocks;
            internal readonly MeasurementWorkbook.FrequencyTrace.Step[][] Tracks;
            internal readonly int EdgeCount;
            internal readonly MeasurementWorkbook.FrequencyTrace.Block[] Estimates;
            internal long EstimatedBytes {get;private set;}
            internal Overlay(MeasurementWorkbook.Group group,Channel channel,CancellationToken token){
                var req=new Request(group,0,channel);
                var trace=MeasurementWorkbook.FrequencyTrace.Build(group,req.Read,token);
                Expected=trace.Expected;Blocks=trace.Blocks;
                var bins=new Dictionary<int,List<MeasurementWorkbook.FrequencyTrace.Step>>();
                foreach(var edge in trace.Steps(token)){
                    if(!bins.TryGetValue(edge.Repeat,out var bin))bins.Add(edge.Repeat,bin=new List<MeasurementWorkbook.FrequencyTrace.Step>());
                    bin.Add(edge);EdgeCount++;
                }
                Tracks=new MeasurementWorkbook.FrequencyTrace.Step[bins.Count][];
                int slot=0;
                foreach(var bin in bins.Values){token.ThrowIfCancellationRequested();Tracks[slot++]=bin.ToArray();}
                var estimated=new List<MeasurementWorkbook.FrequencyTrace.Block>();
                long size=1024L+64L*EdgeCount+64L*Tracks.Length;
                foreach(var block in Blocks.Values){
                    token.ThrowIfCancellationRequested();
                    size+=256L+8L*(block.Raw.Capacity+block.Samples.Capacity);
                    if(block.Estimate.HasValue)estimated.Add(block);
                }
                Estimates=estimated.ToArray();
                EstimatedBytes=size+8L*Estimates.Length;
            }
            Overlay(Overlay source,double? start,double? end,CancellationToken token){
                Expected=source.Expected;
                Blocks=new SortedDictionary<double,MeasurementWorkbook.FrequencyTrace.Block>();
                foreach(var entry in source.Blocks){
                    token.ThrowIfCancellationRequested();
                    if(start.HasValue&&entry.Key<start.Value)continue;
                    if(end.HasValue&&entry.Key>end.Value)break;
                    Blocks.Add(entry.Key,entry.Value);
                }
                Estimates=Blocks.Values.Where(b=>b.Estimate.HasValue).ToArray();
                var tracks=new List<MeasurementWorkbook.FrequencyTrace.Step[]>(source.Tracks.Length);
                foreach(var track in source.Tracks){
                    token.ThrowIfCancellationRequested();
                    // Frequencies advance within each ordinal track. Keep only
                    // complete segments with both ends inside the interval.
                    int from=start.HasValue?FindEdge(track,start.Value,false):0;
                    int to=end.HasValue?FindEdge(track,end.Value,true):track.Length;
                    if(to<=from)continue;
                    if(from==0&&to==track.Length){tracks.Add(track);continue;}
                    var kept=new MeasurementWorkbook.FrequencyTrace.Step[to-from];
                    Array.Copy(track,from,kept,0,kept.Length);tracks.Add(kept);
                }
                Tracks=tracks.ToArray();EdgeCount=Tracks.Sum(t=>t.Length);
            }
            static int FindEdge(MeasurementWorkbook.FrequencyTrace.Step[] track,double key,bool end){
                int lo=0,hi=track.Length;
                while(lo<hi){
                    int m=lo+(hi-lo)/2;
                    if(end?track[m].RightFrequency<=key:track[m].LeftFrequency<key)lo=m+1;else hi=m;
                }
                return lo;
            }
            internal Overlay Restrict(double? start,double? end,CancellationToken token)=>
                start.HasValue||end.HasValue?new Overlay(this,start,end,token):this;
        }
        // Extra reusable traces only; the active drawing and source workbook
        // are separate. A restricted frame keeps just its own blocks and edges.
        internal sealed class SweepCache {
            sealed class Entry {
                internal MeasurementWorkbook.Group Group;
                internal Channel Channel;
                internal Overlay Value;
            }
            readonly LinkedList<Entry> recent=new LinkedList<Entry>();
            readonly object sync=new object();
            readonly int maxItems;
            readonly long maxBytes;
            long bytes,generation;
            internal SweepCache(int maxItems=8,long? maxBytes=null){
                this.maxItems=Math.Max(0,maxItems);
                this.maxBytes=Math.Max(0,maxBytes??(Environment.Is64BitProcess?48L:24L)*1024*1024);
            }
            internal int Count {get{lock(sync)return recent.Count;}}
            internal long Bytes {get{lock(sync)return bytes;}}
            internal void Clear(){lock(sync){recent.Clear();bytes=0;generation++;}}
            Overlay Locate(MeasurementWorkbook.Group group,Channel channel){
                for(var n=recent.First;n!=null;n=n.Next)if(ReferenceEquals(n.Value.Group,group)&&n.Value.Channel==channel){
                    recent.Remove(n);recent.AddFirst(n);return n.Value.Value;
                }
                return null;
            }
            internal Overlay Get(MeasurementWorkbook.Group group,Channel channel,CancellationToken token){
                token.ThrowIfCancellationRequested();
                long stamp;
                lock(sync){var found=Locate(group,channel);if(found!=null)return found;stamp=generation;}
                var value=new Overlay(group,channel,token);
                token.ThrowIfCancellationRequested();
                if(maxItems==0||value.EstimatedBytes>maxBytes)return value;
                lock(sync){
                    token.ThrowIfCancellationRequested();
                    if(stamp!=generation)return value;
                    var found=Locate(group,channel);if(found!=null)return found;
                    while(recent.Count>=maxItems||bytes+value.EstimatedBytes>maxBytes){
                        bytes-=recent.Last.Value.Value.EstimatedBytes;recent.RemoveLast();
                    }
                    recent.AddFirst(new Entry{Group=group,Channel=channel,Value=value});
                    bytes+=value.EstimatedBytes;
                }
                return value;
            }
        }
        static readonly SweepCache DefaultCache=new SweepCache();
        internal sealed class Series {
            internal readonly Request Request;
            internal readonly int First,End;
            internal readonly Overlay Sweep;
            internal readonly bool Repeated;
            internal Series(Request request,int first,int end,Overlay sweep,bool repeated){
                Request=request;First=first;End=end;Sweep=sweep;Repeated=repeated;
            }
        }
        internal sealed class Frame {
            internal readonly List<Series> Series=new List<Series>();
            internal double From,To,Low,High,Step;
            internal bool HasPA1,HasPA2,HasEstimates,RangeActive;
            internal long DrawCost;
            internal bool CompactDisplay=>DrawCost>65000;
        }
        internal struct PreviewColumn {
            internal double Min,Max,Estimate;
            internal bool Measured,Estimated;
            internal void Add(double low,double high){
                if(!Measured){Min=low;Max=high;Measured=true;return;}
                Min=Math.Min(Min,low);Max=Math.Max(Max,high);
            }
            internal void AddEstimate(double value){if(!Estimated){Estimate=value;Estimated=true;}}
        }
        internal static void ViewRows(Series series,double from,double to,bool oneFrequency,out int first,out int end){
            first=series.First;end=series.End;
            if(oneFrequency){
                first+=Math.Max(0,(int)Math.Floor(from)-1);
                end=Math.Min(end,series.First+(int)Math.Ceiling(to));
            }else{
                PointRange(series.Request.Group.Points,null,from,to,out int a,out int b);
                first=Math.Max(first,a);end=Math.Min(end,b);
            }
            if(end<first)end=first;
        }
        internal static PreviewColumn[] ScreenColumns(Series series,double from,double to,bool oneFrequency,int columns){
            var result=new PreviewColumn[columns];
            int Column(double x)=>Math.Max(0,Math.Min(columns-1,(int)((x-from)/(to-from)*columns)));
            if(series.Sweep!=null){
                foreach(var block in series.Sweep.Blocks.Values){
                    if(block.Frequency<from)continue;
                    if(block.Frequency>to)break;
                    int col=Column(block.Frequency);
                    if(block.Raw.Count>0)result[col].Add(block.Minimum,block.Maximum);
                    if(block.Estimate.HasValue)result[col].AddEstimate(block.Estimate.Value);
                }
            }else{
                var rows=series.Request.Group.Points;
                ViewRows(series,from,to,oneFrequency,out int first,out int end);
                for(int i=first;i<end;i++){
                    var x=series.Request.Read(rows[i]);
                    double horizontal=oneFrequency?i-series.First+1:rows[i].Frequency;
                    if(horizontal>=from&&horizontal<=to&&!double.IsNaN(x))result[Column(horizontal)].Add(x,x);
                }
            }
            return result;
        }
        internal static Frame Prepare(IEnumerable<Request> requests,bool amplitude,double? frequency,CancellationToken ct,
            double? start=null,double? end=null,SweepCache cache=null){
            var frame=new Frame{RangeActive=start.HasValue||end.HasValue};
            double fmin=double.PositiveInfinity,fmax=double.NegativeInfinity,min=fmin,max=fmax;
            foreach(var req in requests){
                ct.ThrowIfCancellationRequested();
                var points=req.Group.Points;
                PointRange(points,frequency,start,end,out int first,out int afterLast);
                bool any=false,repeated=false;
                for(int i=first;i<afterLast;i++){
                    if((i&1023)==0)ct.ThrowIfCancellationRequested();
                    var point=points[i];
                    if(!frequency.HasValue&&i>first&&points[i-1].Frequency==point.Frequency)repeated=true;
                    double v=req.Read(point);
                    if(double.IsNaN(v))continue;
                    any=true;min=Math.Min(min,v);max=Math.Max(max,v);
                    double at=frequency.HasValue?i-first+1:point.Frequency;
                    fmin=Math.Min(fmin,at);fmax=Math.Max(fmax,at);
                }
                if(!any&&(!amplitude||frequency.HasValue||!frame.RangeActive))continue;
                Overlay sweep=null;
                if(amplitude&&!frequency.HasValue){
                    // An otherwise empty bounded view can still contain a marked
                    // estimate (e.g. a 1025 MHz hole between 1000 and 1050 MHz).
                    sweep=(cache??DefaultCache).Get(req.Group,req.Kind,ct).Restrict(start,end,ct);
                    foreach(var block in sweep.Estimates){
                        any=true;
                        double estimate=block.Estimate.Value;
                        min=Math.Min(min,estimate);max=Math.Max(max,estimate);
                        fmin=Math.Min(fmin,block.Frequency);fmax=Math.Max(fmax,block.Frequency);
                    }
                    frame.HasEstimates|=sweep.Estimates.Length>0;
                }
                if(!any)continue;
                if(frequency.HasValue){
                    // Keep the whole repeat span, including leading/trailing blanks.
                    fmin=1;fmax=Math.Max(fmax,afterLast-first);
                }
                frame.HasPA1|=req.Kind==Channel.PA1;frame.HasPA2|=req.Kind==Channel.PA2;
                frame.Series.Add(new Series(req,first,afterLast,sweep,repeated));
                frame.DrawCost+=(long)(afterLast-first)+(sweep==null?0L:(long)sweep.EdgeCount+sweep.Estimates.Length);
            }
            ct.ThrowIfCancellationRequested();
            if(frame.Series.Count>0){
                frame.From=fmin;frame.To=fmax;
                if(frame.From==frame.To){double pad=frequency.HasValue?0.5:25;frame.From-=pad;frame.To+=pad;}
                MeasurementWorkbook.AxisY(min,max,amplitude,out frame.Low,out frame.High,out frame.Step);
            }
            return frame;
        }
    }
}
