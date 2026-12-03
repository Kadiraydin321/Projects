using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        readonly ComboBox templateChoice=new ComboBox{Width=230,Margin=new Thickness(6,3,6,3)};
        readonly TextBox templateName=new TextBox{Width=140,MaxLength=60,Margin=new Thickness(4,3,6,3)};
        readonly TextBox templatePattern=new TextBox{Width=144,MaxLength=32,Margin=new Thickness(4,3,6,3),ToolTip="Örnek: 192.168.x.x veya 10.x.6.x"};
        readonly WrapPanel templateOctets=new WrapPanel{Margin=new Thickness(0,3,0,1)};
        readonly Dictionary<int,TextBox> templateCells=new Dictionary<int,TextBox>();
        Button devicePackageImport,devicePackageExport,templateRemove;
        bool deviceFileBusy;
        string manualAddress="";
        Ipv4DeviceTemplate CurrentDeviceTemplate=>((ComboBoxItem)templateChoice.SelectedItem)?.Tag as Ipv4DeviceTemplate;

        UIElement BuildDevicePackagePanel(){
            var layout=new StackPanel();
            var package=Buttons();
            devicePackageImport=Add(package,"Cihaz paketi içe aktar…",async(s,e)=>await ImportDevicePackage());
            devicePackageExport=Add(package,"Cihaz paketi dışa aktar…",async(s,e)=>await ExportDevicePackage());
            devicePackageExport.ToolTip="Paylaşmadan önce kontrol edin: JSON cihaz adı, IP ve varsa MAC içerir.";
            layout.Children.Add(package);

            var body=new StackPanel{Margin=new Thickness(6,4,0,5)};
            var select=new WrapPanel();
            select.Children.Add(PackageLabel("Ekleme biçimi"));select.Children.Add(templateChoice);
            templateRemove=Add(select,"Seçili şablonu sil",(s,e)=>RemoveDeviceTemplate());
            body.Children.Add(select);body.Children.Add(templateOctets);
            body.Children.Add(new TextBlock{Text="Sabit bölümler otomatik gelir. En az bir x kullan (ör. 192.168.x.x veya 10.x.6.x).",TextWrapping=TextWrapping.Wrap});
            var save=new WrapPanel();
            save.Children.Add(PackageLabel("Yeni şablon adı"));save.Children.Add(templateName);
            save.Children.Add(PackageLabel("IPv4 deseni"));save.Children.Add(templatePattern);
            Add(save,"Şablonu kaydet",(s,e)=>SaveDeviceTemplate());
            body.Children.Add(save);
            var expander=new Expander{Header="IPv4 şablonları",Content=body,Margin=new Thickness(0,1,0,3)};
            expander.Collapsed+=(s,e)=>{
                if(CurrentDeviceTemplate!=null)expander.Header="IPv4 şablonları · "+CurrentDeviceTemplate.Name+" (x kutuları içeride)";
            };
            expander.Expanded+=(s,e)=>expander.Header="IPv4 şablonları";
            layout.Children.Add(expander);
            System.Windows.Automation.AutomationProperties.SetName(templateChoice,"IPv4 ekleme biçimi");
            System.Windows.Automation.AutomationProperties.SetName(templateName,"Yeni IPv4 şablon adı");
            System.Windows.Automation.AutomationProperties.SetName(templatePattern,"IPv4 deseni");
            templateChoice.SelectionChanged+=(s,e)=>ApplyDeviceTemplate();
            UpdateTemplateChoices();
            return layout;
        }
        static TextBlock PackageLabel(string text)=>new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0)};
        void UpdateTemplateChoices(string selectedName=null){
            // Temporarily detach the selection event's effect: clearing ComboBox
            // items should not discard the manually typed IPv4 address.
            bool wasTemplate=address.IsReadOnly;
            if(!wasTemplate)manualAddress=address.Text;
            bool holdValues=CurrentDeviceTemplate!=null&&string.Equals(CurrentDeviceTemplate.Name,selectedName,StringComparison.OrdinalIgnoreCase);
            var values=holdValues?templateCells.ToDictionary(x=>x.Key,x=>x.Value.Text):null;
            templateChoice.Items.Clear();
            templateChoice.Items.Add(new ComboBoxItem{Content="Elle IPv4 gir"});
            ComboBoxItem selected=null;
            foreach(var t in cfg.DeviceTemplates){
                var item=new ComboBoxItem{Content=t.ToString(),Tag=t};
                templateChoice.Items.Add(item);
                if(string.Equals(t.Name,selectedName,StringComparison.OrdinalIgnoreCase))selected=item;
            }
            templateChoice.SelectedItem=selected??templateChoice.Items[0];
            if(values!=null)foreach(var value in values)
                if(templateCells.TryGetValue(value.Key,out var box))box.Text=value.Value;
        }
        void ApplyDeviceTemplate(){
            if(templateChoice.SelectedItem==null)return;
            var template=CurrentDeviceTemplate;
            if(!address.IsReadOnly)manualAddress=address.Text;
            address.IsReadOnly=template!=null;
            templateRemove.IsEnabled=template!=null;
            templateOctets.Children.Clear();templateCells.Clear();
            if(template==null){address.Text=manualAddress;return;}
            var cells=template.Pattern.Split('.');
            int blanks=cells.Count(c=>c=="x"), blank=0;
            var inline=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(inline,"IPv4 şablonu: "+template.Pattern);
            string literal="";
            void FlushLiteral(){
                if(literal.Length==0)return;
                inline.Children.Add(new TextBlock{Text=literal,VerticalAlignment=VerticalAlignment.Center,
                    FontFamily=new System.Windows.Media.FontFamily("Consolas"),FontSize=15});
                literal="";
            }
            for(int i=0;i<cells.Length;i++){
                if(i>0)literal+=".";
                if(cells[i]!="x"){literal+=cells[i];continue;}
                FlushLiteral();
                var input=new TextBox{Width=50,MaxLength=3,Margin=new Thickness(0,2,0,2),ToolTip="0–255",
                    HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
                    FontFamily=new System.Windows.Media.FontFamily("Consolas")};
                System.Windows.Automation.AutomationProperties.SetName(input,"IPv4 değeri, boş alan "+(++blank)+"/"+blanks+" (0–255)");
                templateCells.Add(i,input);inline.Children.Add(input);
                input.TextChanged+=(s,e)=>RefreshTemplateAddress();
            }
            FlushLiteral();templateOctets.Children.Add(inline);
            RefreshTemplateAddress();
        }
        void RefreshTemplateAddress(){
            if(CurrentDeviceTemplate==null)return;
            if(TryTemplateAddress(out string result)){address.Text=result;return;}
            var preview=CurrentDeviceTemplate.Pattern.Split('.');
            foreach(var pair in templateCells)
                if(DevicePackage.TryOctet(pair.Value.Text,out var value))preview[pair.Key]=value;
            address.Text=string.Join(".",preview);
        }
        bool TryTemplateAddress(out string value){
            value=null;var template=CurrentDeviceTemplate;
            if(template==null)return false;
            var parts=template.Pattern.Split('.');
            for(int i=0;i<parts.Length;i++){
                if(parts[i]!="x")continue;
                if(!templateCells.TryGetValue(i,out var box)||!DevicePackage.TryOctet(box.Text,out parts[i]))return false;
            }
            value=string.Join(".",parts);return true;
        }
        void SaveDeviceTemplate(){
            if(!DevicePackage.TryTemplate(templateName.Text,templatePattern.Text,out var t)){
                pingMsg.Text="Şablon için geçerli bir ad ve en az bir x içeren dört parçalı IPv4 deseni gir.";return;
            }
            if(cfg.DeviceTemplates.Count>=DevicePackage.MaxTemplates){pingMsg.Text="Şablon sınırına ulaşıldı.";return;}
            if(cfg.DeviceTemplates.Any(x=>string.Equals(t.Name,x.Name,StringComparison.OrdinalIgnoreCase))){
                pingMsg.Text="Bu adda bir şablon zaten var; üzerine yazılmadı.";return;
            }
            cfg.DeviceTemplates.Add(t);
            UpdateTemplateChoices(t.Name);templateName.Clear();templatePattern.Clear();
            pingMsg.Text="Şablon eklendi: "+t.Name;SaveConfig(pingMsg);
        }
        void RemoveDeviceTemplate(){
            var selected=CurrentDeviceTemplate;
            if(selected==null||MessageBox.Show(this,"“"+selected.Name+"” şablonu silinsin mi? Cihaz kayıtları etkilenmez.",Title,
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            cfg.DeviceTemplates.Remove(selected);UpdateTemplateChoices();
            pingMsg.Text="Şablon silindi.";SaveConfig(pingMsg);
        }
        void DeviceFileBusy(bool busy){
            deviceFileBusy=busy;
            devicePackageImport.IsEnabled=devicePackageExport.IsEnabled=!busy;
        }
        async Task ImportDevicePackage(){
            if(deviceFileBusy)return;
            var picker=new Microsoft.Win32.OpenFileDialog{Title="PC Manager cihaz paketini aç",Filter="PC Manager cihaz paketi (*.json)|*.json",CheckFileExists=true};
            if(picker.ShowDialog(this)!=true)return;
            DeviceFileBusy(true);pingMsg.Text="Paket okunuyor…";
            try {
                var package=await Task.Run(()=>DevicePackage.Read(picker.FileName));
                if(closing)return;
                var plan=DevicePackage.Plan(package,cfg.Devices,cfg.DeviceTemplates);
                string excluded=(plan.DuplicateDevices+plan.DuplicateTemplates)+" mevcut veya yinelenen kayıt · "+package.Invalid+" geçersiz · "+plan.Overflow+" sınır dışı";
                if(plan.Devices.Count==0&&plan.Templates.Count==0){
                    pingMsg.Text="Eklenecek yeni kayıt yok. "+excluded;return;
                }
                string monitoring=plan.Devices.Count==0?"":
                    pingRun.Running?" İzleme açık; yeni cihazlar ölçüm kuyruğuna alınır.":" İzleme duraklatılmış; şimdi ping gönderilmez.";
                string question=plan.Devices.Count+" yeni cihaz ve "+plan.Templates.Count+" yeni IPv4 şablonu eklenecek.\n\n"+
                    "Atlanacak: "+excluded+".\nMevcut kayıtlar değişmez; yeni cihazlar işaretlenmez."+monitoring+"\n\nİçe aktarılsın mı?";
                if(MessageBox.Show(this,question,Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                    pingMsg.Text="İçe aktarma iptal edildi.";return;
                }
                foreach(var d in plan.Devices){d.PropertyChanged+=DeviceChanged;cfg.Devices.Add(d);}
                cfg.DeviceTemplates.AddRange(plan.Templates);
                if(plan.Templates.Count!=0)UpdateTemplateChoices(CurrentDeviceTemplate?.Name);
                RefreshDevices();pingMsg.Text=plan.Devices.Count+" cihaz, "+plan.Templates.Count+" şablon eklendi. "+excluded+".";
                SaveConfig(pingMsg);
                QueueNewPingDevices(plan.Devices);
            }catch(Exception e){if(!closing)pingMsg.Text="Paket içe aktarılamadı: "+e.Message;}
            finally{DeviceFileBusy(false);}
        }
        async Task ExportDevicePackage(){
            if(deviceFileBusy)return;
            var picker=new Microsoft.Win32.SaveFileDialog{Title="Cihaz listesini ve IPv4 şablonlarını kaydet",
                Filter="PC Manager cihaz paketi (*.json)|*.json",FileName="PC-Manager-cihaz-paketi.json",DefaultExt=".json",AddExtension=true,OverwritePrompt=true};
            if(picker.ShowDialog(this)!=true)return;
            var rows=cfg.Devices.Select(d=>new Device{Name=d.Name,Address=d.Address,Mac=d.Mac}).ToList();
            var patterns=cfg.DeviceTemplates.Select(t=>new Ipv4DeviceTemplate{Name=t.Name,Pattern=t.Pattern}).ToList();
            var file=picker.FileName;bool replace=File.Exists(file);
            DeviceFileBusy(true);pingMsg.Text="Paket kaydediliyor…";
            try{
                var result=await Task.Run(()=>DevicePackage.Write(file,rows,patterns,replace));
                if(!closing)pingMsg.Text=result.Devices+" cihaz ve "+result.Templates+" şablon kaydedildi"+
                    (result.Skipped==0?".":"; "+result.Skipped+" geçersiz veya yinelenen kayıt atlandı.");
            }catch(Exception e){if(!closing)pingMsg.Text="Paket dışa aktarılamadı: "+e.Message;}
            finally{DeviceFileBusy(false);}
        }
    }
}
