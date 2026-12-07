using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace PCManager {
    // Virtualized cells rebuild only when assigned a new row. One Run per color
    // span, not a visual per byte; resource references follow theme changes.
    sealed class HexByteColumn : DataGridColumn {
        readonly bool left;
        internal HexByteColumn(string title,bool left){
            this.left=left;
            Header=title;MinWidth=360;CanUserSort=false;
            Width=new DataGridLength(2,DataGridLengthUnitType.Star);
        }
        protected override FrameworkElement GenerateElement(DataGridCell cell,object item){
            var block=new HexByteText(left);
            block.SetBinding(HexByteText.RowProperty,new Binding());
            return block;
        }
        protected override FrameworkElement GenerateEditingElement(DataGridCell cell,object item)=>GenerateElement(cell,item);
    }

    sealed class HexByteText : TextBlock {
        readonly bool left;
        internal static readonly DependencyProperty RowProperty=DependencyProperty.Register("Row",typeof(HexRow),typeof(HexByteText),
            new PropertyMetadata(null,(owner,e)=>((HexByteText)owner).Paint(e.NewValue as HexRow)));
        internal HexByteText(bool left){
            this.left=left;
            FontFamily=new FontFamily("Consolas");FontSize=12;
            Margin=new Thickness(4,2,4,2);TextTrimming=TextTrimming.CharacterEllipsis;
        }
        void Paint(HexRow row){
            Inlines.Clear();ToolTip=null;
            if(row==null)return;
            string ascii=(left?row.AsciiA:row.AsciiB)??"";
            string bytes=(left?row.BytesA:row.BytesB)??"";
            string mask=row.Marks??"";
            if(mask.Length==0)return;
            var text=new StringBuilder();
            for(int line=0;line<2;line++){
                if(line==1)Inlines.Add(new LineBreak());
                int start=0;
                while(start<mask.Length){
                    bool changed=mask[start]=='^';
                    int stop=start+1;
                    while(stop<mask.Length&&(mask[stop]=='^')==changed)stop++;
                    text.Clear();
                    for(int i=start;i<stop;i++){
                        if(line==0){
                            int at=i*3;
                            text.Append(i<ascii.Length&&at+2<=bytes.Length?bytes.Substring(at,2):"--");
                            if(i+1<mask.Length)text.Append(' ');
                        }else text.Append(i<ascii.Length?ascii[i]:'–');
                    }
                    var run=new Run(text.ToString());
                    if(changed){
                        run.SetResourceReference(TextElement.ForegroundProperty,"HexDiffInk");
                        run.SetResourceReference(TextElement.BackgroundProperty,"HexDiffSurface");
                        run.FontWeight=FontWeights.Bold;
                    }
                    Inlines.Add(run);
                    start=stop;
                }
            }
            ToolTip=Text;
        }
    }
}
