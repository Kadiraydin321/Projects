using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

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
            var tab=new TabItem{Header=module.Title,Content=module.BuildView(),Tag=module};
            modules.Add(module);tabs.Items.Add(tab);
        }
        void RegisterBuiltInModules(){
            RegisterModule(new WorkspaceModule("dashboard","Dashboard","Sistem bilgilerini ve kaynak kullanımını tek ekranda izle.",BuildDashboard,RefreshDashboard,RefreshDashboard));
            RegisterModule(new WorkspaceModule("ethernet","Ethernet","Kayıtlı ve anlık IPv4 adreslerini, ayrıca adaptör hızını yönet.",BuildEthernet,
                ()=>SelectedEthernet==null?LoadEthernet(null):RefreshEthernetLive(),RefreshEthernetLive));
            RegisterModule(new WorkspaceModule("ping","Cihaz izleme","IPv4 cihazlarını listele ve ping yanıtlarını izle.",BuildPing,
                onRefresh:()=>watch.IsChecked==true?LoopPing():Task.CompletedTask,refreshWhenHidden:true));
            RegisterModule(new WorkspaceModule("usb","USB Portları","Yalnızca aygıt takılı USB portlarını incele.",BuildUsb,LoadUsb,LoadUsb));
            RegisterModule(new WorkspaceModule("com","COM Portları","Seri portların bağlanma ve ayrılma olaylarını canlı izle.",BuildCom,LoadCom,LoadCom,true));
            RegisterModule(new WorkspaceModule("scpi","Keysight simülatörü","Yerel ağda ya da yalnızca bu bilgisayarda bir SCPI cihazı simüle et.",BuildScpi,LoadScpi,LoadScpi));
            RegisterModule(new WorkspaceModule("compare","Karşılaştırma","Klasörlerde tarihleri, dosyalarda içeriği ve hex farklarını karşılaştır.",BuildComparison));
            RegisterModule(new WorkspaceModule("lan-share","Ağ paylaşımı","Aynı yerel ağdaki PC Manager kullanıcılarına onaylı ve şifreli dosya gönder.",BuildLanShare));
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
            catch(Exception e){if(!closing)workspaceNotice.Text=m.Title+": "+e.Message;}
        }
    }
}
