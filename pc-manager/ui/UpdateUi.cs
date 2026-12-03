using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        void OpenUpdater(){
            if(closing)return;
            var view=new Window{Owner=this,Title="PC Manager güncellemesi",Icon=Icon,Width=520,MinWidth=420,
                SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=SystemParameters.HighContrast?SystemColors.WindowBrush:Surface,
                Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:Ink};
            view.Resources.MergedDictionaries.Add(Resources);
            var layout=new StackPanel{Margin=new Thickness(22,18,22,16)};view.Content=layout;
            layout.Children.Add(new TextBlock{Text="Sürüm ve güncelleme",FontSize=22,FontWeight=FontWeights.SemiBold});
            layout.Children.Add(Note("Bu bilgisayarda: v"+UpdatePlatform.Version.ToString(3)+" · "+(UpdatePlatform.Installed?"Kurulu sürüm":"Taşınabilir sürüm")));
            var feedback=new InlineNotice();layout.Children.Add(feedback);
            var detail=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,3),Visibility=Visibility.Collapsed};
            detail.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");layout.Children.Add(detail);
            var bar=new ProgressBar{Minimum=0,Maximum=100,Height=7,Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
            layout.Children.Add(bar);
            var actions=Buttons();layout.Children.Add(actions);
            Button check=null,download=null,apply=null,openFolder=null;
            string path=null;UpdatePackage package=null;CancellationTokenSource pending=null;
            bool ended=false,setupStarted=false;
            void ButtonsForState(){
                check.IsEnabled=pending==null;
                download.Visibility=package!=null&&path==null?Visibility.Visible:Visibility.Collapsed;
                apply.Visibility=path!=null&&UpdatePlatform.Installed?Visibility.Visible:Visibility.Collapsed;
                openFolder.Visibility=path!=null?Visibility.Visible:Visibility.Collapsed;
                download.IsEnabled=apply.IsEnabled=openFolder.IsEnabled=pending==null;
            }

            async Task Check(){
                if(pending!=null||ended)return;
                var scope=pending=new CancellationTokenSource();path=null;package=null;
                ButtonsForState();bar.Visibility=Visibility.Collapsed;detail.Visibility=Visibility.Collapsed;
                feedback.Text="GitHub’dan sürüm bilgisi alınıyor…";
                try{
                    var result=await UpdatePlatform.Check(scope.Token);
                    if(ended)return;
                    package=result;
                    if(result==null)feedback.Success("PC Manager güncel.");
                    else{
                        feedback.Success("Yeni sürüm hazır: v"+result.Version.ToString(3));
                        detail.Text="Paket doğrulanmadan açılmaz. PC Manager güncellemeleri kendiliğinden kurmaz.";
                        detail.Visibility=Visibility.Visible;
                    }
                }catch(NoUpdateReleaseException e){if(!ended)feedback.Text=e.Message;}
                catch(Exception e){if(!ended)feedback.Error(e is OperationCanceledException?
                    "GitHub zamanında yanıt vermedi. Tekrar dene.":"Sürüm kontrolü yapılamadı: "+e.Message);}
                finally{pending=null;scope.Dispose();if(!ended)ButtonsForState();}
            }
            async Task Download(){
                if(pending!=null||package==null||ended)return;
                var scope=pending=new CancellationTokenSource();ButtonsForState();
                bar.Value=0;bar.Visibility=Visibility.Visible;feedback.Text="GitHub’dan paket indiriliyor…";
                var progress=new Progress<int>(percent=>{if(!ended&&scope==pending)bar.Value=percent;});
                try{
                    var file=await UpdatePlatform.Download(package,progress,scope.Token);
                    if(ended)return;
                    path=file;feedback.Success("v"+package.Version.ToString(3)+" indirildi ve SHA-256 ile doğrulandı.");
                    detail.Text=UpdatePlatform.Installed
                        ?"“Kurulumu aç” dediğinde PC Manager kapanır. Windows kurulum için yönetici onayı isteyebilir."
                        :"ZIP’i yeni bir klasöre çıkar. Ayarlarını taşımak istersen eski uygulamanın yanındaki ayarlar.json dosyasını yeni portable klasörüne kopyala.";
                    detail.Visibility=Visibility.Visible;
                }catch(Exception e){if(!ended)feedback.Error(e is OperationCanceledException?
                    "İndirme zamanında bitmedi. Tekrar dene.":"Paket indirilemedi: "+e.Message);}
                finally{pending=null;scope.Dispose();if(!ended){bar.Visibility=Visibility.Collapsed;ButtonsForState();}}
            }
            void Install(){
                if(path==null||package==null||pending!=null||ended)return;
                if(UpdatePlatform.OtherInstancesRunning()){
                    feedback.Warn("Başka bir PC Manager penceresi veya Keysight simülatörü çalışıyor. Diğer pencereleri kapat, çalışan simülatörleri durdur ve yeniden dene.");
                    return;
                }
                if(MessageBox.Show(view,"Kurulum penceresi açıldığında PC Manager kapanacak. Güncelleme ayarlarını silmez. Windows yayıncı ve yönetici izni bilgilerini gösterebilir; onay vermeden önce kontrol et.",
                    "Kurulumu aç",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                try{UpdatePlatform.LaunchSetup(path,package);setupStarted=true;view.Close();}
                catch(Win32Exception e) when(e.NativeErrorCode==1223){feedback.Text="Windows onayı iptal edildi. Kurulum açılmadı.";}
                catch(Exception e){feedback.Error("Kurulum açılamadı: "+e.Message);}
            }
            check=Add(actions,"Tekrar kontrol et",async(s,e)=>await Check());
            download=Add(actions,"Paketi indir",async(s,e)=>await Download());download.Tag="primary";
            apply=Add(actions,"Kurulumu aç",(s,e)=>Install());apply.Tag="primary";
            openFolder=Add(actions,"İndirilen klasörü aç",(s,e)=>{
                try{Process.Start(new ProcessStartInfo(Path.GetDirectoryName(path)){UseShellExecute=true})?.Dispose();}
                catch(Exception e2){feedback.Error("Klasör açılamadı: "+e2.Message);}
            });
            Add(actions,"Kapat",(s,e)=>view.Close());
            view.Loaded+=async(s,e)=>await Check();
            view.Closed+=(s,e)=>{ended=true;pending?.Cancel();};
            ButtonsForState();
            view.ShowDialog();
            if(setupStarted&&!closing)Close();
        }
    }
    internal static class UpdateCommand {
        // GUI executable: use PowerShell Start-Process -Wait and inspect ExitCode.
        // No credentials, no execution of downloaded content and no side effects
        // beyond the verified package in the update folder.
        internal static int DownloadOnly(){
            try{
                var package=UpdatePlatform.Check(CancellationToken.None).GetAwaiter().GetResult();
                if(package==null)return 10;
                UpdatePlatform.Download(package,null,CancellationToken.None).GetAwaiter().GetResult();
                return 0;
            }catch(NoUpdateReleaseException){return 11;}
            catch(Exception){return 12;}
        }
    }
}
