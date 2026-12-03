using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace PCManager {
    internal static class ScpiPortBinding {
        internal const int FirstPort=5025, PreferredRange=96;
        internal static TcpListener Start(IPAddress host,int requested,int previous,IEnumerable<int> reserved){
            if(requested!=0)return Bind(host,requested);
            var held=new HashSet<int>(reserved??Enumerable.Empty<int>());
            if(previous>0&&previous<=65535&&!held.Contains(previous)){
                var reused=TryAvailable(host,previous);if(reused!=null)return reused;
            }
            for(int port=FirstPort;port<FirstPort+PreferredRange;port++){
                if(port==previous||held.Contains(port))continue;
                var listener=TryAvailable(host,port);if(listener!=null)return listener;
            }
            for(int remaining=16;remaining>0;remaining--){
                var listener=Bind(host,0);
                if(!held.Contains(((IPEndPoint)listener.LocalEndpoint).Port))return listener;
                listener.Stop();
            }
            throw new InvalidOperationException("Uygun otomatik port bulunamadı.");
        }
        static TcpListener TryAvailable(IPAddress host,int port){
            try{return Bind(host,port);}
            catch(SocketException e) when(e.SocketErrorCode==SocketError.AddressAlreadyInUse||e.SocketErrorCode==SocketError.AccessDenied){
                return null;
            }
        }
        static TcpListener Bind(IPAddress host,int port){
            var listener=new TcpListener(host,port);
            try{listener.ExclusiveAddressUse=true;listener.Start(16);return listener;}
            catch{listener.Stop();throw;}
        }
    }
}
