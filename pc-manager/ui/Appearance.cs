using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        ResourceDictionary modernResources=new ResourceDictionary();
        readonly TextBlock workTitle=new TextBlock {FontSize=25,FontWeight=FontWeights.SemiBold};
        readonly TextBlock workSubtitle=new TextBlock {FontSize=13,TextWrapping=TextWrapping.Wrap};
        readonly TextBlock workspaceNotice=new TextBlock {FontSize=12,TextWrapping=TextWrapping.Wrap};
        Border moduleBar, appBar, brandMark, sectionMarker;
        TextBlock brandName, brandCaption, brandGlyph;
        string renderedPalette;

        static Brush Ink=>BrushOf("#142440");
        static Brush SecondaryInk=>BrushOf("#526481");
        static Brush Edge=>BrushOf("#D7E2F0");
        Brush Accent=>BrushOf(Palette.Action);
        Brush PaleBlue=>BrushOf(Palette.Soft);
        static Brush BrushOf(string hex){
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;
        }
        static void Set(Style style, DependencyProperty property, object value){style.Setters.Add(new Setter(property,value));}
        static void BindTemplate(FrameworkElementFactory e,DependencyProperty target,string source){
            e.SetBinding(target,new Binding(source){RelativeSource=RelativeSource.TemplatedParent});
        }
        void BuildChrome(){
            var app=new DockPanel {LastChildFill=true};
            theme.SelectedIndex=Math.Max(0,Math.Min(2,cfg.Theme));
            theme.Margin=new Thickness(12,0,0,0);
            theme.VerticalAlignment=VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(theme,"Uygulama teması");
            var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            paletteChoice.VerticalAlignment=VerticalAlignment.Center;
            controls.Children.Add(paletteChoice);controls.Children.Add(theme);
            DockPanel.SetDock(controls,Dock.Right);app.Children.Add(controls);

            var brand=new StackPanel {Orientation=Orientation.Horizontal};
            brandGlyph=new TextBlock {Text="PC",FontSize=14,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            brandMark=new Border {Width=40,Height=40,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,12,0),Child=brandGlyph};
            brand.Children.Add(brandMark);
            var brandWords=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            brandName=new TextBlock {Text="PC Manager",FontSize=19,FontWeight=FontWeights.Bold};
            brandCaption=new TextBlock {Text="Windows çalışma alanı",FontSize=11,Margin=new Thickness(0,2,0,0)};
            brandWords.Children.Add(brandName);brandWords.Children.Add(brandCaption);brand.Children.Add(brandWords);app.Children.Add(brand);
            appBar=new Border {Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,0,0,14),Child=app};
            DockPanel.SetDock(appBar,Dock.Top);root.Children.Add(appBar);

            var page=new StackPanel();page.Children.Add(workTitle);
            workSubtitle.Margin=new Thickness(0,4,0,0);page.Children.Add(workSubtitle);
            page.Children.Add(workspaceNotice);
            var hero=new DockPanel();
            sectionMarker=new Border{Width=4,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,2,12,2)};
            DockPanel.SetDock(sectionMarker,Dock.Left);hero.Children.Add(sectionMarker);hero.Children.Add(page);
            moduleBar=new Border {Padding=new Thickness(16,12,16,14),Margin=new Thickness(0,0,0,10),Child=hero};
            DockPanel.SetDock(moduleBar,Dock.Top);root.Children.Add(moduleBar);
            root.Children.Add(tabs);
            SetSectionCopy();
        }
        void SetSectionCopy(){
            var m=ActiveModule;
            workTitle.Text=m?.Title??"PC Manager";
            workSubtitle.Text=m?.Summary??"Windows araçları";
            workspaceNotice.Text="";
        }
        static ControlTemplate SoftButtonTemplate(){
            var border=new FrameworkElementFactory(typeof(Border),"Shell");
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            BindTemplate(border,Border.BackgroundProperty,"Background");BindTemplate(border,Border.BorderBrushProperty,"BorderBrush");
            BindTemplate(border,Border.BorderThicknessProperty,"BorderThickness");BindTemplate(border,Border.PaddingProperty,"Padding");
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);
            BindTemplate(cp,FrameworkElement.HorizontalAlignmentProperty,"HorizontalContentAlignment");
            BindTemplate(cp,FrameworkElement.VerticalAlignmentProperty,"VerticalContentAlignment");
            border.AppendChild(cp);
            var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Border.OpacityProperty,0.88,"Shell"));template.Triggers.Add(hover);
            var down=new Trigger{Property=ButtonBase.IsPressedProperty,Value=true};
            down.Setters.Add(new Setter(Border.OpacityProperty,0.76,"Shell"));template.Triggers.Add(down);
            var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
            disabled.Setters.Add(new Setter(Border.OpacityProperty,0.47,"Shell"));template.Triggers.Add(disabled);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Border.BorderBrushProperty,BrushOf("#153B9A"),"Shell"));template.Triggers.Add(focus);
            return template;
        }
        Style NavItem(){
            var style=new Style(typeof(TabItem));
            Set(style,Control.FontSizeProperty,13.0);Set(style,Control.FontWeightProperty,FontWeights.SemiBold);
            Set(style,Control.ForegroundProperty,SecondaryInk);Set(style,Control.BackgroundProperty,Brushes.Transparent);
            Set(style,Control.BorderBrushProperty,Brushes.Transparent);Set(style,Control.BorderThicknessProperty,new Thickness(1));
            Set(style,Control.PaddingProperty,new Thickness(11,10,8,10));
            Set(style,FrameworkElement.MinHeightProperty,39.0);Set(style,FrameworkElement.MarginProperty,new Thickness(0,0,0,5));
            Set(style,FrameworkElement.WidthProperty,167.0);
            var border=new FrameworkElementFactory(typeof(Border),"TabShell");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
            BindTemplate(border,Border.BackgroundProperty,"Background");BindTemplate(border,Border.PaddingProperty,"Padding");
            BindTemplate(border,Border.BorderBrushProperty,"BorderBrush");BindTemplate(border,Border.BorderThicknessProperty,"BorderThickness");
            var label=new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(ContentPresenter.ContentSourceProperty,"Header");label.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);
            label.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            label.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
            border.AppendChild(label);
            Set(style,Control.TemplateProperty,new ControlTemplate(typeof(TabItem)){VisualTree=border});
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Control.BackgroundProperty,BrushOf(Palette.SurfaceHover)));style.Triggers.Add(hover);
            var selected=new Trigger{Property=TabItem.IsSelectedProperty,Value=true};
            selected.Setters.Add(new Setter(Control.BackgroundProperty,PaleBlue));selected.Setters.Add(new Setter(Control.BorderBrushProperty,BrushOf(Palette.Outline)));
            selected.Setters.Add(new Setter(Control.ForegroundProperty,Accent));style.Triggers.Add(selected);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Control.BorderBrushProperty,Accent));style.Triggers.Add(focus);
            return style;
        }
        ControlTemplate NavLayout(){
            var layout=new FrameworkElementFactory(typeof(DockPanel));
            layout.SetValue(DockPanel.LastChildFillProperty,true);
            var rail=new FrameworkElementFactory(typeof(Border));
            rail.SetValue(DockPanel.DockProperty,Dock.Left);
            rail.SetValue(Border.PaddingProperty,new Thickness(9,11,9,11));
            rail.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,14,0));
            rail.SetValue(Border.BackgroundProperty,Brushes.White);rail.SetValue(Border.BorderBrushProperty,Edge);
            rail.SetValue(Border.BorderThicknessProperty,new Thickness(1));rail.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
            var list=new FrameworkElementFactory(typeof(TabPanel),"HeaderPanel");
            list.SetValue(Panel.IsItemsHostProperty,true);list.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Top);
            var railStack=new FrameworkElementFactory(typeof(DockPanel));
            var title=new FrameworkElementFactory(typeof(TextBlock));
            title.SetValue(TextBlock.TextProperty,"ARAÇLAR");title.SetValue(TextBlock.FontSizeProperty,10.0);
            title.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);title.SetValue(TextBlock.ForegroundProperty,SecondaryInk);
            title.SetValue(FrameworkElement.MarginProperty,new Thickness(10,0,0,8));
            title.SetValue(DockPanel.DockProperty,Dock.Top);
            railStack.AppendChild(title);railStack.AppendChild(list);
            rail.AppendChild(railStack);layout.AppendChild(rail);
            var card=new FrameworkElementFactory(typeof(Border));
            card.SetValue(Border.BackgroundProperty,Brushes.White);card.SetValue(Border.BorderBrushProperty,Edge);
            card.SetValue(Border.BorderThicknessProperty,new Thickness(1));card.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
            var content=new FrameworkElementFactory(typeof(ContentPresenter),"PART_SelectedContentHost");
            content.SetValue(ContentPresenter.ContentSourceProperty,"SelectedContent");
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Stretch);
            card.AppendChild(content);layout.AppendChild(card);
            return new ControlTemplate(typeof(TabControl)){VisualTree=layout};
        }
        void MakeModernResources(){
            if(renderedPalette==Palette.Id)return;
            Resources.MergedDictionaries.Remove(modernResources);
            modernResources=new ResourceDictionary();
            renderedPalette=Palette.Id;
            var buttons=new Style(typeof(Button));
            Set(buttons,Control.TemplateProperty,SoftButtonTemplate());
            Set(buttons,Control.BackgroundProperty,BrushOf("#F4F7FC"));Set(buttons,Control.BorderBrushProperty,Edge);
            Set(buttons,Control.ForegroundProperty,Ink);Set(buttons,Control.BorderThicknessProperty,new Thickness(1));
            Set(buttons,Control.PaddingProperty,new Thickness(13,5,13,5));
            Set(buttons,Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Center);
            Set(buttons,Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
            Set(buttons,FrameworkElement.MinHeightProperty,32.0);Set(buttons,Control.FontWeightProperty,FontWeights.SemiBold);
            var primary=new Trigger{Property=FrameworkElement.TagProperty,Value="primary"};
            primary.Setters.Add(new Setter(Control.BackgroundProperty,Accent));primary.Setters.Add(new Setter(Control.BorderBrushProperty,Accent));
            primary.Setters.Add(new Setter(Control.ForegroundProperty,Brushes.White));buttons.Triggers.Add(primary);
            modernResources.Add(typeof(Button),buttons);

            var text=new Style(typeof(TextBox));
            Set(text,Control.BackgroundProperty,BrushOf("#F8FAFE"));Set(text,Control.ForegroundProperty,Ink);
            Set(text,Control.BorderBrushProperty,Edge);Set(text,Control.BorderThicknessProperty,new Thickness(1));
            Set(text,Control.PaddingProperty,new Thickness(8,4,8,4));Set(text,FrameworkElement.MinHeightProperty,31.0);
            Set(text,Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
            modernResources.Add(typeof(TextBox),text);
            var combo=new Style(typeof(ComboBox));
            Set(combo,Control.ForegroundProperty,Ink);Set(combo,Control.BorderBrushProperty,Edge);
            Set(combo,FrameworkElement.MinHeightProperty,32.0);Set(combo,Control.PaddingProperty,new Thickness(8,3,7,3));
            modernResources.Add(typeof(ComboBox),combo);
            var checkbox=new Style(typeof(CheckBox));
            Set(checkbox,Control.ForegroundProperty,Ink);Set(checkbox,FrameworkElement.MarginProperty,new Thickness(0,7,0,5));
            modernResources.Add(typeof(CheckBox),checkbox);
            var subtab=new Style(typeof(TabItem));
            Set(subtab,Control.ForegroundProperty,Ink);Set(subtab,Control.FontWeightProperty,FontWeights.SemiBold);
            Set(subtab,Control.PaddingProperty,new Thickness(10,5,10,5));modernResources.Add(typeof(TabItem),subtab);

            var grid=new Style(typeof(DataGrid));
            Set(grid,Control.BorderBrushProperty,Edge);Set(grid,Control.BorderThicknessProperty,new Thickness(1));
            Set(grid,Control.BackgroundProperty,Brushes.White);Set(grid,Control.ForegroundProperty,Ink);
            Set(grid,DataGrid.RowBackgroundProperty,Brushes.White);
            Set(grid,DataGrid.AlternatingRowBackgroundProperty,BrushOf("#F7F9FE"));
            Set(grid,DataGrid.GridLinesVisibilityProperty,DataGridGridLinesVisibility.Horizontal);
            Set(grid,DataGrid.HorizontalGridLinesBrushProperty,BrushOf("#EDF1F8"));
            Set(grid,DataGrid.RowHeightProperty,29.0);Set(grid,DataGrid.ColumnHeaderHeightProperty,31.0);
            Set(grid,DataGrid.EnableRowVirtualizationProperty,true);
            modernResources.Add(typeof(DataGrid),grid);
            var headers=new Style(typeof(DataGridColumnHeader));
            Set(headers,Control.BackgroundProperty,BrushOf("#EDF3FB"));Set(headers,Control.ForegroundProperty,SecondaryInk);
            Set(headers,Control.FontWeightProperty,FontWeights.SemiBold);Set(headers,Control.PaddingProperty,new Thickness(7,3,7,3));
            Set(headers,Control.BorderBrushProperty,Edge);Set(headers,Control.BorderThicknessProperty,new Thickness(0,0,0,1));
            modernResources.Add(typeof(DataGridColumnHeader),headers);
        }
        void PaintTheme(){
            bool modern=!SystemParameters.HighContrast && (theme.SelectedIndex==2 || theme.SelectedIndex==0 && Environment.OSVersion.Version.Major>=10);
            MakeModernResources();
            if(modern && !Resources.MergedDictionaries.Contains(modernResources))Resources.MergedDictionaries.Add(modernResources);
            if(!modern)Resources.MergedDictionaries.Remove(modernResources);
            Background=modern?BrushOf(Palette.Backdrop):SystemColors.ControlBrush;
            Foreground=modern?Ink:SystemColors.ControlTextBrush;
            FontFamily=new FontFamily("Segoe UI");FontSize=modern?13:12;
            appBar.Background=moduleBar.Background=modern?Brushes.White:SystemColors.ControlBrush;
            appBar.CornerRadius=moduleBar.CornerRadius=new CornerRadius(modern?12:0);
            appBar.BorderBrush=moduleBar.BorderBrush=modern?Edge:SystemColors.ActiveBorderBrush;
            appBar.BorderThickness=moduleBar.BorderThickness=new Thickness(1);
            brandMark.Background=modern?Accent:SystemColors.HighlightBrush;
            brandGlyph.Foreground=modern?Brushes.White:SystemColors.HighlightTextBrush;
            workSubtitle.Foreground=brandCaption.Foreground=modern?SecondaryInk:SystemColors.ControlTextBrush;
            workspaceNotice.Foreground=modern?BrushOf("#9D3156"):SystemColors.ControlTextBrush;
            sectionMarker.Background=modern?Accent:SystemColors.HighlightBrush;
            paletteChoice.IsEnabled=modern;
            tabs.TabStripPlacement=modern?Dock.Left:Dock.Top;
            if(modern){tabs.Template=NavLayout();tabs.ItemContainerStyle=NavItem();}
            else{tabs.ClearValue(Control.TemplateProperty);tabs.ClearValue(ItemsControl.ItemContainerStyleProperty);}
            tabs.Background=modern?Brushes.Transparent:SystemColors.WindowBrush;
            tabs.BorderBrush=modern?Edge:SystemColors.ActiveBorderBrush;
        }
    }
}
