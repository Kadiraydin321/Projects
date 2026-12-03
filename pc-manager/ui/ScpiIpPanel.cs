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
        readonly TextBox directScpiHost=new TextBox{MaxLength=22,Width=168};
        readonly TextBox directScpiQuery=new TextBox{Text="*IDN?",MaxLength=4096,MinWidth=155,Width=225};
        readonly TextBox directScpiReply=new TextBox{IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),
            TextWrapping=TextWrapping.Wrap,MinHeight=52,MaxHeight=148,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly TextBlock directScpiStatus=Note("Bağlı değil.");
        readonly CheckBox simAutoPort=new CheckBox{Content="Portu otomatik seç",IsChecked=true};
        readonly ComboBox localScpiAddresses=new ComboBox{MinWidth=150};
        Button directScpiConnect,directScpiSelected,directScpiStop,directScpiSend;
        Expander directScpiPanel;
        ScpiIpClient directClient;
        bool directBusy,refreshingScpiAddresses;
        void AddServerIpOptions(WrapPanel fields,StackPanel panel){
            AddScpiField(fields,"Bu bilgisayarın IP’si",localScpiAddresses,165);
            localScpiAddresses.ItemsSource=new[]{"127.0.0.1"};
            localScpiAddresses.SelectedItem="127.0.0.1";
            localScpiAddresses.ToolTip="Aynı bilgisayarda çalışıyorsan 127.0.0.1 seçili kalsın.";
            localScpiAddresses.SelectionChanged+=(s,e)=>{
                if(localScpiAddresses.SelectedItem is string addr)simIp.Text=addr;
            };
            simAutoPort.Checked+=(s,e)=>simPort.IsEnabled=false;
            simAutoPort.Unchecked+=(s,e)=>simPort.IsEnabled=true;
            simPort.IsEnabled=false;
            simIp.TextChanged+=(s,e)=>{
                if(!string.Equals(localScpiAddresses.SelectedItem as string,simIp.Text,StringComparison.Ordinal))
                    localScpiAddresses.SelectedItem=simIp.Text;
            };
            panel.Children.Add(fields);
            var advanced=new StackPanel();
            advanced.Children.Add(simAutoPort);
            var custom=new WrapPanel();
            AddScpiField(custom,"Elle yerel IP",simIp,155);
            AddScpiField(custom,"Sabit port",simPort,104);
            advanced.Children.Add(custom);
            panel.Children.Add(new Expander{Header="Gelişmiş ağ ayarları",Content=advanced,Margin=new Thickness(0,3,0,2)});
        }
        async Task RefreshServerIpOptions(){
            if(refreshingScpiAddresses||closing)return;
            refreshingScpiAddresses=true;
            try{
                var addresses=await Task.Run(ScpiIpClient.LocalAddresses);
                if(closing)return;
                var old=localScpiAddresses.ItemsSource as string[];
                if(old!=null&&System.Linq.Enumerable.SequenceEqual(old,addresses))return;
                var chosen=simIp.Text;
                localScpiAddresses.ItemsSource=addresses;
                localScpiAddresses.SelectedItem=chosen;
            }catch(System.Net.NetworkInformation.NetworkInformationException){
                if(!closing&&localScpiAddresses.ItemsSource==null)localScpiAddresses.ItemsSource=new[]{"127.0.0.1"};
            }finally{refreshingScpiAddresses=false;}
        }
        UIElement BuildDirectScpi(){
            var body=new StackPanel{Margin=new Thickness(0,3,0,8)};
            body.Children.Add(directScpiStatus);
            var inputs=Buttons();
            FieldInto(inputs,"Kopyalanan IP:Port",directScpiHost);
            directScpiConnect=Add(inputs,"Adresle bağlan",async(s,e)=>await ConnectDirectScpi(directScpiHost.Text));
            var manual=new Expander{Header="Başka bilgisayardaki simülatöre bağlan",Content=inputs,Margin=new Thickness(0,5,0,3)};
            body.Children.Add(manual);
            var queries=Buttons();
            FieldInto(queries,"SCPI sorgusu",directScpiQuery);
            directScpiSend=Add(queries,"Sorgula",async(s,e)=>await QueryDirectScpi());
            directScpiStop=Add(queries,"Bağlantıyı kapat",(s,e)=>DisconnectDirectScpi("Bağlantı kapatıldı."));
            body.Children.Add(queries);body.Children.Add(directScpiReply);
            directScpiHost.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&directScpiConnect.IsEnabled){e.Handled=true;await ConnectDirectScpi(directScpiHost.Text);}};
            directScpiQuery.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&directScpiSend.IsEnabled){e.Handled=true;await QueryDirectScpi();}};
            Closed+=(s,e)=>directClient?.Dispose();
            directScpiPanel=new Expander{Header="Simülatör bağlantısı ve sorgu",Content=body,Margin=new Thickness(0,9,0,7)};
            RenderDirectScpi();return directScpiPanel;
        }
        async Task ConnectSelectedScpi(){
            var row=SimSelection;
            var state=row?.Active;
            if(state==null||row.Busy!=null||directBusy)return;
            if(directClient!=null)DisconnectDirectScpi("");
            await ConnectDirectScpi(ScpiEndpoint(state),state.Model.Id);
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
            if(directScpiSelected!=null)
                directScpiSelected.IsEnabled=!directBusy&&SimSelection?.Active!=null&&SimSelection.Busy==null;
        }
        void DisconnectDirectScpi(string message){
            var old=directClient;directClient=null;old?.Dispose();
            if(!closing){directScpiStatus.Text=message;RenderDirectScpi();}
        }
        async Task ConnectDirectScpi(string target,string model=null){
            if(directBusy||directClient!=null)return;
            directScpiPanel.IsExpanded=true;
            directBusy=true;directScpiStatus.Text="Bağlanılıyor: "+target;
            directScpiReply.Text="";RenderDirectScpi();
            try{
                var connection=await Task.Run(()=>ScpiIpClient.Open(target,model));
                if(closing){connection.Dispose();return;}
                directClient=connection;directScpiStatus.Text="Bağlı: "+connection.Host+":"+connection.Port+" · "+connection.Model;
                directScpiReply.Text=connection.Identity;
            }catch(Exception e)when(e is ArgumentException||e is InvalidDataException||e is IOException||e is SocketException||e is TimeoutException){
                if(!closing)directScpiStatus.Text="Bağlanamadı: "+e.Message+" Simülatörün açık olduğunu ve adresin güncel olduğunu kontrol et.";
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
                    directScpiStatus.Text="Bağlı: "+session.Host+":"+session.Port+" · "+session.Model;
                    directScpiReply.Text=reply.Length==0?"(Boş yanıt)":reply;
                }
            }catch(Exception e)when(e is InvalidDataException||e is IOException||e is SocketException||e is TimeoutException||e is ObjectDisposedException){
                if(!closing&&directClient==session)DisconnectDirectScpi("Bağlantı kapandı: "+e.Message);
            }finally{directBusy=false;RenderDirectScpi();}
        }
    }
}
