using System;
using System.Net;

namespace PCManager {
    internal static class DeviceMac {
        internal static bool Normalize(string text,out string compact){
            compact=(text??"").Trim();
            if(compact.Length==0)return true;
            if(compact.Length==17){
                char separator=compact[2];
                if(separator!=':'&&separator!='-')return false;
                for(int i=2;i<17;i+=3)if(compact[i]!=separator)return false;
                compact=compact.Replace(separator.ToString(),"");
            }
            if(compact.Length!=12)return false;
            foreach(char c in compact)if(!Uri.IsHexDigit(c))return false;
            compact=compact.ToUpperInvariant();return true;
        }
        internal static string Display(string text){
            if(!Normalize(text,out var value)||value.Length!=12)return "";
            return string.Join(":",new[]{value.Substring(0,2),value.Substring(2,2),value.Substring(4,2),
                value.Substring(6,2),value.Substring(8,2),value.Substring(10,2)});
        }
        internal static string ObservedText(string expected,string actual){
            string found=Display(actual);
            if(found.Length==0)return "—";
            string saved=Display(expected);
            if(saved.Length==0)return found;
            return found+(found==saved?" · Eşleşti":" · Farklı");
        }
        internal static bool CanResolve(IPAddress ip,uint routeType,uint adapter){
            if(ip==null||adapter==0||routeType!=3||IPAddress.IsLoopback(ip))return false; // MIB_IPROUTE_TYPE_DIRECT
            var bytes=ip.GetAddressBytes();
            return bytes.Length==4&&bytes[0]>0&&bytes[0]<224;
        }
        internal static string ReadBytes(byte[] value,uint count){
            if(value==null||value.Length<6||count!=6||(value[0]&1)!=0)return null;
            int nonzero=0;for(int i=0;i<6;i++)nonzero|=value[i];
            return nonzero==0?null:BitConverter.ToString(value,0,6).Replace("-",":");
        }
    }
}
