using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PCManager {
    internal sealed class PlotZoomBar : WrapPanel {
        internal readonly Button[] Actions;
        internal PlotZoomBar(PlotViewport viewport){
            if(viewport==null)throw new ArgumentNullException(nameof(viewport));
            Margin=new Thickness(0,0,0,4);
            var label=new TextBlock{Text="Alan seçmek için sürükle",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,4)};
            label.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            var more=Button("+","Grafiği yakınlaştır","Ctrl + fare tekerleğiyle de yakınlaştırabilirsin.");
            var less=Button("Geri al","Grafiği uzaklaştır","Bir önceki yakınlaştırmaya dön");
            var reset=Button("Sığdır","Yakınlaştırmayı sıfırla","Seçili ölçüm aralığının tamamını göster");
            Actions=new[]{more,less,reset};
            Children.Add(label);Children.Add(more);Children.Add(less);Children.Add(reset);
            more.Click+=(s,e)=>viewport.Zoom(1);less.Click+=(s,e)=>viewport.Undo();
            reset.Click+=(s,e)=>viewport.Reset();
            void Refresh(){more.IsEnabled=viewport.CanZoomIn;less.IsEnabled=viewport.CanUndo;reset.IsEnabled=viewport.IsZoomed||viewport.CanUndo;}
            viewport.Changed+=Refresh;Refresh();
        }
        static Button Button(string text,string name,string hint){
            var b=new Button{Content=text,MinWidth=34,Padding=new Thickness(8,2,8,2),
                Margin=new Thickness(0,0,4,4),ToolTip=hint};
            AutomationProperties.SetName(b,name);return b;
        }
    }
}
