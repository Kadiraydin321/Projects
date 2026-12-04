using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static PCManager.FtpFirewallPlan;

namespace PCManager {
    sealed partial class Screen {
        readonly ComboBox ftpProfile=new ComboBox(),ftpDirection=new ComboBox();
        readonly TextBox ftpControl=new TextBox{Text="21",MaxLength=5},ftpPassive=new TextBox{MaxLength=12};
        readonly InlineNotice ftpProfileNotice=new InlineNotice(),ftpControlNotice=new InlineNotice(),
            ftpPassiveNotice=new InlineNotice(),ftpResult=new InlineNotice();
        Button ftpApply,ftpClear;
        bool ftpBusy;
        int ftpProfileRead;
        static readonly int[] FtpProfiles={Private,Public,Domain};
        int FtpProfile=>ftpProfile.SelectedIndex<0?Private:FtpProfiles[ftpProfile.SelectedIndex];
        int FtpDirection=>ftpDirection.SelectedIndex==1?Inbound:Outbound;

        UIElement BuildFtpFirewallPanel(){
            var contents=new StackPanel{Margin=new Thickness(10,2,0,8)};
            contents.Children.Add(Note("Güvenlik duvarı açık kalır. Yalnızca listedeki IPv4’ler ve belirtilen TCP portları izin alır."));
            ftpProfile.ItemsSource=FtpProfiles.Select(ProfileLabel).ToArray();
            ftpProfile.SelectedIndex=0;
            ftpDirection.ItemsSource=new[]{"Bu PC FTP’ye bağlanıyor (giden)","Bu PC FTP sunucusu (gelen)"};
            ftpDirection.SelectedIndex=0;
            var selectors=new WrapPanel();
            var profileGroup=new StackPanel{Width=150,Margin=new Thickness(0,0,9,0)};
            var directionGroup=new StackPanel{MinWidth=235};
            Field(profileGroup,"Ağ profili",ftpProfile);Field(directionGroup,"Bağlantı yönü",ftpDirection);
            selectors.Children.Add(profileGroup);selectors.Children.Add(directionGroup);contents.Children.Add(selectors);
            contents.Children.Add(ftpProfileNotice);
            var ports=new WrapPanel();
            var controlGroup=new StackPanel{Width=139,Margin=new Thickness(0,0,9,0)};
            var passiveGroup=new StackPanel{Width=235};
            Field(controlGroup,"FTP kontrol portu",ftpControl);
            Field(passiveGroup,"Pasif veri portu / aralığı (varsa)",ftpPassive);
            controlGroup.Children.Add(ftpControlNotice);passiveGroup.Children.Add(ftpPassiveNotice);
            ports.Children.Add(controlGroup);ports.Children.Add(passiveGroup);contents.Children.Add(ports);
            contents.Children.Add(Note("Pasif aktarım için FTP sunucusunda tanımlı aralığı yaz (ör. 50000-50100). Boş bırakırsan yalnız kontrol portu açılır."));
            var actions=Buttons();
            ftpApply=Add(actions,"FTP izni ekle / güncelle…",async(s,e)=>await SetFtpFirewall(false));
            ftpClear=Add(actions,"FTP izinlerini kaldır…",async(s,e)=>await SetFtpFirewall(true));
            AdminHint(ftpApply,"Tüm kaydedilmiş geçerli IPv4’leri kullanır. Windows yönetici onayı gerekir.");
            AdminHint(ftpClear,"Yalnızca PC Manager’ın FTP izinlerini kaldırır. Windows yönetici onayı gerekir.");
            contents.Children.Add(actions);contents.Children.Add(ftpResult);
            ftpControlNotice.ClearOnEdit(ftpControl);ftpPassiveNotice.ClearOnEdit(ftpPassive);
            var view=new Expander{Header="FTP için güvenlik duvarı izni",Content=contents,Margin=new Thickness(0,4,0,7)};
            view.Expanded+=async(s,e)=>await RefreshFtpProfile();
            ftpProfile.SelectionChanged+=async(s,e)=>{if(view.IsExpanded)await RefreshFtpProfile();};
            RefreshFtpControls();
            return view;
        }
        void RefreshFtpControls(){
            if(ftpApply==null)return;
            ftpApply.IsEnabled=!closing&&!ftpBusy&&cfg.Devices.Count>0;
            ftpClear.IsEnabled=ftpProfile.IsEnabled=ftpDirection.IsEnabled=ftpPassive.IsEnabled=ftpControl.IsEnabled=!closing&&!ftpBusy;
        }
        async Task RefreshFtpProfile(){
            int revision=++ftpProfileRead,selected=FtpProfile;
            var state=await Task.Run(()=>FtpFirewallPlatform.ReadProfile(selected));
            if(closing||revision!=ftpProfileRead)return;
            var active=FtpProfiles.Where(p=>(p&state.Item1)!=0).Select(ProfileLabel).ToArray();
            string detail=active.Length==0?"Etkin profil okunamadı.":"Etkin profil: "+string.Join(", ",active)+".";
            if(state.Item2==false)ftpProfileNotice.Warn(detail+" "+ProfileLabel(selected)+" güvenlik duvarı kapalı. Kural koruma açıldığında etkili olur.");
            else if(active.Length>0&&(state.Item1&selected)==0)ftpProfileNotice.Warn(detail+" Seçtiğin profil şu anda etkin değil.");
            else ftpProfileNotice.Text=detail;
        }
        async Task SetFtpFirewall(bool clear){
            if(ftpBusy||closing)return;
            int profile=FtpProfile,direction=FtpDirection;
            string control=ftpControl.Text.Trim(),passive=ftpPassive.Text.Trim();
            string ports="";
            ftpControlNotice.Text=ftpPassiveNotice.Text="";
            var addresses=DeviceFirewallPlan.Normalize(cfg.Devices.Select(d=>d.Address),out int skipped);
            if(!clear){
                if(addresses.Length==0||addresses.Length>DeviceFirewallPlan.Limit){
                    ftpResult.Warn("Cihaz listesinde 1–"+DeviceFirewallPlan.Limit+" farklı, geçerli IPv4 olmalı.");return;
                }
                if(!ControlPort(control)){
                    ftpControlNotice.FieldError(ftpControl,"1 ile 65535 arasında bir port yaz. Standart FTP: 21.");return;
                }
                if(!TryPorts(control,passive,out ports)){
                    ftpPassiveNotice.FieldError(ftpPassive,"Sunucudaki pasif portu veya en fazla 1024 portluk aralığını yaz. Örnek: 50000-50100.");return;
                }
            }
            string scope=clear?"Yalnızca PC Manager’ın FTP kuralları kaldırılsın mı? Diğer izinler ve güvenlik duvarı değişmez.":
                ProfileLabel(profile)+" · "+(direction==Outbound?"Giden FTP":"Gelen FTP")+"\n"+
                "TCP: "+ports+" · "+addresses.Length+" kayıtlı IPv4"+(skipped>0?" · "+skipped+" geçersiz kayıt atlandı":"")+".\n\n"+
                "Önceki PC Manager FTP izinleri bu kuralla değiştirilir. Yalnızca güvendiğin cihazlar listede olmalı. "+
                (profile==Public?"Ortak ağda da bu IP’lere izin verilmiş olur. ":"")+"Güvenlik duvarı ve diğer kurallar değiştirilmez.";
            if(MessageBox.Show(this,scope,"FTP izni",MessageBoxButton.YesNo,
                profile==Public&&!clear?MessageBoxImage.Warning:MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            ftpBusy=true;RefreshFtpControls();ftpResult.Text="Windows yönetici onayı bekleniyor…";
            try{
                var args=clear?new[]{FtpFirewallPlatform.Command,"clear"}:new[]{FtpFirewallPlatform.Command,"apply",
                    profile.ToString(CultureInfo.InvariantCulture),direction.ToString(CultureInfo.InvariantCulture),
                    control,passive,DeviceFirewallPlan.Encode(addresses)};
                int code=await Task.Run(()=>{
                    if(appIsAdmin)return FtpFirewallPlatform.Run(args);
                    var start=new ProcessStartInfo(typeof(Screen).Assembly.Location,string.Join(" ",args.Select(Quote))){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
                    using(var p=Process.Start(start)){
                        if(p==null)return DeviceFirewall.Failed;
                        p.WaitForExit();return p.ExitCode;
                    }
                });
                if(closing)return;
                switch(code){
                    case DeviceFirewall.Done:
                        ftpResult.Success(clear?"PC Manager’ın FTP izinleri kaldırıldı.":
                            "FTP izni kaydedildi: "+ProfileLabel(profile)+" · "+addresses.Length+" IPv4 · TCP "+ports+".");
                        break;
                    case FtpFirewallPlatform.ProfileOff:
                        ftpResult.Warn("FTP izni kaydedildi, fakat seçili profilin güvenlik duvarı kapalı. Windows Güvenliği’nde korumayı aç.");break;
                    case DeviceFirewall.Managed:
                        ftpResult.Error("Windows veya kurum ilkesi yerel kurala izin vermedi. Kurum cihazında BT’ye danış.");break;
                    case DeviceFirewall.Partial:
                        ftpResult.Error("Önceki FTP kuralları tam olarak geri alınamadı. Windows Güvenlik Duvarı’nda PC Manager FTP kurallarını kontrol et.");break;
                    case DeviceFirewall.Conflict:
                        ftpResult.Error("Aynı adlı kural çakışıyor veya elle değiştirilmiş. Var olan kurallar korunuyor.");break;
                    case DeviceFirewall.Busy:
                        ftpResult.Warn("Başka bir FTP kural işlemi sürüyor. Tamamlanınca yeniden dene.");break;
                    case DeviceFirewall.NoAdmin:
                        ftpResult.Error("Bu işlem Windows yönetici izni gerektirir.");break;
                    default:
                        ftpResult.Error("FTP kuralı uygulanamadı. Windows Güvenlik Duvarı hizmetini kontrol et.");break;
                }
            }catch(Win32Exception ex) when(ex.NativeErrorCode==1223){ftpResult.Text="Windows onayı iptal edildi. Kurallar değişmedi.";}
            catch(Exception){ftpResult.Error("Windows güvenlik duvarı işlemi başlatılamadı.");}
            finally{ftpBusy=false;RefreshFtpControls();if(!closing)await RefreshFtpProfile();}
        }
    }
}
