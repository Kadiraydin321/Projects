using System;
using System.Collections.Generic;
using System.Linq;
using PCManager;
using static PCManager.FtpFirewallPlan;

static class Program {
    static void Check(bool value,string title){if(!value)throw new Exception(title);Console.WriteLine("PASS "+title);}
    static void Main(){
        Check(TryPorts("21","50000-50100",out var ports)&&ports=="21,50000-50100","control and exact passive range");
        Check(TryPorts("21","",out var control)&&control=="21","empty passive field does not open additional ports");
        Check(TryPorts("25","50000",out var single)&&single=="25,50000","single passive port and custom control port");
        Check(!TryPorts("0","",out _)&&!TryPorts("21","*",out _)&&!TryPorts("21","100-65535",out _)&&
              !TryPorts("21","50001-50000",out _)&&!TryPorts("21","50000,50001",out _),"invalid and broad input rejected");
        Check(NormalizePorts("50000-50100,21",out var read)&&read==ports&&
              NormalizePorts("21,22-23",out var merged)&&merged=="21-23","Windows normalized readback");
        Check(Profiles(Public)&&Profiles(Private)&&Profiles(Domain)&&!Profiles(7)&&!Profiles(0),"only one recognized profile per rule");
        var addresses=Enumerable.Range(0,401).Select(i=>"192.0."+i/250+"."+(1+i%250)).ToArray();
        var db=new Dictionary<int,FtpFirewallRule>();
        int writes=0;
        FtpFirewallRule Read(int slot)=>db.TryGetValue(slot,out var rule)?rule:null;
        void Write(int slot,FtpFirewallRule rule){writes++;if(rule==null)db.Remove(slot);else db[slot]=rule;}
        Apply(addresses,Public,Outbound,ports,Read,Write);
        Check(db.Count==3&&db.Values.All(r=>r.Profile==Public&&r.Direction==Outbound&&r.Ports==ports)&&
            db.Values.Sum(r=>r.Scope.Split(',').Length)==addresses.Length,"every address, one direction, one profile, exact TCP ports");
        Apply(addresses,Public,Outbound,ports,Read,Write);
        Check(writes==3,"same settings are idempotent");
        var previous=db.Values.ToArray();
        bool failed=false;
        try{
            Apply(new[]{"198.51.100.7"},Domain,Inbound,control,Read,(slot,value)=>{
                Write(slot,value);
                if(slot==1&&value==null)throw new InvalidOperationException("simulated failure after removal");
            });
        }catch(InvalidOperationException){failed=true;}
        Check(failed&&db.Count==3&&previous.All(r=>db.Values.Any(x=>Same(r,x))),"partial failure restores old profile, direction, ports and targets");
        Apply(new[]{"198.51.100.7"},Private,Inbound,control,Read,Write);
        Check(db.Count==1&&db[0].Direction==Inbound&&db[0].Profile==Private&&db[0].Scope=="198.51.100.7",
            "changing profile or direction removes old permissions");
        failed=false;
        try{Apply(new[]{"192.0.2.0/24"},Public,Outbound,control,Read,Write);}catch(ArgumentException){failed=true;}
        Check(failed&&db.Count==1&&db[0].Profile==Private,"network ranges are never applied");
        Apply(Array.Empty<string>(),0,0,null,Read,Write);
        Check(db.Count==0,"revoke clears only managed slots");
    }
}
