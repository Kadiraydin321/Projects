using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;

namespace PCManager {
    // Virtualized cells rebuild only when assigned a new row. One Run per color
    // span, not a visual per byte; resource references follow theme changes.
    sealed class HexByteColumn : DataGridColumn {
        readonly bool left;
        readonly Action<HexRow,int> picked;
        internal HexByteColumn(string title,bool left,Action<HexRow,int> picked){
            this.left=left;this.picked=picked;
            Header=title;MinWidth=266;CanUserSort=false;
            Width=new DataGridLength(2,DataGridLengthUnitType.Star);
        }
        protected override FrameworkElement GenerateElement(DataGridCell cell,object item){
            var block=new HexByteText(left);
            block.BytePicked=picked;
            block.SetBinding(HexByteText.RowProperty,new Binding());
            return block;
        }
        protected override FrameworkElement GenerateEditingElement(DataGridCell cell,object item)=>GenerateElement(cell,item);
    }

    sealed class HexByteText : TextBlock {
        readonly bool left;
        internal Action<HexRow,int> BytePicked{get;set;}
        internal static readonly DependencyProperty RowProperty=DependencyProperty.Register("Row",typeof(HexRow),typeof(HexByteText),
            new PropertyMetadata(null,(owner,e)=>((HexByteText)owner).Paint(e.NewValue as HexRow)));
        internal HexByteText(bool left){
            this.left=left;
            FontFamily=new FontFamily("Consolas");FontSize=11;
            Margin=new Thickness(4,2,4,2);TextTrimming=TextTrimming.CharacterEllipsis;
        }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e){
            base.OnPreviewMouseLeftButtonDown(e);
            if(BytePicked==null||!(GetValue(RowProperty) is HexRow row))return;
            int index=ByteAtPoint(e.GetPosition(this));
            if(index<0||index>=row.Marks.Length)return;
            e.Handled=true;BytePicked(row,index);
        }
        internal int ByteAtPoint(Point point){
            int start=0;bool hex=true;
            foreach(Inline inline in Inlines){
                if(inline is LineBreak){hex=false;start=0;continue;}
                if(!(inline is Run run))continue;
                string text=run.Text;
                for(int i=0;i<text.Length;i++){
                    // Separator spaces are not bytes; spaces on the ASCII line are.
                    if(hex&&(start+i)%5==4)continue;
                    var current=run.ContentStart.GetPositionAtOffset(i,LogicalDirection.Forward);
                    var next=run.ContentStart.GetPositionAtOffset(i+1,LogicalDirection.Backward);
                    if(current==null||next==null)continue;
                    Rect lead=current.GetCharacterRect(LogicalDirection.Forward);
                    Rect trail=next.GetCharacterRect(LogicalDirection.Backward);
                    if(!lead.IsEmpty&&!trail.IsEmpty&&point.X>=lead.X&&point.X<trail.X&&point.Y>=lead.Top&&point.Y<lead.Bottom)
                        return hex?((start+i)/5)*2+((start+i)%5)/2:start+i;
                }
                start+=text.Length;
            }
            return -1;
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
                            if(i%2==1&&i+1<mask.Length)text.Append(' ');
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
            ToolTip="Bayta tıkla, A ve B değerlerini gör.";
        }
    }
}
