using System;
using System.Collections.Generic;
using System.Linq;
using static PCManager.DeviceFirewallPlan;

static class Program {
    static void Check(bool pass,string label){
        if(!pass)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    static void Main(){
        var usable=Normalize(new[]{" 10.1.02.3 ","10.1.2.3","192.168.3.8",null,"1","*","0.0.0.0",
            "127.0.0.1","224.1.2.3","255.255.255.255","172.16.0.0/16","::1","11:22:33:44:55:66"},out var invalid);
        Check(usable.SequenceEqual(new[]{"10.1.2.3","192.168.3.8"})&&invalid==10,"strict host validation and deduplication");
        Check(Decode(Encode(usable),out var decoded)&&decoded.SequenceEqual(usable),"UAC payload round trip");
        Check(!Decode(" AAAA",out _)&&!Decode("AAAA",out _)&&!Decode("fwAAAQ==",out _)&&
              !Decode(Convert.ToBase64String(new byte[(Limit+1)*4]),out _),"reject malformed, reserved and oversized payloads");
        var all=Enumerable.Range(0,Limit).Select(i=>"10.55."+(i/250)+"."+(1+i%250)).ToArray();
        Check(Decode(Encode(all),out var max)&&max.Length==Limit&&Encode(all).Length<15000,"full 2000-device snapshot fits UAC command line");
        Check(SameScope("192.168.3.8/32, 10.1.2.3/255.255.255.255",string.Join(",",usable))&&
              !SameScope("10.1.2.3/24,192.168.3.8",string.Join(",",usable))&&
              !SameScope("Any","10.1.2.3"),"Windows host masks accepted; broader scopes rejected");

        var db=new Dictionary<Tuple<int,int>,string>();
        int writes=0;
        string Read(int dir,int slot)=>db.TryGetValue(Tuple.Create(dir,slot),out var scope)?scope:null;
        void Write(int dir,int slot,string value){
            writes++;
            if(value==null)db.Remove(Tuple.Create(dir,slot));else db[Tuple.Create(dir,slot)]=value;
        }
        Apply(max,Read,Write);
        Check(db.Count==2*Slots&&db.Values.All(v=>v.Split(',').Length==Batch),"all hosts covered in bounded inbound/outbound chunks");
        Apply(max,Read,Write);
        Check(writes==2*Slots,"re-applying the same list does not duplicate or write rules");
        Apply(usable,Read,Write);
        Check(db.Count==2&&db.Values.All(v=>SameScope(v,string.Join(",",usable))),"re-apply removes stale scopes and chunks");
        try{
            Apply(new[]{"10.4.5.6"},Read,(direction,slot,value)=>{
                Write(direction,slot,value);
                if(direction==Inbound&&value=="10.4.5.6")throw new ArgumentException();
            });
            throw new Exception("missing simulated write failure");
        }catch(ArgumentException){}
        Check(db.Count==2&&db.Values.All(v=>SameScope(v,string.Join(",",usable))),"even a committed failing write is rolled back");
        try{
            Apply(new[]{"10.4.5.6"},Read,(direction,slot,value)=>{
                if(value!= "10.4.5.6")throw new ArgumentException();
                Write(direction,slot,value);
                if(direction==Inbound)throw new ArgumentException();
            });
            throw new Exception("missing rollback error");
        }catch(PCManager.DeviceFirewallRollbackException){Console.WriteLine("PASS partial rollback is reported");}
        Apply(Array.Empty<string>(),Read,Write);
        Check(db.Count==0,"clear removes only managed rule slots");
    }
}
