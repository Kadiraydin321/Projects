using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        static bool FolderTemplateError(Exception e)=>e is IOException||e is UnauthorizedAccessException||
            e is System.Security.SecurityException||e is ArgumentException||e is NotSupportedException||
            e is System.Runtime.Serialization.SerializationException||e is System.Xml.XmlException||
            e is System.Runtime.InteropServices.ExternalException;
        static TextBox NamedBox(string name,int limit){
            var box=new TextBox{MaxLength=limit};
            AutomationProperties.SetName(box,name);return box;
        }
        UIElement BuildFolderTemplates(){
            var root=new DockPanel{Margin=new Thickness(16)};
            var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
            var store=Path.Combine(dataFolder,"folder-templates.json");
            var status=new InlineNotice();
            var templates=new ComboBox{MinWidth=215};
            AutomationProperties.SetName(templates,"Kayıtlı klasör şablonu");
            var templateRow=new DockPanel();
            var templateActions=Buttons();
            DockPanel.SetDock(templateActions,Dock.Right);templateRow.Children.Add(templateActions);templateRow.Children.Add(templates);
            header.Children.Add(SectionTitle("1. Şablon seç",true));header.Children.Add(templateRow);
            header.Children.Add(SectionTitle("2. Kontrol edilecek klasör"));
            var folderRow=new DockPanel();var path=NamedBox("Kontrol edilecek klasör",1024);
            var actions=Buttons();DockPanel.SetDock(actions,Dock.Right);folderRow.Children.Add(actions);folderRow.Children.Add(path);header.Children.Add(folderRow);
            header.Children.Add(status);
            var filter=Buttons();header.Children.Add(filter);
            var only=new CheckBox{Content="Sadece farkları göster",Margin=new Thickness(0,4,12,5)};
            var summary=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,5)};
            AutomationProperties.SetName(summary,"Şablon karşılaştırma özeti");
            filter.Children.Add(only);filter.Children.Add(summary);
            var table=Table(new[]{"Göreli yol|Relative","Sonuç|Result","Beklenen (B)|Expected","Bulunan (B)|Actual","Fark (B)|Difference"});
            table.Columns[0].Width=new DataGridLength(2.2,DataGridLengthUnitType.Star);
            var resultStyle=new Style(typeof(TextBlock));
            foreach(string label in new[]{"Uyumlu","Boyut farklı","Eksik","Fazla","Tür farklı"}){
                var color=new DataTrigger{Binding=new System.Windows.Data.Binding("Result"),Value=label};
                color.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension(label=="Uyumlu"?"PingGood":"PingBad")));
                resultStyle.Triggers.Add(color);
            }
            ((DataGridTextColumn)table.Columns[1]).ElementStyle=resultStyle;
            AutomationProperties.SetName(table,"Şablon karşılaştırma sonuçları");
            VirtualizingPanel.SetIsVirtualizing(table,true);VirtualizingPanel.SetVirtualizationMode(table,VirtualizationMode.Recycling);
            root.Children.Add(table);
            FolderTemplate[] current=Array.Empty<FolderTemplate>();FolderTemplateEngine.Row[] rows=null;
            CancellationTokenSource active=null;
            bool initializing=true,available=false;
            Closed+=(s,e)=>active?.Cancel();
            void FilterRows()=>table.ItemsSource=rows==null?null:(only.IsChecked==true?
                rows.Where(r=>r.Status!=FolderTemplateEngine.State.Same).ToArray():rows);
            void ClearRows(){rows=null;summary.Text="";status.Text="";FilterRows();}
            Button add=null,edit=null,browse=null,run=null,stop=null;
            void SetControls(){
                bool idle=!initializing&&active==null;
                templates.IsEnabled=path.IsEnabled=browse.IsEnabled=idle;
                add.IsEnabled=idle&&available&&current.Length<FolderTemplateEngine.TemplateLimit;
                edit.IsEnabled=idle&&available&&templates.SelectedItem!=null;
                run.IsEnabled=edit.IsEnabled&&!string.IsNullOrWhiteSpace(path.Text);
                stop.Visibility=active!=null?Visibility.Visible:Visibility.Collapsed;
                stop.IsEnabled=active!=null&&!active.IsCancellationRequested;
            }
            void Edit(FolderTemplate previous){
                if(!available)return;
                EditFolderTemplate(previous,result=>{
                    if(current.Any(x=>!ReferenceEquals(x,previous)&&string.Equals(x.Name,result.Name,StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Bu şablon adı zaten kullanılıyor.");
                    var next=current.Where(x=>!ReferenceEquals(x,previous)).Concat(new[]{result})
                        .OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
                    FolderTemplateEngine.Save(store,next);
                    current=next;templates.ItemsSource=next;templates.SelectedItem=result;
                    status.Success("Şablon kaydedildi: "+result.Name);SetControls();
                });
            }
            add=Add(templateActions,"Yeni şablon…",(s,e)=>Edit(null));
            edit=Add(templateActions,"Düzenle…",(s,e)=>Edit(templates.SelectedItem as FolderTemplate));
            browse=Add(actions,"Klasör seç…",(s,e)=>{
                try{string selected=ComparisonFolderPicker.Pick(this,"Kontrol edilecek klasörü seç",path.Text);if(selected!=null)path.Text=selected;}
                catch(Exception ex) when(FolderTemplateError(ex)){status.Error("Klasör seçici açılamadı: "+ex.Message);}
            });
            run=Add(actions,"Karşılaştır",async(s,e)=>{
                if(active!=null||!(templates.SelectedItem is FolderTemplate basis))return;
                var target=path.Text;var work=active=new CancellationTokenSource();
                ClearRows();SetControls();status.Text="Klasör taranıyor…";
                try{
                    var result=await Task.Run(()=>FolderTemplateEngine.Compare(basis,FolderTemplateEngine.Capture(target,work.Token),work.Token),work.Token);
                    work.Token.ThrowIfCancellationRequested();
                    if(closing)return;
                    rows=result;FilterRows();
                    int Count(FolderTemplateEngine.State state)=>rows.Count(r=>r.Status==state);
                    summary.Text=Count(FolderTemplateEngine.State.Same)+" uyumlu  ·  "+Count(FolderTemplateEngine.State.Size)+" boyut farklı  ·  "+
                        Count(FolderTemplateEngine.State.Missing)+" eksik  ·  "+Count(FolderTemplateEngine.State.Extra)+" fazla  ·  "+
                        Count(FolderTemplateEngine.State.Type)+" tür farklı";
                    status.Text="Boyutlar bayt cinsinden. Fark = bulunan − beklenen.";
                }catch(OperationCanceledException){if(!closing)status.Text="Tarama iptal edildi.";}
                catch(Exception ex) when(FolderTemplateError(ex)){if(!closing)status.Error("Tarama tamamlanamadı: "+ex.Message);}
                finally{active=null;work.Dispose();if(!closing)SetControls();}
            });
            run.Tag="primary";
            stop=Add(actions,"İptal",(s,e)=>{active?.Cancel();SetControls();});
            templates.SelectionChanged+=(s,e)=>{ClearRows();SetControls();};
            path.TextChanged+=(s,e)=>{ClearRows();SetControls();};
            only.Checked+=(s,e)=>FilterRows();only.Unchecked+=(s,e)=>FilterRows();
            root.Loaded+=async(s,e)=>{
                if(!initializing)return;
                if(root.Tag!=null)return;
                root.Tag=true;
                try{
                    current=await Task.Run(()=>FolderTemplateEngine.Load(store));
                    if(closing)return;
                    templates.ItemsSource=current;
                    templates.SelectedIndex=current.Length>0?0:-1;
                    available=true;
                    if(current.Length==0)status.Text="Başlamak için Yeni şablon’a bas.";
                }catch(Exception ex) when(FolderTemplateError(ex)){if(!closing)status.Error("Kayıtlı şablonlar açılamadı; eski dosyaya dokunulmadı.");}
                finally{initializing=false;if(!closing)SetControls();}
            };
            SetControls();return root;
        }

        void EditFolderTemplate(FolderTemplate previous,Action<FolderTemplate> save){
            var body=new DockPanel{Margin=new Thickness(16)};
            var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);body.Children.Add(top);
            var name=NamedBox("Şablon adı",64);name.Text=previous?.Name??"";
            Field(top,"Şablon adı",name);
            var controls=Buttons();top.Children.Add(controls);
            top.Children.Add(Note("Örnek klasör seç veya her satıra bir öğe yaz. Dosya: Ayarlar\\cihaz.ini | 2048 (bayt). Boş klasör: Raporlar/"));
            var status=new InlineNotice();top.Children.Add(status);
            var bottom=Buttons();DockPanel.SetDock(bottom,Dock.Bottom);body.Children.Add(bottom);
            var editor=NamedBox("Beklenen yollar ve dosya boyutları",FolderTemplateEngine.TextLimit);
            editor.AcceptsReturn=true;editor.VerticalContentAlignment=VerticalAlignment.Top;
            editor.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;editor.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;
            if(previous!=null)editor.Text=FolderTemplateEngine.Format(previous.Entries);
            body.Children.Add(editor);
            var dialog=new Window{Owner=this,Title=previous==null?"Yeni klasör şablonu":"Klasör şablonunu düzenle",
                Width=720,Height=540,MinWidth=485,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=body,Icon=Icon};
            foreach(var value in Resources.Keys)dialog.Resources[value]=Resources[value];
            CancellationTokenSource loading=null;
            bool closed=false,saving=false;
            Button sample=null,commit=null;
            sample=Add(controls,"Örnek klasörden al…",async(s,e)=>{
                string selected;
                try{
                    selected=ComparisonFolderPicker.Pick(dialog,"Şablon için örnek klasör seç","");
                    if(selected==null)return;
                    if(editor.Text.Length>0&&MessageBox.Show(dialog,"Yazılan liste örnek klasörle değiştirilsin mi?","Listeyi değiştir",
                        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                }catch(Exception ex) when(FolderTemplateError(ex)){status.Error("Klasör seçilemedi: "+ex.Message);return;}
                var work=loading=new CancellationTokenSource();
                sample.IsEnabled=commit.IsEnabled=editor.IsEnabled=false;status.Text="Örnek klasör okunuyor…";
                try{
                    var captured=await Task.Run(()=>FolderTemplateEngine.Capture(selected,work.Token),work.Token);
                    if(closed)return;
                    string formatted=FolderTemplateEngine.Format(captured);
                    if(formatted.Length>FolderTemplateEngine.TextLimit)throw new InvalidDataException("Örnek liste düzenleyici için çok uzun.");
                    editor.Text=formatted;
                    if(name.Text.Length==0)name.Text=new DirectoryInfo(selected).Name;
                    status.Text=captured.Length+" öğe alındı. Kaydetmeden önce listeyi düzenleyebilirsin.";
                }catch(OperationCanceledException){}
                catch(Exception ex) when(FolderTemplateError(ex)){if(!closed)status.Error("Örnek alınamadı: "+ex.Message);}
                finally{loading=null;work.Dispose();if(!closed)sample.IsEnabled=commit.IsEnabled=editor.IsEnabled=true;}
            });
            commit=Add(bottom,"Şablonu kaydet",async(s,e)=>{
                if(saving||loading!=null)return;
                saving=true;sample.IsEnabled=commit.IsEnabled=name.IsEnabled=editor.IsEnabled=false;
                try{
                    string title=name.Text,text=editor.Text;
                    var result=await Task.Run(()=>FolderTemplateEngine.Parse(title,text));
                    if(closed)return;
                    save(result);dialog.Close();
                }catch(Exception ex) when(FolderTemplateError(ex)){if(!closed)status.Error(ex.Message);}
                finally{
                    saving=false;
                    if(!closed)sample.IsEnabled=commit.IsEnabled=name.IsEnabled=editor.IsEnabled=true;
                }
            });
            commit.Tag="primary";
            var cancel=Add(bottom,"Vazgeç",(s,e)=>dialog.Close());cancel.IsCancel=true;
            dialog.Closed+=(s,e)=>{closed=true;loading?.Cancel();};
            dialog.ShowDialog();
        }
    }
}
