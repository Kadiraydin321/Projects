using System;
using System.Linq;
using PCManager;

internal static class Program {
    static void Need(bool ok,string label){if(!ok)throw new InvalidOperationException(label);Console.WriteLine("PASS "+label);}
    static void Main(){
        var trend=new DashboardTrendHistory();
        trend.Add(32,false);trend.Add(null,false);trend.Add(4,false);
        Need(trend.Snapshot().SequenceEqual(new double?[]{32,null,4}),"Unavailable readings retain their time slot.");
        Need(DashboardTrendHistory.X(1,0)==1&&DashboardTrendHistory.X(24,0)==0&&DashboardTrendHistory.X(4,3)==1,
            "Latest sample is on the right, including at startup.");
        trend.Add(double.PositiveInfinity,false);trend.Add(-1,false);trend.Add(127,false);
        Need(trend.Snapshot().Skip(3).All(x=>!x.HasValue),"Invalid percentages break the line.");
        for(int i=0;i<40;i++)trend.Add(i,false);
        Need(trend.Snapshot().Length==24&&trend.Snapshot().First()==16&&trend.Snapshot().Last()==39,"History retains 24 slots.");
        Need(trend.Snapshot(6).SequenceEqual(new double?[]{34,35,36,37,38,39}),"Zoom keeps only the latest display slots.");
        Need(trend.Snapshot().First()==16,"Fit restores the existing full history, without data loss.");
        Need(DashboardTrendHistory.ZoomSlots(24,1)==12&&DashboardTrendHistory.ZoomSlots(6,1)==3&&
            DashboardTrendHistory.ZoomSlots(3,1)==3&&DashboardTrendHistory.ZoomSlots(3,-1)==6,"Bounded zoom steps.");
        Need(DashboardTrendHistory.PickIndex(3,6,0)==-1&&DashboardTrendHistory.PickIndex(3,6,0.6)==0&&
            DashboardTrendHistory.PickIndex(3,6,0.8)==1&&DashboardTrendHistory.PickIndex(3,6,1)==2,
            "Hover maps slots without treating the empty left portion as an actual sample.");
        var missing=new DashboardTrendHistory();
        missing.Add(30,false);missing.Add(null,false);missing.Add(50,false);
        Need(!missing.Snapshot(3)[DashboardTrendHistory.PickIndex(3,3,.5)].HasValue,"Hover over a missing slot does not substitute another sample.");
        trend.Add(21,true);
        Need(trend.Snapshot().SequenceEqual(new double?[]{21}),"Resuming after a long pause clears old samples.");
        Need(DashboardTrendHistory.IsStale(null,200,100)&&!DashboardTrendHistory.IsStale(200,1400,100)&&
            DashboardTrendHistory.IsStale(200,1401,100)&&DashboardTrendHistory.IsStale(200,100,100),"Staleness uses the monotonic sample interval.");
    }
}
