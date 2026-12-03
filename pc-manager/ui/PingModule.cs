using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        readonly TextBox name=new TextBox(), address=new TextBox(), mac=new TextBox();
        readonly DataGrid devices=Table(new[]{"Cihaz|Name","IPv4|Address","Beklenen MAC|Mac","Ping|State","Gecikme|Latency","MAC doğrulama|Verification","Son ölçüm|LastCheck"});
        readonly TextBox pingFilter=new TextBox{MinWidth=210};
        readonly TextBlock pingTotal=new TextBlock(),pingOnline=new TextBlock(),pingNoReply=new TextBlock(),pingPending=new TextBlock();
        readonly TextBlock pingVisibility=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
        readonly TextBlock pingMsg=new TextBlock {TextWrapping=TextWrapping.Wrap};
        readonly TextBlock selectedDeviceCount=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
        readonly CheckBox watch=new CheckBox {Content="İşaretli cihazları sürekli izle"};
        readonly HashSet<Device> pingInProgress=new HashSet<Device>();
        readonly SemaphoreSlim pingSlots=new SemaphoreSlim(4);
        Button pingSelected,deviceRemove;
        bool monitorInProgress;
        UIElement BuildPing(){
            var panel=new DockPanel {Margin=new Thickness(14)};var head=new StackPanel();
            var counters=new System.Windows.Controls.Primitives.UniformGrid {Columns=4,Margin=new Thickness(0,0,0,10)};
            counters.Children.Add(PingCard("Kayıtlı",pingTotal,"PingAccent"));
            counters.Children.Add(PingCard("Yanıt var",pingOnline,"PingGood"));
            counters.Children.Add(PingCard("Yanıt yok",pingNoReply,"PingBad"));
            counters.Children.Add(PingCard("Sonuç yok",pingPending,"PingMuted"));
            head.Children.Add(counters);
            var fields=new WrapPanel();
            foreach(var pair in new[]{Tuple.Create("Cihaz adı",name,174.0),Tuple.Create("IPv4",address,145.0),Tuple.Create("MAC (isteğe bağlı)",mac,162.0)}){
                var x=new StackPanel {Width=pair.Item3,Margin=new Thickness(0,0,8,0)};
                Field(x,pair.Item1,pair.Item2);fields.Children.Add(x);
            }
            head.Children.Add(fields);var bp=Buttons();head.Children.Add(bp);
            Add(bp,"Ekle",(s,e)=>AddDevice());
            var all=Add(bp,"Hepsini seç",(s,e)=>SelectDeviceRows(true));
            all.ToolTip="Filtreye bakmadan tüm kayıtlı cihazları işaretler.";
            Add(bp,"Seçimi kaldır",(s,e)=>SelectDeviceRows(false));
            pingSelected=Add(bp,"İşaretlilere 4 ping",async(s,e)=>await CheckDevices(4));
            pingSelected.Tag="primary";
            deviceRemove=Add(bp,"İşaretlileri sil",(s,e)=>RemoveCheckedDevices());
            head.Children.Add(selectedDeviceCount);
            head.Children.Add(watch);
            var searchBar=new WrapPanel{Margin=new Thickness(0,6,0,4)};
            searchBar.Children.Add(new TextBlock{Text="Listede ara",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)});
            searchBar.Children.Add(pingFilter);searchBar.Children.Add(pingVisibility);
            System.Windows.Automation.AutomationProperties.SetName(pingFilter,"Cihaz adı, IPv4, MAC veya durum ile ara");
            pingFilter.ToolTip="Cihaz adı, IPv4, MAC veya durum";
            pingFilter.TextChanged+=(s,e)=>RefreshPingView();
            head.Children.Add(searchBar);
            head.Children.Add(Note("İşlem için satırdaki kutuyu işaretle. Ping yanıtı yoksa cihaz kesin olarak kapalı değildir. MAC yalnızca uygun yerel IPv4 bağlantısında doğrulanabilir."));
            head.Children.Add(pingMsg);DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);panel.Children.Add(devices);
            var template=new DataTemplate(typeof(Device));
            var checkbox=new FrameworkElementFactory(typeof(CheckBox));
            checkbox.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            checkbox.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            checkbox.SetValue(FrameworkElement.MarginProperty,new Thickness(0));
            checkbox.SetValue(System.Windows.Automation.AutomationProperties.NameProperty,"İşlem için cihazı işaretle");
            checkbox.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Binding("IsChecked"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
            template.VisualTree=checkbox;
            devices.Columns.Insert(0,new DataGridTemplateColumn{Header="Seç",CellTemplate=template,Width=43});
            devices.Columns[1].MinWidth=94;devices.Columns[2].MinWidth=89;devices.Columns[3].MinWidth=85;
            devices.Columns[4].MinWidth=76;devices.Columns[5].MinWidth=68;devices.Columns[6].MinWidth=102;
            devices.Columns[7].Width=82;
            var row=new Style(typeof(DataGridRow));
            foreach(string measured in new[]{"Yanıt yok","Yanıt var"}){
                var trigger=new DataTrigger {Binding=new Binding("State"),Value=measured};
                trigger.Setters.Add(new Setter(Control.FontWeightProperty,FontWeights.SemiBold));row.Triggers.Add(trigger);
            }
            devices.RowStyle=row;
            // Cell focus is still keyboard-accessible, but selecting a row does not
            // visually suggest that the device is marked for a ping operation.
            var cell=new Style(typeof(DataGridCell));
            var picked=new Trigger{Property=DataGridCell.IsSelectedProperty,Value=true};
            picked.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
            picked.Setters.Add(new Setter(Control.BorderBrushProperty,Brushes.Transparent));
            picked.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("PingInk")));
            cell.Triggers.Add(picked);devices.CellStyle=cell;
            var status=devices.Columns.OfType<DataGridTextColumn>().First(c=>c.Header.ToString()=="Ping");
            var stateStyle=new Style(typeof(TextBlock));
            foreach(var entry in new[]{Tuple.Create("Yanıt yok","PingBad"),Tuple.Create("Yanıt var","PingGood")}){
                var trigger=new DataTrigger{Binding=new Binding("State"),Value=entry.Item1};
                trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension(entry.Item2)));
                stateStyle.Triggers.Add(trigger);
            }
            status.ElementStyle=stateStyle;
            foreach(var d in cfg.Devices)d.PropertyChanged+=DeviceChanged;
            RefreshDevices();return panel;
        }
        static Border PingCard(string label,TextBlock value,string color){
            value.FontSize=23;value.FontWeight=FontWeights.SemiBold;
            value.SetResourceReference(TextBlock.ForegroundProperty,color);
            var caption=new TextBlock{Text=label,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=11};
            caption.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            var contents=new StackPanel();contents.Children.Add(caption);contents.Children.Add(value);
            var card=new Border{CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),
                Padding=new Thickness(10,7,8,6),Margin=new Thickness(0,0,6,0),Child=contents};
            card.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            card.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            return card;
        }
        bool PingSearchMatch(object value){
            var d=value as Device;
            var query=pingFilter.Text.Trim();
            return d!=null&&(query.Length==0||new[]{d.Name,d.Address,d.Mac,d.State}.Any(field=>
                field!=null&&field.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0));
        }
        void RefreshPingView(){
            if(devices.ItemsSource==null)return;
            devices.Items.Refresh();
            int total=cfg.Devices.Count,online=cfg.Devices.Count(d=>d.State=="Yanıt var"),no=cfg.Devices.Count(d=>d.State=="Yanıt yok");
            pingTotal.Text=total.ToString();pingOnline.Text=online.ToString();pingNoReply.Text=no.ToString();
            pingPending.Text=(total-online-no).ToString();
            pingVisibility.Text=devices.Items.Count+" / "+total+" cihaz";
            UpdateDeviceSelection();
        }
        void DeviceChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e){if(e.PropertyName=="IsChecked")UpdateDeviceSelection();}
        void UpdateDeviceSelection(){
            if(pingSelected==null)return;
            int n=cfg.Devices.Count(x=>x.IsChecked); int hidden=cfg.Devices.Count(x=>x.IsChecked&&!PingSearchMatch(x));
            selectedDeviceCount.Text=n+" cihaz işaretli"+(hidden>0?" · "+hidden+" filtre dışında (işlemlere dahil)":"");
            pingSelected.IsEnabled=n>0;deviceRemove.IsEnabled=n>0;
        }
        void SelectDeviceRows(bool check){foreach(var d in cfg.Devices)d.IsChecked=check;UpdateDeviceSelection();}
        void RemoveCheckedDevices(){
            var list=cfg.Devices.Where(d=>d.IsChecked).ToList();if(list.Count==0)return;
            if(MessageBox.Show(this,list.Count+" işaretli cihaz listeden silinsin mi?",Title,
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            foreach(var d in list){d.PropertyChanged-=DeviceChanged;cfg.Devices.Remove(d);}RefreshDevices();SaveConfig(pingMsg);
        }
        void AddDevice(){
            IPAddress ip;string raw=address.Text.Trim();var parts=raw.Split('.');
            if(parts.Length!=4||parts.Any(p=>p.Length==0||p.Any(c=>c<'0'||c>'9')||!byte.TryParse(p,out _))
                ||!IPAddress.TryParse(string.Join(".",parts.Select(p=>byte.Parse(p).ToString())),out ip)){
                pingMsg.Text="Geçerli bir IPv4 adresi girin.";return;
            }
            string addr=ip.ToString(),m=mac.Text.Trim().Replace(":","").Replace("-","").ToUpperInvariant();
            if(m.Length>0&&(m.Length!=12||m.Any(c=>!Uri.IsHexDigit(c)))){pingMsg.Text="Geçerli bir MAC adresi girin.";return;}
            if(cfg.Devices.Any(x=>x.Address==addr)){pingMsg.Text="Bu IPv4 listede var.";return;}
            var d=new Device{Name=string.IsNullOrWhiteSpace(name.Text)?addr:name.Text.Trim(),Address=addr,Mac=m,State="Ölçülmedi",IsChecked=true};
            d.PropertyChanged+=DeviceChanged;cfg.Devices.Add(d);RefreshDevices();pingMsg.Text="";SaveConfig(pingMsg);
        }
        void RefreshDevices(){
            var view=new ListCollectionView(cfg.Devices){Filter=PingSearchMatch};
            devices.ItemsSource=view;RefreshPingView();
        }
        async Task LoopPing(){
            if(monitorInProgress)return;
            monitorInProgress=true;
            try{await CheckDevices(1);}finally{monitorInProgress=false;}
        }
        async Task CheckDevices(int count){
            var active=cfg.Devices.Where(d=>d.IsChecked&&!pingInProgress.Contains(d)).ToList();
            if(count==4)pingMsg.Text=active.Count==0?"Ölçüme hazır işaretli cihaz yok.":active.Count+" cihaz ölçülüyor…";
            int ok=0,attempted=0,errors=0;
            var jobs=active.Select(async d=>{
                if(!pingInProgress.Add(d))return;
                await pingSlots.WaitAsync();
                try{
                    if(closing||!cfg.Devices.Contains(d)||count==1&&(watch.IsChecked!=true||!d.IsChecked))return;
                    var data=await PingPlatform.Check(d.Address,count,d.Mac);
                    d.State=data.Count==0?"Yanıt yok":"Yanıt var";
                    d.Latency=data.Count==0?"—":string.Join(", ",data.Rtt)+" ms";
                    d.Verification=data.Mac;ok+=data.Count;attempted+=count;
                }catch(Exception){d.State="Ölçülemedi";d.Latency="—";d.Verification="—";errors++;}
                finally{pingSlots.Release();pingInProgress.Remove(d);
                    if(!closing&&cfg.Devices.Contains(d)&&d.State!="Ölçülmedi"){
                        d.LastCheck=DateTime.Now.ToString("HH:mm:ss",System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
                        RefreshPingView();
                    }
                }
            }).ToList();
            await Task.WhenAll(jobs);
            if(count==4&&active.Count>0&&!closing)pingMsg.Text=ok+"/"+attempted+" yanıt"+(errors>0?" · "+errors+" cihaz ölçülemedi.":".");
        }
    }
    sealed class PingCheck {
        public List<long> Rtt=new List<long>(); public string Mac="—"; public int Count=>Rtt.Count;
    }
    static class PingPlatform {
        [DllImport("iphlpapi.dll",ExactSpelling=true)] static extern uint GetBestRoute(uint dest,uint source,[Out] uint[] row);
        [DllImport("iphlpapi.dll",ExactSpelling=true)] static extern uint SendARP(uint dest,uint source,[Out] byte[] mac,ref uint length);
        public static async Task<PingCheck> Check(string target,int count,string mac){
            var ip=IPAddress.Parse(target);var result=new PingCheck();
            using(var p=new Ping()){
                for(int i=0;i<count;i++){
                    var reply=await p.SendPingAsync(ip,900).ConfigureAwait(false);
                    if(reply.Status==IPStatus.Success)result.Rtt.Add(reply.RoundtripTime);
                }
            }
            if(!string.IsNullOrEmpty(mac))
                result.Mac=result.Count==0?"Doğrulanamadı (ping yanıtı yok)":await Task.Run(()=>ReadMac(ip,mac)).ConfigureAwait(false);
            return result;
        }
        static string ReadMac(IPAddress ip,string wanted){
            var address=BitConverter.ToUInt32(ip.GetAddressBytes(),0);var route=new uint[14];var got=new byte[8];uint len=6;
            if(GetBestRoute(address,0,route)!=0||(route[3]!=0&&route[3]!=address)||SendARP(address,0,got,ref len)!=0||len!=6)
                return "Doğrulanamadı (yerel ağ dışında veya ARP yok)";
            string x=BitConverter.ToString(got,0,6).Replace("-","");
            return string.Equals(x,wanted,StringComparison.OrdinalIgnoreCase)?"Eşleşti":"Farklı: "+x;
        }
    }
}
