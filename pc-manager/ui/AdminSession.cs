using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32.SafeHandles;

namespace PCManager {
    sealed class AdminSession : IDisposable {
        const string Prefix="PCManager.Admin.";
        const int MaxFieldBytes=32000;
        const byte Ready=0x6A;
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        readonly NamedPipeServerStream pipe;
        readonly Process worker;
        readonly object exchange=new object();
        volatile bool disposed;
        AdminSession(NamedPipeServerStream pipe,Process worker){this.pipe=pipe;this.worker=worker;}
        internal static bool IsAdministrator(){
            using(var identity=WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        internal bool Alive{
            get{
                try{return !disposed&&pipe.IsConnected&&!worker.HasExited;}
                catch(InvalidOperationException){return false;}
            }
        }
        static string ProgramPath=>Assembly.GetEntryAssembly().Location;
        [DllImport("kernel32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint processId);
        [DllImport("kernel32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint processId);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint processId);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool QueryFullProcessImageName(SafeProcessHandle process,uint flags,StringBuilder name,ref uint length);
        static bool SameProgram(uint pid){
            using(var process=OpenProcess(0x1000,false,pid)){
                if(process.IsInvalid)return false;
                uint length=32768;var path=new StringBuilder((int)length);
                return QueryFullProcessImageName(process,0,path,ref length) &&
                    string.Equals(Path.GetFullPath(path.ToString()),Path.GetFullPath(ProgramPath),StringComparison.OrdinalIgnoreCase);
            }
        }
        internal static AdminSession Open(){
            var name=Guid.NewGuid().ToString("N");
            var acl=new PipeSecurity();
            acl.SetAccessRuleProtection(true,false);
            var access=PipeAccessRights.FullControl;
            using(var identity=WindowsIdentity.GetCurrent()){
                acl.AddAccessRule(new PipeAccessRule(identity.User,PipeAccessRights.FullControl,AccessControlType.Allow));
            }
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null),access,AccessControlType.Allow));
            var server=new NamedPipeServerStream(Prefix+name,PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,acl);
            Process p=null;
            try{
                int parent;
                using(var self=Process.GetCurrentProcess())parent=self.Id;
                p=Process.Start(new ProcessStartInfo(ProgramPath,"--admin-session "+name+" "+parent.ToString(CultureInfo.InvariantCulture)){
                    Verb="runas",UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden,
                    WorkingDirectory=Path.GetDirectoryName(ProgramPath)
                });
                if(p==null)throw new InvalidOperationException("Yönetici yardımcı işlemi açılamadı.");
                using(var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12))){
                    server.WaitForConnectionAsync(timeout.Token).GetAwaiter().GetResult();
                    if(!GetNamedPipeClientProcessId(server.SafePipeHandle,out var peer)||peer!=(uint)p.Id)
                        throw new UnauthorizedAccessException("Yönetici oturumunun kimliği doğrulanamadı.");
                    var ready=new byte[1];
                    if(server.ReadAsync(ready,0,1,timeout.Token).GetAwaiter().GetResult()!=1||ready[0]!=Ready)
                        throw new IOException("Yönetici yardımcı işlemi bu pencereyi doğrulayamadı.");
                }
                return new AdminSession(server,p);
            }catch(Win32Exception e) when(e.NativeErrorCode==1223){
                server.Dispose();p?.Dispose();throw new OperationCanceledException("Windows yönetici onayı iptal edildi.",e);
            }catch(OperationCanceledException){
                server.Dispose();p?.Dispose();throw new TimeoutException("Yönetici oturumu zamanında bağlanamadı.");
            }catch{
                server.Dispose();p?.Dispose();throw;
            }
        }
        static void WriteField(BinaryWriter output,string data){
            var bytes=Utf8.GetBytes(data??"");
            if(bytes.Length>MaxFieldBytes)throw new InvalidDataException("İşlem verisi sınırı aşıldı.");
            output.Write(bytes.Length);output.Write(bytes);
        }
        static string ReadField(BinaryReader input){
            int size=input.ReadInt32();
            if(size<0||size>MaxFieldBytes)throw new InvalidDataException("Yönetici oturumu verisi geçersiz.");
            var bytes=input.ReadBytes(size);
            if(bytes.Length!=size)throw new EndOfStreamException();
            return Utf8.GetString(bytes);
        }
        internal void Send(string[] args){
            // Do not send a partial request if validation fails.
            byte[] request;
            using(var fields=new MemoryStream()){
                using(var writer=new BinaryWriter(fields,Utf8,true)){
                    if(args==null||args.Length<1||args.Length>6)throw new ArgumentException("Geçersiz yönetici işlemi.");
                    writer.Write(args.Length);
                    foreach(var field in args)WriteField(writer,field);
                }
                request=fields.ToArray();
            }
            lock(exchange){
                if(!Alive)throw new IOException("Yönetici oturumu kapandı. Yeniden izin iste.");
                string reply;
                try{
                    pipe.Write(request,0,request.Length);pipe.Flush();
                    using(var reader=new BinaryReader(pipe,Utf8,true))reply=ReadField(reader);
                }catch(IOException){Dispose();throw new IOException("Yönetici oturumu kesildi. Yeniden izin iste.");}
                catch(ObjectDisposedException){throw new IOException("Yönetici oturumu kapandı. Yeniden izin iste.");}
                if(reply.Length!=0)throw new InvalidOperationException(reply);
            }
        }
        internal static int Run(string[] args){
            if(args.Length!=3||!Guid.TryParseExact(args[1],"N",out var name)||
                !uint.TryParse(args[2],NumberStyles.None,CultureInfo.InvariantCulture,out var parent)||parent==0||
                !IsAdministrator())return 2;
            try{
                // Identification only: the normal application must never be able to impersonate the elevated token.
                using(var client=new NamedPipeClientStream(".",Prefix+name.ToString("N"),PipeDirection.InOut,
                    PipeOptions.None,TokenImpersonationLevel.Identification)){
                    client.Connect(12000);
                    if(!GetNamedPipeServerProcessId(client.SafePipeHandle,out var peer)||peer!=parent||!SameProgram(peer))return 3;
                    client.WriteByte(Ready);client.Flush();
                    using(var reader=new BinaryReader(client,Utf8,true))
                    using(var writer=new BinaryWriter(client,Utf8,true)){
                        while(true){
                            int n;
                            try{n=reader.ReadInt32();}catch(EndOfStreamException){return 0;}
                            if(n<1||n>6)return 3;
                            var work=new string[n];
                            for(int i=0;i<work.Length;i++)work[i]=ReadField(reader);
                            string error="";
                            try{Execute(work);}
                            catch(Exception e){
                                error=string.IsNullOrWhiteSpace(e.Message)?"Windows işlemi tamamlanmadı.":e.Message;
                                if(error.Length>3000)error=error.Substring(0,3000);
                            }
                            WriteField(writer,error);writer.Flush();
                        }
                    }
                }
            }catch(IOException){return 1;}catch(UnauthorizedAccessException){return 1;}
            catch(TimeoutException){return 1;}catch(DecoderFallbackException){return 1;}
        }
        internal static void Execute(string[] args){
            if(!IsAdministrator())throw new UnauthorizedAccessException("Bu işlem için Windows yönetici izni gerekiyor.");
            switch(args.Length>0?args[0]:""){
                case "eth-apply":case "eth-restore":case "eth-speed":EthernetPlatform.RunElevated(args);break;
                case "usb-reset":case "usb-disable":case "usb-enable":PortsPlatform.RunElevated(args);break;
                default:throw new ArgumentException("Bu yönetici işlemi PC Manager’da desteklenmiyor.");
            }
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;pipe.Dispose();worker.Dispose();
        }
    }
    sealed partial class Screen {
        AdminSession sessionAdmin;
        bool openingAdmin;
        readonly Button adminButton=new Button{Content="Yönetici izni iste",VerticalAlignment=VerticalAlignment.Center};
        readonly TextBlock adminStateText=new TextBlock{VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.SemiBold,Text="Yönetici izni etkin"};
        readonly Border adminStateChip=new Border{VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(9,5,9,5),
            CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1)};
        readonly bool appIsAdmin=AdminSession.IsAdministrator();
        void SetupAdminButton(){
            System.Windows.Automation.AutomationProperties.SetName(adminButton,"Yönetici izni iste");
            adminButton.ToolTip="Ethernet ve USB yönetim işlemleri için bu pencere kapanana kadar Windows onayı alır.";
            System.Windows.Automation.AutomationProperties.SetHelpText(adminButton,"Windows yönetici onayı yalnızca bu PC Manager oturumu için.");
            var state=new StackPanel{Orientation=Orientation.Horizontal};
            var mark=new TextBlock{Text="✓",Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center,
                FontWeight=FontWeights.Bold};
            mark.SetResourceReference(TextBlock.ForegroundProperty,"PingGood");
            adminStateText.SetResourceReference(TextBlock.ForegroundProperty,"PingGood");
            state.Children.Add(mark);state.Children.Add(adminStateText);adminStateChip.Child=state;
            adminStateChip.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            adminStateChip.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            adminStateChip.ToolTip="Ethernet ve USB için uygulama yönetici izni etkin. Windows hesabının üyeliği Genel bakış’ta gösterilir.";
            adminButton.Click+=async(s,e)=>await RequestAdminSession();
            Closed+=(s,e)=>sessionAdmin?.Dispose();
            UpdateAdminButton();
        }
        void UpdateAdminButton(){
            if(closing)return;
            bool active=appIsAdmin||sessionAdmin?.Alive==true;
            adminButton.Content=openingAdmin?"Onay bekleniyor…":"Yönetici izni iste";
            adminButton.IsEnabled=!openingAdmin&&!active;
            adminButton.Visibility=active?Visibility.Collapsed:Visibility.Visible;
            adminStateChip.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        }
        async Task RequestAdminSession(){
            if(openingAdmin||appIsAdmin||sessionAdmin?.Alive==true)return;
            openingAdmin=true;adminNotice.Text="";UpdateAdminButton();
            try{
                var replacement=await Task.Run(AdminSession.Open);
                if(closing){replacement.Dispose();return;}
                sessionAdmin?.Dispose();sessionAdmin=replacement;
                adminNotice.Text="";
            }catch(OperationCanceledException){if(!closing)adminNotice.Text="Windows yönetici onayı iptal edildi.";}
            catch(Exception e){if(!closing)adminNotice.Error(e.Message);}
            finally{openingAdmin=false;UpdateAdminButton();}
        }
        static bool NeedsAdminButton(string name){
            switch(name){
                case "Uygula":case "Önceki IPv4 ayarını geri yükle":case "Hız ayarını uygula":
                case "Aygıtı devre dışı bırak":case "Aygıtı etkinleştir":case "Seçili portu sıfırla":return true;
                default:return false;
            }
        }
    }
}
