using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        TabControl measurementPlotTabs;

        UIElement BuildMeasurementPlots(){
            var plots=new TabControl{Margin=new Thickness(12)};
            AutomationProperties.SetName(plots,"Ölçüm grafiği türü");
            plots.Items.Add(new TabItem{Header="Kayıp grafiği",Content=BuildCableLoss()});
            plots.Items.Add(new TabItem{Header="S-parametreleri",Content=BuildTouchstone()});
            plots.SelectedIndex=0;
            return measurementPlotTabs=plots;
        }

        void SelectMeasurementPlot(bool showLoss){
            if(measurementPlotTabs!=null)measurementPlotTabs.SelectedIndex=showLoss?0:1;
        }

        UIElement BuildLiveCableWorkspace(){
            var page=new StackPanel{Margin=new Thickness(16)};
            page.Children.Add(SectionTitle("Cihazla kablo kaybı ölç",true));
            page.Children.Add(Note("Referans ve test kablosu ölçümlerini burada yap. Sonuç oluştuğunda “Grafiği göster” ile kayıp grafiğine geçebilirsin."));
            var actions=Buttons();page.Children.Add(actions);
            var start=Add(actions,"Cihazla ölç…",(s,e)=>{
                var live=OpenLiveCable();
                if(live==null||closing)return;
                OpenWorkspace("touchstone");
                if(EnsureWorkspace(tabs.SelectedItem as TabItem)){
                    SelectMeasurementPlot(true);
                    showLiveCablePlot(live);
                }
            });
            start.Tag="primary";
            Add(actions,"Ölçüm dosyası çizdir",(s,e)=>{
                OpenWorkspace("touchstone");
                if(EnsureWorkspace(tabs.SelectedItem as TabItem))SelectMeasurementPlot(true);
            });
            return page;
        }
    }
}
