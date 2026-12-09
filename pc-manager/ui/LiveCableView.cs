using System;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Linq;

namespace PCManager {
    sealed partial class Screen {
        sealed class CableEndpoint {
            internal string Host="",Port="5025",Dll="",Serial="";
            internal bool Discovered;
            internal CableEndpoint Copy()=>new CableEndpoint{Host=Host,Port=Port,Dll=Dll,Serial=Serial,Discovered=Discovered};
        }
        static string[] CableModels(bool generator,string brand)=>LiveCableIdentity.Models(generator,brand);
        static ComboBox CableChoice(params string[] values)=>new ComboBox{ItemsSource=values,SelectedIndex=0,MinWidth=118};
        static TextBox CableEntry(string value="",int max=20)=>new TextBox{Text=value,MaxLength=max,MinWidth=105};
        static StackPanel CableForm()=>new StackPanel{Margin=new Thickness(18)};
        Window CableDialog(Window owner,string title,StackPanel body,double width){
            var win=new Window{Owner=owner,Title=title,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=width,MinWidth=360,MaxHeight=SystemParameters.WorkArea.Height*.92,SizeToContent=SizeToContent.Height,
                ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}};
            win.Background=SystemParameters.HighContrast?SystemColors.WindowBrush:Surface;
            win.Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:Ink;
            win.Resources.MergedDictionaries.Add(Resources);
            return win;
        }
        CableEndpoint EditCableEndpoint(Window owner,string heading,string brand,string model,CableEndpoint saved){
            var edit=saved.Copy();edit.Discovered=false;var body=CableForm();
            var win=CableDialog(owner,"Bağlantı ayarları",body,445);
            body.Children.Add(SectionTitle(heading+" · "+brand+" "+model,true));
            TextBox top;
            var notice=new InlineNotice();
            if(brand=="Vaunix"){
                body.Children.Add(Note("Üreticinin resmi Vaunix SDK paketini aç ve bu programla aynı bit sürümündeki DLL’yi seç. Cihaz USB’ye bağlı olmalı."));
                bool findUsb=model=="Otomatik";
                string dll=findUsb?"Vaunix SDK DLL":model.StartsWith("LSG",StringComparison.Ordinal)?"vnx_fsynth.dll":"vnx_fmsynth.dll";
                var entry=CableEntry(edit.Dll,4096);entry.IsReadOnly=true;top=entry;
                Field(body,dll,entry);
                var browse=Buttons();body.Children.Add(browse);
                Add(browse,"SDK DLL dosyasını seç…",(s,e)=>{
                    var d=new Microsoft.Win32.OpenFileDialog{Filter=findUsb?"Vaunix SDK DLL|vnx_fmsynth.dll;vnx_fsynth.dll":dll+"|"+dll,
                        FileName=findUsb?"":dll,CheckFileExists=true};
                    if(d.ShowDialog(win)==true)entry.Text=d.FileName;
                });
                var serial=CableEntry(edit.Serial);Field(body,"Seri numarası (aynı modelden iki cihaz varsa)",serial);
                edit.Dll=entry.Text;
                entry.TextChanged+=(s,e)=>edit.Dll=entry.Text;
                serial.TextChanged+=(s,e)=>edit.Serial=serial.Text.Trim();
            }else{
                body.Children.Add(Note(brand=="Harogic"?"SAStudio’da SCPI’yi aç. SAStudio bu bilgisayardaysa adres 127.0.0.1; başka bilgisayardaysa o bilgisayarın IPv4 adresini kullan. Kontrol portunu gir (genelde 5025).":"Cihazın IPv4 adresini ve açık olan SCPI kontrol portunu gir."));
                var host=CableEntry(edit.Host,15);var port=CableEntry(edit.Port,5);top=host;
                Field(body,"IPv4 adresi",host);Field(body,"TCP portu",port);
                host.TextChanged+=(s,e)=>edit.Host=host.Text.Trim();
                port.TextChanged+=(s,e)=>edit.Port=port.Text.Trim();
            }
            body.Children.Add(notice);
            var actions=Buttons();body.Children.Add(actions);
            var set=Add(actions,"Kaydet",(s,e)=>{
                try{ValidateCableEndpoint(brand,edit);win.DialogResult=true;}
                catch(InvalidDataException error){notice.Error(error.Message);}
            });set.Tag="primary";set.IsDefault=true;
            Add(actions,"Vazgeç",(s,e)=>win.Close()).IsCancel=true;
            win.Loaded+=(s,e)=>top.Focus();
            return win.ShowDialog()==true?edit:null;
        }
        static void ValidateCableEndpoint(string brand,CableEndpoint e){
            if(brand=="Vaunix"){
                if(!File.Exists(e.Dll))throw new InvalidDataException("Üreticinin Vaunix SDK DLL dosyasını seç.");
                if(e.Serial!=""&&(!int.TryParse(e.Serial,out int sn)||sn<=0))throw new InvalidDataException("Seri numarası pozitif bir tam sayı olmalı.");
            }else if(e.Host.Split('.').Length!=4||!System.Net.IPAddress.TryParse(e.Host,out var address)||address.AddressFamily!=AddressFamily.InterNetwork||
                     !int.TryParse(e.Port,out int port)||port<1||port>65535)
                throw new InvalidDataException("Geçerli bir IPv4 adresi ve TCP portu gir.");
        }
        static object CableConnect(bool generator,string brand,string model,CableEndpoint end,bool open,CancellationToken token,int timeout=4000){
            ValidateCableEndpoint(brand,end);
            if(brand=="Vaunix")return new LiveCableVaunix(end.Dll,model,end.Serial==""?(int?)null:int.Parse(end.Serial),open,token);
            var scpi=new LiveCableScpi(end.Host,int.Parse(end.Port),token,timeout);
            try{
                string id=scpi.Ask("*IDN?",token,timeout);
                LiveCableScpi.Verify(id,brand,model);
                string key=brand+" "+model+" · "+id+" · "+end.Host+":"+end.Port;
                if(generator)return new LiveScpiSource(scpi,key,end.Host,int.Parse(end.Port),id,brand=="Keysight");
                return new LiveScpiAnalyzer(scpi,key,brand=="Harogic",brand=="Rohde & Schwarz",
                    brand=="Harogic"?LiveCableIdentity.Classify(id,end.Host,int.Parse(end.Port))?.Model:null);
            }catch{scpi.Dispose();throw;}
        }
        static decimal CableNumber(TextBox field,string label){
            if(!decimal.TryParse(field.Text.Trim().Replace('−','-').Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var n))
                throw new InvalidDataException(label+" alanına sayı gir.");
            return n;
        }
        static CableLossInput.Data CableLiveData(LiveCableSweep.Capture reference,LiveCableSweep.Capture cable){
            int count=reference.Plan.Hz.Length;
            var points=new CableLossReader.Point[count];
            for(int i=0;i<count;i++)points[i]=new CableLossReader.Point(i+1,reference.Plan.Hz[i]/1e6,reference.Power[i]-cable.Power[i]);
            return new CableLossInput.Data(new CableLossInput.Series(points,0,0,"Kablo kaybı (dB)","Kayıp (dB)","Referans − kablo · Pozitif değer kayıp"));
        }
        CableLossInput.Data OpenLiveCable(){
            var body=CableForm();var win=CableDialog(this,"Kablo kaybı ölçümü",body,700);
            var heading=SectionTitle("Kablo kaybı ölçümü",true);heading.FontSize=23;body.Children.Add(heading);
            body.Children.Add(Note("Cihazları bağla, referansı al, test kablosunu ölç."));
            var configuration=new StackPanel();
            var devices=new StackPanel();
            var linkNotice=new InlineNotice();
            var summary=Note("Cihazlar henüz doğrulanmadı.");
            System.Windows.Automation.AutomationProperties.SetAutomationId(summary,"CableLinkSummary");
            var entryBar=Buttons();body.Children.Add(entryBar);
            body.Children.Add(summary);
            var planSummary=Note("");
            body.Children.Add(planSummary);
            var stage=new StackPanel{Margin=new Thickness(14,12,14,12)};
            var stageTitle=SectionTitle("",true);
            System.Windows.Automation.AutomationProperties.SetAutomationId(stageTitle,"CableStageTitle");stage.Children.Add(stageTitle);
            var stageCard=new Border{Child=stage,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(1),
                Margin=new Thickness(0,9,0,6)};
            stageCard.SetResourceReference(Border.BorderBrushProperty,"PingMuted");
            body.Children.Add(stageCard);
            Window connections=null;
            ComboBox sb=CableChoice("Keysight","Rohde & Schwarz","Vaunix"),ab=CableChoice("Harogic","Keysight","Rohde & Schwarz");
            ComboBox sm=CableChoice(CableModels(true,"Keysight")),am=CableChoice(CableModels(false,"Harogic"));
            var settings=new[]{new CableEndpoint(),new CableEndpoint()};
            int lineOhms=50;
            var sourceLimit=Note("Maks. RF çıkış: jeneratörden okunur.");
            var receiverLimit=Note("");
            var no=new InlineNotice();
            System.Windows.Automation.AutomationProperties.SetAutomationId(no,"CableMeasurementStatus");
            LiveCableSweep.Capture reference=null;
            LiveCableSweep.Plan plan=null;
            CableLossInput.Data result=null;
            LiveCableSweep.Report qualityReport=null;
            CancellationTokenSource active=null;
            bool saving=false;
            string savedPath=null;
            var saveNotice=new InlineNotice();
            System.Windows.Automation.AutomationProperties.SetAutomationId(saveNotice,"CableArchiveStatus");
            Button run=null,plot=null,xml=null,csv=null,verify=null,reset=null,stop=null,test=null,find=null,readPower=null,connectButton=null,settingsButton=null,openFolder=null;
            var resultPanel=new Expander{Header="Sonuç ve dışa aktarma",Visibility=Visibility.Collapsed,Margin=new Thickness(0,8,0,0)};
            bool applyingDevice=false;
            bool automatic=!cfg.LiveCableAutoPaused,monitoring=false,htraArmed=false,htraTried=false;
            string htraFailure=null;
            void ArmHtra(){htraArmed=true;htraTried=false;htraFailure=null;}
            System.Windows.Forms.NotifyIcon tray=null;
            var dots=new Ellipse[2];var labels=new TextBlock[2];var connected=new bool[2];
            var identities=new string[2];var revisions=new int[2];
            CancellationTokenSource scan=null;
            void ResetSourceLimit(){
                sourceLimit.Text=Equals(sb.SelectedItem,"Vaunix")?"Maks. RF çıkış: USB SDK ölçüm öncesi sınırı kontrol eder.":
                    "Maks. RF çıkış: jeneratörden okunur.";
            }
            void Led(int i,bool ok,string message){
                if(i==0&&!ok)ResetSourceLimit();
                connected[i]=ok;dots[i].SetResourceReference(Shape.FillProperty,ok?"PingGood":"PingBad");
                labels[i].Text=message;labels[i].ToolTip=message;
                summary.Text=connected[0]&&connected[1]?"Bağlantı: İki cihaz hazır.":connected[0]||connected[1]?"Bağlantı: 1 / 2 cihaz hazır.":"Bağlantı: Cihazlar henüz hazır değil.";
            }
            void UpdateReceiverLimit(){
                receiverLimit.Text=LiveCableIdentity.InputRating((string)ab.SelectedItem,(string)am.SelectedItem??"",lineOhms);
            }
            void Forget(int i,string message){
                scan?.Cancel();revisions[i]++;identities[i]=null;Led(i,false,message);
                if(i==1)UpdateReceiverLimit();
            }
            void NotifyCable(string title,string message){
                try{
                    if(tray==null)tray=new System.Windows.Forms.NotifyIcon{Icon=System.Drawing.SystemIcons.Information,Text="PC Manager · Kablo kaybı",Visible=true};
                    tray.ShowBalloonTip(4500,"PC Manager · "+title,message,System.Windows.Forms.ToolTipIcon.Info);
                }catch(System.ComponentModel.Win32Exception){}
            }
            var guide=Note("");
            System.Windows.Automation.AutomationProperties.SetAutomationId(guide,"CableStageGuide");
            var resultSummary=Note("");
            System.Windows.Automation.AutomationProperties.SetAutomationId(resultSummary,"CableResultSummary");
            var progressText=Note("");
            var progress=new ProgressBar{Minimum=0,Maximum=1,Height=7,Margin=new Thickness(0,8,0,2)};
            void Refresh(){
                if(run==null)return;
                bool busy=active!=null;
                bool ready=!busy&&automatic&&!monitoring&&connected[0]&&connected[1];
                bool driftFailed=qualityReport?.DriftFailed==true;
                configuration.IsEnabled=!busy;run.IsEnabled=ready&&!driftFailed;
                if(verify!=null)verify.IsEnabled=ready&&qualityReport!=null&&!driftFailed;
                if(test!=null)test.IsEnabled=!busy&&!monitoring&&(!automatic||!connected[0]||!connected[1]);
                if(find!=null)find.IsEnabled=!busy&&!monitoring;
                if(readPower!=null)readPower.IsEnabled=!busy&&!monitoring&&connected[0]&&!Equals(sb.SelectedItem,"Vaunix");
                devices.IsEnabled=!busy;
                stop.Visibility=busy&&!saving?Visibility.Visible:Visibility.Collapsed;
                if(openFolder!=null)openFolder.IsEnabled=!busy&&savedPath!=null;
                if(connectButton!=null)connectButton.IsEnabled=!busy;
                if(settingsButton!=null)settingsButton.IsEnabled=!busy;
                reset.IsEnabled=!busy&&(reference!=null||result!=null);plot.IsEnabled=xml.IsEnabled=!busy&&result!=null&&!driftFailed;
                if(csv!=null)csv.IsEnabled=!busy&&qualityReport!=null;
                run.Content=reference==null?"Referansı ölç":result==null?"Kabloyu ölç":"Kabloyu yeniden ölç";
                stageTitle.Text=driftFailed?"Referansı yenile":result!=null?"Ölçüm tamamlandı":reference!=null?"3. Test kablosunu ölç":
                    connected[0]&&connected[1]?"2. Referansı ölç":"1. Cihazları bağla";
                guide.Text=driftFailed?"Referans değişti. Sonucu kullanmadan önce yeni referans al.":
                    result!=null?"Sonucu grafikte incele veya dosya olarak kaydet.":
                    reference!=null?"RF’nin kapalı olduğunu cihazdan doğrula. Test kablosunu referans hattına ekle ve ölç.":
                    connected[0]&&connected[1]?"RF kapalıyken jeneratör ile analizör arasında bir referans hattı kur. Test kablosunu henüz takma.":
                    "Bağlantı penceresinden jeneratör ve analizörü seç. Hazır olduklarında referans ölçümü açılır.";
                progress.Visibility=progressText.Visibility=busy&&!saving?Visibility.Visible:Visibility.Collapsed;
                reset.Visibility=!busy&&reference!=null?Visibility.Visible:Visibility.Collapsed;
                resultPanel.Visibility=qualityReport!=null?Visibility.Visible:Visibility.Collapsed;
                if(qualityReport==null)resultPanel.IsExpanded=false;
            }
            void Clear(){
                reference=null;plan=null;result=null;qualityReport=null;progress.Value=0;
                savedPath=null;saveNotice.Text="";
                no.Text=progressText.Text=resultSummary.Text="";Refresh();
            }
            void Device(bool source,ComboBox brand,ComboBox model){
                int index=source?0:1;string label=source?"Sinyal jeneratörü":"Spektrum analizörü";
                var card=new StackPanel();
                devices.Children.Add(new Border{Child=card,Padding=new Thickness(12,7,12,6),BorderThickness=new Thickness(1),
                    BorderBrush=SystemParameters.HighContrast?SystemColors.WindowTextBrush:Edge,
                    CornerRadius=new CornerRadius(8),Margin=new Thickness(0,6,0,5)});
                card.Children.Add(SectionTitle(label,true));
                var line=new WrapPanel();card.Children.Add(line);
                void Wrap(string title,Control field){var col=new StackPanel{Margin=new Thickness(0,0,9,0)};line.Children.Add(col);Field(col,title,field);}
                Wrap("Marka",brand);Wrap("Model",model);
                var limits=source?sourceLimit:receiverLimit;
                var limitWrap=new StackPanel{Margin=new Thickness(8,0,0,3)};
                limitWrap.Children.Add(limits);
                var btns=new WrapPanel{VerticalAlignment=VerticalAlignment.Bottom};line.Children.Add(btns);
                var connection=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,1,0,6)};
                card.Children.Add(connection);
                dots[index]=new Ellipse{Width=9,Height=9,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center};
                labels[index]=new TextBlock{TextWrapping=TextWrapping.Wrap,MaxWidth=490};
                connection.Children.Add(dots[index]);connection.Children.Add(labels[index]);
                Led(index,false,"Bağlı değil");
                card.Children.Add(new Expander{Header=source?"Çıkış sınırı":"Giriş sınırı",Content=limitWrap});
                if(source){
                    var limitActions=Buttons();limitWrap.Children.Add(limitActions);
                    readPower=Add(limitActions,"Çıkış sınırını oku",async(s,e)=>await ReadOutputLimit());
                }
                Add(btns,"Adres…",(s,e)=>{
                    var updated=EditCableEndpoint(connections??win,label,(string)brand.SelectedItem,(string)model.SelectedItem,settings[index]);
                    if(updated==null)return;
                    settings[index]=updated;
                    if(!source&&Equals(brand.SelectedItem,"Harogic"))ArmHtra();
                    Forget(index,"Ayarlar değişti.");Clear();linkNotice.Text=label+" ayarları kaydedildi. Doğrulamak için Bağlan’a bas.";
                });
                brand.SelectionChanged+=(s,e)=>{
                    if(applyingDevice)return;
                    var name=(string)brand.SelectedItem;
                    model.ItemsSource=CableModels(source,name);model.SelectedIndex=0;
                    settings[index]=new CableEndpoint();
                    if(!source){if(name=="Harogic")ArmHtra();else{htraArmed=false;htraFailure=null;}}
                    Forget(index,"Marka değişti.");Clear();
                };
                model.SelectionChanged+=(s,e)=>{
                    if(applyingDevice)return;
                    if(!source&&Equals(brand.SelectedItem,"Harogic")&&model.SelectedItem!=null)ArmHtra();
                    Forget(index,"Model değişti.");Clear();
                };
            }
            Device(true,sb,sm);Device(false,ab,am);UpdateReceiverLimit();
            configuration.Children.Add(SectionTitle("Frekans taraması",true));
            var freq=new WrapPanel();configuration.Children.Add(freq);
            var first=CableEntry("1000");var last=CableEntry("1100");var step=CableEntry("25");var rbw=CableEntry("10000");
            void Number(string label,TextBox box){var col=new StackPanel{Margin=new Thickness(0,0,9,0)};freq.Children.Add(col);Field(col,label,box);box.TextChanged+=(s,e)=>Clear();}
            Number("Başlangıç (MHz)",first);Number("Bitiş (MHz)",last);Number("Adım (MHz)",step);Number("RBW (Hz)",rbw);
            var rf=new WrapPanel();configuration.Children.Add(rf);
            var power=CableEntry(LiveCableSweep.DefaultPowerDbm.ToString(CultureInfo.CurrentCulture));
            void RfField(string label,Control control){
                var col=new StackPanel{Margin=new Thickness(0,0,9,0)};rf.Children.Add(col);Field(col,label,control);
                System.Windows.Automation.AutomationProperties.SetName(control,label);
            }
            RfField("RF genliği (dBm)",power);
            var impedance=CableChoice("50 Ω","75 Ω");
            RfField("Hat empedansı",impedance);
            var quality=CableChoice("Hızlı · 1 okuma","Standart · 3 okuma","Hassas · 5 okuma");
            quality.SelectedIndex=1;RfField("Ölçüm kalitesi",quality);
            quality.SelectionChanged+=(s,e)=>Clear();
            quality.ToolTip="Standart: ≥10 dB sinyal payı, ≤1 dB yayılım. Hassas: ≥15 dB, ≤0,5 dB. Hızlı mod kararlılığı ölçmez.";
            power.ToolTip="0,25 dB adımlı. Jeneratör seçtiğin seviyeyi desteklemeli.";
            var fixture=new StackPanel{Visibility=Visibility.Collapsed};
            var fixtureLimit=CableEntry();
            System.Windows.Automation.AutomationProperties.SetName(fixtureLimit,"Düzeneğin güvenli jeneratör sınırı (dBm)");
            Field(fixture,"Düzeneğin güvenli jeneratör sınırı (dBm)",fixtureLimit);
            fixture.Children.Add(Note("Bu değer jeneratör çıkışındaki güvenli sınırdır. Analizörün portu, bant, preamp ve referansta da bağlı kalacak fiziksel zayıflatıcıları hesaba kat. Hasar sınırını ölçüm hedefi olarak kullanma."));
            var pad=CableEntry("0");
            System.Windows.Automation.AutomationProperties.SetName(pad,"Sabit harici zayıflatma (dB)");
            var padGroup=new StackPanel();
            Field(padGroup,"Sabit harici zayıflatma (dB)",pad);
            padGroup.Children.Add(Note("Yalnız HAROGIC ön kontrolünde kullanılır. Referans ve kablo ölçümünde, tüm bantta doğruladığın en düşük sabit harici değeri yaz. Yoksa 0 bırak."));
            fixture.Children.Add(padGroup);
            configuration.Children.Add(fixture);
            pad.TextChanged+=(s,e)=>Clear();
            void ShowFixture(){
                var value=power.Text.Trim().Replace('−','-').Replace(',','.');
                fixture.Visibility=decimal.TryParse(value,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,out var level)&&level>0?Visibility.Visible:Visibility.Collapsed;
            }
            fixtureLimit.TextChanged+=(s,e)=>Clear();
            var matchNote=Note("75 Ω seçimi cihazın portunu değiştirmez. 50 Ω port varsa uygun fiziksel uyum elemanını kullan. Referansta ve kablo ölçümünde uyum elemanları aynı kalsın.");
            var matchingBox=new CheckBox{Content="75 Ω hattın fiziksel uyumunu kontrol ettim."};
            configuration.Children.Add(matchNote);configuration.Children.Add(matchingBox);
            matchNote.Visibility=matchingBox.Visibility=Visibility.Collapsed;
            power.TextChanged+=(s,e)=>{ShowFixture();Clear();};
            impedance.SelectionChanged+=(s,e)=>{
                matchingBox.IsChecked=false;lineOhms=impedance.SelectedIndex==1?75:50;UpdateReceiverLimit();
                matchNote.Visibility=matchingBox.Visibility=impedance.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
                Clear();
            };
            matchingBox.Checked+=(s,e)=>Clear();matchingBox.Unchecked+=(s,e)=>Clear();
            stage.Children.Add(guide);
            stage.Children.Add(progress);stage.Children.Add(progressText);stage.Children.Add(no);
            void UpdatePlanSummary(){
                planSummary.Text="Tarama: "+first.Text+"–"+last.Text+" MHz  ·  "+step.Text+" MHz adım  ·  RBW "+
                    rbw.Text+" Hz  ·  "+power.Text+" dBm  ·  "+impedance.SelectedItem;
            }
            UpdatePlanSummary();
            var settingsNotice=new InlineNotice();
            void ShowSettings(){
                var pane=CableForm();var popup=CableDialog(win,"Ölçüm ayarları",pane,590);
                var title=SectionTitle("Ölçüm ayarları",true);title.FontSize=21;pane.Children.Add(title);
                pane.Children.Add(configuration);
                pane.Children.Add(Note("Ayar değişirse önceki referans geçersiz olur."));pane.Children.Add(settingsNotice);
                var actions=Buttons();pane.Children.Add(actions);
                void Done(){
                    try{PreparePlan();popup.DialogResult=true;}
                    catch(InvalidDataException ex){settingsNotice.Error(ex.Message);}
                    catch(ArgumentException ex){settingsNotice.Error(ex.Message);}
                    catch(OverflowException){settingsNotice.Error("Sayı izin verilen aralığın dışında.");}
                }
                var done=Add(actions,"Tamam",(s,e)=>Done());done.IsDefault=true;done.Tag="primary";
                settingsNotice.Text="";
                popup.Closing+=(s,e)=>{
                    if(popup.DialogResult==true)return;
                    try{PreparePlan();}
                    catch(InvalidDataException ex){settingsNotice.Error(ex.Message);}
                    catch(ArgumentException ex){settingsNotice.Error(ex.Message);}
                    catch(OverflowException){settingsNotice.Error("Sayı izin verilen aralığın dışında.");}
                    if(settingsNotice.Text.Length>0)no.Error("Ölçüm ayarlarını kontrol et: "+settingsNotice.Text);
                };
                popup.Closed+=(s,e)=>{
                    pane.Children.Remove(configuration);pane.Children.Remove(settingsNotice);UpdatePlanSummary();
                };
                popup.ShowDialog();
            }
            string F(double value)=>value.ToString("0.##",CultureInfo.CurrentCulture);
            string Frequency(LiveCableSweep.Plan p,int i)=>(p.Hz[i]/1e6).ToString("0.######",CultureInfo.CurrentCulture)+" MHz";
            void Summarize(LiveCableSweep.Report report,LiveCableSweep.Plan p){
                resultSummary.Text="En düşük kayıp: "+F(report.MinLoss)+" dB @ "+Frequency(p,report.MinLossIndex)+
                    "   |   En yüksek: "+F(report.MaxLoss)+" dB @ "+Frequency(p,report.MaxLossIndex)+
                    "\nEn dar sinyal payı: "+F(report.WorstMargin)+" dB @ "+Frequency(p,report.WorstMarginIndex)+
                    (report.HasSpread?"   |   En büyük okuma yayılımı: "+F(report.MaxSpread)+" dB":"   |   Tekrar kararlılığı ölçülmedi.");
                resultSummary.Text+=report.ReferenceCheck==null?"\nÖlçüm sonrası referans kontrolü yapılmadı.":
                    "\nReferans sapması: "+F(report.WorstDrift)+" dB @ "+Frequency(p,report.WorstDriftIndex)+
                    (report.DriftFailed?" · 0,5 dB sınırı aşıldı.":" · 0,5 dB sınırı içinde.");
            }
            var bar=Buttons();stage.Children.Add(bar);
            var resultBody=new StackPanel{Margin=new Thickness(7,0,0,0)};
            var resultActions=Buttons();resultBody.Children.Add(resultSummary);resultBody.Children.Add(saveNotice);resultBody.Children.Add(resultActions);
            resultPanel.Content=resultBody;body.Children.Add(resultPanel);
            LiveCableIdentity.Device ChooseDevice(Window owner,int index,LiveCableIdentity.Device[] matches){
                var pane=CableForm();
                var title=index==0?"Jeneratörü seç":"Analizörü seç";
                var popup=CableDialog(owner,title,pane,570);
                pane.Children.Add(SectionTitle(title,true));
                pane.Children.Add(Note("Birden fazla cihaz yanıt verdi. Ölçüm hattına bağlı olanı seç."));
                var list=new ListBox{ItemsSource=matches,MinHeight=100,MaxHeight=250};
                pane.Children.Add(list);
                var actions=Buttons();pane.Children.Add(actions);
                var choose=Add(actions,"Seç",(s,e)=>popup.DialogResult=true);choose.Tag="primary";choose.IsEnabled=false;
                list.SelectionChanged+=(s,e)=>choose.IsEnabled=list.SelectedItem!=null;
                Add(actions,"Vazgeç",(s,e)=>popup.Close()).IsCancel=true;
                return popup.ShowDialog()==true?list.SelectedItem as LiveCableIdentity.Device:null;
            }
            void RememberGenerator(LiveCableIdentity.Device device){
                string key=LiveCableIdentity.LanGeneratorKey(device);
                if(key==null||(cfg.LiveCableLanGeneratorHost==device.Host&&cfg.LiveCableLanGeneratorPort==device.Port&&
                    cfg.LiveCableLanGeneratorIdentity==key))return;
                cfg.LiveCableLanGeneratorHost=device.Host;
                cfg.LiveCableLanGeneratorPort=device.Port;
                cfg.LiveCableLanGeneratorIdentity=key;
                SaveConfig(linkNotice);
            }
            async Task ReadOutputLimit(){
                if(connections==null||!connections.IsVisible||!connected[0]||active!=null||monitoring)return;
                var end=settings[0].Copy();
                string vendor=(string)sb.SelectedItem, model=(string)sm.SelectedItem, expected=identities[0];
                if(vendor=="Vaunix")return;
                var cts=new CancellationTokenSource();scan=cts;monitoring=true;Refresh();
                int revision=revisions[0];sourceLimit.Text="Maks. RF çıkış okunuyor…";
                try{
                    var powerInfo=await Task.Run(()=>{
                        using(var src=(LiveScpiSource)CableConnect(true,vendor,model,end,false,cts.Token)){
                            if(src.Identity!=expected)throw new InvalidDataException("Cihaz kimliği değişti; bağlantıyı doğrula.");
                            return Tuple.Create(src.ReadMaximum(cts.Token,out var hz),hz);
                        }
                    },cts.Token);
                    if(!cts.IsCancellationRequested&&connections!=null&&revisions[0]==revision)
                        sourceLimit.Text="Maks. RF çıkış: "+powerInfo.Item1.ToString("0.##",CultureInfo.CurrentCulture)+
                            " dBm @ "+(powerInfo.Item2/1e6).ToString("0.######",CultureInfo.CurrentCulture)+" MHz (cihaz ayarı).";
                }catch(OperationCanceledException){}
                catch(Exception e) when(e is IOException||e is InvalidDataException||e is SocketException){
                    if(!cts.IsCancellationRequested&&connections!=null&&revisions[0]==revision)
                        sourceLimit.Text="Maks. RF çıkış okunamadı. Cihaz ekranından/kılavuzundan doğrula.";
                }finally{
                    if(cts.IsCancellationRequested&&sourceLimit.Text=="Maks. RF çıkış okunuyor…")ResetSourceLimit();
                    scan=null;monitoring=false;cts.Dispose();Refresh();
                }
            }
            async Task FindAutomatic(bool showChoices){
                if(!automatic||monitoring||active!=null||connections==null||!connections.IsVisible)return;
                monitoring=true;var cts=new CancellationTokenSource();scan=cts;var token=cts.Token;Refresh();
                var known=cfg.Devices.Select(d=>d.Address).Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
                var current=settings.Select(x=>x.Copy()).ToArray();
                string priorHost=cfg.LiveCableLanGeneratorHost,priorKey=cfg.LiveCableLanGeneratorIdentity;
                int priorPort=cfg.LiveCableLanGeneratorPort;
                var report=new System.Collections.Generic.List<string>();
                bool probe=true;
                try{
                    linkNotice.Text="SCPI cihazları tanınıyor…";
                    var found=await Task.Run(()=>{
                        var endpoints=current.Where(x=>x.Host.Length>0&&int.TryParse(x.Port,out _))
                            .Select(x=>Tuple.Create(x.Host,int.Parse(x.Port)))
                            .Concat(priorPort>=1&&priorPort<=65535&&!string.IsNullOrEmpty(priorKey)&&!string.IsNullOrEmpty(priorHost)
                                ?LiveCableDiscovery.OnLocalNetwork(new[]{priorHost}).Select(x=>Tuple.Create(x,priorPort))
                                :Enumerable.Empty<Tuple<string,int>>())
                            .Concat(LiveCableDiscovery.Candidates(true).Select(x=>Tuple.Create(x,5025)))
                            .Concat(LiveCableDiscovery.OnLocalNetwork(known).Select(x=>Tuple.Create(x,5025)));
                        return LiveCableIdentity.Discover(endpoints,token);
                    },token);
                    if(!automatic||token.IsCancellationRequested||connections==null||!connections.IsVisible){probe=false;return;}
                    for(int i=0;i<2;i++){
                        if(token.IsCancellationRequested){probe=false;return;}
                        int index=i;var s=current[i];
                        if(i==0&&Equals(sb.SelectedItem,"Vaunix")&&File.Exists(s.Dll))continue;
                        bool restoreGenerator=i==0&&!showChoices&&!string.IsNullOrEmpty(priorKey)&&
                            (s.Host.Length==0||s.Discovered||identities[i]!=null&&s.Host==priorHost);
                        var matches=found.Devices.Where(x=>x.Source==(index==0)&&
                            (showChoices||restoreGenerator||s.Host.Length==0||x.Host==s.Host&&x.Port.ToString(CultureInfo.InvariantCulture)==s.Port)).ToArray();
                        if(restoreGenerator)matches=LiveCableIdentity.ReconnectGenerators(matches,priorKey);
                        string role=index==0?"Jeneratör":"Analizör";
                        var pick=matches.Length==1?matches[0]:matches.Length>1&&showChoices?ChooseDevice(connections,index,matches):null;
                        if(pick==null){
                            if(matches.Length>1)report.Add(role+": birden çok cihaz bulundu. Otomatik bul’a basıp seç.");
                            else if(restoreGenerator){
                                if(connected[i])Clear();
                                Led(i,false,"Önceki jeneratör doğrulanamadı.");
                                report.Add("Önceki jeneratör bulunamadı. Başka bir cihaz seçmek için Otomatik bul’a bas.");
                            }
                            else if(s.Host.Length==0)report.Add(role+": desteklenen SCPI yanıtı yok.");
                            else{if(connected[i])Clear();Led(i,false,"Bu adresten uyumlu cihaz yanıtı alınamadı.");}
                            continue;
                        }
                        token.ThrowIfCancellationRequested();
                        var brand=i==0?sb:ab;var combo=i==0?sm:am;
                        applyingDevice=true;
                        try{
                            brand.SelectedItem=pick.Vendor;
                            combo.ItemsSource=CableModels(i==0,pick.Vendor).Concat(new[]{pick.Model}).Distinct().ToArray();
                            combo.SelectedItem=pick.Model;
                            settings[i]=new CableEndpoint{Host=pick.Host,Port=pick.Port.ToString(CultureInfo.InvariantCulture),Discovered=s.Host.Length==0||s.Discovered||s.Host!=pick.Host};
                            revisions[i]++;
                        }finally{applyingDevice=false;}
                        string liveIdentity=pick.Vendor+" "+pick.Model+" · "+pick.Raw+" · "+pick.Host+":"+pick.Port;
                        bool newly=!connected[i]||identities[i]!=liveIdentity;
                        if(newly){Clear();if(i==0)ResetSourceLimit();}
                        if(i==1)UpdateReceiverLimit();
                        identities[i]=liveIdentity;
                        Led(i,true,"Bağlandı · "+pick.Name+" · "+pick.Host+":"+pick.Port);
                        if(newly)NotifyCable("Bağlantı kuruldu",pick.Name+" · "+pick.Host);
                        if(i==0)RememberGenerator(pick);
                        report.Add(role+": "+pick.Name);
                    }
                    if(found.Unknown.Length>0)report.Add("Ölçüm profili olmayan yanıtlar: "+string.Join("; ",found.Unknown.Take(3)));
                }catch(OperationCanceledException){probe=false;}
                catch(Exception ex) when(ex is System.Net.NetworkInformation.NetworkInformationException||ex is SocketException||ex is IOException){
                    report.Add("Otomatik tanıma tamamlanamadı: "+ex.Message);
                }finally{monitoring=false;scan=null;cts.Dispose();Refresh();}
                if(probe&&automatic&&connections!=null&&connections.IsVisible){
                    await CheckLinks(false,false,true);
                    if(automatic&&connections!=null&&connections.IsVisible)
                        linkNotice.Text=connected[0]&&connected[1]?"İki cihaz hazır. Yeniden bağlanmadan Referansı ölç’e geç.":string.Join("  ",report);
                }
            }
            async Task CheckLinks(bool explicitClick,bool allowDiscovery=true,bool skipVerified=false){
                if(!automatic||monitoring||active!=null||connections==null||!connections.IsVisible||connected[0]&&connected[1])return;
                monitoring=true;var cts=new CancellationTokenSource();scan=cts;var token=cts.Token;Refresh();
                try{
                    for(int i=0;i<2;i++){
                        int index=i,revision=revisions[i];
                        string brand=(string)(i==0?sb:ab).SelectedItem,model=(string)(i==0?sm:am).SelectedItem;
                        if(string.IsNullOrEmpty(model))continue;
                        var end=settings[i].Copy();bool discover=brand!="Vaunix"&&end.Host=="";
                        if(connected[i]||skipVerified&&brand!="Vaunix"||discover&&!allowDiscovery)continue;
                        bool allowHtra=index==1&&HtraServer.ShouldStart(htraArmed&&!htraTried,brand,end.Host,end.Port);
                        string rememberedFailure=index==1&&brand=="Harogic"?htraFailure:null;
                        bool triedHtra=false,usedLocal=false;
                        LiveCableIdentity.Device lanGenerator=null;
                        try{
                            string identified=await Task.Run(()=>{
                                string Probe(CableEndpoint pick,int ms){
                                    using(var link=(IDisposable)CableConnect(index==0,brand,model,pick,false,token,ms)){
                                        if(link is LiveScpiSource lan)
                                            lanGenerator=LiveCableIdentity.Classify(lan.DeviceId,pick.Host,int.Parse(pick.Port));
                                        return index==0?((LiveCableSweep.Source)link).Identity:((LiveCableSweep.Analyzer)link).Identity;
                                    }
                                }
                                string StartHtra(CableEndpoint local){
                                    token.ThrowIfCancellationRequested();
                                    triedHtra=true;
                                    string error=HtraServer.EnsureStarted(token);
                                    if(error!=null)throw new InvalidDataException(error);
                                    for(int t=0;t<10;t++){
                                        if(token.WaitHandle.WaitOne(450))token.ThrowIfCancellationRequested();
                                        try{return Probe(local,650);}
                                        catch(SocketException ex) when(ex.SocketErrorCode==SocketError.ConnectionRefused){}
                                        catch(IOException){}
                                    }
                                    throw new IOException("HTRA_SCPI çalışıyor fakat 5025 yanıt vermiyor. HAROGIC cihaz bağlantısını ve sunucu ayarını kontrol et.");
                                }
                                if(!discover){
                                    try{
                                        string direct=Probe(end,2200);
                                        usedLocal=allowHtra;
                                        return direct;
                                    }catch(SocketException ex) when(ex.SocketErrorCode==SocketError.ConnectionRefused&&allowHtra){
                                        usedLocal=true;
                                        return StartHtra(end);
                                    }
                                }
                                string match=null;bool localClosed=false;
                                foreach(string host in LiveCableDiscovery.Candidates(brand=="Harogic")){
                                    token.ThrowIfCancellationRequested();
                                    var candidate=end.Copy();candidate.Host=host;string found;
                                    try{found=Probe(candidate,400);}
                                    catch(SocketException ex) when(host=="127.0.0.1"&&ex.SocketErrorCode==SocketError.ConnectionRefused){localClosed=true;continue;}
                                    catch(Exception ex) when(ex is IOException||ex is SocketException||ex is InvalidDataException){continue;}
                                    if(match!=null)throw new InvalidDataException("Birden çok uygun cihaz bulundu. Bağlantı ayarlarından adresi seç.");
                                    match=found;end.Host=host;
                                    if(brand=="Harogic"&&host=="127.0.0.1"){usedLocal=allowHtra;break;}
                                }
                                if(match==null&&allowHtra&&localClosed){
                                    end.Host="127.0.0.1";usedLocal=true;return StartHtra(end);
                                }
                                if(match==null)throw new InvalidDataException(rememberedFailure??"Yerel ağda uygun cihaz bulunamadı. Bağlantı ayarlarından IPv4 ve portu gir.");
                                return match;
                            },token);
                            if(token.IsCancellationRequested||revisions[i]!=revision)continue;
                            if(discover){end.Discovered=true;settings[i]=end;}
                            if(allowHtra&&usedLocal){
                                htraTried=true;htraFailure=null;
                                if(!triedHtra)_=Task.Run(()=>HtraServer.RememberLocation());
                            }
                            bool newly=!connected[i]||identities[i]!=identified;identities[i]=identified;
                            Led(i,true,"Bağlandı · "+(brand=="Vaunix"?identified:end.Host+":"+end.Port));
                            if(newly&&index==0)ResetSourceLimit();
                            if(newly)NotifyCable("Bağlantı kuruldu",brand+" "+model+(brand=="Vaunix"?" · USB":" · "+end.Host));
                            if(index==0&&lanGenerator!=null)RememberGenerator(lanGenerator);
                        }catch(Exception ex) when(ex is IOException||ex is SocketException||ex is InvalidDataException||ex is UnauthorizedAccessException||ex is System.Net.NetworkInformation.NetworkInformationException){
                            if(token.IsCancellationRequested||revisions[i]!=revision)continue;
                            if(triedHtra){htraTried=true;htraFailure=ex.Message;}
                            if(end.Discovered)settings[i]=new CableEndpoint();
                            Led(i,false,"Bağlı değil · "+ex.Message);
                        }
                    }
                    if(explicitClick&&automatic)linkNotice.Text=connected[0]&&connected[1]?"İki cihaz hazır. Referansı ölçebilirsin.":"Bağlanamayan cihazın yanında hata nedeni yazıyor.";
                }catch(OperationCanceledException){}
                finally{monitoring=false;scan=null;cts.Dispose();Refresh();}
            }
            LiveCableSweep.Plan PreparePlan(){
                decimal level=CableNumber(power,"RF genliği");
                decimal? safe=level>0&&fixtureLimit.Text.Trim().Length>0?
                    CableNumber(fixtureLimit,"Düzeneğin güvenli jeneratör sınırı"):(decimal?)null;
                return new LiveCableSweep.Plan(CableNumber(first,"Başlangıç"),CableNumber(last,"Bitiş"),CableNumber(step,"Adım"),CableNumber(rbw,"RBW"),
                    level,lineOhms,matchingBox.IsChecked==true,safe,
                    level>0&&Equals(ab.SelectedItem,"Harogic")?CableNumber(pad,"Sabit harici zayıflatma"):0m,
                    (LiveCableSweep.Quality)quality.SelectedIndex);
            }
            async Task Act(bool referenceCheck=false){
                var tokenSource=new CancellationTokenSource();active=tokenSource;var token=tokenSource.Token;
                string sourceBrand=(string)sb.SelectedItem,sourceModel=(string)sm.SelectedItem,anaBrand=(string)ab.SelectedItem,anaModel=(string)am.SelectedItem;
                var a=settings[0].Copy();var b=settings[1].Copy();
                var old=reference;string expectedSource=identities[0],expectedAnalyzer=identities[1];Refresh();
                try{
                    ValidateCableEndpoint(sourceBrand,a);ValidateCableEndpoint(anaBrand,b);
                    if(sourceBrand!="Vaunix"&&a.Host==b.Host&&a.Port==b.Port)throw new InvalidDataException("Jeneratör ve analizör için farklı cihaz adresleri kullan.");
                    if(old==null)plan=PreparePlan();
                    if(!referenceCheck){result=null;qualityReport=null;resultSummary.Text="";savedPath=null;saveNotice.Text="";Refresh();}
                    var request=plan;
                    no.Text=referenceCheck?"Referans yeniden kontrol ediliyor…":old==null?"Referans ölçülüyor…":"Kablo ölçülüyor…";
                    progress.Maximum=request.Hz.Length;progress.Value=0;
                    progressText.Text="0 / "+request.Hz.Length+" nokta · "+request.Samples+" okuma";
                    IProgress<int> tick=new Progress<int>(x=>{
                        if(active!=tokenSource)return;
                        progress.Value=x;progressText.Text=x+" / "+request.Hz.Length+" nokta · "+Frequency(request,x-1);
                    });
                    var taken=await Task.Run(()=>{
                        using(var analyzer=(LiveCableSweep.Analyzer)CableConnect(false,anaBrand,anaModel,b,true,token)){
                            LiveCableSweep.VerifySelectedIdentity(expectedAnalyzer,analyzer.Identity,"Analizör");
                            using(var source=(LiveCableSweep.Source)CableConnect(true,sourceBrand,sourceModel,a,true,token)){
                                LiveCableSweep.VerifySelectedIdentity(expectedSource,source.Identity,"Jeneratör");
                                return LiveCableSweep.Run(request,source,analyzer,old,(x,n)=>tick.Report(x),token);
                            }
                        }
                    },token);
                    token.ThrowIfCancellationRequested();
                    if(referenceCheck){
                        qualityReport.CheckReference(taken);Summarize(qualityReport,request);
                        if(qualityReport.DriftFailed){
                            no.Error("Referans sapması sınırı aştı. Yeni referans al; teşhis için CSV’yi kaydedebilirsin.");
                            if(savedPath!=null)saveNotice.Warn("Daha önce otomatik kaydedilen XML’i kullanma: "+savedPath);
                        }
                        else no.Text="Referans kontrolü geçti. Kablo sonucu doğrulandı.";
                    }
                    else if(old==null){reference=taken;no.Text="Referans hazır. RF kapalı; bağlantıyı cihaz üzerinden de kontrol et.";}
                    else{
                        var report=new LiveCableSweep.Report(old,taken);
                        result=CableLiveData(old,taken);qualityReport=report;Summarize(report,request);
                        no.Success(taken.Power.Length+" nokta doğrulandı.");resultPanel.IsExpanded=true;
                        saving=true;saveNotice.Text="XML kaydediliyor…";Refresh();
                        var points=result.First.Points;
                        var localTime=DateTime.Now;
                        try{
                            savedPath=await Task.Run(()=>CableLossArchive.SaveAutomatic(folder,dataFolder,points,localTime));
                            saveNotice.Success("Otomatik kaydedildi: "+savedPath);
                            NotifyCable("Kablo kaybı kaydedildi",System.IO.Path.GetFileName(savedPath));
                        }catch(Exception ex) when(CableLossArchive.StorageError(ex)){
                            saveNotice.Warn("Otomatik kayıt yapılamadı. Sonucu kaybetmeden XML kaydet’i kullan. "+ex.Message);
                        }finally{saving=false;}
                    }
                }catch(OperationCanceledException){if(automatic)no.Text="İşlem durduruldu.";else no.Text="Bağlantı kesildi. Otomatik bağlantı kapalı.";}
                catch(Exception ex) when(ex is IOException||ex is SocketException||ex is InvalidDataException||ex is UnauthorizedAccessException||ex is System.ComponentModel.Win32Exception){
                    if(ex.Message.StartsWith("RF çıkışının kapandığı",StringComparison.Ordinal)){reference=null;plan=null;result=null;qualityReport=null;resultSummary.Text="";}
                    no.Error(ex.Message);
                }catch(OverflowException){
                    no.Error("Ölçüm ayarlarındaki sayı izin verilen aralığın dışında.");
                }finally{active=null;tokenSource.Dispose();Refresh();}
            }
            void Disconnect(){
                automatic=false;htraArmed=false;scan?.Cancel();active?.Cancel();
                Forget(0,"Bağlantı kesildi");Forget(1,"Bağlantı kesildi");
                Clear();no.Text=linkNotice.Text="Otomatik bağlantı kapalı. Yeniden başlatmak için Bağlan’a bas.";
                cfg.LiveCableAutoPaused=true;SaveConfig(no);Refresh();
            }
            connectButton=Add(entryBar,"Cihaz bağlantısı…",(s,e)=>{
                if(connections!=null||active!=null)return;
                var pane=CableForm();
                var popup=connections=CableDialog(win,"Cihaz bağlantısı",pane,650);
                var title=SectionTitle("Cihaz bağlantısı",true);title.FontSize=21;pane.Children.Add(title);
                pane.Children.Add(Note("Cihaz bulunmazsa adresini girip Bağlan’a bas."));
                pane.Children.Add(devices);pane.Children.Add(linkNotice);
                var controls=Buttons();pane.Children.Add(controls);
                void Resume(){automatic=true;cfg.LiveCableAutoPaused=false;SaveConfig(linkNotice);}
                find=Add(controls,"Otomatik bul",async(a,b)=>{Resume();await FindAutomatic(true);});
                test=Add(controls,"Bağlan",async(a,b)=>{
                    if(monitoring||connected[0]&&connected[1])return;
                    Resume();if(!connected[1]&&Equals(ab.SelectedItem,"Harogic"))ArmHtra();await CheckLinks(true);
                });
                test.Tag="primary";
                Add(controls,"Bağlantıyı kes",(a,b)=>Disconnect());
                Add(controls,"Kapat",(a,b)=>popup.Close()).IsCancel=true;
                popup.Loaded+=async(a,b)=>{
                    while(monitoring&&popup.IsVisible)await Task.Delay(80);
                    if(!popup.IsVisible)return;
                    if(automatic)await FindAutomatic(false);
                    else linkNotice.Text="Otomatik bağlantı kapalı. Yeniden başlatmak için Bağlan’a bas.";
                };
                popup.Closed+=(a,b)=>{
                    scan?.Cancel();connections=null;pane.Children.Remove(devices);pane.Children.Remove(linkNotice);test=null;find=null;Refresh();
                };
                Refresh();
                popup.ShowDialog();
                padGroup.Visibility=Equals(ab.SelectedItem,"Harogic")?Visibility.Visible:Visibility.Collapsed;
            });
            settingsButton=Add(entryBar,"Ölçüm ayarları…",(s,e)=>ShowSettings());
            run=Add(bar,"Referans ölç",async(s,e)=>{if(active==null&&!monitoring&&automatic&&connected[0]&&connected[1])await Act();});run.Tag="primary";
            stop=Add(bar,"Durdur",(s,e)=>{active?.Cancel();no.Text="Durduruluyor…";});
            reset=Add(bar,"Referansı sıfırla",(s,e)=>Clear());
            plot=Add(resultActions,"Grafiği göster",(s,e)=>win.DialogResult=true);
            verify=Add(resultActions,"Referansı kontrol et…",async(s,e)=>{
                if(active!=null||qualityReport==null)return;
                var confirmed=MessageBox.Show(win,
                    "RF’nin kapalı olduğunu cihazdan doğrula. Test kablosunu çıkar ve ilk referans hattını aynı bağlantılarla yeniden kur. Hazırsa Evet’e bas.",
                    "Ölçüm sonrası referans kontrolü",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
                if(confirmed==MessageBoxResult.Yes)await Act(true);
            });
            openFolder=Add(resultActions,"Kayıt klasörünü aç",(s,e)=>{
                if(savedPath==null)return;
                try{
                    var directory=System.IO.Path.GetDirectoryName(savedPath);
                    if(!Directory.Exists(directory))throw new DirectoryNotFoundException("Kayıt klasörü artık bu konumda yok.");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(directory){UseShellExecute=true})?.Dispose();
                }catch(Exception ex) when(CableLossArchive.StorageError(ex)||ex is System.ComponentModel.Win32Exception){
                    saveNotice.Warn("Kayıt klasörü açılamadı: "+ex.Message);
                }
            });
            xml=Add(resultActions,"XML kaydet…",(s,e)=>{
                try{
                    var d=new Microsoft.Win32.SaveFileDialog{Filter="Kablo kaybı XML (*.xml)|*.xml",FileName="Kablo-Kaybi.xml",OverwritePrompt=true};
                    if(d.ShowDialog(win)==true){CableLossArchive.SaveManual(d.FileName,result.First.Points);no.Text="Kablo kaybı XML olarak kaydedildi.";}
                }catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){no.Error("XML kaydedilemedi: "+ex.Message);}
            });
            csv=Add(resultActions,"Ölçüm raporu (CSV)…",(s,e)=>{
                var report=qualityReport;if(report==null)return;
                try{
                    var d=new Microsoft.Win32.SaveFileDialog{Filter="Ölçüm raporu CSV (*.csv)|*.csv",FileName="Kablo-Kaybi-Raporu.csv",OverwritePrompt=true};
                    if(d.ShowDialog(win)==true){report.SaveCsv(d.FileName);no.Text="Ölçüm raporu CSV olarak kaydedildi.";}
                }catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){no.Error("Ölçüm raporu kaydedilemedi: "+ex.Message);}
            });
            win.Closing+=(s,e)=>{
                if(active==null)return;
                e.Cancel=true;
                if(!saving){active.Cancel();no.Text="RF kapatılıyor. Tamamlanınca pencereyi kapatabilirsin.";}
            };
            win.Closed+=(s,e)=>{automatic=false;scan?.Cancel();tray?.Dispose();};
            Refresh();
            return win.ShowDialog()==true?result:null;
        }
    }
}
