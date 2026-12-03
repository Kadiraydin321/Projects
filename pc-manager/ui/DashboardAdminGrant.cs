using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace PCManager {
    // Only the local Administrators group; only the interactive account of
    // this session. No proxy, alternate targets or privilege activation paths.
    internal static class DashboardAdminGrant {
        internal const string Command="--dashboard-grant-session-admin";
        internal const int Done=0,Invalid=2,Denied=3,ChangedSession=4,Already=5,Rejected=6;
        const uint ErrorAccessDenied=5, ErrorMemberInAlias=1378;

        [StructLayout(LayoutKind.Sequential)]
        struct GroupMember {internal IntPtr Sid;}
        [DllImport("netapi32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern uint NetLocalGroupAddMembers(string servername,string groupname,uint level,ref GroupMember member,uint totalentries);

        internal static bool ValidRequest(string[] args,out uint session,out string sid){
            session=0;sid=null;
            if(args==null||args.Length!=3||args[0]!=Command||
                !uint.TryParse(args[1],NumberStyles.None,CultureInfo.InvariantCulture,out session)||session==0||
                session.ToString(CultureInfo.InvariantCulture)!=args[1]||string.IsNullOrEmpty(args[2])||
                args[2].Length<7||args[2].Length>184||!args[2].StartsWith("S-1-",StringComparison.Ordinal)||
                args[2].EndsWith("-",StringComparison.Ordinal))return false;
            for(int i=4;i<args[2].Length;i++){
                char c=args[2][i];if(c=='-'?args[2][i-1]=='-':c<'0'||c>'9')return false;
            }
            sid=args[2];return true;
        }
        internal static bool Matches(uint session,string sid,uint currentSession,string currentSid)=>
            session!=0&&session==currentSession&&!string.IsNullOrEmpty(sid)&&string.Equals(sid,currentSid,StringComparison.Ordinal);

        internal static int Result(uint native)=>native==0?Done:native==ErrorMemberInAlias?Already:native==ErrorAccessDenied?Denied:Rejected;

        internal static int Run(string[] args){
            if(!ValidRequest(args,out var session,out var sidText))return Invalid;
            try{
                // This is only called from a normal Windows "runas" UAC launcher.
                // Possessing a standard account can never reach the mutation below.
                if(!AdminSession.IsAdministrator())return Denied;
                var active=DashboardSession.ReadGrantTarget();
                if(active==null||!Matches(session,sidText,active.Session,active.Sid.Value))return ChangedSession;
                var localAdmins=(NTAccount)new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null).Translate(typeof(NTAccount));
                int separator=localAdmins.Value.LastIndexOf('\\');
                if(separator<0||separator>=localAdmins.Value.Length-1)return Rejected;
                string group=localAdmins.Value.Substring(separator+1);
                var buffer=new byte[active.Sid.BinaryLength];active.Sid.GetBinaryForm(buffer,0);
                var pinned=GCHandle.Alloc(buffer,GCHandleType.Pinned);
                try{
                    var member=new GroupMember{Sid=pinned.AddrOfPinnedObject()};
                    return Result(NetLocalGroupAddMembers(null,group,0,ref member,1));
                }finally{pinned.Free();}
            }catch(SystemException){return Rejected;}
        }
    }
}
