using System;
using System.Collections.Generic;
using System.Linq;
using PCManager;
using static PCManager.AdapterFirewallPlan;

static class Program {
    static void Check(bool pass,string title){if(!pass)throw new Exception(title);Console.WriteLine("PASS "+title);}
    static void Main(){
        var testId=Guid.NewGuid();
        var otherId=Guid.NewGuid();
        const string one="Cihaz ağı";
        const string two="Ethernet 2";
        Check(SingleInterface(new object[]{one})==one&&SingleInterface(new[]{one})==one,"COM one adapter readback");
        Check(SingleInterface(null)==null&&SingleInterface(one)==null&&SingleInterface(new object[]{one,two})==null&&
              SingleInterface(new object[]{"*"})==null&&SingleInterface(new object[]{"Any"})==null,"clear or broad interface rejected");
        var fake=new Dictionary<int,AdapterFirewallRule>();int writes=0;
        AdapterFirewallRule Read(int slot)=>fake.TryGetValue(slot,out var value)?value:null;
        void Put(int slot,AdapterFirewallRule value){
            writes++;
            if(value==null)fake.Remove(slot);else fake[slot]=value;
        }
        var addresses=Enumerable.Range(0,401).Select(i=>"192.0."+i/250+"."+(1+i%250)).ToArray();
        Apply(testId,one,addresses,Read,Put);
        Check(fake.Count==6&&fake.Values.All(x=>x.Id==testId&&x.Alias==one)&&
            fake.Values.GroupBy(x=>x.Direction).All(g=>g.Sum(x=>x.Scope.Split(',').Length)==401),
            "all device hosts assigned only to the selected adapter in both directions");
        Apply(testId,one,addresses,Read,Put);
        Check(writes==6,"applying unchanged scope is idempotent");
        Apply(otherId,two,new[]{"198.51.100.55"},Read,Put);
        Check(fake.Count==2&&fake.Values.All(x=>x.Alias==two&&x.Id==otherId)&&
            fake.Values.Select(x=>x.Direction).Distinct().Count()==2,"switching adapter removes old rule slots and hosts");
        bool failed=false,once=false;
        try{
            Apply(testId,one,new[]{"192.0.2.8"},Read,(slot,value)=>{
                Put(slot,value);
                if(!once&&slot==DeviceFirewallPlan.Slots){once=true;throw new InvalidOperationException("write failure");}
            });
        }catch(InvalidOperationException){failed=true;}
        Check(failed&&fake.Count==2&&fake.Values.All(x=>x.Id==otherId&&x.Scope=="198.51.100.55"),
            "partial mutation restores the previous selected adapter and hosts");
        failed=false;
        try{Apply(testId,one,new[]{"192.0.2.0/24"},Read,Put);}catch(ArgumentException){failed=true;}
        Check(failed&&fake.Count==2,"subnet and wildcard access are never created");
    }
}
