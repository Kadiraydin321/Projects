using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PCManager {
    internal static class ComparisonEngine {
        const int Width=16, BlockSize=65536;
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");
        static readonly Encoding Utf8Strict=new UTF8Encoding(false,true);

        internal sealed class FolderResult {
            internal readonly List<FolderRow> Rows=new List<FolderRow>();
            internal int Failures,Skipped;
        }
        internal sealed class FileResult {
            internal long SizeA,SizeB,Differences,DifferenceRuns,First=-1,Last=-1;
            internal DateTime StampA,StampB;
            internal readonly List<DiffRow> Text=new List<DiffRow>();
            internal bool TextAvailable,TextLimitReached,TextAlignmentApproximate;
        }
        sealed class Tree {
            internal readonly Dictionary<string,List<Item>> Items=new Dictionary<string,List<Item>>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Unknown=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal int Failures,Skipped;
        }
        sealed class Item {
            internal string Path,Kind;
            internal DateTime? Stamp;
        }
        internal static string FormatDate(DateTime? time)=>time.HasValue?time.Value.ToLocalTime().ToString("dd.MM.yyyy - HH:mm",Turkish):"—";
        static bool IsLink(FileAttributes attrs)=>(attrs&FileAttributes.ReparsePoint)!=0;
        static FileAttributes GetSafeAttributes(string path){
            var attrs=File.GetAttributes(path);
            if(IsLink(attrs))throw new IOException("Bağlantılar ve yeniden ayrıştırma noktaları açılmıyor: "+path);
            return attrs;
        }
        internal static bool IsRegularFile(string path){
            var file=new FileInfo(path);
            if(!file.Exists)return false;
            var attributes=file.Attributes;
            return (attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0;
        }
        static FileStream OpenFile(string path,bool randomAccess=false){
            if((GetSafeAttributes(path)&FileAttributes.Directory)!=0)throw new IOException("Dosya bekleniyor: "+path);
            return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,BlockSize,randomAccess?FileOptions.RandomAccess:FileOptions.SequentialScan);
        }
        static void Put(Tree tree,Item item){
            if(!tree.Items.TryGetValue(item.Path,out var list))tree.Items[item.Path]=list=new List<Item>();
            list.Add(item);
        }
        static Tree ReadTree(string root,CancellationToken token){
            if((GetSafeAttributes(root)&FileAttributes.Directory)==0)throw new IOException("Klasör bekleniyor: "+root);
            var t=new Tree();var pending=new Stack<string>();pending.Push("");
            while(pending.Count>0){
                token.ThrowIfCancellationRequested();string stage=pending.Pop();
                try{
                    var current=Path.Combine(root,stage);
                    if(IsLink(File.GetAttributes(current))){t.Skipped++;t.Unknown.Add(stage);continue;}
                    foreach(string path in Directory.EnumerateFileSystemEntries(current)){
                        token.ThrowIfCancellationRequested();string relative=Path.Combine(stage,Path.GetFileName(path));
                        try{
                            var a=File.GetAttributes(path);
                            bool dir=(a&FileAttributes.Directory)!=0, link=IsLink(a);
                            if(link){t.Skipped++;t.Unknown.Add(relative);}
                            if(dir&&!link)pending.Push(relative);
                            Put(t,new Item{Path=relative,Kind=link?"link":dir?"dir":"file",Stamp=link?(DateTime?)null:File.GetLastWriteTimeUtc(path)});
                        }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){
                            t.Failures++;t.Unknown.Add(relative);Put(t,new Item{Path=relative,Kind="?"});
                        }
                    }
                }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is System.Security.SecurityException){
                    if(stage.Length==0)throw;
                    t.Failures++;t.Unknown.Add(stage);
                }
            }
            return t;
        }
        static bool Inaccessible(Tree t,string relative){
            for(string p=relative;!string.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
                if(t.Unknown.Contains(p))return true;
            return false;
        }
        static FolderRow FolderLine(Item a,Item b,Tree left,Tree right,bool collision){
            var p=(a??b).Path;var ka=a?.Kind??"";var kb=b?.Kind??"";
            string status=collision?"collision":
                ka=="link"||kb=="link"?"link":
                ka=="?"||kb=="?"||a==null&&Inaccessible(left,p)||b==null&&Inaccessible(right,p)?"unreadable":
                a==null?"only-b":b==null?"only-a":ka!=kb?"type":
                a.Stamp==b.Stamp?"same":a.Stamp>b.Stamp?"newer-a":"newer-b";
            return new FolderRow{PathText=p,RelativeA=a?.Path,RelativeB=b?.Path,KindCodeA=ka,KindCodeB=kb,
                DateA=FormatDate(a?.Stamp),DateB=FormatDate(b?.Stamp),StampA=a?.Stamp,StampB=b?.Stamp,Status=status};
        }
        internal static FolderResult CompareDirectories(string left,string right,CancellationToken token){
            var a=ReadTree(left,token);var b=ReadTree(right,token);
            var result=new FolderResult{Failures=a.Failures+b.Failures,Skipped=a.Skipped+b.Skipped};
            var all=new HashSet<string>(a.Items.Keys,StringComparer.OrdinalIgnoreCase);all.UnionWith(b.Items.Keys);
            foreach(var relative in all){
                token.ThrowIfCancellationRequested();a.Items.TryGetValue(relative,out var aa);b.Items.TryGetValue(relative,out var bb);
                if((aa?.Count??0)>1||(bb?.Count??0)>1){
                    foreach(var i in aa??new List<Item>())result.Rows.Add(FolderLine(i,null,a,b,true));
                    foreach(var i in bb??new List<Item>())result.Rows.Add(FolderLine(null,i,a,b,true));
                }else result.Rows.Add(FolderLine(aa?.FirstOrDefault(),bb?.FirstOrDefault(),a,b,false));
            }
            result.Rows.Sort((x,y)=>{
                var xLatest=Latest(x);var yLatest=Latest(y);
                int byTime=Nullable.Compare(yLatest,xLatest);
                return byTime!=0?byTime:StringComparer.OrdinalIgnoreCase.Compare(x.PathText,y.PathText);
            });
            return result;
        }
        static DateTime? Latest(FolderRow r){
            if(!r.StampA.HasValue)return r.StampB;
            return !r.StampB.HasValue||r.StampA.Value>=r.StampB.Value?r.StampA:r.StampB;
        }
        static void VerifyPair(FileStream a,FileStream b,string left,string right,FileResult expected){
            if(expected!=null&&(a.Length!=expected.SizeA||b.Length!=expected.SizeB||
                File.GetLastWriteTimeUtc(left)!=expected.StampA||File.GetLastWriteTimeUtc(right)!=expected.StampB))
                throw new IOException("Bir dosya karşılaştırmadan sonra değişti. İçeriği yeniden karşılaştır.");
        }
        static int ReadChunk(Stream f,byte[] buffer)=>ReadChunk(f,buffer,buffer.Length);
        static int ReadChunk(Stream f,byte[] buffer,int length){
            int n=0;while(n<length){int r=f.Read(buffer,n,length-n);if(r==0)break;n+=r;}return n;
        }
        static bool Differs(byte[] a,byte[] b,int n,int m,int i)=>i>=n||i>=m||a[i]!=b[i];
        internal static FileResult CompareFiles(string left,string right,CancellationToken token){
            using(var a=OpenFile(left))using(var b=OpenFile(right)){
                var result=new FileResult{SizeA=a.Length,SizeB=b.Length,StampA=File.GetLastWriteTimeUtc(left),StampB=File.GetLastWriteTimeUtc(right)};
                byte[] x=new byte[BlockSize],y=new byte[BlockSize];
                long p=0;
                bool previousDifferent=false;
                while(true){
                    token.ThrowIfCancellationRequested();int n=ReadChunk(a,x),m=ReadChunk(b,y);int max=Math.Max(n,m);if(max==0)break;
                    for(int i=0;i<max;i++){
                        bool different=Differs(x,y,n,m,i);
                        if(different){
                            if(!previousDifferent)result.DifferenceRuns++;
                            result.Last=p+i;
                            if(result.First<0)result.First=result.Last;
                            result.Differences++;
                        }
                        previousDifferent=different;
                    }
                    p+=max;
                }
                return result;
            }
        }
        // Offsets are physical byte offsets; no shift is guessed when bytes were inserted.
        // Each direction uses fixed-size blocks and never materializes a large diff index.
        internal static long SeekHexDifference(string left,string right,long offset,bool forward,CancellationToken token,FileResult expected=null){
            if(offset< -1)throw new ArgumentOutOfRangeException(nameof(offset));
            token.ThrowIfCancellationRequested();
            using(var a=OpenFile(left,true))using(var b=OpenFile(right,true)){
                VerifyPair(a,b,left,right,expected);
                long first=expected?.First??0,last=expected?.Last??(Math.Max(a.Length,b.Length)-1);
                if(last<0)return -1;
                if(forward&&offset>=last||!forward&&offset<=first)return -1;
                byte[] x=new byte[BlockSize],y=new byte[BlockSize];
                long cursor=forward?Math.Max(offset+1,first):Math.Min(offset-1,last);
                while(cursor>=first&&cursor<=last){
                    token.ThrowIfCancellationRequested();
                    long start=forward?cursor:Math.Max(first,cursor-(BlockSize-1));
                    int length=forward?(int)Math.Min(BlockSize,last-cursor+1):(int)(cursor-start+1);
                    a.Position=Math.Min(start,a.Length);b.Position=Math.Min(start,b.Length);
                    int n=ReadChunk(a,x,length),m=ReadChunk(b,y,length);
                    if(forward){
                        for(int i=0;i<length;i++)if(Differs(x,y,n,m,i))return start+i;
                        cursor=start+length;
                    }else{
                        for(int i=length-1;i>=0;i--)if(Differs(x,y,n,m,i))return start+i;
                        cursor=start-1;
                    }
                }
                return -1;
            }
        }
        static string AsciiBytes(byte[] bytes,int from,int n){
            var chars=new char[n];
            for(int i=0;i<n;i++){
                byte value=bytes[from+i];chars[i]=value>=32&&value<=126?(char)value:'.';
            }
            return new string(chars);
        }
        static string HexBytes(byte[] bytes,int from,int n){
            if(n==0)return "";
            var s=new StringBuilder(Width*3);
            for(int i=0;i<Width;i++){
                if(i!=0)s.Append(' ');
                if(i<n)s.Append(bytes[from+i].ToString("X2",CultureInfo.InvariantCulture));else s.Append("  ");
            }
            return s.ToString();
        }
        internal static List<HexRow> HexPage(string left,string right,long start,int count,CancellationToken token,FileResult expected=null){
            if(start<0||count<=0||count>2048)throw new ArgumentOutOfRangeException();
            using(var a=OpenFile(left))using(var b=OpenFile(right)){
                VerifyPair(a,b,left,right,expected);
                a.Position=Math.Min(start,a.Length);b.Position=Math.Min(start,b.Length);
                var x=new byte[count*Width];var y=new byte[count*Width];
                int n=ReadChunk(a,x),m=ReadChunk(b,y),max=Math.Max(n,m);var result=new List<HexRow>();
                for(int i=0;i<max;i+=Width){
                    token.ThrowIfCancellationRequested();
                    int leftLen=Math.Max(0,Math.Min(Width,n-i)),rightLen=Math.Max(0,Math.Min(Width,m-i));
                    var mask=new StringBuilder(Width);
                    int differences=0;
                    for(int j=0;j<Math.Max(leftLen,rightLen);j++){
                        bool different=Differs(x,y,n,m,i+j);
                        if(different)differences++;
                        mask.Append(different?'^':'·');
                    }
                    result.Add(new HexRow{Address=start+i,Offset="0x"+(start+i).ToString("X8",CultureInfo.InvariantCulture),
                        BytesA=HexBytes(x,i,leftLen),BytesB=HexBytes(y,i,rightLen),Marks=mask.ToString(),
                        AsciiA=AsciiBytes(x,i,leftLen),AsciiB=AsciiBytes(y,i,rightLen),DifferentCount=differences});
                }
                return result;
            }
        }
        static StreamReader OpenText(FileStream f){
            byte[] prefix=new byte[4];int n=f.Read(prefix,0,4);Encoding e=Utf8Strict;int bom=0;
            if(n>=4&&prefix[0]==0xff&&prefix[1]==0xfe&&prefix[2]==0&&prefix[3]==0){e=new UTF32Encoding(false,false,true);bom=4;}
            else if(n>=4&&prefix[0]==0&&prefix[1]==0&&prefix[2]==0xfe&&prefix[3]==0xff){e=new UTF32Encoding(true,false,true);bom=4;}
            else if(n>=2&&prefix[0]==0xff&&prefix[1]==0xfe){e=new UnicodeEncoding(false,false,true);bom=2;}
            else if(n>=2&&prefix[0]==0xfe&&prefix[1]==0xff){e=new UnicodeEncoding(true,false,true);bom=2;}
            else if(n>=3&&prefix[0]==0xef&&prefix[1]==0xbb&&prefix[2]==0xbf)bom=3;
            f.Position=bom;
            return new StreamReader(f,e,false,4096,true);
        }
        // Keep both file texts and their aligned rows bounded; Hex has no text budget.
        const int MaxTextLines=120000,MaxTextChars=8000000,MaxLineChars=262144,MaxLcsCells=1000000;
        sealed class TextBudgetExceeded : Exception {}
        sealed class TextLine {
            internal long No;
            internal int Key;
            internal string Content,End;
            internal bool Equal(TextLine other)=>Key==other.Key&&End==other.End;
        }
        static TextLine MakeLine(StringBuilder buf,int number,string end,Dictionary<string,int> keys){
            string content=buf.ToString();
            if(!keys.TryGetValue(content,out int key)){key=keys.Count;keys.Add(content,key);}
            return new TextLine{No=number,Key=key,Content=content,End=end};
        }
        static List<TextLine> ReadLines(StreamReader reader,Dictionary<string,int> keys,CancellationToken token){
            var result=new List<TextLine>();int chars=0,c;var buf=new StringBuilder();
            token.ThrowIfCancellationRequested();
            while((c=reader.Read())>=0){
                if(++chars>MaxTextChars)throw new TextBudgetExceeded();
                if((chars&4095)==0)token.ThrowIfCancellationRequested();
                if(c=='\r'||c=='\n'){
                    string end=c=='\n'?"LF":"CR";
                    if(c=='\r'&&reader.Peek()=='\n'){
                        reader.Read();end="CRLF";
                        if(++chars>MaxTextChars)throw new TextBudgetExceeded();
                    }
                    if(result.Count>=MaxTextLines)throw new TextBudgetExceeded();
                    result.Add(MakeLine(buf,result.Count+1,end,keys));buf.Clear();
                }else{
                    if(char.IsControl((char)c)&&c!='\t')throw new DecoderFallbackException("İkili veri.");
                    if(buf.Length>=MaxLineChars)throw new TextBudgetExceeded();
                    buf.Append((char)c);
                }
            }
            if(buf.Length>0){
                if(result.Count>=MaxTextLines)throw new TextBudgetExceeded();
                result.Add(MakeLine(buf,result.Count+1,"EOF",keys));
            }
            return result;
        }
        static DiffRow TextRow(TextLine a,TextLine b){
            string status=a==null?"+":b==null?"-":a.Equal(b)?"=":"~";
            bool ends=a!=null&&b!=null&&a.End!=b.End;
            return new DiffRow{Flag=status,LineA=a?.No.ToString(CultureInfo.InvariantCulture)??"",
                LineB=b?.No.ToString(CultureInfo.InvariantCulture)??"",TextA=a==null?"":a.Content+(ends?" ["+a.End+"]":""),
                TextB=b==null?"":b.Content+(ends?" ["+b.End+"]":"")};
        }
        struct Anchor {
            internal int A,B;
            internal Anchor(int a,int b){A=a;B=b;}
        }
        static Dictionary<int,int> Unique(List<TextLine> lines,int first,int end,CancellationToken token){
            var result=new Dictionary<int,int>();
            for(int i=first;i<end;i++){
                if((i&1023)==0)token.ThrowIfCancellationRequested();
                int key=lines[i].Key;
                result[key]=result.ContainsKey(key)?-1:i;
            }
            return result;
        }
        // Unique common lines provide stable anchors after insertions much longer
        // than a fixed lookahead; the increasing subsequence never crosses anchors.
        static List<Anchor> FindAnchors(List<TextLine> a,int sa,int ea,List<TextLine> b,int sb,int eb,CancellationToken token){
            var aa=Unique(a,sa,ea,token);var bb=Unique(b,sb,eb,token);
            var points=new List<Anchor>();
            for(int i=sa;i<ea;i++){
                if((i&1023)==0)token.ThrowIfCancellationRequested();
                int key=a[i].Key;
                if(aa[key]==i&&bb.TryGetValue(key,out int j)&&j>=0)points.Add(new Anchor(i,j));
            }
            if(points.Count==0)return points;
            var ends=new int[points.Count];var prev=new int[points.Count];int n=0;
            for(int i=0;i<points.Count;i++){
                if((i&1023)==0)token.ThrowIfCancellationRequested();
                int low=0,high=n;
                while(low<high){
                    int mid=low+(high-low)/2;
                    if(points[ends[mid]].B<points[i].B)low=mid+1;else high=mid;
                }
                prev[i]=low==0?-1:ends[low-1];ends[low]=i;
                if(low==n)n++;
            }
            var picked=new List<Anchor>(n);
            for(int i=ends[n-1];i>=0;i=prev[i])picked.Add(points[i]);
            picked.Reverse();return picked;
        }
        static void PairEdits(List<TextLine> a,int sa,int ea,List<TextLine> b,int sb,int eb,List<DiffRow> rows,CancellationToken token){
            int size=Math.Max(ea-sa,eb-sb);
            for(int i=0;i<size;i++){
                if((i&1023)==0)token.ThrowIfCancellationRequested();
                rows.Add(TextRow(i<ea-sa?a[sa+i]:null,i<eb-sb?b[sb+i]:null));
            }
        }
        static void ExactGap(List<TextLine> a,int sa,int ea,List<TextLine> b,int sb,int eb,List<DiffRow> rows,CancellationToken token){
            int n=ea-sa,m=eb-sb,stride=m+1;
            // Cells are checked with long arithmetic before allocating this matrix.
            int[] dp=new int[(n+1)*stride];
            for(int i=n-1;i>=0;i--){
                token.ThrowIfCancellationRequested();
                for(int j=m-1;j>=0;j--){
                    int cell=i*stride+j;
                    dp[cell]=a[sa+i].Key==b[sb+j].Key?1+dp[cell+stride+1]:Math.Max(dp[cell+1],dp[cell+stride]);
                }
            }
            int x=0,y=0,startX=0,startY=0;
            while(x<n&&y<m){
                if(a[sa+x].Key==b[sb+y].Key){
                    PairEdits(a,sa+startX,sa+x,b,sb+startY,sb+y,rows,token);
                    rows.Add(TextRow(a[sa+x],b[sb+y]));
                    startX=++x;startY=++y;
                }else if(dp[(x+1)*stride+y]>=dp[x*stride+y+1])x++;
                else y++;
            }
            PairEdits(a,sa+startX,ea,b,sb+startY,eb,rows,token);
        }
        static void AlignGap(List<TextLine> a,int sa,int ea,List<TextLine> b,int sb,int eb,List<DiffRow> rows,CancellationToken token,ref bool approximate){
            while(sa<ea&&sb<eb&&a[sa].Key==b[sb].Key){
                if((sa&1023)==0)token.ThrowIfCancellationRequested();
                rows.Add(TextRow(a[sa++],b[sb++]));
            }
            int suffix=0;
            while(ea-suffix>sa&&eb-suffix>sb&&a[ea-suffix-1].Key==b[eb-suffix-1].Key){
                if((suffix&1023)==0)token.ThrowIfCancellationRequested();suffix++;
            }
            int ca=ea-suffix,cb=eb-suffix;
            if(sa<ca&&sb<cb&&(long)(ca-sa+1)*(cb-sb+1)<=MaxLcsCells)
                ExactGap(a,sa,ca,b,sb,cb,rows,token);
            else {
                if(!approximate&&sa<ca&&sb<cb){
                    // If there are no shared lines, ordinal side-by-side
                    // replacements are exact even for a large block.
                    var keys=new HashSet<int>();
                    for(int i=sa;i<ca;i++){if((i&1023)==0)token.ThrowIfCancellationRequested();keys.Add(a[i].Key);}
                    for(int i=sb;i<cb&&!approximate;i++){
                        if((i&1023)==0)token.ThrowIfCancellationRequested();
                        approximate=keys.Contains(b[i].Key);
                    }
                }
                PairEdits(a,sa,ca,b,sb,cb,rows,token);
            }
            for(int i=0;i<suffix;i++){
                if((i&1023)==0)token.ThrowIfCancellationRequested();
                rows.Add(TextRow(a[ca+i],b[cb+i]));
            }
        }
        internal static void CompareText(string left,string right,FileResult result,CancellationToken token){
            if(result.TextAvailable||result.TextLimitReached)return;
            var rows=new List<DiffRow>();bool approximate=false;
            try{
                using(var a=OpenFile(left))using(var b=OpenFile(right)){
                    VerifyPair(a,b,left,right,result);
                    using(var ar=OpenText(a))using(var br=OpenText(b)){
                        var keys=new Dictionary<string,int>(StringComparer.Ordinal);
                        var aa=ReadLines(ar,keys,token);var bb=ReadLines(br,keys,token);
                        int ia=0,ib=0,ea=aa.Count,eb=bb.Count;
                        // Trim unchanged bodies first; a small revision in otherwise
                        // large files then requires neither indexing nor a large DP.
                        while(ia<ea&&ib<eb&&aa[ia].Key==bb[ib].Key){
                            if((ia&1023)==0)token.ThrowIfCancellationRequested();
                            rows.Add(TextRow(aa[ia++],bb[ib++]));
                        }
                        while(ea>ia&&eb>ib&&aa[ea-1].Key==bb[eb-1].Key){
                            if((ea&1023)==0)token.ThrowIfCancellationRequested();ea--;eb--;
                        }
                        if(ia<ea&&ib<eb&&(long)(ea-ia+1)*(eb-ib+1)>MaxLcsCells){
                            foreach(var anchor in FindAnchors(aa,ia,ea,bb,ib,eb,token)){
                                AlignGap(aa,ia,anchor.A,bb,ib,anchor.B,rows,token,ref approximate);
                                rows.Add(TextRow(aa[anchor.A],bb[anchor.B]));
                                ia=anchor.A+1;ib=anchor.B+1;
                            }
                        }
                        AlignGap(aa,ia,ea,bb,ib,eb,rows,token,ref approximate);
                        while(ea<aa.Count){
                            if((ea&1023)==0)token.ThrowIfCancellationRequested();
                            rows.Add(TextRow(aa[ea++],bb[eb++]));
                        }
                    }
                    VerifyPair(a,b,left,right,result);
                }
            }catch(DecoderFallbackException){return;}
             catch(TextBudgetExceeded){result.TextLimitReached=true;return;}
            result.Text.AddRange(rows);result.TextAlignmentApproximate=approximate;result.TextAvailable=true;
        }
    }
}
