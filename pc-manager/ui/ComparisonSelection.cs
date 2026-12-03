using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        sealed class MetadataCard {
            internal readonly StackPanel Body=new StackPanel();
            internal int Version;
        }
        readonly MetadataCard fileMetaA=new MetadataCard(),fileMetaB=new MetadataCard();
        bool updatingDroppedPair;
        readonly Dictionary<TextBox,int> dropVersions=new Dictionary<TextBox,int>();
        int MarkDrop(TextBox box){
            dropVersions.TryGetValue(box,out var id);dropVersions[box]=++id;return id;
        }
        static string[] ExplorerDrop(IDataObject data){
            try{
                return data.GetDataPresent(DataFormats.FileDrop,false)?data.GetData(DataFormats.FileDrop,false) as string[]:null;
            }catch(ExternalException){return null;}
            catch(InvalidOperationException){return null;}
        }
        static bool IsDropPath(string path,bool directory){
            try{return ((File.GetAttributes(path)&FileAttributes.Directory)!=0)==directory;}
            catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException||e is System.Security.SecurityException){return false;}
        }
        bool CanInspectDrop(string[] paths,int minimum,int maximum)=>
            compareCancel==null&&paths!=null&&paths.Length>=minimum&&paths.Length<=maximum&&paths.All(p=>!string.IsNullOrWhiteSpace(p));
        async Task ApplyExplorerDrop(string[] paths,TextBox target,bool directory){
            if(!CanInspectDrop(paths,target==null?2:1,2))return;
            TextBox[] targets=paths.Length==2?(directory?new[]{folderA,folderB}:new[]{fileA,fileB}):new[]{target};
            int[] versions=targets.Select(MarkDrop).ToArray();
            string[] before=targets.Select(box=>box.Text).ToArray();
            // The Shell's CF_HDROP order is used unchanged; it is not necessarily click order.
            var valid=await Task.Run(()=>paths.Select(p=>IsDropPath(p,directory)).ToArray());
            if(closing||compareCancel!=null)return;
            for(int i=0;i<targets.Length;i++)
                if(dropVersions[targets[i]]!=versions[i]||targets[i].Text!=before[i])return;
            if(valid.Any(x=>!x)){
                for(int i=0;i<targets.Length;i++)
                    if(!valid[i])PathNotice(targets[i]).Error(directory?
                        "Bırakılan öğe erişilebilir bir klasör değil.":"Bırakılan öğe erişilebilir bir dosya değil.");
                return;
            }
            if(paths.Length==2){
                updatingDroppedPair=true;
                try{targets[0].Text=paths[0];targets[1].Text=paths[1];}
                finally{updatingDroppedPair=false;}
                if(!directory)InvalidateFile();
            }else if(target!=null)target.Text=paths[0];
        }
        Border BuildPairDrop(){
            var caption=new TextBlock{Text="İki dosyayı birlikte buraya bırak  ·  Gezginden gelen ilk dosya A, ikincisi B",
                HorizontalAlignment=HorizontalAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8,5,8,5)};
            var zone=new Border{AllowDrop=true,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),
                Child=caption,Margin=new Thickness(0,0,0,6)};
            zone.SetResourceReference(Border.BackgroundProperty,"PingSoft");
            zone.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            zone.PreviewDragOver+=(s,e)=>{
                e.Effects=CanInspectDrop(ExplorerDrop(e.Data),2,2)?DragDropEffects.Copy:DragDropEffects.None;
                e.Handled=true;
            };
            zone.PreviewDrop+=async(s,e)=>{
                var paths=ExplorerDrop(e.Data);bool valid=CanInspectDrop(paths,2,2);
                e.Effects=valid?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
                if(valid)await ApplyExplorerDrop(paths,null,false);
                else if(compareCancel==null)pairDropNotice.Warn("Bu alana iki dosya bırak; tek dosya için A veya B alanını kullan.");
            };
            return zone;
        }
        static TextBlock MetaLine(string text,bool title=false){
            return new TextBlock{Text=text,ToolTip=text,FontSize=12,MaxHeight=18,
                TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=title?FontWeights.SemiBold:FontWeights.Normal};
        }
        static Border MetaPanel(MetadataCard card,string side){
            var stack=new StackPanel();stack.Children.Add(MetaLine(side,true));stack.Children.Add(card.Body);
            card.Body.Children.Add(MetaLine("Dosya seçilmedi."));
            var pane=new Border{BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),
                BorderBrush=SystemColors.ActiveBorderBrush,Padding=new Thickness(7,4,7,4),Child=stack};
            pane.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            return pane;
        }
        UIElement BuildFileMetadata(){
            var grid=new Grid{Margin=new Thickness(0,2,0,3)};
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var a=MetaPanel(fileMetaA,"A · Referans dosya");
            var b=MetaPanel(fileMetaB,"B · Karşı dosya");
            a.Margin=new Thickness(0,0,3,0);b.Margin=new Thickness(3,0,0,0);
            Grid.SetColumn(b,1);grid.Children.Add(a);grid.Children.Add(b);
            return grid;
        }
        async Task RefreshFileMetadata(TextBox field,MetadataCard card){
            var path=CleanPath(field.Text);var id=++card.Version;
            card.Body.Children.Clear();
            card.Body.Children.Add(MetaLine(path.Length==0?"Dosya seçilmedi.":"Dosya bilgileri okunuyor…"));
            if(path.Length==0)return;
            try{
                await Task.Delay(180);
                if(closing||id!=card.Version)return;
                var info=await Task.Run(()=>CompareFileMetadata.Read(path));
                if(closing||id!=card.Version)return;
                card.Body.Children.Clear();
                card.Body.Children.Add(MetaLine(info.Name+"  ·  "+info.Extension+"  ·  "+info.Size,true));
                card.Body.Children.Add(MetaLine("Oluşturma: "+info.Created+"  ·  Değişiklik: "+info.Modified));
                card.Body.Children.Add(MetaLine("Son erişim: "+info.Accessed+"  ·  Nitelikler: "+info.Attributes));
                card.Body.Children.Add(MetaLine("Tam yol: "+info.FullPath));
            }catch(Exception ex){
                if(closing||id!=card.Version)return;
                card.Body.Children.Clear();var notice=new InlineNotice();
                card.Body.Children.Add(notice);notice.Error("Dosya bilgileri okunamadı: "+ex.Message);
            }
        }
    }
}
