using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PCManager {
    // Background preparation only. This file has no dependency on the window or WPF.
    internal static class MeasurementPlotData {
        internal enum Channel { PA1, PA2, PulseWidth, PRI, Difference, AbsoluteDifference }
        static bool IsDifference(Channel kind)=>kind==Channel.Difference||kind==Channel.AbsoluteDifference;
        internal sealed class Request {
            internal readonly MeasurementWorkbook.Group Group;
            internal readonly int Color;
            internal readonly Channel Kind;
            internal Request(MeasurementWorkbook.Group group,int color,Channel kind){Group=group;Color=color;Kind=kind;}
            internal string Name=>Kind==Channel.PA1?"PA 1":Kind==Channel.PA2?"PA 2":Kind==Channel.Difference?"PA 1 − PA 2":Kind==Channel.AbsoluteDifference?"|PA 1 − PA 2|":"";
            internal bool Dashed=>Kind==Channel.PA2;
            internal double Read(MeasurementWorkbook.Point p){
                switch(Kind){case Channel.PA1:return p.PA1;case Channel.PA2:return MeasurementWorkbook.UsablePa2(p.PA2)?p.PA2:double.NaN;
                    case Channel.Difference:
                    case Channel.AbsoluteDifference:
                        if(!MeasurementWorkbook.UsablePa2(p.PA2))return double.NaN;
                        var difference=p.PA1-p.PA2;
                        return Kind==Channel.AbsoluteDifference?Math.Abs(difference):difference;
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
        internal static bool HasUsablePa2(MeasurementWorkbook.Group group,double? frequency,double? start,double? end){
            PointRange(group.Points,frequency,start,end,out int first,out int afterLast);
            return group.HasUsablePa2(first,afterLast);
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
                Func<MeasurementWorkbook.Point,bool> rejected=channel==Channel.PA2?
                    (Func<MeasurementWorkbook.Point,bool>)(p=>MeasurementWorkbook.MissingPa2Code(p.PA2)):null;
                var trace=MeasurementWorkbook.FrequencyTrace.Build(group,req.Read,token,!IsDifference(channel),rejected);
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
                    size+=256L+8L*(block.Raw.Capacity+block.Samples.Capacity)+48L*block.ExcludedCount;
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
        internal readonly struct Extreme {
            internal readonly double Value,Frequency;
            internal Extreme(double value,double frequency){Value=value;Frequency=frequency;}
        }
        internal sealed class Frame {
            internal readonly List<Series> Series=new List<Series>();
            internal double From,To,Low,High,Step;
            internal bool HasPA1,HasPA2,HasDifference,HasAbsoluteDifference,HasEstimates,RangeActive;
            internal Extreme? DifferenceMin,DifferenceMax;
            internal void IncludeDifference(double value,double frequency){
                if(!DifferenceMin.HasValue||value<DifferenceMin.Value.Value||
                    value==DifferenceMin.Value.Value&&frequency<DifferenceMin.Value.Frequency)
                    DifferenceMin=new Extreme(value,frequency);
                if(!DifferenceMax.HasValue||value>DifferenceMax.Value.Value||
                    value==DifferenceMax.Value.Value&&frequency<DifferenceMax.Value.Frequency)
                    DifferenceMax=new Extreme(value,frequency);
            }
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
        internal static PreviewColumn[] ScreenColumns(Series series,double from,double to,bool oneFrequency,int columns,CancellationToken token=default){
            token.ThrowIfCancellationRequested();
            var result=new PreviewColumn[columns];
            int Column(double x)=>Math.Max(0,Math.Min(columns-1,(int)((x-from)/(to-from)*columns)));
            if(series.Sweep!=null){
                foreach(var block in series.Sweep.Blocks.Values){
                    token.ThrowIfCancellationRequested();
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
                    if((i&1023)==0)token.ThrowIfCancellationRequested();
                    var x=series.Request.Read(rows[i]);
                    double horizontal=oneFrequency?i-series.First+1:rows[i].Frequency;
                    if(horizontal>=from&&horizontal<=to&&!double.IsNaN(x))result[Column(horizontal)].Add(x,x);
                }
            }
            return result;
        }
        internal struct PreviewPoint {
            internal double X,Y;
            internal bool Start,Estimated;
            internal PreviewPoint(double x,double y,bool start=false,bool estimated=false){
                X=x;Y=y;Start=start;Estimated=estimated;
            }
        }
        // Dense previews still show genuine connected traces. Keep each selected
        // repeat independent; do not join across missing rows or estimate modes.
        internal static List<PreviewPoint> ConnectedPreview(Series series,double from,double to,bool oneFrequency,int budget,CancellationToken token=default){
            token.ThrowIfCancellationRequested();
            var vertices=new List<PreviewPoint>();
            if(budget<4)return vertices;
            if(series.Sweep!=null){
                var tracks=series.Sweep.Tracks;
                if(tracks.Length==0)return vertices;
                int lanes=Math.Min(tracks.Length,Math.Max(1,Math.Min(24,budget/48)));
                int perLane=budget/lanes;
                for(int lane=0;lane<lanes;lane++){
                    int index=lanes==1?0:(int)((long)lane*(tracks.Length-1)/(lanes-1));
                    var track=tracks[index];
                    AddReduced(TrackPoints(track,from,to,token),track.Length+1,perLane,vertices,token);
                }
                return vertices;
            }

            ViewRows(series,from,to,oneFrequency,out int first,out int end);
            var rows=series.Request.Group.Points;
            if(series.Repeated&&!oneFrequency){
                // Pulse/PRI repeats at one MHz share the horizontal coordinate.
                // Draw corresponding ordinal lanes rather than a vertical zigzag.
                int lanes=Math.Max(1,Math.Min(12,budget/48));
                for(int lane=0;lane<lanes;lane++)
                    AddReduced(PulseLane(series,first,end,lane,token),Math.Max(1,(end-first)/(lane+1)),budget/lanes,vertices,token);
            }else{
                IEnumerable<PreviewPoint> Points(){
                    bool gap=true;
                    for(int i=first;i<end;i++){
                        if((i&1023)==0)token.ThrowIfCancellationRequested();
                        double y=series.Request.Read(rows[i]),x=oneFrequency?i-series.First+1:rows[i].Frequency;
                        if(double.IsNaN(y)){gap=true;continue;}
                        if(x<from||x>to)continue;
                        yield return new PreviewPoint(x,y,gap);gap=false;
                    }
                }
                AddReduced(Points(),end-first,budget,vertices,token);
            }
            return vertices;
        }
        static IEnumerable<PreviewPoint> TrackPoints(MeasurementWorkbook.FrequencyTrace.Step[] track,double from,double to,CancellationToken token){
            double previous=double.NaN;
            bool wasEstimated=false;
            foreach(var edge in track){
                token.ThrowIfCancellationRequested();
                if(edge.RightFrequency<from)continue;
                if(edge.LeftFrequency>to)break;
                bool estimated=edge.StartEstimated||edge.EndEstimated;
                if(previous!=edge.LeftFrequency||estimated!=wasEstimated)
                    yield return new PreviewPoint(edge.LeftFrequency,edge.StartValue,true,estimated);
                yield return new PreviewPoint(edge.RightFrequency,edge.EndValue,false,estimated);
                previous=edge.RightFrequency;wasEstimated=estimated;
            }
        }
        static IEnumerable<PreviewPoint> PulseLane(Series series,int first,int end,int ordinal,CancellationToken token){
            var rows=series.Request.Group.Points;
            double previous=double.NaN;
            for(int i=first;i<end;){
                token.ThrowIfCancellationRequested();
                var f=rows[i].Frequency;
                int j=i+1;while(j<end&&rows[j].Frequency==f)j++;
                double y=i+ordinal<j?series.Request.Read(rows[i+ordinal]):double.NaN;
                if(!double.IsNaN(y)){
                    yield return new PreviewPoint(f,y,f-previous!=25);previous=f;
                }else previous=double.NaN;
                i=j;
            }
        }
        static void AddReduced(IEnumerable<PreviewPoint> input,int expected,int limit,List<PreviewPoint> output,CancellationToken token){
            if(limit<4)return;
            int cap=output.Count+limit;
            int stride=Math.Max(1,(int)Math.Ceiling(expected/(double)Math.Max(1,limit/4)));
            int n=0,minOrder=0,maxOrder=0;
            PreviewPoint head=default(PreviewPoint),min=head,max=head,tail=head;
            void Emit(PreviewPoint p){if(output.Count<cap)output.Add(p);}
            void Flush(){
                if(n==0)return;
                Emit(head);
                if(minOrder>maxOrder){
                    if(maxOrder>0&&maxOrder<n-1){max.Start=false;Emit(max);}
                    if(minOrder>0&&minOrder<n-1){min.Start=false;Emit(min);}
                }else{
                    if(minOrder>0&&minOrder<n-1){min.Start=false;Emit(min);}
                    if(maxOrder!=minOrder&&maxOrder>0&&maxOrder<n-1){max.Start=false;Emit(max);}
                }
                if(n>1){tail.Start=false;Emit(tail);}
                n=0;
            }
            foreach(var point in input){
                token.ThrowIfCancellationRequested();
                if(point.Start||n==stride)Flush();
                if(output.Count>=cap)break;
                if(n==0){head=min=max=point;minOrder=maxOrder=0;}
                else {
                    if(point.Y<min.Y){min=point;minOrder=n;}
                    if(point.Y>max.Y){max=point;maxOrder=n;}
                }
                tail=point;n++;
            }
            Flush();
        }
        internal static Frame Prepare(IEnumerable<Request> requests,bool amplitude,double? frequency,CancellationToken ct,
            double? start=null,double? end=null,SweepCache cache=null){
            var frame=new Frame{RangeActive=start.HasValue||end.HasValue};
            double fmin=double.PositiveInfinity,fmax=double.NegativeInfinity,min=fmin,max=fmax;
            foreach(var req in requests){
                ct.ThrowIfCancellationRequested();
                var points=req.Group.Points;
                PointRange(points,frequency,start,end,out int first,out int afterLast);
                if((req.Kind==Channel.PA2||IsDifference(req.Kind))&&
                    !req.Group.HasUsablePa2(first,afterLast,ct))continue;
                bool any=false,repeated=false;
                for(int i=first;i<afterLast;i++){
                    if((i&1023)==0)ct.ThrowIfCancellationRequested();
                    var point=points[i];
                    if(!frequency.HasValue&&i>first&&points[i-1].Frequency==point.Frequency)repeated=true;
                    double v=req.Read(point);
                    if(double.IsNaN(v))continue;
                    if(IsDifference(req.Kind))frame.IncludeDifference(v,point.Frequency);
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
                frame.HasDifference|=IsDifference(req.Kind);
                frame.HasAbsoluteDifference|=req.Kind==Channel.AbsoluteDifference;
                frame.Series.Add(new Series(req,first,afterLast,sweep,repeated));
                frame.DrawCost+=(long)(afterLast-first)+(sweep==null?0L:(long)sweep.EdgeCount+sweep.Estimates.Length);
            }
            ct.ThrowIfCancellationRequested();
            if(frame.Series.Count>0){
                frame.From=fmin;frame.To=fmax;
                if(frame.From==frame.To){double pad=frequency.HasValue?0.5:25;frame.From-=pad;frame.To+=pad;}
                if(frame.HasDifference){min=Math.Min(0,min);max=Math.Max(0,max);}
                MeasurementWorkbook.AxisY(min,max,amplitude&&!frame.HasDifference,out frame.Low,out frame.High,out frame.Step);
                if(frame.HasAbsoluteDifference&&min>=0)frame.Low=0;
            }
            return frame;
        }
    }
}
