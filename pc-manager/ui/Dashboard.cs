using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;

namespace PCManager {
    sealed partial class Screen {
        readonly DashboardPlatform dashboardPlatform=new DashboardPlatform();
        readonly TextBlock dashUser=DashText("Oturum okunuyor…",14),dashAdmin=DashText("Kontrol ediliyor…",17),
            dashAdminDetail=DashText("",12),dashRdp=DashText("Durum okunuyor…",14),
            dashUpdated=DashText("Ölçüm bekleniyor",12),
            dashCpuValue=DashText("—",26),dashRamValue=DashText("—",26),dashCpuDetails=DashText("Ölçüm bekleniyor",12),dashRamDetails=DashText("Ölçüm bekleniyor",12);
        readonly InlineNotice dashIpFeedback=new InlineNotice(),dashGrantNotice=new InlineNotice(),dashNotice=new InlineNotice();
        readonly TextBox dashIp=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=108,MinHeight=40};
        readonly StackPanel dashDisks=new StackPanel();
        readonly DashTrend dashCpuTrend=new DashTrend(),dashRamTrend=new DashTrend();
        Button dashFirewallButton,dashFirewallAllOn,dashFirewallAllOff,dashIpCopy,dashGrant;
        DashboardSessionReading dashSession;
        DashboardReading dashLast;
        bool dashChanging,dashReading,dashReadingSession,dashGrantBusy,dashGrantApplied;
        DateTime dashNextSession;
        long? dashLastSample;
        string dashDisksKey;
        readonly CultureInfo dashboardCulture=CultureInfo.GetCultureInfo("tr-TR");

