using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PCManager {
    sealed partial class Screen {
        readonly DataGrid usbGrid=Table(new[]{"Hub - Port|Placement","Aygıt|Product","VID:PID|Id","Durum|Status"});
        readonly InlineNotice usbReadStatus=new InlineNotice("Bağlı USB aygıtları aranıyor…"), usbActionStatus=new InlineNotice();
        readonly TextBox usbQuery=new TextBox{MinWidth=210,Margin=new Thickness(6,0,0,6),ToolTip="Aygıt adı, Hub - Port veya VID:PID ile ara"};
        PortsPlatform.UsbScan lastUsbSnapshot;
        Button usbResetButton,usbEnableButton,usbDisableButton;
        bool usbScanning,usbResetting;
        string usbScanError;
        UIElement BuildUsb(){
            var panel=new DockPanel{Margin=new Thickness(14)};
            var top=new StackPanel();
            top.Children.Add(SectionTitle("Bağlı aygıtlar",true));
            var actions=Buttons();
            Add(actions,"Yenile",async(s,e)=>await LoadUsb());
            usbDisableButton=Add(actions,"Aygıtı devre dışı bırak",async(s,e)=>await ChangeUsb("usb-disable"));
            usbEnableButton=Add(actions,"Aygıtı etkinleştir",async(s,e)=>await ChangeUsb("usb-enable"));
            usbResetButton=Add(actions,"Seçili portu sıfırla",async(s,e)=>await ChangeUsb("usb-reset"));
            usbResetButton.IsEnabled=usbEnableButton.IsEnabled=usbDisableButton.IsEnabled=false;
            usbGrid.Columns[0].Width=new DataGridLength(94);
            usbGrid.Columns[2].Width=new DataGridLength(100);
            usbGrid.Columns[3].Width=new DataGridLength(112);
            top.Children.Add(actions);top.Children.Add(usbActionStatus);
            var search=new StackPanel{Orientation=Orientation.Horizontal};
            search.Children.Add(new TextBlock{Text="USB’de ara",VerticalAlignment=VerticalAlignment.Center});
            search.Children.Add(usbQuery);top.Children.Add(search);
            usbQuery.TextChanged+=(s,e)=>ApplyUsbFilter();
            top.Children.Add(usbReadStatus);
            var usbInfo=new Expander{Header="Aygıt yönetimi hakkında",Margin=new Thickness(0,5,0,8),
                Content=Note("Port gücü kesilmez. Etkinleştirme ve devre dışı bırakma yalnız doğrulanmış görüntüleme/yazıcı aygıtlarına uygulanır. Port sıfırlama yalnız doğrulanmış USB video aygıtlarına uygulanır.")};
            top.Children.Add(usbInfo);
            usbGrid.SelectionChanged+=(s,e)=>SyncUsbReset();
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);panel.Children.Add(usbGrid);
            return panel;
        }
        void SyncUsbReset(){
            if(usbResetButton==null)return;
            var item=usbGrid.SelectedItem as PortsPlatform.UsbEntry;
            usbResetButton.IsEnabled=!usbResetting&&item?.CanReset==true;
            usbEnableButton.IsEnabled=!usbResetting&&item?.CanEnable==true;
            usbDisableButton.IsEnabled=!usbResetting&&item?.CanDisable==true;
        }
        static bool UsbContains(string field,string term)=>field!=null&&field.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        void ApplyUsbFilter(){
            if(lastUsbSnapshot==null)return;
            string term=usbQuery.Text.Trim(),compact=term.Replace(" ","");
            string selected=(usbGrid.SelectedItem as PortsPlatform.UsbEntry)?.Key;
            var filtered=lastUsbSnapshot.Entries.Where(r=>term.Length==0||UsbContains(r.Product,term)
                ||UsbContains(r.Placement,term)||UsbContains(r.Hub+"-"+r.Port,compact)
                ||UsbContains(r.Id,term)).ToList();
            usbGrid.ItemsSource=filtered;
            usbGrid.SelectedItem=filtered.FirstOrDefault(r=>r.Key==selected);
            int total=lastUsbSnapshot.Entries.Count;
            usbReadStatus.Text=total==0?"Bağlı USB aygıtı bulunamadı.":term.Length==0?total+" bağlı port":filtered.Count+" eşleşme / "+total+" bağlı port";
            if(lastUsbSnapshot.UnreadableHubs!=0)usbReadStatus.Warn(usbReadStatus.Text+" · "+lastUsbSnapshot.UnreadableHubs+" hub okunamadı.");
            if(usbScanError!=null)usbReadStatus.Warn(usbReadStatus.Text+" · Son yenileme başarısız: "+usbScanError);
        }
        static bool SameUsbSnapshot(PortsPlatform.UsbScan a,PortsPlatform.UsbScan b){
            if(a==null||a.UnreadableHubs!=b.UnreadableHubs||a.Entries.Count!=b.Entries.Count)return false;
            for(int i=0;i<a.Entries.Count;i++){
                var l=a.Entries[i];var r=b.Entries[i];
                if(l.Path!=r.Path||l.InstanceId!=r.InstanceId||l.Hub!=r.Hub||l.Port!=r.Port||
                    l.Product!=r.Product||l.Id!=r.Id||l.Disabled!=r.Disabled||l.CanEnable!=r.CanEnable||
                    l.CanDisable!=r.CanDisable||l.CanReset!=r.CanReset)return false;
            }
            return true;
        }
        async Task LoadUsb(){
            if(usbResetButton==null||usbScanning||usbResetting||closing)return;
            usbScanning=true;
            try{
                var snapshot=await Task.Run(PortsPlatform.SnapshotUsb);
                if(closing)return;
                bool refresh=usbScanError!=null||!SameUsbSnapshot(lastUsbSnapshot,snapshot);
                usbScanError=null;
                if(refresh){lastUsbSnapshot=snapshot;ApplyUsbFilter();}
            }catch(Exception e){
                if(!closing){
                    usbScanError=e.Message;
                    if(lastUsbSnapshot==null)usbReadStatus.Error("USB listesi okunamadı: "+e.Message);
                    else ApplyUsbFilter();
                }
            }finally{usbScanning=false;SyncUsbReset();}
        }
        async Task ChangeUsb(string operation){
            var item=usbGrid.SelectedItem as PortsPlatform.UsbEntry;
            bool enable=operation=="usb-enable",reset=operation=="usb-reset";
            if(usbResetting||item==null||!(reset?item.CanReset:enable?item.CanEnable:item.CanDisable))return;
            string prompt=reset?"Seçili USB video aygıtının bağlantısı geçici olarak kesilecek."
                :enable?"Seçili aygıt Windows’ta tekrar etkinleştirilecek."
                :"Seçili aygıt Windows’ta devre dışı bırakılacak. Port gücü kesilmeyecek.";
            if(MessageBox.Show(this,item.Product+" — "+prompt+" Devam edilsin mi?",
                "USB portu",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            usbResetting=true;SyncUsbReset();
            usbActionStatus.Text="Yönetici onayı ve sürücü yanıtı bekleniyor…";
            try{
                var args=new List<string>{operation,item.Path,item.Port.ToString(CultureInfo.InvariantCulture),item.Id};
                if(!reset)args.Add(item.InstanceId);
                bool ok=await Elevated(args.ToArray());
                if(ok)usbActionStatus.Success(item.Product+": "+(reset?"Sıfırlama isteği kabul edildi.":"Durum değiştirme isteği kabul edildi."));
                else usbActionStatus.Error(item.Product+": USB işlemi tamamlanmadı.");
            }catch(OperationCanceledException){usbActionStatus.Text="Windows yönetici onayı iptal edildi.";}
            catch(Exception e){usbActionStatus.Error(item.Product+": "+e.Message);}
            finally{usbResetting=false;SyncUsbReset();}
            await LoadUsb();
        }

        internal sealed class ComEventView {
            public string Clock {get;set;}
            public string Action {get;set;}
            public string Port {get;set;}
            public string Product {get;set;}
        }
        internal sealed class ComDeviceView {
            public string Port {get;set;}
            public string Product {get;set;}
            public string Vendor {get;set;}
            public string Address {get;set;}
            public string Secondary {get;set;}
            public string Physical {get;set;}
            public string Source {get;set;}
            public string State {get;set;}
        }
        readonly DataGrid activeComGrid=Table(new[]{"Port|Port","Aygıt / sürücü adı|Product","Üretici|Vendor","NPort IP|Address","NPort IP2|Secondary","Cihaz portu|Physical","IP kaynağı|Source","Durum|State"});
        readonly DataGrid comEventGrid=Table(new[]{"Saat|Clock","Olay|Action","Port|Port","Aygıt / sürücü adı|Product"});
        readonly InlineNotice comReadStatus=new InlineNotice("COM portları aranıyor…");
        readonly InlineNotice nportStatus=new InlineNotice("NPort Administrator yerel INI ayarları aranacak…");
        readonly InlineNotice nportImportStatus=new InlineNotice();
        readonly ComboBox nportFiles=new ComboBox{MinWidth=260,MaxWidth=530};
        Button nportQuick,nportBroad,nportCancel,nportApply,nportOpen;
        WrapPanel nportFoundRow;
        CancellationTokenSource nportSearch;
        bool nportImportBusy;
        string nportImportPath;
        NPortMapping.Result nportImport;
        NPortMapping.Discovery nportDiscovery;
        bool nportDiscoveryStarted,nportDiscoveryBusy;
        readonly ObservableCollection<ComEventView> comEvents=new ObservableCollection<ComEventView>();
        Dictionary<string,PortsPlatform.ComEntry> activeCom;
        bool comScanning,comRescan;
        HwndSource comWindow;
        IntPtr comNotification;
        DispatcherTimer comDebounce;

        UIElement BuildCom(){
            var panel=new DockPanel{Margin=new Thickness(14)};
            var top=new StackPanel();
            top.Children.Add(SectionTitle("Seri bağlantıları izle",true));
            var actions=Buttons();
            Add(actions,"Yenile",async(s,e)=>await LoadCom());
            Add(actions,"Olayları temizle",(s,e)=>comEvents.Clear());
            top.Children.Add(actions);top.Children.Add(comReadStatus);
            top.Children.Add(SectionTitle("NPort eşleme dosyası"));
            top.Children.Add(new Expander{Header="INI dosyasını nasıl alırım?",
                Content=Note("NPort Administrator → COM Mapping → Export COM Mapping ile kaydet. INI’yi burada açabilir veya pencereye bırakabilirsin. Windows veya MOXA ayarları değişmez.")});
            var mapping=Buttons();
            nportQuick=Add(mapping,"NPort INI’lerini ara",async(s,e)=>await DiscoverNPort());
            nportBroad=Add(mapping,"Yerel disklerde geniş ara",async(s,e)=>await DiscoverNPort(true));
            nportBroad.ToolTip="Erişilebilir sabit yerel diskleri salt okunur tarar; ağ sürücüleri, diğer kullanıcı profilleri ve klasör bağlantıları atlanır.";
            nportCancel=Add(mapping,"Aramayı durdur",(s,e)=>nportSearch?.Cancel());
            nportOpen=Add(mapping,"INI aç…",async(s,e)=>await OpenNPortMapping());
            Add(mapping,"Açılan eşlemeyi temizle",(s,e)=>{
                if(nportImportBusy)return;
                nportImport=null;nportImportPath=null;RenderComDevices();
                nportImportStatus.Text="Elle açılan eşleme temizlendi. Otomatik eşleşmeler gösteriliyor.";
            });
            top.Children.Add(mapping);top.Children.Add(nportStatus);
            nportFoundRow=Buttons();
            nportFoundRow.Children.Add(new TextBlock{Text="Bulunan INI",Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center});
            nportFoundRow.Children.Add(nportFiles);
            nportApply=Add(nportFoundRow,"Seçili INI’yi içe aktar",async(s,e)=>{
                if(nportFiles.SelectedItem is string file)await ImportNPort(file);
            });
            top.Children.Add(nportFoundRow);top.Children.Add(nportImportStatus);
            System.Windows.Automation.AutomationProperties.SetName(nportFiles,"Bulunan NPort INI dosyaları");
            nportFiles.SelectionChanged+=(s,e)=>UpdateNPortButtons();
            panel.AllowDrop=true;
            panel.PreviewDragOver+=(s,e)=>{
                e.Effects=SingleNPortDrop(e.Data)!=null&&!nportImportBusy?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            };
            panel.PreviewDrop+=async(s,e)=>{
                string file=SingleNPortDrop(e.Data);e.Handled=true;
                if(file!=null)await ImportNPort(file);
                else nportImportStatus.Warn("Bir defada tek bir INI, TXT, CSV veya TSV dosyası bırak.");
            };
            UpdateNPortButtons();
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
            var groups=new Grid();
            groups.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            groups.RowDefinitions.Add(new RowDefinition{Height=new GridLength(8)});
            groups.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.45,GridUnitType.Star)});
            var active=ComGroup("Windows portları ve NPort kayıtları",activeComGrid);groups.Children.Add(active);
            var splitter=new GridSplitter{Height=8,HorizontalAlignment=HorizontalAlignment.Stretch,ShowsPreview=true,
                ResizeDirection=GridResizeDirection.Rows,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
            Grid.SetRow(splitter,1);groups.Children.Add(splitter);
            var feed=ComGroup("Canlı olay akışı (en yeni üstte)",comEventGrid);Grid.SetRow(feed,2);groups.Children.Add(feed);
            panel.Children.Add(groups);
            comEventGrid.ItemsSource=comEvents;
            if(IsSourceReady())StartComNotifications();
            else SourceInitialized+=(s,e)=>StartComNotifications();
            Closed+=(s,e)=>{nportSearch?.Cancel();StopComNotifications();};
            return panel;
        }
        static string SingleNPortDrop(IDataObject data){
            try{
                var paths=data.GetData(DataFormats.FileDrop,false) as string[];
                if(paths?.Length!=1)return null;
                string ext=Path.GetExtension(paths[0]);
                return new[]{".ini",".txt",".csv",".tsv"}.Contains(ext,StringComparer.OrdinalIgnoreCase)?paths[0]:null;
            }catch(Exception e) when(e is ArgumentException||e is System.Runtime.InteropServices.ExternalException||e is InvalidOperationException){return null;}
        }
        void UpdateNPortButtons(){
            if(nportQuick==null||nportFoundRow==null)return;
            nportQuick.IsEnabled=nportBroad.IsEnabled=!nportDiscoveryBusy;
            nportCancel.Visibility=nportDiscoveryBusy?Visibility.Visible:Visibility.Collapsed;
            nportOpen.IsEnabled=!nportImportBusy;
            nportApply.IsEnabled=!nportImportBusy&&nportFiles.SelectedItem!=null;
            nportFoundRow.Visibility=nportFiles.Items.Count==0?Visibility.Collapsed:Visibility.Visible;
        }
        async Task DiscoverNPort(bool broad=false){
            if(nportDiscoveryBusy||closing)return;
            nportDiscoveryBusy=true;nportDiscoveryStarted=true;var search=nportSearch=new CancellationTokenSource();
            UpdateNPortButtons();
            nportStatus.Text=broad?"Erişilebilir yerel disklerde NPort INI aranıyor…":
                "NPort/MOXA klasörleri, Masaüstü, Belgeler ve İndirilenler taranıyor…";
            try{
                var discovery=await Task.Run(()=>NPortMapping.Discover(broad,search.Token));
                if(closing)return;
                nportDiscovery=discovery;RenderComDevices();
                nportFiles.ItemsSource=discovery.MatchedPaths;nportFiles.SelectedIndex=discovery.MatchedPaths.Count>0?0:-1;
                int n=discovery.Mapping.Addresses.Count;
                string summary=discovery.MatchedFiles+" INI · "+n+" COM/IP eşleşmesi";
                if(discovery.Mapping.Ambiguous.Count>0)summary+=" · "+discovery.Mapping.Ambiguous.Count+" çelişkili COM. Güncel dosyayı seçip içe aktar.";
                if(discovery.Mapping.Skipped>0)summary+=" · "+discovery.Mapping.Skipped+" satırın IP veya port bilgisi okunamadı.";
                if(discovery.Truncated)summary+=" · Arama sınırına ulaşıldı; liste kısmi.";
                if(discovery.MatchedFiles==0)nportStatus.Warn("NPort INI bulunamadı. "+(broad?"Dosyayı INI aç ile seçebilirsin.":"Geniş aramayı dene veya dosyayı elle seç.")+
                    (discovery.Truncated?" Arama sınırına ulaşıldı.":""));
                else if(n==0||discovery.Mapping.Ambiguous.Count>0||discovery.Mapping.Skipped>0||discovery.Truncated)nportStatus.Warn(summary);
                else nportStatus.Success(summary+".");
            }catch(OperationCanceledException){if(!closing)nportStatus.Text="INI araması durduruldu. Önceki sonuçlar korunuyor.";}
            catch(Exception e){if(!closing)nportStatus.Error("INI araması tamamlanamadı: "+e.Message);}
            finally{nportSearch=null;search.Dispose();nportDiscoveryBusy=false;UpdateNPortButtons();}
        }
        async Task OpenNPortMapping(){
            if(nportImportBusy)return;
            string last=nportImportPath??nportDiscovery?.MatchedPaths.FirstOrDefault();
            var picker=new Microsoft.Win32.OpenFileDialog{
                Title="NPort Administrator COM Mapping dosyasını aç",
                Filter="NPort INI dosyası (*.ini)|*.ini|Eşleme metni (*.txt;*.csv;*.tsv)|*.txt;*.csv;*.tsv|Tüm dosyalar (*.*)|*.*",
                CheckFileExists=true,Multiselect=false,
                InitialDirectory=last==null?Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory):Path.GetDirectoryName(last)
            };
            if(picker.ShowDialog(this)==true)await ImportNPort(picker.FileName);
        }
        async Task ImportNPort(string path){
            if(nportImportBusy||closing)return;
            nportImportBusy=true;UpdateNPortButtons();nportImportStatus.Text="INI okunuyor…";
            try{
                // Explicitly chosen files may also be existing supported legacy text formats.
                var imported=await Task.Run(()=>NPortMapping.Read(path));
                if(closing)return;
                int n=imported.Addresses.Count;
                if(n==0){
                    nportImportStatus.Warn(imported.AdministratorExport?
                        "NPort biçimi tanındı ama geçerli COM/IP satırı yok. IP alanlarının gerçek adres içerdiğini kontrol et; x.x.x.x eşleşme oluşturmaz.":
                        "COM/IP eşleşmesi bulunamadı. NPort Administrator → COM Mapping → Export COM Mapping dosyasını seç.");
                    return;
                }
                nportImport=imported;nportImportPath=path;RenderComDevices();
                string summary=Path.GetFileName(path)+": "+n+" COM/IP eşleşmesi içe aktarıldı.";
                if(imported.Ambiguous.Count>0||imported.Skipped>0)nportImportStatus.Warn(summary+" "+
                    imported.Ambiguous.Count+" çelişkili COM ve "+imported.Skipped+" geçersiz satır atlandı.");
                else nportImportStatus.Success(summary);
            }catch(Exception e){if(!closing)nportImportStatus.Error("NPort eşlemesi okunamadı: "+e.Message);}
            finally{nportImportBusy=false;UpdateNPortButtons();}
        }
        static bool LooksLikeNPort(PortsPlatform.ComEntry p){
            var text=string.Join(" ",p.Product,p.Vendor,p.Identity);
            return text.IndexOf("NPort",StringComparison.OrdinalIgnoreCase)>=0
                ||text.IndexOf("Moxa",StringComparison.OrdinalIgnoreCase)>=0&&text.IndexOf("Real COM",StringComparison.OrdinalIgnoreCase)>=0;
        }
        static bool UnidentifiedCom(PortsPlatform.ComEntry p){
            return p.Product=="Seri bağlantı noktası"&&string.IsNullOrEmpty(p.Vendor)&&string.IsNullOrEmpty(p.Identity);
        }
        static void ApplyNPortColumns(ComDeviceView row,NPortMapping.Result mapping,string address){
            row.Address=address;
            row.Secondary=mapping.Secondary.TryGetValue(row.Port,out var backup)?backup:"—";
            row.Physical=mapping.Physical.TryGetValue(row.Port,out var devicePort)?devicePort.ToString(CultureInfo.InvariantCulture):"—";
        }
        void ResolveNPortAddress(ComDeviceView row){
            string port=row.Port;
            if(nportImport!=null&&nportImport.Ambiguous.Contains(port))
                row.Source="Çelişkili kayıt";
            else if(nportImport!=null&&nportImport.Addresses.TryGetValue(port,out var selected)){
                ApplyNPortColumns(row,nportImport,selected);row.Source="INI: "+Path.GetFileName(nportImportPath);
            }else if(nportDiscovery!=null){
                if(nportDiscovery.Mapping.Ambiguous.Contains(port))row.Source="Çelişkili INI";
                else if(nportDiscovery.Mapping.Addresses.TryGetValue(port,out var discovered)){
                    ApplyNPortColumns(row,nportDiscovery.Mapping,discovered);
                    row.Source=nportDiscovery.FileNames.TryGetValue(port,out var file)?"INI: "+file:"Yerel INI";
                }
            }
        }
        static int ComOrder(string port)=>int.TryParse(port.Substring(3),NumberStyles.None,CultureInfo.InvariantCulture,out int n)?n:int.MaxValue;
        void RenderComDevices(){
            var old=activeComGrid.SelectedItem as ComDeviceView;
            var visiblePorts=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rows=new List<ComDeviceView>();
            if(activeCom!=null)foreach(var p in activeCom.Values){
                var row=new ComDeviceView{Port=p.Port,Product=p.Product,Vendor=p.Vendor,Address="—",Secondary="—",Physical="—",Source="—",State="Windows’ta mevcut"};
                bool supported=LooksLikeNPort(p)||UnidentifiedCom(p);
                if(supported){ResolveNPortAddress(row);visiblePorts.Add(p.Port);}
                rows.Add(row);
            }
            var configured=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(nportImport!=null){configured.UnionWith(nportImport.Addresses.Keys);configured.UnionWith(nportImport.Ambiguous);}
            if(nportDiscovery!=null){configured.UnionWith(nportDiscovery.Mapping.Addresses.Keys);configured.UnionWith(nportDiscovery.Mapping.Ambiguous);}
            foreach(string port in configured.Where(n=>!visiblePorts.Contains(n)).OrderBy(ComOrder)){
                var row=new ComDeviceView{Port=port,Product="NPort eşlemesi",Vendor="",Address="—",Secondary="—",Physical="—",Source="—",
                   State=activeCom!=null&&activeCom.ContainsKey(port)?"Yapılandırılmış · ad çakışıyor":"Yapılandırılmış · Windows’ta yok"};
                ResolveNPortAddress(row);rows.Add(row);
            }
            activeComGrid.ItemsSource=rows;
            if(old!=null)activeComGrid.SelectedItem=rows.FirstOrDefault(r=>r.State==old.State&&string.Equals(r.Port,old.Port,StringComparison.OrdinalIgnoreCase));
        }
        static UIElement ComGroup(string label,DataGrid table){
            var panel=new DockPanel();
            var heading=new TextBlock{Text=label,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,3,0,7)};
            DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);panel.Children.Add(table);
            return panel;
        }
        bool IsSourceReady()=>new WindowInteropHelper(this).Handle!=IntPtr.Zero;
        void StartComNotifications(){
            try{
                comWindow=PresentationSource.FromVisual(this) as HwndSource;
                if(comWindow==null)return;
                comDebounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(150)};
                comDebounce.Tick+=async(s,e)=>{
                    comDebounce.Stop();
                    await LoadCom();
                };
                comWindow.AddHook(HandleComEvent);
                comNotification=PortsPlatform.SubscribeCom(comWindow.Handle);
            }catch(Exception e){System.Diagnostics.Debug.WriteLine("COM bildirimleri başlatılamadı; zamanlayıcı sürüyor: "+e.Message);}
        }
        void StopComNotifications(){
            comDebounce?.Stop();
            if(comNotification!=IntPtr.Zero){PortsPlatform.UnregisterDeviceNotification(comNotification);comNotification=IntPtr.Zero;}
            if(comWindow!=null&&!comWindow.IsDisposed)comWindow.RemoveHook(HandleComEvent);
            comWindow=null;
        }
        IntPtr HandleComEvent(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled){
            if(message==0x0219&&(wParam.ToInt64()==0x0007||wParam.ToInt64()==0x8000||wParam.ToInt64()==0x8004)){
                comDebounce?.Stop();comDebounce?.Start();
            }
            return IntPtr.Zero;
        }
        static bool IdentityChanged(PortsPlatform.ComEntry left,PortsPlatform.ComEntry right){
            return !string.IsNullOrEmpty(left.Identity)&&!string.IsNullOrEmpty(right.Identity)
                &&!string.Equals(left.Identity,right.Identity,StringComparison.OrdinalIgnoreCase);
        }
        static bool MetadataChanged(PortsPlatform.ComEntry left,PortsPlatform.ComEntry right){
            return left.Product!=right.Product||left.Vendor!=right.Vendor||IdentityChanged(left,right);
        }
        void AppendComEvent(string action,PortsPlatform.ComEntry entry,DateTime stamp){
            comEvents.Insert(0,new ComEventView{Action=action,Port=entry.Port,Product=entry.Product,Clock=stamp.ToString("HH:mm:ss",CultureInfo.InvariantCulture)});
            if(comEvents.Count>300)comEvents.RemoveAt(comEvents.Count-1);
        }
        async Task LoadCom(){
            if(closing)return;
            if(!nportDiscoveryStarted)_=DiscoverNPort();
            if(comScanning){comRescan=true;return;}
            comScanning=true;
            try{
                do{
                    comRescan=false;
                    var list=await Task.Run(PortsPlatform.SnapshotCom);
                    if(closing)return;
                    var current=list.ToDictionary(row=>row.Port,StringComparer.OrdinalIgnoreCase);
                    if(activeCom!=null){
                        DateTime observed=DateTime.Now;
                        foreach(var previous in activeCom.Values)
                            if(!current.TryGetValue(previous.Port,out var next)||IdentityChanged(previous,next))
                                AppendComEvent("Çıkarıldı",previous,observed);
                        foreach(var next in list)
                            if(!activeCom.TryGetValue(next.Port,out var previous)||IdentityChanged(previous,next))
                                AppendComEvent("Bağlandı",next,observed);
                    }
                    bool changed=activeCom==null||activeCom.Count!=current.Count||list.Any(next=>!activeCom.TryGetValue(next.Port,out var old)||MetadataChanged(old,next));
                    activeCom=current;
                    if(changed)RenderComDevices();
                    comReadStatus.Text=list.Count==0?"Etkin COM portu bulunamadı. Takıp çıkarmalar aşağıda görünecek.":list.Count+" etkin COM portu · canlı izleme açık";
                }while(comRescan&&!closing);
            }catch(Exception e){
                if(!closing)comReadStatus.Error("COM listesi okunamadı: "+e.Message);
            }finally{comScanning=false;}
        }
    }
}
