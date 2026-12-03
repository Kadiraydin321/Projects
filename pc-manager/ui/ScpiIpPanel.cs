using System;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        readonly TextBox directScpiHost=new TextBox{Text="127.0.0.1",MaxLength=15,Width=150};
        readonly TextBox directScpiQuery=new TextBox{Text="*IDN?",MaxLength=4096,MinWidth=155,Width=225};
        readonly TextBox directScpiReply=new TextBox{IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),
            TextWrapping=TextWrapping.Wrap,MinHeight=52,MaxHeight=148,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly TextBlock directScpiStatus=Note("Bağlı değil.");
        readonly CheckBox simFixedPort=new CheckBox{Content="IP ile erişim için varsayılan port (5025)",IsChecked=true};
        readonly ComboBox localScpiAddresses=new ComboBox{MinWidth=150};
        Button directScpiConnect,directScpiStop,directScpiSend;
        ScpiIpClient directClient;
        bool directBusy,refreshingScpiAddresses;
        void AddServerIpOptions(WrapPanel fields,StackPanel panel){
            AddScpiField(fields,"Aktif yerel IP seç",localScpiAddresses,158);
            localScpiAddresses.ToolTip="Sunucu ancak bu bilgisayara atanmış aktif LAN IP’sini veya yerel 127.x.x.x adresini kullanabilir.";
            localScpiAddresses.SelectionChanged+=(s,e)=>{
                if(localScpiAddresses.SelectedItem is string addr)simIp.Text=addr;
            };
            simFixedPort.Checked+=(s,e)=>{simPort.Text=ScpiIpClient.DefaultPort.ToString(CultureInfo.InvariantCulture);simPort.IsEnabled=false;};
            simFixedPort.Unchecked+=(s,e)=>simPort.IsEnabled=true;
            simPort.IsEnabled=simFixedPort.IsChecked!=true;
            panel.Children.Add(fields);panel.Children.Add(simFixedPort);
        }
        async Task RefreshServerIpOptions(){
            if(refreshingScpiAddresses||closing)return;
            refreshingScpiAddresses=true;
            try{
                var addresses=await Task.Run(ScpiIpClient.LocalAddresses);
                if(closing)return;
                var old=localScpiAddresses.ItemsSource as string[];
                if(old!=null&&System.Linq.Enumerable.SequenceEqual(old,addresses))return;
                localScpiAddresses.ItemsSource=addresses;
            }catch(System.Net.NetworkInformation.NetworkInformationException){
                if(!closing&&localScpiAddresses.ItemsSource==null)localScpiAddresses.ItemsSource=new[]{"127.0.0.1"};
            }finally{refreshingScpiAddresses=false;}
        }
        UIElement BuildDirectScpi(){
            var body=new StackPanel{Margin=new Thickness(0,3,0,8)};
            body.Children.Add(Note("Yalnızca IP yazılır. TCP portu otomatik 5025’tir; VISA adresi gerekmez."));
            var inputs=Buttons();
            FieldInto(inputs,"Simülatör IPv4",directScpiHost);
            directScpiConnect=Add(inputs,"IP ile bağlan",async(s,e)=>await ConnectDirectScpi());
            directScpiConnect.Tag="primary";
            directScpiStop=Add(inputs,"Bağlantıyı kapat",(s,e)=>DisconnectDirectScpi("Bağlantı kapatıldı."));
            body.Children.Add(inputs);body.Children.Add(directScpiStatus);
            var queries=Buttons();
            FieldInto(queries,"SCPI sorgusu",directScpiQuery);
            directScpiSend=Add(queries,"Sorgula",async(s,e)=>await QueryDirectScpi());
            body.Children.Add(queries);body.Children.Add(directScpiReply);
            directScpiHost.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&directScpiConnect.IsEnabled){e.Handled=true;await ConnectDirectScpi();}};
            directScpiQuery.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&directScpiSend.IsEnabled){e.Handled=true;await QueryDirectScpi();}};
            Closed+=(s,e)=>directClient?.Dispose();
            RenderDirectScpi();
            return new Expander{Header="IP ile doğrudan bağlantı",IsExpanded=false,Content=body,Margin=new Thickness(0,9,0,7)};
        }
        static void FieldInto(WrapPanel root,string label,Control control){
            System.Windows.Automation.AutomationProperties.SetName(control,label);
            root.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,6)});
            control.Margin=new Thickness(0,0,8,6);root.Children.Add(control);
        }
        void RenderDirectScpi(){
            if(directScpiConnect==null||closing)return;
            bool connected=directClient!=null;
            directScpiConnect.IsEnabled=!directBusy&&!connected;directScpiHost.IsEnabled=!directBusy&&!connected;
            directScpiStop.IsEnabled=connected;directScpiSend.IsEnabled=!directBusy&&connected;
            directScpiQuery.IsEnabled=!directBusy&&connected;
        }
        void DisconnectDirectScpi(string message){
            var old=directClient;directClient=null;old?.Dispose();
            if(!closing){directScpiStatus.Text=message;RenderDirectScpi();}
        }
        async Task ConnectDirectScpi(){
            if(directBusy||directClient!=null)return;
            string target=directScpiHost.Text;
            directBusy=true;directScpiStatus.Text="TCP 5025 üzerinden bağlanılıyor…";
            directScpiReply.Text="";RenderDirectScpi();
            try{
                var connection=await Task.Run(()=>ScpiIpClient.Open(target));
                if(closing){connection.Dispose();return;}
                directClient=connection;directScpiStatus.Text="Bağlı: "+connection.Host+":5025 · "+connection.Model;
                directScpiReply.Text=connection.Identity;
            }catch(Exception e)when(e is ArgumentException||e is InvalidDataException||e is IOException||e is SocketException||e is TimeoutException){
                if(!closing)directScpiStatus.Text="Bağlanamadı: "+e.Message+" Simülatörün hedef IP’de 5025 portunda çalıştığını kontrol et.";
            }finally{directBusy=false;RenderDirectScpi();}
        }
        async Task QueryDirectScpi(){
            var session=directClient;if(session==null||directBusy)return;
            string query;
            try{query=ScpiIpClient.ValidateQuery(directScpiQuery.Text);}
            catch(ArgumentException e){directScpiStatus.Text=e.Message;return;}
            directBusy=true;RenderDirectScpi();
            try{
                var reply=await Task.Run(()=>session.Query(query));
                if(!closing&&directClient==session){
                    directScpiStatus.Text="Bağlı: "+session.Host+":5025 · "+session.Model;
                    directScpiReply.Text=reply.Length==0?"(Boş yanıt)":reply;
                }
            }catch(Exception e)when(e is InvalidDataException||e is IOException||e is SocketException||e is TimeoutException||e is ObjectDisposedException){
                if(!closing&&directClient==session)DisconnectDirectScpi("Bağlantı kapandı: "+e.Message);
            }finally{directBusy=false;RenderDirectScpi();}
        }
    }
}
