using System;
using System.Net;
using PCManager;

static class Program {
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static void Main(){
        const string expected="021122334455",seen="02:11:22:33:44:55";
        Check(DeviceMac.Display(expected)==seen&&DeviceMac.Display("02-11-22-33-44-55")==seen,
            "show six pairs with colons independently of storage format");
        Check(DeviceMac.ObservedText(expected,seen)==seen+" · Eşleşti","a matching address remains visible");
        Check(DeviceMac.ObservedText(expected,"02:11:22:33:44:56")=="02:11:22:33:44:56 · Farklı","keep actual value on mismatch");
        Check(DeviceMac.ObservedText(null,seen)==seen&&DeviceMac.ObservedText("",seen)==seen,"unspecified expected address has no status text");
        Check(DeviceMac.ObservedText(expected,null)=="—"&&DeviceMac.Display(null)=="","no invented address");
        Check(!DeviceMac.Normalize("02-11:22-33-44-55",out _)&&!DeviceMac.Normalize("02:11:22:33:44:5Z",out _),"reject ambiguous separator and nonhex");
        Check(DeviceMac.CanResolve(IPAddress.Parse("192.0.2.25"),3,4)&&!DeviceMac.CanResolve(IPAddress.Parse("192.0.2.25"),4,4)&&
            !DeviceMac.CanResolve(IPAddress.Loopback,3,4)&&!DeviceMac.CanResolve(IPAddress.Parse("224.0.0.1"),3,4),
            "direct configured device only; never gateway, loopback or multicast");
        Check(DeviceMac.ReadBytes(new byte[]{2,17,34,51,68,85,0,0},6)==seen&&
            DeviceMac.ReadBytes(new byte[8],6)==null&&DeviceMac.ReadBytes(new byte[]{255,255,255,255,255,255},6)==null,
            "read actual six bytes; reject unusable hardware addresses");
    }
}
