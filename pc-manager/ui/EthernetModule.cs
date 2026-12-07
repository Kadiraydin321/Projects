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
        readonly InlineNotice ethAdapterNotice=new InlineNotice(), ethIpNotice=new InlineNotice(),
            ethMaskNotice=new InlineNotice(), ethRowsNotice=new InlineNotice(), ethGatewayNotice=new InlineNotice(),
            ethApplyNotice=new InlineNotice(), ethSpeedNotice=new InlineNotice();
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
            outer.Children.Add(SectionTitle("Adaptör ve bağlantı durumu",true));
            Field(outer,"Ethernet adaptörü",ethV5Adapters);outer.Children.Add(ethV5AdapterInfo);
            outer.Children.Add(ethSavedInfo);outer.Children.Add(ethActiveInfo);outer.Children.Add(ethAdapterNotice);
            outer.Children.Add(BuildAdapterFirewallPanel());
            outer.Children.Add(SectionTitle("IP yapılandırması"));
            ethMode.ItemsSource=new[]{"DHCP (otomatik)","Manuel (tekli IPv4)","Manuel (çoklu IPv4)"};
            AutomationProperties.SetName(ethMode,"IPv4 yapılandırma modu");
            Field(outer,"IPv4 ayar modu",ethMode);
            Field(ethSinglePanel,"IPv4 adresi",ethOneIp);
            ethSinglePanel.Children.Add(ethIpNotice);
            Field(ethSinglePanel,"Alt ağ maskesi",ethOneMask);
            ethSinglePanel.Children.Add(ethMaskNotice);
            ethIpNotice.ClearOnEdit(ethOneIp);ethMaskNotice.ClearOnEdit(ethOneMask);
            ethGatewayNotice.ClearOnEdit(ethV5Gateways);
            outer.Children.Add(ethSinglePanel);
            outer.Children.Add(ethManyPanel);
            ethManyPanel.Children.Add(new TextBlock{Text="IPv4 adresleri",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,11,0,6)});
            var update=new Binding("Address"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};
            var subnetUpdate=new Binding("Mask"){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};
            ethV5AddressGrid.Columns.Add(new DataGridTextColumn{Header="IPv4 adresi",Width=new DataGridLength(1,DataGridLengthUnitType.Star),Binding=update});
            ethV5AddressGrid.Columns.Add(new DataGridTextColumn{Header="Alt ağ maskesi",Width=new DataGridLength(1,DataGridLengthUnitType.Star),Binding=subnetUpdate});
            ethV5AddressGrid.ItemsSource=ethV5Addresses;
            AutomationProperties.SetName(ethV5AddressGrid,"Ethernet IPv4 adresleri");
            ethManyPanel.Children.Add(ethV5AddressGrid);ethManyPanel.Children.Add(ethRowsNotice);
            ethV5AddressGrid.CellEditEnding+=(_,e)=>ethRowsNotice.Text="";
            var add=Buttons();ethManyPanel.Children.Add(add);
            ethV5Add=Add(add,"IPv4 ekle",(_,e)=>{
                if(ethV5Addresses.Count>=64){ethRowsNotice.Warn("En fazla 64 IPv4 adresi eklenebilir.");return;}
                ethRowsNotice.Text="";
                var row=new EthernetAddress();
                ethV5Addresses.Add(row);ethV5AddressGrid.SelectedItem=row;
                ethV5AddressGrid.CurrentCell=new DataGridCellInfo(row,ethV5AddressGrid.Columns[0]);
                ethV5AddressGrid.ScrollIntoView(row);ethV5AddressGrid.Focus();ethV5AddressGrid.BeginEdit();
            });
            ethV5Remove=Add(add,"Seçili IPv4’ü kaldır",(_,e)=>{
                if(ethV5AddressGrid.SelectedItem is EthernetAddress row){ethV5AddressGrid.CancelEdit();ethV5Addresses.Remove(row);ethRowsNotice.Text="";}
            });
            ethManyPanel.Children.Add(Note("Yeni satırlara 255.255.255.0 maskesi verilir; istersen değiştirebilirsin."));
            Field(ethGatewayPanel,"Varsayılan ağ geçidi (isteğe bağlı)",ethV5Gateways);
            ethGatewayPanel.Children.Add(ethGatewayNotice);outer.Children.Add(ethGatewayPanel);
            var apply=Buttons();outer.Children.Add(apply);
            ethV5Apply=Add(apply,"Uygula",async(_,e)=>await ApplyEthernetIpv4(false));
            ethV5Restore=Add(apply,"Önceki IPv4 ayarını geri yükle",async(_,e)=>await ApplyEthernetIpv4(true));
            ethV5Refresh=Add(apply,"Yenile",async(_,e)=>await LoadEthernet(SelectedEthernet?.Id.ToString("D")));
            outer.Children.Add(ethApplyNotice);

            outer.Children.Add(SectionTitle("Bağlantı hızı"));
            Field(outer,"Hız ve dupleks",ethV5Speed);
            outer.Children.Add(ethV5SpeedInfo);
            var speeds=Buttons();outer.Children.Add(speeds);
            ethV5SpeedApply=Add(speeds,"Hız ayarını uygula",async(_,e)=>await ApplyEthernetSpeed());
            outer.Children.Add(ethSpeedNotice);

            ethV5Adapters.SelectionChanged+=(_,e)=>{adapterFirewallStatus.Text="";PopulateEthernetFields();};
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
                ethIpNotice.Text=ethMaskNotice.Text=ethRowsNotice.Text=ethGatewayNotice.Text="";
                SetEthernetEnabled();
            };
            ethV5Speed.SelectionChanged+=(_,e)=>{ethSpeedNotice.Text="";SetEthernetEnabled();};
            SetEthernetEnabled();
            return new ScrollViewer{Content=outer,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        void SetEthernetEnabled(){
            var adapter=SelectedEthernet;
            bool busy=ethV5Busy||adapterFirewallBusy;
            bool configure=!busy&&adapter?.Configurable==true;
            bool single=ethMode.SelectedIndex==1,multiple=ethMode.SelectedIndex==2;
            ethSinglePanel.Visibility=single?Visibility.Visible:Visibility.Collapsed;
            ethManyPanel.Visibility=multiple?Visibility.Visible:Visibility.Collapsed;
            ethGatewayPanel.Visibility=single||multiple?Visibility.Visible:Visibility.Collapsed;
            ethV5Adapters.IsEnabled=!busy;
            ethV5Refresh.IsEnabled=!busy;
            ethMode.IsEnabled=configure;
            ethSinglePanel.IsEnabled=configure;
            ethV5AddressGrid.IsReadOnly=!configure;ethV5AddressGrid.IsEnabled=configure;
            ethV5Gateways.IsEnabled=configure;ethV5Add.IsEnabled=configure;
            ethV5Remove.IsEnabled=configure&&ethV5AddressGrid.SelectedItem!=null;
            ethV5Apply.IsEnabled=configure;ethV5Restore.IsEnabled=configure&&adapter.BackupAvailable;
            ethV5Speed.IsEnabled=!busy&&adapter?.HasWmi==true&&adapter.Enabled.HasValue&&adapter.Speeds.Count>0;
            var speed=ethV5Speed.SelectedItem as SpeedSetting;
            ethV5SpeedApply.IsEnabled=ethV5Speed.IsEnabled&&speed!=null&&speed.Key!=adapter.CurrentSpeedKey;
            RefreshAdapterFirewall();
        }
        void PopulateEthernetFields(){
            var adapter=SelectedEthernet;
            ethRowsNotice.Text=ethApplyNotice.Text=ethSpeedNotice.Text="";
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
            ethV5Busy=true;SetEthernetEnabled();ethAdapterNotice.Text="Ethernet adaptörleri okunuyor…";
            try{
                var list=await Task.Run(EthernetPlatform.ListAdapters);
                if(closing)return;
                ethV5Adapters.ItemsSource=list;
                var selected=list.FirstOrDefault(a=>string.Equals(id,a.Id.ToString("D"),StringComparison.OrdinalIgnoreCase))??list.FirstOrDefault();
                if(selected!=null)ethV5Adapters.SelectedItem=selected; // SelectionChanged populates the form once.
                else PopulateEthernetFields();
                if(list.Count==0)ethAdapterNotice.Warn("Ethernet adaptörü bulunamadı. Windows Aygıt Yöneticisi’nde sürücüyü kontrol et.");
                else ethAdapterNotice.Text="";
            }catch(Exception ex){if(!closing)ethAdapterNotice.Error("Adaptörler okunamadı: "+ex.Message);}
            finally{ethV5Busy=false;SetEthernetEnabled();}
        }
        async Task ApplyEthernetIpv4(bool restore){
            var adapter=SelectedEthernet;if(ethV5Busy||adapter?.Configurable!=true)return;
            ethIpNotice.Text=ethMaskNotice.Text=ethRowsNotice.Text=ethGatewayNotice.Text=ethApplyNotice.Text="";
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
                    if(ethMode.SelectedIndex!=0&&!CheckEthernetFields(entries,gateway))return;
                    var costs=gateway.Select(g=>{
                        var i=Array.IndexOf(adapter.Snapshot.Gateways,g);
                        return i>=0&&i<adapter.Snapshot.GatewayCosts.Length?adapter.Snapshot.GatewayCosts[i]:(ushort)1;
                    }).ToArray();
                    var snapshot=EthernetPlatform.Validate(new EthernetSnapshot{
                        Dhcp=ethMode.SelectedIndex==0,Addresses=entries.Select(a=>a.Address).ToArray(),
                        Masks=entries.Select(a=>a.Mask).ToArray(),Gateways=gateway,GatewayCosts=costs
                    });
                    args=new[]{"eth-apply",adapter.Id.ToString("D"),new JavaScriptSerializer().Serialize(snapshot)};
                }catch(Exception ex){ethApplyNotice.Error(ex.Message);return;}
            }
            string confirmation=restore?"Bu adaptörün önceki IPv4 ayarı geri yüklensin mi?":"Bu adaptörün IPv4 ayarları uygulansın mı?";
            string warning=!restore&&ethMode.SelectedIndex==1&&adapter.Snapshot.Addresses.Length>1?
                "\nTekli mod, kayıtlı diğer IPv4 adreslerini kaldırır.":"";
            if(MessageBox.Show(this,confirmation+warning+"\nAğ bağlantısı kısa süreli kesilebilir.","PC Manager",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunEthernetChange(adapter,args,ethApplyNotice,restore?"Önceki kayıtlı IPv4 ayarları geri yüklendi ve doğrulandı.":"IPv4 ayarları kalıcı olarak kaydedildi ve doğrulandı.");
        }
        async Task ApplyEthernetSpeed(){
            var adapter=SelectedEthernet;
            if(ethV5Busy||adapter==null||!(ethV5Speed.SelectedItem is SpeedSetting speed)||!ethV5SpeedApply.IsEnabled)return;
            if(MessageBox.Show(this,adapter.Name+" için «"+speed.Label+"» ayarı uygulansın mı?\nEtkin adaptör yeniden başlatılır; bağlantı kesilebilir.",
                "PC Manager",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await RunEthernetChange(adapter,new[]{"eth-speed",adapter.Id.ToString("D"),speed.Key},ethSpeedNotice,
                adapter.Enabled==true?"Sürücü hız ayarı uygulandı.":"Hız ayarı kaydedildi; adaptör etkinleştirildiğinde uygulanır.");
        }
        bool CheckEthernetFields(EthernetAddress[] rows,string[] gateways){
            bool single=ethMode.SelectedIndex==1;
            if(rows.Length==0||rows.Length>64){ethRowsNotice.Warn("Tabloya 1–64 IPv4 adresi ekle.");return false;}
            var seen=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach(var row in rows){
                string host;
                try{host=EthernetPlatform.CanonicalAddress(row.Address);}
                catch(FormatException){
                    if(single)ethIpNotice.FieldError(ethOneIp,"Geçerli bir IPv4 adresi yaz. Örnek: 192.168.1.25.");
                    else EthernetRowError(row,0,"Bu satırdaki IPv4 adresi geçersiz. Örnek: 192.168.1.25.");
                    return false;
                }
                if(!seen.Add(host)){EthernetRowError(row,0,host+" zaten tabloda var.");return false;}
                try{if(!string.IsNullOrWhiteSpace(row.Mask))EthernetPlatform.CanonicalAddress(row.Mask,true);}
                catch(FormatException){
                    if(single)ethMaskNotice.FieldError(ethOneMask,"Geçerli bir alt ağ maskesi yaz. Örnek: 255.255.255.0.");
                    else EthernetRowError(row,1,host+" satırındaki alt ağ maskesi geçersiz. Örnek: 255.255.255.0.");
                    return false;
                }
            }
            try{
                if(gateways.Length>5||gateways.Select(g=>EthernetPlatform.CanonicalAddress(g)).Distinct().Count()!=gateways.Length)
                    throw new FormatException();
            }catch(FormatException){
                ethGatewayNotice.FieldError(ethV5Gateways,"En fazla beş farklı ve geçerli IPv4 ağ geçidi yaz. Birden fazlaysa virgülle ayır.");return false;
            }
            return true;
        }
        void EthernetRowError(EthernetAddress row,int column,string message){
            ethRowsNotice.Error(message);
            ethV5AddressGrid.SelectedItem=row;
            ethV5AddressGrid.CurrentCell=new DataGridCellInfo(row,ethV5AddressGrid.Columns[column]);
            ethV5AddressGrid.ScrollIntoView(row,ethV5AddressGrid.Columns[column]);
            ethV5AddressGrid.Focus();ethRowsNotice.BringIntoView();
        }
        async Task RunEthernetChange(EthernetAdapter adapter,string[] args,InlineNotice notice,string success){
            if(ethV5Busy)return;
            ethV5Busy=true;SetEthernetEnabled();notice.Text="Windows ayarları uyguluyor…";
            string msg=success;bool ok=false,cancelled=false;
            try {ok=await Elevated(args);if(!ok)msg="Windows işlemi tamamlamadı. Yönetici iznini kontrol et.";}
            catch(OperationCanceledException){msg="Windows yönetici onayı iptal edildi.";cancelled=true;}
            catch(Exception ex){msg="İşlem tamamlanmadı: "+ex.Message;}
            finally{ethV5Busy=false;}
            if(closing)return;
            // Reload only after a real attempt: cancelling UAC must not discard typed values.
            if(!cancelled)await LoadEthernet(adapter.Id.ToString("D"));
            else SetEthernetEnabled();
            if(!closing){
                if(ok)notice.Success(msg);
                else if(cancelled)notice.Text=msg;
                else notice.Error(msg);
                notice.BringIntoView();
            }
        }
    }
}
