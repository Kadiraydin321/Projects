using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PCManager {
    sealed partial class Screen {
        readonly DataGrid usbGrid=Table(new[]{"Hub - Port|Placement","Aygıt|Product","VID:PID|Id","Durum|Status"});
        readonly TextBlock usbReadStatus=Note("Bağlı USB aygıtları aranıyor…"), usbActionStatus=Note("");
        Button usbResetButton,usbEnableButton,usbDisableButton;
        bool usbScanning,usbResetting;
        string usbViewSignature;
        UIElement BuildUsb(){
            var panel=new DockPanel{Margin=new Thickness(14)};
            var top=new StackPanel();
            top.Children.Add(Note("Yalnızca aygıt bağlı fiziksel USB portları listelenir."));
            var actions=Buttons();
            Add(actions,"Yenile",async(s,e)=>await LoadUsb());
            usbDisableButton=Add(actions,"Aygıtı devre dışı bırak",async(s,e)=>await ChangeUsb("usb-disable"));
            usbEnableButton=Add(actions,"Aygıtı etkinleştir",async(s,e)=>await ChangeUsb("usb-enable"));
            usbResetButton=Add(actions,"Seçili portu sıfırla",async(s,e)=>await ChangeUsb("usb-reset"));
            usbResetButton.IsEnabled=usbEnableButton.IsEnabled=usbDisableButton.IsEnabled=false;
            usbGrid.Columns[0].Width=new DataGridLength(94);
            usbGrid.Columns[2].Width=new DataGridLength(100);
            usbGrid.Columns[3].Width=new DataGridLength(112);
            top.Children.Add(actions);
            top.Children.Add(usbReadStatus);top.Children.Add(usbActionStatus);
            top.Children.Add(Note("Etkinleştirme ve devre dışı bırakma Windows’taki aygıtı değiştirir; port gücünü kesmez. Yalnız doğrulanmış görüntüleme/yazıcı aygıtları yönetilebilir."));
            top.Children.Add(Note("Fiziksel sıfırlama yalnız güvenli olarak tanımlanabilen USB video aygıtları için sunulur."));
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
        async Task LoadUsb(){
            if(usbResetButton==null||usbScanning||usbResetting||closing)return;
            usbScanning=true;
            try{
                var snapshot=await Task.Run(PortsPlatform.SnapshotUsb);
                if(closing)return;
                string signature=string.Join("\n",snapshot.Entries.Select(r=>r.Key+"|"+r.Hub+"|"+r.Id+"|"+r.Product+"|"+r.CanReset+"|"+r.CanEnable+"|"+r.CanDisable+"|"+r.Status+"|"+r.InstanceId));
                if(usbViewSignature!=signature){
                    string selected=(usbGrid.SelectedItem as PortsPlatform.UsbEntry)?.Key;
                    usbGrid.ItemsSource=snapshot.Entries;
                    usbGrid.SelectedItem=snapshot.Entries.FirstOrDefault(r=>r.Key==selected);
                    usbViewSignature=signature;
                }
                usbReadStatus.Text=snapshot.Entries.Count==0?"Bağlı USB aygıtı bulunamadı.":snapshot.Entries.Count+" bağlı port";
                if(snapshot.UnreadableHubs!=0)usbReadStatus.Text+=" · "+snapshot.UnreadableHubs+" hub okunamadı.";
            }catch(Exception e){
                if(!closing)usbReadStatus.Text="USB listesi okunamadı: "+e.Message;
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
                usbActionStatus.Text=ok?(reset?"Sürücü sıfırlama isteğini kabul etti.":"Windows aygıt durumu isteğini kabul etti.")
                    :"USB işlemi tamamlanmadı.";
            }catch(Exception e){usbActionStatus.Text=e.Message;}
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
            public string Source {get;set;}
        }
        readonly DataGrid activeComGrid=Table(new[]{"Port|Port","Aygıt / sürücü adı|Product","Üretici|Vendor","NPort IP|Address","IP kaynağı|Source"});
        readonly DataGrid comEventGrid=Table(new[]{"Saat|Clock","Olay|Action","Port|Port","Aygıt / sürücü adı|Product"});
        readonly TextBlock comReadStatus=Note("COM portları aranıyor…");
        readonly TextBlock nportStatus=Note("NPort IP görünmüyorsa COM Eşleme dışa aktarımını aç. Tanınmayan kayıtlar için COM12 192.168.1.20 gibi açık bir satır kullan.");
        NPortMapping.Result nportImport;
        readonly ObservableCollection<ComEventView> comEvents=new ObservableCollection<ComEventView>();
        Dictionary<string,PortsPlatform.ComEntry> activeCom;
        bool comScanning,comRescan;
        HwndSource comWindow;
        IntPtr comNotification;
        DispatcherTimer comDebounce;

        UIElement BuildCom(){
            var panel=new DockPanel{Margin=new Thickness(14)};
            var top=new StackPanel();
            top.Children.Add(Note("Windows’un tanıdığı seri bağlantıları izler. COM portları açılmaz veya veri gönderilmez."));
            var actions=Buttons();
            Add(actions,"Yenile",async(s,e)=>await LoadCom());
            Add(actions,"Olayları temizle",(s,e)=>comEvents.Clear());
            Add(actions,"NPort eşlemesini aç…",async(s,e)=>await OpenNPortMapping());
            Add(actions,"NPort eşlemesini temizle",(s,e)=>{
                nportImport=null;RenderComDevices();
                nportStatus.Text="Dosyadan gelen eşleme temizlendi. Windows ve MOXA ayarları değiştirilmedi.";
            });
            top.Children.Add(actions);top.Children.Add(comReadStatus);top.Children.Add(nportStatus);
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
            var groups=new Grid();
            groups.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            groups.RowDefinitions.Add(new RowDefinition{Height=new GridLength(8)});
            groups.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.45,GridUnitType.Star)});
            var active=ComGroup("Etkin COM portları",activeComGrid);groups.Children.Add(active);
            var splitter=new GridSplitter{Height=8,HorizontalAlignment=HorizontalAlignment.Stretch,ShowsPreview=true,
                ResizeDirection=GridResizeDirection.Rows,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
            Grid.SetRow(splitter,1);groups.Children.Add(splitter);
            var feed=ComGroup("Canlı olay akışı (en yeni üstte)",comEventGrid);Grid.SetRow(feed,2);groups.Children.Add(feed);
            panel.Children.Add(groups);
            comEventGrid.ItemsSource=comEvents;
            SourceInitialized+=(s,e)=>StartComNotifications();
            Closed+=(s,e)=>StopComNotifications();
            return panel;
        }
        async Task OpenNPortMapping(){
            var picker=new Microsoft.Win32.OpenFileDialog{
                Title="NPort Administrator: COM eşlemesi seç",
                Filter="Metin ve CSV (*.txt;*.csv;*.tsv)|*.txt;*.csv;*.tsv|Tüm dosyalar (*.*)|*.*",
                CheckFileExists=true,Multiselect=false
            };
            if(picker.ShowDialog(this)!=true)return;
            try{
                var imported=await Task.Run(()=>NPortMapping.Read(picker.FileName));
                if(closing)return;
                nportImport=imported;RenderComDevices();
                nportStatus.Text=imported.Addresses.Count==0
                    ?"Kesin COM/IP çifti bulunamadı. Başlıklı COM/IP tablosu veya her satırda COM12 192.168.1.20 biçimi beklenir."
                    :imported.Addresses.Count+" COM/IP çifti dosyadan okundu. Adresler sürücü üzerinden doğrulanmadı.";
                if(imported.Ambiguous.Count!=0)nportStatus.Text+=" "+imported.Ambiguous.Count+" çelişkili port atlandı.";
            }catch(Exception e){if(!closing)nportStatus.Text="NPort eşlemesi okunamadı: "+e.Message;}
        }
        static bool LooksLikeNPort(PortsPlatform.ComEntry p){
            var text=string.Join(" ",p.Product,p.Vendor,p.Identity);
            return text.IndexOf("NPort",StringComparison.OrdinalIgnoreCase)>=0
                ||text.IndexOf("Moxa",StringComparison.OrdinalIgnoreCase)>=0&&text.IndexOf("Real COM",StringComparison.OrdinalIgnoreCase)>=0;
        }
        static bool UnidentifiedCom(PortsPlatform.ComEntry p){
            return p.Product=="Seri bağlantı noktası"&&string.IsNullOrEmpty(p.Vendor)&&string.IsNullOrEmpty(p.Identity);
        }
        void RenderComDevices(){
            if(activeCom==null)return;
            var old=(activeComGrid.SelectedItem as ComDeviceView)?.Port;
            var rows=activeCom.Values.Select(p=>{
                bool supplied=LooksLikeNPort(p)||UnidentifiedCom(p);
                string ip;
                var row=new ComDeviceView{Port=p.Port,Product=p.Product,Vendor=p.Vendor,Address="—",Source="—"};
                if(supplied&&nportImport!=null&&nportImport.Addresses.TryGetValue(p.Port,out ip)){
                    row.Address=ip;row.Source="Seçilen dosya";
                }
                return row;
            }).ToList();
            activeComGrid.ItemsSource=rows;
            if(old!=null)activeComGrid.SelectedItem=rows.FirstOrDefault(r=>string.Equals(r.Port,old,StringComparison.OrdinalIgnoreCase));
        }
        static UIElement ComGroup(string label,DataGrid table){
            var panel=new DockPanel();
            var heading=new TextBlock{Text=label,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,3,0,7)};
            DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);panel.Children.Add(table);
            return panel;
        }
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
                if(!closing)comReadStatus.Text="COM listesi okunamadı: "+e.Message;
            }finally{comScanning=false;}
        }
    }
}
