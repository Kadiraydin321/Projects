using System;
using PCManager;

static class Program {
    static void Check(bool pass,string label){
        if(!pass)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    static void Main(){
        var run=new DevicePingRun<string>();
        run.Queue(new[]{"when-paused"},true);
        Check(run.Pending==0&&!run.TryTake(run.Generation,out _),"paused add does not schedule");
        run.SetRunning(true);var running=run.Generation;
        run.Queue(new[]{"saved-a","saved-b","saved-a"});
        run.Queue(new[]{"new-first","new-second"},true);
        Check(run.Pending==4,"duplicate waiting devices are ignored");
        Check(run.TryTake(running,out var first)&&first=="new-first"&&
              run.TryTake(running,out var second)&&second=="new-second","new devices receive priority in queue");
        Check(run.TryTake(running,out var third)&&third=="saved-a","regular monitoring continues");
        run.SetRunning(false);
        Check(run.Pending==0&&!run.Allows(running)&&!run.TryTake(running,out _),"stop clears queued work and invalidates in-flight results");
        run.Queue(new[]{"added while stopped"});
        Check(run.Pending==0,"add remains silent after Stop");
        run.SetRunning(true);var resumed=run.Generation;
        run.Queue(new[]{"saved-a","added while stopped"});
        Check(!run.TryTake(running,out _)&&run.TryTake(resumed,out var restarted)&&restarted=="saved-a",
              "restart schedules existing devices without reauthorizing previous work");
        Check(run.TryTake(resumed,out var pausedAdd)&&pausedAdd=="added while stopped","restart includes devices added while paused");
        var due=new DevicePingSchedule<string>();
        var inflight=new System.Collections.Generic.HashSet<string>();
        due.Sync(new[]{"a","b","slow"},0);
        var firstWave=due.Take(0,2000,28,x=>!inflight.Contains(x));
        Check(firstWave.Length==3,"all due devices can start in one parallel wave");
        inflight.Add("slow");
        Check(due.Take(1999,2000,28,x=>!inflight.Contains(x)).Length==0,"per-device interval prevents tight repeat");
        var next=due.Take(2000,2000,28,x=>!inflight.Contains(x));
        Check(next.Length==2&&!System.Linq.Enumerable.Contains(next,"slow"),"fast devices repeat without waiting for slow unfinished device");
        due.Sync(new[]{"a","b","new"},2100);
        Check(due.Take(2100,2000,28,_=>true)[0]=="new","new row is immediately eligible and removed row drops out");
        due.Clear();
        Check(due.Take(5000,2000,28,_=>true).Length==0,"leaving the page discards its due times");
        var manual=new DeviceManualPing<string>();
        run.SetRunning(false);
        var picked=manual.Begin(new[]{"saved-a","saved-a","saved-b"});
        Check(!run.Running&&picked.Length==2&&manual.Allows("saved-a")&&manual.Allows("saved-b"),
            "one-shot batch starts on selected devices with continuous monitoring paused");
        Check(!manual.Allows("other")&&manual.Begin(new[]{"other"}).Length==0,
            "unselected devices and duplicate manual batches stay out");
        run.SetRunning(true);run.SetRunning(false);
        Check(manual.Allows("saved-a"),"automatic start and stop do not interrupt active manual measurements");
        manual.End();
        Check(!manual.Active&&!manual.Allows("saved-a")&&!run.Running,
            "one-shot completion releases selected devices without restarting automatic monitoring");
    }
}
