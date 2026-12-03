using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace PCManager {
    sealed class DashboardSessionReading {
        internal string Account {get;}
        internal bool? IsAdministrator {get;}
        internal bool? IsFiltered {get;}
        internal DashboardSessionReading(string account,bool? administrator=null,bool? filtered=null){
            Account=account;IsAdministrator=administrator;IsFiltered=filtered;
        }
    }
    // Account membership at Windows logon, not the current process's elevation state.
    static class DashboardSession {
        const uint TokenQuery=0x0008, ProcessQueryLimited=0x1000;
        const int TokenUser=1,TokenGroups=2,TokenElevationType=18,TokenLinkedToken=19,TokenHasRestrictions=21;
        const int WtsUserName=5,WtsDomainName=7;
        const uint GroupEnabled=0x00000004,GroupDenyOnly=0x00000010;
        static class WindowsSids { internal static readonly SecurityIdentifier Administrators=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null); }

        internal enum AdminGroup { Unknown, Absent, Enabled, DenyOnly, Disabled }

        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool ProcessIdToSessionId(uint processId,out uint sessionId);
        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(uint access,
            [MarshalAs(UnmanagedType.Bool)] bool inherit,uint processId);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
        [DllImport("wtsapi32.dll",EntryPoint="WTSQuerySessionInformationW",ExactSpelling=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool WtsQuerySessionInformation(IntPtr server,uint sessionId,int info,out IntPtr buffer,out uint length);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr buffer);
        [DllImport("advapi32.dll",SetLastError=true,EntryPoint="OpenProcessToken")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool OpenShellToken(SafeProcessHandle process,uint access,out SafeAccessTokenHandle token);
        [DllImport("advapi32.dll",SetLastError=true,EntryPoint="OpenProcessToken")]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool OpenOwnToken(IntPtr process,uint access,out SafeAccessTokenHandle token);
        [DllImport("advapi32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GetTokenInformation(SafeAccessTokenHandle token,int info,IntPtr buffer,int length,out int required);

        [StructLayout(LayoutKind.Sequential)]
        struct SidAndAttributes {
            internal IntPtr Sid;
            internal uint Attributes;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct TokenGroupHeader {
            internal uint Count;
            internal SidAndAttributes First;
        }
        static readonly int GroupOffset=Marshal.OffsetOf(typeof(TokenGroupHeader),nameof(TokenGroupHeader.First)).ToInt32();
        static readonly int GroupSize=Marshal.SizeOf(typeof(SidAndAttributes));

        static string WtsString(uint session,int kind){
            if(!WtsQuerySessionInformation(IntPtr.Zero,session,kind,out var buffer,out var bytes))return null;
            try {
                if(buffer==IntPtr.Zero||bytes<2||bytes>32768||(bytes&1)!=0)return null;
                return Marshal.PtrToStringUni(buffer,(int)(bytes/2)).TrimEnd('\0');
            } finally { if(buffer!=IntPtr.Zero)WTSFreeMemory(buffer); }
        }
        static T Query<T>(SafeAccessTokenHandle token,int kind,int minimum,Func<IntPtr,int,T> parse,T unknown){
            int bytes;
            GetTokenInformation(token,kind,IntPtr.Zero,0,out bytes);
            if(bytes<minimum||bytes>1024*1024)return unknown;
            var buffer=Marshal.AllocHGlobal(bytes);
            try {
                return GetTokenInformation(token,kind,buffer,bytes,out var used)&&used>=minimum&&used<=bytes
                    ?parse(buffer,used):unknown;
            } finally { Marshal.FreeHGlobal(buffer); }
        }
        static SecurityIdentifier UserSid(SafeAccessTokenHandle token)=>
            Query<SecurityIdentifier>(token,TokenUser,IntPtr.Size,(p,n)=>{
                var sid=Marshal.ReadIntPtr(p);
                return sid==IntPtr.Zero?null:new SecurityIdentifier(sid);
            },null);
        static int? TokenInt(SafeAccessTokenHandle token,int kind)=>
            Query<int?>(token,kind,4,(p,n)=>Marshal.ReadInt32(p),null);
        static AdminGroup Group(SafeAccessTokenHandle token)=>
            Query(token,TokenGroups,GroupOffset,(p,n)=>{
                int count=Marshal.ReadInt32(p);
                if(count<0||count>(n-GroupOffset)/GroupSize)return AdminGroup.Unknown;
                for(int i=0;i<count;i++){
                    var entry=Marshal.PtrToStructure<SidAndAttributes>(IntPtr.Add(p,GroupOffset+i*GroupSize));
                    if(entry.Sid==IntPtr.Zero||!WindowsSids.Administrators.Equals(new SecurityIdentifier(entry.Sid)))continue;
                    if((entry.Attributes&GroupDenyOnly)!=0)return AdminGroup.DenyOnly;
                    return (entry.Attributes&GroupEnabled)!=0?AdminGroup.Enabled:AdminGroup.Disabled;
                }
                return AdminGroup.Absent;
            },AdminGroup.Unknown);
        static SafeAccessTokenHandle Linked(SafeAccessTokenHandle token)=>
            Query<SafeAccessTokenHandle>(token,TokenLinkedToken,IntPtr.Size,(p,n)=>{
                var raw=Marshal.ReadIntPtr(p);
                return raw==IntPtr.Zero||raw==new IntPtr(-1)?null:new SafeAccessTokenHandle(raw);
            },null);
        static bool MatchingAccount(SecurityIdentifier tokenUser,string account,SecurityIdentifier accountSid){
            if(tokenUser==null)return false;
            if(accountSid!=null)return tokenUser.Equals(accountSid);
            try{return string.Equals(tokenUser.Translate(typeof(NTAccount)).Value,account,StringComparison.OrdinalIgnoreCase);}
            catch(IdentityNotMappedException){return false;}
            catch(SystemException){return false;}
        }
        static SecurityIdentifier Translate(string account){
            try{return (SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier));}
            catch(IdentityNotMappedException){return null;}
            catch(SystemException){return null;}
        }
        internal static DashboardSessionReading Classify(string account,bool sameAccount,AdminGroup group,int? elevation,
            AdminGroup linkedGroup,bool? restricted){
            if(!sameAccount)return new DashboardSessionReading(account);
            if(group==AdminGroup.Enabled)return new DashboardSessionReading(account,true,elevation.HasValue?(bool?)(elevation==3):null);
            if(elevation==3&&(linkedGroup==AdminGroup.Enabled||group==AdminGroup.DenyOnly))
                return new DashboardSessionReading(account,true,true);
            if(elevation==1&&group==AdminGroup.Absent&&restricted==false)
                return new DashboardSessionReading(account,false,false);
            return new DashboardSessionReading(account);
        }
        static DashboardSessionReading ReadToken(SafeAccessTokenHandle token,string name,SecurityIdentifier accountSid){
            var user=UserSid(token);
            if(!MatchingAccount(user,name,accountSid))return new DashboardSessionReading(name);
            var elevation=TokenInt(token,TokenElevationType);
            var group=Group(token);
            var linkedGroup=AdminGroup.Unknown;
            if(elevation==3&&group!=AdminGroup.Enabled){
                using(var linked=Linked(token)){
                    if(linked!=null&&user.Equals(UserSid(linked)))linkedGroup=Group(linked);
                }
            }
            // TokenHasRestrictions guards the same-account process fallback from declaring a
            // constrained/partially stripped token to be proof of non-membership.
            int? restricted=TokenInt(token,TokenHasRestrictions);
            return Classify(name,true,group,elevation,linkedGroup,restricted.HasValue?(bool?)(restricted!=0):null);
        }
        static DashboardSessionReading ReadShell(uint session,string account,SecurityIdentifier accountSid){
            var hwnd=GetShellWindow();
            if(hwnd==IntPtr.Zero||GetWindowThreadProcessId(hwnd,out var shellPid)==0||shellPid==0
                ||!ProcessIdToSessionId(shellPid,out var shellSession)||shellSession!=session)return new DashboardSessionReading(account);
            using(var process=OpenProcess(ProcessQueryLimited,false,shellPid)){
                if(process.IsInvalid||GetWindowThreadProcessId(hwnd,out var currentPid)==0||currentPid!=shellPid)
                    return new DashboardSessionReading(account);
                if(OpenShellToken(process,TokenQuery,out var token))
                    using(token)return ReadToken(token,account,accountSid);
            }
            return new DashboardSessionReading(account);
        }
        internal sealed class GrantTarget {
            internal readonly uint Session;
            internal readonly string Account;
            internal readonly SecurityIdentifier Sid;
            internal GrantTarget(uint session,string account,SecurityIdentifier sid){
                Session=session;Account=account;Sid=sid;
            }
        }
        // The protected worker uses the same check again after UAC. In
        // particular, never substitute the credentials used in that prompt.
        internal static GrantTarget ReadGrantTarget(){
            try{
                if(!ProcessIdToSessionId(GetCurrentProcessId(),out var session)||session==0)return null;
                var user=WtsString(session,WtsUserName);var domain=WtsString(session,WtsDomainName);
                if(string.IsNullOrWhiteSpace(user)||string.IsNullOrWhiteSpace(domain))return null;
                string account=domain+"\\"+user;
                var accountSid=Translate(account);
                if(accountSid==null)return null;
                var hwnd=GetShellWindow();
                if(hwnd==IntPtr.Zero||GetWindowThreadProcessId(hwnd,out var shellPid)==0||shellPid==0||
                    !ProcessIdToSessionId(shellPid,out var shellSession)||shellSession!=session)return null;
                using(var process=OpenProcess(ProcessQueryLimited,false,shellPid)){
                    if(process.IsInvalid||GetWindowThreadProcessId(hwnd,out var currentPid)==0||currentPid!=shellPid||
                        !OpenShellToken(process,TokenQuery,out var token))return null;
                    using(token){
                        var shellSid=UserSid(token);
                        if(shellSid==null||!shellSid.Equals(accountSid))return null;
                    }
                }
                // A sign-out or replacement shell during this check is not authorization for a new target.
                if(!string.Equals(user,WtsString(session,WtsUserName),StringComparison.OrdinalIgnoreCase)||
                   !string.Equals(domain,WtsString(session,WtsDomainName),StringComparison.OrdinalIgnoreCase)||
                   GetWindowThreadProcessId(GetShellWindow(),out var finalPid)==0||finalPid!=shellPid)return null;
                return new GrantTarget(session,account,accountSid);
            }catch(SystemException){return null;}
        }
        internal static DashboardSessionReading Read(){
            string account=null;
            try {
                if(!ProcessIdToSessionId(GetCurrentProcessId(),out var session)||session==0)return new DashboardSessionReading(null);
                var user=WtsString(session,WtsUserName);
                if(string.IsNullOrWhiteSpace(user))return new DashboardSessionReading(null);
                var domain=WtsString(session,WtsDomainName);
                // An unqualified name is safe to display WTS reported it, but not safe
                // to resolve as Windows could choose an unrelated identity with that name.
                account=string.IsNullOrWhiteSpace(domain)?user:domain+"\\"+user;
                var sid=string.IsNullOrWhiteSpace(domain)?null:Translate(account);
                var shell=ReadShell(session,account,sid);
                if(shell.IsAdministrator.HasValue)return shell;
                // Permit fallback only if the current process token independently matches
                // the WTS principal. A Run as different user or elevation prompt supplied
                // with another account's credentials can therefore never confuse this result.
                if(OpenOwnToken(GetCurrentProcess(),TokenQuery,out var own))
                    using(own)return ReadToken(own,account,sid);
            } catch(SystemException){}
            return new DashboardSessionReading(account);
        }
    }
}
