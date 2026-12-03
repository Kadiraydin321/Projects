use super::{expected_mac, port_safely_resettable};
use std::{ffi::c_void, net::Ipv4Addr, ptr};
type Handle = *mut c_void;
const BAD: Handle = -1isize as Handle;
#[repr(C)] struct Guid { a:u32,b:u16,c:u16,d:[u8;8] }
const HUB:Guid=Guid{a:0xf18a0e88,b:0xc30c,c:0x11d0,d:[0x88,0x15,0,0xa0,0xc9,6,0xbe,0xd8]};
#[repr(C)] struct Interface { size:u32, guid:Guid, flags:u32, reserved:usize }
#[repr(C)] struct Version { size:u32,major:u32,minor:u32,build:u32,platform:u32,pack:[u16;128] }
#[link(name="setupapi")] extern "system" {
    fn SetupDiGetClassDevsW(guid:*const Guid, enumerator:*const u16,parent:Handle,flags:u32)->Handle;
    fn SetupDiEnumDeviceInterfaces(set:Handle, dev:Handle,guid:*const Guid,index:u32, out:*mut Interface)->i32;
    fn SetupDiGetDeviceInterfaceDetailW(set:Handle,data:*mut Interface,detail:*mut u8,size:u32,needed:*mut u32,dev:Handle)->i32;
    fn SetupDiDestroyDeviceInfoList(set:Handle)->i32;
}
#[link(name="kernel32")] extern "system" {
    fn CreateFileW(name:*const u16,access:u32,share:u32,security:Handle,disp:u32,flags:u32,template:Handle)->Handle;
    fn DeviceIoControl(h:Handle,code:u32,input:Handle,ins:u32,output:Handle,outs:u32,len:*mut u32,overlapped:Handle)->i32;
    fn CloseHandle(h:Handle)->i32;
    fn GetSystemDirectoryW(out:*mut u16,size:u32)->u32;
}
#[link(name="iphlpapi")] extern "system" {
    fn IcmpCreateFile()->Handle;
    fn IcmpCloseHandle(h:Handle)->i32;
    fn IcmpSendEcho(h:Handle,addr:u32,data:Handle,len:u16,options:Handle,reply:Handle,size:u32,timeout:u32)->u32;
    fn SendARP(dest:u32,src:u32,addr:*mut u32,len:*mut u32)->u32;
    fn GetBestRoute(dest:u32,src:u32,row:*mut u32)->u32;
}
#[link(name="ntdll")] extern "system" { fn RtlGetVersion(version:*mut Version)->i32; }
#[link(name="user32")] extern "system" { fn MessageBoxW(h:Handle,text:*const u16,title:*const u16,flags:u32)->i32; }

struct HubFile(Handle);
impl Drop for HubFile {fn drop(&mut self){unsafe{CloseHandle(self.0);}}}
struct SetupList(Handle);
impl Drop for SetupList {fn drop(&mut self){unsafe{SetupDiDestroyDeviceInfoList(self.0);}}}
struct Icmp(Handle);
impl Drop for Icmp {fn drop(&mut self){unsafe{IcmpCloseHandle(self.0);}}}
fn wide(s:&str)->Vec<u16>{s.encode_utf16().chain(Some(0)).collect()}
pub fn show_error(e:&str){unsafe{MessageBoxW(ptr::null_mut(),wide(e).as_ptr(),wide("PC Manager").as_ptr(),0x10);}}
pub fn system_dir()->Result<std::path::PathBuf,String>{
    let mut b=[0u16;1024]; let n=unsafe{GetSystemDirectoryW(b.as_mut_ptr(),b.len() as u32)} as usize;
    if n==0 || n>=b.len(){return Err("Windows sistem klasörü bulunamadı.".into());}
    Ok(std::path::PathBuf::from(String::from_utf16_lossy(&b[..n])))
}
pub fn ping(ip:Ipv4Addr,count:u32,wanted:&str)->Result<String,String>{
    let h=unsafe{IcmpCreateFile()}; if h==BAD {return Err(format!("ICMP: {}",std::io::Error::last_os_error()));}
    let h=Icmp(h); let addr=u32::from_ne_bytes(ip.octets());
    let mut results=Vec::new();
    for _ in 0..count {
        let mut payload=[0u8;32]; let mut reply=[0u64;32];
        let n=unsafe{IcmpSendEcho(h.0,addr,payload.as_mut_ptr().cast(),payload.len() as u16,ptr::null_mut(),reply.as_mut_ptr().cast(),std::mem::size_of_val(&reply) as u32,900)};
        if n>0 {
            // ICMP_ECHO_REPLY: Address, Status and RoundTripTime precede aligned pointers.
            let bytes=unsafe{std::slice::from_raw_parts(reply.as_ptr().cast::<u8>(),16)};
            if u32::from_ne_bytes(bytes[4..8].try_into().unwrap())==0{
                results.push(u32::from_ne_bytes(bytes[8..12].try_into().unwrap()));
            }
        }
    }
    let mac=if wanted.is_empty() {"—".into()} else if results.is_empty() {"Doğrulanamadı (ping yanıtı yok)".into()} else {
        let mut row=[0u32;14]; let mut hw=[0u32;2]; let mut len=6u32;
        if unsafe{GetBestRoute(addr,0,row.as_mut_ptr())}!=0 || row[3]!=0 && row[3]!=addr
            || unsafe{SendARP(addr,0,hw.as_mut_ptr(),&mut len)}!=0 || len!=6 {
            "Doğrulanamadı (yerel ağ dışında veya ARP yok)".into()
        } else {
            let first=hw[0].to_ne_bytes();let last=hw[1].to_ne_bytes();
            let got=first.iter().chain(&last[..2]).map(|b|format!("{:02X}",b)).collect::<Vec<_>>().join("");
            if Some(got.clone())==expected_mac(wanted) {"Eşleşti".into()} else {format!("Farklı: {}",got)}
        }
    };
    Ok(format!("{}\t{}\t{}\t{}",results.len(),count,results.iter().map(u32::to_string).collect::<Vec<_>>().join(", "),mac))
}

