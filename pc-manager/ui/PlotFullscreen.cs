using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    // Hosts the same chart elements, not copies. Zoom, live data, callbacks
    // and hovered/selected measurement behavior remain owned by the page.
    internal static class PlotFullscreen {
        sealed class Slot {
            internal readonly FrameworkElement Chart;
            internal readonly Panel Parent;
            internal readonly int Index;
            internal readonly double Height;
            internal readonly Thickness Margin;
            internal Slot(FrameworkElement chart,Panel parent){
                Chart=chart;Parent=parent;Index=parent.Children.IndexOf(chart);Height=chart.Height;Margin=chart.Margin;
            }
        }

        internal static Button Entry(Window owner,string title,FrameworkElement[] charts,Button[] commands,
            string[] labels=null,Action changed=null){
            var entry=new Button{Content="Tam ekran",Padding=new Thickness(9,2,9,2),MinHeight=30,Margin=new Thickness(0,0,5,4),
                ToolTip="Grafiği tam ekranda incele. Esc ile geri dön."};
            AutomationProperties.SetName(entry,"Grafiği tam ekran aç");
            Window active=null;
            entry.Click+=(s,e)=>{
                if(active!=null){active.Activate();return;}
                var slots=new List<Slot>();
                foreach(var chart in charts){
                    var parent=chart.Parent as Panel;
                    if(parent==null||!chart.IsVisible)return;
                    slots.Add(new Slot(chart,parent));
                }
                var full=new Window{
                    Title=title+" · Tam ekran",Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                    WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,WindowState=WindowState.Maximized,
                    ShowInTaskbar=false
                };
                full.Resources.MergedDictionaries.Add(owner.Resources);
                full.SetResourceReference(Control.BackgroundProperty,"PingSoft");
                var root=new DockPanel{Margin=new Thickness(12)};
                var bar=new DockPanel{Margin=new Thickness(0,0,0,8)};
                DockPanel.SetDock(bar,Dock.Top);root.Children.Add(bar);
                var exit=new Button{Content="Tam ekrandan çık (Esc)",MinHeight=30,Padding=new Thickness(10,3,10,3)};
                AutomationProperties.SetName(exit,"Tam ekrandan çık");
                DockPanel.SetDock(exit,Dock.Right);bar.Children.Add(exit);
                exit.Click+=(sender,args)=>full.Close();
                full.PreviewKeyDown+=(sender,args)=>{
                    if(args.Key!=Key.Escape&&args.Key!=Key.F11)return;
                    args.Handled=true;full.Close();
                };
                var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
                bar.Children.Add(actions);
                var heading=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=15,
                    VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,15,4)};
                heading.SetResourceReference(TextBlock.ForegroundProperty,"PingInk");actions.Children.Add(heading);
                var mirrors=new List<Button>();
                foreach(var source in commands){
                    var mirror=new Button{Content=source.Content,ToolTip=source.ToolTip,MinHeight=30,
                        Padding=new Thickness(9,2,9,2),Margin=new Thickness(0,0,5,4)};
                    AutomationProperties.SetName(mirror,AutomationProperties.GetName(source));
                    mirror.SetBinding(UIElement.IsEnabledProperty,new Binding(nameof(UIElement.IsEnabled)){Source=source});
                    mirror.Click+=(sender,args)=>{
                        if(source.IsEnabled)source.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    };
                    mirrors.Add(mirror);actions.Children.Add(mirror);
                }
                var space=new Grid();root.Children.Add(space);
                var holders=new List<Border>();
                for(int i=0;i<slots.Count;i++){
                    space.RowDefinitions.Add(new RowDefinition());
                    var panel=new DockPanel{Margin=new Thickness(0,i==0?0:8,0,0)};
                    Grid.SetRow(panel,i);space.Children.Add(panel);
                    if(labels!=null){
                        var label=new TextBlock{Text=labels[i],FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,4)};
                        label.SetResourceReference(TextBlock.ForegroundProperty,"PingInk");
                        DockPanel.SetDock(label,Dock.Top);panel.Children.Add(label);
                    }
                    var holder=new Border();holders.Add(holder);panel.Children.Add(holder);
                }
                full.Content=root;
                bool restored=false;
                void Restore(){
                    if(restored)return;restored=true;
                    for(int i=0;i<slots.Count;i++)if(holders[i].Child!=null)holders[i].Child=null;
                    foreach(var slot in slots){
                        if(slot.Chart.Parent!=null)continue;
                        slot.Chart.Height=slot.Height;slot.Chart.Margin=slot.Margin;
                        slot.Parent.Children.Insert(Math.Min(slot.Index,slot.Parent.Children.Count),slot.Chart);
                    }
                    foreach(var mirror in mirrors)BindingOperations.ClearAllBindings(mirror);
                    full.Resources.MergedDictionaries.Remove(owner.Resources);
                    active=null;changed?.Invoke();
                    if(entry.IsVisible)entry.Focus();
                }
                full.Closed+=(sender,args)=>Restore();
                try{
                    for(int i=0;i<slots.Count;i++){
                        var slot=slots[i];slot.Parent.Children.Remove(slot.Chart);
                        slot.Chart.Height=double.NaN;slot.Chart.Margin=new Thickness(0);
                        holders[i].Child=slot.Chart;
                    }
                    active=full;full.Show();changed?.Invoke();exit.Focus();
                }catch(InvalidOperationException){
                    full.Close();Restore();
                }
            };
            return entry;
        }
    }
}
