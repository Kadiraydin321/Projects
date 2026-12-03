using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCManager {
    sealed class AccentPalette {
        public string Id {get;}
        public string Title {get;}
        public string Action {get;}
        public string Soft {get;}
        public string Outline {get;}
        public string Backdrop {get;}
        public string SurfaceHover {get;}
        public AccentPalette(string id,string title,string action,string soft,string outline,string backdrop,string surfaceHover){
            Id=id;Title=title;Action=action;Soft=soft;Outline=outline;Backdrop=backdrop;SurfaceHover=surfaceHover;
        }
    }
    sealed partial class Screen {
        static readonly AccentPalette[] Palettes={
            new AccentPalette("ocean","Okyanus","#2456D9","#EAF0FF","#B8CBFF","#EFF4FA","#F1F5FC"),
            new AccentPalette("jade","Zümrüt","#146A55","#E5F6EF","#A5D9C6","#EDF6F4","#F0F8F5"),
            new AccentPalette("iris","Mor","#6838B9","#F0EAFE","#D5C2F6","#F4F0FA","#F7F2FD"),
            new AccentPalette("amber","Kehribar","#9A5008","#FFF1DA","#EDC084","#FBF5ED","#FCF6EC"),
            new AccentPalette("ruby","Bordo","#9D3156","#FBE9F0","#EDB7C9","#FAF0F4","#FCF3F6"),
        };
        readonly ComboBox paletteChoice=new ComboBox{MinWidth=126};
        AccentPalette Palette=>paletteChoice.SelectedItem is ComboBoxItem item&&item.Tag is AccentPalette p?p:Palettes[0];
        void SetUpPalettes(){
            foreach(var p in Palettes){
                var row=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                row.Children.Add(new Ellipse{Width=11,Height=11,Fill=BrushOf(p.Action),Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center});
                row.Children.Add(new TextBlock{Text=p.Title,VerticalAlignment=VerticalAlignment.Center});
                var item=new ComboBoxItem{Content=row,Tag=p};
                System.Windows.Automation.AutomationProperties.SetName(item,p.Title);
                paletteChoice.Items.Add(item);
                if(p.Id==cfg.Accent)paletteChoice.SelectedItem=item;
            }
            if(paletteChoice.SelectedIndex<0)paletteChoice.SelectedIndex=0;
            System.Windows.Automation.AutomationProperties.SetName(paletteChoice,"Renk paleti");
        }
    }
}
