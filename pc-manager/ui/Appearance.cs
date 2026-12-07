using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.ComponentModel;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        ResourceDictionary modernResources=new ResourceDictionary();
        readonly TextBlock workTitle=new TextBlock {FontSize=23,FontWeight=FontWeights.SemiBold};
        readonly TextBlock workSubtitle=new TextBlock {FontSize=13,TextWrapping=TextWrapping.Wrap};
        readonly InlineNotice workspaceNotice=new InlineNotice{FontSize=12}, adminNotice=new InlineNotice{FontSize=12}, themeNotice=new InlineNotice{FontSize=12};
        Border moduleBar, appBar, sectionMarker;
        readonly Grid sectionIcon=new Grid();
        TextBlock brandName, brandCaption;
        string renderedPalette;

        Brush Ink=>BrushOf(Palette.Ink);
        Brush SecondaryInk=>BrushOf(Palette.Muted);
        Brush Edge=>BrushOf(Palette.Edge);
        Brush Accent=>BrushOf(Palette.Accent);
        Brush Surface=>BrushOf(Palette.Surface);
        Brush PaleBlue=>BrushOf(Palette.Soft);
        Brush FocusInk=>BrushOf(Palette.Focus);
        Brush QuietInk=>BrushOf(Palette.QuietInk);
        Brush QuietSurface=>BrushOf(Palette.QuietSurface);
        static Brush BrushOf(string hex){
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;
        }
        static void Set(Style style, DependencyProperty property, object value){style.Setters.Add(new Setter(property,value));}
        static void BindTemplate(FrameworkElementFactory e,DependencyProperty target,string source){
            e.SetBinding(target,new Binding(source){RelativeSource=RelativeSource.TemplatedParent});
        }
        void BuildChrome(){
            var app=new DockPanel {LastChildFill=true};
            theme.SelectedIndex=cfg.Appearance=="dark"?1:0;
            theme.Margin=new Thickness(0);theme.MinWidth=112;
            theme.VerticalAlignment=VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(theme,"Uygulama teması");
            var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            SetupAdminButton();
            var access=new Grid{VerticalAlignment=VerticalAlignment.Center};
            access.Children.Add(adminButton);access.Children.Add(adminStateChip);
            var accessGroup=new StackPanel{MaxWidth=205};
            accessGroup.Children.Add(access);accessGroup.Children.Add(adminNotice);
            controls.Children.Add(accessGroup);
            var separator=new Border{Width=1,Height=25,Margin=new Thickness(13,0,13,0),VerticalAlignment=VerticalAlignment.Center};
            separator.SetResourceReference(Border.BackgroundProperty,"PingEdge");controls.Children.Add(separator);
            var themeLabel=new TextBlock{Text="Tema",VerticalAlignment=VerticalAlignment.Center,FontSize=12,
                FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,8,0)};
            themeLabel.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");
            var themeRow=new StackPanel{Orientation=Orientation.Horizontal};
            themeRow.Children.Add(themeLabel);themeRow.Children.Add(theme);
            var themeGroup=new StackPanel{MaxWidth=185};
            themeGroup.Children.Add(themeRow);themeGroup.Children.Add(themeNotice);
            controls.Children.Add(themeGroup);
            DockPanel.SetDock(controls,Dock.Right);app.Children.Add(controls);

            var brand=new StackPanel {Orientation=Orientation.Horizontal};
            brand.Children.Add(new Image{Source=Icon,Width=44,Height=44,Margin=new Thickness(0,0,11,0),VerticalAlignment=VerticalAlignment.Center});
            var brandWords=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            brandName=new TextBlock {Text="PC Manager",FontSize=19,FontWeight=FontWeights.Bold};
            brandCaption=new TextBlock {Text="Ağ ve cihaz araçları",FontSize=11,Margin=new Thickness(0,2,0,0)};
            brandWords.Children.Add(brandName);brandWords.Children.Add(brandCaption);brand.Children.Add(brandWords);app.Children.Add(brand);
            appBar=new Border {Padding=new Thickness(15,8,15,8),Margin=new Thickness(0,0,0,10),Child=app};
            DockPanel.SetDock(appBar,Dock.Top);root.Children.Add(appBar);

            var statusBanner=BuildFirewallBanner();
            DockPanel.SetDock(statusBanner,Dock.Top);root.Children.Add(statusBanner);

            var page=new StackPanel();page.Children.Add(workTitle);
            workSubtitle.Margin=new Thickness(0,4,0,0);page.Children.Add(workSubtitle);
            page.Children.Add(workspaceNotice);
            var hero=new DockPanel();
            sectionMarker=new Border{Width=42,Height=42,VerticalAlignment=VerticalAlignment.Top,
                CornerRadius=new CornerRadius(11),Margin=new Thickness(0,1,13,0),Child=sectionIcon};
            DockPanel.SetDock(sectionMarker,Dock.Left);hero.Children.Add(sectionMarker);hero.Children.Add(page);
            moduleBar=new Border {Padding=new Thickness(15,8,15,9),Margin=new Thickness(0,0,0,9),Child=hero};
            DockPanel.SetDock(moduleBar,Dock.Top);root.Children.Add(moduleBar);
            root.Children.Add(tabs);
            SystemParameters.StaticPropertyChanged+=SystemAppearanceChanged;
            Closed+=(s,e)=>SystemParameters.StaticPropertyChanged-=SystemAppearanceChanged;
            SetSectionCopy();
        }
        void SystemAppearanceChanged(object sender,PropertyChangedEventArgs e){
            if(e.PropertyName==nameof(SystemParameters.HighContrast))
                Dispatcher.BeginInvoke(new Action(()=>{if(!closing)PaintTheme();}));
        }
        void SetSectionCopy(){
            var m=ActiveModule;
            workTitle.Text=m?.Title??"PC Manager";
            sectionIcon.Children.Clear();
            var icon=WorkspaceIcon(m?.Id,21);
            icon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"PingAccent");
            sectionIcon.Children.Add(icon);
            workSubtitle.Text=m?.Summary??"Windows araçları";
            workspaceNotice.Text="";
        }
        ControlTemplate SoftButtonTemplate(){
            var border=new FrameworkElementFactory(typeof(Border),"Shell");
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            BindTemplate(border,Border.BackgroundProperty,"Background");BindTemplate(border,Border.BorderBrushProperty,"BorderBrush");
            BindTemplate(border,Border.BorderThicknessProperty,"BorderThickness");BindTemplate(border,Border.PaddingProperty,"Padding");
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));
            BindTemplate(cp,TextElement.ForegroundProperty,"Foreground");
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);
            BindTemplate(cp,FrameworkElement.HorizontalAlignmentProperty,"HorizontalContentAlignment");
            BindTemplate(cp,FrameworkElement.VerticalAlignmentProperty,"VerticalContentAlignment");
            border.AppendChild(cp);
            var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Border.BorderBrushProperty,FocusInk,"Shell"));template.Triggers.Add(hover);
            var down=new Trigger{Property=ButtonBase.IsPressedProperty,Value=true};
            down.Setters.Add(new Setter(Border.BorderBrushProperty,FocusInk,"Shell"));template.Triggers.Add(down);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Border.BorderBrushProperty,FocusInk,"Shell"));template.Triggers.Add(focus);
            return template;
        }
        Style NavItem(bool rail=true){
            var style=new Style(typeof(TabItem));
            Set(style,Control.FontSizeProperty,13.0);Set(style,Control.FontWeightProperty,FontWeights.SemiBold);
            Set(style,Control.ForegroundProperty,Ink);Set(style,Control.BackgroundProperty,Brushes.Transparent);
            Set(style,Control.BorderBrushProperty,Brushes.Transparent);Set(style,Control.BorderThicknessProperty,new Thickness(1));
            Set(style,Control.PaddingProperty,(rail?new Thickness(11,6,7,6):new Thickness(13,5,13,5)));
            Set(style,FrameworkElement.MinHeightProperty,33.0);Set(style,FrameworkElement.MarginProperty,rail?new Thickness(0,0,0,3):new Thickness(0,0,5,4));
            if(rail)Set(style,FrameworkElement.WidthProperty,178.0);
            var border=new FrameworkElementFactory(typeof(Border),"TabShell");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
            BindTemplate(border,Border.BackgroundProperty,"Background");BindTemplate(border,Border.PaddingProperty,"Padding");
            BindTemplate(border,Border.BorderBrushProperty,"BorderBrush");BindTemplate(border,Border.BorderThicknessProperty,"BorderThickness");
            var label=new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(ContentPresenter.ContentSourceProperty,"Header");label.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);
            BindTemplate(label,TextElement.ForegroundProperty,"Foreground");
            label.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            label.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
            border.AppendChild(label);
            var template=new ControlTemplate(typeof(TabItem));
            if(rail){
                var groupLayout=new FrameworkElementFactory(typeof(StackPanel));
                var groupTitle=new FrameworkElementFactory(typeof(TextBlock),"GroupCaption");
                groupTitle.SetBinding(TextBlock.TextProperty,new Binding("Tag.Group"){
                    RelativeSource=RelativeSource.TemplatedParent,TargetNullValue=""});
                groupTitle.SetValue(TextBlock.FontSizeProperty,10.0);
                groupTitle.SetValue(TextBlock.FontWeightProperty,FontWeights.Bold);
                groupTitle.SetValue(TextBlock.ForegroundProperty,SecondaryInk);
                groupTitle.SetValue(FrameworkElement.MarginProperty,new Thickness(10,8,0,4));
                groupLayout.AppendChild(groupTitle);groupLayout.AppendChild(border);template.VisualTree=groupLayout;
                var ungrouped=new Trigger{Property=TextBlock.TextProperty,SourceName="GroupCaption",Value=""};
                ungrouped.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed,"GroupCaption"));
                template.Triggers.Add(ungrouped);
            }else template.VisualTree=border;
            Set(style,Control.TemplateProperty,template);
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Control.BackgroundProperty,BrushOf(Palette.Hover)));style.Triggers.Add(hover);
            var selected=new Trigger{Property=TabItem.IsSelectedProperty,Value=true};
            selected.Setters.Add(new Setter(Control.BackgroundProperty,PaleBlue));selected.Setters.Add(new Setter(Control.BorderBrushProperty,Edge));
            selected.Setters.Add(new Setter(Control.ForegroundProperty,Accent));
            if(rail){
                selected.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(3,1,1,1)));
                selected.Setters.Add(new Setter(Control.BorderBrushProperty,Accent));
                selected.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(9,6,7,6)));
            }
            style.Triggers.Add(selected);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Control.BorderBrushProperty,FocusInk));style.Triggers.Add(focus);
            var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
            disabled.Setters.Add(new Setter(Control.ForegroundProperty,QuietInk));style.Triggers.Add(disabled);
            return style;
        }
        ControlTemplate NavLayout(){
            var layout=new FrameworkElementFactory(typeof(DockPanel));
            layout.SetValue(DockPanel.LastChildFillProperty,true);
            var rail=new FrameworkElementFactory(typeof(Border));
            rail.SetValue(DockPanel.DockProperty,Dock.Left);
            rail.SetValue(Border.PaddingProperty,new Thickness(9,11,9,11));
            rail.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,14,0));
            rail.SetValue(Border.BackgroundProperty,Surface);rail.SetValue(Border.BorderBrushProperty,Edge);
            rail.SetValue(Border.BorderThicknessProperty,new Thickness(1));rail.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
            var list=new FrameworkElementFactory(typeof(TabPanel),"HeaderPanel");
            list.SetValue(Panel.IsItemsHostProperty,true);list.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Top);
            var railStack=new FrameworkElementFactory(typeof(DockPanel));
            var title=new FrameworkElementFactory(typeof(TextBlock));
            title.SetValue(TextBlock.TextProperty,"Çalışma alanı");title.SetValue(TextBlock.FontSizeProperty,13.0);
            title.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);title.SetValue(TextBlock.ForegroundProperty,SecondaryInk);
            title.SetValue(FrameworkElement.MarginProperty,new Thickness(10,0,0,8));
            title.SetValue(DockPanel.DockProperty,Dock.Top);
            railStack.AppendChild(title);
            var navScroll=new FrameworkElementFactory(typeof(ScrollViewer));
            navScroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);
            navScroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
            navScroll.SetValue(ScrollViewer.CanContentScrollProperty,false);
            navScroll.AppendChild(list);railStack.AppendChild(navScroll);
            rail.AppendChild(railStack);layout.AppendChild(rail);
            var card=new FrameworkElementFactory(typeof(Border));
            card.SetValue(Border.BackgroundProperty,Surface);card.SetValue(Border.BorderBrushProperty,Edge);
            card.SetValue(Border.BorderThicknessProperty,new Thickness(1));card.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
            var content=new FrameworkElementFactory(typeof(ContentPresenter),"PART_SelectedContentHost");
            content.SetValue(ContentPresenter.ContentSourceProperty,"SelectedContent");
            content.SetValue(TextElement.ForegroundProperty,Ink);
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Stretch);
            card.AppendChild(content);layout.AppendChild(card);
            return new ControlTemplate(typeof(TabControl)){VisualTree=layout};
        }
        ControlTemplate ComboTemplate(){
            var rootBox=new FrameworkElementFactory(typeof(Grid));
            var border=new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            border.SetValue(Border.BorderThicknessProperty,new Thickness(1));BindTemplate(border,Border.BorderBrushProperty,"BorderBrush");
            BindTemplate(border,Border.BackgroundProperty,"Background");
            var contents=new FrameworkElementFactory(typeof(DockPanel));
            contents.SetValue(FrameworkElement.MarginProperty,new Thickness(9,0,8,0));
            var arrow=new FrameworkElementFactory(typeof(TextBlock));
            arrow.SetValue(TextBlock.TextProperty,"▾");BindTemplate(arrow,TextBlock.ForegroundProperty,"Foreground");
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);arrow.SetValue(DockPanel.DockProperty,Dock.Right);
            var value=new FrameworkElementFactory(typeof(ContentPresenter));
            value.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,8,0));value.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            BindTemplate(value,ContentPresenter.ContentProperty,"SelectionBoxItem");BindTemplate(value,ContentPresenter.ContentTemplateProperty,"SelectionBoxItemTemplate");
            BindTemplate(value,ContentPresenter.ContentTemplateSelectorProperty,"ItemTemplateSelector");
            BindTemplate(value,ContentPresenter.ContentStringFormatProperty,"SelectionBoxItemStringFormat");
            BindTemplate(value,TextElement.ForegroundProperty,"Foreground");
            contents.AppendChild(arrow);contents.AppendChild(value);border.AppendChild(contents);rootBox.AppendChild(border);
            var hit=new FrameworkElementFactory(typeof(ToggleButton));
            var hitBg=new FrameworkElementFactory(typeof(Border));hitBg.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            hit.SetValue(Control.TemplateProperty,new ControlTemplate(typeof(ToggleButton)){VisualTree=hitBg});
            hit.SetValue(UIElement.FocusableProperty,false);hit.SetValue(ButtonBase.ClickModeProperty,ClickMode.Press);
            hit.SetBinding(ToggleButton.IsCheckedProperty,new Binding("IsDropDownOpen"){RelativeSource=RelativeSource.TemplatedParent,Mode=BindingMode.TwoWay});
            rootBox.AppendChild(hit);
            var popup=new FrameworkElementFactory(typeof(Popup),"PART_Popup");
            popup.SetValue(Popup.PlacementProperty,PlacementMode.Bottom);popup.SetValue(Popup.StaysOpenProperty,false);
            popup.SetBinding(Popup.IsOpenProperty,new Binding("IsDropDownOpen"){RelativeSource=RelativeSource.TemplatedParent,Mode=BindingMode.TwoWay});
            popup.SetBinding(Popup.PlacementTargetProperty,new Binding{RelativeSource=RelativeSource.TemplatedParent});
            var flyout=new FrameworkElementFactory(typeof(Border));
            flyout.SetValue(Border.BackgroundProperty,Surface);flyout.SetValue(Border.BorderBrushProperty,Edge);
            flyout.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            BindTemplate(flyout,FrameworkElement.MinWidthProperty,"ActualWidth");
            var scroll=new FrameworkElementFactory(typeof(ScrollViewer));scroll.SetValue(FrameworkElement.MaxHeightProperty,290.0);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);
            scroll.SetBinding(ScrollViewer.CanContentScrollProperty,new Binding{
                Path=new PropertyPath("(0)",ScrollViewer.CanContentScrollProperty),RelativeSource=RelativeSource.TemplatedParent});
            scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            flyout.AppendChild(scroll);popup.AppendChild(flyout);rootBox.AppendChild(popup);
            return new ControlTemplate(typeof(ComboBox)){VisualTree=rootBox};
        }
        // A local template keeps both toggle chrome and nested content on the app palette.
        // Other ExpandDirection values continue to use the native WPF template.
        ControlTemplate DownExpanderTemplate(){
            var frame=new FrameworkElementFactory(typeof(StackPanel));
            BindTemplate(frame,TextElement.ForegroundProperty,"Foreground");
            var toggle=new FrameworkElementFactory(typeof(ToggleButton),"HeaderToggle");
            toggle.SetValue(FrameworkElement.MinHeightProperty,32.0);
            BindTemplate(toggle,Control.ForegroundProperty,"Foreground");
            toggle.SetBinding(ToggleButton.IsCheckedProperty,new Binding("IsExpanded"){
                RelativeSource=RelativeSource.TemplatedParent,Mode=BindingMode.TwoWay});
            toggle.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,new Binding("Header"){
                RelativeSource=RelativeSource.TemplatedParent});
            var headerFrame=new FrameworkElementFactory(typeof(Border),"HeaderFrame");
            headerFrame.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));
            headerFrame.SetValue(Border.BackgroundProperty,BrushOf(Palette.Hover));
            headerFrame.SetValue(Border.BorderBrushProperty,Edge);
            headerFrame.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            headerFrame.SetValue(Border.PaddingProperty,new Thickness(9,5,8,5));
            var headerLayout=new FrameworkElementFactory(typeof(DockPanel));
            var arrow=new FrameworkElementFactory(typeof(TextBlock),"Chevron");
            arrow.SetValue(TextBlock.TextProperty,"›");
            arrow.SetValue(TextBlock.FontSizeProperty,17.0);
            arrow.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.WidthProperty,18.0);
            arrow.SetValue(DockPanel.DockProperty,Dock.Left);
            BindTemplate(arrow,TextBlock.ForegroundProperty,"Foreground");
            headerLayout.AppendChild(arrow);
            var header=new FrameworkElementFactory(typeof(ContentPresenter));
            var expander=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(Expander),1);
            header.SetBinding(ContentPresenter.ContentProperty,new Binding("Header"){RelativeSource=expander});
            header.SetBinding(ContentPresenter.ContentTemplateProperty,new Binding("HeaderTemplate"){RelativeSource=expander});
            header.SetBinding(ContentPresenter.ContentTemplateSelectorProperty,new Binding("HeaderTemplateSelector"){RelativeSource=expander});
            BindTemplate(header,TextElement.ForegroundProperty,"Foreground");
            header.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);
            header.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            headerLayout.AppendChild(header);headerFrame.AppendChild(headerLayout);
            var headerTemplate=new ControlTemplate(typeof(ToggleButton)){VisualTree=headerFrame};
            var expanded=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};
            expanded.Setters.Add(new Setter(TextBlock.TextProperty,"⌄","Chevron"));
            expanded.Setters.Add(new Setter(Border.BackgroundProperty,PaleBlue,"HeaderFrame"));
            headerTemplate.Triggers.Add(expanded);
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Border.BorderBrushProperty,FocusInk,"HeaderFrame"));headerTemplate.Triggers.Add(focus);
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Border.BorderBrushProperty,FocusInk,"HeaderFrame"));headerTemplate.Triggers.Add(hover);
            toggle.SetValue(Control.TemplateProperty,headerTemplate);frame.AppendChild(toggle);

            var body=new FrameworkElementFactory(typeof(ContentPresenter),"ExpandSite");
            body.SetValue(FrameworkElement.MarginProperty,new Thickness(0,5,0,0));
            body.SetValue(UIElement.VisibilityProperty,Visibility.Collapsed);
            body.SetValue(ContentPresenter.ContentSourceProperty,"Content");
            BindTemplate(body,TextElement.ForegroundProperty,"Foreground");
            frame.AppendChild(body);
            var template=new ControlTemplate(typeof(Expander)){VisualTree=frame};
            var opened=new Trigger{Property=Expander.IsExpandedProperty,Value=true};
            opened.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"ExpandSite"));template.Triggers.Add(opened);
            return template;
        }
        void ApplyReadableStates(Style style,bool fillDisabled=true){
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusWithinProperty,Value=true};
            focus.Setters.Add(new Setter(Control.BorderBrushProperty,FocusInk));style.Triggers.Add(focus);
            var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
            disabled.Setters.Add(new Setter(Control.ForegroundProperty,QuietInk));
            if(fillDisabled)disabled.Setters.Add(new Setter(Control.BackgroundProperty,QuietSurface));
            disabled.Setters.Add(new Setter(Control.BorderBrushProperty,Edge));style.Triggers.Add(disabled);
        }
        void MakeModernResources(){
            if(renderedPalette==Palette.Id)return;
            Resources.MergedDictionaries.Remove(modernResources);
            modernResources=new ResourceDictionary();
            renderedPalette=Palette.Id;
            var buttons=new Style(typeof(Button));
            Set(buttons,Control.TemplateProperty,SoftButtonTemplate());
            Set(buttons,Control.BackgroundProperty,BrushOf(Palette.Hover));Set(buttons,Control.BorderBrushProperty,Edge);
            Set(buttons,Control.ForegroundProperty,Ink);Set(buttons,Control.BorderThicknessProperty,new Thickness(1));
            Set(buttons,Control.PaddingProperty,new Thickness(13,5,13,5));
            Set(buttons,Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Center);
            Set(buttons,Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
            Set(buttons,FrameworkElement.MinHeightProperty,32.0);Set(buttons,Control.FontWeightProperty,FontWeights.SemiBold);
            var primary=new Trigger{Property=FrameworkElement.TagProperty,Value="primary"};
            primary.Setters.Add(new Setter(Control.BackgroundProperty,BrushOf(Palette.Primary)));primary.Setters.Add(new Setter(Control.BorderBrushProperty,BrushOf(Palette.Primary)));
            primary.Setters.Add(new Setter(Control.ForegroundProperty,BrushOf(Palette.PrimaryText)));buttons.Triggers.Add(primary);
            var lanPrimary=new Trigger{Property=FrameworkElement.TagProperty,Value="lan-primary"};
            var lanColor=BrushOf(Palette.Id=="dark"?"#87E0C5":"#086657");
            lanPrimary.Setters.Add(new Setter(Control.BackgroundProperty,lanColor));
            lanPrimary.Setters.Add(new Setter(Control.BorderBrushProperty,lanColor));
            lanPrimary.Setters.Add(new Setter(Control.ForegroundProperty,BrushOf(Palette.Id=="dark"?"#102C28":"#FFFFFF")));
            buttons.Triggers.Add(lanPrimary);
            ApplyReadableStates(buttons);
            modernResources.Add(typeof(Button),buttons);

            var text=new Style(typeof(TextBox));
            Set(text,Control.BackgroundProperty,BrushOf(Palette.Input));Set(text,Control.ForegroundProperty,Ink);
            Set(text,Control.BorderBrushProperty,Edge);Set(text,Control.BorderThicknessProperty,new Thickness(1));
            Set(text,Control.PaddingProperty,new Thickness(8,4,8,4));Set(text,FrameworkElement.MinHeightProperty,31.0);
            Set(text,Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
            ApplyReadableStates(text);modernResources.Add(typeof(TextBox),text);
            var password=new Style(typeof(PasswordBox));
            Set(password,Control.BackgroundProperty,BrushOf(Palette.Input));Set(password,Control.ForegroundProperty,Ink);
            Set(password,Control.BorderBrushProperty,Edge);Set(password,Control.BorderThicknessProperty,new Thickness(1));
            Set(password,Control.PaddingProperty,new Thickness(8,4,8,4));Set(password,FrameworkElement.MinHeightProperty,31.0);
            Set(password,Control.VerticalContentAlignmentProperty,VerticalAlignment.Center);
            ApplyReadableStates(password);modernResources.Add(typeof(PasswordBox),password);
            var combo=new Style(typeof(ComboBox));
            Set(combo,Control.ForegroundProperty,Ink);Set(combo,Control.BorderBrushProperty,Edge);
            Set(combo,Control.BackgroundProperty,BrushOf(Palette.Input));
            var nonEdit=new Trigger{Property=ComboBox.IsEditableProperty,Value=false};
            nonEdit.Setters.Add(new Setter(Control.TemplateProperty,ComboTemplate()));combo.Triggers.Add(nonEdit);
            Set(combo,FrameworkElement.MinHeightProperty,32.0);Set(combo,Control.PaddingProperty,new Thickness(8,3,7,3));
            ApplyReadableStates(combo);modernResources.Add(typeof(ComboBox),combo);
            var checkbox=new Style(typeof(CheckBox));
            Set(checkbox,Control.ForegroundProperty,Ink);Set(checkbox,FrameworkElement.MarginProperty,new Thickness(0,7,0,5));
            ApplyReadableStates(checkbox,false);modernResources.Add(typeof(CheckBox),checkbox);
            var expanderStyle=new Style(typeof(Expander));
            Set(expanderStyle,Control.ForegroundProperty,Ink);
            Set(expanderStyle,Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch);
            var down=new Trigger{Property=Expander.ExpandDirectionProperty,Value=ExpandDirection.Down};
            down.Setters.Add(new Setter(Control.TemplateProperty,DownExpanderTemplate()));expanderStyle.Triggers.Add(down);
            ApplyReadableStates(expanderStyle,false);modernResources.Add(typeof(Expander),expanderStyle);
            var labelStyle=new Style(typeof(Label));
            Set(labelStyle,Control.ForegroundProperty,Ink);ApplyReadableStates(labelStyle,false);modernResources.Add(typeof(Label),labelStyle);
            var tip=new Style(typeof(ToolTip));
            Set(tip,Control.ForegroundProperty,Ink);Set(tip,Control.BackgroundProperty,Surface);
            Set(tip,Control.BorderBrushProperty,FocusInk);modernResources.Add(typeof(ToolTip),tip);
            modernResources.Add(typeof(TabItem),NavItem(false));
            var inner=new Style(typeof(TabControl));Set(inner,Control.BackgroundProperty,Surface);Set(inner,Control.BorderBrushProperty,Edge);
            modernResources.Add(typeof(TabControl),inner);
            var item=new Style(typeof(ComboBoxItem));Set(item,Control.ForegroundProperty,Ink);Set(item,Control.BackgroundProperty,Surface);
            Set(item,Control.PaddingProperty,new Thickness(8,5,8,5));
            var hi=new Trigger{Property=ComboBoxItem.IsHighlightedProperty,Value=true};
            hi.Setters.Add(new Setter(Control.BackgroundProperty,PaleBlue));item.Triggers.Add(hi);
            modernResources.Add(typeof(ComboBoxItem),item);
            var listbox=new Style(typeof(ListBox));Set(listbox,Control.BackgroundProperty,Surface);
            Set(listbox,Control.ForegroundProperty,Ink);Set(listbox,Control.BorderBrushProperty,Edge);modernResources.Add(typeof(ListBox),listbox);
            modernResources.Add("PingInk",Ink);
            modernResources.Add("NavText",Ink);
            modernResources.Add("NavSelectedText",Accent);
            modernResources.Add("LanSoft",BrushOf(Palette.Id=="dark"?"#163C38":"#E3F6EF"));
            modernResources.Add("LanInk",BrushOf(Palette.Id=="dark"?"#A5F3D7":"#086657"));
            modernResources.Add("PingAccent",Accent);modernResources.Add("PingSoft",PaleBlue);
            modernResources.Add("PingEdge",Edge);modernResources.Add("PingMuted",SecondaryInk);
            modernResources.Add("PingGood",BrushOf(Palette.Good));modernResources.Add("CompareNew",BrushOf(Palette.Good));
            modernResources.Add("PingBad",BrushOf(Palette.Bad));modernResources.Add("CompareOld",BrushOf(Palette.Bad));
            bool dark=Palette.Id=="dark";
            modernResources.Add("FirewallAlertBackground",BrushOf(dark?"#451A23":"#FEE5E6"));
            modernResources.Add("FirewallAlertStroke",BrushOf(dark?"#FF96A2":"#AA2132"));
            modernResources.Add("FirewallAlertText",BrushOf(dark?"#FFD0D6":"#801724"));

            var grid=new Style(typeof(DataGrid));
            Set(grid,Control.BorderBrushProperty,Edge);Set(grid,Control.BorderThicknessProperty,new Thickness(1));
            Set(grid,Control.BackgroundProperty,Surface);Set(grid,Control.ForegroundProperty,Ink);
            Set(grid,DataGrid.RowBackgroundProperty,Surface);
            Set(grid,DataGrid.AlternatingRowBackgroundProperty,BrushOf(Palette.AltRow));
            Set(grid,DataGrid.GridLinesVisibilityProperty,DataGridGridLinesVisibility.Horizontal);
            Set(grid,DataGrid.HorizontalGridLinesBrushProperty,BrushOf(Palette.GridLine));
            Set(grid,DataGrid.RowHeightProperty,29.0);Set(grid,DataGrid.ColumnHeaderHeightProperty,31.0);
            Set(grid,DataGrid.EnableRowVirtualizationProperty,true);
            modernResources.Add(typeof(DataGrid),grid);
            var headers=new Style(typeof(DataGridColumnHeader));
            Set(headers,Control.BackgroundProperty,BrushOf(Palette.Header));Set(headers,Control.ForegroundProperty,SecondaryInk);
            Set(headers,Control.FontWeightProperty,FontWeights.SemiBold);Set(headers,Control.PaddingProperty,new Thickness(7,3,7,3));
            Set(headers,Control.BorderBrushProperty,Edge);Set(headers,Control.BorderThicknessProperty,new Thickness(0,0,0,1));
            modernResources.Add(typeof(DataGridColumnHeader),headers);
        }
        void PaintTheme(){
            bool modern=!SystemParameters.HighContrast;
            MakeModernResources();
            if(modern && !Resources.MergedDictionaries.Contains(modernResources))Resources.MergedDictionaries.Add(modernResources);
            if(!modern)Resources.MergedDictionaries.Remove(modernResources);
            Background=modern?BrushOf(Palette.Backdrop):SystemColors.ControlBrush;
            Foreground=modern?Ink:SystemColors.ControlTextBrush;
            FontFamily=new FontFamily("Segoe UI");FontSize=modern?13:12;
            appBar.Background=moduleBar.Background=modern?Surface:SystemColors.ControlBrush;
            appBar.CornerRadius=moduleBar.CornerRadius=new CornerRadius(modern?12:0);
            appBar.BorderBrush=moduleBar.BorderBrush=modern?Edge:SystemColors.ActiveBorderBrush;
            appBar.BorderThickness=moduleBar.BorderThickness=new Thickness(1);
            workSubtitle.Foreground=brandCaption.Foreground=modern?SecondaryInk:SystemColors.ControlTextBrush;
            sectionMarker.Background=modern?PaleBlue:SystemColors.WindowBrush;
            theme.IsEnabled=modern;
            foreach(string key in new[]{"PingInk","PingGood","CompareNew","PingBad","CompareOld","PingAccent","PingMuted","PingSoft","PingEdge","LanSoft","LanInk","NavText","NavSelectedText"}){
                if(modern)Resources.Remove(key);else Resources[key]=(key=="PingSoft"||key=="LanSoft")?SystemColors.WindowBrush:key=="PingEdge"?SystemColors.ActiveBorderBrush:SystemColors.WindowTextBrush;
            }
            foreach(string key in new[]{"FirewallAlertBackground","FirewallAlertStroke","FirewallAlertText"}){
                if(modern)Resources.Remove(key);
                else Resources[key]=key=="FirewallAlertBackground"?SystemColors.WindowBrush:
                    key=="FirewallAlertStroke"?SystemColors.HighlightBrush:SystemColors.WindowTextBrush;
            }
            tabs.TabStripPlacement=Dock.Left;
            if(modern){
                tabs.Template=NavLayout();
                var navStyle=NavItem();
                foreach(TabItem tab in tabs.Items)tab.Style=navStyle;
            }else{
                tabs.ClearValue(Control.TemplateProperty);
                foreach(TabItem tab in tabs.Items)tab.ClearValue(FrameworkElement.StyleProperty);
            }
            tabs.Background=modern?Brushes.Transparent:SystemColors.WindowBrush;
            tabs.BorderBrush=modern?Edge:SystemColors.ActiveBorderBrush;
        }
    }
}
