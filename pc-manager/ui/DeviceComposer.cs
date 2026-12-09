using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        Device deviceBeingEdited;
        TextBlock deviceComposerTitle;
        Button deviceComposerSubmit,deviceComposerClose;
        FrameworkElement BuildDeviceComposer(){
            var panel=new StackPanel{Margin=new Thickness(22,17,22,16)};
            var eyebrow=new TextBlock{Text="CİHAZ İZLEME",FontSize=11,FontWeight=FontWeights.SemiBold};
            eyebrow.SetResourceReference(TextBlock.ForegroundProperty,"PingAccent");
            panel.Children.Add(eyebrow);
            deviceComposerTitle=new TextBlock{Text="Yeni cihaz ekle",FontSize=24,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,0)};
            panel.Children.Add(deviceComposerTitle);
            panel.Children.Add(Note("Adı ve adresleri yaz ya da sık kullandığın IPv4 ve MAC şablonlarını seç."));
            var form=new StackPanel();
            name.MaxLength=120;mac.MaxLength=17;address.MaxLength=15;
            var identities=new Grid();
            identities.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            identities.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
            identities.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            Field(form,"Cihaz adı (isteğe bağlı)",name);form.Children.Add(deviceNameNotice);
            var ipGroup=new StackPanel();identities.Children.Add(ipGroup);
            Field(ipGroup,"IPv4 giriş biçimi",templateChoice);
            manualIpv4=new StackPanel();
            Field(manualIpv4,"IPv4 adresi",address);
            address.ToolTip="Örnek: 192.168.1.25";
            ipGroup.Children.Add(manualIpv4);
            templatedIpv4=new StackPanel();
            templatedIpv4.Children.Add(new TextBlock{Text="IPv4 adresi · boş kutuları doldur",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,2)});
            templatedIpv4.Children.Add(templateOctets);templatedIpv4.Children.Add(templateOctetNotice);
            ipGroup.Children.Add(templatedIpv4);
            ipGroup.Children.Add(deviceIpNotice);
            var macGroup=new StackPanel();Grid.SetColumn(macGroup,2);
            AddMacTemplateFields(macGroup);
            mac.ToolTip="Örnek: 02:11:22:33:44:55. Cihaz doğrulaması içindir.";
            identities.Children.Add(macGroup);form.Children.Add(identities);
            var frame=new Border{Child=form,CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),
                Padding=new Thickness(12,5,12,8),Margin=new Thickness(0,0,0,6)};
            frame.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            panel.Children.Add(frame);
            panel.Children.Add(BuildTemplateEditor());
            panel.Children.Add(BuildMacTemplateEditor());
            var row=Buttons();row.HorizontalAlignment=HorizontalAlignment.Right;
            deviceComposerSubmit=Add(row,"Cihazı ekle",(s,e)=>AddDevice());deviceComposerSubmit.Tag="primary";deviceComposerSubmit.IsDefault=true;
            deviceComposerClose=Add(row,"Bitti",(s,e)=>{});deviceComposerClose.IsCancel=true;
            panel.Children.Add(row);panel.Children.Add(deviceAddNotice);
            AutomationProperties.SetName(name,"Cihaz adı (isteğe bağlı)");
            AutomationProperties.SetName(mac,"MAC adresi (isteğe bağlı)");
            AutomationProperties.SetName(address,"IPv4 adresi");
            deviceNameNotice.ClearOnEdit(name);deviceMacNotice.ClearOnEdit(mac);deviceIpNotice.ClearOnEdit(address);
            foreach(var box in new[]{name,mac,address})box.TextChanged+=(s,e)=>deviceAddNotice.Text="";
            WireDeviceTemplateFields();
            return panel;
        }
        // Shared with the Windows preview harness; the production dialog is unchanged.
        Window MakeDeviceComposerWindow(){
            var screenHeight=SystemParameters.WorkArea.Height;
            var view=new Window{Owner=this,Title=deviceBeingEdited==null?"PC Manager · Cihaz ekle":"PC Manager · Cihazı düzenle",Icon=Icon,
                Width=630,MinWidth=480,SizeToContent=SizeToContent.Height,MaxHeight=Math.Max(370,screenHeight-36),
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                Background=SystemParameters.HighContrast?SystemColors.WindowBrush:Surface,
                Foreground=SystemParameters.HighContrast?SystemColors.WindowTextBrush:Ink};
            view.Resources.MergedDictionaries.Add(Resources);
            view.Content=new ScrollViewer{Content=deviceComposerForm,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            view.Loaded+=(s,e)=>name.Focus();
            view.Closed+=(s,e)=>{
                ((ScrollViewer)view.Content).Content=null;
                if(deviceComposerWindow==view)deviceComposerWindow=null;
            };
            return view;
        }
        void ShowDeviceComposer()=>ShowDeviceForm(null);
        void ShowDeviceForm(Device editing){
            if(closing||deviceComposerWindow!=null||editing!=null&&!cfg.Devices.Contains(editing))return;
            deviceBeingEdited=editing;
            deviceComposerTitle.Text=editing==null?"Yeni cihaz ekle":"Cihazı düzenle";
            deviceComposerSubmit.Content=editing==null?"Cihazı ekle":"Değişiklikleri kaydet";
            deviceComposerClose.Content=editing==null?"Bitti":"Vazgeç";
            deviceAddNotice.Text=deviceNameNotice.Text=deviceIpNotice.Text=deviceMacNotice.Text="";
            if(editing!=null){
                templateChoice.SelectedIndex=0;
                address.Text=editing.Address??"";
                name.Text=editing.Name??"";
                SetManualMac(editing.Mac);
            }
            var view=deviceComposerWindow=MakeDeviceComposerWindow();
            try{view.ShowDialog();}
            finally{
                deviceBeingEdited=null;
                if(editing!=null){name.Clear();address.Clear();templateChoice.SelectedIndex=0;address.Clear();SetManualMac("");}
            }
        }
    }
}
