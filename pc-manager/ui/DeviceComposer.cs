using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        FrameworkElement BuildDeviceComposer(){
            var panel=new StackPanel{Margin=new Thickness(22,17,22,16)};
            var eyebrow=new TextBlock{Text="CİHAZ İZLEME",FontSize=11,FontWeight=FontWeights.SemiBold};
            eyebrow.SetResourceReference(TextBlock.ForegroundProperty,"PingAccent");
            panel.Children.Add(eyebrow);
            panel.Children.Add(new TextBlock{Text="Yeni cihaz ekle",FontSize=24,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,2,0,0)});
            panel.Children.Add(Note("Adı ve IP adresini yaz. Aynı ağdan cihazlar ekliyorsan bir IPv4 şablonu seç."));
            var form=new StackPanel();
            name.MaxLength=120;mac.MaxLength=17;address.MaxLength=15;
            var identities=new Grid();
            identities.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            identities.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
            identities.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var nameGroup=new StackPanel();
            Field(nameGroup,"Cihaz adı (isteğe bağlı)",name);nameGroup.Children.Add(deviceNameNotice);
            identities.Children.Add(nameGroup);
            var macGroup=new StackPanel();Grid.SetColumn(macGroup,2);
            Field(macGroup,"MAC adresi (isteğe bağlı)",mac);macGroup.Children.Add(deviceMacNotice);
            identities.Children.Add(macGroup);form.Children.Add(identities);
            mac.ToolTip="Örnek: 00:11:22:33:44:55. Cihaz doğrulaması içindir.";
            Field(form,"IPv4 giriş biçimi",templateChoice);
            manualIpv4=new StackPanel();
            Field(manualIpv4,"IPv4 adresi",address);
            address.ToolTip="Örnek: 192.168.1.25";
            form.Children.Add(manualIpv4);
            templatedIpv4=new StackPanel();
            templatedIpv4.Children.Add(new TextBlock{Text="IPv4 adresi · yalnızca boş kutuları doldur",Margin=new Thickness(0,7,0,2)});
            templatedIpv4.Children.Add(templateOctets);templatedIpv4.Children.Add(templateOctetNotice);
            form.Children.Add(templatedIpv4);
            form.Children.Add(deviceIpNotice);
            var frame=new Border{Child=form,CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),
                Padding=new Thickness(12,5,12,8),Margin=new Thickness(0,0,0,6)};
            frame.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
            panel.Children.Add(frame);
            panel.Children.Add(BuildTemplateEditor());
            var row=Buttons();row.HorizontalAlignment=HorizontalAlignment.Right;
            var add=Add(row,"Cihazı ekle",(s,e)=>AddDevice());add.Tag="primary";add.IsDefault=true;
            var close=Add(row,"Bitti",(s,e)=>{});close.IsCancel=true;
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
            var view=new Window{Owner=this,Title="PC Manager · Cihaz ekle",Icon=Icon,
                Width=605,MinWidth=480,SizeToContent=SizeToContent.Height,MaxHeight=Math.Max(370,screenHeight-36),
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
        void ShowDeviceComposer(){
            if(closing||deviceComposerWindow!=null)return;
            var view=deviceComposerWindow=MakeDeviceComposerWindow();
            view.ShowDialog();
        }
    }
}
