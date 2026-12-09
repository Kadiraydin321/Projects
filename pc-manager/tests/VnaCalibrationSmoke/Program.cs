using System;
using System.Collections.Generic;
using System.IO;
using PCManager;

static class Program {
    static void Need(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static bool Reject(Action action){try{action();return false;}catch(InvalidDataException){return true;}catch(ArgumentException){return true;}}
    static string Reply(string cmd)=>cmd.EndsWith("STAT?")?"1":cmd.EndsWith("STEP?")?"7":
        cmd.Contains("DESC?")?"Connect the required standard":cmd.Contains("CAT:EXT?")?"\"Trace_1,S21\"":"85052D";
    static void Main(){
        Need(KeysightCalibration.Identify("Keysight Technologies,N5222B,MY123,A.16")=="N5222B"&&
            Reject(()=>KeysightCalibration.Identify("Keysight Technologies,N5222B,Sim1,PCMANAGER-1.0"))&&
            Reject(()=>KeysightCalibration.Identify("Keysight Technologies,N9020B,MY123,A.16")),"VNA identity and simulator gate");
        var t=new VnaTemplate{UseStep=true,StepOrPoints=25};
        Need(KeysightCalibration.Validate(t)==5&&Reject(()=>KeysightCalibration.Validate(new VnaTemplate{UseStep=true,StepOrPoints=30})),
            "inclusive NOP, exact frequency step");
        Need(Reject(()=>KeysightCalibration.Validate(new VnaTemplate{Power=10}))&&Reject(()=>KeysightCalibration.ArchiveName("../file",true))&&
            Reject(()=>KeysightCalibration.Quote("abc';*RST")),"reject invalid setting and SCPI path delimiters");
        Need(KeysightCalibration.ArchiveName("Test-01",true)=="D:/Test-01.csa"&&KeysightCalibration.ArchiveName("Test-01",false)=="D:/Test-01.sta",
            "separate native archive formats");
        var commands=new List<string>();var prompts=new List<string>();
        for(int method=0;method<3;method++)for(int family=0;family<2;family++){
            commands.Clear();prompts.Clear();t.Method=method;t.Kit="85052D";t.Connector1="APC 3.5 female";t.Connector2="APC 3.5 male";
            KeysightCalibration.Complete(t,family==1,Reply,commands.Add,prompts.Add);
            Need(prompts.Count==(method==2?(family==0?8:7):1)&&commands.Count>0,"method "+method+", modern "+(family==1));
        }
        Need(Reject(()=>KeysightCalibration.Complete(t,true,_=>"0",_=>{},_=>{})),"bad guided step count rejected");
        bool canceled=false;commands.Clear();t.Method=0;
        try{KeysightCalibration.Complete(t,false,Reply,commands.Add,_=>throw new OperationCanceledException());}
        catch(OperationCanceledException){canceled=true;}
        Need(canceled&&commands.Count==0,"no calibration write before physical connection confirmation");
    }
}
