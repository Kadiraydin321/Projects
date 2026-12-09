using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        Func<Task> vnaAuto;
        UIElement BuildVnaCalibration(){
            var panel=Section();
            var tabsCal=new TabControl();
            panel.Children.Add(SectionTitle("Keysight VNA kalibrasyonu",true));
            var state=new InlineNotice();panel.Children.Add(state);panel.Children.Add(tabsCal);
            StackPanel Page(string title){
                var inner=Section();tabsCal.Items.Add(new TabItem{Header=title,Content=RfScroll(inner)});return inner;
            }
            var connect=Page("1. Bağlantı");
            var template=Page("2. RF şablonu");
            var calibration=Page("3. Kalibrasyon");
            var archive=Page("4. Kaydet / çağır");
            string known=null,knownModel=null,knownIp=null;
            int knownPort=5025;
            CancellationTokenSource active=null;
            bool autoTried=false,updating=false,calValid=false;
            var host=RfBox(cfg.VnaHost??"");var port=RfBox("5025");
            var models=RfChoices(new[]{"Otomatik algıla"}.Concat(KeysightCalibration.Models).ToArray());
            var connection=RfRow(connect);RfField(connection,"VNA IPv4",host,164);RfField(connection,"TCP portu",port,92);RfField(connection,"Keysight modeli",models,190);
            connect.Children.Add(Note("Otomatik bağlantı yalnızca bilinen yerel adreslere kimlik sorgusu gönderir. Cihaz bulunmazsa IPv4 adresini yaz. Kalibrasyon kendiliğinden başlamaz."));
            var choices=new ComboBox{Visibility=Visibility.Collapsed};
            AutomationProperties.SetName(choices,"Bulunan Keysight analizörleri");
            connect.Children.Add(choices);
            var actions=Buttons();connect.Children.Add(actions);
            var notice=new InlineNotice();connect.Children.Add(notice);
            var choiceList=new List<Tuple<string,int,string,string>>();
            Button start=null,saveCsa=null,loadCsa=null,connectDirect=null,connectAuto=null,stop=null;
            bool CanRun()=>known!=null&&(KeysightCalibration.Modern(knownModel)||KeysightCalibration.Legacy(knownModel));
            void Controls(){
                if(start==null||stop==null)return;
                bool idle=active==null;
                host.IsEnabled=port.IsEnabled=models.IsEnabled=choices.IsEnabled=connectDirect.IsEnabled=connectAuto.IsEnabled=idle;
                start.IsEnabled=loadCsa.IsEnabled=idle&&CanRun();
                saveCsa.IsEnabled=idle&&CanRun()&&calValid;
                stop.IsEnabled=!idle&&!active.IsCancellationRequested;
            }
            void ClearIdentity(){
                known=knownModel=knownIp=null;calValid=false;
                state.Text="Keysight VNA bağlı değil.";Controls();
            }
            void SetIdentity(string ip,int tcp,string id,string found){
                known=id;knownModel=found;knownIp=ip;knownPort=tcp;calValid=false;
                updating=true;
                try{host.Text=ip;port.Text=tcp.ToString(CultureInfo.InvariantCulture);models.SelectedItem=found;}
                finally{updating=false;}
                cfg.VnaHost=ip;SaveConfig(notice);
                if(CanRun())state.Success(found+" · "+ip+":"+tcp+" · Bağlı");
                else state.Warn(found+" · Kimlik doğrulandı. Bu modelde kalibrasyon komutları henüz etkin değil.");
                Controls();
            }
            host.TextChanged+=(s,e)=>{if(!updating)ClearIdentity();};
            port.TextChanged+=(s,e)=>{if(!updating)ClearIdentity();};
            models.SelectionChanged+=(s,e)=>{if(!updating)ClearIdentity();};
            bool Expected(Exception e)=>e is IOException||e is SocketException||e is InvalidDataException||e is ArgumentException||
                e is UnauthorizedAccessException||e is System.Net.NetworkInformation.NetworkInformationException;
            async Task Work(Func<CancellationToken,Task> task,InlineNotice target){
                if(active!=null)return;
                var job=active=new CancellationTokenSource();Controls();target.Text="";
                try{await task(job.Token);}
                catch(OperationCanceledException){if(!closing)target.Warn("İşlem iptal edildi. Analizörde devam eden işlem veya kısmi ayar olabilir; cihaz ekranını kontrol et.");}
                catch(Exception e) when(Expected(e)){if(!closing)target.Error(e.Message);}
                finally{active=null;job.Dispose();if(!closing)Controls();}
            }
            async Task Probe(bool automatic){
                if(active!=null||closing)return;
                choices.Visibility=Visibility.Collapsed;choices.Items.Clear();choiceList.Clear();
                await Work(async token=>{
                    string typed=host.Text.Trim();
                    int tcp;
                    if(!int.TryParse(port.Text,out tcp)||tcp<1||tcp>65535)throw new ArgumentException("Geçerli TCP portu yaz.");
                    string expected=automatic||models.SelectedIndex<=0?null:models.SelectedItem as string;
                    var saved=cfg.Devices.Select(d=>d.Address).ToArray();
                    var found=await Task.Run(()=>{
                        var discovered=new List<Tuple<string,int,string,string>>();
                        var addresses=automatic?new[]{typed}.Concat(LiveCableDiscovery.Candidates(false))
                            .Concat(LiveCableDiscovery.OnLocalNetwork(saved)).Where(a=>!string.IsNullOrWhiteSpace(a)).Distinct().Take(16):new[]{typed};
                        foreach(var ip in addresses){
                            token.ThrowIfCancellationRequested();
                            try{
                                using(var link=new LiveCableScpi(ip,tcp,token,automatic?450:3000)){
                                    string id=link.Ask("*IDN?",token,automatic?500:3000);
                                    string model=KeysightCalibration.Identify(id);
                                    if(expected!=null&&model!=expected)throw new InvalidDataException("Seçili model "+expected+" ama bağlantı "+model+" cihazına ait.");
                                    discovered.Add(Tuple.Create(ip,tcp,id,model));
                                }
                            }catch(Exception e) when(automatic&&Expected(e)){}
                        }
                        return discovered;
                    },token);
                    token.ThrowIfCancellationRequested();
                    if(closing)return;
                    if(found.Count==1)SetIdentity(found[0].Item1,found[0].Item2,found[0].Item3,found[0].Item4);
                    else if(found.Count==0)notice.Warn("Keysight VNA bulunamadı. Cihazın IPv4 adresini ve SCPI portunu kontrol et.");
                    else{
                        choiceList.AddRange(found);
                        foreach(var item in found)choices.Items.Add(item.Item4+" · "+item.Item1+":"+item.Item2);
                        choices.Visibility=Visibility.Visible;notice.Text="Birden fazla VNA bulundu. Listeden cihazı seç.";
                    }
                },notice);
            }
            choices.SelectionChanged+=(s,e)=>{
                if(choices.SelectedIndex<0||choices.SelectedIndex>=choiceList.Count)return;
                var d=choiceList[choices.SelectedIndex];SetIdentity(d.Item1,d.Item2,d.Item3,d.Item4);
            };
            connectAuto=Add(actions,"Otomatik bağlan",async(s,e)=>await Probe(true));
            connectDirect=Add(actions,"IPv4 ile bağlan",async(s,e)=>await Probe(false));
            Add(actions,"Bağlantıyı kes",(s,e)=>{if(active==null)ClearIdentity();});
            vnaAuto=async()=>{if(autoTried)return;autoTried=true;if(!string.IsNullOrWhiteSpace(cfg.VnaHost))await Probe(true);};

            var list=RfChoices();var name=RfBox("");var lo=RfBox("1000");var hi=RfBox("1100");
            var spacing=RfChoices("Nokta sayısı (NOP)","Frekans adımı (MHz)");var points=RfBox("101");
            var bw=RfBox("1000");var avg=RfBox("1");var dbm=RfBox("-20");
            var method=RfChoices("ECal · Tam iki port","Response · Thru","Mekanik kit · İki port");
            var kit=RfBox("");var c1=RfBox("");var c2=RfBox("");
            var presets=RfRow(template);RfField(presets,"Kayıtlı şablon",list,206);RfField(presets,"Şablon adı",name,188);
            var frequency=RfRow(template);RfField(frequency,"Başlangıç (MHz)",lo);RfField(frequency,"Bitiş (MHz)",hi);
            var sample=RfRow(template);RfField(sample,"Aralık biçimi",spacing,176);RfField(sample,"NOP / adım",points);
            var receivers=RfRow(template);RfField(receivers,"IF BW (Hz)",bw);RfField(receivers,"Ortalama (AVG)",avg);RfField(receivers,"Güç (dBm)",dbm);
            Field(template,"Kalibrasyon türü",method);
            var kits=RfRow(template);RfField(kits,"Kit adı",kit,155);RfField(kits,"Port 1 konnektörü",c1,160);RfField(kits,"Port 2 konnektörü",c2,160);
            void ShowKit()=>kits.Visibility=method.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            method.SelectionChanged+=(s,e)=>ShowKit();ShowKit();
            template.Children.Add(Note("Adım, başlangıç–bitiş farkını tam bölmeli. Mekanik kit / konnektör adlarını modern cihazdaki listeden aynen yaz; klasik ENA’da kit cihazdan seçilir."));
            var templateNotice=new InlineNotice();template.Children.Add(templateNotice);
            var presetButtons=Buttons();template.Children.Add(presetButtons);
            void Fill(VnaTemplate t){
                string F(double n)=>n.ToString("G12",CultureInfo.InvariantCulture);
                name.Text=t.Name??"";lo.Text=F(t.StartMhz);hi.Text=F(t.StopMhz);spacing.SelectedIndex=t.UseStep?1:0;
                points.Text=F(t.StepOrPoints);bw.Text=F(t.IfHz);avg.Text=F(t.Average);dbm.Text=F(t.Power);method.SelectedIndex=t.Method;
                kit.Text=t.Kit??"";c1.Text=t.Connector1??"";c2.Text=t.Connector2??"";
            }
            VnaTemplate Read(){
                if(!int.TryParse(avg.Text,out int average))throw new ArgumentException("AVG için tam sayı gir.");
                var t=new VnaTemplate{Name=name.Text.Trim(),StartMhz=RfRead(lo,"Başlangıç"),StopMhz=RfRead(hi,"Bitiş"),
                    UseStep=spacing.SelectedIndex==1,StepOrPoints=RfRead(points,"NOP / adım"),IfHz=RfRead(bw,"IF BW"),
                    Average=average,Power=RfRead(dbm,"Güç"),Method=method.SelectedIndex,Kit=kit.Text.Trim(),Connector1=c1.Text.Trim(),Connector2=c2.Text.Trim()};
                KeysightCalibration.Validate(t);return t;
            }
            void ListPresets(VnaTemplate selected=null){
                list.ItemsSource=cfg.VnaTemplates.ToArray();list.SelectedItem=selected;
            }
            list.SelectionChanged+=(s,e)=>{if(list.SelectedItem is VnaTemplate t)Fill(t);};
            if(cfg.VnaTemplates==null)cfg.VnaTemplates=new List<VnaTemplate>();
            ListPresets();
            Add(presetButtons,"Yeni şablon",(s,e)=>{list.SelectedIndex=-1;Fill(new VnaTemplate());templateNotice.Text="";});
            Add(presetButtons,"Şablonu kaydet",(s,e)=>{
                try{
                    var t=Read();
                    if(t.Name.Length==0||t.Name.Length>64)throw new ArgumentException("Şablon adı 1–64 karakter olmalı.");
                    var previous=cfg.VnaTemplates;
                    var next=previous.Where(x=>!string.Equals(x.Name,t.Name,StringComparison.OrdinalIgnoreCase)).Concat(new[]{t}).ToList();
                    if(next.Count>32)throw new ArgumentException("En fazla 32 RF şablonu kaydedilebilir.");
                    cfg.VnaTemplates=next;
                    if(!SaveConfig(templateNotice)){cfg.VnaTemplates=previous;return;}
                    ListPresets(t);templateNotice.Success("RF şablonu kaydedildi.");
                }catch(ArgumentException ex){templateNotice.Error(ex.Message);}
            });

            calibration.Children.Add(Note("Kanal 1, port 1–2. Kalibrasyondan önce test edilen cihazı ayır; port ve standart limitlerini doğrula. Uygulama RF çıkışını kendiliğinden açmaz."));
            var calNote=new InlineNotice();calibration.Children.Add(calNote);
            var calButtons=Buttons();calibration.Children.Add(calButtons);
            void Confirm(string value,CancellationToken token){
                token.ThrowIfCancellationRequested();
                bool ready=Dispatcher.Invoke(()=>!closing&&MessageBox.Show(this,value+"\n\nHazır olduğunda Evet’e bas.",
                    "Kalibrasyon adımı",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)==MessageBoxResult.Yes);
                if(!ready)throw new OperationCanceledException();
            }
            void Remote(CancellationToken token,Action<LiveCableScpi,bool> execute){
                string id=known,ip=knownIp,model=knownModel;int tcp=knownPort;
                if(id==null)throw new InvalidDataException("Önce VNA’ya bağlan.");
                using(var link=new LiveCableScpi(ip,tcp,token)){
                    var reply=link.Ask("*IDN?",token);
                    if(KeysightCalibration.Identify(reply)!=model||!string.Equals(id,reply,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Cihaz değişti. Kimliği yeniden doğrula.");
                    link.Check(token,"Cihazda bekleyen SCPI hatası");
                    execute(link,KeysightCalibration.Modern(model));
                }
            }
            void SetChecked(LiveCableScpi link,string command,CancellationToken token){
                link.Set(command,token);
                if(link.Ask("*OPC?",token,120000).Trim()!="1")throw new InvalidDataException("Komutun tamamlandığı doğrulanamadı: "+command);
                link.Check(token,command);
            }
            start=Add(calButtons,"Kalibrasyonu başlat",async(s,e)=>await Work(async token=>{
                var t=Read();int n=KeysightCalibration.Validate(t);
                if(KeysightCalibration.Modern(knownModel)&&t.Method==2){
                    KeysightCalibration.Quote(t.Kit);KeysightCalibration.Quote(t.Connector1);KeysightCalibration.Quote(t.Connector2);
                }
                Confirm(knownModel+" · Kanal 1 · "+n+" nokta · "+t.Power.ToString("G",CultureInfo.InvariantCulture)+
                    " dBm. Mevcut kanal ayarları değişecek. Test edilen cihazı söktüğünü ve bağlantıların uygun olduğunu doğrula.",token);
                calValid=false;
                calNote.Text="Kalibrasyon yürütülüyor…";
                await Task.Run(()=>Remote(token,(link,modern)=>{
                    string Ask(string query){var v=link.Ask(query,token);link.Check(token,query);return v;}
                    void Set(string command)=>SetChecked(link,command,token);
                    KeysightCalibration.Configure(t,modern,Ask,Set);
                    KeysightCalibration.Complete(t,modern,Ask,Set,prompt=>Confirm(prompt,token));
                }),token);
                token.ThrowIfCancellationRequested();
                if(!closing){calValid=true;calNote.Success("Cihaz kanal 1 kalibrasyonunu ve düzeltmeyi doğruladı.");}
            },calNote));
            start.Tag="primary";
            stop=Add(calButtons,"Beklemeyi iptal et",(s,e)=>{active?.Cancel();Controls();});

            var file=RfBox("Kalibrasyon-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture));
            Field(archive,"Analizördeki dosya adı (uzantısız)",file);
            archive.Children.Add(Note("Modern VNA’larda .csa (durum + kalibrasyon); E5071C/E5072A’da cihazın State & Cal .sta biçimi. Dosya PC’ye değil analizörün D: alanına kaydedilir. Çağırma cihaz durumunu değiştirir."));
            var storeActions=Buttons();archive.Children.Add(storeActions);
            var storeNote=new InlineNotice();archive.Children.Add(storeNote);
            async Task Exchange(bool save){
                await Work(async token=>{
                    bool modern=KeysightCalibration.Modern(knownModel);
                    string remote=KeysightCalibration.ArchiveName(file.Text,modern);
                    Confirm(save?"Analizörde şu dosyaya yaz: "+remote+". Aynı adlı dosya varsa üzerine yazılabilir.":
                        "Analizörde "+remote+" çağrılacak ve mevcut cihaz durumu değişecek. Test edilen cihazın bağlı olmadığını doğrula.",token);
                    if(!save)calValid=false;
                    await Task.Run(()=>Remote(token,(link,dialect)=>{
                        if(save&&!dialect)SetChecked(link,":MMEM:STOR:STYP CST",token);
                        var command=save?(dialect?":MMEM:STOR:CSAR ":":MMEM:STOR "):(dialect?":MMEM:LOAD:CSAR ":":MMEM:LOAD ");
                        SetChecked(link,command+"\""+remote+"\"",token);
                        if(!save&&link.Ask(":SENS1:CORR:STAT?",token)!="1")
                            throw new InvalidDataException("Dosya çağrıldı ancak kanal 1’de kalibrasyon düzeltmesi etkin değil.");
                    }),token);
                    if(!closing){if(!save)calValid=true;storeNote.Success((save?"Analizöre kaydedildi: ":"Analizörde çağrıldı: ")+remote);}
                },storeNote);
            }
            saveCsa=Add(storeActions,"CSA / State & Cal kaydet…",async(s,e)=>await Exchange(true));
            loadCsa=Add(storeActions,"Kalibrasyonu geri çağır…",async(s,e)=>await Exchange(false));
            Closed+=(s,e)=>active?.Cancel();
            ClearIdentity();return RfScroll(panel);
        }
    }
}
