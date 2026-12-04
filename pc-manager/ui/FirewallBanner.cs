using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace PCManager {
    // A passive, read-only snapshot for the top-level banner while the dashboard is hidden.
    internal sealed class FirewallBannerReading {
        internal readonly int Active, Off;
        internal readonly bool Known;
        internal FirewallBannerReading(int active,int off,bool known=true){Active=active;Off=off;Known=known;}
        static object Property(object policy,string key,params object[] arguments)=>
            policy.GetType().InvokeMember(key,BindingFlags.GetProperty,null,policy,arguments);
        internal static FirewallBannerReading Read(){
            object policy=null;
            try{
                var type=Type.GetTypeFromProgID("HNetCfg.FwPolicy2",true);
                policy=Activator.CreateInstance(type);
                int active=(int)Property(policy,"CurrentProfileTypes"),off=0;
                foreach(int profile in FirewallProfilePlan.All)
                    if(!(bool)Property(policy,"FirewallEnabled",profile))off|=profile;
                return new FirewallBannerReading(active,off);
            }catch(Exception){
                return new FirewallBannerReading(0,0,false);
            }finally{
                if(policy!=null&&Marshal.IsComObject(policy))Marshal.ReleaseComObject(policy);
            }
        }
    }

    sealed partial class Screen {
        Border firewallBanner, dashboardFirewallCard;
        readonly TextBlock firewallBannerText=new TextBlock{TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.Bold,
            FontSize=14,VerticalAlignment=VerticalAlignment.Center};
        readonly Dictionary<int,TextBlock> dashboardFirewallProfiles=new Dictionary<int,TextBlock>();
        bool firewallBannerReading;
        FirewallBannerReading lastDashboardFirewall;

        UIElement BuildFirewallBanner(){
            var line=new DockPanel{LastChildFill=true};
            var action=new Button{Content="Güvenlik duvarı",VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(12,0,0,0),Padding=new Thickness(9,3,9,3)};
            action.Click+=(s,e)=>{
                OpenWorkspace("dashboard");
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                    new Action(()=>dashboardFirewallCard?.BringIntoView()));
            };
            AutomationProperties.SetName(action,"Genel bakışta güvenlik duvarı ayarlarına git");
            DockPanel.SetDock(action,Dock.Right);line.Children.Add(action);
            AutomationProperties.SetLiveSetting(firewallBannerText,AutomationLiveSetting.Assertive);
            line.Children.Add(firewallBannerText);
            firewallBanner=new Border{Child=line,Padding=new Thickness(12,7,10,7),BorderThickness=new Thickness(5,1,1,1),
                CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,0,9),Visibility=Visibility.Collapsed};
            firewallBanner.SetResourceReference(Border.BackgroundProperty,"FirewallAlertBackground");
            firewallBanner.SetResourceReference(Border.BorderBrushProperty,"FirewallAlertStroke");
            firewallBannerText.SetResourceReference(TextBlock.ForegroundProperty,"FirewallAlertText");

            // Reuse the application's existing timer. The visible dashboard
            // already reads the same profiles, so only query separately off-page.
            timer.Tick+=async(s,e)=>await RefreshHiddenFirewallBanner();
            return firewallBanner;
        }
        async Task RefreshHiddenFirewallBanner(){
            if(closing||firewallBannerReading||ActiveModule?.Id=="dashboard")return;
            firewallBannerReading=true;
            try{
                var snapshot=await Task.Run(FirewallBannerReading.Read);
                if(!closing&&ActiveModule?.Id!="dashboard")RenderFirewallBanner(snapshot);
            }finally{firewallBannerReading=false;}
        }
        static string FirewallProfileLabels(int mask)=>string.Join(", ",FirewallProfilePlan.All.Where(p=>(mask&p)!=0).Select(FirewallProfilePlan.Label));
        void RenderFirewallBanner(FirewallBannerReading state){
            if(firewallBanner==null)return;
            string text="";
            if(!state.Known)text="DİKKAT · Güvenlik duvarı durumu doğrulanamadı.";
            else if(state.Off!=0){
                var activeOff=state.Active&state.Off;
                if(activeOff!=0){
                    text="GÜVENLİK DUVARI KAPALI · Etkin ağ: "+FirewallProfileLabels(activeOff);
                    int otherOff=state.Off&~activeOff;
                    if(otherOff!=0)text+=" · Diğer kapalı profiller: "+FirewallProfileLabels(otherOff);
                }else{
                    text=(state.Active==0?"KAPALI PROFİLLER · ":"KAPALI AĞ PROFİLLERİ (şu anda etkin değil) · ")+FirewallProfileLabels(state.Off);
                }
                text+=". İş bitince korumayı yeniden aç.";
            }
            if(firewallBannerText.Text==text)return;
            firewallBannerText.Text=text;
            firewallBanner.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
            if(text.Length!=0&&firewallBannerText.IsVisible)
                UIElementAutomationPeer.CreatePeerForElement(firewallBannerText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        UIElement BuildDashboardFirewallProfiles(){
            var chips=new WrapPanel{Margin=new Thickness(0,0,0,6)};
            foreach(int profile in FirewallProfilePlan.All){
                var caption=DashText(FirewallProfilePlan.Label(profile)+": okunuyor…",13,true);
                var border=new Border{Child=caption,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),
                    Padding=new Thickness(8,4,8,4),Margin=new Thickness(0,0,6,4)};
                border.SetResourceReference(Border.BackgroundProperty,"PingSoft");
                border.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
                dashboardFirewallProfiles.Add(profile,caption);
                chips.Children.Add(border);
            }
            return chips;
        }
        void RenderDashboardFirewall(FirewallBannerReading state){
            RenderFirewallBanner(state);
            if(lastDashboardFirewall!=null&&lastDashboardFirewall.Known==state.Known&&
                lastDashboardFirewall.Active==state.Active&&lastDashboardFirewall.Off==state.Off)return;
            lastDashboardFirewall=state;
            foreach(var entry in dashboardFirewallProfiles){
                bool off=(state.Off&entry.Key)!=0,active=(state.Active&entry.Key)!=0;
                var text=entry.Value;
                text.Text=FirewallProfilePlan.Label(entry.Key)+": "+(state.Known?(off?"KAPALI":"AÇIK"):"Durum bilinmiyor")+
                    (state.Known&&active?" (etkin)":"");
                text.SetResourceReference(TextBlock.ForegroundProperty,!state.Known?"PingInk":off?"FirewallAlertText":"PingGood");
                if(text.Parent is Border chip){
                    chip.SetResourceReference(Border.BackgroundProperty,state.Known&&off?"FirewallAlertBackground":"PingSoft");
                    chip.SetResourceReference(Border.BorderBrushProperty,state.Known&&off?"FirewallAlertStroke":"PingEdge");
                }
            }
        }
    }
}
