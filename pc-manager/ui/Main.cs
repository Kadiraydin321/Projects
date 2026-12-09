using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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
    public sealed class Config {
        public string VnaHost {get;set;}
        public List<VnaTemplate> VnaTemplates {get;set;}=new List<VnaTemplate>();
        public string Appearance {get;set;} = "light";
        public bool PingPaused {get;set;}
        public bool LiveCableAutoPaused {get;set;}
        public string LiveCableLanGeneratorHost {get;set;}
        public int LiveCableLanGeneratorPort {get;set;}
        public string LiveCableLanGeneratorIdentity {get;set;}
        public List<Device> Devices {get;set;} = new List<Device>();
        public List<Ipv4DeviceTemplate> DeviceTemplates {get;set;} = new List<Ipv4DeviceTemplate>();
        public List<MacTemplate> MacTemplates {get;set;} = new List<MacTemplate>();
    }
    sealed partial class Screen : Window {
        readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
        readonly string dataFolder;
        readonly JavaScriptSerializer serializer=new JavaScriptSerializer();
        Config cfg;
        readonly TabControl tabs=new TabControl();
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
        readonly ComboBox theme=new ComboBox {MinWidth=120};
        readonly DockPanel root=new DockPanel {Margin=new Thickness(15)};
        bool closing=false;
        public Screen(bool openUpdate=false){
            Title="PC Manager"; Icon=Brand.Icon(); Width=1110; Height=720; MinWidth=750; MinHeight=540;
            dataFolder=File.Exists(Path.Combine(folder,".pcmanager-installed"))
                ?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.Create),"PC Manager")
                :folder;
            cfg=ReadConfig();
            foreach(var item in new[]{"Açık tema","Koyu tema"})theme.Items.Add(item);
            BuildChrome();
            RegisterBuiltInModules();
            tabs.SelectedIndex=0;
            Content=root;SetSectionCopy();PaintTheme();
            EnsureWorkspace(tabs.SelectedItem as TabItem);
            theme.SelectionChanged+=(s,e)=>{cfg.Appearance=theme.SelectedIndex==1?"dark":"light";PaintTheme();themeNotice.Text="";SaveConfig(themeNotice);};
            timer.Tick+=async (s,e)=>{UpdateAdminButton();await RefreshModules();};
            tabs.SelectionChanged+=async (s,e)=>{if(e.Source==tabs)await ActivateModule();};
            ContentRendered+=async(s,e)=>{
                if(workspaceLoaded||closing)return;
                workspaceLoaded=true;
                // Give the shell a first frame before initializing serial-port/ping
                // views or starting periodic discovery on a clean launch.
                _=Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{
                    if(closing)return;
                    InitializeBackgroundWorkspaces();
                    timer.Start();
                }));
                await ActivateModule();
                if(openUpdate&&!closing)OpenUpdater();
            };
            Closed+=(s,e)=>{closing=true;timer.Stop();pingRun.SetRunning(false);compareCancel?.Cancel();StopLanShare();};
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
        static TextBlock SectionTitle(string value,bool first=false){
            var title=new TextBlock{Text=value,FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,first?0:10,0,5)};
            title.SetResourceReference(TextBlock.ForegroundProperty,"PingInk");
            return title;
        }
        static void Field(StackPanel section,string label,Control box){
            var caption=new TextBlock{Text=label,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,7,0,4)};
            caption.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            System.Windows.Automation.AutomationProperties.SetLabeledBy(box,caption);
            section.Children.Add(caption);
            box.Margin=new Thickness(0,0,0,4);section.Children.Add(box);
        }
        static TextBlock Note(string value)=>new TextBlock {Text=value,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,5)};
        static WrapPanel Buttons()=>new WrapPanel {Margin=new Thickness(0,8,0,5)};
        static Button Add(WrapPanel parent,string name,RoutedEventHandler click){
            var b=new Button {Content=NeedsAdminButton(name)?name+" (Yönetici)":name,Margin=new Thickness(0,0,8,6)};
            if(NeedsAdminButton(name)){
                const string warning="Bu düğme Windows yönetici izni gerektirir.";
                b.ToolTip=warning;
                System.Windows.Automation.AutomationProperties.SetHelpText(b,warning);
            }
            if(new[]{"Uygula","Ekle","Seçiliye 4 ping","Sunucuyu başlat","Klasörleri karşılaştır","İçeriği karşılaştır"}.Contains(name))
                b.Tag="primary";
            b.Click+=click;parent.Children.Add(b);return b;
        }
        static IEnumerable<string> Lines(string s)=>s.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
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
        Task<bool> Elevated(string[] args){
            var active=sessionAdmin;
            return Task.Run(()=>{
                if(appIsAdmin){AdminSession.Execute(args);return true;}
                if(active?.Alive==true){active.Send(args);return true;}
                // Use the same authenticated helper for a single action. Errors
                // come back to its control rather than a separate process popup.
                using(var once=AdminSession.Open()){once.Send(args);return true;}
            });
        }
        Config ReadConfig(){
            try{
                string p=Path.Combine(dataFolder,"ayarlar.json");
                if(!File.Exists(p))return new Config();
                var x=serializer.Deserialize<Config>(File.ReadAllText(p))??new Config();
                x.Devices=(x.Devices??new List<Device>()).Where(d=>d!=null && !string.IsNullOrEmpty(d.Address)).ToList();
                x.DeviceTemplates=DevicePackage.NormalizeTemplates(x.DeviceTemplates);
                x.MacTemplates=MacTemplate.NormalizeTemplates(x.MacTemplates);
                foreach(var d in x.Devices){d.State="Ölçülmedi";d.Latency=null;d.ObservedMac=null;}
                return x;
            } catch(Exception) {return new Config();}
        }
        bool SaveConfig(TextBlock msg,Device original=null,Device replacement=null){
            try{
                var save=new Config{VnaHost=cfg.VnaHost,VnaTemplates=cfg.VnaTemplates,Appearance=cfg.Appearance,PingPaused=cfg.PingPaused,LiveCableAutoPaused=cfg.LiveCableAutoPaused,LiveCableLanGeneratorHost=cfg.LiveCableLanGeneratorHost,LiveCableLanGeneratorPort=cfg.LiveCableLanGeneratorPort,LiveCableLanGeneratorIdentity=cfg.LiveCableLanGeneratorIdentity,DeviceTemplates=DevicePackage.NormalizeTemplates(cfg.DeviceTemplates),MacTemplates=MacTemplate.NormalizeTemplates(cfg.MacTemplates),Devices=cfg.Devices.Select(x=>ReferenceEquals(x,original)&&replacement!=null?replacement:x).Select(x=>new Device{Name=x.Name,Address=x.Address,Mac=x.Mac}).ToList()};
                Directory.CreateDirectory(dataFolder);
                string p=Path.Combine(dataFolder,"ayarlar.json"),t=p+".tmp";
                File.WriteAllText(t,serializer.Serialize(save),new UTF8Encoding(false));
                if(File.Exists(p))File.Replace(t,p,null);else File.Move(t,p);
                return true;
            }catch(Exception e){
                if(msg is InlineNotice notice)notice.Error("Ayarlar kaydedilemedi: "+e.Message);
                else msg.Text="Ayarlar kaydedilemedi: "+e.Message;
                return false;
            }
        }
    }
    static class Entry {
        [STAThread] public static int Main(string[] args){
            // Keep WPF and newer framework methods out of the preflight JIT path.
            int runtime=RuntimeCompatibility.Check();
            if(args.Length==1&&args[0]=="--runtime-check")return runtime;
            if(runtime!=0){
                if(args.Length==0||args.Length==1&&args[0]=="--update")RuntimeCompatibility.ShowProblem(runtime);
                return runtime;
            }
            return RunChecked(args);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int RunChecked(string[] args){
            if(args.Length>0&&args[0]=="--admin-session")return AdminSession.Run(args);
            if(args.Length>0&&args[0]=="--scpi-worker")return ScpiPlatform.RunWorker(args.Skip(1).ToArray());
            if(args.Length>0&&args[0]==DeviceFirewall.Command)return DeviceFirewall.Run(args);
            if(args.Length>0&&args[0]==FtpFirewallPlatform.Command)return FtpFirewallPlatform.Run(args);
            if(args.Length>0&&args[0]==AdapterFirewallPlatform.Command)return AdapterFirewallPlatform.Run(args);
            if(args.Length>0&&args[0]==DashboardAdminGrant.Command)return DashboardAdminGrant.Run(args);
            if(args.Length>0&&(args[0]=="--dashboard-firewall-private"||args[0]==DashboardPlatform.AllFirewallCommand))return DashboardPlatform.RunFirewall(args);
            if(args.Length==1&&args[0]=="--update-download")return UpdateCommand.DownloadOnly();
            bool openUpdate=args.Length==1&&args[0]=="--update";
            if(args.Length!=0&&!openUpdate)return 2;
            var app=new Application();
            bool firstFrame=false;
            app.DispatcherUnhandledException+=(sender,e)=>{
                if(firstFrame)return;
                e.Handled=true;
                StartupReport.Show(e.Exception);
                app.Shutdown(1);
            };
            try{
                var screen=new Screen(openUpdate);
                screen.ContentRendered+=(s,e)=>firstFrame=true;
                return app.Run(screen);
            }catch(Exception e){
                if(firstFrame)throw;
                StartupReport.Show(e);
                return 1;
            }
        }
    }
}