        UIElement BuildDashboard(){
            var panel=Section();panel.Margin=new Thickness(16,13,16,13);
            var hero=new Grid();
            hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.15,GridUnitType.Star)});
            hero.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var machine=new StackPanel{Margin=new Thickness(0,0,9,0)};
            var computer=DashText(Environment.MachineName,25,true);
            computer.TextTrimming=TextTrimming.CharacterEllipsis;computer.TextWrapping=TextWrapping.NoWrap;
            computer.ToolTip=Environment.MachineName;
            machine.Children.Add(DashHeader("\uE977","Bilgisayar ve oturum"));
            machine.Children.Add(computer);
            machine.Children.Add(dashUser);
            hero.Children.Add(DashCard(machine,true));
            var session=new StackPanel();
            session.Children.Add(DashHeader("\uEA18","Windows hesap yetkisi"));
            dashAdmin.FontWeight=FontWeights.SemiBold;session.Children.Add(dashAdmin);
            dashAdminDetail.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            session.Children.Add(dashAdminDetail);
            var grantActions=Buttons();session.Children.Add(grantActions);
            dashGrant=Add(grantActions,"Yerel yönetici yap…",async(s,e)=>await GrantDashboardAdmin());
            dashGrant.IsEnabled=false;dashGrant.Visibility=Visibility.Collapsed;
            dashGrant.ToolTip="Windows’ta oturum açan hesabı bu bilgisayarın Yöneticiler grubuna ekler. Yetkili yönetici onayı gerekir.";
            session.Children.Add(dashGrantNotice);
            var sessionCard=DashCard(session);sessionCard.Margin=new Thickness(8,0,0,11);
            Grid.SetColumn(sessionCard,1);hero.Children.Add(sessionCard);
            panel.Children.Add(hero);

            var title=new DockPanel{Margin=new Thickness(0,8,0,7)};
            dashUpdated.Margin=new Thickness(10,0,2,0);dashUpdated.VerticalAlignment=VerticalAlignment.Center;
            dashUpdated.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            DockPanel.SetDock(dashUpdated,Dock.Right);title.Children.Add(dashUpdated);
            title.Children.Add(DashText("Kaynak kullanımı",17,true));panel.Children.Add(title);
            var meters=DashGrid();
            DashAddTile(meters,DashResourceCard("\uE950","İşlemci",dashCpuValue,dashCpuDetails,dashCpuTrend));
            DashAddTile(meters,DashResourceCard("\uE964","Bellek",dashRamValue,dashRamDetails,dashRamTrend));
            panel.Children.Add(meters);
            var trendActions=Buttons();
            var trendSpan=DashText("Son 24 örnek",12);
            trendSpan.VerticalAlignment=VerticalAlignment.Center;
            trendSpan.Margin=new Thickness(0,0,10,3);
            trendSpan.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            trendActions.Children.Add(trendSpan);
            var near=Add(trendActions,"+",(s,e)=>dashCpuTrend.RequestZoom(1));
            var far=Add(trendActions,"−",(s,e)=>dashCpuTrend.RequestZoom(-1));
            var full=Add(trendActions,"Sığdır",(s,e)=>dashCpuTrend.RequestZoom(0));
            AutomationProperties.SetName(near,"Kaynak grafiğini yakınlaştır");
            AutomationProperties.SetName(far,"Kaynak grafiğini uzaklaştır");
            AutomationProperties.SetName(full,"Kaynak grafiğini sığdır");
            near.ToolTip="Son örneklerin sayısını azaltır. Ctrl + fare tekerleği de kullanılabilir.";
            far.ToolTip="Daha fazla geçmiş örnek gösterir.";
            full.ToolTip="İşlemci ve bellek grafiklerinde son 24 örneği gösterir.";
            void UpdateTrendButtons(){
                int count=dashCpuTrend.Slots;
                trendSpan.Text="Son "+count+" örnek";
                near.IsEnabled=count>3;far.IsEnabled=full.IsEnabled=count<DashboardTrendHistory.Capacity;
            }
            void SetTrendZoom(int direction){
                int count=direction==0?DashboardTrendHistory.Capacity:
                    DashboardTrendHistory.ZoomSlots(dashCpuTrend.Slots,direction);
                dashCpuTrend.SetSlots(count);dashRamTrend.SetSlots(count);UpdateTrendButtons();
            }
            dashCpuTrend.ZoomRequested+=SetTrendZoom;dashRamTrend.ZoomRequested+=SetTrendZoom;
            trendActions.Children.Add(PlotFullscreen.Entry(this,"Kaynak kullanımı",new[]{dashCpuTrend,dashRamTrend},
                new[]{near,far,full},new[]{"İşlemci","Bellek"}));
            UpdateTrendButtons();panel.Children.Add(trendActions);
            var storage=new StackPanel();storage.Children.Add(DashHeader("\uEDA2","Yerel depolama"));
            dashDisks.Children.Add(DashText("Disk bilgisi okunuyor…",13));storage.Children.Add(dashDisks);
            panel.Children.Add(DashCard(storage));

            panel.Children.Add(DashSectionTitle("Ağ ve güvenlik"));
            var network=DashGrid();
            var ipCard=new StackPanel();ipCard.Children.Add(DashHeader("\uE839","Etkin IP adresleri"));
            var ipButtons=Buttons();
            dashIpCopy=Add(ipButtons,"IP’leri kopyala",(s,e)=>CopyDashboardIps());dashIpCopy.IsEnabled=false;
            ipCard.Children.Add(dashIp);ipCard.Children.Add(ipButtons);ipCard.Children.Add(dashIpFeedback);
            System.Windows.Automation.AutomationProperties.SetName(dashIp,"Etkin IP adresleri, salt okunur");
            DashAddTile(network,DashCard(ipCard));
            var remote=new StackPanel();remote.Children.Add(DashHeader("\uE8A7","Uzak Masaüstü"));
            remote.Children.Add(dashRdp);
            var hint=DashText("Yalnızca bu bilgisayardaki RDP durumu.",12);
            hint.Margin=new Thickness(0,8,0,0);hint.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            remote.Children.Add(hint);
            DashAddTile(network,DashCard(remote));panel.Children.Add(network);

            var firewall=new StackPanel();firewall.Children.Add(DashHeader("\uE72E","Windows güvenlik duvarı"));
            firewall.Children.Add(BuildDashboardFirewallProfiles());
            var actions=Buttons();
            dashFirewallButton=Add(actions,"Özel ağ profili",async(s,e)=>await ChangeDashFirewall());
            dashFirewallButton.IsEnabled=false;Add(actions,"Windows Güvenliği",OpenDashSecurity);
            firewall.Children.Add(actions);
            var allProfiles=Buttons();
            dashFirewallAllOff=Add(allProfiles,"Üç profili kapat…",async(s,e)=>await ChangeDashFirewall(true,false));
            dashFirewallAllOn=Add(allProfiles,"Üç profili aç",async(s,e)=>await ChangeDashFirewall(true,true));
            AdminHint(dashFirewallAllOff,"Yerel test için. Wi‑Fi aktifken kullanılamaz. Windows yönetici onayı gerekir.");
            AdminHint(dashFirewallAllOn,"Tüm Windows güvenlik duvarı profillerini etkinleştirir. Yönetici onayı gerekir.");
            dashFirewallAllOff.IsEnabled=dashFirewallAllOn.IsEnabled=false;
            firewall.Children.Add(allProfiles);
            var scope=DashText("Üçünü kapatmayı yalnızca izole cihaz ağında kullan. Uygulamayı kapatmak korumayı yeniden açmaz.",12);
            scope.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            firewall.Children.Add(scope);firewall.Children.Add(dashNotice);
            dashboardFirewallCard=DashCard(firewall);panel.Children.Add(dashboardFirewallCard);

            var quick=new StackPanel();quick.Children.Add(DashHeader("\uE768","Hızlı işlemler"));
            var quickButtons=Buttons();
            Add(quickButtons,"Dosya paylaş",(s,e)=>OpenWorkspace("lan-share"));
            Add(quickButtons,"Dosya / klasör karşılaştır",(s,e)=>OpenWorkspace("compare"));
            Add(quickButtons,"Ethernet ayarları",(s,e)=>OpenWorkspace("ethernet"));
            Add(quickButtons,"Güncellemeyi denetle",(s,e)=>OpenUpdater());
            quick.Children.Add(quickButtons);panel.Children.Add(DashCard(quick));
            return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=panel};
        }
        static TextBlock DashText(string text,double size,bool strong=false)=>new TextBlock{
            Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,
            FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal
        };
        static TextBlock DashSectionTitle(string text){
            var title=DashText(text,17,true);title.Margin=new Thickness(0,7,0,8);return title;
        }
        static DockPanel DashHeader(string glyph,string name){
            var badge=new Border{Width=27,Height=27,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,7,0)};
            badge.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            var icon=new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=14,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            icon.SetResourceReference(TextBlock.ForegroundProperty,"PingAccent");badge.Child=icon;
            var head=new DockPanel{Margin=new Thickness(0,0,0,8)};
            DockPanel.SetDock(badge,Dock.Left);head.Children.Add(badge);
            var label=DashText(name,13,true);label.VerticalAlignment=VerticalAlignment.Center;head.Children.Add(label);
            return head;
        }
        static Border DashCard(UIElement content,bool featured=false){
            var card=new Border{Child=content,CornerRadius=new CornerRadius(11),Padding=new Thickness(12,10,12,10),
                BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,8)};
            card.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            if(featured)card.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            return card;
        }
        static UniformGrid DashGrid(){
            var grid=new UniformGrid{Columns=2};
            grid.SizeChanged+=(s,e)=>{
                int should=e.NewSize.Width<455?1:2;
                if(grid.Columns!=should)grid.Columns=should;
            };
            return grid;
        }
        static void DashAddTile(UniformGrid grid,FrameworkElement tile){
            var index=grid.Children.Count;
            grid.Children.Add(tile);
            grid.SizeChanged+=(s,e)=>tile.Margin=e.NewSize.Width<455?new Thickness(0,0,0,8):
                index==0?new Thickness(0,0,5,8):new Thickness(5,0,0,8);
        }
        static Border DashResourceCard(string icon,string title,TextBlock value,TextBlock info,DashTrend trend){
            var body=new StackPanel();body.Children.Add(DashHeader(icon,title));
            value.FontWeight=FontWeights.SemiBold;body.Children.Add(value);
            info.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");body.Children.Add(info);
            trend.Height=66;trend.Margin=new Thickness(0,6,0,0);
            trend.SetResourceReference(DashTrend.StrokeProperty,"PingAccent");
            trend.SetResourceReference(DashTrend.TrackProperty,"PingEdge");
            trend.SetResourceReference(DashTrend.TickInkProperty,"PingMuted");
            AutomationProperties.SetName(trend,title+" kullanım grafiği");
            body.Children.Add(trend);
            var details=DashText("Ayrıntı için grafiğin üzerine gel.",11);
            details.TextWrapping=TextWrapping.NoWrap;
            details.TextTrimming=TextTrimming.CharacterEllipsis;
            details.Margin=new Thickness(0,3,0,0);
            details.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            trend.Inspected+=(reading,ago)=>details.Text=ago<0?"Ayrıntı için grafiğin üzerine gel.":
                (ago==0?"En yeni örnek":ago+" örnek önce")+"  ·  "+
                (reading.HasValue?"%"+reading.Value.ToString("0.0",CultureInfo.GetCultureInfo("tr-TR")):"Ölçüm yok");
            body.Children.Add(details);return DashCard(body);
        }
        static StackPanel DashDrive(DashboardDisk disk,string usedTotal,string free,CultureInfo culture){
            var item=new StackPanel{Margin=new Thickness(0,3,0,6)};
            var header=new DockPanel{Margin=new Thickness(0,0,0,4)};
            double percent=100*(double)disk.Used/disk.Total;
            var count=DashText("%"+percent.ToString("0",culture),13,true);
            DockPanel.SetDock(count,Dock.Right);header.Children.Add(count);
            header.Children.Add(DashText(disk.Name+"  ·  "+usedTotal,13,true));
            item.Children.Add(header);
            var meter=new ProgressBar{Maximum=100,Value=percent,Height=6};
            meter.SetResourceReference(Control.ForegroundProperty,"PingAccent");
            meter.SetResourceReference(Control.BackgroundProperty,"PingSoft");item.Children.Add(meter);
            var caption=DashText(free+" boş",12);caption.Margin=new Thickness(0,3,0,0);
            caption.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");item.Children.Add(caption);
            return item;
        }
        sealed class DashTrend:FrameworkElement {
            internal static readonly DependencyProperty StrokeProperty=DependencyProperty.Register("Stroke",typeof(Brush),typeof(DashTrend),
                new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
            internal static readonly DependencyProperty TrackProperty=DependencyProperty.Register("Track",typeof(Brush),typeof(DashTrend),
                new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
            internal static readonly DependencyProperty TickInkProperty=DependencyProperty.Register("TickInk",typeof(Brush),typeof(DashTrend),
                new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
            static readonly Typeface TickFont=new Typeface("Segoe UI");
            static readonly CultureInfo TickCulture=CultureInfo.GetCultureInfo("tr-TR");
            const double PlotLeft=33,PlotTop=7;
            readonly DashboardTrendHistory history=new DashboardTrendHistory();
            readonly DrawingVisual marker=new DrawingVisual();
            double?[] visible=Array.Empty<double?>();
            Point? pointer;
            int picked=-1;
            internal int Slots{get;private set;}=DashboardTrendHistory.Capacity;
            internal event Action<int> ZoomRequested;
            internal event Action<double?,int> Inspected;
            internal DashTrend(){
                ClipToBounds=true;
                AddVisualChild(marker);
                Unloaded+=(s,e)=>{pointer=null;RefreshInspection(true);};
                SizeChanged+=(s,e)=>RefreshInspection(true);
            }
            protected override int VisualChildrenCount=>1;
            protected override Visual GetVisualChild(int index)=>index==0?marker:throw new ArgumentOutOfRangeException(nameof(index));
            internal void RequestZoom(int direction)=>ZoomRequested?.Invoke(direction);
            internal void SetSlots(int slots){
                if(Slots==slots)return;
                Slots=DashboardTrendHistory.ClampSlots(slots);Refresh();
            }
            internal void Add(double? percent,bool reset){
                history.Add(percent,reset);Refresh();
            }
            void Refresh(){
                visible=history.Snapshot(Slots);
                RefreshInspection(true);
                InvalidateVisual();
            }
            double PlotWidth=>Math.Max(0,ActualWidth-PlotLeft-3);
            double PlotHeight=>Math.Max(0,ActualHeight-2*PlotTop);
            Point Coordinates(int count,int index,double value)=>new Point(
                PlotLeft+PlotWidth*DashboardTrendHistory.X(count,index,Slots),PlotTop+PlotHeight*(1-value/100));
            protected override void OnMouseMove(MouseEventArgs e){
                base.OnMouseMove(e);pointer=e.GetPosition(this);RefreshInspection(false);
            }
            protected override void OnMouseLeave(MouseEventArgs e){
                base.OnMouseLeave(e);pointer=null;RefreshInspection(false);
            }
            protected override void OnMouseWheel(MouseWheelEventArgs e){
                base.OnMouseWheel(e);
                if((Keyboard.Modifiers&ModifierKeys.Control)==0||e.Delta==0)return;
                RequestZoom(e.Delta>0?1:-1);e.Handled=true;
            }
            void RefreshInspection(bool force){
                int index=pointer.HasValue&&PlotWidth>0?
                    DashboardTrendHistory.PickIndex(visible.Length,Slots,Math.Max(0,Math.Min(1,(pointer.Value.X-PlotLeft)/PlotWidth))):-1;
                if(!force&&picked==index)return;
                picked=index;
                using(var dc=marker.RenderOpen()){
                    if(index>=0){
                        var stroke=(Brush)GetValue(StrokeProperty);
                        var sample=visible[index];
                        var point=Coordinates(visible.Length,index,sample??0);
                        if(stroke!=null){
                            dc.DrawLine(new Pen(stroke,1){DashStyle=DashStyles.Dot},new Point(point.X,PlotTop),new Point(point.X,PlotTop+PlotHeight));
                            if(sample.HasValue)dc.DrawEllipse(stroke,null,point,3,3);
                        }
                    }
                }
                Inspected?.Invoke(index<0?null:visible[index],index<0?-1:visible.Length-1-index);
            }
            protected override void OnRender(DrawingContext drawing){
                base.OnRender(drawing);
                double w=PlotWidth,h=PlotHeight;
                if(w<1||h<2)return;
                drawing.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));
                var track=(Brush)GetValue(TrackProperty);
                var labels=(Brush)GetValue(TickInkProperty)??SystemColors.ControlTextBrush;
                var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
                int ticks=h>=46?4:h>=26?2:1;
                var pen=track==null?null:new Pen(track,1);
                for(int i=0;i<=ticks;i++){
                    var y=PlotTop+h*i/ticks;
                    if(pen!=null)drawing.DrawLine(pen,new Point(PlotLeft,y),new Point(w+PlotLeft,y));
                    var label=new FormattedText("%"+(100-i*(100/ticks)).ToString(TickCulture),TickCulture,
                        FlowDirection.LeftToRight,TickFont,9,labels,dpi);
                    drawing.DrawText(label,new Point(PlotLeft-label.Width-5,y-label.Height/2));
                }
                var stroke=(Brush)GetValue(StrokeProperty);
                var values=visible;
                if(stroke==null||values.Length==0)return;
                var geometry=new StreamGeometry();
                var dots=new List<Point>();
                Point? last=null,previous=null;
                bool single=false;
                using(var shape=geometry.Open()){
                    for(int i=0;i<values.Length;i++){
                        if(!values[i].HasValue){
                            if(single&&previous.HasValue)dots.Add(previous.Value);
                            previous=null;single=false;continue;
                        }
                        var point=Coordinates(values.Length,i,values[i].Value);
                        if(!previous.HasValue){shape.BeginFigure(point,false,false);single=true;}
                        else{shape.LineTo(point,true,true);single=false;}
                        previous=point;
                        if(i==values.Length-1)last=point;
                    }
                    if(single&&previous.HasValue&&!last.HasValue)dots.Add(previous.Value);
                }
                drawing.DrawGeometry(null,new Pen(stroke,1.7),geometry);
                foreach(var point in dots)drawing.DrawEllipse(stroke,null,point,1.7,1.7);
                if(last.HasValue)drawing.DrawEllipse(stroke,null,last.Value,2.3,2.3);
            }
        }
        string DashboardSize(ulong bytes)=>((double)bytes/(1024*1024*1024)).ToString("0.0",dashboardCulture)+" GB";
        string DashboardPercent(double? percent)=>percent.HasValue?"%"+percent.Value.ToString("0.0",dashboardCulture):"—";
        void CopyDashboardIps(){
            if(dashLast?.HasIp!=true)return;
            try{Clipboard.SetDataObject(dashIp.Text,true);dashIpFeedback.Success("IP adresleri kopyalandı.");}
            catch(System.Runtime.InteropServices.ExternalException){dashIpFeedback.Warn("Pano meşgul. Tekrar dene.");}
        }
        async Task RefreshDashboardSession(){
            var now=DateTime.UtcNow;
            if(dashReadingSession||closing||now<dashNextSession)return;
            dashReadingSession=true;dashNextSession=now.AddSeconds(5);
            try{
                DashboardSessionReading account=null;
                try{account=await Task.Run(DashboardSession.Read);}catch(SystemException){}
                if(closing)return;
                dashSession=account;
                dashUser.Text=account?.Account??"Oturum hesabı doğrulanamadı.";
                bool? admin=account?.IsAdministrator;
                dashAdmin.Text=admin==true?"Yönetici hesabı":admin==false?"Standart kullanıcı":"Yetki doğrulanamadı";
                dashAdmin.SetResourceReference(TextBlock.ForegroundProperty,admin==true?"PingGood":admin==false?"PingInk":"PingMuted");
                dashAdminDetail.Text=admin==true?
                    (account.IsFiltered==true?"Yönetici grubunda · UAC onayı gerekebilir.":"Windows Yöneticiler grubunun üyesi."):
                    admin==false?"Oturum standart kullanıcı belirteciyle çalışıyor.":"Windows oturumu güvenle okunamadı.";
                UpdateDashGrant();
            }finally{dashReadingSession=false;}
        }
        void UpdateDashGrant(){
            if(dashGrant==null)return;
            bool visible=!closing&&!dashGrantApplied&&dashSession?.IsAdministrator==false;
            dashGrant.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
            dashGrant.IsEnabled=visible&&!dashGrantBusy;
        }
        async Task GrantDashboardAdmin(){
            if(closing||dashGrantBusy||dashGrantApplied||dashSession?.IsAdministrator!=false)return;
            var shown=dashSession.Account;
            dashGrantBusy=true;UpdateDashGrant();
            try{
                var target=await Task.Run(DashboardSession.ReadGrantTarget);
                if(closing)return;
                if(target==null||!string.Equals(shown,target.Account,StringComparison.OrdinalIgnoreCase)){
                    dashGrantNotice.Error("Oturum hesabı kesin doğrulanamadı. Yetki değiştirilmedi.");return;
                }
                var answer=MessageBox.Show(this,
                    target.Account+" hesabı yalnızca bu bilgisayarda yerel yönetici olacak. Bu kalıcı yetki ayarları, yazılımı ve dosya erişimini değiştirmeye izin verir.\n\nKurum bilgisayarında yalnızca BT onayıyla devam et. Windows gerektiğinde mevcut yönetici kimliğini isteyecek.\n\nYetki verilsin mi?",
                    "Yerel yönetici yetkisi",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
                if(answer!=MessageBoxResult.Yes){dashGrantNotice.Text="İşlem iptal edildi.";return;}
                dashGrantNotice.Text="Windows yönetici onayı bekleniyor…";
                var status=await Task.Run(()=>{
                    var args=DashboardAdminGrant.Command+" "+target.Session.ToString(CultureInfo.InvariantCulture)+" "+target.Sid.Value;
                    var launch=new ProcessStartInfo(typeof(Screen).Assembly.Location,args){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
                    using(var process=Process.Start(launch)){
                        if(process==null)return DashboardAdminGrant.Rejected;
                        process.WaitForExit();return process.ExitCode;
                    }
                });
                if(closing)return;
                dashGrantApplied=status==DashboardAdminGrant.Done||status==DashboardAdminGrant.Already;
                switch(status){
                    case DashboardAdminGrant.Done:
                    case DashboardAdminGrant.Already:
                        dashGrantNotice.Success("Hesap yerel Yöneticiler grubunda. Yeni yetkinin geçerli olması için oturumu kapatıp yeniden aç.");break;
                    case DashboardAdminGrant.Denied:
                        dashGrantNotice.Error("Windows izin vermedi. Mevcut bir yönetici hesabı veya BT onayı gerekiyor.");break;
                    case DashboardAdminGrant.ChangedSession:
                        dashGrantNotice.Error("Oturum hesabı değişti veya doğrulanamadı. Yetki değiştirilmedi.");break;
                    default:
                        dashGrantNotice.Error("Yetki verilemedi. Windows veya kurum ilkesi işlemi engelliyor olabilir.");break;
                }
            }catch(Win32Exception ex)when(ex.NativeErrorCode==1223){
                if(!closing)dashGrantNotice.Text="Windows onayı iptal edildi. Yetki değiştirilmedi.";
            }catch(SystemException){
                if(!closing)dashGrantNotice.Error("Windows yönetici işlemi başlatılamadı.");
            }finally{
                dashGrantBusy=false;UpdateDashGrant();
            }
        }
        async Task RefreshDashboard(){
            if(closing)return;
            _=RefreshDashboardSession();
            if(dashReading)return;
            dashReading=true;
            try{
                long now=Stopwatch.GetTimestamp();
                bool reset=DashboardTrendHistory.IsStale(dashLastSample,now,Stopwatch.Frequency);
                var d=await Task.Run(()=>dashboardPlatform.Read(reset));
                if(closing)return;
                dashLast=d;
                dashRdp.Text=d.Remote;
                if(dashIp.Text!=d.Ip){dashIp.Text=d.Ip;dashIpFeedback.Text="";}
                dashIpCopy.IsEnabled=d.HasIp;
                dashCpuValue.Text=DashboardPercent(d.Cpu);dashRamValue.Text=DashboardPercent(d.Ram);
                dashCpuDetails.Text=d.Cpu.HasValue?"Canlı kullanım":"Ölçüm bekleniyor";
                dashRamDetails.Text=d.Ram.HasValue?DashboardSize(d.RamUsed)+" / "+DashboardSize(d.RamTotal)+" kullanılıyor":"Ölçüm bekleniyor";
                dashCpuTrend.Add(d.Cpu,reset);dashRamTrend.Add(d.Ram,reset);dashLastSample=now;
                string diskKey=string.Join("|",d.Disks.Select(x=>x.Name+":"+DashboardSize((ulong)x.Used)+":"+
                    DashboardSize((ulong)x.Total)+":"+((double)x.Used/x.Total).ToString("0.000",dashboardCulture)));
                if(dashDisksKey!=diskKey){
                    dashDisksKey=diskKey;dashDisks.Children.Clear();
                    foreach(var disk in d.Disks)dashDisks.Children.Add(DashDrive(disk,
                        DashboardSize((ulong)disk.Used)+" / "+DashboardSize((ulong)disk.Total),
                        DashboardSize((ulong)(disk.Total-disk.Used)),dashboardCulture));
                    if(d.Disks.Count==0)dashDisks.Children.Add(DashText("Okunabilir yerel disk bulunamadı.",13));
                }
                RenderDashboardFirewall(new FirewallBannerReading(d.FirewallActiveProfileMask,d.FirewallOffProfileMask,d.FirewallProfilesKnown));
                dashUpdated.Text="Son ölçüm: "+DateTime.Now.ToString("HH:mm:ss",dashboardCulture);
                UpdateDashFirewallButton();
            }finally{dashReading=false;}
        }
        void UpdateDashFirewallButton(){
            dashFirewallButton.IsEnabled=!dashChanging&&dashLast?.PrivateFirewall.HasValue==true&&dashLast.FirewallEditable;
            bool known=!dashChanging&&dashLast?.FirewallProfilesKnown==true;
            dashFirewallAllOff.IsEnabled=known&&!dashLast.FirewallAllOff;
            dashFirewallAllOn.IsEnabled=known&&!dashLast.FirewallAllOn;
            dashFirewallButton.Content=dashLast?.PrivateFirewall==true?"Özel güvenlik duvarını kapat (Yönetici)":
                dashLast?.PrivateFirewall==false?"Özel güvenlik duvarını aç (Yönetici)":"Durum okunamadı";
        }
        void OpenDashSecurity(object sender,RoutedEventArgs e){
            try { Process.Start(new ProcessStartInfo("windowsdefender://network"){UseShellExecute=true})?.Dispose(); }
            catch{dashNotice.Error("Windows Güvenliği açılamadı. Başlat menüsünden Güvenlik Duvarı ve Ağ Koruması’nı aç.");}
        }
        async Task ChangeDashFirewall(bool all=false,bool desired=false){
            if(dashChanging||dashLast==null)return;
            if(all&&!dashLast.FirewallProfilesKnown)return;
            if(!all&&(!dashLast.PrivateFirewall.HasValue||!dashLast.FirewallEditable))return;
            bool enable=all?desired:!dashLast.PrivateFirewall.Value;
            if(all&&!enable&&dashLast.WifiActive){
                dashNotice.Warn("Wi‑Fi bağlı. Üç profili kapatmak için önce Wi‑Fi bağlantısını kes ya da adaptöre özel izni kullan.");
                return;
            }
            if(!enable){
                string prompt=all?
                    "Etki alanı, Özel ağ ve Ortak ağ güvenlik duvarı kapatılacak. Bu bilgisayar ağdan gelen bağlantılara karşı korumasız kalır. Yalnızca izole test ağında kullan.\n\n"+
                    "Sonradan Wi‑Fi veya başka ağ açılırsa koruma kendiliğinden geri gelmez. İşin bitince «Üç profili aç»a bas. Devam edilsin mi?":
                    "Özel ağ profilinde güvenlik duvarı kapatılacak. Bu ağdaki diğer cihazlara karşı koruma azalır. Devam edilsin mi?";
                if(MessageBox.Show(this,prompt,"Güvenlik duvarı",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                    MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }
            dashChanging=true;UpdateDashFirewallButton();dashNotice.Text="Windows onayı bekleniyor…";
            try{
                string[] args={all?DashboardPlatform.AllFirewallCommand:"--dashboard-firewall-private",enable?"on":"off"};
                int code=await Task.Run(()=>{
                    if(appIsAdmin)return DashboardPlatform.RunFirewall(args);
                    var start=new ProcessStartInfo(typeof(Screen).Assembly.Location,string.Join(" ",args)){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=folder};
                    using(var p=Process.Start(start)){if(p==null)return DashboardPlatform.FirewallPolicyBlocked;p.WaitForExit();return p.ExitCode;}
                });
                if(closing)return;
                if(code==0&&all&&!enable)dashNotice.Warn("Üç güvenlik duvarı profili kapalı. İşin bitince üç profili tekrar aç.");
                else if(code==0)dashNotice.Success(all?"Üç güvenlik duvarı profili açıldı.":"Özel ağ profili güncellendi.");
                else if(code==DashboardPlatform.FirewallWifiActive)
                    dashNotice.Warn("Wi‑Fi etkin; üç profil kapatılmadı. Önce Wi‑Fi bağlantısını kes.");
                else if(code==DashboardPlatform.FirewallPartial)
                    dashNotice.Error("Önceki durum tamamen geri yüklenemedi. Windows Güvenliği’nde profilleri kontrol et.");
                else if(code==DashboardPlatform.FirewallBusy)
                    dashNotice.Warn("Başka bir güvenlik duvarı işlemi devam ediyor.");
                else dashNotice.Error("Değişiklik uygulanmadı. Windows izni veya kurum ilkesi engelliyor olabilir.");
            }catch(Win32Exception ex) when(ex.NativeErrorCode==1223){
                if(!closing)dashNotice.Text="Yönetici onayı iptal edildi. Ayar değiştirilmedi.";
            }catch(Exception){
                if(!closing)dashNotice.Error("Değişiklik yapılamadı. Windows Güvenliği’nden durumu kontrol et.");
            }finally{dashChanging=false;if(!closing){UpdateDashFirewallButton();await RefreshDashboard();}}
        }
    }
}
