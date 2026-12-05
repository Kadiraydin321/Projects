using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCManager {
    sealed class AppliedSettingsCard : Border {
        const string Missing="Excel’de yok";
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        readonly TextBlock title=new TextBlock{FontWeight=FontWeights.SemiBold};
        readonly TextBlock hint=new TextBlock{TextWrapping=TextWrapping.Wrap};
        readonly WrapPanel fields=new WrapPanel();
        readonly TextBlock[] labels=new TextBlock[4], values=new TextBlock[4];
        internal AppliedSettingsCard(){
            Margin=new Thickness(0,8,0,0); Padding=new Thickness(12,8,12,8);
            BorderThickness=new Thickness(1); CornerRadius=new CornerRadius(8);
            SetResourceReference(BorderBrushProperty,"PingEdge");
            SetResourceReference(BackgroundProperty,"PingSoft");
            var content=new StackPanel();
            content.Children.Add(title);content.Children.Add(hint);content.Children.Add(fields);Child=content;
            hint.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            string[] names={"Uygulanan frekans","Uygulanan genlik","Uygulanan Pulse Width","Uygulanan PRI"};
            for(int i=0;i<names.Length;i++){
                var block=new StackPanel{MinWidth=130,Margin=new Thickness(0,5,18,0)};
                labels[i]=new TextBlock{Text=names[i],FontSize=11};
                labels[i].SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
                values[i]=new TextBlock{FontWeight=FontWeights.SemiBold};
                block.Children.Add(labels[i]);block.Children.Add(values[i]);fields.Children.Add(block);
            }
            System.Windows.Automation.AutomationProperties.SetName(this,"Test ayarları");
        }
        internal void Update(MeasurementWorkbook.Result workbook,IReadOnlyList<MeasurementWorkbook.Group> selected,double? frequency){
            Visibility=workbook==null?Visibility.Collapsed:Visibility.Visible;
            if(workbook==null)return;
            title.Text="Test ayarları";
            bool show=frequency.HasValue&&selected.Count>0;
            fields.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            hint.Visibility=show?Visibility.Collapsed:Visibility.Visible;
            if(!show){
                hint.Text=!frequency.HasValue?"Uygulanan değerleri görmek için bir frekans seç.":"Uygulanan değerleri görmek için bir dinamik alan seç.";
                return;
            }
            title.Text+=" · "+frequency.Value.ToString("0",Turkish)+" MHz";
            var settings=MeasurementWorkbook.AppliedAt(selected,frequency.Value);
            for(int i=0;i<values.Length;i++){
                var v=settings[(MeasurementWorkbook.Setting)i];
                var unit=workbook.AppliedUnits[i];
                var text=v.Conflicting?"Birden fazla değer":v.Value.HasValue?
                    v.Value.Value.ToString("G12",Turkish)+(string.IsNullOrEmpty(unit)?"":" "+unit):Missing;
                values[i].Text=text;
                values[i].ToolTip=v.Conflicting?"Seçili alanlarda veya ölçüm satırlarında bu ayar değişiyor.":null;
                System.Windows.Automation.AutomationProperties.SetName(values[i],labels[i].Text+": "+text);
            }
        }
    }
}
