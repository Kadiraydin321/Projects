using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCManager {
    public sealed class Device {
        public string Name {get;set;}
        public string Address {get;set;}
        public string Mac {get;set;}
        public string State {get;set;}
        public string Latency {get;set;}
        public string Verification {get;set;}
        public override string ToString() {return Name;}
    }
    public sealed class Config {
        public int Theme {get;set;}
        public List<Device> Devices {get;set;} = new List<Device>();
    }
    sealed class Ethernet {
        public string[] Data;
        public override string ToString() {return Data[1];}
    }
    public sealed class Port {
        public string Hub {get;set;}
        public string Number {get;set;}
        public string State {get;set;}
        public string Id {get;set;}
        public string Product {get;set;}
        public bool Reset {get;set;}
        public string Path {get;set;}
        public string Key => Path+"|"+Number;
    }
    sealed class Model {
        public string Id, Type;
        public override string ToString() {return Id+"  ·  "+Type;}
    }
    sealed partial class Screen : Window {
        readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
        readonly JavaScriptSerializer serializer=new JavaScriptSerializer();
        Config cfg;
        readonly ComboBox adapters=new ComboBox { MinWidth=290 };
        readonly TextBox ip=new TextBox(), subnet=new TextBox(), gateway=new TextBox(), dns=new TextBox();
        readonly CheckBox dhcp=new CheckBox {Content="IPv4 adresini DHCP ile al"};
        readonly TextBlock activeDns=new TextBlock {TextWrapping=TextWrapping.Wrap};
        readonly TextBlock ethMsg=new TextBlock {TextWrapping=TextWrapping.Wrap};
        Button apply,restore;
        bool ethBusy;
        readonly TextBox name=new TextBox(), address=new TextBox(), mac=new TextBox();
        readonly DataGrid devices=Table(new[]{"Cihaz|Name","IPv4|Address","Beklenen MAC|Mac","Ping|State","Gecikme|Latency","MAC doğrulama|Verification"});
        readonly TextBlock pingMsg=new TextBlock {TextWrapping=TextWrapping.Wrap};
        readonly CheckBox watch=new CheckBox {Content="Listedeki cihazları sürekli izle"};
        readonly HashSet<Device> pingInProgress=new HashSet<Device>();
        readonly SemaphoreSlim pingSlots=new SemaphoreSlim(4);
        readonly DataGrid ports=Table(new[]{"Hub|Hub","Port|Number","Durum|State","Aygıt|Product","VID:PID|Id"});
        readonly TextBlock usbMsg=new TextBlock {TextWrapping=TextWrapping.Wrap};
        Button reset;
        bool readingUsb,resetting;
        string usbSignature;
        readonly ComboBox scpiModel=new ComboBox {MinWidth=290};
        readonly TextBox scpiIp=new TextBox {Text="127.0.0.1"}, scpiPort=new TextBox {Text="5025"};
        readonly TextBlock scpiStatus=Note("Durum okunuyor…"), scpiMsg=Note("");
        Button scpiStart,scpiStop;
        bool scpiBusy, scpiLive, scpiKnown;
        readonly TabControl tabs=new TabControl();
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
        readonly ComboBox theme=new ComboBox {MinWidth=120};
        readonly DockPanel root=new DockPanel {Margin=new Thickness(15)};
        bool closing=false;
        public Screen(){
            Title="PC Manager"; Width=940; Height=660; MinWidth=660; MinHeight=490;
            cfg=ReadConfig();
            var top=new DockPanel {LastChildFill=true,Margin=new Thickness(0,0,0,10)};
            var title=new TextBlock { Text="PC Manager",FontSize=24,FontWeight=FontWeights.SemiBold };
            foreach(var item in new[]{"Otomatik tema","Klasik tema","Modern tema"})theme.Items.Add(item);
            theme.SelectedIndex=Math.Max(0,Math.Min(2,cfg.Theme));
            DockPanel.SetDock(theme,Dock.Right);top.Children.Add(theme);top.Children.Add(title);
            DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);root.Children.Add(tabs);
            tabs.Items.Add(new TabItem {Header="Ethernet",Content=BuildEthernet()});
            tabs.Items.Add(new TabItem {Header="Cihaz izleme",Content=BuildPing()});
            tabs.Items.Add(new TabItem {Header="USB Portları",Content=BuildUsb()});
            tabs.Items.Add(new TabItem {Header="Keysight simülatörü",Content=BuildScpi()});
            tabs.Items.Add(new TabItem {Header="Karşılaştırma",Content=BuildComparison()});
            Content=root; PaintTheme();
            theme.SelectionChanged+=(s,e)=>{cfg.Theme=theme.SelectedIndex;PaintTheme();SaveConfig(ethMsg);};
            timer.Tick+=async (s,e)=>{if(closing)return;if(tabs.SelectedIndex==2)await LoadUsb();if(tabs.SelectedIndex==3)await LoadScpi();if(watch.IsChecked==true)await LoopPing();};
            tabs.SelectionChanged+=async (s,e)=>{
                if(e.Source!=tabs)return;
                if(tabs.SelectedIndex==2)await LoadUsb();
                if(tabs.SelectedIndex==3)await LoadScpi();
            };
            Loaded+=async (s,e)=>{timer.Start();await LoadEthernet(null);};
            Closed+=(s,e)=>{closing=true;timer.Stop();compareCancel?.Cancel();};
        }
        static DataGrid Table(IEnumerable<string> columns) {
            var t=new DataGrid {AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,
                SelectionMode=DataGridSelectionMode.Single,HeadersVisibility=DataGridHeadersVisibility.Column};
            foreach(string column in columns){
                string[] p=column.Split('|');t.Columns.Add(new DataGridTextColumn {
                    Header=p[0],Binding=new Binding(p[1]),Width=new DataGridLength(1,DataGridLengthUnitType.Star)
                });
            }
            return t;
        }
        static StackPanel Section()=>new StackPanel {Margin=new Thickness(14)};
        static void Field(StackPanel section,string label,Control box){
            section.Children.Add(new TextBlock {Text=label,Margin=new Thickness(0,7,0,2)});
            box.Margin=new Thickness(0,0,0,4);section.Children.Add(box);
        }
        static TextBlock Note(string value)=>new TextBlock {Text=value,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,5)};
        static WrapPanel Buttons()=>new WrapPanel {Margin=new Thickness(0,8,0,5)};
        static Button Add(WrapPanel parent,string name,RoutedEventHandler click){
            var b=new Button {Content=name,Padding=new Thickness(11,4,11,4),Margin=new Thickness(0,0,7,6)};
            b.Click+=click;parent.Children.Add(b);return b;
        }
        UIElement BuildEthernet(){
            var s=Section();Field(s,"Fiziksel Ethernet adaptörü",adapters);s.Children.Add(dhcp);
            Field(s,"IPv4",ip);Field(s,"Alt ağ maskesi",subnet);Field(s,"Ağ geçidi (boş bırakılabilir)",gateway);
            Field(s,"Özel IPv4 DNS (virgülle ayırın; boşsa otomatik)",dns);s.Children.Add(activeDns);
            var bp=Buttons();s.Children.Add(bp);
            apply=Add(bp,"Uygula",async (_,e)=>await ChangeEthernet(false));
            restore=Add(bp,"Önceki JSON yedeğini geri yükle",async (_,e)=>await ChangeEthernet(true));
            Add(bp,"Yenile",async (_,e)=>await LoadEthernet((adapters.SelectedItem as Ethernet)?.Data[0]));
            s.Children.Add(Note("Ağ ayarı değişmeden önce bu bilgisayar ve adaptör için JSON yedeği alınır. Yönetici izni ve kısa bağlantı kesintisi gerekebilir."));
            s.Children.Add(ethMsg);
            adapters.SelectionChanged+=(o,e)=>ReadAdapter();
            dhcp.Checked+=(o,e)=>EthButtons();dhcp.Unchecked+=(o,e)=>EthButtons();
            EthButtons();return new ScrollViewer {Content=s,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        void ReadAdapter(){
            var v=(adapters.SelectedItem as Ethernet)?.Data;
            dhcp.IsChecked=v!=null && v[2]=="1";ip.Text=v==null?"":v[3];subnet.Text=v==null?"":v[4];
            gateway.Text=v==null?"":v[5];dns.Text=v==null?"":v[6];
            activeDns.Text=v==null?"":"Etkin IPv4 DNS: "+(v[7].Length==0?"—":v[7]);
            EthButtons();
        }
        void EthButtons(){
            var v=(adapters.SelectedItem as Ethernet)?.Data;bool edit=v!=null && v[8]=="1" && !ethBusy;
            bool manual=edit && dhcp.IsChecked!=true;
            ip.IsEnabled=subnet.IsEnabled=gateway.IsEnabled=manual;
            dhcp.IsEnabled=dns.IsEnabled=apply.IsEnabled=edit;restore.IsEnabled=v!=null && !ethBusy;
        }
        async Task LoadEthernet(string id){
            if(ethBusy)return;ethBusy=true;EthButtons();
            try {
                var all=Lines(await Run("eth-list")).Select(l=>l.Split('\t')).Where(v=>v.Length==9).Select(v=>new Ethernet {Data=v}).ToList();
                adapters.ItemsSource=all;adapters.SelectedItem=all.FirstOrDefault(x=>x.Data[0]==id)??all.FirstOrDefault();
                ethMsg.Text=all.Count==0?"Fiziksel Ethernet adaptörü bulunamadı.":"";
            }catch(Exception e){ethMsg.Text=e.Message;}
            finally{ethBusy=false;EthButtons();}
        }
        async Task ChangeEthernet(bool back){
            var a=adapters.SelectedItem as Ethernet;if(a==null || ethBusy)return;
            if(MessageBox.Show(this,(back?"Önceki ayarlar geri yüklenecek. ":"IPv4/DNS ayarları değişecek. ")+"Bu adaptörde bağlantı kesilebilir. Devam edilsin mi?",
                Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            string[] cmd=back?new[]{"eth-restore",a.Data[0]}:new[]{"eth-apply",a.Data[0],dhcp.IsChecked==true?"1":"0",ip.Text.Trim(),subnet.Text.Trim(),gateway.Text.Trim(),dns.Text.Trim()};
            ethBusy=true;EthButtons();string msg;
            try {msg=await Elevated(cmd)?"İşlem tamamlandı.":"Ağ işlemi tamamlanmadı.";}
            catch(Exception ex){msg=ex.Message;}
            finally{ethBusy=false;EthButtons();}
            await LoadEthernet(a.Data[0]);ethMsg.Text=msg+(ethMsg.Text.Length>0?" "+ethMsg.Text:"");
        }
        UIElement BuildPing(){
            var panel=new DockPanel {Margin=new Thickness(14)};var head=new StackPanel();
            var fields=new WrapPanel();
            foreach(var pair in new[]{Tuple.Create("Cihaz adı",name,180.0),Tuple.Create("IPv4",address,150.0),Tuple.Create("MAC (isteğe bağlı)",mac,165.0)}){
                var x=new StackPanel {Width=pair.Item3,Margin=new Thickness(0,0,8,0)};
                Field(x,pair.Item1,pair.Item2);fields.Children.Add(x);
            }
            head.Children.Add(fields);var bp=Buttons();head.Children.Add(bp);
            Add(bp,"Ekle",(s,e)=>AddDevice());
            Add(bp,"Seçiliyi sil",(s,e)=>{var d=devices.SelectedItem as Device;if(d!=null){cfg.Devices.Remove(d);RefreshDevices(null);SaveConfig(pingMsg);}});
            Add(bp,"Seçiliye 4 ping",async (s,e)=>{var d=devices.SelectedItem as Device;if(d!=null)await PingOne(d,4,null);else pingMsg.Text="Bir cihaz seçin.";});
            head.Children.Add(watch);head.Children.Add(Note("Ping yanıtı yoksa cihaz kesin olarak kapalı değildir. MAC yalnızca uygun yerel IPv4 bağlantısında doğrulanabilir."));
            head.Children.Add(pingMsg);DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);panel.Children.Add(devices);
            var row=new Style(typeof(DataGridRow));
            foreach(var entry in new[]{Tuple.Create("Yanıt yok",Colors.Firebrick),Tuple.Create("Yanıt var",Colors.DarkGreen)}){
                var trigger=new DataTrigger {Binding=new Binding("State"),Value=entry.Item1};
                trigger.Setters.Add(new Setter(Control.ForegroundProperty,new SolidColorBrush(entry.Item2)));row.Triggers.Add(trigger);
            }
            devices.RowStyle=row;RefreshDevices(null);return panel;
        }
        void AddDevice(){
            var pieces=address.Text.Trim().Split('.');var clean=new byte[4];
            if(pieces.Length!=4 || pieces.Where((p,i)=>p.Length==0 || p.Any(c=>c<'0'||c>'9') || !byte.TryParse(p,out clean[i])).Any()){
                pingMsg.Text="Geçerli bir IPv4 adresi girin.";return;
            }
            string ipv4=new System.Net.IPAddress(clean).ToString();
            string m=mac.Text.Trim().Replace(":","").Replace("-","").ToUpperInvariant();
            if(m.Length>0 && (m.Length!=12 || m.Any(c=>!Uri.IsHexDigit(c)))){pingMsg.Text="Geçerli bir MAC adresi girin.";return;}
            if(cfg.Devices.Any(x=>x.Address==ipv4)){pingMsg.Text="Bu IPv4 listede var.";return;}
            var d=new Device {Name=string.IsNullOrWhiteSpace(name.Text)?ipv4:name.Text.Trim(),Address=ipv4,Mac=m,State="Ölçülmedi"};
            cfg.Devices.Add(d);RefreshDevices(d);pingMsg.Text="";SaveConfig(pingMsg);
        }
        void RefreshDevices(Device d){
            devices.ItemsSource=null;devices.ItemsSource=cfg.Devices;devices.SelectedItem=d;
        }
        async Task LoopPing(){
            var current=cfg.Devices.ToList();
            await Task.WhenAll(current.Where(d=>!pingInProgress.Contains(d)).Select(d=>PingOne(d,1,pingSlots)));
        }
        async Task PingOne(Device d,int count,SemaphoreSlim slots){
            if(!pingInProgress.Add(d)){if(count==4)pingMsg.Text="Bu cihaz için ölçüm devam ediyor.";return;}
            if(slots!=null)await slots.WaitAsync();
            try{
                if(closing || !cfg.Devices.Contains(d) || slots!=null && watch.IsChecked!=true)return;
                var fields=(await Run("ping",d.Address,count.ToString(),d.Mac??"")).TrimEnd('\r','\n').Split('\t');
                if(fields.Length!=4)throw new InvalidDataException("Geçersiz ping sonucu.");
                d.State=fields[0]=="0"?"Yanıt yok":"Yanıt var";
                d.Latency=fields[2].Length>0?fields[2]+" ms":"—";d.Verification=fields[3];
                if(count==4)pingMsg.Text=d.Name+": "+fields[0]+"/"+fields[1]+" yanıt. Gecikmeler: "+d.Latency;
            }catch(Exception e){d.State="Ölçülemedi";d.Latency="—";d.Verification="—";if(count==4)pingMsg.Text=e.Message;}
            finally{
                if(slots!=null)slots.Release();pingInProgress.Remove(d);
                if(!closing)devices.Items.Refresh();
            }
        }
        UIElement BuildUsb(){
            var panel=new DockPanel{Margin=new Thickness(14)};var head=new StackPanel();
            head.Children.Add(Note("Fiziksel hub portları iki saniyede bir yenilenir. Bağımsız port açma/kapatma bu sürümde sunulmaz."));
            var bp=Buttons();head.Children.Add(bp);Add(bp,"Yenile",async (s,e)=>await LoadUsb());
            reset=Add(bp,"Seçili portu sıfırla",async(s,e)=>await ResetUsb());reset.IsEnabled=false;
            head.Children.Add(Note("Sıfırlama yalnızca güvenli olarak tanımlanabilen USB video aygıtları için denenir. Depolama, klavye, fare, hub ve bilinmeyen aygıtlar korunur."));
            head.Children.Add(usbMsg);DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);panel.Children.Add(ports);
            ports.SelectionChanged+=(s,e)=>SyncReset();return panel;
        }
        void SyncReset(){if(reset!=null)reset.IsEnabled=!resetting && (ports.SelectedItem as Port)?.Reset==true;}
        async Task LoadUsb(){
            if(readingUsb || resetting)return;readingUsb=true;
            try{
                string raw=await Run("usb-list");
                if(raw==usbSignature)return;
                string selected=(ports.SelectedItem as Port)?.Key;
                var lines=Lines(raw).Select(l=>l.Split('\t')).ToList();
                var all=lines.Where(p=>p.Length==7).Select(p=>new Port{
                    Hub=p[0],Number=p[1],State=p[2],Id=p[3],Product=p[4],Reset=p[5]=="1",Path=p[6]}).ToList();
                ports.ItemsSource=all;ports.SelectedItem=all.FirstOrDefault(p=>p.Key==selected);
                var unknown=lines.FirstOrDefault(p=>p.Length==2 && p[0]=="#");
                usbMsg.Text=unknown!=null&&unknown[1]!="0"?unknown[1]+" USB hub okunamadı.":(all.Count==0?"USB portu bulunamadı.":"");
                usbSignature=raw;
            }catch(Exception ex){ports.ItemsSource=null;usbSignature=null;usbMsg.Text=ex.Message;}
            finally{readingUsb=false;SyncReset();}
        }
        async Task ResetUsb(){
            var p=ports.SelectedItem as Port;if(p==null || !p.Reset || resetting)return;
            if(MessageBox.Show(this,"Seçili USB video aygıtının bağlantısı kesilip yeniden kurulabilir. Devam edilsin mi?",Title,
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            resetting=true;SyncReset();string msg;
            try {msg=await Elevated(new[]{"usb-reset",p.Path,p.Number,p.Id})?"Sıfırlama isteği sürücü tarafından kabul edildi.":"Sıfırlama tamamlanmadı.";}
            catch(Exception ex){msg=ex.Message;}
            finally{resetting=false;}
            usbSignature=null;await LoadUsb();usbMsg.Text=msg;
        }
        UIElement BuildScpi(){
            var s=Section();Field(s,"Keysight cihaz modeli",scpiModel);Field(s,"Bu bilgisayara ait bağlanma IPv4 adresi",scpiIp);
            Field(s,"TCP portu",scpiPort);
            s.Children.Add(Note("Varsayılan 127.0.0.1:5025 yalnızca bu bilgisayardan erişilir. Başka bir cihazdan bağlanmak için güvenilen ağdaki yerel IPv4 adresini seçin. Windows ağ ve güvenlik duvarı ayarlarına dokunulmaz."));
            s.Children.Add(Note("Yalnızca simülasyon: gerçek cihaz veya RF çıkışı kontrol edilmez. PC Manager kapansa da sunucu çalışır; Windows oturumu kapatılırsa veya bilgisayar yeniden başlatılırsa durur."));
            var bp=Buttons();s.Children.Add(bp);
            scpiStart=Add(bp,"Sunucuyu başlat",async(_,e)=>await ChangeScpi(false));
            scpiStop=Add(bp,"Sunucuyu durdur",async(_,e)=>await ChangeScpi(true));
            s.Children.Add(scpiStatus);s.Children.Add(scpiMsg);
            ScpiButtons();
            return new ScrollViewer {Content=s,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        void ScpiButtons(){
            scpiStart.IsEnabled=!scpiBusy && scpiKnown && !scpiLive && scpiModel.Items.Count>0;
            scpiStop.IsEnabled=!scpiBusy && scpiKnown && scpiLive;
            scpiIp.IsEnabled=scpiPort.IsEnabled=scpiModel.IsEnabled=!scpiBusy && !scpiLive;
        }
        async Task RefreshScpi(){
            if(scpiModel.Items.Count==0){
                var models=Lines(await Run("scpi-models")).Select(l=>l.Split('\t')).Where(f=>f.Length==2)
                    .Select(f=>new Model{Id=f[0],Type=f[1]}).ToList();
                scpiModel.ItemsSource=models;scpiModel.SelectedIndex=0;
            }
            string[] data=(await Run("scpi-status")).TrimEnd('\r','\n').Split('\t');
            scpiLive=data.Length==3;
            if(data.Length!=3 && (data.Length!=1 || data[0].Length!=0))throw new InvalidDataException("Sunucu durumu ayrıştırılamadı.");
            scpiKnown=true;
            if(scpiLive){
                scpiModel.SelectedItem=scpiModel.Items.Cast<Model>().FirstOrDefault(m=>m.Id==data[2]);
                scpiIp.Text=data[0];scpiPort.Text=data[1];
                scpiStatus.Text="Çalışıyor: "+data[2]+"  |  "+data[0]+":"+data[1]+"  |  TCPIP0::"+data[0]+"::"+data[1]+"::SOCKET";
            }else scpiStatus.Text="Sunucu duruyor.";
        }
        async Task LoadScpi(){
            if(scpiBusy)return;scpiBusy=true;
            try{await RefreshScpi();}
            catch(Exception e){scpiKnown=false;scpiStatus.Text=e.Message;}
            finally{scpiBusy=false;ScpiButtons();}
        }
        async Task ChangeScpi(bool stop){
            if(scpiBusy)return;var model=scpiModel.SelectedItem as Model;
            if(!stop && model==null)return;
            scpiBusy=true;ScpiButtons();
            try {
                if(stop)await Run("scpi-stop");
                else await Run("scpi-start",scpiIp.Text.Trim(),scpiPort.Text.Trim(),model.Id);
                scpiMsg.Text="";
            }catch(Exception e){scpiMsg.Text=e.Message;}
            finally{
                try{await RefreshScpi();}
                catch(Exception e){scpiKnown=false;scpiStatus.Text=e.Message;}
                scpiBusy=false;ScpiButtons();
            }
        }
        static IEnumerable<string> Lines(string s)=>s.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        string Backend()=>Path.Combine(folder,"pc-manager-backend.exe");
        static string Quote(string value){
            var s=new StringBuilder("\"");int slash=0;
            foreach(char c in value){
                if(c=='\\'){slash++;continue;}
                if(c=='"')s.Append('\\',slash*2+1);
                else s.Append('\\',slash);
                slash=0;s.Append(c);
            }
            return s.Append('\\',slash*2).Append('"').ToString();
        }
        Task<string> Run(params string[] a)=>Task.Run(async ()=>{
            if(!File.Exists(Backend()))throw new FileNotFoundException("pc-manager-backend.exe, PCManager.exe ile aynı klasörde olmalı.");
            var si=new ProcessStartInfo(Backend(),string.Join(" ",a.Select(Quote))) {UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            using(var p=Process.Start(si)){
                Task<string> output=p.StandardOutput.ReadToEndAsync(), error=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(18000)){try{p.Kill();}catch(InvalidOperationException){}throw new TimeoutException("Windows işlemi zaman aşımına uğradı.");}
                if(p.ExitCode!=0)throw new InvalidOperationException((await error).Trim());
                return await output;
            }
        });
        Task<bool> Elevated(string[] a)=>Task.Run(()=>{
            if(!File.Exists(Backend()))throw new FileNotFoundException("pc-manager-backend.exe bulunamadı.");
            var si=new ProcessStartInfo(Backend(),string.Join(" ",a.Select(Quote))) {
                UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
            try {using(var p=Process.Start(si)){p.WaitForExit();return p.ExitCode==0;}}
            catch(System.ComponentModel.Win32Exception ex) when(ex.NativeErrorCode==1223){throw new InvalidOperationException("Yönetici izni iptal edildi.");}
        });
        Config ReadConfig(){
            try{
                string p=Path.Combine(folder,"ayarlar.json");
                if(!File.Exists(p))return new Config();
                var x=serializer.Deserialize<Config>(File.ReadAllText(p))??new Config();
                x.Devices=(x.Devices??new List<Device>()).Where(d=>d!=null && !string.IsNullOrEmpty(d.Address)).ToList();
                foreach(var d in x.Devices){d.State="Ölçülmedi";d.Latency=null;d.Verification=null;}
                return x;
            } catch(Exception) {return new Config();}
        }
        void SaveConfig(TextBlock msg){
            try{
                var save=new Config{Theme=cfg.Theme,Devices=cfg.Devices.Select(x=>new Device{Name=x.Name,Address=x.Address,Mac=x.Mac}).ToList()};
                string p=Path.Combine(folder,"ayarlar.json"),t=p+".tmp";
                File.WriteAllText(t,serializer.Serialize(save),new UTF8Encoding(false));
                if(File.Exists(p))File.Replace(t,p,null);else File.Move(t,p);
            }catch(Exception e){msg.Text="Ayarlar kaydedilemedi: "+e.Message;}
        }
        void PaintTheme(){
            bool modern=!SystemParameters.HighContrast && (theme.SelectedIndex==2 || theme.SelectedIndex==0 && Environment.OSVersion.Version.Major>=10);
            Background=modern?new SolidColorBrush(Color.FromRgb(236,242,250)):SystemColors.ControlBrush;
            Foreground=SystemColors.ControlTextBrush;
            tabs.Background=modern?Brushes.White:SystemColors.WindowBrush;
            tabs.BorderBrush=modern?new SolidColorBrush(Color.FromRgb(176,194,216)):SystemColors.ActiveBorderBrush;
            FontFamily=new FontFamily("Segoe UI");FontSize=modern?14:12;
        }
    }
    static class Entry {
        [STAThread] public static void Main(){new Application().Run(new Screen());}
    }
}
