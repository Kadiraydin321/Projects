using System;
using System.Globalization;
using System.IO;
using System.Linq;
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
        LocalSendReceiver lanMobileReceiver;
        LocalSendDiscovery.Peer lanMobilePeer;
        byte[] lanFingerprint;
        long lanTargetRevision;
        CancellationTokenSource lanSending;
        Window lanQuestion;
        TaskCompletionSource<string> lanPendingDecision;
        string lanFolder=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        readonly TextBox lanAlias=new TextBox{MaxLength=60,Text=Environment.MachineName};
        readonly TextBox lanAddress=new TextBox{MaxLength=15};
        readonly PasswordBox lanInvitation=new PasswordBox{MaxLength=179};
        readonly PasswordBox lanPhonePin=new PasswordBox{MaxLength=16};
        StackPanel lanInviteForm,lanPhoneForm;
        readonly TextBlock lanAutomaticHint=Note("Davet kodu gerekmez. Alıcı isteği kabul edince aktarım başlar.");
        Button lanEnableMobile;
        int lanApprovalBusy;
        string lanSelectedFile="";
        long lanFileRevision;
        readonly TextBox lanFolderPath=new TextBox{IsReadOnly=true};
        readonly InlineNotice lanListenState=new InlineNotice("Alım kapalı · Ağda görünmüyorsun");
        readonly TextBlock lanLocalAddresses=Note("");
        readonly TextBlock lanPeerChoice=Note("");
        readonly TextBlock lanFileName=new TextBlock{FontSize=16,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
        readonly InlineNotice lanFileTip=new InlineNotice("");
        readonly InlineNotice lanCodeStatus=new InlineNotice("");
        readonly TextBlock lanMyName=new TextBlock{FontSize=24,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center};
        readonly InlineNotice lanInviteFeedback=new InlineNotice("");
        readonly InlineNotice lanDiscoveryState=new InlineNotice("Yakındaki bilgisayarları görmek için Yenile’ye bas.");
        readonly InlineNotice lanSendState=new InlineNotice(""), lanReceiveState=new InlineNotice();
        readonly InlineNotice lanFolderNotice=new InlineNotice(),lanManualNotice=new InlineNotice(),lanMobileNotice=new InlineNotice();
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
            lanRoles.Items.Add(new TabItem {Header="Dosya gönder",Content=LanScroll(BuildLanSendView())});
            lanRoles.Items.Add(new TabItem {Header="Dosya al",Content=LanScroll(BuildLanReceiveView())});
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
            LanCenter(lanLocalAddresses);receive.Children.Add(lanLocalAddresses);lanLocalAddresses.Visibility=Visibility.Collapsed;
            var start=Buttons();start.HorizontalAlignment=HorizontalAlignment.Center;receive.Children.Add(start);
            lanToggle=Add(start,"Alımı aç",async(s,e)=>await ToggleLanReceiver());lanToggle.Tag="lan-primary";
            LanCenter(lanListenState);receive.Children.Add(lanListenState);
            var legacy=new Expander{Header="Eski sürümle aktarım",HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,6,0,0)};
            var legacyBody=new StackPanel();
            var legacyActions=Buttons();legacyActions.HorizontalAlignment=HorizontalAlignment.Center;legacyBody.Children.Add(legacyActions);
            lanCopy=Add(legacyActions,"Davet kodunu kopyala",(s,e)=>CopyLanInvitation());lanCopy.IsEnabled=false;
            LanCenter(lanInviteFeedback);legacyBody.Children.Add(lanInviteFeedback);lanInviteFeedback.Visibility=Visibility.Collapsed;
            legacy.Content=legacyBody;receive.Children.Add(legacy);
            view.Children.Add(LanCard(receive,true));

            var folder=new StackPanel();folder.Children.Add(LanTitle("Kayıt klasörü"));
            lanFolderPath.Text=lanFolder;
            if(!Directory.Exists(lanFolder))lanFolderNotice.Warn("Masaüstü bulunamadı. Dosya almadan önce bir klasör seç.");
            var folderRow=new DockPanel{Margin=new Thickness(0,8,0,0)};
            var folderActions=new WrapPanel();DockPanel.SetDock(folderActions,Dock.Right);folderRow.Children.Add(folderActions);
            Add(folderActions,"Değiştir…",(s,e)=>ChooseLanFolder());
            folderRow.Children.Add(lanFolderPath);folder.Children.Add(folderRow);folder.Children.Add(lanFolderNotice);
            folder.Children.Add(Note("Müdür veya telefondaki LocalSend’de bu bilgisayarı seç. Yalnızca beklediğin dosyada Kabul et’e bas."));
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
                    lanFileTip.Warn("Bir seferde tek dosya bırak.");e.Effects=DragDropEffects.None;return;
                }
                e.Effects=DragDropEffects.Copy;
                long revision=++lanFileRevision;
                bool exists=await Task.Run(()=>File.Exists(paths[0]));
                if(closing||lanSending!=null||revision!=lanFileRevision)return;
                if(exists)SetLanSelectedFile(paths[0]);else lanFileTip.Error("Bu dosya okunamadı. Başka bir dosya seç.");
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
            lanEnableMobile=Add(discoverActions,"LocalSend’i aç",async(s,e)=>{
                lanMobileNotice.Text="LocalSend hazırlanıyor…";
                await StartLanReceiving();
                if(lanMobileReceiver!=null)lanMobileNotice.Success("LocalSend açık.");
                else lanMobileNotice.Error("LocalSend açılamadı. "+lanListenState.Text);
                await FindLanPeers();
            });
            nearbyHeader.Children.Add(LanTitle("Yakındaki cihazlar"));nearby.Children.Add(nearbyHeader);
            nearby.Children.Add(lanMobileNotice);nearby.Children.Add(lanDiscoveryState);
            lanDeviceCards=new WrapPanel();
            nearby.Children.Add(new ScrollViewer{MaxHeight=215,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=lanDeviceCards});
            var manual=new Expander{Header="IP adresiyle gönder",Margin=new Thickness(0,7,0,3)};
            var manualPanel=new StackPanel();
            Field(manualPanel,"Al ekranında yazan IP adresi",lanAddress);
            var manualActions=Buttons();manualPanel.Children.Add(manualActions);
            Add(manualActions,"Bu IP’yi kullan",async(s,e)=>{
                if(lanSending!=null)return;
                lanManualNotice.Text="";
                string value=lanAddress.Text.Trim();
                if(!IPAddress.TryParse(value,out var ip)||ip.ToString()!=value||!LanShareProtocol.PrivateIp(ip)){
                    lanManualNotice.FieldError(lanAddress,"Al ekranında yazan yerel IPv4 adresini gir. Örnek: 192.168.1.25.");return;
                }
                if(lanSelectedFile.Length==0){ChooseLanTarget("IP ile alıcı",value);return;}
                var button=(Button)s;
                long request=++lanTargetRevision;
                button.IsEnabled=false;lanManualNotice.Text="Alıcı aranıyor…";
                try{
                    var peer=await Task.Run(()=>LanShareService.Discover(ip).FirstOrDefault());
                    if(closing||request!=lanTargetRevision||value!=lanAddress.Text.Trim())return;
                    if(peer==null)lanManualNotice.Warn("Alıcı bulunamadı. Alımın açık ve iki bilgisayarın aynı ağda olduğunu kontrol et.");
                    else lanManualNotice.Text="";
                    ChooseLanTarget(peer?.Name??"IP ile alıcı",value,null,peer?.Fingerprint);
                }catch(Exception ex){
                    if(!closing&&request==lanTargetRevision)lanManualNotice.Error("Alıcı aranamadı: "+ex.GetBaseException().Message);
                }finally{button.IsEnabled=true;}
            });
            manualPanel.Children.Add(lanManualNotice);lanManualNotice.ClearOnEdit(lanAddress);
            manual.Content=manualPanel;nearby.Children.Add(manual);
            lanSearchArea=nearby;view.Children.Add(LanCard(nearby));

            var confirm=new StackPanel();confirm.Children.Add(LanTitle("Gönderimi onayla"));
            confirm.Children.Add(lanPeerChoice);
            confirm.Children.Add(lanAutomaticHint);
            lanInviteForm=new StackPanel();
            lanInviteForm.Children.Add(Note("Alıcı bulunamadıysa ağ ayarını kontrol et. Eski Müdür sürümlerinde davet kodunu kopyalayıp buraya yapıştırmak gerekir."));
            Field(lanInviteForm,"Eski sürüm davet kodu",lanInvitation);confirm.Children.Add(lanInviteForm);
            lanPhoneForm=new StackPanel();
            lanPhoneForm.Children.Add(Note("LocalSend’de davet kodu gerekmez. Yalnızca beklediğin cihazı seç."));
            Field(lanPhoneForm,"Telefon alım PIN’i (varsa)",lanPhonePin);
            confirm.Children.Add(lanPhoneForm);confirm.Children.Add(lanCodeStatus);
            lanInvitation.PasswordChanged+=(s,e)=>lanCodeStatus.Text="";
            lanPhonePin.PasswordChanged+=(s,e)=>lanCodeStatus.Text="";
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
            ++lanTargetRevision;lanTargetAddress=null;lanTargetName=null;lanMobilePeer=null;lanFingerprint=null;lanInvitation.Clear();lanPhonePin.Clear();lanCodeStatus.Text="";
            if(lanConfirm!=null)lanConfirm.Visibility=Visibility.Collapsed;
        }
        void ChooseLanTarget(string display,string address,LocalSendDiscovery.Peer mobile=null,byte[] fingerprint=null){
            if(lanSending!=null)return;
            if(lanSelectedFile.Length==0){
                lanFileTip.Warn("Önce bir dosya seç.");
                lanFilePicker.BringIntoView();return;
            }
            if(!IPAddress.TryParse(address,out var ip)||ip.ToString()!=address||!LanShareProtocol.PrivateIp(ip)){
                lanDiscoveryState.Warn("Alıcının yerel IPv4 adresini kontrol et.");return;
            }
            ResetLanTarget();lanTargetName=display;lanTargetAddress=address;lanMobilePeer=mobile;lanFingerprint=fingerprint;
            lanAutomaticHint.Visibility=fingerprint!=null?Visibility.Visible:Visibility.Collapsed;
            lanInviteForm.Visibility=mobile==null&&fingerprint==null?Visibility.Visible:Visibility.Collapsed;
            lanPhoneForm.Visibility=mobile==null?Visibility.Collapsed:Visibility.Visible;
            lanPeerChoice.Text=display+"  ·  "+address+"\n"+Path.GetFileName(lanSelectedFile);
            lanSendState.Text="";
            lanConfirm.Visibility=Visibility.Visible;lanConfirm.BringIntoView();
            if(mobile==null&&fingerprint==null)lanInvitation.Focus();
        }
        void RenderLanPeers(LanShareService.Peer[] peers,LocalSendDiscovery.Peer[] phones) {
            lanDeviceCards.Children.Clear();
            foreach(var peer in phones)AddLanPeerCard(peer.Alias,peer.Address,"LocalSend",peer);
            foreach(var peer in peers)AddLanPeerCard(peer.Name,peer.Address,"Müdür",null,peer.Fingerprint);
        }
        void AddLanPeerCard(string alias,string address,string type,LocalSendDiscovery.Peer phone,byte[] fingerprint=null){
            var details=new StackPanel{Margin=new Thickness(4,1,4,1)};
            details.Children.Add(LanGlyph(phone==null?"\uE977":"\uE8EA",19));
            details.Children.Add(new TextBlock{Text=alias,TextTrimming=TextTrimming.CharacterEllipsis,
                FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center});
            details.Children.Add(new TextBlock{Text=type+" · "+address,HorizontalAlignment=HorizontalAlignment.Center,FontSize=11});
            var button=new Button{Content=details,Width=177,Margin=new Thickness(0,0,7,7),
                ToolTip=alias+" · "+type+" · "+address,Padding=new Thickness(8,7,8,7)};
            System.Windows.Automation.AutomationProperties.SetName(button,"Alıcı: "+alias+", "+type+", "+address);
            button.Click+=(s,e)=>ChooseLanTarget(alias,address,phone,fingerprint);
            lanDeviceCards.Children.Add(button);
        }
        void ChooseLanFolder() {
            try{
                var path=ComparisonFolderPicker.Pick(this,"Dosyaların kaydedileceği klasör",lanFolder);
                if(path!=null){lanFolder=path;lanFolderPath.Text=path;lanFolderNotice.Text="";}
            }catch(Exception ex){lanFolderNotice.Error("Klasör seçici açılamadı: "+ex.Message);}
        }
        async Task ToggleLanReceiver(){
            if(lanReceiver!=null||lanMobileReceiver!=null){StopLanReceiver();return;}
            await StartLanReceiving();
        }
        async Task StartLanReceiving() {
            if(lanStarting||closing||lanReceiver!=null&&lanMobileReceiver!=null)return;
            if(!Directory.Exists(lanFolder)){lanFolderNotice.Error("Kayıt klasörü bulunamadı. “Değiştir…” ile bir klasör seç.");return;}
            lanStarting=true;lanToggle.IsEnabled=false;lanAlias.IsEnabled=false;lanEnableMobile.IsEnabled=false;
            var generation=lanReceiver!=null||lanMobileReceiver!=null?lanGeneration:++lanGeneration;
            var alias=lanAlias.Text;string nativeError=null,phoneError=null;
            bool startNative=lanReceiver==null,startLocal=lanMobileReceiver==null;
            lanListenState.Text="Alıcı hazırlanıyor…";
            Func<LanShareProtocol.Offer,IPAddress,CancellationToken,string> accept=(o,ip,ct)=>ApproveLanOffer(o,ip,ct,generation);
            var cadence=new ProgressCadence();
            Action<long,long> progress=(done,total)=>{
                if(cadence.Allow(done,total))QueueLanUi(()=>{
                    if(lanGeneration==generation)SetLanProgress(lanReceiveBar,lanReceiveState,done,total,"Alınıyor");
                });
            };
            Action<string> status=update=>QueueLanUi(()=>{
                if(lanGeneration!=generation)return;
                lanReceiveBar.Visibility=Visibility.Collapsed;
                if(update.StartsWith("Dosya alınamadı:",StringComparison.Ordinal)||update.Contains("kaydedilemedi")||update.Contains("tamamlanamadı"))lanReceiveState.Error(update);
                else lanReceiveState.Text=update;
            });
            try{
                var result=await Task.Run(()=>{
                    LanShareService native=null;LocalSendReceiver phone=null;
                    if(startNative)try{native=new LanShareService(alias,accept,progress,status);}
                    catch(Exception e){nativeError=e.GetBaseException().Message;}
                    if(startLocal)try{phone=new LocalSendReceiver(alias,accept,progress,status);}
                    catch(Exception e){phoneError=e is System.Net.Sockets.SocketException?
                        "53317 portu açılamadı. PC’de ayrı LocalSend açıksa kapatıp yeniden dene.":e.GetBaseException().Message;}
                    return Tuple.Create(native,phone);
                });
                if(closing||lanGeneration!=generation){result.Item1?.Dispose();result.Item2?.Dispose();return;}
                if(result.Item1!=null)lanReceiver=result.Item1;
                if(result.Item2!=null)lanMobileReceiver=result.Item2;
                bool active=lanReceiver!=null||lanMobileReceiver!=null;
                lanToggle.Content=active?"Alımı kapat":"Alımı aç";lanToggle.Tag=active?null:"lan-primary";
                lanCopy.IsEnabled=lanReceiver!=null;lanCopy.Tag=lanReceiver==null?null:"lan-primary";
                lanAlias.IsEnabled=!active;
                string listen=(lanMobileReceiver!=null?"Alım açık · LocalSend’de görünür":
                    active?"Müdür alımı açık · LocalSend kapalı":"Alım başlatılamadı.")+
                    (phoneError==null?"":"\nLocalSend: "+phoneError)+(nativeError==null?"":"\nMüdür: "+nativeError);
                if(phoneError!=null||nativeError!=null)lanListenState.Warn(listen);
                else lanListenState.Text=listen;
                var addresses=lanReceiver?.Addresses??lanMobileReceiver?.Addresses;
                lanLocalAddresses.Text=addresses==null?"":"Bu bilgisayarın IP adresi: "+addresses;
                lanLocalAddresses.Visibility=addresses==null?Visibility.Collapsed:Visibility.Visible;
                lanEnableMobile.Visibility=lanMobileReceiver==null?Visibility.Visible:Visibility.Collapsed;
            }finally{
                lanStarting=false;lanToggle.IsEnabled=true;lanEnableMobile.IsEnabled=true;
            }
        }
        void CopyLanInvitation(){
            if(lanReceiver==null)return;
            try{
                Clipboard.SetText(lanReceiver.Code);
                lanInviteFeedback.Success("Kod kopyalandı. Şimdi gönderene ilet.");
            }catch(System.Runtime.InteropServices.ExternalException){
                lanInviteFeedback.Warn("Pano şu anda kullanılıyor. Tekrar dene.");
            }
            lanInviteFeedback.Visibility=Visibility.Visible;
        }
        void StopLanReceiver(){
            ++lanGeneration;
            var receiver=lanReceiver;lanReceiver=null;receiver?.Dispose();
            var mobile=lanMobileReceiver;lanMobileReceiver=null;mobile?.Dispose();
            lanQuestion?.Close();lanQuestion=null;
            if(lanToggle==null)return;
            lanToggle.Content="Alımı aç";lanToggle.Tag="lan-primary";lanAlias.IsEnabled=true;lanCopy.IsEnabled=false;lanCopy.Tag=null;
            lanMobileNotice.Text="";lanLocalAddresses.Text="";lanLocalAddresses.Visibility=Visibility.Collapsed;
            lanInviteFeedback.Text="";lanInviteFeedback.Visibility=Visibility.Collapsed;
            lanListenState.Text="Alım kapalı · Ağda görünmüyorsun";
            lanReceiveState.Text="";lanReceiveBar.Visibility=Visibility.Collapsed;
            if(lanEnableMobile!=null)lanEnableMobile.Visibility=Visibility.Visible;
            if(!closing&&lanDeviceCards!=null)lanDeviceCards.Children.Clear();
        }
        void StopLanShare(){StopLanReceiver();lanSending?.Cancel();}
        void QueueLanUi(Action action){
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(()=>{if(!closing)action();}),DispatcherPriority.Background);
        }
        string ApproveLanOffer(LanShareProtocol.Offer offer,IPAddress ip,CancellationToken ct,long generation){
            if(Interlocked.CompareExchange(ref lanApprovalBusy,1,0)!=0)return null;
            try{return AwaitLanApproval(offer,ip,ct,generation);}
            finally{Volatile.Write(ref lanApprovalBusy,0);}
        }
        string AwaitLanApproval(LanShareProtocol.Offer offer,IPAddress ip,CancellationToken ct,long generation) {
            var decision=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            QueueLanUi(()=>{
                if(ct.IsCancellationRequested||decision.Task.IsCompleted||generation!=lanGeneration){decision.TrySetResult(null);return;}
                var dir=lanFolder;
                if(!Directory.Exists(dir)){
                    lanFolderNotice.Error("Kayıt klasörü artık erişilebilir değil. Bir klasör seç ve gönderimi yeniden dene.");
                    decision.TrySetResult(null);return;
                }
                bool ownerVisible=IsVisible&&WindowState!=WindowState.Minimized;
                var prompt=new Window{Title="Müdür · Dosya isteği",Width=495,SizeToContent=SizeToContent.Height,
                    ResizeMode=ResizeMode.NoResize,WindowStartupLocation=ownerVisible?WindowStartupLocation.CenterOwner:
                        WindowStartupLocation.CenterScreen,ShowInTaskbar=!ownerVisible,
                    Background=Background,Foreground=Foreground};
                if(ownerVisible)prompt.Owner=this;
                lanQuestion=prompt;lanPendingDecision=decision;
                var card=Section();
                card.Children.Add(LanTitle("Gelen dosya isteği"));
                card.Children.Add(Note("Gönderen: "+offer.Alias+" ("+ip+")\nDosya: "+offer.Name+"\nBoyut: "+LanSize(offer.Size)+"\nKayıt klasörü: "+dir));
                card.Children.Add(Note(offer.Automatic?
                    "Bu istek aynı ağdan geldi. Cihaz adı kimlik kanıtı değildir; dosyayı beklemiyorsan reddet.":
                    "Cihaz adı gönderenin beyanıdır. Dosyayı beklemiyorsan reddet."));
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
                var local=lanMobileReceiver;
                var peers=await Task.Run(()=>{
                    local?.Announce();
                    return LanShareService.Discover();
                });
                if(local!=null)await Task.Delay(750);
                if(closing)return;
                var phones=local==lanMobileReceiver?local?.Snapshot()??Array.Empty<LocalSendDiscovery.Peer>():Array.Empty<LocalSendDiscovery.Peer>();
                RenderLanPeers(peers,phones);
                var count=peers.Length+phones.Length;
                lanDiscoveryState.Text=count==0?"Cihaz bulunamadı. Telefonda LocalSend’i açık tut ve Yenile’ye bas.":
                    count.ToString(CultureInfo.CurrentCulture)+" cihaz bulundu. Göndermek için bir karta tıkla.";
                if(lanMobileReceiver==null)lanDiscoveryState.Text+=" Telefonu görmek için LocalSend’i aç.";
            }catch(Exception ex){if(!closing)lanDiscoveryState.Error("Cihazlar bulunamadı: "+ex.GetBaseException().Message);}
            finally{lanSearching=false;lanDiscover.IsEnabled=true;}
        }
        async Task SendLanFile() {
            if(lanSending!=null)return;
            if(string.IsNullOrEmpty(lanTargetAddress))return;
            var mobile=lanMobilePeer;
            if(mobile==null&&lanFingerprint==null&&string.IsNullOrWhiteSpace(lanInvitation.Password)){lanCodeStatus.FieldError(lanInvitation,"Alıcının davet kodunu yapıştır.");return;}
            if(string.IsNullOrWhiteSpace(lanSelectedFile)){lanFileTip.Warn("Önce göndereceğin dosyayı seç.");lanFilePicker.BringIntoView();return;}
            byte[] code=null;
            string pin=lanPhonePin.Password;
            var localReceiver=lanMobileReceiver;
            if(mobile!=null&&localReceiver==null){lanCodeStatus.Warn("LocalSend’i yeniden aç ve cihazları yenile.");return;}
            try {if(mobile==null)code=lanFingerprint!=null?(byte[])lanFingerprint.Clone():LanShareProtocol.ParseCode(lanInvitation.Password);}
            catch(IOException e){lanCodeStatus.FieldError(lanInvitation,e.Message);return;}
            var path=lanSelectedFile;var target=lanTargetAddress;var alias=lanAlias.Text;
            var cts=lanSending=new CancellationTokenSource();
            lanFilePicker.IsEnabled=false;lanSearchArea.IsEnabled=false;
            lanConfirm.Visibility=Visibility.Collapsed;lanCancel.Visibility=Visibility.Visible;lanInvitation.Clear();lanCodeStatus.Text="";
            lanCancel.BringIntoView();
            lanSendState.Text="Alıcıya bağlanılıyor; dosya onayı bekleniyor…";
            try {
                var cadence=new ProgressCadence();
                Action<long,long> progress=(done,total)=>{
                    if(cadence.Allow(done,total))QueueLanUi(()=>{
                        if(lanSending==cts)SetLanProgress(lanSendBar,lanSendState,done,total,"Gönderiliyor");
                    });
                };
                await Task.Run(()=>{
                    if(mobile==null)LanShareService.Send(target,path,alias,code,progress,cts.Token);
                    else{
                        using(var identity=localReceiver.CopyIdentity())
                            LocalSendClient.Send(mobile,path,alias,identity,pin,progress,cts.Token);
                    }
                },cts.Token);
                lanSendState.Success("Gönderildi · "+lanTargetName);
                ResetLanTarget();
            }catch(Exception e){
                var cause=e.GetBaseException();
                if(cts.IsCancellationRequested)lanSendState.Text="Gönderim iptal edildi. Tamamlanmış bir kopya varsa alıcıdan silinmez.";
                else lanSendState.Error(
                    cause is System.Security.Authentication.AuthenticationException?(mobile!=null?
                        "LocalSend cihazı doğrulanamadı. Listeyi yenile ve doğru cihazı seç.":
                        lanFingerprint!=null?"Alıcının ağ kimliği değişti. Listeyi yenile ve alıcıyı yeniden seç.":
                        "Alıcının kimliği doğrulanamadı. IP’yi ve güncel davet kodunu kontrol et.") :
                    cause is System.Net.Sockets.SocketException?"Alıcıya ulaşılamadı. IP'yi, alımın açık olduğunu ve Windows Özel ağ izinlerini kontrol et.":
                    "Gönderilemedi: "+cause.Message);
            }finally{
                if(code!=null)Array.Clear(code,0,code.Length);lanSending=null;cts.Dispose();
                lanFilePicker.IsEnabled=true;lanSearchArea.IsEnabled=true;
                lanCancel.Visibility=Visibility.Collapsed;lanSendBar.Visibility=Visibility.Collapsed;
                if(lanTargetAddress!=null){
                    lanConfirm.Visibility=Visibility.Visible;lanSendState.BringIntoView();
                }
            }
        }
        static void SetLanProgress(ProgressBar bar,InlineNotice caption,long done,long total,string prefix){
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
