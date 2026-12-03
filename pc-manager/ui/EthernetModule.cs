using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace PCManager {
    partial class Screen {
        readonly ComboBox ethV5Adapters=new ComboBox{MinWidth=300};
        readonly ComboBox ethV5Speed=new ComboBox{MinWidth=285};
        readonly ComboBox ethMode=new ComboBox{MinWidth=220};
        readonly TextBox ethOneIp=new TextBox(),ethOneMask=new TextBox();
        readonly StackPanel ethSinglePanel=new StackPanel(),ethManyPanel=new StackPanel(),ethGatewayPanel=new StackPanel();
        readonly TextBlock ethSavedInfo=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,4)};
        readonly TextBlock ethActiveInfo=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,4)};
        bool ethPopulating,ethReadingLive;
        readonly TextBlock ethV5AdapterInfo=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,4)};
        readonly TextBlock ethV5Status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,6)};
        readonly TextBlock ethV5SpeedInfo=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,3)};
        readonly TextBox ethV5Gateways=new TextBox{MinWidth=240};
        readonly ObservableCollection<EthernetAddress> ethV5Addresses=new ObservableCollection<EthernetAddress>();
        readonly DataGrid ethV5AddressGrid=new DataGrid {
            AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,CanUserReorderColumns=false,
            CanUserSortColumns=false,HeadersVisibility=DataGridHeadersVisibility.Column,
            MinHeight=88,MaxHeight=190,SelectionMode=DataGridSelectionMode.Single
        };
        Button ethV5Apply,ethV5Restore,ethV5Add,ethV5Remove,ethV5SpeedApply,ethV5Refresh;
        bool ethV5Busy;
        EthernetAdapter SelectedEthernet=>ethV5Adapters.SelectedItem as EthernetAdapter;

        UIElement BuildEthernet(){
            var outer=Section();
            Field(outer,"Ethernet adaptörü",ethV5Adapters);outer.Children.Add(ethV5AdapterInfo);
            outer.Children.Add(ethSavedInfo);outer.Children.Add(ethActiveInfo);
            outer.Children.Add(new Separator{Margin=new Thickness(0,8,0,8)});
            ethMode.ItemsSource=new[]{"DHCP (otomatik)","Manuel (tekli IPv4)","Manuel (çoklu IPv4)"};
            AutomationProperties.SetName(ethMode,"IPv4 yapılandırma modu");
            Field(outer,"IPv4 ayar modu",ethMode);
            Field(ethSinglePanel,"IPv4 adresi",ethOneIp);
            Field(ethSinglePanel,"Alt ağ maskesi",ethOneMask);
            outer.Children.Add(ethSinglePanel);
            outer.Children.Add(ethManyPanel);
            ethManyPanel.Children.Add(new TextBlock{Text="IPv4 adresleri",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,11,0,6)});
            var update=new Binding("Address"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};
            var subnetUpdate=new Binding("Mask"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};
            ethV5AddressGrid.Columns.Add(new DataGridTextColumn{Header="IPv4 adresi",Width=new DataGridLength(1,DataGridLengthUnitType.Star),Binding=update});
            ethV5AddressGrid.Columns.Add(new DataGridTextColumn{Header="Alt ağ maskesi",Width=new DataGridLength(1,DataGridLengthUnitType.Star),Binding=subnetUpdate});
            ethV5AddressGrid.ItemsSource=ethV5Addresses;
            AutomationProperties.SetName(ethV5AddressGrid,"Ethernet IPv4 adresleri");
            ethManyPanel.Children.Add(ethV5AddressGrid);
            var add=Buttons();ethManyPanel.Children.Add(add);
            ethV5Add=Add(add,"IPv4 ekle",(_,e)=>{
                if(ethV5Addresses.Count>=64){ethV5Status.Text="En fazla 64 IPv4 adresi eklenebilir.";return;}
                var row=new EthernetAddress();
                ethV5Addresses.Add(row);ethV5AddressGrid.SelectedItem=row;
                ethV5AddressGrid.CurrentCell=new DataGridCellInfo(row,ethV5AddressGrid.Columns[0]);
                ethV5AddressGrid.ScrollIntoView(row);ethV5AddressGrid.Focus();ethV5AddressGrid.BeginEdit();
            });
            ethV5Remove=Add(add,"Seçili IPv4’ü kaldır",(_,e)=>{
                if(ethV5AddressGrid.SelectedItem is EthernetAddress row){ethV5AddressGrid.CancelEdit();ethV5Addresses.Remove(row);}
            });
            ethManyPanel.Children.Add(Note("Yeni satırlara 255.255.255.0 maskesi verilir; istersen değiştirebilirsin."));
            Field(ethGatewayPanel,"Varsayılan ağ geçidi (isteğe bağlı)",ethV5Gateways);
            outer.Children.Add(ethGatewayPanel);
            var apply=Buttons();outer.Children.Add(apply);
            ethV5Apply=Add(apply,"Uygula",async(_,e)=>await ApplyEthernetIpv4(false));
            ethV5Restore=Add(apply,"Önceki IPv4 ayarını geri yükle",async(_,e)=>await ApplyEthernetIpv4(true));
            ethV5Refresh=Add(apply,"Yenile",async(_,e)=>await LoadEthernet(SelectedEthernet?.Id.ToString("D")));

            outer.Children.Add(new Separator{Margin=new Thickness(0,10,0,10)});
            Field(outer,"Hız ve dupleks",ethV5Speed);
            outer.Children.Add(ethV5SpeedInfo);
            var speeds=Buttons();outer.Children.Add(speeds);
            ethV5SpeedApply=Add(speeds,"Hız ayarını uygula",async(_,e)=>await ApplyEthernetSpeed());
            outer.Children.Add(ethV5Status);

            ethV5Adapters.SelectionChanged+=(_,e)=>PopulateEthernetFields();
            ethV5AddressGrid.SelectionChanged+=(_,e)=>SetEthernetEnabled();
            ethMode.SelectionChanged+=(_,e)=>{
                if(!ethPopulating&&e.RemovedItems.Count!=0){
                    ethV5AddressGrid.CommitEdit(DataGridEditingUnit.Cell,true);
                    ethV5AddressGrid.CommitEdit(DataGridEditingUnit.Row,true);
                    if(ethMode.SelectedIndex==1 && ethV5Addresses.Count>0){
                        ethOneIp.Text=ethV5Addresses[0].Address??"";ethOneMask.Text=ethV5Addresses[0].Mask??EthernetPlatform.DefaultMask;
                    }else if((string)e.RemovedItems[0]=="Manuel (tekli IPv4)"&&ethV5Addresses.Count>0){
                        // Replace the display row so WPF reflects the update without a mutable binding shadow.
                        ethV5Addresses[0]=new EthernetAddress{Address=ethOneIp.Text,Mask=ethOneMask.Text};
                    }
                }
                SetEthernetEnabled();
            };
            ethV5Speed.SelectionChanged+=(_,e)=>SetEthernetEnabled();
            SetEthernetEnabled();
            return new ScrollViewer{Content=outer,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        void SetEthernetEnabled(){
            var adapter=SelectedEthernet;
            bool configure=!ethV5Busy&&adapter?.Configurable==true;
            bool single=ethMode.SelectedIndex==1,multiple=ethMode.SelectedIndex==2;
            ethSinglePanel.Visibility=single?Visibility.Visible:Visibility.Collapsed;
            ethManyPanel.Visibility=multiple?Visibility.Visible:Visibility.Collapsed;
            ethGatewayPanel.Visibility=single||multiple?Visibility.Visible:Visibility.Collapsed;
            ethV5Adapters.IsEnabled=!ethV5Busy;
            ethV5Refresh.IsEnabled=!ethV5Busy;
            ethMode.IsEnabled=configure;
            ethSinglePanel.IsEnabled=configure;
            ethV5AddressGrid.IsReadOnly=!configure;ethV5AddressGrid.IsEnabled=configure;
            ethV5Gateways.IsEnabled=configure;ethV5Add.IsEnabled=configure;
            ethV5Remove.IsEnabled=configure&&ethV5AddressGrid.SelectedItem!=null;
            ethV5Apply.IsEnabled=configure;ethV5Restore.IsEnabled=configure&&adapter.BackupAvailable;
            ethV5Speed.IsEnabled=!ethV5Busy&&adapter?.HasWmi==true&&adapter.Enabled.HasValue&&adapter.Speeds.Count>0;
            var speed=ethV5Speed.SelectedItem as SpeedSetting;
            ethV5SpeedApply.IsEnabled=ethV5Speed.IsEnabled&&speed!=null&&speed.Key!=adapter.CurrentSpeedKey;
        }
        void PopulateEthernetFields(){
            var adapter=SelectedEthernet;
            ethV5Status.Text="";
            var state=adapter?.Snapshot;
            ethPopulating=true;
            ethV5Addresses.Clear();
            if(state!=null){
                for(int i=0;i<state.Addresses.Length;i++)ethV5Addresses.Add(new EthernetAddress{
                    Address=state.Addresses[i],Mask=i<state.Masks.Length&&!string.IsNullOrWhiteSpace(state.Masks[i])?state.Masks[i]:EthernetPlatform.DefaultMask
                });
            }
            if(ethV5Addresses.Count==0)ethV5Addresses.Add(new EthernetAddress());
            ethOneIp.Text=ethV5Addresses[0].Address??"";
            ethOneMask.Text=ethV5Addresses[0].Mask??EthernetPlatform.DefaultMask;
            ethMode.SelectedIndex=state==null?-1:state.Dhcp?0:state.Addresses.Length>1?2:1;
            ethPopulating=false;
            ethV5Gateways.Text=state==null?"":string.Join(", ",state.Gateways);
            RefreshEthernetStatusLabels(adapter);
            ethSavedInfo.Text=adapter==null?"":"Kayıtlı yapılandırma: "+(state==null?"Windows’tan okunamadı.":
                state.Dhcp?"DHCP (otomatik)":state.Addresses.Length==0?"Manuel · IPv4 adresi yok":
                string.Join(" · ",state.Addresses.Zip(state.Masks,(ip,mask)=>ip+" / "+mask)))
                +(state==null?"":"\nVarsayılan ağ geçidi: "+(state.Dhcp?"DHCP ile alınır":state.Gateways.Length==0?"Yok":string.Join(", ",state.Gateways)));
            ethV5Speed.ItemsSource=adapter?.Speeds;
            ethV5Speed.SelectedItem=adapter?.Speeds.FirstOrDefault(s=>s.Key==adapter.CurrentSpeedKey);
            ethV5SpeedInfo.Text=adapter==null?"":adapter.Speeds.Count==0?
                "Bu adaptörün sürücüsü seçilebilir hız/dupleks değerleri sunmuyor.":
                (adapter.Enabled==null?"Windows bu adaptörün etkinlik durumunu bildirmedi."
                    : "Yalnızca sürücünün desteklediği hızlar listelenir. Uygulama sırasında bağlantı kısa süre kesilebilir.");
            SetEthernetEnabled();
        }
        void RefreshEthernetStatusLabels(EthernetAdapter adapter){
            var live=adapter?.Active;
            ethV5AdapterInfo.Text=adapter==null?"":adapter.Hardware+"  ·  Bağlantı hızı: "+adapter.LinkSpeed;
            ethActiveInfo.Text=adapter==null?"":"Anlık IPv4: "+(live==null||live.Addresses.Length==0?
                "Yok (ağ bağlantısı kapalı olabilir). Kayıtlı ayarlar yukarıda gösterilir.":string.Join(", ",live.Addresses));
        }
        async Task RefreshEthernetLive(){
            var adapter=SelectedEthernet;
            if(ethV5Busy||ethReadingLive||adapter==null||closing)return;
            ethReadingLive=true;
            try{
                var result=await Task.Run(()=>EthernetPlatform.ReadActive(adapter.Id));
                if(closing||ethV5Busy||SelectedEthernet!=adapter)return;
                adapter.Active=result.Active;adapter.LinkSpeed=result.LinkSpeed;
                RefreshEthernetStatusLabels(adapter);
            }finally{ethReadingLive=false;}
        }
        async Task LoadEthernet(string id){
            if(ethV5Busy)return;
            ethV5Busy=true;SetEthernetEnabled();ethV5Status.Text="Ethernet adaptörleri okunuyor…";
            try{
                var list=await Task.Run(EthernetPlatform.ListAdapters);
                if(closing)return;
                ethV5Adapters.ItemsSource=list;
                ethV5Adapters.SelectedItem=list.FirstOrDefault(a=>string.Equals(id,a.Id.ToString("D"),StringComparison.OrdinalIgnoreCase))??list.FirstOrDefault();
                PopulateEthernetFields();
                if(list.Count==0)ethV5Status.Text="Ethernet adaptörü bulunamadı. Windows Aygıt Yöneticisi’nde sürücüyü kontrol et.";
            }catch(Exception ex){if(!closing)ethV5Status.Text="Adaptörler okunamadı: "+ex.Message;}
            finally{ethV5Busy=false;SetEthernetEnabled();}
        }
        async Task ApplyEthernetIpv4(bool restore){
            var adapter=SelectedEthernet;if(ethV5Busy||adapter?.Configurable!=true)return;
            string[] args;
            if(restore){
                args=new[]{"eth-restore",adapter.Id.ToString("D")};
            }else{
                ethV5AddressGrid.CommitEdit(DataGridEditingUnit.Cell,true);
                ethV5AddressGrid.CommitEdit(DataGridEditingUnit.Row,true);
                try {
                    var entries=ethMode.SelectedIndex==1?new[]{new EthernetAddress{Address=ethOneIp.Text,Mask=ethOneMask.Text}}:
                        ethV5Addresses.Where(a=>!string.IsNullOrWhiteSpace(a.Address)).ToArray();
                    var gateway=ethV5Gateways.Text.Split(new[]{',',';','\r','\n',' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                    var costs=gateway.Select(g=>{
                        var i=Array.IndexOf(adapter.Snapshot.Gateways,g);
                        return i>=0&&i<adapter.Snapshot.GatewayCosts.Length?adapter.Snapshot.GatewayCosts[i]:(ushort)1;
                    }).ToArray();
                    var snapshot=EthernetPlatform.Validate(new EthernetSnapshot{
                        Dhcp=ethMode.SelectedIndex==0,Addresses=entries.Select(a=>a.Address).ToArray(),
                        Masks=entries.Select(a=>a.Mask).ToArray(),Gateways=gateway,GatewayCosts=costs
                    });
                    args=new[]{"eth-apply",adapter.Id.ToString("D"),new JavaScriptSerializer().Serialize(snapshot)};
                }catch(Exception ex){ethV5Status.Text=ex.Message;return;}
            }
            string confirmation=restore?"Bu adaptörün önceki IPv4 ayarı geri yüklensin mi?":"Bu adaptörün IPv4 ayarları uygulansın mı?";
            string warning=!restore&&ethMode.SelectedIndex==1&&adapter.Snapshot.Addresses.Length>1?
                "\nTekli mod, kayıtlı diğer IPv4 adreslerini kaldırır.":"";
            if(MessageBox.Show(this,confirmation+warning+"\nAğ bağlantısı kısa süreli kesilebilir.","PC Manager",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunEthernetChange(adapter,args,restore?"Önceki kayıtlı IPv4 ayarları geri yüklendi ve doğrulandı.":"IPv4 ayarları kalıcı olarak kaydedildi ve doğrulandı.");
        }
        async Task ApplyEthernetSpeed(){
            var adapter=SelectedEthernet;
            if(ethV5Busy||adapter==null||!(ethV5Speed.SelectedItem is SpeedSetting speed)||!ethV5SpeedApply.IsEnabled)return;
            if(MessageBox.Show(this,adapter.Name+" için «"+speed.Label+"» ayarı uygulansın mı?\nEtkin adaptör yeniden başlatılır; bağlantı kesilebilir.",
                "PC Manager",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunEthernetChange(adapter,new[]{"eth-speed",adapter.Id.ToString("D"),speed.Key},
                adapter.Enabled==true?"Sürücü hız ayarı uygulandı.":"Hız ayarı kaydedildi; adaptör etkinleştirildiğinde uygulanır.");
        }
        async Task RunEthernetChange(EthernetAdapter adapter,string[] args,string success){
            if(ethV5Busy)return;
            ethV5Busy=true;SetEthernetEnabled();ethV5Status.Text="Windows ayarları uyguluyor…";
            string msg;
            try {msg=await Elevated(args)?success:"İşlem tamamlanmadı. Yönetici izni veya Windows hata iletisini kontrol et.";}
            catch(Exception ex){msg="İşlem tamamlanmadı: "+ex.Message;}
            finally{ethV5Busy=false;}
            if(closing)return;
            await LoadEthernet(adapter.Id.ToString("D"));
            if(!closing)ethV5Status.Text=msg+(ethV5Status.Text.Length>0?"  "+ethV5Status.Text:"");
        }
    }
}
