using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
        internal sealed class Overlay {
            internal readonly MeasurementWorkbook.FrequencyTrace Trace;
            internal readonly MeasurementWorkbook.FrequencyTrace.Step[][] Tracks;
            internal readonly MeasurementWorkbook.FrequencyTrace.Block[] Estimates;
            internal Overlay(MeasurementWorkbook.Group group,Channel channel){
                var req=new Request(group,0,channel);
                Trace=MeasurementWorkbook.FrequencyTrace.Build(group,req.Read);
                Tracks=Trace.Steps().GroupBy(s=>s.Repeat).Select(g=>g.ToArray()).ToArray();
                Estimates=Trace.Blocks.Values.Where(b=>b.Estimate.HasValue).ToArray();
            }
        }
        sealed class Pair {
            internal readonly Lazy<Overlay> PA1,PA2;
            internal Pair(MeasurementWorkbook.Group group){
                PA1=new Lazy<Overlay>(()=>new Overlay(group,Channel.PA1),true);
                PA2=new Lazy<Overlay>(()=>new Overlay(group,Channel.PA2),true);
            }
        }
        // Groups are immutable after import. Cache only the two full sweep traces;
        // opening a different workbook lets the previous groups/cache be collected.
        static readonly ConditionalWeakTable<MeasurementWorkbook.Group,Pair> Cache=new ConditionalWeakTable<MeasurementWorkbook.Group,Pair>();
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
            internal bool HasPA1,HasPA2,HasEstimates;
        }
        internal static Frame Prepare(IEnumerable<Request> requests,bool amplitude,double? frequency,CancellationToken ct){
            var frame=new Frame();
            double fmin=double.PositiveInfinity,fmax=double.NegativeInfinity,min=fmin,max=fmax;
            foreach(var req in requests){
                ct.ThrowIfCancellationRequested();
                var points=req.Group.Points;
                int first=0,end=points.Count;
                if(frequency.HasValue)MeasurementWorkbook.FrequencyRange(points,frequency.Value,out first,out end);
                bool any=false,repeated=false;
                for(int i=first;i<end;i++){
                    if((i&1023)==0)ct.ThrowIfCancellationRequested();
                    var point=points[i];
                    if(!frequency.HasValue&&i>first&&points[i-1].Frequency==point.Frequency)repeated=true;
                    double v=req.Read(point);
                    if(double.IsNaN(v))continue;
                    any=true;min=Math.Min(min,v);max=Math.Max(max,v);
                    double at=frequency.HasValue?i-first+1:point.Frequency;
                    fmin=Math.Min(fmin,at);fmax=Math.Max(fmax,at);
                }
                if(!any)continue;
                Overlay sweep=null;
                if(amplitude&&!frequency.HasValue){
                    var pair=Cache.GetValue(req.Group,g=>new Pair(g));
                    sweep=(req.Kind==Channel.PA1?pair.PA1:pair.PA2).Value;
                    foreach(var block in sweep.Estimates){
                        double estimate=block.Estimate.Value;
                        min=Math.Min(min,estimate);max=Math.Max(max,estimate);
                    }
                    frame.HasEstimates|=sweep.Estimates.Length>0;
                }
                frame.HasPA1|=req.Kind==Channel.PA1;frame.HasPA2|=req.Kind==Channel.PA2;
                frame.Series.Add(new Series(req,first,end,sweep,repeated));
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
