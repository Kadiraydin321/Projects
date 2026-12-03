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
        readonly TextBlock lanListenState=Note("Alım kapalı");
        readonly TextBlock lanLocalAddresses=Note("");
        readonly TextBlock lanPeerChoice=Note("");
        readonly TextBlock lanInviteFeedback=Note("");
        readonly TextBlock lanDiscoveryState=Note("Alıcı, kendi ekranında önce alımı açmalı.");
        readonly TextBlock lanSendState=Note(""), lanReceiveState=Note("");
        readonly ProgressBar lanSendBar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed};
        readonly ProgressBar lanReceiveBar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed};
        DataGrid lanPeers;
        Button lanToggle,lanCopy,lanDiscover,lanSend,lanCancel,lanFolderButton;
        bool lanStarting;
        long lanGeneration;

        UIElement BuildLanShare() {
            var panel=new DockPanel{Margin=new Thickness(16,12,16,12)};
            var intro=LanGuide("İki bilgisayarda da PC Manager açık ve aynı ağda olmalı.");
            DockPanel.SetDock(intro,Dock.Top);panel.Children.Add(intro);
            var roles=new TabControl{Margin=new Thickness(0,12,0,0)};
            roles.Items.Add(new TabItem {Header="Gönderiyorum",Content=LanScroll(BuildLanSendView())});
            roles.Items.Add(new TabItem {Header="Alıyorum",Content=LanScroll(BuildLanReceiveView())});
            roles.SelectedIndex=0;
            panel.Children.Add(roles);
            return panel;
        }
        static ScrollViewer LanScroll(StackPanel content) {
            content.Margin=new Thickness(10);
            return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=content};
        }
        static Border LanGuide(string text){
            var item=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap};
            var border=new Border{Child=item,Padding=new Thickness(11,8,11,8),CornerRadius=new CornerRadius(7),
                BorderThickness=new Thickness(1)};
            border.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            border.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            return border;
        }
        static StackPanel LanStep(StackPanel owner,string marker,string title,string hint=null){
            var section=new StackPanel();
            var head=new DockPanel();
            var number=new Border{Width=26,Height=26,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,8,0),
                Child=new TextBlock{Text=marker,HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.SemiBold}};
            number.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            DockPanel.SetDock(number,Dock.Left);head.Children.Add(number);
            head.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,
                TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold,FontSize=14});
            section.Children.Add(head);
            if(hint!=null)section.Children.Add(Note(hint));
            var card=new Border{Child=section,Padding=new Thickness(12,9,12,7),CornerRadius=new CornerRadius(8),
                BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,8)};
            card.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            owner.Children.Add(card);return section;
        }
        StackPanel BuildLanReceiveView(){
            var view=new StackPanel();
            var receive=LanStep(view,"1","Dosya almayı aç","Dosyanın kaydedileceği klasörü buradan değiştirebilirsin.");
            lanFolderPath.Text=lanFolder;
            var folderRow=new DockPanel();
            var folderActions=new WrapPanel();DockPanel.SetDock(folderActions,Dock.Right);folderRow.Children.Add(folderActions);
            lanFolderButton=Add(folderActions,"Klasör seç…",(s,e)=>ChooseLanFolder());
            folderRow.Children.Add(lanFolderPath);receive.Children.Add(folderRow);
            var start=Buttons();receive.Children.Add(start);
            lanToggle=Add(start,"Alımı aç",async(s,e)=>await ToggleLanReceiver());lanToggle.Tag="primary";
            receive.Children.Add(lanListenState);
            receive.Children.Add(lanLocalAddresses);lanLocalAddresses.Visibility=Visibility.Collapsed;
            var invite=LanStep(view,"2","Kodu gönderene ver","Kodu sadece dosya beklediğin kişiye gönder. Alımı kapattığında kod geçersiz olur.");
            var actions=Buttons();invite.Children.Add(actions);
            lanCopy=Add(actions,"Davet kodunu kopyala",(s,e)=>CopyLanInvitation());lanCopy.IsEnabled=false;
            invite.Children.Add(lanInviteFeedback);lanInviteFeedback.Visibility=Visibility.Collapsed;
            var accept=LanStep(view,"3","Gelen isteği onayla","Dosyayı bekliyorsan bildirimde Kabul et’e bas. Dosya kendiliğinden açılmaz.");
            var alias=new Expander{Header="Ağda görünen adı değiştir",Margin=new Thickness(0,3,0,5)};
            var aliasPanel=new StackPanel{Margin=new Thickness(2,3,0,0)};
            Field(aliasPanel,"Bu bilgisayarın adı",lanAlias);alias.Content=aliasPanel;
            view.Children.Add(alias);
            accept.Children.Add(lanReceiveState);accept.Children.Add(lanReceiveBar);
            return view;
        }
        StackPanel BuildLanSendView(){
            var view=new StackPanel();
            var find=LanStep(view,"1","Alıcıyı seç");
            var discoverActions=Buttons();find.Children.Add(discoverActions);
            lanDiscover=Add(discoverActions,"Bilgisayarları bul",async(s,e)=>await FindLanPeers());lanDiscover.Tag="primary";
            find.Children.Add(lanDiscoveryState);
            lanPeers=Table(new[]{"Bilgisayar|Name","IP adresi|Address"});
            lanPeers.MaxHeight=135;lanPeers.Visibility=Visibility.Collapsed;
            lanPeers.SelectionChanged+=(s,e)=>{
                if(lanPeers.SelectedItem is LanShareService.Peer row)lanAddress.Text=row.Address;
            };
            lanAddress.TextChanged+=(s,e)=>{
                var address=lanAddress.Text.Trim();
                var peer=lanPeers.SelectedItem as LanShareService.Peer;
                if(peer!=null&&!string.Equals(peer.Address,address,StringComparison.Ordinal))lanPeers.SelectedItem=null;
                lanPeerChoice.Text=address.Length==0?"":peer!=null&&peer.Address==address?"Seçilen: "+peer.Name+" ("+address+")":"Alıcı IP’si: "+address;
                lanPeerChoice.Visibility=address.Length==0?Visibility.Collapsed:Visibility.Visible;
            };
            find.Children.Add(lanPeers);find.Children.Add(lanPeerChoice);lanPeerChoice.Visibility=Visibility.Collapsed;
            var manual=new Expander{Header="Listede yoksa IP adresini yaz",Margin=new Thickness(0,7,0,3)};
            var manualPanel=new StackPanel();
            Field(manualPanel,"Alıcı ekranında görünen IP adresi",lanAddress);manual.Content=manualPanel;
            find.Children.Add(manual);
            var code=LanStep(view,"2","Alıcının davet kodunu yapıştır");
            Field(code,"Davet kodu",lanInvitation);
            System.Windows.Automation.AutomationProperties.SetName(lanInvitation,"Alıcının davet kodu");
            var file=LanStep(view,"3","Dosyayı seç ve gönder");
            var pathRow=new DockPanel{Margin=new Thickness(0,8,0,0)};
            var fileActions=new WrapPanel();DockPanel.SetDock(fileActions,Dock.Right);pathRow.Children.Add(fileActions);
            Add(fileActions,"Dosya seç…",(s,e)=>{
                var dialog=new OpenFileDialog{CheckFileExists=true,Multiselect=false,Title="Gönderilecek dosyayı seç"};
                if(dialog.ShowDialog(this)==true)lanSendPath.Text=dialog.FileName;
            });
            lanSendPath.ToolTip="Bir dosyayı buraya bırakabilir veya Dosya seç düğmesini kullanabilirsin.";
            System.Windows.Automation.AutomationProperties.SetName(lanSendPath,"Gönderilecek dosya");
            lanSendPath.PreviewDragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            lanSendPath.PreviewDrop+=(s,e)=>{
                if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length==1&&File.Exists(files[0]))lanSendPath.Text=files[0];
                else lanSendState.Text="Bir seferde bir dosya bırak.";
                e.Handled=true;
            };
            pathRow.Children.Add(lanSendPath);file.Children.Add(pathRow);
            var actions=Buttons();file.Children.Add(actions);
            lanSend=Add(actions,"Gönder",async(s,e)=>await SendLanFile());lanSend.Tag="primary";
            lanCancel=Add(actions,"İptal",(s,e)=>lanSending?.Cancel());lanCancel.Visibility=Visibility.Collapsed;
            file.Children.Add(lanSendState);file.Children.Add(lanSendBar);
            var help=new Expander{Header="Bağlantı sorunu mu var?",Margin=new Thickness(0,2,0,4)};
            help.Content=Note("Alıcının alımı açtığını ve iki bilgisayarın aynı ağda olduğunu kontrol et. PC listede yoksa IP adresini elle yaz. Kurum ağı veya misafir Wi‑Fi cihazları birbirinden ayırıyorsa bağlantı kurulamayabilir. Güvenlik duvarını kapatmana gerek yok.");
            view.Children.Add(help);return view;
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
                lanToggle.Content="Alımı kapat";lanToggle.Tag=null;lanCopy.IsEnabled=true;lanCopy.Tag="primary";
                lanListenState.Text="Alım açık. Şimdi davet kodunu kopyala.";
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
            lanToggle.Content="Alımı aç";lanToggle.Tag="primary";lanAlias.IsEnabled=true;lanCopy.IsEnabled=false;lanCopy.Tag=null;
            lanLocalAddresses.Text="";lanLocalAddresses.Visibility=Visibility.Collapsed;
            lanInviteFeedback.Text="";lanInviteFeedback.Visibility=Visibility.Collapsed;
            lanListenState.Text="Alım kapalı";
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
            lanDiscover.IsEnabled=false;lanDiscoveryState.Text="Bilgisayarlar aranıyor…";
            try{
                var peers=await Task.Run((Func<LanShareService.Peer[]>)LanShareService.Discover);
                lanPeers.ItemsSource=peers;
                lanPeers.Visibility=peers.Length>0?Visibility.Visible:Visibility.Collapsed;
                lanDiscoveryState.Text=peers.Length==0?"Cihaz bulunamadı. Alımı açık olan bilgisayarın IPv4 adresini elle girebilirsin.":
                    peers.Length.ToString(CultureInfo.CurrentCulture)+" cihaz bulundu. Adres için listeden seç.";
            }catch(Exception ex){lanDiscoveryState.Text="Keşif tamamlanamadı: "+ex.GetBaseException().Message;}
            finally{lanDiscover.IsEnabled=true;}
        }
        async Task SendLanFile() {
            if(lanSending!=null)return;
            if(string.IsNullOrWhiteSpace(lanAddress.Text)){lanSendState.Text="1. adımda alıcıyı seç veya IP adresini yaz.";return;}
            if(string.IsNullOrWhiteSpace(lanInvitation.Password)){lanSendState.Text="2. adımda alıcının davet kodunu yapıştır.";lanInvitation.Focus();return;}
            if(string.IsNullOrWhiteSpace(lanSendPath.Text)){lanSendState.Text="3. adımda göndereceğin dosyayı seç.";return;}
            byte[] code;
            try {code=LanShareProtocol.ParseCode(lanInvitation.Password);}
            catch(IOException e){lanSendState.Text=e.Message;return;}
            var path=lanSendPath.Text;var target=lanAddress.Text.Trim();var alias=lanAlias.Text;
            var cts=lanSending=new CancellationTokenSource();
            lanSend.IsEnabled=false;lanCancel.Visibility=Visibility.Visible;lanInvitation.Clear();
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
                lanSend.IsEnabled=true;lanCancel.Visibility=Visibility.Collapsed;lanSendBar.Visibility=Visibility.Collapsed;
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
