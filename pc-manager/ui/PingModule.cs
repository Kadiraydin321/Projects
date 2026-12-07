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
        readonly DataGrid devices=Table(new[]{"Cihaz|Name","IPv4|Address","Beklenen MAC|ExpectedMacDisplay","Ping|State","Gecikme|Latency","Ağdaki MAC|ObservedMacDisplay","Son ölçüm|LastCheck"});
        readonly TextBox pingFilter=new TextBox{MinWidth=210};
        readonly TextBlock pingTotal=new TextBlock(),pingOnline=new TextBlock(),pingNoReply=new TextBlock(),pingPending=new TextBlock();
        readonly TextBlock pingVisibility=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
        readonly InlineNotice pingMsg=new InlineNotice(), deviceAddNotice=new InlineNotice(),
            deviceNameNotice=new InlineNotice(), deviceIpNotice=new InlineNotice(), deviceMacNotice=new InlineNotice();
        readonly TextBlock selectedDeviceCount=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
        readonly TextBlock pingRunLabel=new TextBlock{VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        readonly DevicePingRun<Device> pingRun=new DevicePingRun<Device>();
        ListCollectionView pingDeviceView;
        readonly HashSet<Device> pingInProgress=new HashSet<Device>();
        readonly SemaphoreSlim pingSlots=new SemaphoreSlim(4);
        Button pingSelected,deviceRemove,pingToggle;
        readonly DeviceManualPing<Device> manualPing=new DeviceManualPing<Device>();
        int pingAutoWorkers;
        bool pingFilterDirty,selectingDeviceRows;
        readonly System.Windows.Threading.DispatcherTimer pingUiTimer=new System.Windows.Threading.DispatcherTimer(
            System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(125)};
        UIElement BuildPing(){
            var panel=new DockPanel {Margin=new Thickness(14)};var head=new StackPanel();
            var counters=new System.Windows.Controls.Primitives.UniformGrid {Columns=4,Margin=new Thickness(0,0,0,10)};
            counters.Children.Add(PingCard("Kayıtlı",pingTotal,"PingAccent"));
            counters.Children.Add(PingCard("Yanıt var",pingOnline,"PingGood"));
            counters.Children.Add(PingCard("Yanıt yok",pingNoReply,"PingBad"));
            counters.Children.Add(PingCard("Sonuç yok",pingPending,"PingMuted"));
            head.Children.Add(counters);
            deviceComposerForm=BuildDeviceComposer();
            var toolbar=new DockPanel{Margin=new Thickness(0,2,0,10)};
            var addDevice=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            var openComposer=Add(addDevice,"+ Cihaz ekle",(s,e)=>ShowDeviceComposer());
            openComposer.Tag="primary";openComposer.Margin=new Thickness(0,0,12,0);
            DockPanel.SetDock(addDevice,Dock.Left);toolbar.Children.Add(addDevice);
            var monitor=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            pingToggle=Add(monitor,"Ping’i başlat",(s,e)=>ToggleDevicePing());
            pingToggle.Margin=new Thickness(0,0,7,0);
            monitor.Children.Add(pingRunLabel);toolbar.Children.Add(monitor);
            head.Children.Add(toolbar);

            var secondary=new Expander{Header="Paketler ve güvenlik duvarı",Margin=new Thickness(0,0,0,9)};
            var secondaryBody=new StackPanel{Margin=new Thickness(10,0,0,0)};
            secondaryBody.Children.Add(BuildDevicePackagePanel());
            secondaryBody.Children.Add(BuildDeviceFirewallPanel());secondary.Content=secondaryBody;
            head.Children.Add(secondary);

            var searchBar=new DockPanel{Margin=new Thickness(0,0,0,4)};
            var count=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            count.Children.Add(pingVisibility);DockPanel.SetDock(count,Dock.Right);searchBar.Children.Add(count);
            var searchBox=new DockPanel();
            var searchLabel=new TextBlock{Text="Cihaz ara",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)};
            DockPanel.SetDock(searchLabel,Dock.Left);searchBox.Children.Add(searchLabel);searchBox.Children.Add(pingFilter);
            searchBar.Children.Add(searchBox);
            System.Windows.Automation.AutomationProperties.SetName(pingFilter,"Cihaz adı, IPv4, MAC veya durum ile ara");
            pingFilter.ToolTip="Cihaz adı, IPv4, MAC veya durum";
            pingFilter.MinWidth=110;pingFilter.TextChanged+=(s,e)=>RefreshPingView();
            head.Children.Add(SectionTitle("Kayıtlı cihazlar"));
            head.Children.Add(searchBar);

            var selection=new WrapPanel{Margin=new Thickness(0,4,0,3)};
            var all=Add(selection,"Hepsini seç",(s,e)=>SelectDeviceRows(true));
            all.ToolTip="Arama filtresine bakmadan tüm kayıtlı cihazları işaretler.";
            Add(selection,"Seçimi kaldır",(s,e)=>SelectDeviceRows(false));
            pingSelected=Add(selection,"İşaretlilere 4 ping",async(s,e)=>await PingCheckedDevices());
            pingSelected.ToolTip="Sürekli izleme kapalıyken de tek seferde 4 ping gönderir.";
            deviceRemove=Add(selection,"İşaretlileri sil",(s,e)=>RemoveCheckedDevices());
            selectedDeviceCount.Margin=new Thickness(2,0,0,6);
            selectedDeviceCount.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            head.Children.Add(selection);head.Children.Add(selectedDeviceCount);head.Children.Add(pingMsg);
            pingRun.SetRunning(!cfg.PingPaused);
            UpdatePingRunControls();
            var form=new ScrollViewer{Content=head,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=450};
            panel.SizeChanged+=(s,e)=>form.MaxHeight=Math.Max(136,panel.ActualHeight-145);
            DockPanel.SetDock(form,Dock.Top);panel.Children.Add(form);panel.Children.Add(devices);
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
            devices.Columns[1].MinWidth=94;devices.Columns[2].MinWidth=89;devices.Columns[3].MinWidth=122;
            devices.Columns[4].MinWidth=76;devices.Columns[5].MinWidth=68;devices.Columns[6].MinWidth=167;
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
            pingUiTimer.Tick+=(s,e)=>{
                pingUiTimer.Stop();
                if(!closing)RefreshPingView(pingFilterDirty,false);
            };
            Closed+=(s,e)=>pingUiTimer.Stop();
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
            return d!=null&&DeviceSearch.Matches(pingFilter.Text,d.Name,d.Address,d.Mac,d.ExpectedMacDisplay,d.ObservedMac,d.ObservedMacDisplay,d.State);
        }
        void RefreshPingView(bool filter=true,bool configuration=true){
            if(pingDeviceView==null)return;
            pingUiTimer.Stop();pingFilterDirty=false;
            if(filter)pingDeviceView.Refresh();
            int total=cfg.Devices.Count,online=0,no=0;
            foreach(var device in cfg.Devices){
                if(device.State=="Yanıt var")online++;
                else if(device.State=="Yanıt yok")no++;
            }
            pingTotal.Text=total.ToString();pingOnline.Text=online.ToString();pingNoReply.Text=no.ToString();
            pingPending.Text=(total-online-no).ToString();
            pingVisibility.Text=pingDeviceView.Count+" / "+total+" cihaz";
            if(configuration)RefreshDeviceFirewallControls();
            UpdateDeviceSelection();
        }
        void QueuePingView(bool filterChanged){
            pingFilterDirty|=filterChanged;
            if(!pingUiTimer.IsEnabled)pingUiTimer.Start();
        }
        void DeviceChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e){
            if(!selectingDeviceRows&&e.PropertyName==nameof(Device.IsChecked))UpdateDeviceSelection();
        }
        void UpdateDeviceSelection(){
            if(pingSelected==null)return;
            int n=0,hidden=0;
            foreach(var row in cfg.Devices){
                if(!row.IsChecked)continue;
                n++;if(!PingSearchMatch(row))hidden++;
            }
            selectedDeviceCount.Text=n+" cihaz işaretli"+(hidden>0?" · "+hidden+" filtre dışında (işlemlere dahil)":"");
            pingSelected.IsEnabled=n>0&&!manualPing.Active;deviceRemove.IsEnabled=n>0;
        }
        void SelectDeviceRows(bool check){
            selectingDeviceRows=true;
            try{foreach(var d in cfg.Devices)d.IsChecked=check;}
            finally{selectingDeviceRows=false;}
            UpdateDeviceSelection();
        }
        void RemoveCheckedDevices(){
            var list=cfg.Devices.Where(d=>d.IsChecked).ToList();if(list.Count==0)return;
            if(MessageBox.Show(this,list.Count+" işaretli cihaz listeden silinsin mi?",Title,
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            foreach(var d in list){d.PropertyChanged-=DeviceChanged;cfg.Devices.Remove(d);}RefreshDevices();
            pingMsg.Success(list.Count+" cihaz silindi.");SaveConfig(pingMsg);
        }
        void AddDevice(){
            deviceAddNotice.Text=deviceNameNotice.Text=deviceIpNotice.Text=deviceMacNotice.Text="";
            string raw=address.Text;
            if(CurrentDeviceTemplate!=null&&!TryTemplateAddress(out raw)){
                ShowMissingTemplateOctet();return;
            }
            if(!DevicePackage.TryAddress(raw,out _)){deviceIpNotice.FieldError(address,"Geçerli bir IPv4 adresi yaz. Örnek: 192.168.1.25.");return;}
            if(!DevicePackage.TryDevice(name.Text,raw,"",out _,out string nameError)){
                deviceNameNotice.FieldError(name,nameError);return;
            }
            if(!DevicePackage.TryDevice(name.Text,raw,mac.Text,out var d,out string error)){
                deviceMacNotice.FieldError(mac,error);return;
            }
            if(cfg.Devices.Count>=DevicePackage.MaxDevices){deviceAddNotice.Warn("En fazla "+DevicePackage.MaxDevices+" cihaz eklenebilir.");return;}
            if(cfg.Devices.Any(x=>DevicePackage.TryAddress(x.Address,out var prior)&&prior==d.Address)){
                deviceIpNotice.Error("Bu IPv4 zaten listede.");
                if(!address.IsReadOnly)address.Focus();
                deviceIpNotice.BringIntoView();return;
            }
            // Manual adds keep the existing checkbox behavior; imports never check rows.
            d.IsChecked=true;d.PropertyChanged+=DeviceChanged;cfg.Devices.Add(d);RefreshDevices();
            name.Clear();mac.Clear();
            if(CurrentDeviceTemplate==null)address.Clear();else foreach(var box in templateCells.Values)box.Clear();
            deviceAddNotice.Success(d.Name+" listeye eklendi.");SaveConfig(deviceAddNotice);name.Focus();
            QueueNewPingDevices(new[]{d});
        }
        void RefreshDevices(){
            if(pingDeviceView==null){
                pingDeviceView=new ListCollectionView(cfg.Devices){Filter=PingSearchMatch};
                devices.ItemsSource=pingDeviceView;
            }
            RefreshPingView();
        }
        void UpdatePingRunControls(){
            pingToggle.Content=pingRun.Running?"Ping’i durdur":"Ping’i başlat";
            pingToggle.Tag=pingRun.Running?null:"primary";
            pingRunLabel.Text=pingRun.Running?"Sürekli izleme açık":"Sürekli izleme kapalı";
            pingRunLabel.SetResourceReference(TextBlock.ForegroundProperty,pingRun.Running?"PingGood":"PingMuted");
            UpdateDeviceSelection();
        }
        void ToggleDevicePing(){
            bool running=!pingRun.Running;
            pingRun.SetRunning(running);cfg.PingPaused=!running;
            UpdatePingRunControls();if(!manualPing.Active)pingMsg.Text="";
            SaveConfig(pingMsg);
            if(running){
                pingRun.Queue(cfg.Devices);
                PumpAutoPing();
            }
        }
        bool CanProbe(int generation)=>!closing&&pingRun.Allows(generation);
        void QueueNewPingDevices(IEnumerable<Device> added){
            if(closing||!pingRun.Running)return;
            pingRun.Queue(added,true);
            PumpAutoPing();
        }
        Task LoopPing(){
            if(closing||!pingRun.Running)return Task.CompletedTask;
            if(pingRun.Pending==0&&pingAutoWorkers==0)
                pingRun.Queue(cfg.Devices.Where(d=>!pingInProgress.Contains(d)));
            PumpAutoPing();
            return Task.CompletedTask;
        }
        void PumpAutoPing(){
            if(closing||!pingRun.Running)return;
            while(pingAutoWorkers<4&&pingRun.Pending>0){
                pingAutoWorkers++;
                _=AutoPingWorker(pingRun.Generation);
            }
        }
        async Task AutoPingWorker(int generation){
            try{
                while(CanProbe(generation)&&pingRun.TryTake(generation,out var d)){
                    await ProbeDevice(d,1,()=>CanProbe(generation)&&!manualPing.Allows(d));
                    if(CanProbe(generation))await Task.Delay(150);
                }
            }finally{
                pingAutoWorkers--;
                if(!closing&&pingRun.Running)PumpAutoPing();
            }
        }
        async Task PingCheckedDevices(){
            if(closing||manualPing.Active)return;
            var selected=new Queue<Device>(manualPing.Begin(cfg.Devices.Where(d=>d.IsChecked)));
            int total=selected.Count;
            if(total==0){pingMsg.Warn("Ping göndermek için en az bir cihazı işaretle.");return;}
            int ok=0,sent=0,errors=0;
            UpdateDeviceSelection();pingMsg.Text=total+" cihaz için tek seferlik 4 ping gönderiliyor…";
            Func<Task> worker=async()=>{
                while(!closing&&selected.Count>0){
                    var device=selected.Dequeue();
                    // If an automatic packet was already in flight, finish waiting
                    // before starting the four manual probes on this same device.
                    while(!closing&&cfg.Devices.Contains(device)&&pingInProgress.Contains(device))
                        await Task.Delay(50);
                    if(closing)return;
                    var result=await ProbeDevice(device,4,()=>!closing&&manualPing.Allows(device));
                    if(result==null)continue;
                    ok+=result.Count;sent+=result.Attempted;
                    if(result.Failed)errors++;
                }
            };
            try{await Task.WhenAll(Enumerable.Range(0,Math.Min(4,total)).Select(_=>worker()));}
            finally{
                manualPing.End();UpdateDeviceSelection();
                if(!closing){
                    string result="Tek seferlik ping: "+ok+"/"+sent+" yanıt";
                    if(errors>0)pingMsg.Warn(result+" · "+errors+" cihaz ölçülemedi.");
                    else if(sent==0)pingMsg.Warn("Ölçülecek cihaz kalmadı.");
                    else pingMsg.Text=result+".";
                }
            }
        }
        async Task<PingCheck> ProbeDevice(Device d,int count,Func<bool> allow){
            bool Ready()=>allow()&&cfg.Devices.Contains(d);
            if(!Ready()||!pingInProgress.Add(d))return null;
            bool slot=false;
            PingCheck data=null;
            string oldState=null;
            bool wasVisible=false;
            try{
                await pingSlots.WaitAsync();slot=true;
                if(!Ready())return null;
                data=await PingPlatform.Check(d.Address,count,Ready);
                if(data==null||!Ready())return null;
                oldState=d.State;wasVisible=PingSearchMatch(d);
                d.State=data.Count>0?"Yanıt var":data.Failed?"Ölçülemedi":"Yanıt yok";
                d.Latency=data.Count==0?"—":string.Join(", ",data.Rtt)+" ms";
                d.ObservedMac=data.Mac;
            }catch(Exception){
                if(!Ready())return null;
                data=new PingCheck{Failed=true};oldState=d.State;wasVisible=PingSearchMatch(d);
                d.State="Ölçülemedi";d.Latency="—";d.ObservedMac=null;
            }finally{
                pingInProgress.Remove(d);
                if(slot)pingSlots.Release();
            }
            if(Ready()){
                d.LastCheck=DateTime.Now.ToString("HH:mm:ss",System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
                bool filterChanged=wasVisible!=PingSearchMatch(d);
                if(oldState!=d.State||filterChanged)QueuePingView(filterChanged);
            }
            return data;
        }
    }
    sealed class PingCheck {
        public List<long> Rtt=new List<long>(); public string Mac; public int Count=>Rtt.Count;
        public int Attempted; public bool Failed;
    }
    static class PingPlatform {
        [DllImport("iphlpapi.dll",ExactSpelling=true)] static extern uint GetBestRoute(uint dest,uint source,[Out] uint[] row);
        [DllImport("iphlpapi.dll",ExactSpelling=true)] static extern uint SendARP(uint dest,uint source,[Out] byte[] mac,ref uint length);
        public static async Task<PingCheck> Check(string target,int count,Func<bool> allow){
            var ip=IPAddress.Parse(target);var result=new PingCheck();
            using(var p=new Ping()){
                for(int i=0;i<count;i++){
                    // This continuation returns to the dispatcher; a Stop click invalidates
                    // permission before the next request. An already-sent packet cannot be recalled.
                    if(!allow())return null;
                    PingReply reply;
                    try{reply=await p.SendPingAsync(ip,900);}
                    catch(PingException){result.Failed=true;break;}
                    if(!allow())return null;
                    result.Attempted++;
                    if(reply.Status==IPStatus.Success)result.Rtt.Add(reply.RoundtripTime);
                }
            }
            if(!allow())return null;
            // Resolve only the device's own on-link IPv4, even when ICMP is
            // filtered. Never present a router's next-hop MAC as the device.
            result.Mac=await Task.Run(()=>ReadMac(ip));
            return allow()?result:null;
        }
        static string ReadMac(IPAddress ip){
            var bytes=ip.GetAddressBytes();
            if(bytes.Length!=4||IPAddress.IsLoopback(ip)||bytes[0]==0||bytes[0]>=224)return null;
            try{
                var dest=BitConverter.ToUInt32(bytes,0);
                var route=new uint[14];
                if(GetBestRoute(dest,0,route)!=0||!DeviceMac.CanResolve(ip,route[5],route[4]))return null;
                var got=new byte[8];uint length=(uint)got.Length;
                return SendARP(dest,0,got,ref length)==0?DeviceMac.ReadBytes(got,length):null;
            }catch(SystemException){return null;}
        }
    }
}
