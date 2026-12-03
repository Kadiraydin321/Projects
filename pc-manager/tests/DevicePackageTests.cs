using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PCManager {
    // Model-only stand-in so these tests run without a Windows/WPF runtime.
    public sealed class Device {
        public string Name {get;set;}
        public string Address {get;set;}
        public string Mac {get;set;}
        public string State {get;set;}
        public bool IsChecked {get;set;}
    }
    internal static class DevicePackageTests {
        static void Expect(bool pass,string reason){
            if(!pass)throw new Exception(reason);Console.WriteLine("OK "+reason);
        }
        static void Reject(Action test,string reason){
            try{test();}catch(Exception e)when(e is InvalidDataException || e is System.Xml.XmlException || e is DecoderFallbackException){
                Console.WriteLine("OK "+reason);return;
            }
            throw new Exception(reason+": invalid content accepted");
        }
        static int Main(string[] args){
            var sample=DevicePackage.Read(args.Length>0?args[0]:"ornek-cihaz-paketi.json");
            Expect(sample.Devices.Count==1&&sample.Devices[0].Address=="192.0.2.10"&&!sample.Devices[0].IsChecked
                &&sample.Templates.Count==1&&sample.Templates[0].Pattern=="192.168.x.x","checked-in editable sample");
            Expect(DevicePackage.TryTemplate("Saha","010.X.006.x",out var pattern)&&pattern.Pattern=="10.x.6.x"
                &&!DevicePackage.TryTemplate("A","192.168.999.x",out _)
                &&!DevicePackage.TryTemplate("A","192.168.1.1",out _),"arbitrary valid literal/placeholder positions validated and normalized");
            Expect(!DevicePackage.TryAddress("192.168.1.2/24",out _)&&!DevicePackage.TryAddress("192.168.1",out _)
                &&!DevicePackage.TryAddress("192.168.1.-2",out _)&&DevicePackage.TryAddress("010.005.0.005",out var ip)&&ip=="10.5.0.5","strict IPv4 octets");
            string folder=Path.Combine(Path.GetTempPath(),"pcm-package-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try{
                string path=Path.Combine(folder,"package.json");
                string body="{\"schema\":\"pc-manager.device-package\",\"version\":1,\"devices\":["
                    +"{\"name\":\"A\",\"address\":\"010.005.0.005\",\"mac\":\"00:11:22:33:44:55\"},"
                    +"{\"name\":\"Only existing\",\"address\":\"10.5.0.6\",\"mac\":\"\"},"
                    +"{\"name\":\"Duplicate\",\"address\":\"10.5.0.5\",\"mac\":\"\"},"
                    +"{\"name\":\"Unknown prefs\",\"address\":\"10.5.0.7\",\"isChecked\":true},"
                    +"{\"name\":\"Duplicate key\",\"address\":\"10.5.0.10\",\"address\":\"10.5.0.11\"},"
                    +"{\"name\":\"Wrong IP\",\"address\":\"10.5.999.8\"},"
                    +"{\"name\":\"Wrong MAC\",\"address\":\"10.5.0.9\",\"mac\":\"0011:22334455\"}],"
                    +"\"templates\":[{\"name\":\"Atölye\",\"pattern\":\"192.168.x.x\"},{\"name\":\"Saha\",\"pattern\":\"10.x.6.x\"}]}";
                File.WriteAllText(path,body,new UTF8Encoding(true));
                var package=DevicePackage.Read(path);
                Expect(package.Devices.Count==3&&package.Invalid==4&&!package.Devices[0].IsChecked&&package.Devices[0].Mac=="001122334455","reject unknown/duplicate options, invalid IPv4/MAC; unchanged checkbox");
                var devices=new List<Device>{new Device{Address="010.5.0.6",Name="Keep",IsChecked=true}};
                var templates=new List<Ipv4DeviceTemplate>{new Ipv4DeviceTemplate{Name="ATÖLYE",Pattern="10.x.x.2"}};
                var merge=DevicePackage.Plan(package,devices,templates);
                Expect(merge.Devices.Count==1&&merge.Devices[0].Address=="10.5.0.5"&&merge.DuplicateDevices==2
                    &&merge.Templates.Count==1&&merge.DuplicateTemplates==1&&devices[0].Name=="Keep"&&devices[0].IsChecked
                    &&templates[0].Pattern=="10.x.x.2"&&File.ReadAllText(path)==body,"preview merge deduplicates, doesn't overwrite or write input");
                var roundtrip=Path.Combine(folder,"roundtrip.json");
                var saved=DevicePackage.Write(roundtrip,merge.Devices,merge.Templates,false);
                var loaded=DevicePackage.Read(roundtrip);
                Expect(saved.Devices==1&&saved.Templates==1&&loaded.Devices[0].Mac=="001122334455"
                    &&loaded.Templates[0].Pattern=="10.x.6.x"&&!loaded.Devices[0].IsChecked,"actual export/import JSON round trip");
                File.WriteAllText(path,body.Replace("\"version\":1","\"version\":2"));
                Reject(()=>DevicePackage.Read(path),"unsupported schema version rejected");
                File.WriteAllText(path,body.Replace("\"version\":1","\"version\":1,\"version\":1"));
                Reject(()=>DevicePackage.Read(path),"duplicate envelope key rejected");
                File.WriteAllText(path,body+" {\"junk\":1}");
                Reject(()=>DevicePackage.Read(path),"trailing JSON rejected");
                File.WriteAllBytes(path,new byte[1024*1024+1]);
                Reject(()=>DevicePackage.Read(path),"maximum file size enforced");
            }finally{Directory.Delete(folder,true);}
            return 0;
        }
    }
}
