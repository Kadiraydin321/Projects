using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PCManager {
    sealed class PrnConvertDialog : Window {
        static readonly char[] Delimiters={'\t',';',',',' '};
        static readonly string[] Units={"Hz","kHz","MHz","GHz"};
        static readonly string[] Roles={"Frekans","S11","S21","S12","S22","S11 fazı","S21 fazı","S12 fazı","S22 fazı"};
        readonly Button browse=new Button{Content="PRN dosyası aç…",Margin=new Thickness(0,0,6,4)},
            scan=new Button{Content="Sütunları yeniden oku",Margin=new Thickness(6,0,0,4)},
            save=new Button{Content="S2P olarak kaydet…",Tag="primary",IsDefault=true,Margin=new Thickness(0,0,6,4)};
        readonly TextBlock sourceName=new TextBlock{Text="Dosya seçilmedi.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,9)};
        readonly InlineNotice status=new InlineNotice();
        readonly ComboBox delimiter=new ComboBox{MinWidth=125},unit=new ComboBox{MinWidth=110};
        readonly TextBox skip=new TextBox{Text="0",MaxLength=6,MinWidth=54};
        readonly ComboBox[] columns=new ComboBox[9];
        readonly StackPanel format=new StackPanel(), mappings=new StackPanel();
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly bool plotMode;
        string path;
        internal PrnTouchstone.Plot PlotResult {get;private set;}
        internal string InputName=>Path.GetFileName(path);
        internal string OutputPath {get;private set;}
        int headerSkip;
        bool inspected,busy,closed,updating;
        internal PrnConvertDialog(Window owner):this(owner,false,null){}
        internal PrnConvertDialog(Window owner,bool plotMode,string input){
            if(owner==null)throw new ArgumentNullException(nameof(owner));
            this.plotMode=plotMode;
            Owner=owner;Title=plotMode?"PC Manager · PRN grafiği":"PC Manager · PRN → S2P";Icon=owner.Icon;
            if(plotMode)save.Content="Grafiği çiz";
            Width=656;MinWidth=465;MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-40);
            SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;
            ShowInTaskbar=false;Background=owner.Background;Foreground=owner.Foreground;
            Resources.MergedDictionaries.Add(owner.Resources);

            var shell=new DockPanel{Margin=new Thickness(18,13,18,12)};
            var footer=new StackPanel{Margin=new Thickness(0,9,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);shell.Children.Add(footer);
            footer.Children.Add(status);
            var commands=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            footer.Children.Add(commands);commands.Children.Add(save);
            var exit=new Button{Content="Kapat",IsCancel=true,Margin=new Thickness(0,0,0,4)};
            exit.Click+=(s,e)=>Close();commands.Children.Add(exit);
            var body=new StackPanel();
            shell.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            Content=shell;
            body.Children.Add(new TextBlock{Text=plotMode?"PRN dosyasını çiz":"PRN dosyasını S2P’ye dönüştür",FontSize=22,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
            body.Children.Add(Note(plotMode?"Frekans ve en az bir ölçülmüş dB sütunu seç. Tanınan sütunlar işaretlenir; diğerlerini boş bırakabilirsin.":"Frekans ve dört ölçülmüş genlik (dB) gerekir. Bir genlik eksikse dosya oluşturulmaz."));
            var openBar=new WrapPanel();openBar.Children.Add(browse);body.Children.Add(openBar);
            body.Children.Add(sourceName);
            body.Children.Add(format);
            var options=new WrapPanel();
            delimiter.ItemsSource=new[]{"Sekme","Noktalı virgül","Virgül","Boşluk"};
            delimiter.SelectedIndex=0;unit.ItemsSource=Units;
            options.Children.Add(Labeled("Sütun ayırıcı",delimiter,128));
            options.Children.Add(Labeled("Tablodan önce atlanacak satır",skip,197));
            scan.VerticalAlignment=VerticalAlignment.Bottom;options.Children.Add(scan);
            format.Children.Add(options);
            format.Children.Add(Note("Dosyanın başında ek açıklama varsa atlanacak satır sayısını değiştirip sütunları yeniden oku."));
            body.Children.Add(mappings);
            var fields=new UniformGrid{Columns=2,Margin=new Thickness(0,5,0,5)};
            mappings.Children.Add(fields);
            unit.SelectedIndex=-1;fields.Children.Add(Labeled("Frekans birimi",unit,0));
            for(int i=0;i<5;i++){
                columns[i]=new ComboBox();
                fields.Children.Add(Labeled(i==0?Roles[i]+" sütunu":Roles[i]+" (dB) sütunu",columns[i],0));
            }
            var phases=new Expander{Header="Faz sütunları (isteğe bağlı)",Margin=new Thickness(0,4,0,5)};
            var phaseBody=new StackPanel{Margin=new Thickness(0,3,0,4)};
            phaseBody.Children.Add(Note(plotMode?"Ölçülen faz sütunu yoksa faz grafiği gösterilmez.":"Faz sütunu yoksa 0° yazılır. Bir faz sütunu seçilirse her satırda derece cinsinden geçerli değer gerekir."));
            var phaseGrid=new UniformGrid{Columns=2};phaseBody.Children.Add(phaseGrid);
            for(int i=5;i<9;i++){
                columns[i]=new ComboBox();
                phaseGrid.Children.Add(Labeled(Roles[i]+" (°) sütunu",columns[i],0));
            }
            phases.Content=phaseBody;mappings.Children.Add(phases);
            if(!plotMode)mappings.Children.Add(Note("Çıktı: Touchstone 1.x, MHz, dB ve derece; referans empedans 50 Ω."));
            browse.Click+=async(s,e)=>await ChooseInputAsync();
            scan.Click+=async(s,e)=>await InspectCurrentAsync(false);
            save.Click+=async(s,e)=>{
                if(plotMode){if(await PlotAsync()&&!closed)Close();}
                else await ChooseOutputAsync();
            };
            delimiter.SelectionChanged+=(s,e)=>FormatChanged();skip.TextChanged+=(s,e)=>FormatChanged();
            Closed+=(s,e)=>{closed=true;lifetime.Cancel();lifetime.Dispose();};
            Loaded+=async(s,e)=>{browse.Focus();if(input!=null)await LoadAsync(input);};
            UpdateControls();
        }
        static TextBlock Note(string text){
            var note=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,8)};
            note.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            return note;
        }
        static FrameworkElement Labeled(string label,Control input,double width){
            var box=new StackPanel{Margin=new Thickness(0,0,9,4)};
            if(width>0)box.Width=width;
            var caption=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,3)};
            box.Children.Add(caption);box.Children.Add(input);
            AutomationProperties.SetName(input,label);return box;
        }
        void UpdateControls(){
            if(closed)return;
            browse.IsEnabled=!busy;
            format.IsEnabled=!busy&&path!=null;
            mappings.IsEnabled=!busy&&inspected;
            format.Visibility=path==null?Visibility.Collapsed:Visibility.Visible;
            mappings.Visibility=inspected?Visibility.Visible:Visibility.Collapsed;
            save.IsEnabled=!busy&&inspected;
        }
        void SetBusy(bool value){busy=value;UpdateControls();}
        void FormatChanged(){
            if(updating||busy||path==null)return;
            inspected=false;
            status.Text="Sütunları yeniden oku.";
            UpdateControls();
        }

        async Task ChooseInputAsync(){
            var dialog=new Microsoft.Win32.OpenFileDialog{Title="PRN ölçüm dosyasını seç",
                Filter="PRN ölçüm dosyası (*.prn)|*.prn",CheckFileExists=true};
            try{if(dialog.ShowDialog(this)!=true)return;}
            catch(SystemException){status.Error("Dosya seçme penceresi açılamadı.");return;}
            await LoadAsync(dialog.FileName);
        }
        internal Task<bool> LoadAsync(string file){
            if(busy||closed||string.IsNullOrWhiteSpace(file))return Task.FromResult(false);
            path=file;sourceName.Text=Path.GetFileName(file);inspected=false;
            updating=true;
            try{skip.Text="0";}finally{updating=false;}
            UpdateControls();
            return InspectCurrentAsync(true);
        }
        async Task<bool> InspectCurrentAsync(bool auto){
            if(busy||closed||path==null)return false;
            if(!int.TryParse(skip.Text,NumberStyles.None,CultureInfo.InvariantCulture,out var skipped)||skipped>PrnTouchstone.MaxRows){
                status.Error("Atlanacak satır sayısı 0 ile 100.000 arasında olmalı.");return false;
            }
            inspected=false;SetBusy(true);status.Text="Sütunlar okunuyor…";
            var file=path;var token=lifetime.Token;int selected=Math.Max(0,delimiter.SelectedIndex);
            try{
                var parsed=await Task.Run(()=>auto?Detect(file,skipped,token):
                    Tuple.Create(selected,PrnTouchstone.Inspect(file,Delimiters[selected],skipped,token)),token);
                if(closed)return false;
                updating=true;
                try{
                    delimiter.SelectedIndex=parsed.Item1;
                    var match=parsed.Item2;
                    headerSkip=match.SkipLines;
                    unit.SelectedIndex=Array.IndexOf(Units,match.FrequencyUnit);
                    var options=match.Names.Select((name,i)=>(i+1).ToString(CultureInfo.InvariantCulture)+" · "+
                        (name.Length==0?"(boş başlık)":name.Length>100?name.Substring(0,100)+"…":name)).ToArray();
                    if(options.Length>0&&match.Names.Last().Length==0){
                        // Native analyzer CSV can finish every line with a trailing comma.
                        options=options.Take(options.Length-1).ToArray();
                    }
                    for(int i=0;i<columns.Length;i++){
                        columns[i].ItemsSource=new[]{plotMode?(i==0?"Seç…":"Çizme"):i<5?"Seç…":"Yok (0°)"}.Concat(options).ToArray();
                        columns[i].SelectedIndex=match.Columns[i]<options.Length?match.Columns[i]+1:0;
                    }
                    inspected=true;
                    if(!plotMode&&options.Length<5)status.Error("Veri bozuk: Bu tabloda frekans ve dört ölçülmüş genlik sütunu bulunmuyor. Dört S parametresini içeren bir PRN seç.");
                    else status.Text="Frekans birimini ve sütun eşleştirmesini kontrol et.";
                    return true;
                }finally{updating=false;}
            }catch(OperationCanceledException){return false;}
            catch(InvalidDataException ex){if(!closed)status.Error("Veri bozuk: "+ex.Message);return false;}
            catch(DecoderFallbackException){if(!closed)status.Error("Veri bozuk: PRN metin dosyası UTF-8 veya BOM’lu Unicode olarak okunamadı.");return false;}
            catch(SystemException){if(!closed)status.Error("PRN dosyası açılamadı. Dosya yolunu ve okuma iznini kontrol et.");return false;}
            finally{SetBusy(false);}
        }
        static Tuple<int,PrnTouchstone.Header> Detect(string file,int skipped,CancellationToken ct){
            PrnTouchstone.Header best=null;int bestIndex=0,bestScore=int.MinValue;Exception unreadable=null;
            for(int i=0;i<Delimiters.Length;i++){
                PrnTouchstone.Header candidate;
                try{candidate=PrnTouchstone.Inspect(file,Delimiters[i],skipped,ct);}
                catch(InvalidDataException ex){unreadable=ex;continue;}
                int known=candidate.Columns.Count(c=>c>=0);
                // Known roles dominate; a headerless file needs explicit mapping.
                int score=known*1000+Math.Min(candidate.Names.Length,20);
                if(score>bestScore){best=candidate;bestIndex=i;bestScore=score;}
            }
            if(best==null)throw unreadable??new InvalidDataException("PRN tablosu tanınamadı.");
            return Tuple.Create(bestIndex,best);
        }
        async Task<IReadOnlyList<PrnTouchstone.Row>> ReadCurrentAsync(CancellationToken token){
            if(!inspected)return null;
            var mapping=columns.Select(c=>c.SelectedIndex-1).ToArray();
            var missing=Roles.Take(5).Where((role,i)=>mapping[i]<0).ToArray();
            if(missing.Length>0){
                status.Error("Veri bozuk: Şu zorunlu ölçüm sütunları eksik veya seçilmedi: "+string.Join(", ",missing)+".");
                return null;
            }
            if(unit.SelectedIndex<0){status.Error("Frekans birimini seç (Hz, kHz, MHz veya GHz).");return null;}
            var input=path;var fUnit=(string)unit.SelectedItem;int header=headerSkip;
            char sep=Delimiters[delimiter.SelectedIndex];
            status.Text="Ölçüm değerleri kontrol ediliyor…";
            return await Task.Run(()=>PrnTouchstone.Read(input,mapping,fUnit,sep,header,token),token);
        }
        internal async Task<bool> PlotAsync(){
            if(busy||closed||!inspected||!plotMode)return false;
            if(unit.SelectedIndex<0){status.Error("Frekans birimini seç (Hz, kHz, MHz veya GHz).");return false;}
            SetBusy(true);
            try{
                var token=lifetime.Token;var mapping=columns.Select(c=>c.SelectedIndex-1).ToArray();
                string file=path,frequencyUnit=(string)unit.SelectedItem;
                char sep=Delimiters[delimiter.SelectedIndex];int header=headerSkip;
                status.Text="Ölçüm değerleri okunuyor…";
                var result=await Task.Run(()=>PrnTouchstone.ReadPlot(file,mapping,frequencyUnit,sep,header,token),token);
                if(closed)return false;
                PlotResult=result;return true;
            }catch(OperationCanceledException){return false;}
            catch(SystemException ex){if(!closed)ShowFailure(ex);return false;}
            finally{SetBusy(false);}
        }
        async Task ChooseOutputAsync(){
            if(busy||closed||!inspected)return;
            SetBusy(true);
            var token=lifetime.Token;
            try{
                var rows=await ReadCurrentAsync(token);
                if(rows==null||closed)return;
                var dialog=new Microsoft.Win32.SaveFileDialog{Title="Touchstone S2P dosyasını kaydet",
                    Filter="Touchstone iki port (*.s2p)|*.s2p",DefaultExt=".s2p",AddExtension=true,OverwritePrompt=true,
                    FileName=Path.GetFileNameWithoutExtension(path)+".s2p"};
                if(dialog.ShowDialog(this)!=true){status.Text="Kontrol tamamlandı. Dosya kaydedilmedi.";return;}
                await WriteAsync(dialog.FileName,File.Exists(dialog.FileName),rows,token);
            }catch(OperationCanceledException){}
            catch(SystemException ex){if(!closed)ShowFailure(ex);}
            finally{SetBusy(false);}
        }
        // Same validation and writer as the production button, with a supplied
        // approved destination. Used by the native smoke harness, not a UI shortcut.
        internal async Task<bool> SaveAsync(string destination,bool overwrite){
            if(busy||closed||!inspected)return false;
            SetBusy(true);
            var token=lifetime.Token;
            try{
                var rows=await ReadCurrentAsync(token);
                if(rows==null||closed)return false;
                await WriteAsync(destination,overwrite,rows,token);
                return !closed;
            }catch(OperationCanceledException){return false;}
            catch(SystemException ex){if(!closed)ShowFailure(ex);return false;}
            finally{SetBusy(false);}
        }
        async Task WriteAsync(string destination,bool overwrite,IReadOnlyList<PrnTouchstone.Row> rows,CancellationToken token){
            status.Text="S2P dosyası kaydediliyor…";
            await Task.Run(()=>PrnTouchstone.Write(destination,rows,overwrite,token),token);
            OutputPath=destination;
            if(!closed)status.Success(rows.Count.ToString("N0",CultureInfo.GetCultureInfo("tr-TR"))+
                " ölçüm noktası kaydedildi: "+Path.GetFileName(destination));
        }
        void ShowFailure(SystemException ex){
            if(ex is DecoderFallbackException)status.Error("Veri bozuk: PRN metni okunamadı.");
            else if(ex is InvalidDataException||ex is ArgumentException)status.Error("Veri bozuk: "+ex.Message);
            else status.Error(plotMode?"PRN çizilemedi. Dosyanın yolunu ve okuma iznini kontrol et.":"Dönüştürme tamamlanamadı. Dosya yolunu ve klasör yazma iznini kontrol et.");
        }
    }
}
