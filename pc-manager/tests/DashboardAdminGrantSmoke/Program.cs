using System;
using System.Security.Principal;
using PCManager;

// Guard/return-code tests only: do not mutate any Windows account, even on Windows.
namespace PCManager {
    static class AdminSession {internal static bool IsAdministrator()=>throw new InvalidOperationException("Live authorization not part of this test");}
    static class DashboardSession {
        internal sealed class Target {internal uint Session=1;internal SecurityIdentifier Sid=null;}
        internal static Target ReadGrantTarget()=>throw new InvalidOperationException("Live logon not part of this test");
    }
}
static class Program {
    static void Check(bool success,string reason){if(!success)throw new Exception(reason);Console.WriteLine("PASS "+reason);}
    static void Main(){
        var command=DashboardAdminGrant.Command;const string sid="S-1-5-21-1-2-3-1001";
        Check(DashboardAdminGrant.ValidRequest(new[]{command,"3",sid},out uint session,out string exact)&&session==3&&exact==sid,"accepts one exact session/SID request");
        Check(!DashboardAdminGrant.ValidRequest(new[]{command,"0",sid},out _,out _),"noninteractive session zero rejected");
        Check(!DashboardAdminGrant.ValidRequest(new[]{command,"03",sid},out _,out _),"noncanonical session rejected");
        Check(!DashboardAdminGrant.ValidRequest(new[]{command,"3","OtherAccount"},out _,out _),"arbitrary account argument rejected");
        Check(!DashboardAdminGrant.ValidRequest(new[]{command,"3","S-1-5--21"},out _,out _),"malformed SID rejected");
        Check(!DashboardAdminGrant.ValidRequest(new[]{command,"3",sid,"admin"},out _,out _),"extra targeting arguments rejected");
        Check(DashboardAdminGrant.Matches(3,sid,3,sid),"same interactive session and SID");
        Check(!DashboardAdminGrant.Matches(3,sid,4,sid),"different session rejected");
        Check(!DashboardAdminGrant.Matches(3,sid,3,"S-1-5-21-1-2-3-1002"),"different SID rejected");
        Check(!DashboardAdminGrant.Matches(3,sid,3,null),"missing target identity rejected");
        Check(DashboardAdminGrant.Result(0)==DashboardAdminGrant.Done,"zero means Windows added the account");
        Check(DashboardAdminGrant.Result(1378)==DashboardAdminGrant.Already,"existing membership is idempotent");
        Check(DashboardAdminGrant.Result(5)==DashboardAdminGrant.Denied,"Windows denial preserved");
        Check(DashboardAdminGrant.Result(2220)==DashboardAdminGrant.Rejected,"unknown group error not reported as success");
    }
}
