using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PCManager {
    sealed partial class Screen {
        readonly DashboardPlatform dashboardPlatform=new DashboardPlatform();
        readonly TextBlock dashPc=new TextBlock(),dashUser=new TextBlock(),dashAdmin=new TextBlock(),dashRdp=new TextBlock(),
            dashFirewall=new TextBlock(),dashNotice=new TextBlock(),dashUpdated=new TextBlock();
        readonly TextBox dashIp=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=120};
        readonly StackPanel dashDisks=new StackPanel();
        readonly System.Collections.Generic.List<Border> dashCards=new System.Collections.Generic.List<Border>();
        ProgressBar dashCpuBar,dashRamBar;
        TextBlock dashCpuValue,dashRamValue;
        Button dashFirewallButton;
        DashboardReading dashLast;
        bool dashChanging,dashReading;
        string dashDisksKey;
        readonly CultureInfo dashboardCulture=CultureInfo.GetCultureInfo("tr-TR");

        UIElement BuildDashboard(){
            var panel=Section();
            var quick=Buttons();
            Add(quick,"Dosya paylaş",(s,e)=>OpenWorkspace("lan-share")).Tag="primary";
            Add(quick,"Dosya / klasör karşılaştır",(s,e)=>OpenWorkspace("compare"));
            Add(quick,"Ethernet ayarları",(s,e)=>OpenWorkspace("ethernet"));
            panel.Children.Add(quick);
            var info=new UniformGrid{Columns=2};
            dashPc.Text=Environment.MachineName;dashUser.Text=Environment.UserDomainName+"\\"+Environment.UserName;
            info.Children.Add(DashCard("Bilgisayar",dashPc));
            info.Children.Add(DashCard("Oturum",dashUser));
            info.Children.Add(DashCard("Yönetici izni",dashAdmin));
            info.Children.Add(DashCard("Uzak Masaüstü",dashRdp));
            panel.Children.Add(info);
            System.Windows.Automation.AutomationProperties.SetName(dashIp,"Etkin IP adresleri, salt okunur");
            panel.Children.Add(DashCard("Etkin IP adresleri",dashIp));
            var meters=new UniformGrid{Columns=2};
            meters.Children.Add(DashCard("İşlemci",DashMeter(out dashCpuBar,out dashCpuValue)));
            meters.Children.Add(DashCard("Bellek",DashMeter(out dashRamBar,out dashRamValue)));
            panel.Children.Add(meters);
            panel.Children.Add(DashCard("Yerel depolama",dashDisks));
            var firewall=new StackPanel();
            dashFirewall.TextWrapping=TextWrapping.Wrap;
            firewall.Children.Add(dashFirewall);
            var actions=Buttons();
            dashFirewallButton=Add(actions,"Özel ağ profili",async (s,e)=>await ChangeDashFirewall());
            dashFirewallButton.IsEnabled=false;
            Add(actions,"Windows Güvenliği",OpenDashSecurity);
            firewall.Children.Add(actions);
            firewall.Children.Add(Note("Sadece Özel ağ profili değiştirilebilir. Ortak ve Etki Alanı profillerine dokunulmaz."));
            dashNotice.TextWrapping=TextWrapping.Wrap;
            firewall.Children.Add(dashNotice);
            panel.Children.Add(DashCard("Windows güvenlik duvarı",firewall));
            panel.Children.Add(dashUpdated);
            theme.SelectionChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(PaintDashboard));
            PaintDashboard();
            return new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=panel};
        }
        Border DashCard(string title,UIElement child){
            var group=new StackPanel();
            group.Children.Add(new TextBlock{Text=title,FontSize=12,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)});
            if(child is TextBlock label){label.FontSize=15;label.TextWrapping=TextWrapping.Wrap;}
            group.Children.Add(child);
            var card=new Border{CornerRadius=new CornerRadius(9),Padding=new Thickness(12),BorderThickness=new Thickness(1),
                Margin=new Thickness(0,0,7,8),Child=group};
            dashCards.Add(card);return card;
        }
        void PaintDashboard(){
            foreach(var card in dashCards){card.Background=SystemParameters.HighContrast?SystemColors.WindowBrush:PaleBlue;card.BorderBrush=SystemParameters.HighContrast?SystemColors.ActiveBorderBrush:Edge;}
            if(dashCpuBar!=null)dashCpuBar.Foreground=SystemParameters.HighContrast?SystemColors.HighlightBrush:Accent;
            if(dashRamBar!=null)dashRamBar.Foreground=SystemParameters.HighContrast?SystemColors.HighlightBrush:Accent;
            foreach(var stack in dashDisks.Children.OfType<StackPanel>())
                foreach(var bar in stack.Children.OfType<ProgressBar>())bar.Foreground=SystemParameters.HighContrast?SystemColors.HighlightBrush:Accent;
        }
        StackPanel DashMeter(out ProgressBar bar,out TextBlock caption){
            var stack=new StackPanel();
            caption=new TextBlock{FontSize=15,TextWrapping=TextWrapping.Wrap};
            bar=new ProgressBar{Maximum=100,Height=7,Margin=new Thickness(0,7,0,4),Foreground=SystemParameters.HighContrast?SystemColors.HighlightBrush:Accent};
            stack.Children.Add(caption);stack.Children.Add(bar);return stack;
        }
        void DashShowMeter(ProgressBar bar,TextBlock caption,double? percent,string details){
            bar.Value=percent??0;
            bar.Visibility=percent.HasValue?Visibility.Visible:Visibility.Collapsed;
            caption.Text=percent.HasValue?"%"+percent.Value.ToString("0.0",dashboardCulture)+(details==null?"":" • "+details):"Ölçüm yok";
        }
        string DashboardSize(ulong bytes)=>((double)bytes/(1024*1024*1024)).ToString("0.0",dashboardCulture)+" GB";
        async Task RefreshDashboard(){
            if(dashReading||closing)return;
            dashReading=true;
            try {
                var d=await Task.Run(dashboardPlatform.Read);
                if(closing)return;
                dashLast=d;
                dashAdmin.Text=appIsAdmin?"Bu pencere yönetici olarak çalışıyor":
                    sessionAdmin?.Alive==true?"Uygulamanın yönetici oturumu etkin":"Bu pencere standart yetkide";
                dashRdp.Text=d.Remote;
                if(dashIp.Text!=d.Ip)dashIp.Text=d.Ip;
                DashShowMeter(dashCpuBar,dashCpuValue,d.Cpu,null);
                DashShowMeter(dashRamBar,dashRamValue,d.Ram,DashboardSize(d.RamUsed)+" / "+DashboardSize(d.RamTotal));
                var disksKey=string.Join("|",d.Disks.Select(x=>x.Name+":"+DashboardSize((ulong)x.Used)+":"+DashboardSize((ulong)x.Total)+":"+((double)x.Used/x.Total).ToString("0.000",dashboardCulture)));
                if(dashDisksKey!=disksKey){
                    dashDisksKey=disksKey;dashDisks.Children.Clear();
                    foreach(var disk in d.Disks){
                        var stack=DashMeter(out var meter,out var caption);
                        DashShowMeter(meter,caption,100*(double)disk.Used/disk.Total,disk.Name+"  "+DashboardSize((ulong)disk.Used)+" / "+DashboardSize((ulong)disk.Total));
                        dashDisks.Children.Add(stack);
                    }
                    if(d.Disks.Count==0)dashDisks.Children.Add(new TextBlock{Text="Okunabilir yerel disk bulunamadı."});
                }
                dashFirewall.Text=d.Firewall;
                dashUpdated.Text="Son ölçüm: "+DateTime.Now.ToString("HH:mm:ss",dashboardCulture);
                UpdateDashFirewallButton();
            }finally{dashReading=false;}
        }
        void UpdateDashFirewallButton(){
            dashFirewallButton.IsEnabled=!dashChanging&&dashLast?.PrivateFirewall.HasValue==true&&dashLast.FirewallEditable;
            dashFirewallButton.Content=dashLast?.PrivateFirewall==true?"Özel güvenlik duvarını kapat (Yönetici)":
                dashLast?.PrivateFirewall==false?"Özel güvenlik duvarını aç (Yönetici)":"Durum okunamadı";
        }
        void OpenDashSecurity(object sender,RoutedEventArgs e){
            try { Process.Start(new ProcessStartInfo("windowsdefender://network"){UseShellExecute=true})?.Dispose(); }
            catch{dashNotice.Text="Windows Güvenliği açılamadı. Başlat menüsünden Güvenlik Duvarı ve Ağ Koruması’nı aç.";}
        }
        async Task ChangeDashFirewall(){
            if(dashChanging||dashLast?.PrivateFirewall.HasValue!=true||!dashLast.FirewallEditable)return;
            var enable=!dashLast.PrivateFirewall.Value;
            if(!enable&&MessageBox.Show(this,"Özel ağ profilinde güvenlik duvarını kapatmak bilgisayarını ağdaki diğer cihazlara karşı daha savunmasız bırakır. Devam edilsin mi?",
                "Güvenlik duvarı",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            dashChanging=true;UpdateDashFirewallButton();dashNotice.Text="Windows onayı bekleniyor…";
            try {
                string[] args={"--dashboard-firewall-private",enable?"on":"off"};
                var code=await Task.Run(()=>{
                    if(appIsAdmin)return DashboardPlatform.RunFirewall(args);
                    var start=new ProcessStartInfo(typeof(Screen).Assembly.Location,string.Join(" ",args)){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
                    using(var p=Process.Start(start)){if(p==null||!p.WaitForExit(20000))return -1;return p.ExitCode;}
                });
                dashNotice.Text=code==0?"Özel ağ profili güncellendi.":code==-1?
                    "Windows zamanında yanıt vermedi. Güncel durumu kontrol et.":
                    "Değişiklik uygulanmadı. Windows yönetici izni, güvenlik hizmeti veya kurum ilkesi engelliyor olabilir.";
            }catch(Win32Exception ex) when(ex.NativeErrorCode==1223){dashNotice.Text="Yönetici onayı iptal edildi. Ayar değiştirilmedi.";}
            catch(Exception){dashNotice.Text="Değişiklik yapılamadı. Windows Güvenliği’nden durumu kontrol et.";}
            finally{dashChanging=false;UpdateDashFirewallButton();await RefreshDashboard();}
        }
    }
}
