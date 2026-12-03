using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using PCManager;

static class Program {
    static void Expect(bool ok,string name){
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static int Port(TcpListener l)=>((IPEndPoint)l.LocalEndpoint).Port;
    static void Main(){
        var ip=IPAddress.Parse("127.0.0.73");
        Expect(ScpiIpClient.ParseTarget("127.0.0.73").Port==5025,"legacy direct IPv4 keeps 5025");
        Expect(ScpiIpClient.ParseTarget("127.0.0.73:5031").Port==5031,"copied IP:Port resolves exact target");
        var profile=ScpiPlatform.Profile(Guid.NewGuid(),"Auto",ip.ToString(),"0","N5222B");
        Expect(profile.Configuration.AutoPort,"profile accepts auto port mode");
        try{ScpiPlatform.Validate(ip.ToString(),"0","N5222B");throw new Exception("invalid active port");}
        catch(ArgumentException){Console.WriteLine("PASS active endpoint rejects unbound port zero");}
        var occupied=ScpiPortBinding.Start(ip,5025,0,null);
        TcpListener a=null,b=null,c=null;int previous=0;
        ManualResetEvent stop=new ManualResetEvent(false);Task[] workers=null;
        try{
            // Both start concurrently and hold the actual socket throughout.
            var jobs=new[]{Task.Run(()=>ScpiPortBinding.Start(ip,0,5025,new[]{5026})),
                Task.Run(()=>ScpiPortBinding.Start(ip,0,0,new[]{5026}))};
            Task.WaitAll(jobs);a=jobs[0].Result;b=jobs[1].Result;previous=Port(a);
            Expect(Port(a)!=Port(b)&&Port(a)!=5025&&Port(b)!=5025&&Port(a)!=5026&&Port(b)!=5026,"concurrent same-IP listeners skip occupied and reserved ports");
            var modelA=ScpiPlatform.Models.First(m=>m.Id=="N5222B");
            var modelB=ScpiPlatform.Models.First(m=>m.Id=="E8257D");
            workers=new[]{Task.Run(()=>ScpiPlatform.Serve(a,new ScpiInstrument(modelA),stop)),
                Task.Run(()=>ScpiPlatform.Serve(b,new ScpiInstrument(modelB),stop))};
            using(var one=ScpiIpClient.Open(ip+":"+Port(a),modelA.Id))
            using(var two=ScpiIpClient.Open(ip+":"+Port(b),modelB.Id)){
                Expect(one.Port==Port(a)&&two.Port==Port(b)&&one.Identity.Contains(modelA.Id)&&two.Identity.Contains(modelB.Id),
                    "selecting each endpoint reaches its own distinct SCPI model");
                Expect(two.Query("*IDN?").Contains(modelB.Id)&&one.Query("*IDN?").Contains(modelA.Id),"persistent queries remain separated");
            }
            try{using(var wrong=ScpiIpClient.Open(ip+":"+Port(a),modelB.Id))throw new Exception("wrong device accepted");}
            catch(InvalidDataException){Console.WriteLine("PASS row-selected connection rejects incorrect models");}
            c=ScpiPortBinding.Start(ip,0,previous,Enumerable.Range(ScpiPortBinding.FirstPort,ScpiPortBinding.PreferredRange));
            Expect(!Enumerable.Range(5025,ScpiPortBinding.PreferredRange).Contains(Port(c)),"OS fallback when preferred band is reserved");
        }finally{
            stop.Set();if(workers!=null)Task.WaitAll(workers,3000);stop.Dispose();
            occupied.Stop();a?.Stop();b?.Stop();c?.Stop();
        }
        // Use a known free listener on a second address without prior accepted TCP clients.
        var stableIp=IPAddress.Parse("127.0.0.74");
        var first=ScpiPortBinding.Start(stableIp,0,0,null);int stored=Port(first);first.Stop();
        var restored=ScpiPortBinding.Start(stableIp,0,stored,null);
        try{Expect(Port(restored)==stored,"free previous port is reused after stopping");}finally{restored.Stop();}
    }
}
