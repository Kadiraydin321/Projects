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
            internal long SizeA,SizeB,Differences,First=-1;
            internal DateTime StampA,StampB;
            internal readonly List<DiffRow> Text=new List<DiffRow>();
            internal bool TextAvailable;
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
        static FileStream OpenFile(string path){
            if((GetSafeAttributes(path)&FileAttributes.Directory)!=0)throw new IOException("Dosya bekleniyor: "+path);
            return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,BlockSize,FileOptions.SequentialScan);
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
        static int ReadChunk(Stream f,byte[] buffer){
            int n=0;while(n<buffer.Length){int r=f.Read(buffer,n,buffer.Length-n);if(r==0)break;n+=r;}return n;
        }
        internal static FileResult CompareFiles(string left,string right,CancellationToken token){
            using(var a=OpenFile(left))using(var b=OpenFile(right)){
                var result=new FileResult{SizeA=a.Length,SizeB=b.Length,StampA=File.GetLastWriteTimeUtc(left),StampB=File.GetLastWriteTimeUtc(right)};
                byte[] x=new byte[BlockSize],y=new byte[BlockSize];
                long p=0;
                while(true){
                    token.ThrowIfCancellationRequested();int n=ReadChunk(a,x),m=ReadChunk(b,y);int max=Math.Max(n,m);if(max==0)break;
                    for(int i=0;i<max;i++)if(i>=n||i>=m||x[i]!=y[i]){if(result.First<0)result.First=p+i;result.Differences++;}
                    p+=max;
                }
                return result;
            }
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
                    for(int j=0;j<Math.Max(leftLen,rightLen);j++)mask.Append(j>=leftLen||j>=rightLen||x[i+j]!=y[i+j]?'^':'·');
                    result.Add(new HexRow{Offset="0x"+(start+i).ToString("X8",CultureInfo.InvariantCulture),
                        BytesA=HexBytes(x,i,leftLen),BytesB=HexBytes(y,i,rightLen),Marks=mask.ToString()});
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
        sealed class TextLine {
            internal long No;
            internal string Content,End;
            internal bool Equal(TextLine other)=>Content==other.Content&&End==other.End;
        }
        static IEnumerable<TextLine> ReadLines(StreamReader reader,CancellationToken token){
            long line=1;int c;var buf=new StringBuilder();
            while((c=reader.Read())>=0){
                if((buf.Length&4095)==0)token.ThrowIfCancellationRequested();
                if(c=='\r'||c=='\n'){
                    string end=c=='\n'?"LF":"CR";
                    if(c=='\r'&&reader.Peek()=='\n'){reader.Read();end="CRLF";}
                    yield return new TextLine{No=line++,Content=buf.ToString(),End=end};buf.Clear();
                }else{
                    if(char.IsControl((char)c)&&c!='\t')throw new DecoderFallbackException("İkili veri.");
                    buf.Append((char)c);
                }
            }
            if(buf.Length>0)yield return new TextLine{No=line,Content=buf.ToString(),End="EOF"};
        }
        static DiffRow TextRow(TextLine a,TextLine b){
            string status=a==null?"+":b==null?"-":a.Equal(b)?"=":"~";
            bool ends=a!=null&&b!=null&&a.End!=b.End;
            return new DiffRow{Flag=status,LineA=a?.No.ToString(CultureInfo.InvariantCulture)??"",
                LineB=b?.No.ToString(CultureInfo.InvariantCulture)??"",TextA=a==null?"":a.Content+(ends?" ["+a.End+"]":""),
                TextB=b==null?"":b.Content+(ends?" ["+b.End+"]":"")};
        }
        static void Fill(List<TextLine> buffer,IEnumerator<TextLine> src){
            while(buffer.Count<32&&src.MoveNext())buffer.Add(src.Current);
        }
        internal static void CompareText(string left,string right,FileResult result,CancellationToken token){
            if(result.TextAvailable)return;
            var rows=new List<DiffRow>();
            try{
                using(var a=OpenFile(left))using(var b=OpenFile(right))using(var ar=OpenText(a))using(var br=OpenText(b))
                using(var ra=ReadLines(ar,token).GetEnumerator())using(var rb=ReadLines(br,token).GetEnumerator()){
                    VerifyPair(a,b,left,right,result);
                    var aa=new List<TextLine>(32);var bb=new List<TextLine>(32);
                    bool doneA=false,doneB=false;
                    while(true){
                        token.ThrowIfCancellationRequested();
                        if(!doneA&&aa.Count==0){Fill(aa,ra);doneA=aa.Count<32;}
                        if(!doneB&&bb.Count==0){Fill(bb,rb);doneB=bb.Count<32;}
                        if(aa.Count==0&&bb.Count==0)break;
                        int i=aa.Count==0?0:1,j=bb.Count==0?0:1;
                        if(i>0&&j>0&&!aa[0].Equal(bb[0])){
                            if(!doneA&&aa.Count<32){Fill(aa,ra);doneA=aa.Count<32;}
                            if(!doneB&&bb.Count<32){Fill(bb,rb);doneB=bb.Count<32;}
                            int best=64;
                            for(int x=0;x<aa.Count;x++)for(int y=0;y<bb.Count&&x+y<best;y++){
                                if(aa[x].Equal(bb[y])){best=x+y;i=x;j=y;}
                            }
                        }
                        int step=Math.Max(i,j);
                        for(int k=0;k<step;k++)rows.Add(TextRow(k<i?aa[k]:null,k<j?bb[k]:null));
                        if(i>0)aa.RemoveRange(0,i);if(j>0)bb.RemoveRange(0,j);
                    }
                }
            }catch(DecoderFallbackException){result.Text.Clear();return;}
            result.Text.AddRange(rows);result.TextAvailable=true;
        }
    }
}
