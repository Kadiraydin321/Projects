using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PCManager {
    // Trusted modules are composed here at build time. No third-party DLL loading.
    sealed class WorkspaceModule {
        public string Id {get;}
        public string Title {get;}
        public string Summary {get;}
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
        readonly HashSet<WorkspaceModule> refreshingModules=new HashSet<WorkspaceModule>();
        WorkspaceModule ActiveModule=>(tabs.SelectedItem as TabItem)?.Tag as WorkspaceModule;
        void RegisterModule(WorkspaceModule module){
            if(modules.Any(m=>m.Id==module.Id))throw new InvalidOperationException("Yinelenen modül kimliği: "+module.Id);
            var tab=new TabItem{Content=module.BuildView(),Tag=module};
            tab.Header=WorkspaceHeader(module,tab);
            System.Windows.Automation.AutomationProperties.SetName(tab,module.Title);
            tab.ToolTip=module.Summary;
            modules.Add(module);tabs.Items.Add(tab);
        }
        static UIElement WorkspaceHeader(WorkspaceModule module,TabItem tab){
            string icon;
            switch(module.Id){
                case "dashboard":icon="\uE80F";break;
                case "ethernet":icon="\uE839";break;
                case "ping":icon="\uE9D9";break;
                case "usb":icon="\uE88E";break;
                case "com":icon="\uE968";break;
                case "scpi":icon="\uE950";break;
                case "measurement":icon="\uE9D9";break;
                case "compare":icon="\uE8FD";break;
                case "lan-share":icon="\uE72D";break;
                default:icon="\uE712";break;
            }
            var panel=new StackPanel{Orientation=Orientation.Horizontal};
            var glyph=new TextBlock{Text=icon,FontFamily=new FontFamily("Segoe MDL2 Assets"),
                FontSize=15,Width=19,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center};
            var caption=new TextBlock{Text=module.Title,VerticalAlignment=VerticalAlignment.Center};
            var ink=new Style(typeof(TextBlock));
            ink.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("NavText")));
            var chosen=new DataTrigger{Binding=new Binding(nameof(TabItem.IsSelected)){Source=tab},Value=true};
            chosen.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("NavSelectedText")));
            ink.Triggers.Add(chosen);
            foreach(var label in new[]{glyph,caption}){label.Style=ink;panel.Children.Add(label);}
            return panel;
        }
        void OpenWorkspace(string id){
            foreach(TabItem t in tabs.Items)if(t.Tag is WorkspaceModule m&&m.Id==id){tabs.SelectedItem=t;break;}
        }
        void RegisterBuiltInModules(){
            RegisterModule(new WorkspaceModule("dashboard","Genel bakış","Windows oturumu, kaynak kullanımı ve ağ durumu.",BuildDashboard,RefreshDashboard,RefreshDashboard));
            RegisterModule(new WorkspaceModule("ethernet","Ethernet","Adaptörünü seç; kayıtlı ve etkin IP adreslerini ayrı gör.",BuildEthernet,
                ()=>SelectedEthernet==null?LoadEthernet(null):RefreshEthernetLive(),RefreshEthernetLive));
            RegisterModule(new WorkspaceModule("ping","Cihaz izleme","Cihaz ekle, aramayla bul ve ping durumunu izle.",BuildPing,
                onActivate:LoopPing,onRefresh:LoopPing,refreshWhenHidden:true));
            RegisterModule(new WorkspaceModule("usb","USB Portları","Bağlı aygıtı adına, portuna veya VID:PID değerine göre bul.",BuildUsb,LoadUsb,LoadUsb));
            RegisterModule(new WorkspaceModule("com","COM Portları","Bağlı seri portları ve NPort IP eşleşmelerini gör.",BuildCom,LoadCom,LoadCom,true));
            RegisterModule(new WorkspaceModule("scpi","Keysight simülatörü","Modeli seç, yerelde başlat ve VISA adresini kopyala.",BuildScpi,LoadScpi,LoadScpi));
            RegisterModule(new WorkspaceModule("measurement","Ölçüm grafiği","Excel’den PA 1 ve PA 2 verilerini aç, dinamik alana göre görüntüle.",BuildMeasurement));
            RegisterModule(new WorkspaceModule("compare","Karşılaştırma","İki dosyayı veya klasörü seç ya da sürükleyip bırak.",BuildComparison));
            RegisterModule(new WorkspaceModule("lan-share","Ağ paylaşımı","Dosyayı seç, yakındaki bilgisayara gönder.",BuildLanShare,RefreshLanOnOpen));
        }
        async Task ActivateModule(){
            var m=ActiveModule;
            SetSectionCopy();
            if(!workspaceLoaded||closing||m?.OnActivate==null)return;
            await InvokeModule(m,m.OnActivate);
        }
        Task RefreshModules(){
            if(closing)return Task.CompletedTask;
            var current=ActiveModule;
            return Task.WhenAll(modules.Where(m=>m.OnRefresh!=null&&(m==current||m.RefreshWhenHidden))
                .Select(RefreshOne));
        }
        async Task RefreshOne(WorkspaceModule module){
            if(!refreshingModules.Add(module))return;
            try{await InvokeModule(module,module.OnRefresh);}
            finally{refreshingModules.Remove(module);}
        }
        async Task InvokeModule(WorkspaceModule m,Func<Task> action){
            try{await action();}
            catch(Exception e){if(!closing&&ActiveModule==m)workspaceNotice.Error(m.Title+" yenilenemedi: "+e.Message);}
        }
    }
}
