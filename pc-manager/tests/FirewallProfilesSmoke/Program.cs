using System;
using System.Collections.Generic;
using System.Linq;
using PCManager;
using static PCManager.FirewallProfilePlan;

static class Program {
    static void Check(bool pass,string title){if(!pass)throw new Exception(title);Console.WriteLine("PASS "+title);}
    static void Main(){
        var flags=new Dictionary<int,bool>{{Domain,true},{Private,false},{Public,true}};
        int writes=0;
        bool Read(int profile)=>flags[profile];
        void Write(int profile,bool value){writes++;flags[profile]=value;}
        bool blocked=false;
        try{Apply(All,false,true,Read,_=>true,Write);}catch(FirewallWifiActiveException){blocked=true;}
        Check(blocked&&writes==0,"live Wi-Fi blocks turning off all profiles before any write");
        blocked=false;
        try{Apply(All,false,false,Read,p=>p!=Public,Write);}catch(UnauthorizedAccessException){blocked=true;}
        Check(blocked&&writes==0,"managed Public profile blocks the entire change");
        bool once=false,failed=false;
        try{
            Apply(All,false,false,Read,_=>true,(p,v)=>{
                Write(p,v);
                if(p==Public&&!once){once=true;throw new InvalidOperationException("test failure");}
            });
        }catch(InvalidOperationException){failed=true;}
        Check(failed&&flags[Domain]&&!flags[Private]&&flags[Public],"failed multi-profile change restores exact original states");
        Apply(All,false,false,Read,_=>true,Write);
        Check(flags.Values.All(v=>!v),"all three profiles go off only in the explicit all operation");
        Apply(All,true,true,Read,_=>true,Write);
        Check(flags.Values.All(v=>v),"all three profiles can be re-enabled even with Wi-Fi up");
        Apply(new[]{Private},false,false,Read,_=>true,Write);
        Check(flags[Domain]&&!flags[Private]&&flags[Public],"existing Private-only path remains isolated");
    }
}
