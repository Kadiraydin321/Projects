using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PCManager {
    public sealed class FolderRow {
        public string PathText {get;set;}
        public string RelativeA {get;set;}
        public string RelativeB {get;set;}
        public string KindCodeA {get;set;}
        public string KindCodeB {get;set;}
        public string TypeText {get;set;}
        public string Status {get;set;}
        public string Detail {get;set;}
        public string DateA {get;set;}
        public string DateB {get;set;}
    }
    public sealed class DiffRow {
        public string Flag {get;set;}
        public string LineA {get;set;}
        public string LineB {get;set;}
        public string TextA {get;set;}
        public string TextB {get;set;}
    }
    public sealed class HexRow {
        public string Offset {get;set;}
        public string BytesA {get;set;}
        public string BytesB {get;set;}
        public string Marks {get;set;}
    }

    sealed partial class Screen {
        readonly TabControl cmpTabs=new TabControl();
        readonly TabControl viewTabs=new TabControl();
        readonly TextBox folderA=new TextBox(), folderB=new TextBox(), filterPath=new TextBox();
        readonly TextBox fileA=new TextBox(),fileB=new TextBox(),filterFile=new TextBox(),hexOffset=new TextBox {Text="0x0",MinWidth=95};
        readonly CheckBox hexOnlyDiff=new CheckBox {Content="Yalnız farklı hex satırları",Margin=new Thickness(8,5,0,0)};
        readonly ComboBox folderFilter=new ComboBox {MinWidth=151};
        readonly TextBlock foldersMsg=Note("Karşılaştırma dosya ve klasörleri değiştirmez.");
        readonly TextBlock filesMsg=Note("İki dosya seç. İçerik, tarihlerden bağımsız karşılaştırılır.");
        readonly TextBlock hexMsg=Note("");
        readonly DataGrid folderGrid=Table(new string[0]);
        readonly DataGrid textGrid=Table(new string[0]);
        readonly DataGrid hexGrid=Table(new string[0]);
        List<FolderRow> folderRows=new List<FolderRow>();
        List<DiffRow> diffRows=new List<DiffRow>();
        List<HexRow> hexRows=new List<HexRow>();
        string resultRootA,resultRootB, resultFileA,resultFileB;
        Button compareFolders,openPair,compareFiles,readHex,cancelFolders,cancelFiles;
        CancellationTokenSource compareCancel;

        static string LocalDate(string value){
            long n;
            if (!long.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out n))return "—";
            try{return new DateTime(checked(n+621355968000000000L),DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fffffff",CultureInfo.InvariantCulture).TrimEnd('0').TrimEnd('.');}
            catch(ArgumentOutOfRangeException){return "—";}catch(OverflowException){return "—";}
        }
        static string KindLabel(string value){
            switch(value){case "file":return "Dosya";case "dir":return "Klasör";case "link":return "Bağlantı";
                case "other":return "Diğer";case "?":return "Okunamadı";default:return "—";}
        }
        static string StatusLabel(string value){
            switch(value){case "newer-a":return "A daha yeni";case "newer-b":return "B daha yeni";
                case "same":return "Tarihler eşit";case "only-a":return "Yalnız A";case "only-b":return "Yalnız B";
                case "type":return "Tür farklı";case "link":return "Bağlantı atlandı";
                case "collision":return "Çakışan ad";default:return "Karşılaştırılamadı";}
        }
        static Color NewGreen=>Color.FromRgb(20,105,59);
        static Color OldRed=>Color.FromRgb(167,43,49);
        static DataGridTextColumn CompareColumn(string title,string path,double weight,Style style=null){
            return new DataGridTextColumn {Header=title,Binding=new Binding(path),Width=new DataGridLength(weight,DataGridLengthUnitType.Star),ElementStyle=style};
        }
        static Style CellStyle(string property,string green,string red,bool mono=false){
            var style=new Style(typeof(TextBlock));
            if(mono){
                style.Setters.Add(new Setter(TextBlock.FontFamilyProperty,new FontFamily("Consolas")));
                style.Setters.Add(new Setter(TextBlock.FontSizeProperty,12.0));
            }
            style.Setters.Add(new Setter(TextBlock.MarginProperty,new Thickness(4,2,4,2)));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding("Text"){RelativeSource=new RelativeSource(RelativeSourceMode.Self)}));
            foreach(var choice in new[]{Tuple.Create(green,NewGreen),Tuple.Create(red,OldRed)}){
                if(choice.Item1==null)continue;
                var trigger=new DataTrigger{Binding=new Binding(property),Value=choice.Item1};
                trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty,new SolidColorBrush(choice.Item2)));
                trigger.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));
                style.Triggers.Add(trigger);
            }
            return style;
        }
        void PickPath(DockPanel parent,string label,TextBox box,bool directories,string buttonText="Seç…"){
            var line=new DockPanel {Margin=new Thickness(0,0,0,7)};
            var title=new TextBlock {Text=label,Width=directories?84:146,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(title,Dock.Left);line.Children.Add(title);
            var choose=new Button {Content=buttonText,MinWidth=directories?64:112,Margin=new Thickness(7,0,0,0),Padding=new Thickness(4,3,4,3)};
            DockPanel.SetDock(choose,Dock.Right);line.Children.Add(choose);
            box.MinHeight=30;box.VerticalContentAlignment=VerticalAlignment.Center;line.Children.Add(box);
            System.Windows.Automation.AutomationProperties.SetName(box,label+" yolu");
            System.Windows.Automation.AutomationProperties.SetName(choose,label+" seç");
            box.AllowDrop=true;
            box.PreviewDragOver+=(sender,e)=>{
                e.Effects=CanDropPath(e.Data,directories,out _)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            };
            box.PreviewDrop+=(sender,e)=>{
                if(CanDropPath(e.Data,directories,out var value)){box.Text=value;e.Effects=DragDropEffects.Copy;}
                else e.Effects=DragDropEffects.None;
                e.Handled=true;
            };
            choose.Click+=(sender,e)=>{
                if(compareCancel!=null)return;
                if(directories){
                    using (var dialog=new System.Windows.Forms.FolderBrowserDialog { Description=label,ShowNewFolderButton=false }){
                        if(Directory.Exists(box.Text))dialog.SelectedPath=box.Text;
                        if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK)box.Text=dialog.SelectedPath;
                    }
                } else {
                    var dialog=new Microsoft.Win32.OpenFileDialog { Title=label,CheckFileExists=true,Filter="Tüm dosyalar|*.*|İkili dosyalar (*.bin)|*.bin" };
                    if(dialog.ShowDialog(this)==true){box.Text=dialog.FileName;box.CaretIndex=box.Text.Length;}
                }
            };
            DockPanel.SetDock(line,Dock.Top);parent.Children.Add(line);
        }
        bool CanDropPath(IDataObject data,bool directories,out string value){
            value=null;
            if(compareCancel!=null || !data.GetDataPresent(DataFormats.FileDrop))return false;
            var drop=data.GetData(DataFormats.FileDrop) as string[];
            if(drop==null||drop.Length!=1)return false;
            if(!(directories?Directory.Exists(drop[0]):File.Exists(drop[0])))return false;
            value=drop[0];return true;
        }
        static void HintRow(DockPanel parent,string text){
            var legend=Note(text);DockPanel.SetDock(legend,Dock.Top);parent.Children.Add(legend);
        }
        static void SearchBar(DockPanel parent,string label,TextBox box,ComboBox filter=null){
            var bar=new DockPanel {Margin=new Thickness(0,5,0,5)};
            var caption=new TextBlock{Text=label,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(caption,Dock.Left);bar.Children.Add(caption);
            if(filter!=null){filter.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(filter,Dock.Right);bar.Children.Add(filter);}
            box.MinHeight=26;box.VerticalContentAlignment=VerticalAlignment.Center;bar.Children.Add(box);
            DockPanel.SetDock(bar,Dock.Top);parent.Children.Add(bar);
        }
        UIElement BuildComparison(){
            cmpTabs.Margin=new Thickness(8);
            cmpTabs.Items.Add(new TabItem{Header="Klasörler",Content=BuildFolderCompare()});
            cmpTabs.Items.Add(new TabItem{Header="Dosyalar / Hex",Content=BuildFileCompare()});
            return cmpTabs;
        }
        UIElement BuildFolderCompare(){
            var panel=new DockPanel{Margin=new Thickness(12)};
            PickPath(panel,"Klasör A",folderA,true);PickPath(panel,"Klasör B",folderB,true);
            var bp=Buttons();DockPanel.SetDock(bp,Dock.Top);panel.Children.Add(bp);
            compareFolders=Add(bp,"Klasörleri karşılaştır",async (s,e)=>await CompareFolders());
            cancelFolders=Add(bp,"İptal",(s,e)=>compareCancel?.Cancel());
            openPair=Add(bp,"Seçili dosyaları aç",async(s,e)=>await OpenPair());
            foreach(var choice in new[]{"Tümü","Farklı olanlar","A daha yeni","B daha yeni","Yalnız A","Yalnız B","Tarihler eşit","Tür farkı / okunamadı"})folderFilter.Items.Add(choice);
            folderFilter.SelectedIndex=0;
            SearchBar(panel,"Yolda ara",filterPath,folderFilter);
            HintRow(panel,"Son değişiklik: yeni yeşil, eski kırmızı. Tarihi eşit dosyaların içeriğini «Seçili dosyaları aç» ile denetle.");
            DockPanel.SetDock(foldersMsg,Dock.Top);panel.Children.Add(foldersMsg);
            var neutral=CellStyle(null,null,null);
            folderGrid.Columns.Add(CompareColumn("Göreli yol","PathText",2.0,neutral));
            folderGrid.Columns.Add(CompareColumn("Tür","TypeText",0.78,neutral));
            folderGrid.Columns.Add(CompareColumn("A · Değişiklik","DateA",1.5,CellStyle("Status","newer-a","newer-b")));
            folderGrid.Columns.Add(CompareColumn("B · Değişiklik","DateB",1.5,CellStyle("Status","newer-b","newer-a")));
            folderGrid.Columns.Add(CompareColumn("Durum","Detail",1.05,neutral));
            folderGrid.SelectionChanged+=(s,e)=>CompareButtons();
            folderGrid.MouseDoubleClick+=async(s,e)=>await OpenPair();
            filterPath.TextChanged+=(s,e)=>FilterFolder();
            folderFilter.SelectionChanged+=(s,e)=>FilterFolder();
            panel.Children.Add(folderGrid);
            return panel;
        }
        UIElement BuildFileCompare(){
            var panel=new DockPanel{Margin=new Thickness(12)};
            var guide=new StackPanel{Margin=new Thickness(0,0,0,12)};
            guide.Children.Add(new TextBlock{Text="İki dosyayı seç",FontWeight=FontWeights.SemiBold,FontSize=16});
            guide.Children.Add(new TextBlock{
                Text="A’ya referans dosyayı, B’ye karşılaştıracağın dosyayı koy. Dosyaları kutulara sürükleyebilir veya seçim düğmelerini kullanabilirsin.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)});
            DockPanel.SetDock(guide,Dock.Top);panel.Children.Add(guide);
            PickPath(panel,"A · Referans dosya",fileA,false,"A dosyasını seç…");
            PickPath(panel,"B · Karşı dosya",fileB,false,"B dosyasını seç…");
            var bp=Buttons();DockPanel.SetDock(bp,Dock.Top);panel.Children.Add(bp);
            compareFiles=Add(bp,"İçeriği karşılaştır",async(s,e)=>await CompareFiles());
            cancelFiles=Add(bp,"İptal",(s,e)=>compareCancel?.Cancel());
            SearchBar(panel,"Satır / adres / hex ara",filterFile);
            DockPanel.SetDock(filesMsg,Dock.Top);panel.Children.Add(filesMsg);
            var aStyle=CellStyle("Flag",null,"-");
            var bStyle=CellStyle("Flag","+",null);
            textGrid.Columns.Add(CompareColumn("A satır","LineA",0.44,aStyle));
            textGrid.Columns.Add(CompareColumn("A · Silinen","TextA",2.2,aStyle));
            textGrid.Columns.Add(CompareColumn("B satır","LineB",0.44,bStyle));
            textGrid.Columns.Add(CompareColumn("B · Eklenen","TextB",2.2,bStyle));
            var hexPanel=new DockPanel {Margin=new Thickness(5)};
            var hexBar=Buttons();DockPanel.SetDock(hexBar,Dock.Top);hexPanel.Children.Add(hexBar);
            hexBar.Children.Add(new TextBlock{Text="Hex adresi",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)});
            hexOffset.Margin=new Thickness(0,0,6,6);hexBar.Children.Add(hexOffset);
            readHex=Add(hexBar,"Adrese git",async(s,e)=>await LoadHex());
            hexBar.Children.Add(hexOnlyDiff);
            DockPanel.SetDock(hexMsg,Dock.Top);hexPanel.Children.Add(hexMsg);
            var mono=CellStyle(null,null,null,true);
            hexGrid.Columns.Add(CompareColumn("Adres","Offset",0.87,mono));
            hexGrid.Columns.Add(CompareColumn("A · Hex","BytesA",1.95,mono));
            hexGrid.Columns.Add(CompareColumn("B · Hex","BytesB",1.95,mono));
            hexGrid.Columns.Add(CompareColumn("Fark (^ = farklı)","Marks",1.13,mono));
            // Keep all bytes reachable when the desktop window is made narrow.
            foreach(var col in hexGrid.Columns){col.MinWidth=col.Header.ToString().Contains("Hex")?300:108;}
            hexPanel.Children.Add(hexGrid);
            viewTabs.Items.Add(new TabItem {Header="Metin farkı",Content=textGrid});
            viewTabs.Items.Add(new TabItem {Header="Hex",Content=hexPanel});
            panel.Children.Add(viewTabs);
            filterFile.TextChanged+=(s,e)=>FilterFile();
            hexOnlyDiff.Checked+=(s,e)=>FilterFile();hexOnlyDiff.Unchecked+=(s,e)=>FilterFile();
            fileA.TextChanged+=(s,e)=>InvalidateFile();fileB.TextChanged+=(s,e)=>InvalidateFile();
            CompareButtons();return panel;
        }
        static string CleanPath(string path)=>path.Trim().Trim('"');
        static bool ContainsText(string hay,string needle)=>string.IsNullOrEmpty(needle)||(!string.IsNullOrEmpty(hay)&&hay.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0);
        void FilterFolder(){
            string q=filterPath.Text.Trim();int idx=folderFilter.SelectedIndex;
            folderGrid.ItemsSource=folderRows.Where(r=>ContainsText(r.PathText,q)&&MatchFolder(r.Status,idx)).ToList();
        }
        static bool MatchFolder(string code,int idx){
            switch(idx){case 1:return code!="same";case 2:return code=="newer-a";case 3:return code=="newer-b";
                case 4:return code=="only-a";case 5:return code=="only-b";case 6:return code=="same";
                case 7:return code=="type"||code=="unreadable"||code=="collision"||code=="link";default:return true;}
        }
        static string HexNeedle(string text){
            string clean=text.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?text.Substring(2):text;
            clean=clean.Replace(" ","");
            return clean.Length>0&&clean.All(Uri.IsHexDigit)?clean:null;
        }
        void FilterFile(){
            string q=filterFile.Text.Trim();string hex=HexNeedle(q);
            textGrid.ItemsSource=diffRows.Where(r=>ContainsText(r.TextA,q)||ContainsText(r.TextB,q)||ContainsText(r.LineA,q)||ContainsText(r.LineB,q)).ToList();
            hexGrid.ItemsSource=hexRows.Where(r=>(hexOnlyDiff.IsChecked!=true||r.Marks.IndexOf('^')>=0)&&
                (ContainsText(r.Offset,q)||ContainsText(r.BytesA,q)||ContainsText(r.BytesB,q)||
                hex!=null&&(ContainsText(r.Offset,hex)||ContainsText(r.BytesA.Replace(" ",""),hex)||ContainsText(r.BytesB.Replace(" ",""),hex)))).ToList();
        }
        void InvalidateFile(){
            if(compareCancel!=null)return;
            resultFileA=resultFileB=null;
            diffRows.Clear();hexRows.Clear();FilterFile();
            filesMsg.Text="İki dosya seç. İçerik, tarihlerden bağımsız karşılaştırılır.";hexMsg.Text="";
            CompareButtons();
        }
        void CompareButtons(){
            if(compareFiles==null)return;
            bool idle=compareCancel==null;
            compareFolders.IsEnabled=compareFiles.IsEnabled=idle;
            cancelFolders.IsEnabled=cancelFiles.IsEnabled=!idle;
            readHex.IsEnabled=idle&&resultFileA!=null;
            folderA.IsReadOnly=folderB.IsReadOnly=fileA.IsReadOnly=fileB.IsReadOnly=!idle;
            var pair=folderGrid.SelectedItem as FolderRow;
            openPair.IsEnabled=idle&&pair!=null&&pair.KindCodeA=="file"&&pair.KindCodeB=="file"&&pair.Status!="collision"&&resultRootA!=null;
        }
        async Task<string> CompareCommand(params string[] args){
            var cancel=new CancellationTokenSource();
            compareCancel=cancel;CompareButtons();
            try{
                return await Task.Run(async()=>{
                    cancel.Token.ThrowIfCancellationRequested();
                    if(!File.Exists(Backend()))throw new FileNotFoundException("pc-manager-backend.exe bulunamadı.");
                    var si=new ProcessStartInfo(Backend(),string.Join(" ",args.Select(Quote))) {UseShellExecute=false,CreateNoWindow=true,
                        RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
                    using(var p=Process.Start(si)){
                        var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
                        using(cancel.Token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}})){
                            p.WaitForExit();
                            cancel.Token.ThrowIfCancellationRequested();
                            if(p.ExitCode!=0)throw new InvalidOperationException((await error).Trim());
                            return await output;
                        }
                    }
                },cancel.Token);
            }finally{compareCancel=null;cancel.Dispose();CompareButtons();}
        }
        async Task CompareFolders(){
            if(compareCancel!=null)return;
            string left=CleanPath(folderA.Text),right=CleanPath(folderB.Text);
            if(left.Length==0||right.Length==0){foldersMsg.Text="İki klasör seç.";return;}
            folderRows.Clear();resultRootA=resultRootB=null;FilterFolder();
            foldersMsg.Text="Alt klasörler taranıyor…";
            try{
                left=Path.GetFullPath(left);right=Path.GetFullPath(right);
                string raw=await CompareCommand("folders-compare",left,right);
                var data=Lines(raw).Select(l=>l.Split('\t')).ToList();
                var meta=data.FirstOrDefault(f=>f.Length==5 && f[0]=="#");
                folderRows=data.Where(f=>f.Length==8).Select(f=>new FolderRow{
                    PathText=f[0],KindCodeA=f[1],KindCodeB=f[2],TypeText=f[1]==f[2]?KindLabel(f[1]):
                        f[1]==""?KindLabel(f[2]):f[2]==""?KindLabel(f[1]):KindLabel(f[1])+" / "+KindLabel(f[2]),
                    DateA=LocalDate(f[3]),DateB=LocalDate(f[4]),Status=f[5],Detail=StatusLabel(f[5]),RelativeA=f[6],RelativeB=f[7]}).ToList();
                resultRootA=left;resultRootB=right;FilterFolder();
                int pairs=folderRows.Count(r=>r.KindCodeA!=""&&r.KindCodeB!="");
                foldersMsg.Text=folderRows.Count+" öğe · "+pairs+" eşleşen yol";
                if(meta!=null&&(meta[1]!="0"||meta[2]!="0"||meta[3]!="0"||meta[4]!="0"))
                    foldersMsg.Text+=" · Okuma hatası: A "+meta[1]+", B "+meta[2]+" · Atlanan bağlantı: A "+meta[3]+", B "+meta[4];
            }catch(OperationCanceledException){foldersMsg.Text="Klasör karşılaştırması iptal edildi.";}
            catch(Exception e){foldersMsg.Text=e.Message;}
            finally{CompareButtons();}
        }
        async Task OpenPair(){
            if(!openPair.IsEnabled)return;
            var row=folderGrid.SelectedItem as FolderRow;
            if(row==null)return;
            fileA.Text=Path.Combine(resultRootA,row.RelativeA);fileB.Text=Path.Combine(resultRootB,row.RelativeB);
            cmpTabs.SelectedIndex=1;await CompareFiles();
        }
        async Task CompareFiles(){
            if(compareCancel!=null)return;
            string left=CleanPath(fileA.Text),right=CleanPath(fileB.Text);
            if(left.Length==0||right.Length==0){filesMsg.Text="İki dosya seç.";return;}
            InvalidateFile();filesMsg.Text="Baytlar karşılaştırılıyor…";
            try{
                left=Path.GetFullPath(left);right=Path.GetFullPath(right);
                string raw=await CompareCommand("file-compare",left,right);
                var data=Lines(raw).Select(l=>l.Split(new[]{'\t'},7)).ToList();
                var m=data.FirstOrDefault(f=>f.Length==7&&f[0]=="#");
                if(m==null)throw new InvalidDataException("Karşılaştırma çıktısı okunamadı.");
                var msg=data.FirstOrDefault(f=>f.Length==2&&f[0]=="!");
                var h=data.Where(f=>f.Length==5&&f[0]=="H").ToList();
                hexRows=ReadHexRows(h);
                var text=data.Where(f=>f.Length==5&&f[0]=="T");
                diffRows=text.Select(f=>new DiffRow{Flag=f[1],LineA=f[2],LineB=f[3],TextA=f[1]=="-"?f[4]:"",TextB=f[1]=="+"?f[4]:""}).ToList();
                resultFileA=left;resultFileB=right;
                string summary=m[3]=="0"?"Baytlar aynı.":m[3]+" farklı bayt konumu · İlk fark: 0x"+m[4].TrimStart('0');
                if(m[3]!="0"&&m[4].TrimStart('0').Length==0)summary+="0";
                filesMsg.Text=summary+"\nA: "+m[1]+" B · "+LocalDate(m[5])+"     |     B: "+m[2]+" B · "+LocalDate(m[6])
                    +(msg==null?"":"\n"+msg[1]);
                hexMsg.Text=hexRows.Count>0?"İlk "+hexRows.Count+" farklı 16 baytlık satır · ^ farklı, -- eksik.":"İçeriği okumak için bir hex adrese git.";
                if(m[4].Length>0)hexOffset.Text="0x"+(m[4].TrimStart('0').Length==0?"0":m[4].TrimStart('0'));
                bool bin=left.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)||right.EndsWith(".bin",StringComparison.OrdinalIgnoreCase);
                viewTabs.SelectedIndex=bin||diffRows.Count==0?1:0;
                FilterFile();
                if(bin&&hexRows.Count==0&&(m[1]!="0"||m[2]!="0")){hexOffset.Text="0x0";await LoadHex();}
            }catch(OperationCanceledException){filesMsg.Text="Dosya karşılaştırması iptal edildi.";}
            catch(Exception e){filesMsg.Text=e.Message;}
            finally{CompareButtons();}
        }
        static List<HexRow> ReadHexRows(IEnumerable<string[]> input){
            return input.Select(f=>new HexRow{Offset="0x"+f[1],BytesA=f[2],BytesB=f[3],Marks=f[4]}).ToList();
        }
        async Task LoadHex(){
            if(compareCancel!=null||resultFileA==null)return;
            try{
                var raw=await CompareCommand("file-hex",resultFileA,resultFileB,hexOffset.Text);
                hexRows=ReadHexRows(Lines(raw).Select(l=>l.Split('\t')).Where(f=>f.Length==5&&f[0]=="H"));
                FilterFile();
                hexMsg.Text="Seçili konumdan itibaren en fazla 256 bayt · ^ farklı, -- eksik.";
            }catch(OperationCanceledException){hexMsg.Text="Hex okuma iptal edildi.";}
            catch(Exception e){hexMsg.Text=e.Message;}
        }
    }
}
