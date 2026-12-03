using System;
using static PCManager.DashboardSession;
using Status=PCManager.DashboardSession.AdminGroup;

namespace PCManager {
    static class DashboardSessionSmoke {
        const string Account=@"LAB\Operator";
        static void Require(string scenario,DashboardSessionReading reading,bool? administrator,bool? filtered){
            if(reading.Account!=Account||reading.IsAdministrator!=administrator||reading.IsFiltered!=filtered)
                throw new InvalidOperationException(scenario+" classification failed.");
        }
        static void Main(){
            Require("Alternate-credential Run As",Classify(Account,false,Status.Enabled,2,Status.Unknown,false),null,null);
            Require("Standard interactive token",Classify(Account,true,Status.Absent,1,Status.Unknown,false),false,false);
            Require("Restricted process must not establish non-membership",Classify(Account,true,Status.Absent,1,Status.Unknown,true),null,null);
            Require("Unknown restrictions",Classify(Account,true,Status.Absent,1,Status.Unknown,null),null,null);
            Require("Enabled Administrators",Classify(Account,true,Status.Enabled,2,Status.Unknown,false),true,false);
            Require("Unfiltered Administrators",Classify(Account,true,Status.Enabled,1,Status.Unknown,false),true,false);
            Require("Filtered Administrators without linked access",Classify(Account,true,Status.DenyOnly,3,Status.Unknown,true),true,true);
            Require("Filtered Administrators with linked full token",Classify(Account,true,Status.Absent,3,Status.Enabled,true),true,true);
            Require("Deny-only group without UAC evidence",Classify(Account,true,Status.DenyOnly,1,Status.Unknown,true),null,null);
            Require("Elevated classification without accessible group details",Classify(Account,true,Status.Unknown,2,Status.Unknown,false),null,null);
            Require("User-confirmed account with limited token not enough evidence",Classify(Account,true,Status.Absent,3,Status.Unknown,true),null,null);
            Require("Non-enabled group without evidence",Classify(Account,true,Status.Disabled,1,Status.Unknown,false),null,null);
            Console.WriteLine("12 session membership cases passed.");
        }
    }
}
