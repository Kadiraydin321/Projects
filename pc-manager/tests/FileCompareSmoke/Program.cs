using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PCManager;

internal static class Program {
    static readonly CancellationToken Run=CancellationToken.None;
    static string left,right;
    static int checks;
    static void Check(bool value,string label){
        if(!value)throw new InvalidOperationException(label);
        checks++;
    }
    static void Throws<T>(Action run,string label) where T:Exception {
        try{run();}catch(T){checks++;return;}
        throw new InvalidOperationException(label);
    }
    static void Main(){
        string folder=Path.Combine(Path.GetTempPath(),"pcm-file-compare-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        left=Path.Combine(folder,"left");right=Path.Combine(folder,"right");
        try{
            BinaryRanges();ExactText();LongEdits();ApproximateAndLimited();RoundTrips();PairMetadataAndCancellation();
            Console.WriteLine("PASS "+checks.ToString(CultureInfo.InvariantCulture)+" file comparison checks");
        }finally{Directory.Delete(folder,true);}
    }
    static ComparisonEngine.FileResult Text(string a,string b,Encoding code=null){
        File.WriteAllText(left,a,code??new UTF8Encoding(false));File.WriteAllText(right,b,code??new UTF8Encoding(false));
        var r=ComparisonEngine.CompareFiles(left,right,Run);
        ComparisonEngine.CompareText(left,right,r,Run);return r;
    }
    static void BinaryRanges(){
        var a=new byte[131100];var b=new byte[131105];
        for(int i=0;i<a.Length;i++)a[i]=b[i]=(byte)(i%93+32);
        foreach(int i in new[]{10,65535,65536,100000})b[i]=255;
        File.WriteAllBytes(left,a);File.WriteAllBytes(right,b);
        var result=ComparisonEngine.CompareFiles(left,right,Run);
        Check(result.First==10&&result.Last==131104&&result.Differences==9&&result.DifferenceRuns==4,"exact byte runs across block borders and tail");
        Check(ComparisonEngine.SeekHexDifference(left,right,-1,true,Run,result)==10,"first difference");
        Check(ComparisonEngine.SeekHexDifference(left,right,10,true,Run,result)==65535,"next difference across blocks");
        Check(ComparisonEngine.SeekHexDifference(left,right,100000,false,Run,result)==65536,"previous around a block edge");
        Check(ComparisonEngine.SeekHexDifference(left,right,65535,false,Run,result)==10,"previous difference after a long common block");
        Check(ComparisonEngine.SeekHexDifference(left,right,long.MaxValue,false,Run,result)==131104,"last difference");
        Check(ComparisonEngine.SeekHexDifference(left,right,131104,true,Run,result)==-1,"next boundary");
        Check(ComparisonEngine.SeekHexDifference(left,right,10,false,Run,result)==-1,"previous boundary");
        Check(ComparisonEngine.SeekHexDifference(left,right,65536,false,Run)==65535,"navigation without a precomputed result");
        var page=ComparisonEngine.HexPage(left,right,0,1,Run,result).Single();
        Check(page.Address==0&&page.Offset=="0x00000000"&&page.DifferentCount==1&&page.AsciiA.Length==16&&
            page.AsciiB[10]=='.'&&page.Marks[10]=='^',"hex row semantic cells");
        var tail=ComparisonEngine.HexPage(left,right,131096,1,Run,result).Single();
        Check(tail.DifferentCount==5&&tail.AsciiA.Length==4&&tail.AsciiB.Length==9&&tail.Marks=="····^^^^^","partial final hex line");
        File.WriteAllBytes(right,a);
        var equal=ComparisonEngine.CompareFiles(left,right,Run);
        Check(equal.First==-1&&equal.Last==-1&&equal.DifferenceRuns==0&&equal.Differences==0,"equal byte summary");
        Check(ComparisonEngine.SeekHexDifference(left,right,-1,true,Run,equal)==-1,"equal file navigation");
        File.WriteAllBytes(left,new byte[0]);File.WriteAllBytes(right,new byte[]{0,1});
        result=ComparisonEngine.CompareFiles(left,right,Run);
        Check(result.First==0&&result.Last==1&&result.DifferenceRuns==1,"empty left file remains comparable");
    }
    static void ExactText(){
        var r=Text("a\nb\nKeep\nc", "a\nx\ny\nKeep\n");
        Check(r.Text.Select(row=>row.Flag).SequenceEqual(new[]{"=","~","+","=","-"}),"small exact text replacements and insertion/deletion");
        Check(r.Text[3].LineA=="3"&&r.Text[3].LineB=="4","preserve line numbers");
        r=Text("abc\r\nSatır\r\nson","abc\nSatır\nson\n",new UnicodeEncoding(false,true,true));
        Check(r.TextAvailable&&r.Text.Count==3&&r.Text.All(row=>row.Flag=="~")&&
            r.Text[0].TextA.EndsWith("[CRLF]")&&r.Text[2].TextA.EndsWith("[EOF]"),"UTF-16 and visible line endings");
        r=Text("","");Check(r.TextAvailable&&r.Text.Count==0,"empty files are readable text");
        File.WriteAllBytes(right,new byte[]{0xff,0x01,0x00});
        r=ComparisonEngine.CompareFiles(left,right,Run);ComparisonEngine.CompareText(left,right,r,Run);
        Check(!r.TextAvailable&&!r.TextLimitReached&&r.Text.Count==0,"invalid byte sequence remains hex-only");
    }
    static string Lines(string prefix,int n)=>string.Concat(Enumerable.Range(0,n).Select(i=>prefix+i+"\n"));
    static void LongEdits(){
        var middle=Lines("same-between-",1200);
        var r=Text("begin\n"+middle+Lines("removed-",1060)+"out\n","begin\n"+Lines("inserted-",1220)+middle+"out\n");
        Check(r.Text.Count(row=>row.Flag=="+")==1220&&r.Text.Count(row=>row.Flag=="-")==1060&&
            r.Text.Count(row=>row.Flag=="=")==1202&&!r.TextAlignmentApproximate,"long separated insert and delete anchor alignment");
        var anchor=r.Text.First(row=>row.TextA=="same-between-1199");
        Check(anchor.LineA=="1201"&&anchor.LineB=="2421","large shifts preserve line identity");
    }
    static void ApproximateAndLimited(){
        var repeated=string.Concat(Enumerable.Repeat("repeat\n",1100));
        var r=Text("start1\n"+repeated+"end1\n","start2\n"+repeated+"end2\n");
        Check(r.TextAlignmentApproximate&&r.TextAvailable&&r.Text.Count==1102,"large repetitive ambiguous section is honest and complete");
        r=Text(new string('x',262145),"x");
        Check(r.TextLimitReached&&!r.TextAvailable&&r.Text.Count==0&&r.Differences>0,"too-long text line is bounded, binary summary preserved");
        r=Text(string.Concat(Enumerable.Repeat("x\n",120001)),"x");
        Check(r.TextLimitReached&&!r.TextAvailable&&r.Text.Count==0,"too many text lines are bounded");
    }
    static void RoundTrips(){
        var random=new Random(32);
        for(int trial=0;trial<80;trial++){
            var a=Enumerable.Range(0,random.Next(0,22)).Select(i=>"L"+random.Next(0,7)).ToArray();
            var b=Enumerable.Range(0,random.Next(0,22)).Select(i=>"L"+random.Next(0,7)).ToArray();
            var r=Text(string.Concat(a.Select(v=>v+"\n")),string.Concat(b.Select(v=>v+"\n")));
            Check(r.Text.Where(row=>row.LineA!="").Select(row=>row.TextA).SequenceEqual(a)&&
                r.Text.Where(row=>row.LineB!="").Select(row=>row.TextB).SequenceEqual(b),"alignment leaves every source line intact");
            var dp=new int[a.Length+1,b.Length+1];
            for(int i=a.Length-1;i>=0;i--)for(int j=b.Length-1;j>=0;j--)
                dp[i,j]=a[i]==b[j]?1+dp[i+1,j+1]:Math.Max(dp[i+1,j],dp[i,j+1]);
            Check(r.Text.Count(row=>row.Flag=="=")==dp[0,0],"small text gaps maximize matched lines");
        }
    }
    static void PairMetadataAndCancellation(){
        var r=Text("one","two");File.AppendAllText(right,"changed");
        Throws<IOException>(()=>ComparisonEngine.SeekHexDifference(left,right,-1,true,Run,r),"navigation invalidates changed input");
        Throws<IOException>(()=>ComparisonEngine.HexPage(left,right,0,1,Run,r),"hex page invalidates changed input");
        using(var stop=new CancellationTokenSource()){
            stop.Cancel();
            Throws<OperationCanceledException>(()=>ComparisonEngine.SeekHexDifference(left,right,0,false,stop.Token),"seek honors cancellation even at boundary");
        }
    }
}
