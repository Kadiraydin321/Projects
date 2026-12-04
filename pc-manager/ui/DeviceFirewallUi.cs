using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        Button deviceFirewallApply,deviceFirewallClear;
        readonly InlineNotice deviceFirewallMessage=new InlineNotice();
        bool deviceFirewallBusy;

        UIElement BuildDeviceFirewallPanel(){
            var panel=new StackPanel();
            var bar=Buttons();
            deviceFirewallApply=Add(bar,"Güvenlik duvarına izin ekle…",async(s,e)=>await SetDeviceFirewall(false));
            deviceFirewallClear=Add(bar,"İzinleri kaldır…",async(s,e)=>await SetDeviceFirewall(true));
            AdminHint(deviceFirewallApply,"Listedeki tüm IPv4 adreslerini kullanır. Windows yönetici onayı gerekir.");
            AdminHint(deviceFirewallClear,"Sadece Cihaz İzleme’nin oluşturduğu kuralları kaldırır. Windows yönetici onayı gerekir.");
            panel.Children.Add(bar);
            panel.Children.Add(Note("Özel ağda tüm kayıtlı IPv4’ler kullanılır. MAC adresleri yalnızca cihaz doğrulaması içindir."));
            panel.Children.Add(deviceFirewallMessage);
            panel.Children.Add(BuildFtpFirewallPanel());
            return panel;
        }
        static void AdminHint(Button button,string hint){
            button.ToolTip=hint;
            System.Windows.Automation.AutomationProperties.SetHelpText(button,hint);
        }
        void RefreshDeviceFirewallControls(){
            RefreshFtpControls();
            if(deviceFirewallApply==null)return;
            deviceFirewallApply.IsEnabled=!deviceFirewallBusy&&cfg.Devices.Count>0;
            deviceFirewallClear.IsEnabled=!deviceFirewallBusy;
        }
        async Task SetDeviceFirewall(bool clear){
            if(deviceFirewallBusy||closing)return;
            // Snapshot the actual device list, not the visible or checked rows.
            var addresses=DeviceFirewallPlan.Normalize(cfg.Devices.Select(d=>d.Address),out int skipped);
            if(!clear&&(addresses.Length==0||addresses.Length>DeviceFirewallPlan.Limit)){
                deviceFirewallMessage.Warn(addresses.Length==0?"Listede kurala eklenebilecek IPv4 adresi yok.":
                    "Tek işlemde en fazla "+DeviceFirewallPlan.Limit+" farklı IPv4 eklenebilir.");
                return;
            }
            int withMac=cfg.Devices.Count(d=>!string.IsNullOrWhiteSpace(d.Mac));
            string prompt=clear?"PC Manager’ın Cihaz İzleme için oluşturduğu izinler kaldırılsın mı? Diğer kurallar ve güvenlik duvarının açık/kapalı durumu değişmez.":
                addresses.Length+" farklı IPv4 için yalnızca Özel ağda izin verilsin mi? Arama ve işaretlemeler dikkate alınmaz.\n\n"+
                "Bu bilgisayardan listelenen cihazlara giden bağlantılara ve bu cihazlardan gelen ping isteklerine izin verilir. Gelen uygulama portları açılmaz. "+
                "Önceki Cihaz İzleme kural listesi bununla değiştirilir. Yalnızca güvendiğin cihazlara izin ver.\n\n"+
                (withMac>0?withMac+" cihazdaki MAC adresi kural olarak eklenmez. ":"")+
                (skipped>0?skipped+" geçersiz veya ağ cihazı olmayan adres atlanacak.":"");
            if(MessageBox.Show(this,prompt,"Güvenlik duvarı",MessageBoxButton.YesNo,MessageBoxImage.Question,
                MessageBoxResult.No)!=MessageBoxResult.Yes)return;

            deviceFirewallBusy=true;
            RefreshDeviceFirewallControls();
            deviceFirewallMessage.Text="Windows onayı bekleniyor…";
            try{
                string[] args=clear?new[]{DeviceFirewall.Command,"clear"}:
                    new[]{DeviceFirewall.Command,"apply",DeviceFirewallPlan.Encode(addresses)};
                int code=await Task.Run(()=>{
                    if(appIsAdmin)return DeviceFirewall.Run(args);
                    var start=new ProcessStartInfo(typeof(Screen).Assembly.Location,string.Join(" ",args.Select(Quote))){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
                    using(var process=Process.Start(start)){
                        if(process==null)return DeviceFirewall.Failed;
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                });
                switch(code){
                    case DeviceFirewall.Done:
                        deviceFirewallMessage.Success(clear?"Cihaz İzleme izinleri kaldırıldı.":
                            addresses.Length+" IPv4 için Özel ağ izinleri kaydedildi. MAC adresleri eklenmedi."+
                            (skipped>0?" "+skipped+" kayıt atlandı.":""));break;
                    case DeviceFirewall.NoAdmin:
                        deviceFirewallMessage.Error("Değişiklik yapılamadı. Windows yönetici izni gerekiyor.");break;
                    case DeviceFirewall.Managed:
                        deviceFirewallMessage.Error("Değişiklik yapılamadı. Windows izinleri veya kurumun güvenlik duvarı ilkesi engelliyor.");break;
                    case DeviceFirewall.Partial:
                        deviceFirewallMessage.Error("İşlem tamamlanmadı ve önceki durum doğrulanamadı. Windows Güvenlik Duvarı’ndaki PC Manager Cihaz İzleme kurallarını kontrol et.");break;
                    case DeviceFirewall.Conflict:
                        deviceFirewallMessage.Error("Aynı adlı bir kural değiştirilmiş veya başka bir kurala ait. Güvenlik duvarını kontrol et.");break;
                    case DeviceFirewall.Busy:
                        deviceFirewallMessage.Warn("Başka bir kural işlemi çalışıyor. Tamamlanınca tekrar dene.");break;
                    default:
                        deviceFirewallMessage.Error("İşlem tamamlanmadı. Windows Güvenlik Duvarı hizmetini ve ayarlarını kontrol et.");break;
                }
            }catch(Win32Exception ex) when(ex.NativeErrorCode==1223){
                deviceFirewallMessage.Text="Yönetici onayı iptal edildi. Kurallar değişmedi.";
            }catch(Exception){
                deviceFirewallMessage.Error("Windows güvenlik duvarı işlemi başlatılamadı.");
            }finally{deviceFirewallBusy=false;RefreshDeviceFirewallControls();}
        }
    }
}
