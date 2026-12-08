using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        readonly TabControl cmpTabs=new TabControl();
        readonly TabControl viewTabs=new TabControl();
        readonly TextBox folderA=new TextBox(), folderB=new TextBox(), filterPath=new TextBox();
        readonly TextBox fileA=new TextBox(),fileB=new TextBox(),filterFile=new TextBox(),hexOffset=new TextBox {Text="0x0",MinWidth=95};
        readonly CheckBox textOnlyDiff=new CheckBox {Content="Yalnız farklı metin satırları",Margin=new Thickness(0,3,0,6)};
        readonly CheckBox hexOnlyDiff=new CheckBox {Content="Yalnız farklı hex satırları",Margin=new Thickness(8,5,0,0)};
        readonly ComboBox folderFilter=new ComboBox {MinWidth=151};
        readonly InlineNotice foldersMsg=new InlineNotice(), filesMsg=new InlineNotice(), hexMsg=new InlineNotice(),
            folderPairNotice=new InlineNotice(), fileABFeedback=new InlineNotice(), fileBBFeedback=new InlineNotice(),
            folderABFeedback=new InlineNotice(), folderBBFeedback=new InlineNotice(), pairDropNotice=new InlineNotice(),
            beyondFallbackNotice=new InlineNotice(),hexAddressNotice=new InlineNotice(),hexBeyondNotice=new InlineNotice();
        InlineNotice PathNotice(TextBox box)=>box==folderA?folderABFeedback:box==folderB?folderBBFeedback:
            box==fileA?fileABFeedback:fileBBFeedback;
        readonly DataGrid folderGrid=Table(new string[0]);
        readonly DataGrid textGrid=Table(new string[0]);
        readonly DataGrid hexGrid=Table(new string[0]);
        readonly InlineNotice textStatus=new InlineNotice(),hexSelectionStatus=new InlineNotice(),hexNavigationNotice=new InlineNotice();
        Button textBack,textForward,hexBack,hexForward,hexFirst,hexLast,clearCompareFilters,hexBeyond,hexCopy;
        readonly InlineNotice hexCopyNotice=new InlineNotice();
        long hexCursor=-1;
        bool selectingHex,refreshingFilters,hexBeyondBusy,hexFallbackTried;
        List<FolderRow> folderRows=new List<FolderRow>();
        List<DiffRow> diffRows=new List<DiffRow>();
        List<HexRow> hexRows=new List<HexRow>();
        string resultRootA,resultRootB, resultFileA,resultFileB;
        Button compareFolders,openPair,compareFiles,readHex,previousHex,nextHex,cancelFolders,cancelFiles;
        Expander fileInputs;
        ComparisonEngine.FileResult compareFileResult;
        long pageStart, pageBytes;
        const int HexPageRows=512;
        const int HexPageBytes=HexPageRows*16;
        CancellationTokenSource compareCancel;
        readonly CancellationTokenSource beyondLifetime=new CancellationTokenSource();
        Task<BeyondCompare.Candidate> broadBeyondSearch;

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
        static DataGridTextColumn CompareColumn(string title,string path,double weight,Style style=null){
            return new DataGridTextColumn {Header=title,Binding=new Binding(path),Width=new DataGridLength(weight,DataGridLengthUnitType.Star),ElementStyle=style};
        }
        static Style CellStyle(string property,string green,string red,bool mono=false,bool changes=false){
            var style=new Style(typeof(TextBlock));
            if(mono){
                style.Setters.Add(new Setter(TextBlock.FontFamilyProperty,new FontFamily("Consolas")));
                style.Setters.Add(new Setter(TextBlock.FontSizeProperty,12.0));
            }
            style.Setters.Add(new Setter(TextBlock.MarginProperty,new Thickness(4,2,4,2)));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding("Text"){RelativeSource=new RelativeSource(RelativeSourceMode.Self)}));
            foreach(var choice in new[]{Tuple.Create(green,"CompareNew"),Tuple.Create(red,"CompareOld"),
                Tuple.Create(changes?"~":null,green!=null?"CompareNew":"CompareOld")}){
                if(choice.Item1==null)continue;
                var trigger=new DataTrigger{Binding=new Binding(property),Value=choice.Item1};
                trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension(choice.Item2)));
                trigger.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));
                style.Triggers.Add(trigger);
            }
            return style;
        }
        void PickPath(DockPanel parent,string label,TextBox box,bool directories,string buttonText="Seç…"){
            var line=new DockPanel {Margin=new Thickness(0,0,0,4)};
            var fieldNotice=PathNotice(box);
            fieldNotice.ClearOnEdit(box);
            box.TextChanged+=(s,e)=>pairDropNotice.Text="";
            var title=new TextBlock {Text=label,Width=directories?84:146,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(title,Dock.Left);line.Children.Add(title);
            var choose=new Button {Content=buttonText,MinWidth=directories?64:112,Margin=new Thickness(7,0,0,0),Padding=new Thickness(4,3,4,3)};
            DockPanel.SetDock(choose,Dock.Right);line.Children.Add(choose);
            box.MinHeight=30;box.VerticalContentAlignment=VerticalAlignment.Center;line.Children.Add(box);
            System.Windows.Automation.AutomationProperties.SetName(box,label+" yolu");
            System.Windows.Automation.AutomationProperties.SetName(choose,label+" seç");
            box.AllowDrop=true;
            box.PreviewDragOver+=(sender,e)=>{
                var paths=ExplorerDrop(e.Data);
                e.Effects=CanInspectDrop(paths,1,2)?DragDropEffects.Copy:DragDropEffects.None;
                e.Handled=true;
            };
            box.PreviewDrop+=async(sender,e)=>{
                var paths=ExplorerDrop(e.Data);
                bool valid=CanInspectDrop(paths,1,2);
                e.Effects=valid?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
                if(valid)await ApplyExplorerDrop(paths,box,directories);
            };
            choose.Click+=(sender,e)=>{
                if(compareCancel!=null)return;
                try{
                    if(directories){
                        string path=ComparisonFolderPicker.Pick(this,label+" seç",box.Text);
                        if(path!=null){box.Text=path;box.CaretIndex=path.Length;}
                    }else{
                        var dialog=new Microsoft.Win32.OpenFileDialog{Title=label,CheckFileExists=true,Filter="Tüm dosyalar|*.*|İkili dosyalar (*.bin)|*.bin"};
                        if(dialog.ShowDialog(this)==true){box.Text=dialog.FileName;box.CaretIndex=box.Text.Length;}
                    }
                }catch(Exception ex){fieldNotice.Error("Seçici açılamadı. Yolu kutuya yapıştırabilirsin. "+ex.Message);}
            };
            DockPanel.SetDock(line,Dock.Top);parent.Children.Add(line);
            DockPanel.SetDock(fieldNotice,Dock.Top);parent.Children.Add(fieldNotice);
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
            Closed+=(s,e)=>beyondLifetime.Cancel();
            cmpTabs.Margin=new Thickness(12,10,12,10);
            cmpTabs.Items.Add(new TabItem{Header="Klasör karşılaştır",Content=BuildFolderCompare()});
            cmpTabs.Items.Add(new TabItem{Header="Dosya / Hex karşılaştır",Content=BuildFileCompare()});
            return cmpTabs;
        }
        UIElement BuildFolderCompare(){
            var panel=new DockPanel{Margin=new Thickness(12)};
            HintRow(panel,"Tek klasörü A veya B alanına bırak. İkisini birlikte bırakırsan ilk klasör A, ikincisi B olur. Seçicide Ctrl+L ile yerel veya ağ yolunu yapıştırabilirsin.");
            PickPath(panel,"Klasör A",folderA,true);PickPath(panel,"Klasör B",folderB,true);
            var bp=Buttons();DockPanel.SetDock(bp,Dock.Top);panel.Children.Add(bp);
            compareFolders=Add(bp,"Klasörleri karşılaştır",async (s,e)=>await CompareFolders());
            cancelFolders=Add(bp,"İptal",(s,e)=>compareCancel?.Cancel());
            openPair=Add(bp,"Dosya karşılaştır",async(s,e)=>await OpenPair());
            DockPanel.SetDock(foldersMsg,Dock.Top);panel.Children.Add(foldersMsg);
            DockPanel.SetDock(folderPairNotice,Dock.Top);panel.Children.Add(folderPairNotice);
            foreach(var choice in new[]{"Tümü","Farklı olanlar","A daha yeni","B daha yeni","Yalnız A","Yalnız B","Tarihler eşit","Tür farkı / okunamadı"})folderFilter.Items.Add(choice);
            folderFilter.SelectedIndex=0;
            SearchBar(panel,"Yolda ara",filterPath,folderFilter);
            HintRow(panel,"Son değişiklik: yeni yeşil, eski kırmızı. Bir dosya çifti seçip «Dosya karşılaştır»a bas. Beyond Compare 4/3 bulunamazsa dahili karşılaştırma açılır.");
            var neutral=CellStyle(null,null,null);
            folderGrid.Columns.Add(CompareColumn("Göreli yol","PathText",2.0,neutral));
            folderGrid.Columns.Add(CompareColumn("Tür","TypeText",0.78,neutral));
            var dateA=CompareColumn("A · Değişiklik","DateA",1.5,CellStyle("Status","newer-a","newer-b"));dateA.SortMemberPath="StampA";folderGrid.Columns.Add(dateA);
            var dateB=CompareColumn("B · Değişiklik","DateB",1.5,CellStyle("Status","newer-b","newer-a"));dateB.SortMemberPath="StampB";folderGrid.Columns.Add(dateB);
            folderGrid.Columns.Add(CompareColumn("Durum","Detail",1.05,neutral));
            folderGrid.SelectionChanged+=(s,e)=>{folderPairNotice.Text="";CompareButtons();};
            folderGrid.MouseDoubleClick+=async(s,e)=>await OpenPair();
            filterPath.TextChanged+=(s,e)=>FilterFolder();
            folderFilter.SelectionChanged+=(s,e)=>FilterFolder();
            panel.Children.Add(folderGrid);
            return panel;
        }
        UIElement BuildFileCompare(){
            var panel=new DockPanel{Margin=new Thickness(12)};
            var form=new DockPanel{LastChildFill=false};
            var formScroll=new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=310};
            fileInputs=new Expander{Header="Karşılaştırılacak dosyalar",Content=formScroll,IsExpanded=true};
            DockPanel.SetDock(fileInputs,Dock.Top);panel.Children.Add(fileInputs);
            // Keep the results independently scrollable even on small windows.
            panel.SizeChanged+=(s,e)=>formScroll.MaxHeight=Math.Max(54,panel.ActualHeight*0.48);
            var guide=new StackPanel{Margin=new Thickness(0,0,0,12)};
            guide.Children.Add(new TextBlock{Text="İki dosyayı seç",FontWeight=FontWeights.SemiBold,FontSize=16});
            guide.Children.Add(new TextBlock{
                Text="A referans, B karşı dosya. Dosyaları tek tek seç veya ikisini birlikte sürükle.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)});
            DockPanel.SetDock(guide,Dock.Top);form.Children.Add(guide);
            var sharedDrop=BuildPairDrop();DockPanel.SetDock(sharedDrop,Dock.Top);form.Children.Add(sharedDrop);
            DockPanel.SetDock(pairDropNotice,Dock.Top);form.Children.Add(pairDropNotice);
            PickPath(form,"A · Referans dosya",fileA,false,"A dosyasını seç…");
            PickPath(form,"B · Karşı dosya",fileB,false,"B dosyasını seç…");
            var bp=Buttons();DockPanel.SetDock(bp,Dock.Top);form.Children.Add(bp);
            compareFiles=Add(bp,"İçeriği karşılaştır",async(s,e)=>await CompareFiles());
            cancelFiles=Add(bp,"İptal",(s,e)=>compareCancel?.Cancel());
            DockPanel.SetDock(filesMsg,Dock.Top);panel.Children.Add(filesMsg);
            DockPanel.SetDock(beyondFallbackNotice,Dock.Top);panel.Children.Add(beyondFallbackNotice);
            var metadata=new Expander{Header="Dosya bilgileri",Content=BuildFileMetadata(),IsExpanded=false,
                Margin=new Thickness(0,1,0,5)};
            DockPanel.SetDock(metadata,Dock.Top);form.Children.Add(metadata);
            var aStyle=CellStyle("Flag",null,"-",changes:true);
            var bStyle=CellStyle("Flag","+",null,changes:true);
            textGrid.Columns.Add(CompareColumn("A satır","LineA",0.44,aStyle));
            textGrid.Columns.Add(CompareColumn("A · Metin","TextA",2.2,aStyle));
            textGrid.Columns.Add(CompareColumn("B satır","LineB",0.44,bStyle));
            textGrid.Columns.Add(CompareColumn("B · Metin","TextB",2.2,bStyle));
            var bar=new DockPanel{Margin=new Thickness(0,3,0,4)};
            clearCompareFilters=new Button{Content="Filtreleri temizle",Margin=new Thickness(8,0,0,0)};
            DockPanel.SetDock(clearCompareFilters,Dock.Right);bar.Children.Add(clearCompareFilters);
            clearCompareFilters.Click+=(s,e)=>ClearCompareFilters();
            filterFile.ToolTip="Metin, satır numarası, hex adresi, baytlar veya ASCII";
            SearchBar(bar,"Sonuçlarda ara",filterFile);
            DockPanel.SetDock(bar,Dock.Top);panel.Children.Add(bar);
            var hexPanel=new DockPanel {Margin=new Thickness(5)};
            var hexBar=Buttons();hexBar.Margin=new Thickness(0,3,0,0);DockPanel.SetDock(hexBar,Dock.Top);hexPanel.Children.Add(hexBar);
            hexBar.Children.Add(new TextBlock{Text="Hex adresi",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)});
            hexOffset.Margin=new Thickness(0,0,6,6);hexBar.Children.Add(hexOffset);
            readHex=Add(hexBar,"Adrese git",async(s,e)=>await LoadHex());
            previousHex=Add(hexBar,"Önceki sayfa",async(s,e)=>await LoadHex(Math.Max(0,pageStart-HexPageBytes)));
            nextHex=Add(hexBar,"Sonraki sayfa",async(s,e)=>await LoadHex(pageStart+HexPageBytes));
            hexOffset.KeyDown+=async(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter&&readHex.IsEnabled){e.Handled=true;await LoadHex();}};
            var hexNav=Buttons();hexNav.Margin=new Thickness(0);DockPanel.SetDock(hexNav,Dock.Top);hexPanel.Children.Add(hexNav);
            hexFirst=Add(hexNav,"İlk farka git",async(s,e)=>{var result=compareFileResult;if(result!=null&&result.First>=0)await RevealHex(result.First);});
            hexBack=Add(hexNav,"Önceki fark",async(s,e)=>await MoveHexDifference(false));
            hexForward=Add(hexNav,"Sonraki fark",async(s,e)=>await MoveHexDifference(true));
            hexLast=Add(hexNav,"Son farka git",async(s,e)=>{var result=compareFileResult;if(result!=null&&result.Last>=0)await RevealHex(result.Last);});
            hexNav.Children.Add(hexOnlyDiff);
            hexBeyond=Add(hexBar,"Beyond Compare’da aç",async(s,e)=>await OpenHexBeyond());
            hexBeyond.ToolTip="Bu iki dosyayı Beyond Compare 3/4’ün salt okunur Hex Compare görünümünde aç.";
            DockPanel.SetDock(hexBeyondNotice,Dock.Top);hexPanel.Children.Add(hexBeyondNotice);
            DockPanel.SetDock(hexNavigationNotice,Dock.Top);hexPanel.Children.Add(hexNavigationNotice);
            DockPanel.SetDock(hexAddressNotice,Dock.Top);hexPanel.Children.Add(hexAddressNotice);
            hexAddressNotice.ClearOnEdit(hexOffset);
            DockPanel.SetDock(hexMsg,Dock.Top);hexPanel.Children.Add(hexMsg);
            var detailTools=Buttons();detailTools.Margin=new Thickness(0);
            hexSelectionStatus.Margin=new Thickness(0,4,12,4);
            hexSelectionStatus.VerticalAlignment=VerticalAlignment.Center;
            detailTools.Children.Add(hexSelectionStatus);
            hexCopy=Add(detailTools,"Bayt bilgilerini kopyala",(s,e)=>CopyHexSelection());
            hexCopy.Margin=new Thickness(0,0,8,0);
            detailTools.Children.Add(hexCopyNotice);
            var detailCard=new Border {Padding=new Thickness(8,4,8,4),CornerRadius=new CornerRadius(8),
                BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,6),Child=detailTools};
            detailCard.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            detailCard.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            DockPanel.SetDock(detailCard,Dock.Top);hexPanel.Children.Add(detailCard);
            var mono=CellStyle(null,null,null,true);
            hexGrid.Columns.Add(CompareColumn("Adres","Offset",0.85,mono));
            hexGrid.Columns.Add(new HexByteColumn("A · Hex / ASCII",true,SelectHexByte));
            hexGrid.Columns.Add(new HexByteColumn("B · Hex / ASCII",false,SelectHexByte));
            hexGrid.Columns.Add(CompareColumn("Fark", "DifferentCount",0.42,HexDifferenceCountStyle()));
            hexGrid.Columns[0].MinWidth=94;hexGrid.Columns[3].MinWidth=53;
            hexGrid.RowHeight=36;
            hexGrid.SelectionUnit=DataGridSelectionUnit.FullRow;
            hexGrid.SelectionChanged+=(s,e)=>{
                var row=hexGrid.SelectedItem as HexRow;
                if(!selectingHex&&row!=null){
                    int mark=row.Marks.IndexOf('^');
                    hexCursor=row.Address+(mark<0?0:mark);
                    hexNavigationNotice.Text="";
                    hexOffset.Text=HexAddress(hexCursor);
                }
                ShowHexSelection(row);
            };
            hexPanel.Children.Add(hexGrid);
            var textPanel=new DockPanel{Margin=new Thickness(5)};
            var textNav=Buttons();DockPanel.SetDock(textNav,Dock.Top);textPanel.Children.Add(textNav);
            textBack=Add(textNav,"Önceki satır farkı",(s,e)=>MoveTextDifference(false));
            textForward=Add(textNav,"Sonraki satır farkı",(s,e)=>MoveTextDifference(true));
            textOnlyDiff.Margin=new Thickness(8,5,0,0);textNav.Children.Add(textOnlyDiff);
            DockPanel.SetDock(textStatus,Dock.Top);textPanel.Children.Add(textStatus);
            textGrid.SelectionUnit=DataGridSelectionUnit.FullRow;
            textGrid.Columns.Add(CompareColumn("Durum","Flag",0.42,CellStyle("Flag","+","-",changes:true)));
            textPanel.Children.Add(textGrid);
            System.Windows.Automation.AutomationProperties.SetName(cmpTabs,"Karşılaştırma türü");
            System.Windows.Automation.AutomationProperties.SetName(viewTabs,"Dosya karşılaştırma sonucu");
            System.Windows.Automation.AutomationProperties.SetName(filterFile,"Dosya karşılaştırma araması");
            System.Windows.Automation.AutomationProperties.SetName(hexOffset,"Hex adresi");
            System.Windows.Automation.AutomationProperties.SetName(textGrid,"Metin karşılaştırma tablosu");
            System.Windows.Automation.AutomationProperties.SetName(hexGrid,"Hex karşılaştırma tablosu");
            System.Windows.Automation.AutomationProperties.SetName(clearCompareFilters,"Karşılaştırma filtrelerini temizle");
            foreach(var tool in new[]{hexFirst,hexBack,hexForward,hexLast,previousHex,nextHex,textBack,textForward,readHex})
                System.Windows.Automation.AutomationProperties.SetName(tool,(string)tool.Content);
            viewTabs.Items.Add(new TabItem {Header="Metin",Content=textPanel});
            viewTabs.Items.Add(new TabItem {Header="Hex",Content=hexPanel});
            viewTabs.SelectedIndex=0;
            panel.Children.Add(viewTabs);
            filterFile.TextChanged+=(s,e)=>FilterFile();
            hexOnlyDiff.Checked+=(s,e)=>FilterFile();hexOnlyDiff.Unchecked+=(s,e)=>FilterFile();
            textOnlyDiff.Checked+=(s,e)=>FilterFile();textOnlyDiff.Unchecked+=(s,e)=>FilterFile();
            fileA.TextChanged+=async(s,e)=>{if(!updatingDroppedPair)InvalidateFile();await RefreshFileMetadata(fileA,fileMetaA);};
            fileB.TextChanged+=async(s,e)=>{if(!updatingDroppedPair)InvalidateFile();await RefreshFileMetadata(fileB,fileMetaB);};
            CompareButtons();return panel;
        }
        static Style HexDifferenceCountStyle(){
            var style=CellStyle(null,null,null);
            var changed=new DataTrigger{Binding=new Binding("HasDifferences"),Value=true};
            changed.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("CompareOld")));
            changed.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));
            style.Triggers.Add(changed);
            return style;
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
        void ClearCompareFilters(){
            refreshingFilters=true;
            try{filterFile.Clear();hexOnlyDiff.IsChecked=textOnlyDiff.IsChecked=false;}
            finally{refreshingFilters=false;}
            FilterFile();
        }
        void FilterFile(){
            if(refreshingFilters)return;
            string q=filterFile.Text.Trim();string hex=HexNeedle(q);
            var priorText=textGrid.SelectedItem as DiffRow;
            var priorHex=hexGrid.SelectedItem as HexRow;
            textGrid.ItemsSource=q.Length==0&&textOnlyDiff.IsChecked!=true?diffRows:diffRows.Where(r=>
                (textOnlyDiff.IsChecked!=true||r.Flag!="=")&&(ContainsText(r.TextA,q)||ContainsText(r.TextB,q)||ContainsText(r.LineA,q)||ContainsText(r.LineB,q))).ToList();
            selectingHex=true;
            try{
                hexGrid.ItemsSource=q.Length==0&&hexOnlyDiff.IsChecked!=true?hexRows:hexRows.Where(r=>
                    (hexOnlyDiff.IsChecked!=true||r.DifferentCount!=0)&&
                    (ContainsText(r.Offset,q)||ContainsText(r.BytesA,q)||ContainsText(r.BytesB,q)||
                    ContainsText(r.AsciiA,q)||ContainsText(r.AsciiB,q)||
                    hex!=null&&(ContainsText(r.Offset,hex)||ContainsText(r.BytesA.Replace(" ",""),hex)||ContainsText(r.BytesB.Replace(" ",""),hex)))).ToList();
                if(priorHex!=null&&hexGrid.Items.Contains(priorHex))hexGrid.SelectedItem=priorHex;
            }finally{selectingHex=false;}
            if(priorText!=null&&textGrid.Items.Contains(priorText))textGrid.SelectedItem=priorText;
            if(compareFileResult!=null&&compareFileResult.TextAvailable){
                textStatus.Text=textGrid.Items.Count+" / "+diffRows.Count+" satır · = aynı · ~ değişti · − silindi · + eklendi"+
                    (compareFileResult.TextAlignmentApproximate?" · Bu bölümde satır hizalaması yaklaşık.":"");
            }else textStatus.Text=compareFileResult==null?"":"Bu dosya çifti için metin görünümü yok.";
            var chosen=hexGrid.SelectedItem as HexRow;
            ShowHexSelection(chosen);
            UpdateHexPageStatus();
            CompareButtons();
        }
        void MoveTextDifference(bool forward){
            int index=textGrid.SelectedIndex;
            if(!forward&&index<0)index=textGrid.Items.Count;
            for(int i=index+(forward?1:-1);i>=0&&i<textGrid.Items.Count;i+=forward?1:-1){
                if(textGrid.Items[i] is DiffRow row&&row.Flag!="="){
                    textGrid.SelectedItem=row;textGrid.ScrollIntoView(row);
                    textStatus.Text=textGrid.Items.Count+" / "+diffRows.Count+" satır · A: "+(string.IsNullOrEmpty(row.LineA)?"—":row.LineA)+
                        " · B: "+(string.IsNullOrEmpty(row.LineB)?"—":row.LineB);
                    return;
                }
            }
            textStatus.Text=forward?"Bu yönde başka görünür satır farkı yok.":"Bu yönde önceki görünür satır farkı yok.";
        }
        void SelectHexByte(HexRow row,int index){
            if(compareCancel!=null||row==null||index<0||index>=row.Marks.Length||!hexGrid.Items.Contains(row))return;
            selectingHex=true;
            try{
                hexCursor=row.Address+index;
                hexGrid.SelectedItem=row;hexGrid.Focus();
                hexOffset.Text=HexAddress(hexCursor);
                ShowHexSelection(row);
                hexNavigationNotice.Text="";
            }finally{selectingHex=false;}
        }
        static string DescribeByte(string bytes,string ascii,int index){
            if(index>=ascii.Length)return "Eksik";
            string hex=bytes.Substring(index*3,2);
            byte value=byte.Parse(hex,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture);
            return value>=32&&value<=126?hex+" (‘"+(value==32?"boşluk":ascii[index].ToString())+"’)":hex+" (yazdırılamaz)";
        }
        string HexSelectionDetails(HexRow row){
            if(row==null||hexCursor<row.Address||hexCursor-row.Address>=row.Marks.Length)return null;
            int i=(int)(hexCursor-row.Address);
            return HexAddress(hexCursor)+" · A: "+DescribeByte(row.BytesA,row.AsciiA,i)+" → B: "+DescribeByte(row.BytesB,row.AsciiB,i)+
                " · "+(row.Marks[i]=='^'?"Farklı":"Aynı");
        }
        void ShowHexSelection(HexRow row){
            string details=HexSelectionDetails(row);
            if(hexCopy!=null)hexCopy.IsEnabled=details!=null&&compareCancel==null;
            hexCopyNotice.Text="";
            hexSelectionStatus.Text=details??"A ve B değerlerini görmek için bir bayta tıkla.";
        }
        void CopyHexSelection(){
            var details=HexSelectionDetails(hexGrid.SelectedItem as HexRow);
            if(details==null||compareCancel!=null)return;
            try{Clipboard.SetText(details);hexCopyNotice.Success("Kopyalandı.");}
            catch(System.Runtime.InteropServices.ExternalException){hexCopyNotice.Warn("Pano meşgul; tekrar dene.");}
        }
        static string HexAddress(long offset)=>"0x"+offset.ToString("X",CultureInfo.InvariantCulture);
        void UpdateHexPageStatus(){
            if(compareFileResult==null){hexMsg.Text="";return;}
            if(pageBytes==0){hexMsg.Text="İki dosya da boş.";return;}
            if(hexRows.Count==0)return;
            long end=pageStart+Math.Min(pageBytes-pageStart,HexPageBytes)-1;
            hexMsg.Text="Sayfa "+(pageStart/HexPageBytes+1)+" / "+((pageBytes-1)/HexPageBytes+1)+" · "+
                HexAddress(pageStart)+"–"+HexAddress(end)+" · "+hexGrid.Items.Count+" / "+hexRows.Count+
                " satır · Kırmızı: fark · --: eksik. Arama bu sayfayla sınırlı.";
        }
        async Task MoveHexDifference(bool forward){
            if(compareCancel!=null||compareFileResult==null||compareFileResult.Differences==0)return;
            long from=hexCursor>=0?hexCursor:forward?pageStart-1:pageStart;
            var a=resultFileA;var b=resultFileB;var expected=compareFileResult;
            hexNavigationNotice.Text="Bayt farkı aranıyor…";
            try{
                long found=await RunComparison(t=>ComparisonEngine.SeekHexDifference(a,b,from,forward,t,expected));
                if(closing||compareFileResult!=expected)return;
                if(found<0)hexNavigationNotice.Text=forward?"Bu yönde başka bayt farkı yok.":"Bu yönde önceki bayt farkı yok.";
                else await RevealHex(found);
            }catch(OperationCanceledException){hexNavigationNotice.Text="Fark araması iptal edildi.";}
            catch(Exception e){
                hexNavigationNotice.Error("Fark bulunamadı: "+e.Message);
                if(CanTryHexBeyond(e))await TryHexFallback(a,b);
            }
            finally{CompareButtons();}
        }
        async Task RevealHex(long offset){
            if(offset<0||offset>=pageBytes||compareCancel!=null)return;
            hexNavigationNotice.Text="";
            bool cleared=filterFile.Text.Length!=0;
            if(cleared)filterFile.Clear();
            long start=offset-(offset%HexPageBytes);
            if(start!=pageStart||hexRows.Count==0)await LoadHex(start);
            if(closing)return;
            long rowStart=offset-(offset%16);
            var row=hexRows.FirstOrDefault(r=>r.Address==rowStart);
            // A manually requested unchanged row must remain reachable.
            if(row!=null&&hexOnlyDiff.IsChecked==true&&row.DifferentCount==0){
                hexOnlyDiff.IsChecked=false;cleared=true;
            }
            if(row==null||!hexGrid.Items.Contains(row))return;
            selectingHex=true;
            try{hexCursor=offset;hexOffset.Text=HexAddress(offset);hexGrid.SelectedItem=row;hexGrid.ScrollIntoView(row);ShowHexSelection(row);}
            finally{selectingHex=false;}
            if(cleared)hexNavigationNotice.Text="Adres gösterilsin diye arama veya fark filtresi temizlendi.";
        }
        void InvalidateFile(){
            if(compareCancel!=null)return;
            resultFileA=resultFileB=null;compareFileResult=null;pageStart=pageBytes=0;hexCursor=-1;
            hexNavigationNotice.Text=hexAddressNotice.Text=hexBeyondNotice.Text="";hexFallbackTried=false;
            if(fileInputs!=null){
                fileInputs.Header="Karşılaştırılacak dosyalar";
                fileInputs.IsExpanded=true;
            }
            diffRows.Clear();hexRows.Clear();FilterFile();
            filesMsg.Text=hexMsg.Text=beyondFallbackNotice.Text="";
            CompareButtons();
        }
        void CompareButtons(){
            if(compareFiles==null)return;
            bool idle=compareCancel==null;
            compareFolders.IsEnabled=compareFiles.IsEnabled=idle;
            cancelFolders.IsEnabled=cancelFiles.IsEnabled=!idle;
            readHex.IsEnabled=idle&&resultFileA!=null&&pageBytes>0;
            previousHex.IsEnabled=readHex.IsEnabled&&pageStart>0;
            nextHex.IsEnabled=readHex.IsEnabled&&pageStart<pageBytes-HexPageBytes;
            if(hexFirst!=null)hexFirst.IsEnabled=hexBack.IsEnabled=hexForward.IsEnabled=hexLast.IsEnabled=readHex.IsEnabled&&compareFileResult.Differences>0;
            if(hexCopy!=null)hexCopy.IsEnabled=idle&&HexSelectionDetails(hexGrid.SelectedItem as HexRow)!=null;
            if(textBack!=null)textBack.IsEnabled=textForward.IsEnabled=idle&&compareFileResult!=null&&compareFileResult.TextAvailable&&compareFileResult.Differences>0;
            if(hexBeyond!=null)hexBeyond.IsEnabled=idle&&!hexBeyondBusy&&!string.IsNullOrWhiteSpace(fileA.Text)&&!string.IsNullOrWhiteSpace(fileB.Text);
            if(clearCompareFilters!=null)clearCompareFilters.IsEnabled=filterFile.Text.Length!=0||textOnlyDiff.IsChecked==true||hexOnlyDiff.IsChecked==true;
            folderA.IsReadOnly=folderB.IsReadOnly=fileA.IsReadOnly=fileB.IsReadOnly=!idle;
            var pair=folderGrid.SelectedItem as FolderRow;
            openPair.IsEnabled=idle&&pair!=null&&pair.KindCodeA=="file"&&pair.KindCodeB=="file"&&pair.Status!="collision"&&resultRootA!=null;
        }
        async Task<T> RunComparison<T>(Func<CancellationToken,T> action){
            var cancel=new CancellationTokenSource();
            compareCancel=cancel;CompareButtons();
            try{
                return await Task.Run(()=>action(cancel.Token),cancel.Token);
            }finally{compareCancel=null;cancel.Dispose();CompareButtons();}
        }
        void StartBroadBeyondSearch(){
            if(broadBeyondSearch!=null||closing)return;
            var token=beyondLifetime.Token;
            broadBeyondSearch=Task.Run(()=>BeyondCompare.Find(token,full:true),token);
            _=broadBeyondSearch.ContinueWith(t=>{var observed=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
        }
        async Task<BeyondCompare.Candidate> FindBeyond(){
            var cancel=new CancellationTokenSource();
            compareCancel=cancel;CompareButtons();
            var token=cancel.Token;
            try{
                var operation=Task.Run(()=>BeyondCompare.Find(token),token);
                if(await Task.WhenAny(operation,Task.Delay(3500,token))==operation){
                    var discovered=await operation;
                    if(discovered!=null)return discovered;
                    if(broadBeyondSearch!=null&&broadBeyondSearch.Status==TaskStatus.RanToCompletion){
                        var broad=broadBeyondSearch.Result;
                        if(broad!=null&&BeyondCompare.StillValid(broad))return broad;
                    }
                    StartBroadBeyondSearch();return null;
                }
                bool canceled=token.IsCancellationRequested;
                cancel.Cancel();
                _=operation.ContinueWith(faulted=>{var ignore=faulted.Exception;},TaskContinuationOptions.OnlyOnFaulted);
                if(canceled)token.ThrowIfCancellationRequested();
                StartBroadBeyondSearch();return null;
            }finally{compareCancel=null;cancel.Dispose();CompareButtons();}
        }
        bool PrepareComparePath(TextBox field,bool directory,out string path){
            var notice=PathNotice(field);notice.Text="";
            string input=CleanPath(field.Text);
            path=null;
            if(input.Length==0){
                notice.FieldError(field,directory?"Bir klasör seç veya yolunu yapıştır.":"Bir dosya seç veya yolunu yapıştır.");
                return false;
            }
            try{path=Path.GetFullPath(input);return true;}
            catch(Exception ex) when(ex is ArgumentException||ex is NotSupportedException||ex is PathTooLongException){
                notice.FieldError(field,directory?"Klasör yolu geçersiz.":"Dosya yolu geçersiz.");return false;
            }
        }
        async Task CompareFolders(){
            if(compareCancel!=null)return;
            if(!PrepareComparePath(folderA,true,out string left)||!PrepareComparePath(folderB,true,out string right))return;
            folderRows.Clear();resultRootA=resultRootB=null;FilterFolder();
            foldersMsg.Text="Alt klasörler taranıyor…";folderPairNotice.Text="";
            try{
                var result=await RunComparison(t=>ComparisonEngine.CompareDirectories(left,right,t));
                folderRows=result.Rows;
                foreach(var r in folderRows){
                    string a=r.KindCodeA,b=r.KindCodeB;
                    r.TypeText=a==b?KindLabel(a):a==""?KindLabel(b):b==""?KindLabel(a):KindLabel(a)+" / "+KindLabel(b);
                    r.Detail=StatusLabel(r.Status);
                }
                resultRootA=left;resultRootB=right;FilterFolder();
                int pairs=folderRows.Count(r=>r.KindCodeA!=""&&r.KindCodeB!="");
                foldersMsg.Text=folderRows.Count+" öğe · "+pairs+" eşleşen yol";
                if(result.Failures>0||result.Skipped>0)
                    foldersMsg.Warn(foldersMsg.Text+" · Okuma hatası: "+result.Failures+" · Atlanan bağlantı: "+result.Skipped);
            }catch(OperationCanceledException){foldersMsg.Text="Klasör karşılaştırması iptal edildi.";}
            catch(Exception e){foldersMsg.Error("Klasörler karşılaştırılamadı: "+e.Message);}
            finally{CompareButtons();}
        }
        async Task OpenPair(){
            if(!openPair.IsEnabled)return;
            var row=folderGrid.SelectedItem as FolderRow;
            if(row==null)return;
            string left=Path.Combine(resultRootA,row.RelativeA),right=Path.Combine(resultRootB,row.RelativeB);
            string reason="Beyond Compare 3/4 hızlı aramada bulunamadı; dahili karşılaştırma açıldı.";
            folderPairNotice.Text="Beyond Compare 3/4 aranıyor…";bool fallbackFailed=false;
            try{
                var match=await FindBeyond();
                if(closing)return;
                if(match==null&&broadBeyondSearch!=null&&!broadBeyondSearch.IsCompleted)
                    reason+=" Yerel disk araması arka planda sürüyor.";
                if(match!=null){
                    bool allowed=!match.Confirm||MessageBox.Show(this,
                        "Beyond Compare bu konumda bulundu, ancak otomatik çalıştırma için doğrulanamadı:\n"+match.Path+
                        "\n\nBu dosyaya güveniyorsan aç. Hayır dersen PC Manager karşılaştırmasına geçilir.",
                        "Beyond Compare",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
                    if(allowed){
                        BeyondCompare.Launch(match,left,right);
                        folderPairNotice.Text="Dosya çifti Beyond Compare’a gönderildi.";
                        return;
                    }
                    reason="Beyond Compare açılmadı; dahili karşılaştırma açıldı.";
                }
            }catch(OperationCanceledException){folderPairNotice.Text="Beyond Compare araması iptal edildi.";return;}
            catch(Exception ex){fallbackFailed=true;reason="Beyond Compare açılamadı; PC Manager karşılaştırması kullanıldı. "+ex.Message;}
            if(closing)return;
            fileA.Text=left;fileB.Text=right;
            cmpTabs.SelectedIndex=1;await CompareFiles();
            if(!closing){
                folderPairNotice.Text="";
                if(fallbackFailed)beyondFallbackNotice.Warn(reason);else beyondFallbackNotice.Text=reason;
            }
        }
        // Keep ordinary differences, invalid input and canceled operations in PC Manager.
        internal static bool CanTryHexBeyond(Exception error)=>
            (error is IOException&&!(error is FileNotFoundException)&&!(error is DirectoryNotFoundException)&&!(error is PathTooLongException))||
            error is UnauthorizedAccessException;
        async Task OpenHexBeyond(){
            if(compareCancel!=null||hexBeyondBusy)return;
            if(!PrepareComparePath(fileA,false,out string a)||!PrepareComparePath(fileB,false,out string b))return;
            await SendPairToHexBeyond(a,b);
        }
        async Task TryHexFallback(string a,string b){
            if(closing||hexFallbackTried||hexBeyondBusy)return;
            hexFallbackTried=true;
            viewTabs.SelectedIndex=1;
            await SendPairToHexBeyond(a,b);
        }
        async Task SendPairToHexBeyond(string a,string b){
            if(closing||compareCancel!=null||hexBeyondBusy)return;
            hexBeyondBusy=true;CompareButtons();
            try{
                hexBeyondNotice.Text="Beyond Compare 3/4 aranıyor…";
                // Do not pass directories, missing paths, or links the internal reader rejected.
                if(!await RunComparison(t=>ComparisonEngine.IsRegularFile(a)&&ComparisonEngine.IsRegularFile(b))){
                    hexBeyondNotice.Warn("Beyond Compare için iki geçerli dosya seç.");return;
                }
                var match=await FindBeyond();
                if(closing)return;
                if(match==null){
                    hexBeyondNotice.Warn(broadBeyondSearch!=null&&!broadBeyondSearch.IsCompleted?
                        "Beyond Compare 3/4 henüz bulunamadı. Disk araması sürüyor; düğmeyle tekrar deneyebilirsin.":
                        "Beyond Compare 3/4 bulunamadı.");
                    return;
                }
                if(match.Confirm&&MessageBox.Show(this,
                    "Beyond Compare bu konumda bulundu ancak otomatik çalıştırma için doğrulanamadı:\n"+match.Path+
                    "\n\nBu dosyaya güveniyorsan aç.","Beyond Compare",MessageBoxButton.YesNo,MessageBoxImage.Question,
                    MessageBoxResult.No)!=MessageBoxResult.Yes){
                    hexBeyondNotice.Text="Beyond Compare açılmadı.";return;
                }
                BeyondCompare.Launch(match,a,b,hex:true);
                hexBeyondNotice.Text="Dosyalar salt okunur Hex Compare’a gönderildi.";
            }catch(OperationCanceledException){hexBeyondNotice.Text="Beyond Compare araması iptal edildi.";}
            catch(Exception ex){hexBeyondNotice.Warn("Beyond Compare açılamadı: "+ex.Message);}
            finally{hexBeyondBusy=false;CompareButtons();}
        }
        async Task CompareFiles(){
            if(compareCancel!=null)return;
            if(!PrepareComparePath(fileA,false,out string left)||!PrepareComparePath(fileB,false,out string right))return;
            InvalidateFile();filesMsg.Text="Baytlar karşılaştırılıyor…";
            try{
                bool bin=left.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)||right.EndsWith(".bin",StringComparison.OrdinalIgnoreCase);
                var data=await RunComparison(t=>{
                    var d=ComparisonEngine.CompareFiles(left,right,t);
                    ComparisonEngine.CompareText(left,right,d,t);
                    return d;
                });
                if(closing)return;
                compareFileResult=data;
                resultFileA=left;resultFileB=right;
                pageBytes=Math.Max(data.SizeA,data.SizeB);
                diffRows=data.Text;
                string summary=data.Differences==0?"Baytlar aynı.":data.Differences+" farklı bayt · "+data.DifferenceRuns+
                    " fark bölgesi · İlk "+HexAddress(data.First)+" · Son "+HexAddress(data.Last);
                string textLimit=data.TextAvailable?"":data.TextLimitReached?
                    "\nMetin görüntüleme sınırı aşıldı. Hex tüm baytları gösterir.":
                    "\nDosya metin olarak görüntülenemedi. Bütün baytlar Hex sekmesinde.";
                filesMsg.Text=summary+"\nA: "+data.SizeA+" B · "+ComparisonEngine.FormatDate(data.StampA)+"     |     B: "+data.SizeB+
                    " B · "+ComparisonEngine.FormatDate(data.StampB)+textLimit;
                viewTabs.SelectedIndex=bin||!data.TextAvailable?1:0;
                if(viewTabs.SelectedIndex==1&&pageBytes>0){
                    fileInputs.Header=new TextBlock{Text="Dosyaları değiştir · "+Path.GetFileName(left)+" / "+Path.GetFileName(right),TextTrimming=TextTrimming.CharacterEllipsis,
                        ToolTip=Path.GetFileName(left)+" / "+Path.GetFileName(right)};
                    fileInputs.IsExpanded=false;
                }
                FilterFile();
                if(pageBytes>0)await LoadHex(0);
                else hexMsg.Text="İki dosya da boş.";
            }catch(OperationCanceledException){filesMsg.Text="Dosya karşılaştırması iptal edildi.";}
            catch(Exception e){
                filesMsg.Error("Dosyalar karşılaştırılamadı: "+e.Message);
                if(CanTryHexBeyond(e))await TryHexFallback(left,right);
            }
            finally{CompareButtons();}
        }
        Task LoadHex(){
            var offset=hexOffset.Text.Trim();
            if(offset.StartsWith("0x",StringComparison.OrdinalIgnoreCase))offset=offset.Substring(2);
            if(!long.TryParse(offset,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var start)||start<0){
                hexAddressNotice.FieldError(hexOffset,"Geçerli bir hex adresi yaz. Örnek: 0x18.");return Task.CompletedTask;
            }
            if(start>=pageBytes){hexAddressNotice.FieldError(hexOffset,"Adres dosya boyutunun dışında.");return Task.CompletedTask;}
            hexAddressNotice.Text="";return RevealHex(start);
        }
        async Task LoadHex(long start){
            if(compareCancel!=null||resultFileA==null||compareFileResult==null||start<0||start>=pageBytes)return;
            var a=resultFileA;var b=resultFileB;var expected=compareFileResult;
            try{
                hexRows=await RunComparison(t=>ComparisonEngine.HexPage(a,b,start,HexPageRows,t,expected));
                if(closing)return;
                pageStart=start;hexCursor=-1;hexOffset.Text=HexAddress(start);FilterFile();
            }catch(OperationCanceledException){hexMsg.Text="Hex okuma iptal edildi.";}
            catch(Exception e){
                hexMsg.Error("Hex sayfası okunamadı: "+e.Message);
                if(CanTryHexBeyond(e))await TryHexFallback(a,b);
            }
            finally{CompareButtons();}
        }
    }
}
