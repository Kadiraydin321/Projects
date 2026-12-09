using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        readonly ComboBox macTemplateChoice=new ComboBox();
        readonly TextBox macTemplateName=new TextBox{MaxLength=60};
        readonly TextBox macTemplatePattern=new TextBox{MaxLength=24};
        readonly StackPanel macSlots=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,5,0,4)};
        readonly List<TextBox> macParts=new List<TextBox>();
        readonly InlineNotice macDefinitionNotice=new InlineNotice(),macTemplateNotice=new InlineNotice();
        StackPanel manualMacGroup,templatedMacGroup;
        Button macTemplateRemove;
        bool reloadingMacTemplates;
        string draftMac="";
        MacTemplate selectedMacTemplate;
        void AddMacTemplateFields(StackPanel group){
            AutomationProperties.SetName(macTemplateChoice,"MAC giriş biçimi");
            Field(group,"MAC giriş biçimi",macTemplateChoice);
            manualMacGroup=new StackPanel();
            Field(manualMacGroup,"MAC adresi (isteğe bağlı)",mac);
            group.Children.Add(manualMacGroup);
            templatedMacGroup=new StackPanel();
            templatedMacGroup.Children.Add(new TextBlock{Text="MAC adresi · boş kutuları doldur",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,0)});
            templatedMacGroup.Children.Add(macSlots);
            group.Children.Add(templatedMacGroup);
            group.Children.Add(deviceMacNotice);
            mac.TextChanged+=(s,e)=>{if(selectedMacTemplate==null)draftMac=mac.Text;};
            macTemplateChoice.SelectionChanged+=(s,e)=>{if(!reloadingMacTemplates)ApplyMacTemplate();};
        }
        UIElement BuildMacTemplateEditor(){
            var panel=new StackPanel{Margin=new Thickness(8,6,8,7)};
            panel.Children.Add(Note("Sabit baytları yaz, değişen baytlar için xx kullan. Örnek: 02:11:22:xx:xx:xx"));
            var fields=new WrapPanel();
            var label=new StackPanel{Width=180,Margin=new Thickness(0,0,8,0)};
            var pattern=new StackPanel{Width=225,Margin=new Thickness(0,0,8,0)};
            Field(label,"Yeni MAC şablon adı",macTemplateName);Field(pattern,"MAC deseni",macTemplatePattern);
            AutomationProperties.SetName(macTemplateName,"Yeni MAC şablon adı");AutomationProperties.SetName(macTemplatePattern,"MAC deseni");
            fields.Children.Add(label);fields.Children.Add(pattern);panel.Children.Add(fields);
            panel.Children.Add(macDefinitionNotice);
            macDefinitionNotice.ClearOnEdit(macTemplateName);macDefinitionNotice.ClearOnEdit(macTemplatePattern);
            var bar=Buttons();panel.Children.Add(bar);
            Add(bar,"MAC şablonunu kaydet",(s,e)=>SaveMacTemplate());
            macTemplateRemove=Add(bar,"Seçili MAC şablonunu sil",(s,e)=>{
                var chosen=selectedMacTemplate;
                if(chosen==null||MessageBox.Show(deviceComposerWindow??this,"“"+chosen.Name+"” şablonu silinsin mi? Cihaz kayıtları değişmez.",
                    Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                int index=cfg.MacTemplates.IndexOf(chosen);if(index<0)return;
                cfg.MacTemplates.RemoveAt(index);
                if(!SaveConfig(macTemplateNotice)){cfg.MacTemplates.Insert(index,chosen);return;}
                UpdateMacTemplateChoices();macTemplateNotice.Success("Şablon silindi.");
            });
            panel.Children.Add(macTemplateNotice);
            UpdateMacTemplateChoices();
            return new Expander{Header="MAC şablonlarını düzenle",Content=panel,Margin=new Thickness(0,5,0,5)};
        }
        void SaveMacTemplate(){
            macDefinitionNotice.Text=macTemplateNotice.Text="";
            if(string.IsNullOrWhiteSpace(macTemplateName.Text)){
                macDefinitionNotice.FieldError(macTemplateName,"Şablona bir ad yaz.");return;
            }
            if(!MacTemplate.TryTemplate(macTemplateName.Text,macTemplatePattern.Text,out var item)){
                macDefinitionNotice.FieldError(macTemplatePattern,"Altı bayt kullan ve değişecek en az bir baytı xx yaz. Örnek: 02:11:22:xx:xx:xx");return;
            }
            if(cfg.MacTemplates.Any(x=>string.Equals(x.Name,item.Name,StringComparison.OrdinalIgnoreCase))){
                macDefinitionNotice.FieldError(macTemplateName,"Bu şablon adı zaten kullanılıyor.");return;
            }
            if(cfg.MacTemplates.Count>=MacTemplate.MaxTemplates){macTemplateNotice.Warn("MAC şablonu sınırına ulaşıldı.");return;}
            cfg.MacTemplates.Add(item);
            if(!SaveConfig(macTemplateNotice)){cfg.MacTemplates.Remove(item);return;}
            UpdateMacTemplateChoices(item.Name);macTemplateName.Clear();macTemplatePattern.Clear();
            macTemplateNotice.Success("Şablon eklendi: "+item.Name);
        }
        void UpdateMacTemplateChoices(string prefer=null){
            reloadingMacTemplates=true;
            try{
                macTemplateChoice.Items.Clear();
                var manual=new ComboBoxItem{Content="Elle MAC gir"};
                macTemplateChoice.Items.Add(manual);
                ComboBoxItem match=null;
                foreach(var item in cfg.MacTemplates){
                    var option=new ComboBoxItem{Content=item.ToString(),Tag=item};macTemplateChoice.Items.Add(option);
                    if(string.Equals(prefer,item.Name,StringComparison.OrdinalIgnoreCase))match=option;
                }
                macTemplateChoice.SelectedItem=match??manual;
            }finally{reloadingMacTemplates=false;}
            ApplyMacTemplate();
        }
        void ApplyMacTemplate(){
            if(selectedMacTemplate!=null&&TryCurrentMac(out var completed))draftMac=completed;
            selectedMacTemplate=(macTemplateChoice.SelectedItem as ComboBoxItem)?.Tag as MacTemplate;
            bool custom=selectedMacTemplate!=null;
            deviceMacNotice.Text="";
            macTemplateRemove.IsEnabled=custom;
            manualMacGroup.Visibility=custom?Visibility.Collapsed:Visibility.Visible;
            templatedMacGroup.Visibility=custom?Visibility.Visible:Visibility.Collapsed;
            macParts.Clear();macSlots.Children.Clear();
            if(!custom){mac.Text=draftMac;return;}
            MacTemplate.TryExtract(selectedMacTemplate.Pattern,draftMac,out var values);
            var bytes=selectedMacTemplate.Pattern.Split(':');int part=0;
            var mono=new FontFamily("Consolas");
            void Literal(string value)=>macSlots.Children.Add(new TextBlock{Text=value,FontFamily=mono,FontSize=14,
                VerticalAlignment=VerticalAlignment.Center});
            for(int i=0;i<bytes.Length;i++){
                if(i>0)Literal(":");
                if(!string.Equals(bytes[i],"xx",StringComparison.OrdinalIgnoreCase)){Literal(bytes[i]);continue;}
                var input=new TextBox{Width=31,MaxLength=2,FontFamily=mono,Padding=new Thickness(1,3,1,3),
                    CharacterCasing=CharacterCasing.Upper,HorizontalContentAlignment=HorizontalAlignment.Center,
                    VerticalContentAlignment=VerticalAlignment.Center,Text=values!=null&&part<values.Length?values[part]:""};
                input.ToolTip="İki hane (0–9 veya A–F)";
                AutomationProperties.SetName(input,"MAC baytı "+(i+1));
                deviceMacNotice.ClearOnEdit(input);
                input.TextChanged+=(s,e)=>deviceAddNotice.Text="";
                macParts.Add(input);macSlots.Children.Add(input);part++;
            }
        }
        bool TryCurrentMac(out string value){
            if(selectedMacTemplate==null){value=mac.Text;return true;}
            return MacTemplate.Compose(selectedMacTemplate.Pattern,macParts.Select(x=>x.Text),out value);
        }
        void ClearCurrentMac(){
            draftMac="";mac.Clear();
            foreach(var part in macParts)part.Clear();
        }
        void SetManualMac(string value){
            ClearCurrentMac();
            if(macTemplateChoice.Items.Count>0)macTemplateChoice.SelectedIndex=0;
            mac.Text=DeviceMac.Display(value);
        }
    }
}
