using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCManager {
    sealed partial class Screen {
        readonly Dictionary<string,Expander> workspaceGroups=new Dictionary<string,Expander>();
        readonly List<Button> workspaceLinks=new List<Button>();
        readonly StackPanel workspaceGroupList=new StackPanel();
        readonly TextBlock workspaceRailTitle=new TextBlock{Text="Çalışma alanı",FontSize=12,
            FontWeight=FontWeights.SemiBold,Margin=new Thickness(8,0,0,9)};
        Border workspaceRail;

        Border BuildWorkspaceRail(){
            var panel=new DockPanel();
            DockPanel.SetDock(workspaceRailTitle,Dock.Top);
            panel.Children.Add(workspaceRailTitle);
            var scroll=new ScrollViewer{Content=workspaceGroupList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,IsTabStop=false,Focusable=false};
            KeyboardNavigation.SetTabNavigation(workspaceGroupList,KeyboardNavigationMode.Continue);
            panel.Children.Add(scroll);
            return workspaceRail=new Border{Width=214,Padding=new Thickness(8,12,8,8),Margin=new Thickness(0,0,12,0),
                BorderThickness=new Thickness(1),Child=panel};
        }

        void AddWorkspaceLink(WorkspaceModule module,TabItem tab){
            if(!workspaceGroups.TryGetValue(module.Group,out Expander group)){
                group=new Expander{Header=module.Group,Content=new StackPanel{Margin=new Thickness(4,3,0,4)},
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,0,0,4),IsTabStop=false};
                AutomationProperties.SetName(group,module.Group);
                group.Expanded+=(s,e)=>{
                    if(e.Source!=group)return;
                    foreach(var peer in workspaceGroups.Values)if(peer!=group)peer.IsExpanded=false;
                };
                workspaceGroups.Add(module.Group,group);
                workspaceGroupList.Children.Add(group);
                group.IsExpanded=workspaceGroups.Count==1;
            }
            var link=new Button{Tag=tab,ToolTip=module.Summary};
            AutomationProperties.SetName(link,module.Title);
            var content=new DockPanel{LastChildFill=true};
            var icon=WorkspaceIcon(module.Id,15);
            icon.Margin=new Thickness(0,0,8,0);
            icon.SetBinding(Shape.StrokeProperty,new Binding(nameof(Control.Foreground)){Source=link});
            DockPanel.SetDock(icon,Dock.Left);content.Children.Add(icon);
            var label=new TextBlock{Text=module.Title,VerticalAlignment=VerticalAlignment.Center,
                TextWrapping=TextWrapping.Wrap};
            label.SetBinding(TextBlock.ForegroundProperty,new Binding(nameof(Control.Foreground)){Source=link});
            content.Children.Add(label);
            link.Content=content;
            link.Click+=(s,e)=>OpenWorkspace(module.Id);
            workspaceLinks.Add(link);
            ((StackPanel)group.Content).Children.Add(link);
        }

        void RevealWorkspace(WorkspaceModule module){
            if(module!=null&&workspaceGroups.TryGetValue(module.Group,out Expander group))group.IsExpanded=true;
        }

        void PaintWorkspaceRail(bool modern){
            workspaceRail.Background=modern?Surface:SystemColors.WindowBrush;
            workspaceRail.BorderBrush=modern?Edge:SystemColors.ActiveBorderBrush;
            workspaceRail.CornerRadius=new CornerRadius(modern?12:0);
            workspaceRailTitle.Foreground=modern?SecondaryInk:SystemColors.WindowTextBrush;
            var groupTemplate=modern?WorkspaceGroupTemplate():null;
            foreach(var group in workspaceGroups.Values){
                group.Foreground=modern?Ink:SystemColors.WindowTextBrush;
                if(modern)group.Template=groupTemplate;
                else group.ClearValue(Control.TemplateProperty);
            }
            var linkStyle=WorkspaceLinkStyle(modern);
            foreach(var link in workspaceLinks)link.Style=linkStyle;
        }

        Style WorkspaceLinkStyle(bool modern){
            var style=new Style(typeof(Button));
            Set(style,Control.PaddingProperty,new Thickness(8,5,5,5));
            Set(style,FrameworkElement.MinHeightProperty,33.0);
            Set(style,FrameworkElement.MarginProperty,new Thickness(0,0,0,2));
            Set(style,Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch);
            Set(style,Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
            Set(style,Control.ForegroundProperty,modern?Ink:SystemColors.ControlTextBrush);
            Set(style,Control.BackgroundProperty,modern?Brushes.Transparent:SystemColors.ControlBrush);
            if(modern){
                Set(style,Control.TemplateProperty,SoftButtonTemplate());
                Set(style,Control.BorderBrushProperty,Brushes.Transparent);
                Set(style,Control.BorderThicknessProperty,new Thickness(1));
                var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
                hover.Setters.Add(new Setter(Control.BackgroundProperty,BrushOf(Palette.Hover)));
                style.Triggers.Add(hover);
            }
            var selected=new DataTrigger{
                Binding=new Binding("Tag.IsSelected"){RelativeSource=RelativeSource.Self},Value=true};
            selected.Setters.Add(new Setter(Control.ForegroundProperty,modern?Accent:SystemColors.HighlightTextBrush));
            selected.Setters.Add(new Setter(Control.BackgroundProperty,modern?PaleBlue:SystemColors.HighlightBrush));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty,modern?Accent:SystemColors.HighlightBrush));
            selected.Setters.Add(new Setter(Control.FontWeightProperty,FontWeights.SemiBold));
            style.Triggers.Add(selected);
            return style;
        }

        ControlTemplate WorkspaceGroupTemplate(){
            var layout=new FrameworkElementFactory(typeof(StackPanel));
            var toggle=new FrameworkElementFactory(typeof(ToggleButton));
            toggle.SetValue(ContentControl.ContentTemplateProperty,WorkspaceGroupLabelTemplate());
            toggle.SetValue(Control.TemplateProperty,WorkspaceGroupToggleTemplate());
            toggle.SetValue(Control.ForegroundProperty,Ink);
            toggle.SetValue(Control.BackgroundProperty,PaleBlue);
            toggle.SetValue(Control.BorderBrushProperty,Edge);
            toggle.SetValue(Control.BorderThicknessProperty,new Thickness(1));
            toggle.SetValue(Control.PaddingProperty,new Thickness(8,5,8,5));
            toggle.SetValue(FrameworkElement.MinHeightProperty,34.0);
            BindTemplate(toggle,ContentControl.ContentProperty,"Header");
            BindTemplate(toggle,AutomationProperties.NameProperty,"Header");
            toggle.SetBinding(ToggleButton.IsCheckedProperty,new Binding(nameof(Expander.IsExpanded)){
                RelativeSource=RelativeSource.TemplatedParent,Mode=BindingMode.TwoWay});
            layout.AppendChild(toggle);
            var content=new FrameworkElementFactory(typeof(ContentPresenter),"SectionLinks");
            content.SetValue(ContentPresenter.ContentSourceProperty,"Content");
            content.SetValue(UIElement.VisibilityProperty,Visibility.Collapsed);
            layout.AppendChild(content);
            var template=new ControlTemplate(typeof(Expander)){VisualTree=layout};
            var expanded=new Trigger{Property=Expander.IsExpandedProperty,Value=true};
            expanded.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"SectionLinks"));
            template.Triggers.Add(expanded);
            return template;
        }

        DataTemplate WorkspaceGroupLabelTemplate(){
            var label=new FrameworkElementFactory(typeof(TextBlock));
            label.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
            label.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);
            label.SetBinding(TextBlock.TextProperty,new Binding());
            return new DataTemplate{VisualTree=label};
        }

        ControlTemplate WorkspaceGroupToggleTemplate(){
            var shell=new FrameworkElementFactory(typeof(Border),"GroupHeader");
            shell.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            BindTemplate(shell,Border.BackgroundProperty,"Background");
            BindTemplate(shell,Border.BorderBrushProperty,"BorderBrush");
            BindTemplate(shell,Border.BorderThicknessProperty,"BorderThickness");
            BindTemplate(shell,Border.PaddingProperty,"Padding");
            var panel=new FrameworkElementFactory(typeof(DockPanel));
            var arrow=new FrameworkElementFactory(typeof(Path),"Chevron");
            arrow.SetValue(Path.DataProperty,Geometry.Parse("M 2,1 L 6,5 L 2,9"));
            arrow.SetValue(Shape.StrokeThicknessProperty,1.5);
            BindTemplate(arrow,Shape.StrokeProperty,"Foreground");
            arrow.SetValue(FrameworkElement.WidthProperty,10.0);
            arrow.SetValue(FrameworkElement.HeightProperty,10.0);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.MarginProperty,new Thickness(4,0,0,0));
            arrow.SetValue(DockPanel.DockProperty,Dock.Right);
            panel.AppendChild(arrow);
            var title=new FrameworkElementFactory(typeof(ContentPresenter));
            title.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            BindTemplate(title,TextElement.ForegroundProperty,"Foreground");
            panel.AppendChild(title);
            shell.AppendChild(panel);
            var template=new ControlTemplate(typeof(ToggleButton)){VisualTree=shell};
            var expanded=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};
            expanded.Setters.Add(new Setter(Path.DataProperty,Geometry.Parse("M 1,2 L 5,6 L 9,2"),"Chevron"));
            template.Triggers.Add(expanded);
            foreach(var property in new[]{UIElement.IsMouseOverProperty,UIElement.IsKeyboardFocusedProperty}){
                var highlight=new Trigger{Property=property,Value=true};
                highlight.Setters.Add(new Setter(Border.BorderBrushProperty,FocusInk,"GroupHeader"));
                template.Triggers.Add(highlight);
            }
            return template;
        }
    }
}