fn hubs()->Result<Vec<String>,String>{
    let h=unsafe{SetupDiGetClassDevsW(&HUB,ptr::null(),ptr::null_mut(),0x12)};
    if h==BAD{return Err(format!("USB hub listesi: {}",std::io::Error::last_os_error()));}
    let h=SetupList(h);let mut paths=Vec::new();
    for index in 0..2048 {
        let mut iface:Interface=unsafe{std::mem::zeroed()};
        iface.size=std::mem::size_of::<Interface>() as u32;
        if unsafe{SetupDiEnumDeviceInterfaces(h.0,ptr::null_mut(),&HUB,index,&mut iface)}==0 {
            let e=std::io::Error::last_os_error();if e.raw_os_error()==Some(259){break} else {return Err(format!("USB hub: {}",e));}
        }
        let mut n=0u32; unsafe{SetupDiGetDeviceInterfaceDetailW(h.0,&mut iface,ptr::null_mut(),0,&mut n,ptr::null_mut());}
        if !(8..=65536).contains(&n){continue}
        let mut raw=vec![0u32;(n as usize+3)/4];raw[0]=if cfg!(target_pointer_width="64"){8}else{6};
        if unsafe{SetupDiGetDeviceInterfaceDetailW(h.0,&mut iface,raw.as_mut_ptr().cast(),n,&mut n,ptr::null_mut())}==0{continue}
        let p=unsafe{std::slice::from_raw_parts(raw.as_ptr().cast::<u16>().add(2),n as usize/2-2)};
        let end=p.iter().position(|v|*v==0).unwrap_or(p.len());
        paths.push(String::from_utf16_lossy(&p[..end]));
    }
    paths.sort_unstable(); Ok(paths)
}
fn open(path:&str,write:bool)->Result<HubFile,String>{
    let name=wide(path);
    let h=unsafe{CreateFileW(name.as_ptr(),if write{0x40000000}else{0},3,ptr::null_mut(),3,0,ptr::null_mut())};
    if h==BAD {Err(std::io::Error::last_os_error().to_string())} else {Ok(HubFile(h))}
}
fn ctl(h:&HubFile,fun:u32,b:&mut[u8])->Result<usize,String>{
    let mut got=0; let p=b.as_mut_ptr().cast(); let n=b.len() as u32;
    if unsafe{DeviceIoControl(h.0,0x220000|(fun<<2),p,n,p,n,&mut got,ptr::null_mut())}==0 {
        Err(std::io::Error::last_os_error().to_string())
    } else {Ok(got as usize)}
}
fn u16at(b:&[u8],i:usize)->u16{u16::from_le_bytes([b[i],b[i+1]])}
fn u32at(b:&[u8],i:usize)->u32{u32::from_le_bytes(b[i..i+4].try_into().unwrap())}
fn supports_cycle()->bool{
    let mut v:Version=unsafe{std::mem::zeroed()};v.size=std::mem::size_of::<Version>() as u32;
    (unsafe{RtlGetVersion(&mut v)})==0 && (v.major>6 || v.major==6 && v.minor>=2)
}
fn descriptor(h:&HubFile,port:u32,kind:u8,index:u8,lang:u16,len:u16)->Result<Vec<u8>,String>{
    let mut b=vec![0u8;12+len as usize];
    b[..4].copy_from_slice(&port.to_le_bytes());b[4]=0x80;b[5]=6;b[6]=index;b[7]=kind;
    b[8..10].copy_from_slice(&lang.to_le_bytes());b[10..12].copy_from_slice(&len.to_le_bytes());
    let n=ctl(h,260,&mut b)?;
    Ok(b[12..n.clamp(12,b.len())].to_vec())
}
fn product(h:&HubFile,port:u32,index:u8)->Option<String>{
    if index==0{return None}
    let langs=descriptor(h,port,3,0,0,255).ok()?;
    if langs.len()<4 || langs[1]!=3{return None}
    let s=descriptor(h,port,3,index,u16at(&langs,2),255).ok()?;
    if s.len()<2 || s[1]!=3{return None}
    let text=String::from_utf16_lossy(&s[2..usize::from(s[0]).clamp(2,s.len())].chunks_exact(2).map(|v|u16at(v,0)).collect::<Vec<_>>());
    let text=text.replace(|c:char|c.is_control()," ");
    if text.trim().is_empty(){None}else{Some(text)}
}
fn video_only(h:&HubFile,port:u32,class:u8,hub:bool,configurations:u8)->bool{
    if hub || configurations!=1 || !matches!(class,0|0x0e|0xef){return false}
    let header=match descriptor(h,port,2,0,0,9){Ok(b) if b.len()>=9 && b[1]==2=>b,_=>return false};
    let total=u16at(&header,2);
    if !(9..=4096).contains(&total){return false}
    let data=match descriptor(h,port,2,0,0,total){Ok(b) if b.len()==total as usize=>b,_=>return false};
    let mut i=0; let mut classes=Vec::new();
    while i+2<=data.len() {
        let len=data[i] as usize;
        if len<2 || i+len>data.len(){return false}
        if data[i+1]==4 {if len<9 {return false} classes.push(data[i+5]);}
        i+=len;
    }
    i==data.len() && port_safely_resettable(class,&classes,hub)
}
struct Port {state:u32, id:String, product_index:u8, can_try:bool}
fn port_info(h:&HubFile,p:u32,cycle:bool)->Result<Port,String>{
    let mut b=[0u8;1024];b[..4].copy_from_slice(&p.to_le_bytes());
    if ctl(h,274,&mut b)?<35{return Err("Eksik USB port yanıtı.".into())}
    let state=u32at(&b,31); let id=format!("{:04X}:{:04X}",u16at(&b,12),u16at(&b,14));
    Ok(Port{state,id,product_index:b[19],can_try:state==1 && cycle && video_only(h,p,b[8],b[24]!=0,b[21])})
}
pub fn usb_list()->Result<String,String>{
    let cycle=supports_cycle();let mut list=Vec::new();let mut errors=0;
    for (i,path) in hubs()?.into_iter().enumerate(){
        let h=match open(&path,false).or_else(|_|open(&path,true)){Ok(v)=>v,Err(_)=>{errors+=1;continue}};
        let mut node=[0u8;80];
        if ctl(&h,258,&mut node).map_or(true,|n|n<7){errors+=1;continue}
        for p in 1..=node[6] as u32{
            match port_info(&h,p,cycle){
                Ok(a)=>{
                    let state=match a.state{0=>"Boş",1=>"Bağlı",2=>"Numaralandırma hatası",3=>"Genel hata",4=>"Aşırı akım",_=>"Bağlantı hatası"};
                    let id=if a.state==1{a.id.as_str()}else{""};
                    let name=if a.state==1{product(&h,p,a.product_index).unwrap_or_default()}else{String::new()};
                    list.push(format!("{}\t{}\t{}\t{}\t{}\t{}\t{}",i+1,p,state,id,name,u8::from(a.can_try),path));
                },
                Err(_)=>list.push(format!("{}\t{}\tOkunamadı\t\t\t0\t{}",i+1,p,path))
            }
        }
    }
    list.push(format!("#\t{}",errors)); Ok(list.join("\n"))
}
pub fn usb_reset(path:&str,port:&str,expected:&str)->Result<String,String>{
    if !supports_cycle(){return Err("Bu Windows sürümü USB port sıfırlamayı desteklemiyor.".into())}
    let p=port.parse::<u32>().ok().filter(|p| (1..=255).contains(p)).ok_or("Geçersiz USB portu.")?;
    if !hubs()?.iter().any(|s|s==path){return Err("USB hub artık mevcut değil.".into())}
    let h=open(path,true)?;
    let a=port_info(&h,p,true)?;
    if !a.can_try || a.id!=expected {return Err("Aygıt değişti veya bu port güvenli biçimde sıfırlanamıyor.".into())}
    let mut b=[0u8;8]; b[..4].copy_from_slice(&p.to_le_bytes());
    ctl(&h,273,&mut b).map_err(|e|format!("Hub/sürücü sıfırlama isteğini kabul etmedi: {}",e))?;
    if u32at(&b,4)!=0{return Err(format!("USB sürücüsü hata döndürdü: 0x{:08X}",u32at(&b,4)))}
    Ok(String::new())
}
