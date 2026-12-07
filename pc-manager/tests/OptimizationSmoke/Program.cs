using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PCManager;

static class Program {
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static void Main(){
        long clock=1000;
        var rate=new ProgressCadence(()=>clock,120);
        Check(rate.Allow(1,100)&&!rate.Allow(2,100),"progress starts immediately and batches rapid samples");
        clock+=120;
        Check(rate.Allow(50,100)&&!rate.Allow(51,100)&&rate.Allow(100,100),"progress keeps cadence and completion");
        foreach(var n in new[]{0,20,139,140,141,999,3000}){
            var source=string.Concat(Enumerable.Range(0,n).Select(i=>i%19==0?"\n":i+" · ŞĞ örnek "+new string('x',i%170)+"\r\n"));
            if(n==999)source+="son satır";
            var bytes=Encoding.UTF8.GetBytes(source);
            var split=Encoding.UTF8.GetString(bytes,0,Math.Min(bytes.Length,131072)).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            var old=string.Join(Environment.NewLine,split.Skip(Math.Max(0,split.Length-140)).Select(l=>l.TrimEnd('\r')));
            using(var stream=new MemoryStream(bytes))Check(BoundedTextTail.Read(stream,131072,140)==old,"SCPI tail matches baseline ("+n+" lines)");
        }
        string root=Path.Combine(Path.GetTempPath(),"pcm-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string left=Path.Combine(root,"a"),right=Path.Combine(root,"b");
            Directory.CreateDirectory(left);Directory.CreateDirectory(right);
            string a=Path.Combine(left,"sample.bin"),b=Path.Combine(right,"sample.bin");
            byte[] x=new byte[40],y=new byte[39];y[17]=0x55;
            File.WriteAllBytes(a,x);File.WriteAllBytes(b,y);
            File.SetLastWriteTimeUtc(a,new DateTime(2025,1,1,1,2,3,DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(b,new DateTime(2025,1,2,1,2,3,DateTimeKind.Utc));
            File.WriteAllText(Path.Combine(left,"left.txt"),"only left");
            var folder=ComparisonEngine.CompareDirectories(left,right,CancellationToken.None);
            Check(folder.Rows.Any(r=>r.Status=="newer-b")&&folder.Rows.Any(r=>r.Status=="only-a"),"folder statuses preserved");
            var detail=ComparisonEngine.CompareFiles(a,b,CancellationToken.None);
            Check(detail.First==17&&detail.Differences==2,"binary difference offsets preserved");
            var hex=ComparisonEngine.HexPage(a,b,16,3,CancellationToken.None,detail);
            Check(hex.Count==2&&hex[0].Offset=="0x00000010"&&hex[0].Marks[1]=='^'&&hex[1].Marks.EndsWith("^",StringComparison.Ordinal),"hex paging preserves changed and missing bytes");
        }finally{Directory.Delete(root,true);}
    }
}
