using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        string lanSelectedFile="";
        long lanFileRevision;
        readonly TextBox lanFolderPath=new TextBox{IsReadOnly=true};
        readonly TextBlock lanListenState=Note("Alım kapalı · Ağda görünmüyorsun");
        readonly TextBlock lanLocalAddresses=Note("");
        readonly TextBlock lanPeerChoice=Note("");
        readonly TextBlock lanFileName=new TextBlock{FontSize=16,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
        readonly TextBlock lanFileTip=Note("");
        readonly TextBlock lanCodeStatus=Note("");
        readonly TextBlock lanMyName=new TextBlock{FontSize=24,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center};
        readonly TextBlock lanInviteFeedback=Note("");
        readonly TextBlock lanDiscoveryState=Note("Yakındaki bilgisayarları görmek için Yenile’ye bas.");
        readonly TextBlock lanSendState=Note(""), lanReceiveState=Note("");
        readonly ProgressBar lanSendBar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed};
        readonly ProgressBar lanReceiveBar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed};
        WrapPanel lanDeviceCards;
        TabControl lanRoles;
        Border lanConfirm;
        FrameworkElement lanFilePicker,lanSearchArea;
        string lanTargetName;
        Button lanToggle,lanCopy,lanDiscover,lanCancel,lanChooseFile,lanClearFile;
        bool lanStarting,lanSearching;
        long lanGeneration;

        UIElement BuildLanShare() {
            var panel=new DockPanel{Margin=new Thickness(16,13,16,12)};
            lanRoles=new TabControl();
            lanRoles.Items.Add(new TabItem {Header="Gönder",Content=LanScroll(BuildLanSendView())});
            lanRoles.Items.Add(new TabItem {Header="Al",Content=LanScroll(BuildLanReceiveView())});
            lanRoles.SelectedIndex=0;
            lanRoles.SelectionChanged+=async(s,e)=>{
                if(e.Source==lanRoles)await RefreshLanOnOpen();
            };
            panel.Children.Add(lanRoles);
            return panel;
        }
        Task RefreshLanOnOpen()=>!closing&&ActiveModule?.Id=="lan-share"&&lanRoles?.SelectedIndex==0
            ?FindLanPeers():Task.CompletedTask;
        static ScrollViewer LanScroll(StackPanel content) {
            content.Margin=new Thickness(12);
            return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=content};
        }
        static Border LanCard(UIElement content,bool accent=false){
            var border=new Border{Child=content,Padding=new Thickness(14,12,14,12),CornerRadius=new CornerRadius(12),
                Margin=new Thickness(0,0,0,10),BorderThickness=new Thickness(1)};
            border.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            if(accent)border.SetResourceReference(Border.BackgroundProperty,"LanSoft");
            return border;
        }
        static TextBlock LanGlyph(string code,double size){
            var icon=new TextBlock{Text=code,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=size,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,0,3)};
            icon.SetResourceReference(TextBlock.ForegroundProperty,"LanInk");return icon;
        }
        static TextBlock LanTitle(string value)=>new TextBlock{Text=value,FontSize=19,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
        static void LanCenter(TextBlock block){block.TextAlignment=TextAlignment.Center;block.HorizontalAlignment=HorizontalAlignment.Center;}
        StackPanel BuildLanReceiveView(){
            var view=new StackPanel();
            var receive=new StackPanel();
            receive.Children.Add(LanGlyph("\uE7F8",31));
            lanMyName.Text=LanShareProtocol.SafeAlias(lanAlias.Text);receive.Children.Add(lanMyName);
            lanAlias.TextChanged+=(s,e)=>lanMyName.Text=LanShareProtocol.SafeAlias(lanAlias.Text);
            LanCenter(lanListenState);receive.Children.Add(lanListenState);
            LanCenter(lanLocalAddresses);receive.Children.Add(lanLocalAddresses);lanLocalAddresses.Visibility=Visibility.Collapsed;
            var start=Buttons();start.HorizontalAlignment=HorizontalAlignment.Center;receive.Children.Add(start);
            lanToggle=Add(start,"Alımı aç",async(s,e)=>await ToggleLanReceiver());lanToggle.Tag="lan-primary";
            lanCopy=Add(start,"Davet kodunu kopyala",(s,e)=>CopyLanInvitation());lanCopy.IsEnabled=false;
            LanCenter(lanInviteFeedback);receive.Children.Add(lanInviteFeedback);lanInviteFeedback.Visibility=Visibility.Collapsed;
            view.Children.Add(LanCard(receive,true));

            var folder=new StackPanel();folder.Children.Add(LanTitle("Kayıt klasörü"));
            lanFolderPath.Text=lanFolder;
            var folderRow=new DockPanel{Margin=new Thickness(0,8,0,0)};
            var folderActions=new WrapPanel();DockPanel.SetDock(folderActions,Dock.Right);folderRow.Children.Add(folderActions);
            Add(folderActions,"Değiştir…",(s,e)=>ChooseLanFolder());
            folderRow.Children.Add(lanFolderPath);folder.Children.Add(folderRow);
            folder.Children.Add(Note("Davet kodunu gönderene ver. Dosya isteği gelince Kabul et’e bas."));
            folder.Children.Add(lanReceiveState);folder.Children.Add(lanReceiveBar);
            view.Children.Add(LanCard(folder));

            var alias=new Expander{Header="Ağda görünen adı değiştir",Margin=new Thickness(0,3,0,5)};
            var aliasPanel=new StackPanel{Margin=new Thickness(2,3,0,0)};
            Field(aliasPanel,"Bu bilgisayarın adı",lanAlias);alias.Content=aliasPanel;
            view.Children.Add(alias);return view;
        }
        StackPanel BuildLanSendView(){
            var view=new StackPanel();
            var selection=new StackPanel();selection.Children.Add(LanTitle("Dosya seçimi"));
            var pickContent=new StackPanel{Margin=new Thickness(9)};
            pickContent.Children.Add(LanGlyph("\uE8A5",22));
            pickContent.Children.Add(lanFileName);
            LanCenter(lanFileName);LanCenter(lanFileTip);pickContent.Children.Add(lanFileTip);
            var drop=LanCard(pickContent,true);drop.Margin=new Thickness(0,8,0,0);drop.AllowDrop=true;
            drop.PreviewDragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop,false)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            drop.PreviewDrop+=async(s,e)=>{
                var paths=e.Data.GetData(DataFormats.FileDrop,false) as string[];
                e.Handled=true;
                if(lanSending!=null||paths==null||paths.Length!=1){
                    lanFileTip.Text="Bir seferde tek dosya bırak.";e.Effects=DragDropEffects.None;return;
                }
                e.Effects=DragDropEffects.Copy;
                long revision=++lanFileRevision;
                bool exists=await Task.Run(()=>File.Exists(paths[0]));
                if(closing||lanSending!=null||revision!=lanFileRevision)return;
                if(exists)SetLanSelectedFile(paths[0]);else lanFileTip.Text="Bu dosya okunamadı. Başka bir dosya seç.";
            };
            selection.Children.Add(drop);
            var fileActions=Buttons();selection.Children.Add(fileActions);
            lanChooseFile=Add(fileActions,"Dosya seç…",(s,e)=>{
                var dialog=new OpenFileDialog{CheckFileExists=true,Multiselect=false,Title="Gönderilecek dosyayı seç"};
                if(dialog.ShowDialog(this)==true)SetLanSelectedFile(dialog.FileName);
            });
            lanChooseFile.Tag="lan-primary";
            lanClearFile=Add(fileActions,"Kaldır",(s,e)=>SetLanSelectedFile(""));
            SetLanSelectedFile("");
            lanFilePicker=selection;view.Children.Add(LanCard(selection));

            var nearby=new StackPanel();
            var nearbyHeader=new DockPanel();
            var discoverActions=new WrapPanel();DockPanel.SetDock(discoverActions,Dock.Right);nearbyHeader.Children.Add(discoverActions);
            lanDiscover=Add(discoverActions,"Yenile",async(s,e)=>await FindLanPeers());
            nearbyHeader.Children.Add(LanTitle("Yakındaki cihazlar"));nearby.Children.Add(nearbyHeader);
            nearby.Children.Add(lanDiscoveryState);
            lanDeviceCards=new WrapPanel();
            nearby.Children.Add(new ScrollViewer{MaxHeight=215,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=lanDeviceCards});
            var manual=new Expander{Header="IP adresiyle gönder",Margin=new Thickness(0,7,0,3)};
            var manualPanel=new StackPanel();
            Field(manualPanel,"Al ekranında yazan IP adresi",lanAddress);
            var manualActions=Buttons();manualPanel.Children.Add(manualActions);
            Add(manualActions,"Bu IP’yi kullan",(s,e)=>ChooseLanTarget("IP ile alıcı",lanAddress.Text.Trim()));
            manual.Content=manualPanel;nearby.Children.Add(manual);
            lanSearchArea=nearby;view.Children.Add(LanCard(nearby));

            var confirm=new StackPanel();confirm.Children.Add(LanTitle("Gönderimi onayla"));
            confirm.Children.Add(lanPeerChoice);
            Field(confirm,"Alıcının davet kodu",lanInvitation);confirm.Children.Add(lanCodeStatus);
            System.Windows.Automation.AutomationProperties.SetName(lanInvitation,"Alıcının davet kodu");
            var actions=Buttons();confirm.Children.Add(actions);
            Add(actions,"Gönder",async(s,e)=>await SendLanFile()).Tag="lan-primary";
            Add(actions,"Vazgeç",(s,e)=>ResetLanTarget());
            lanConfirm=LanCard(confirm,true);lanConfirm.Visibility=Visibility.Collapsed;view.Children.Add(lanConfirm);
            var transfer=new StackPanel();transfer.Children.Add(lanSendState);transfer.Children.Add(lanSendBar);
            var transferActions=Buttons();transfer.Children.Add(transferActions);
            lanCancel=Add(transferActions,"Aktarımı iptal et",(s,e)=>lanSending?.Cancel());
            lanCancel.Visibility=Visibility.Collapsed;view.Children.Add(transfer);
            return view;
        }
        void SetLanSelectedFile(string path){
            ++lanFileRevision;lanSelectedFile=path;
            bool hasFile=path.Length>0;
            lanFileName.Text=hasFile?Path.GetFileName(path):"Dosyayı buraya bırak";
            lanFileName.ToolTip=hasFile?path:null;
            lanFileTip.Text=hasFile?"Göndermek için yakındaki bir cihazın kartına tıkla.":"Ya da aşağıdaki düğmeyle seç.";
            lanClearFile.Visibility=hasFile?Visibility.Visible:Visibility.Collapsed;
            lanChooseFile.Content=hasFile?"Dosyayı değiştir…":"Dosya seç…";
            lanSendState.Text="";
            ResetLanTarget();
        }
        string lanTargetAddress;
        void ResetLanTarget(){
            lanTargetAddress=null;lanTargetName=null;lanInvitation.Clear();lanCodeStatus.Text="";
            if(lanConfirm!=null)lanConfirm.Visibility=Visibility.Collapsed;
        }
        void ChooseLanTarget(string display,string address){
            if(lanSending!=null)return;
            if(lanSelectedFile.Length==0){
                lanFileTip.Text="Önce bir dosya seç.";
                lanFilePicker.BringIntoView();return;
            }
            if(!IPAddress.TryParse(address,out var ip)||ip.ToString()!=address||!LanShareProtocol.PrivateIp(ip)){
                lanDiscoveryState.Text="Alıcının yerel IPv4 adresini kontrol et.";return;
            }
            ResetLanTarget();lanTargetName=display;lanTargetAddress=address;
            lanPeerChoice.Text=display+"  ·  "+address+"\n"+Path.GetFileName(lanSelectedFile);
            lanSendState.Text="";
            lanConfirm.Visibility=Visibility.Visible;lanConfirm.BringIntoView();lanInvitation.Focus();
        }
        void RenderLanPeers(LanShareService.Peer[] peers) {
            lanDeviceCards.Children.Clear();
            foreach(var peer in peers){
                var details=new StackPanel {Margin=new Thickness(4,1,4,1)};
                details.Children.Add(LanGlyph("\uE977",19));
                details.Children.Add(new TextBlock{Text=peer.Name,TextTrimming=TextTrimming.CharacterEllipsis,
                    FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center});
                details.Children.Add(new TextBlock{Text=peer.Address,HorizontalAlignment=HorizontalAlignment.Center,FontSize=11});
                var button=new Button{Content=details,Width=153,Margin=new Thickness(0,0,7,7),
                    ToolTip=peer.Name+" · "+peer.Address,Padding=new Thickness(8,7,8,7)};
                System.Windows.Automation.AutomationProperties.SetName(button,"Alıcı: "+peer.Name+", "+peer.Address);
                button.Click+=(s,e)=>ChooseLanTarget(peer.Name,peer.Address);
                lanDeviceCards.Children.Add(button);
            }
        }
        static TextBlock LanHeading(string text)=>new TextBlock{Text=text,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,13,0,4)};
        void ChooseLanFolder() {
            try{
                var path=ComparisonFolderPicker.Pick(this,"Dosyaların kaydedileceği klasör",lanFolder);
                if(path!=null){lanFolder=path;lanFolderPath.Text=path;}
            }catch(Exception ex){lanListenState.Text="Klasör seçici açılamadı: "+ex.Message;}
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
                lanToggle.Content="Alımı kapat";lanToggle.Tag=null;lanCopy.IsEnabled=true;lanCopy.Tag="lan-primary";
                lanListenState.Text="Alım açık · Dosya isteği bekleniyor";
                lanLocalAddresses.Text="Bu bilgisayarın IP adresi: "+receiver.Addresses;
                lanLocalAddresses.Visibility=Visibility.Visible;
            }catch(Exception ex){
                lanListenState.Text="Alım başlatılamadı: "+ex.GetBaseException().Message;lanAlias.IsEnabled=true;
            }finally{lanStarting=false;lanToggle.IsEnabled=true;}
        }
        void CopyLanInvitation(){
            if(lanReceiver==null)return;
            try{
                Clipboard.SetText(lanReceiver.Code);
                lanInviteFeedback.Text="Kod kopyalandı. Şimdi gönderene ilet.";
            }catch(System.Runtime.InteropServices.ExternalException){
                lanInviteFeedback.Text="Pano şu anda kullanılıyor. Tekrar dene.";
            }
            lanInviteFeedback.Visibility=Visibility.Visible;
        }
        void StopLanReceiver(){
            ++lanGeneration;
            var receiver=lanReceiver;lanReceiver=null;receiver?.Dispose();
            lanQuestion?.Close();lanQuestion=null;
            if(lanToggle==null)return;
            lanToggle.Content="Alımı aç";lanToggle.Tag="lan-primary";lanAlias.IsEnabled=true;lanCopy.IsEnabled=false;lanCopy.Tag=null;
            lanLocalAddresses.Text="";lanLocalAddresses.Visibility=Visibility.Collapsed;
            lanInviteFeedback.Text="";lanInviteFeedback.Visibility=Visibility.Collapsed;
            lanListenState.Text="Alım kapalı · Ağda görünmüyorsun";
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
                Add(options,"Kabul et",(s,e)=>{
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
            if(lanSearching||closing)return;
            lanSearching=true;lanDiscover.IsEnabled=false;lanDiscoveryState.Text="Yakındaki cihazlar aranıyor…";
            try{
                var peers=await Task.Run((Func<LanShareService.Peer[]>)LanShareService.Discover);
                if(closing)return;
                RenderLanPeers(peers);
                lanDiscoveryState.Text=peers.Length==0?"Cihaz bulunamadı. Diğer bilgisayarda Al → Alımı aç seçeneğini kontrol et.":
                    peers.Length.ToString(CultureInfo.CurrentCulture)+" cihaz bulundu. Göndermek için bir karta tıkla.";
            }catch(Exception ex){if(!closing)lanDiscoveryState.Text="Cihazlar bulunamadı: "+ex.GetBaseException().Message;}
            finally{lanSearching=false;lanDiscover.IsEnabled=true;}
        }
        async Task SendLanFile() {
            if(lanSending!=null)return;
            if(string.IsNullOrEmpty(lanTargetAddress))return;
            if(string.IsNullOrWhiteSpace(lanInvitation.Password)){lanCodeStatus.Text="Alıcının davet kodunu yapıştır.";lanInvitation.Focus();return;}
            if(string.IsNullOrWhiteSpace(lanSelectedFile)){lanSendState.Text="Önce göndereceğin dosyayı seç.";return;}
            byte[] code;
            try {code=LanShareProtocol.ParseCode(lanInvitation.Password);}
            catch(IOException e){lanCodeStatus.Text=e.Message;return;}
            var path=lanSelectedFile;var target=lanTargetAddress;var alias=lanAlias.Text;
            var cts=lanSending=new CancellationTokenSource();
            lanFilePicker.IsEnabled=false;lanSearchArea.IsEnabled=false;
            lanConfirm.Visibility=Visibility.Collapsed;lanCancel.Visibility=Visibility.Visible;lanInvitation.Clear();lanCodeStatus.Text="";
            lanCancel.BringIntoView();
            lanSendState.Text="Alıcıya bağlanılıyor; dosya onayı bekleniyor…";
            try {
                await Task.Run(()=>LanShareService.Send(target,path,alias,code,(done,total)=>
                    QueueLanUi(()=>{if(lanSending==cts)SetLanProgress(lanSendBar,lanSendState,done,total,"Gönderiliyor");}),cts.Token));
                lanSendState.Text="Gönderildi · "+lanTargetName;
                ResetLanTarget();
            }catch(Exception e){
                var cause=e.GetBaseException();
                lanSendState.Text=cts.IsCancellationRequested?"Gönderim iptal edildi. Tamamlanmış bir kopya varsa alıcıdan silinmez.":
                    cause is System.Security.Authentication.AuthenticationException?"Alıcının kimliği doğrulanamadı. Doğru IP'yi ve güncel davet kodunu kontrol et.":
                    cause is System.Net.Sockets.SocketException?"Alıcıya ulaşılamadı. IP'yi, alımın açık olduğunu ve Windows Özel ağ izinlerini kontrol et.":
                    "Gönderilemedi: "+cause.Message;
            }finally{
                Array.Clear(code,0,code.Length);lanSending=null;cts.Dispose();
                lanFilePicker.IsEnabled=true;lanSearchArea.IsEnabled=true;
                lanCancel.Visibility=Visibility.Collapsed;lanSendBar.Visibility=Visibility.Collapsed;
                if(lanTargetAddress!=null){
                    lanConfirm.Visibility=Visibility.Visible;lanConfirm.BringIntoView();
                }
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
