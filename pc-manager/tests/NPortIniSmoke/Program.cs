using System;
using System.IO;
using System.Text;
using PCManager;

static class Program {
    const string LegacyFields=",0,0,0,0,0,16,0,3,0,0,5000";
    static void Check(bool pass,string title){if(!pass)throw new Exception(title);Console.WriteLine("PASS "+title);}
    static string Header(int total=2)=>"[Summary]\r\nTotal_Server="+total+"\r\n";
    static string Server(int n,string ip,string ip2,string ports,string dual="1")=>
        "[Server"+n+"]\r\nAPID=0x80015610\r\nHWID=0x5703\r\nIP="+ip+"\r\nIP2="+ip2+
        "\r\nEnable_DualLan="+dual+"\r\n"+ports;
    static string Port(int index,int com,int active=1)=>"Port"+index+"="+active+","+com+LegacyFields+"\r\nGrouping_Status"+index+"=0,0,3\r\n";
    static void Main(){
        string first=Server(1,"192.0.2.10","198.51.100.10",Port(1,1)+Port(2,2)+Port(3,4)+Port(8,9));
        string second=Server(2,"192.0.2.20","198.51.100.20",Port(1,10)+Port(2,11)+Port(8,17),"0");
        string sample=Header()+first+second;
        var result=NPortMapping.Parse(sample);
        Check(result.AdministratorExport&&result.Addresses.Count==7,"photo-style Server sections parsed");
        Check(result.Addresses["COM4"]=="192.0.2.10"&&result.Physical["COM4"]==3&&!result.Addresses.ContainsKey("COM3"),
            "second Port field is COM number, not physical index");
        Check(result.Addresses["COM10"]=="192.0.2.20"&&result.Physical["COM17"]==8,"IP and physical index stay inside each server section");
        Check(result.Secondary["COM4"]=="198.51.100.10"&&!result.Secondary.ContainsKey("COM10"),"valid enabled secondary IP only");
        var same=NPortMapping.Parse(Header()+first+Server(2,"192.0.2.99","",Port(1,4)));
        Check(same.Ambiguous.Contains("COM4")&&!same.Addresses.ContainsKey("COM4")&&!same.Physical.ContainsKey("COM4"),
            "duplicate COM across servers does not guess an IP");
        var disabled=NPortMapping.Parse(Header(1)+Server(1,"192.0.2.1","",Port(1,26,0)+Port(2,0)+Port(3,2,4)));
        Check(disabled.AdministratorExport&&disabled.Addresses.Count==0&&disabled.Skipped==2,"inactive and invalid COM numbers do not appear");
        var masked=NPortMapping.Parse(Header(1)+Server(1,"x.x.x.x","",Port(3,4)));
        Check(masked.AdministratorExport&&masked.Addresses.Count==0&&masked.Skipped==1,"redacted sample yields no invented address");
        var duplicateKey=NPortMapping.Parse(Header(1)+Server(1,"192.0.2.11","",Port(1,1)+Port(1,2)));
        Check(duplicateKey.Addresses.Count==0&&duplicateKey.Skipped==1,"conflicting port keys in same server rejected");
        Check(NPortMapping.Parse("[COM6]\r\nIP=192.0.2.6").Addresses["COM6"]=="192.0.2.6","old per-COM INI still works");
        Check(NPortMapping.Parse("COM18 192.0.2.18").Addresses["COM18"]=="192.0.2.18","old explicit mapping still works");
        Check(!NPortMapping.Parse("[Summary]\nTotal_Server=1\n[Server1]\nIP=192.0.2.1\n"+Port(3,4)).AdministratorExport,
            "unrelated summary does not count as known export");
        string file=Path.Combine(Path.GetTempPath(),"NPort-"+Guid.NewGuid().ToString("N")+".ini");
        try{
            File.WriteAllText(file,sample,Encoding.Unicode);
            Check(NPortMapping.Read(file,true).Physical["COM4"]==3,"broad discovery recognises UTF-16 export with arbitrary filename");
            File.WriteAllText(file,"COM18 192.0.2.18");
            Check(NPortMapping.Read(file,true).Addresses.Count==0&&NPortMapping.Read(file).Addresses.ContainsKey("COM18"),
                "broad discovery rejects unqualified legacy INI while explicit import still works");
        }finally{File.Delete(file);}
    }
}
