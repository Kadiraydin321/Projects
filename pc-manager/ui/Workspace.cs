using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCManager {
    // Trusted modules are composed here at build time. No third-party DLL loading.
    sealed class WorkspaceModule {
        public string Id {get;}
        public string Title {get;}
        public string Summary {get;}
        public string Group {
            get {
                switch(Id){
                    case "dashboard":return "BİLGİSAYAR";
                    case "ethernet":return "AĞ VE CİHAZLAR";
                    case "scpi":return "RF VE ÖLÇÜM";
                    case "compare":return "DOSYALAR";
                    default:return null;
                }
            }
        }
        public Func<UIElement> BuildView {get;}
        public Func<Task> OnActivate {get;}
        public Func<Task> OnRefresh {get;}
        public bool RefreshWhenHidden {get;}
        public WorkspaceModule(string id,string title,string summary,Func<UIElement> buildView,
            Func<Task> onActivate=null,Func<Task> onRefresh=null,bool refreshWhenHidden=false){
            Id=id;Title=title;Summary=summary;BuildView=buildView;
            OnActivate=onActivate;OnRefresh=onRefresh;RefreshWhenHidden=refreshWhenHidden;
        }
    }
    sealed partial class Screen {
        readonly List<WorkspaceModule> modules=new List<WorkspaceModule>();
        bool workspaceLoaded;
        readonly HashSet<WorkspaceModule> readyModules=new HashSet<WorkspaceModule>();
        readonly HashSet<WorkspaceModule> refreshingModules=new HashSet<WorkspaceModule>();
        WorkspaceModule ActiveModule=>(tabs.SelectedItem as TabItem)?.Tag as WorkspaceModule;
        void RegisterModule(WorkspaceModule module){
            if(modules.Any(m=>m.Id==module.Id))throw new InvalidOperationException("Yinelenen modül kimliği: "+module.Id);
            var tab=new TabItem{Tag=module};
            tab.Header=WorkspaceHeader(module,tab);
            System.Windows.Automation.AutomationProperties.SetName(tab,module.Title);
            tab.ToolTip=module.Summary;
            modules.Add(module);tabs.Items.Add(tab);
        }
        static UIElement WorkspaceHeader(WorkspaceModule module,TabItem tab){
            var panel=new StackPanel{Orientation=Orientation.Horizontal};
            var glyph=WorkspaceIcon(module.Id,16);
            glyph.Margin=new Thickness(0,0,10,0);
            var caption=new TextBlock{Text=module.Title,VerticalAlignment=VerticalAlignment.Center};
            // Use an explicit source: these header elements are created in code, outside a XAML namescope.
            glyph.SetBinding(Shape.StrokeProperty,new Binding(nameof(TextBlock.Foreground)){Source=caption});
            var ink=new Style(typeof(TextBlock));
            ink.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("NavText")));
            var chosen=new DataTrigger{Binding=new Binding(nameof(TabItem.IsSelected)){Source=tab},Value=true};
            chosen.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("NavSelectedText")));
            ink.Triggers.Add(chosen);
            caption.Style=ink;panel.Children.Add(glyph);panel.Children.Add(caption);
            return panel;
        }
        static Path WorkspaceIcon(string id,double size){
            string path;
            switch(id){
                case "storage-scan":path="M2,5 H8 L10,7 H16 V15 H2 Z M6,12 H12";break;
                case "inventory":path="M4,2 H14 V16 H4 Z M6,5 H12 M6,8 H12 M6,11 H10";break;
                case "dashboard":path="M1,1 H7 V7 H1 Z M11,1 H17 V7 H11 Z M1,11 H7 V17 H1 Z M11,11 H17 V17 H11 Z";break;
                case "ethernet":path="M1,2 H17 V12 H1 Z M9,12 V16 M5,16 H13 M4,9 H14";break;
                case "ping":path="M1,9 H4 L6.5,4 10,14 13,7 15,9 H17";break;
                case "usb":path="M9,17 V3 M6,5 L9,2 12,5 M9,13 L4,9 V6 M9,11 L14,7 M13,5 H15 V7 H13 Z";break;
                case "com":path="M1,5 H17 L15,13 H3 Z M5,8 H5.2 M9,8 H9.2 M13,8 H13.2 M7,10.5 H7.2 M11,10.5 H11.2";break;
                case "scpi":path="M4,4 H14 V14 H4 Z M7,7 H11 V11 H7 Z M7,1 V4 M11,1 V4 M7,14 V17 M11,14 V17 M1,7 H4 M1,11 H4 M14,7 H17 M14,11 H17";break;
                case "cable-loss":path="M2,13 H5 L8,6 11,10 16,4 M14,4 H16 V6 M2,3 V16 H16";break;
                case "touchstone":path="M2,16 H16 M2,16 V2 M4,7 L7,8 10,13 13,5 16,6";break;
                case "rf-calculator":path="M1,15 H17 M3,2 H15 V12 H3 Z M5,8 H7 L9,5 11,9 13,7";break;
                case "measurement":path="M2,2 V16 H17 M5,12 L9,7 12,10 16,4";break;
                case "compare":path="M2,4 H16 M5,1 L2,4 5,7 M2,12 H16 M13,9 L16,12 13,15";break;
                case "lan-share":path="M3,10 V16 H15 V10 M9,13 V2 M5,6 L9,2 13,6";break;
                default:path="M2,2 H16 V16 H2 Z";break;
            }
            return new Path{Data=Geometry.Parse(path),Stretch=Stretch.Uniform,Width=size,Height=size,
                StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,
                SnapsToDevicePixels=true};
        }
        void OpenWorkspace(string id){
            foreach(TabItem t in tabs.Items)if(t.Tag is WorkspaceModule m&&m.Id==id){tabs.SelectedItem=t;break;}
        }
        void RegisterBuiltInModules(){
            RegisterModule(new WorkspaceModule("dashboard","Genel bakış","Windows oturumu, kaynak kullanımı ve ağ durumu.",BuildDashboard,RefreshDashboard,RefreshDashboard));
            RegisterModule(new WorkspaceModule("inventory","Sistem envanteri","Windows, donanım ve yerel disk bilgilerini gör; istersen metin raporu kaydet.",BuildSystemInventory));
            RegisterModule(new WorkspaceModule("storage-scan","Klasör boyutu","Yerel bir klasörde en çok alan kullanan alt klasör ve dosyaları gör.",BuildStorageScan));
            RegisterModule(new WorkspaceModule("ethernet","Ethernet","Adaptörünü seç; kayıtlı ve etkin IP adreslerini ayrı gör.",BuildEthernet,
                ()=>SelectedEthernet==null?LoadEthernet(null):RefreshEthernetLive(),RefreshEthernetLive));
            RegisterModule(new WorkspaceModule("ping","Cihaz izleme","Cihaz ekle, aramayla bul ve ping durumunu izle.",BuildPing,
                onActivate:LoopPing,onRefresh:LoopPing,refreshWhenHidden:true));
            RegisterModule(new WorkspaceModule("usb","USB Portları","Bağlı aygıtı adına, portuna veya VID:PID değerine göre bul.",BuildUsb,LoadUsb,LoadUsb));
            RegisterModule(new WorkspaceModule("com","COM Portları","Bağlı seri portları ve NPort IP eşleşmelerini gör.",BuildCom,LoadCom,LoadCom,true));
            RegisterModule(new WorkspaceModule("scpi","Keysight simülatörü","Modeli seç, yerelde başlat ve VISA adresini kopyala.",BuildScpi,LoadScpi,LoadScpi));
            RegisterModule(new WorkspaceModule("measurement","Ölçüm grafiği","Excel’den PA 1 ve PA 2 verilerini aç, dinamik alana göre görüntüle.",BuildMeasurement));
            RegisterModule(new WorkspaceModule("rf-calculator","RF hesaplayıcı","Güç, VSWR ve kablo gecikmesini çevrimdışı hesapla.",BuildRfCalculator));
            RegisterModule(new WorkspaceModule("touchstone","Touchstone","Tek veya iki portlu ölçüm dosyalarını aç ve S-parametrelerini çiz.",BuildTouchstone));
            RegisterModule(new WorkspaceModule("cable-loss","Kablo kaybı","XML’deki frekans ve kayıp ölçümlerini grafik ve tablo olarak aç.",BuildCableLoss));
            RegisterModule(new WorkspaceModule("compare","Karşılaştırma","İki dosyayı veya klasörü seç ya da sürükleyip bırak.",BuildComparison));
            RegisterModule(new WorkspaceModule("lan-share","Ağ paylaşımı","Dosyayı seç, yakındaki bilgisayara gönder.",BuildLanShare,RefreshLanOnOpen));
        }
        bool EnsureWorkspace(TabItem tab){
            if(!(tab?.Tag is WorkspaceModule m))return false;
            if(tab.Content!=null)return readyModules.Contains(m);
            try{
                tab.Content=m.BuildView();
                readyModules.Add(m);
                return true;
            }catch(Exception e){
                StartupReport.Record("page:"+m.Id,e);
                var message=new InlineNotice{Margin=new Thickness(16)};
                message.Error(m.Title+" açılamadı. Diğer araçları kullanmaya devam edebilirsin.");
                tab.Content=message;
                return false;
            }
        }
        void InitializeBackgroundWorkspaces(){
            if(closing)return;
            foreach(TabItem tab in tabs.Items){
                if(!(tab.Tag is WorkspaceModule m)||!m.RefreshWhenHidden)continue;
                EnsureWorkspace(tab);
            }
        }
        async Task ActivateModule(){
            var tab=tabs.SelectedItem as TabItem;
            var m=ActiveModule;
            SetSectionCopy();
            if(!workspaceLoaded||closing||!EnsureWorkspace(tab)||m?.OnActivate==null)return;
            await RefreshOne(m,m.OnActivate);
        }
        Task RefreshModules(){
            if(closing)return Task.CompletedTask;
            var current=ActiveModule;
            return Task.WhenAll(modules.Where(m=>readyModules.Contains(m)&&m.OnRefresh!=null&&(m==current||m.RefreshWhenHidden))
                .Select(m=>RefreshOne(m,m.OnRefresh)));
        }
        async Task RefreshOne(WorkspaceModule module,Func<Task> action){
            if(!refreshingModules.Add(module))return;
            try{await InvokeModule(module,action);}
            finally{refreshingModules.Remove(module);}
        }
        async Task InvokeModule(WorkspaceModule m,Func<Task> action){
            try{await action();}
            catch(Exception e){if(!closing&&ActiveModule==m)workspaceNotice.Error(m.Title+" yenilenemedi: "+e.Message);}
        }
    }
}
