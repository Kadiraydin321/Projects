using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PCManager {
    sealed partial class Screen {
        LanShareService lanReceiver;
        CancellationTokenSource lanSending;
        Window lanQuestion;
        TaskCompletionSource<string> lanPendingDecision;
        string lanFolder=Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        readonly TextBox lanAlias=new TextBox{MaxLength=60,Text=Environment.MachineName};
        readonly TextBox lanAddress=new TextBox{MaxLength=15};
        readonly PasswordBox lanInvitation=new PasswordBox{MaxLength=179};
        readonly TextBox lanSendPath=new TextBox{IsReadOnly=true,AllowDrop=true};
        readonly TextBox lanFolderPath=new TextBox{IsReadOnly=true};
        readonly TextBlock lanListenState=Note("Alım kapalı. Bu bilgisayar ağda duyurulmuyor.");
        readonly TextBlock lanDiscoveryState=Note("Aynı ağdaki bilgisayarları ara veya alıcının gösterdiği IPv4 adresini yaz.");
        readonly TextBlock lanSendState=Note(""), lanReceiveState=Note("");
        readonly ProgressBar lanSendBar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed};
        readonly ProgressBar lanReceiveBar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed};
        DataGrid lanPeers;
        Button lanToggle,lanCopy,lanDiscover,lanSend,lanCancel,lanFolderButton;
        bool lanStarting;
        long lanGeneration;

        UIElement BuildLanShare() {
            var section=Section();
            section.Children.Add(Note("İnternete yüklemeden doğrudan dosya gönder. İki PC de aynı güvenilir yerel ağda ve PC Manager açık olmalı."));
            Field(section,"Bu bilgisayarın görünen adı",lanAlias);
            section.Children.Add(LanHeading("01  ·  Dosya al"));
            var receiveActions=Buttons();section.Children.Add(receiveActions);
            lanToggle=Add(receiveActions,"Dosya almayı aç",async(s,e)=>await ToggleLanReceiver());
            lanCopy=Add(receiveActions,"Davet kodunu kopyala",(s,e)=>CopyLanInvitation());
            lanCopy.IsEnabled=false;
            section.Children.Add(lanListenState);
            section.Children.Add(Note("Davet kodunu yalnızca dosya beklediğin kişiye, güvendiğin bir kanal üzerinden ver. Her dosya ayrıca onay ister. Alımı kapatınca kod geçersiz olur."));
            lanFolderPath.Text=lanFolder;
            var folderRow=new DockPanel();
            var folderActions=new WrapPanel();DockPanel.SetDock(folderActions,Dock.Right);folderRow.Children.Add(folderActions);
            lanFolderButton=Add(folderActions,"Kayıt klasörünü seç",(s,e)=>ChooseLanFolder());
            folderRow.Children.Add(lanFolderPath);section.Children.Add(folderRow);
            section.Children.Add(lanReceiveState);section.Children.Add(lanReceiveBar);
            section.Children.Add(LanHeading("02  ·  Dosya gönder"));
            var discoverActions=Buttons();section.Children.Add(discoverActions);
            lanDiscover=Add(discoverActions,"Ağdaki bilgisayarları bul",async(s,e)=>await FindLanPeers());
            section.Children.Add(lanDiscoveryState);
            lanPeers=Table(new[]{"Bilgisayar|Name","Yerel IPv4|Address"});
            lanPeers.MinHeight=65;lanPeers.MaxHeight=145;
            lanPeers.SelectionChanged+=(s,e)=>{
                if(lanPeers.SelectedItem is LanShareService.Peer row)lanAddress.Text=row.Address;
            };
            section.Children.Add(lanPeers);
            Field(section,"Alıcının yerel IPv4 adresi",lanAddress);
            Field(section,"Alıcıdan gelen davet kodu",lanInvitation);
            System.Windows.Automation.AutomationProperties.SetHelpText(lanInvitation,"Alıcının gönderdiği davet kodunu yapıştır.");
            var pathRow=new DockPanel();
            var fileActions=new WrapPanel();DockPanel.SetDock(fileActions,Dock.Right);pathRow.Children.Add(fileActions);
            Add(fileActions,"Dosya seç…",(s,e)=>{
                var dialog=new OpenFileDialog{CheckFileExists=true,Multiselect=false,Title="Gönderilecek dosyayı seç"};
                if(dialog.ShowDialog(this)==true)lanSendPath.Text=dialog.FileName;
            });
            lanSendPath.ToolTip="Bir dosyayı buraya sürükle veya Dosya seç düğmesini kullan.";
            lanSendPath.PreviewDragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            lanSendPath.PreviewDrop+=(s,e)=>{
                if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length==1&&File.Exists(files[0]))lanSendPath.Text=files[0];
                else lanSendState.Text="Göndermek için tek bir dosya bırak.";
                e.Handled=true;
            };
            pathRow.Children.Add(lanSendPath);section.Children.Add(pathRow);
            var sendActions=Buttons();section.Children.Add(sendActions);
            lanSend=Add(sendActions,"Gönder",async(s,e)=>await SendLanFile());lanSend.Tag="primary";
            lanCancel=Add(sendActions,"Gönderimi iptal et",(s,e)=>lanSending?.Cancel());lanCancel.IsEnabled=false;
            section.Children.Add(lanSendState);section.Children.Add(lanSendBar);
            section.Children.Add(Note("En fazla 20 GB / dosya · TCP 49731, keşif UDP 49732 · Güvenlik duvarı ayarlarına dokunulmaz. Yalnızca güvenilir dosyaları aç."));
            return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=section};
        }
        static TextBlock LanHeading(string text)=>new TextBlock{Text=text,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,13,0,4)};
        void ChooseLanFolder() {
            using(var dialog=new System.Windows.Forms.FolderBrowserDialog{Description="Alınan dosyaların kaydedileceği klasörü seç",SelectedPath=lanFolder}){
                if(dialog.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                lanFolder=dialog.SelectedPath;lanFolderPath.Text=lanFolder;
            }
        }
        async Task ToggleLanReceiver() {
            if(lanReceiver!=null){StopLanReceiver();return;}
            if(lanStarting)return;
            lanStarting=true;lanToggle.IsEnabled=false;lanAlias.IsEnabled=false;
            var generation=++lanGeneration;
            try {
                var alias=lanAlias.Text;
                lanListenState.Text="Alıcı hazırlanıyor…";
                var receiver=await Task.Run(()=>new LanShareService(alias,(o,ip,ct)=>ApproveLanOffer(o,ip,ct,generation),
                    (done,total)=>QueueLanUi(()=>{
                        if(lanGeneration==generation)SetLanProgress(lanReceiveBar,lanReceiveState,done,total,"Alınıyor");
                    }),update=>QueueLanUi(()=>{
                        if(lanGeneration!=generation)return;
                        lanReceiveBar.Visibility=Visibility.Collapsed;lanReceiveState.Text=update;
                    })));
                if(closing||lanGeneration!=generation){receiver.Dispose();return;}
                lanReceiver=receiver;
                lanToggle.Content="Dosya almayı kapat";lanCopy.IsEnabled=true;
                lanListenState.Text="Alım açık · "+receiver.Addresses+" · Bu oturum için davet kodu hazır.";
            }catch(Exception ex){
                lanListenState.Text="Alım başlatılamadı: "+ex.GetBaseException().Message;lanAlias.IsEnabled=true;
            }finally{lanStarting=false;lanToggle.IsEnabled=true;}
        }
        void CopyLanInvitation(){
            if(lanReceiver==null)return;
            try{
                Clipboard.SetText(lanReceiver.Code);
                lanReceiveState.Text="Davet kodu kopyalandı. Kodu yalnızca dosya beklediğin kişiye ver.";
            }catch(System.Runtime.InteropServices.ExternalException){
                lanReceiveState.Text="Pano şu anda kullanılıyor. Tekrar dene.";
            }
        }
        void StopLanReceiver(){
            ++lanGeneration;
            var receiver=lanReceiver;lanReceiver=null;receiver?.Dispose();
            lanQuestion?.Close();lanQuestion=null;
            if(lanToggle==null)return;
            lanToggle.Content="Dosya almayı aç";lanAlias.IsEnabled=true;lanCopy.IsEnabled=false;
            lanListenState.Text="Alım kapalı. Bu bilgisayar ağda duyurulmuyor.";
            lanReceiveState.Text="";lanReceiveBar.Visibility=Visibility.Collapsed;
        }
        void StopLanShare(){StopLanReceiver();lanSending?.Cancel();}
        void QueueLanUi(Action action){
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(()=>{if(!closing)action();}),DispatcherPriority.Background);
        }
        string ApproveLanOffer(LanShareProtocol.Offer offer,IPAddress ip,CancellationToken ct,long generation) {
            var decision=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            QueueLanUi(()=>{
                if(ct.IsCancellationRequested||decision.Task.IsCompleted||generation!=lanGeneration){decision.TrySetResult(null);return;}
                var dir=lanFolder;
                bool ownerVisible=IsVisible&&WindowState!=WindowState.Minimized;
                var prompt=new Window{Title="PC Manager · Dosya isteği",Width=495,SizeToContent=SizeToContent.Height,
                    ResizeMode=ResizeMode.NoResize,WindowStartupLocation=ownerVisible?WindowStartupLocation.CenterOwner:
                        WindowStartupLocation.CenterScreen,ShowInTaskbar=!ownerVisible,
                    Background=Background,Foreground=Foreground};
                if(ownerVisible)prompt.Owner=this;
                lanQuestion=prompt;lanPendingDecision=decision;
                var card=Section();
                card.Children.Add(LanHeading("Gelen dosya isteği"));
                card.Children.Add(Note("Gönderen: "+offer.Alias+" ("+ip+")\nDosya: "+offer.Name+"\nBoyut: "+LanSize(offer.Size)+"\nKayıt klasörü: "+dir));
                card.Children.Add(Note("Cihaz adı gönderenin beyanıdır. Dosyayı beklemiyorsan reddet."));
                var options=Buttons();card.Children.Add(options);
                Add(options,"Dosyayı kabul et",(s,e)=>{
                    if(decision.TrySetResult(dir))lanReceiveState.Text="Dosya alımı başladı…";
                    prompt.Close();
                });
                Add(options,"Reddet",(s,e)=>prompt.Close()).IsCancel=true;
                prompt.Content=card;
                prompt.Closed+=(s,e)=>{if(lanQuestion==prompt){lanQuestion=null;lanPendingDecision=null;}decision.TrySetResult(null);};
                prompt.Show();
            });
            try{
                if(decision.Task.Wait(80000,ct))return decision.Task.Result;
                return null;
            }finally{
                decision.TrySetResult(null);
                QueueLanUi(()=>{if(generation==lanGeneration&&lanPendingDecision==decision)lanQuestion?.Close();});
            }
        }
        async Task FindLanPeers() {
            lanDiscover.IsEnabled=false;lanDiscoveryState.Text="Yerel ağ taranıyor…";
            try{
                var peers=await Task.Run((Func<LanShareService.Peer[]>)LanShareService.Discover);
                lanPeers.ItemsSource=peers;
                lanDiscoveryState.Text=peers.Length==0?"Cihaz bulunamadı. Alımı açık olan bilgisayarın IPv4 adresini elle girebilirsin.":
                    peers.Length.ToString(CultureInfo.CurrentCulture)+" cihaz bulundu. Adres için listeden seç.";
            }catch(Exception ex){lanDiscoveryState.Text="Keşif tamamlanamadı: "+ex.GetBaseException().Message;}
            finally{lanDiscover.IsEnabled=true;}
        }
        async Task SendLanFile() {
            if(lanSending!=null)return;
            if(string.IsNullOrWhiteSpace(lanSendPath.Text)){lanSendState.Text="Önce göndereceğin dosyayı seç.";return;}
            byte[] code;
            try {code=LanShareProtocol.ParseCode(lanInvitation.Password);}
            catch(IOException e){lanSendState.Text=e.Message;return;}
            var path=lanSendPath.Text;var target=lanAddress.Text.Trim();var alias=lanAlias.Text;
            var cts=lanSending=new CancellationTokenSource();
            lanSend.IsEnabled=false;lanCancel.IsEnabled=true;lanInvitation.Clear();
            lanSendState.Text="Alıcıya bağlanılıyor; dosya onayı bekleniyor…";
            try {
                await Task.Run(()=>LanShareService.Send(target,path,alias,code,(done,total)=>
                    QueueLanUi(()=>{if(lanSending==cts)SetLanProgress(lanSendBar,lanSendState,done,total,"Gönderiliyor");}),cts.Token));
                lanSendState.Text="Dosya alıcının bilgisayarına kaydedildi.";
            }catch(Exception e){
                var cause=e.GetBaseException();
                lanSendState.Text=cts.IsCancellationRequested?"Gönderim iptal edildi. Tamamlanmış bir kopya varsa alıcıdan silinmez.":
                    cause is System.Security.Authentication.AuthenticationException?"Alıcının kimliği doğrulanamadı. Doğru IP'yi ve güncel davet kodunu kontrol et.":
                    cause is System.Net.Sockets.SocketException?"Alıcıya ulaşılamadı. IP'yi, alımın açık olduğunu ve Windows Özel ağ izinlerini kontrol et.":
                    "Gönderilemedi: "+cause.Message;
            }finally{
                Array.Clear(code,0,code.Length);lanSending=null;cts.Dispose();
                lanSend.IsEnabled=true;lanCancel.IsEnabled=false;lanSendBar.Visibility=Visibility.Collapsed;
            }
        }
        static void SetLanProgress(ProgressBar bar,TextBlock caption,long done,long total,string prefix){
            bar.Visibility=Visibility.Visible;bar.Value=total==0?100:100d*done/total;
            caption.Text=prefix+" · "+LanSize(done)+" / "+LanSize(total);
        }
        static string LanSize(long bytes){
            if(bytes<1024)return bytes.ToString("N0",CultureInfo.CurrentCulture)+" bayt";
            if(bytes<1024L*1024)return (bytes/1024d).ToString("N1",CultureInfo.CurrentCulture)+" KB";
            if(bytes<1024L*1024*1024)return (bytes/(1024d*1024)).ToString("N1",CultureInfo.CurrentCulture)+" MB";
            return (bytes/(1024d*1024*1024)).ToString("N1",CultureInfo.CurrentCulture)+" GB";
        }
    }
}
