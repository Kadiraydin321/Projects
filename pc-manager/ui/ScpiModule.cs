using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCManager {
    sealed partial class Screen {
        sealed class ScpiRow : INotifyPropertyChanged {
            internal ScpiProfile Profile {get; private set;}
            internal ScpiState Active;
            internal string Busy;
            internal string Error;
            internal string TestResult;
            internal bool Testing;
            internal int Revision;
            internal ScpiRow(ScpiProfile profile){Profile=profile;}
            public string Name=>Profile.Name;
            public string Model=>Profile.Configuration.Model.Id;
            public string Endpoint=>Active!=null?ScpiEndpoint(Active):
                Profile.Configuration.AutoPort?Profile.Configuration.Host+" · Otomatik":ScpiEndpoint(Profile.Configuration);
            public string State=>Busy??(Active!=null?"Çalışıyor":Error!=null?"Kontrol gerekli":"Duruyor");
            public string Detail=>Error??"";
            public bool CanStart=>Busy==null&&Active==null;
            public bool CanStop=>Busy==null&&Active!=null;
            public event PropertyChangedEventHandler PropertyChanged;
            internal void Replace(ScpiProfile profile){Profile=profile;Notify();}
            internal void Notify(){PropertyChanged?.Invoke(this,new PropertyChangedEventArgs("")); }
        }
        readonly ObservableCollection<ScpiRow> simRows=new ObservableCollection<ScpiRow>();
        readonly ComboBox simModel=new ComboBox{MinWidth=160};
        readonly TextBox simName=new TextBox{MaxLength=64},simIp=new TextBox{Text="127.0.0.1",MaxLength=15},simPort=new TextBox{Text="5025",MaxLength=5};
        readonly TextBox simTraffic=new TextBox{FontFamily=new FontFamily("Consolas"),IsReadOnly=true,AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,MinHeight=115};
        readonly CheckBox simFollow=new CheckBox{Content="Sona otomatik kaydır",IsChecked=true,Margin=new Thickness(0,0,0,6)};
        readonly TextBlock simSummary=Note(""),simNotification=Note(""),simTrafficTitle=Note(""),simNetworkHint=Note(""),simLastTest=Note("");
        readonly DispatcherTimer simLogTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};
        DataGrid simList;
        Button simSave,simRemove,simProbe,simCopyEndpoint,simCopyIp,simCopyVisa;
        readonly TextBlock simCopyNotice=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        bool simLoaded,simPolling,simSaving,simReadingTraffic;
        ScpiRow SimSelection=>simList?.SelectedItem as ScpiRow;
        static void ScpiAutomationName(DependencyObject item,string title)=>System.Windows.Automation.AutomationProperties.SetName(item,title);

        UIElement BuildScpi(){
            simModel.ItemsSource=ScpiPlatform.Models;simModel.SelectedIndex=0;
            var panel=Section();
            panel.Children.Add(Note("Modelini seç, sunucuyu ekle ve başlat. Program boş portu otomatik seçer; aynı IP ile birden fazla cihaz çalışabilir."));
            var fields=new WrapPanel();
            AddScpiField(fields,"Sunucu adı (isteğe bağlı)",simName,155);
            AddScpiField(fields,"Keysight modeli",simModel,190);
            AddServerIpOptions(fields,panel);
            var actions=Buttons();panel.Children.Add(actions);
            Add(actions,"Sunucu ekle ve başlat",async (s,e)=>await SaveScpi(true)).Tag="primary";
            simSave=Add(actions,"Seçiliyi kaydet",async (s,e)=>await SaveScpi(false));
            simRemove=Add(actions,"Seçiliyi sil",async (s,e)=>await RemoveScpi());
            Add(actions,"Listeyi yenile",async (s,e)=>{await RefreshServerIpOptions();await LoadScpi();});
            panel.Children.Add(simNotification);
            simList=Table(new[]{"Sunucu|Name","Model|Model","IPv4:port|Endpoint","Durum|State"});
            simList.MinHeight=115;simList.MaxHeight=240;
            simList.ItemsSource=simRows;simList.SelectionMode=DataGridSelectionMode.Single;
            simList.Columns.Add(ScpiActionColumn("Başlat","CanStart",false));
            simList.Columns.Add(ScpiActionColumn("Durdur","CanStop",true));
            simList.SelectionChanged+=(s,e)=>SelectScpiRow();
            ScpiAutomationName(simList,"Keysight sunucuları");
            panel.Children.Add(simList);
            var copyActions=Buttons();panel.Children.Add(copyActions);
            simCopyIp=Add(copyActions,"Yalnız IP kopyala",async(s,e)=>await CopyScpiAddress(0));
            simCopyEndpoint=Add(copyActions,"IP:Port kopyala",async(s,e)=>await CopyScpiAddress(1));
            simCopyVisa=Add(copyActions,"VISA adresini kopyala",async(s,e)=>await CopyScpiAddress(2));
            simCopyEndpoint.ToolTip="Örnek: 127.0.0.3:5025";
            simCopyVisa.ToolTip="Örnek: TCPIP0::127.0.0.3::5025::SOCKET";
            copyActions.Children.Add(simCopyNotice);
            panel.Children.Add(simSummary);
            panel.Children.Add(simNetworkHint);
            var diagnostics=Buttons();panel.Children.Add(diagnostics);
            directScpiSelected=Add(diagnostics,"Seçili cihaza bağlan",async(s,e)=>await ConnectSelectedScpi());
            directScpiSelected.Tag="primary";
            simProbe=Add(diagnostics,"Bağlantıyı test et (*IDN?)",async (s,e)=>await ProbeSelectedScpi());
            panel.Children.Add(simLastTest);
            panel.Children.Add(BuildDirectScpi());
            panel.Children.Add(simTrafficTitle);
            panel.Children.Add(simFollow);
            simFollow.Checked+=(s,e)=>{simTraffic.ScrollToEnd();};
            panel.Children.Add(simTraffic);
            panel.Children.Add(Note("RX: istemci → sunucu. TX: sunucu → istemci. Her satırda kaynak adres solda, hedef adres sağda. Çok uzun mesajlar kısaltılır; her sunucu için yalnızca yakın geçmiş tutulur. Bu, gerçek cihazı veya RF çıkışını yönetmez."));
            RenderScpiSelection();
            var view=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            simLogTimer.Tick+=async(s,e)=>await RefreshSelectedScpiTraffic();
            view.IsVisibleChanged+=(s,e)=>{if(view.IsVisible){simLogTimer.Start();_ = RefreshServerIpOptions();}else simLogTimer.Stop();};
            return view;
        }
        async Task RefreshSelectedScpiTraffic(){
            var row=SimSelection;
            if(simReadingTraffic||row==null)return;
            simReadingTraffic=true;
            try{
                var id=row.Profile.Id;
                var traffic=await Task.Run(()=>ScpiPlatform.Traffic(id));
                if(row==SimSelection&&simTraffic.Text!=traffic){
                    var scroll=simTraffic.VerticalOffset;
                    simTraffic.Text=traffic;
                    if(simFollow.IsChecked==true)simTraffic.ScrollToEnd();else simTraffic.ScrollToVerticalOffset(scroll);
                }
            }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
            finally{simReadingTraffic=false;}
        }
        void AddScpiField(WrapPanel parent,string title,Control control,double width){
            var column=new StackPanel{Width=width,Margin=new Thickness(0,0,8,0)};
            ScpiAutomationName(control,title);Field(column,title,control);parent.Children.Add(column);
        }
        DataGridTemplateColumn ScpiActionColumn(string title,string enabled,bool stop){
            var element=new FrameworkElementFactory(typeof(Button));
            element.SetValue(ContentControl.ContentProperty,title);
            element.SetValue(FrameworkElement.MarginProperty,new Thickness(2));
            element.SetValue(Control.PaddingProperty,new Thickness(4,0,4,0));
            element.SetBinding(UIElement.IsEnabledProperty,new Binding(enabled));
            element.AddHandler(Button.ClickEvent,new RoutedEventHandler(async (s,e)=>{
                if((s as FrameworkElement)?.DataContext is ScpiRow row){
                    simList.SelectedItem=row;e.Handled=true;await ChangeScpi(row,stop);
                }
            }));
            return new DataGridTemplateColumn{Header=title,Width=new DataGridLength(82),CellTemplate=new DataTemplate {VisualTree=element}};
        }
        void SelectScpiRow(){
            var row=SimSelection;
            if(row!=null){
                var value=row.Profile.Configuration;
                simName.Text=row.Profile.Name;simModel.SelectedItem=value.Model;
                simIp.Text=value.Host;localScpiAddresses.SelectedItem=value.Host;
                simAutoPort.IsChecked=value.AutoPort;
                simPort.Text=(value.AutoPort?ScpiIpClient.DefaultPort:value.Port).ToString(CultureInfo.InvariantCulture);
            }
            simTraffic.Text="";simCopyNotice.Text="";RenderScpiSelection();
        }
        void RenderScpiSelection(){
            var row=SimSelection;
            if(simSave!=null)simSave.IsEnabled=row!=null&&row.Busy==null&&row.Active==null&&!simSaving;
            if(simRemove!=null)simRemove.IsEnabled=row!=null&&row.Busy==null&&row.Active==null&&!simSaving;
            simTrafficTitle.Text=row==null?"Mesaj takibi: listeden bir sunucu seç.":"Mesaj takibi · "+row.Name;
            bool running=row?.Active!=null&&row.Busy==null;
            if(simProbe!=null)simProbe.IsEnabled=running&&!row.Testing;
            bool hasEndpoint=row!=null&&(row.Active!=null||!row.Profile.Configuration.AutoPort)&&row.Busy==null;
            if(simCopyEndpoint!=null)simCopyEndpoint.IsEnabled=hasEndpoint;
            if(simCopyIp!=null)simCopyIp.IsEnabled=row!=null;
            if(simCopyVisa!=null)simCopyVisa.IsEnabled=hasEndpoint;
            RenderDirectScpi();
            simLastTest.Text=row?.TestResult??"";
            if(row==null){
                simSummary.Text=simRows.Count==0?"Henüz sunucu yok. Bir model seç ve Sunucu ekle ve başlat’a bas.":"";
                simNetworkHint.Text="";return;
            }
            var endpoint=row.Active??row.Profile.Configuration;
            if(endpoint.AutoPort){
                simSummary.Text="Seçili: "+row.Name+" · "+endpoint.Model.Id+" · "+row.State+
                    (row.Error==null?"":"\n"+row.Error)+"\nBaşlatınca port ve kopyalanabilir adres burada görünür.";
                simNetworkHint.Text="";return;
            }
            var target=ScpiEndpoint(endpoint);
            simSummary.Text="Seçili sunucu: "+target+"  ·  "+endpoint.Model.Id+"  ·  "+row.State+
                (row.Error==null?"":"\n"+row.Error)+"\nVISA: "+ScpiVisa(endpoint);
            simNetworkHint.Text=System.Net.IPAddress.IsLoopback(System.Net.IPAddress.Parse(endpoint.Host))
                ?"Bu adres yalnızca bu bilgisayarda çalışır. Başka bir bilgisayardan bağlanmak için etkin ağ IP’sini seç."
                :"Başka bir bilgisayarda IP:Port veya VISA adresini kullan; tek başına IP cihazı ayırt etmez.";
        }
        static string ScpiEndpoint(ScpiState value)=>value.Host+":"+value.Port.ToString(CultureInfo.InvariantCulture);
        static string ScpiVisa(ScpiState value)=>"TCPIP0::"+value.Host+"::"+value.Port.ToString(CultureInfo.InvariantCulture)+"::SOCKET";
        async Task CopyScpiAddress(int format){
            var row=SimSelection;
            if(row==null)return;
            var endpoint=row.Active??row.Profile.Configuration;
            if(format!=0&&endpoint.AutoPort)return;
            var address=format==2?ScpiVisa(endpoint):format==1?ScpiEndpoint(endpoint):endpoint.Host;
            for(int attempt=0;attempt<3;attempt++){
                try{
                    Clipboard.SetDataObject(address,true);
                    if(row==SimSelection)simCopyNotice.Text="Kopyalandı: "+address;
                    return;
                }catch(System.Runtime.InteropServices.ExternalException){
                    if(attempt<2){await Task.Delay(65);if(closing||row!=SimSelection)return;}
                }
            }
            if(row==SimSelection)simCopyNotice.Text="Pano meşgul. Yeniden dene.";
        }
        async Task ProbeSelectedScpi(){
            var row=SimSelection;
            if(row?.Active==null||row.Busy!=null||row.Testing)return;
            var endpoint=row.Active;var id=row.Profile.Id;var rev=row.Revision;
            var target=ScpiEndpoint(endpoint);
            row.Testing=true;row.TestResult="Test ediliyor: "+target;RenderScpiSelection();
            try{
                var result=await Task.Run(()=>ScpiPlatform.TestIdentity(id,endpoint));
                var fields=result.Split(',');
                var model=fields.Length>1?fields[1].Trim():"tanınmadı";
                if(row.Revision==rev)row.TestResult=(string.Equals(model,endpoint.Model.Id,StringComparison.OrdinalIgnoreCase)?"Bağlantı doğrulandı":"Model uyuşmuyor")+
                    ": "+target+"  ·  Yanıt veren model: "+model+"\n*IDN? → "+result;
            }catch(Exception e){
                if(row.Revision==rev)row.TestResult="Bağlantı testi başarısız: "+target+"  ·  "+e.Message;
            }finally{row.Testing=false;RenderScpiSelection();}
        }
        async Task LoadScpi(){
            if(simList==null||simPolling)return;
            simPolling=true;
            try{
                if(!simLoaded){
                    var profiles=await Task.Run(()=>ScpiPlatform.LoadProfiles());
                    foreach(var profile in profiles)simRows.Add(new ScpiRow(profile));
                    simLoaded=true;
                    if(simList.SelectedItem==null&&simRows.Count>0)simList.SelectedIndex=0;
                }
                var schedule=simRows.Where(x=>x.Busy==null).Select(x=>new {Row=x,Id=x.Profile.Id,x.Revision}).ToArray();
                var states=await Task.Run(()=>schedule.Select(x=>{
                    try{return new {x.Row,x.Revision,Status=ScpiPlatform.Status(x.Id),Error=(string)null};}
                    catch(Exception e){return new {x.Row,x.Revision,Status=(ScpiState)null,Error=e.Message};}
                }).ToArray());
                foreach(var result in states){
                    if(result.Row.Revision!=result.Revision||result.Row.Busy!=null||!simRows.Contains(result.Row))continue;
                    if(result.Error==null)result.Row.Active=result.Status;
                    else if(result.Row.Error==null)result.Row.Error="Durum okunamadı: "+result.Error;
                    result.Row.Notify();
                }
                RenderScpiSelection();
            }catch(Exception e){simNotification.Text="Sunucu listesi okunamadı: "+e.Message;}
            finally{simPolling=false;}
        }
        string NewScpiName(string name,string model){
            string root=string.IsNullOrWhiteSpace(name)?model:name.Trim();
            var occupied=new HashSet<string>(simRows.Select(r=>r.Name),StringComparer.OrdinalIgnoreCase);
            if(!occupied.Contains(root))return root;
            for(int i=2;;i++){
                var suffix=" ("+i.ToString(CultureInfo.InvariantCulture)+")";
                var candidate=root.Substring(0,Math.Min(root.Length,64-suffix.Length)).TrimEnd()+suffix;
                if(!occupied.Contains(candidate))return candidate;
            }
        }
        async Task SaveScpi(bool add){
            if(simSaving)return;
            if(!simLoaded){await LoadScpi();if(!simLoaded){simNotification.Text="Liste okunmadan sunucu kaydedilemez.";return;}}
            if(simSaving)return;
            var row=add?null:SimSelection;
            if(!add&&(row==null||row.Busy!=null||row.Active!=null))return;
            ScpiProfile profile;
            try{
                var model=(simModel.SelectedItem as ScpiModel)?.Id;
                var chosenName=add?NewScpiName(simName.Text,model??"Sunucu"):simName.Text;
                profile=ScpiPlatform.Profile(row?.Profile.Id??Guid.NewGuid(),chosenName,simIp.Text,
                    add||simAutoPort.IsChecked==true?"0":simPort.Text,model);
                if(!profile.Configuration.AutoPort&&simRows.Any(x=>x!=row&&
                    (x.Profile.Configuration.Host==profile.Configuration.Host&&x.Profile.Configuration.Port==profile.Configuration.Port||
                     x.Active?.Host==profile.Configuration.Host&&x.Active.Port==profile.Configuration.Port)))
                    throw new InvalidOperationException("Bu IP ve port zaten kullanımda. Portu otomatik seç’i aç.");
            }catch(Exception e){simNotification.Text=e.Message;return;}
            simSaving=true;bool saved=false;
            if(row!=null){row.Revision++;row.Busy="Kaydediliyor…";row.Notify();}
            RenderScpiSelection();
            try{
                var profiles=simRows.Where(x=>x!=row).Select(x=>x.Profile).ToList();
                if(row==null)profiles.Add(profile);else profiles.Insert(simRows.IndexOf(row),profile);
                await Task.Run(()=>{
                    if(row!=null&&ScpiPlatform.Status(profile.Id)!=null)throw new InvalidOperationException("Önce bu sunucuyu durdur.");
                    ScpiPlatform.SaveProfiles(profiles);
                });
                if(row==null){row=new ScpiRow(profile);simRows.Add(row);}
                else row.Replace(profile);
                row.Error=null;simList.SelectedItem=row;
                simNotification.Text="Sunucu yapılandırması kaydedildi.";saved=true;
            }catch(Exception e){simNotification.Text="Kaydedilemedi: "+e.Message;}
            finally{if(row!=null){row.Busy=null;row.Notify();}simSaving=false;RenderScpiSelection();}
            if(saved&&add&&!closing)await ChangeScpi(row,false);
        }
        async Task RemoveScpi(){
            var row=SimSelection;
            if(simSaving||!simLoaded||row==null||row.Busy!=null||row.Active!=null)return;
            row.Busy="Siliniyor…";row.Revision++;row.Notify();simSaving=true;RenderScpiSelection();
            try{
                var profiles=simRows.Where(x=>x!=row).Select(x=>x.Profile).ToArray();
                await Task.Run(()=>{
                    if(ScpiPlatform.Status(row.Profile.Id)!=null)throw new InvalidOperationException("Çalışan sunucuyu önce durdur.");
                    ScpiPlatform.SaveProfiles(profiles);
                    ScpiPlatform.DeleteSavedTraffic(row.Profile.Id);
                });
                simRows.Remove(row);simNotification.Text="Sunucu listeden kaldırıldı.";
            }catch(Exception e){simNotification.Text="Silinemedi: "+e.Message;}
            finally{row.Busy=null;row.Notify();simSaving=false;RenderScpiSelection();}
        }
        async Task ChangeScpi(ScpiRow row,bool stop){
            if(row==null||row.Busy!=null||!simRows.Contains(row))return;
            var profile=row.Profile;
            row.Revision++;row.Error=null;row.TestResult=null;row.Busy=stop?"Durduruluyor…":"Başlatılıyor…";
            row.Notify();RenderScpiSelection();
            try{
                if(stop){
                    await Task.Run(()=>ScpiPlatform.Stop(profile.Id));row.Active=null;
                }else row.Active=await Task.Run(()=>ScpiPlatform.Start(profile.Id,profile.Configuration));
            }catch(Exception e){row.Error=(stop?"Durdurulamadı: ":"Başlatılamadı: ")+e.Message;}
            finally{
                row.Busy=null;row.Notify();RenderScpiSelection();await LoadScpi();
            }
        }
    }
}
