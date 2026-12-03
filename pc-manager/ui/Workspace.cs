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
        bool refreshingModules, workspaceLoaded;
        WorkspaceModule ActiveModule=>(tabs.SelectedItem as TabItem)?.Tag as WorkspaceModule;
        void RegisterModule(WorkspaceModule module){
            if(modules.Any(m=>m.Id==module.Id))throw new InvalidOperationException("Yinelenen modül kimliği: "+module.Id);
            var tab=new TabItem{Header=module.Title,Content=module.BuildView(),Tag=module};
            modules.Add(module);tabs.Items.Add(tab);
        }
        void RegisterBuiltInModules(){
            RegisterModule(new WorkspaceModule("ethernet","Ethernet","Fiziksel adaptörün IPv4, DHCP ve DNS ayarlarını yönet.",BuildEthernet,
                ()=>LoadEthernet((adapters.SelectedItem as Ethernet)?.Data[0])));
            RegisterModule(new WorkspaceModule("ping","Cihaz izleme","IPv4 cihazlarını listele ve ping yanıtlarını izle.",BuildPing,
                onRefresh:()=>watch.IsChecked==true?LoopPing():Task.CompletedTask,refreshWhenHidden:true));
            RegisterModule(new WorkspaceModule("usb","USB Portları","Fiziksel portları ve bağlı aygıtları incele.",BuildUsb,LoadUsb,LoadUsb));
            RegisterModule(new WorkspaceModule("scpi","Keysight simülatörü","Yerel ağda ya da yalnızca bu bilgisayarda bir SCPI cihazı simüle et.",BuildScpi,LoadScpi,LoadScpi));
            RegisterModule(new WorkspaceModule("compare","Karşılaştırma","Klasörlerde tarihleri, dosyalarda içeriği ve hex farklarını karşılaştır.",BuildComparison));
        }
        async Task ActivateModule(){
            var m=ActiveModule;
            SetSectionCopy();
            if(!workspaceLoaded||closing||m?.OnActivate==null)return;
            await InvokeModule(m,m.OnActivate);
        }
        async Task RefreshModules(){
            if(closing||refreshingModules)return;
            refreshingModules=true;
            try{
                var current=ActiveModule;
                await Task.WhenAll(modules.Where(m=>m.OnRefresh!=null&&(m==current||m.RefreshWhenHidden))
                    .Select(m=>InvokeModule(m,m.OnRefresh)));
            }finally{refreshingModules=false;}
        }
        async Task InvokeModule(WorkspaceModule m,Func<Task> action){
            try{await action();}
            catch(Exception e){if(!closing)workspaceNotice.Text=m.Title+": "+e.Message;}
        }
    }
}
