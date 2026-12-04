using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        Button adapterFirewallApply,adapterFirewallClear;
        bool adapterFirewallBusy;
        readonly InlineNotice adapterFirewallStatus=new InlineNotice();
        readonly TextBlock adapterFirewallTarget=new TextBlock{TextWrapping=TextWrapping.Wrap};
        UIElement BuildAdapterFirewallPanel(){
            var content=new StackPanel{Margin=new Thickness(10,4,0,8)};
            content.Children.Add(adapterFirewallTarget);
            content.Children.Add(Note("Cihaz İzleme’deki IPv4’lere yalnızca bu Ethernet adaptöründe gelen ve giden bağlantı izni verir. Windows güvenlik duvarı açık kalır; Wi‑Fi ve diğer adaptörler etkilenmez."));
            var actions=Buttons();
            adapterFirewallApply=Add(actions,"Bu adaptöre cihaz izni ver…",async(s,e)=>await SetAdapterFirewall(false));
            adapterFirewallClear=Add(actions,"Adaptör izinlerini kaldır…",async(s,e)=>await SetAdapterFirewall(true));
            AdminHint(adapterFirewallApply,"Cihaz İzleme’deki tüm geçerli IPv4’leri kullanır. Windows yönetici onayı gerekir.");
            AdminHint(adapterFirewallClear,"Sadece PC Manager’ın adaptöre özel kurallarını kaldırır. Yönetici onayı gerekir.");
            content.Children.Add(actions);content.Children.Add(adapterFirewallStatus);
            RefreshAdapterFirewall();
            return new Expander{Header="Adaptöre özel güvenlik duvarı izni",Content=content,Margin=new Thickness(0,6,0,5)};
        }
        void RefreshAdapterFirewall(){
            if(adapterFirewallApply==null)return;
            var adapter=SelectedEthernet;
            adapterFirewallTarget.Text=adapter==null?"Önce bir Ethernet adaptörü seç.":"Seçili adaptör: "+adapter.Name;
            adapterFirewallApply.IsEnabled=!closing&&!ethV5Busy&&!adapterFirewallBusy&&adapter!=null;
            adapterFirewallClear.IsEnabled=!closing&&!ethV5Busy&&!adapterFirewallBusy;
        }
        async Task SetAdapterFirewall(bool clear){
            var adapter=SelectedEthernet;
            if(closing||ethV5Busy||adapterFirewallBusy||(!clear&&adapter==null))return;
            var addresses=DeviceFirewallPlan.Normalize(cfg.Devices.Select(d=>d.Address),out int skipped);
            if(!clear&&(addresses.Length==0||addresses.Length>DeviceFirewallPlan.Limit)){
                adapterFirewallStatus.Warn(addresses.Length==0?"Cihaz İzleme’ye en az bir geçerli cihaz IPv4’ü ekle.":
                    "Tek işlemde en fazla "+DeviceFirewallPlan.Limit+" IPv4 kullanılabilir.");
                return;
            }
            string prompt=clear?
                "PC Manager’ın oluşturduğu adaptöre özel cihaz izinleri kaldırılsın mı? FTP kuralları ve diğer güvenlik duvarı ayarları korunur.":
                "Adaptör: "+adapter.Name+"\nListeden "+addresses.Length+" geçerli uzak IPv4"+(skipped>0?" ("+skipped+" geçersiz kayıt atlandı)":"")+".\n\n"+
                "Bu IP’lere yalnızca seçili adaptörde tüm ağ profillerinde, her iki yönde ve tüm portlarda izin verilir. "+
                "Yalnızca güvendiğin cihazları ekle. Varsa önceki adaptör izinlerinin yerini alır; Wi‑Fi, diğer adaptörler ve güvenlik duvarı durumu değiştirilmez.";
            if(MessageBox.Show(this,prompt,"Adaptöre özel izin",MessageBoxButton.YesNo,
                clear?MessageBoxImage.Question:MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;

            adapterFirewallBusy=true;SetEthernetEnabled();adapterFirewallStatus.Text="Windows yönetici onayı bekleniyor…";
            try{
                string[] args=clear?new[]{AdapterFirewallPlatform.Command,"clear"}:new[]{
                    AdapterFirewallPlatform.Command,"apply",adapter.Id.ToString("D"),DeviceFirewallPlan.Encode(addresses)};
                int code=await Task.Run(()=>{
                    if(appIsAdmin)return AdapterFirewallPlatform.Run(args);
                    var start=new ProcessStartInfo(typeof(Screen).Assembly.Location,string.Join(" ",args.Select(Quote))){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
                    using(var process=Process.Start(start)){
                        if(process==null)return DeviceFirewall.Failed;
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                });
                if(closing)return;
                switch(code){
                    case DeviceFirewall.Done:
                        adapterFirewallStatus.Success(clear?"Adaptöre özel cihaz izinleri kaldırıldı.":
                            adapter.Name+" adaptörüne "+addresses.Length+" IPv4 için izin kaydedildi.");break;
                    case AdapterFirewallPlatform.AdapterMissing:
                        adapterFirewallStatus.Error("Windows seçili Ethernet adaptörünü doğrulayamadı. Adaptör listesini yenile ve tekrar dene.");break;
                    case DeviceFirewall.Managed:
                        adapterFirewallStatus.Error("Windows veya kurum güvenlik ilkesi bu kurala izin vermiyor. Kurum cihazında BT’ye danış.");break;
                    case DeviceFirewall.NoAdmin:
                        adapterFirewallStatus.Error("Bu işlem Windows yönetici izni gerektirir.");break;
                    case DeviceFirewall.Conflict:
                        adapterFirewallStatus.Error("PC Manager’ın kural adı çakışıyor veya kural elle değiştirilmiş. Var olan ayarlar korunuyor.");break;
                    case DeviceFirewall.Partial:
                        adapterFirewallStatus.Error("İşlem kısmen tamamlandı. Windows Güvenlik Duvarı’nda PC Manager’ın Ethernet cihaz izinlerini kontrol et.");break;
                    case DeviceFirewall.Busy:
                        adapterFirewallStatus.Warn("Başka bir adaptör izin işlemi sürüyor. Tamamlanınca yeniden dene.");break;
                    default:
                        adapterFirewallStatus.Error("Adaptör izni uygulanamadı. Windows Güvenlik Duvarı hizmetini ve adaptörü kontrol et.");break;
                }
            }catch(Win32Exception e) when(e.NativeErrorCode==1223){
                adapterFirewallStatus.Text="Windows onayı iptal edildi. Kurallar değişmedi.";
            }catch(Exception){
                adapterFirewallStatus.Error("Windows yönetici işlemi başlatılamadı.");
            }finally{
                adapterFirewallBusy=false;if(!closing)SetEthernetEnabled();
            }
        }
    }
}
