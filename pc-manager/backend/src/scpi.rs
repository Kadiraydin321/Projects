use std::{collections::VecDeque, io::{BufRead,BufReader,Read,Write}, net::{Ipv4Addr,TcpListener,TcpStream}, sync::{Arc,Mutex,atomic::{AtomicUsize,Ordering}}, thread, time::Duration};

#[derive(Clone,Copy,PartialEq,Eq,Debug)] enum Kind { Network,Spectrum,Generator }
const NETWORK:&[&str]=&["E5071C","E5063A","N5221B","N5222B","N5231B","N5242B","P9374A"];
const SPECTRUM:&[&str]=&["N9000B","N9010B","N9020A","N9020B","N9030B","N9038A","N9320B"];
const GENERATOR:&[&str]=&["N5171B","N5172B","N5181B","N5182B","E8257D","33500B","N5166B"];
fn kind(model:&str)->Option<Kind>{
    if NETWORK.contains(&model){Some(Kind::Network)}else if SPECTRUM.contains(&model){Some(Kind::Spectrum)}
    else if GENERATOR.contains(&model){Some(Kind::Generator)}else{None}
}
pub fn models()->String{
    [("Ağ analizörü",NETWORK),("Spektrum analizörü",SPECTRUM),("Sinyal jeneratörü",GENERATOR)].iter()
        .flat_map(|(name,models)| models.iter().map(move |model| format!("{}\t{}",model,name))).collect::<Vec<_>>().join("\n")
}
fn verify(ip:&str,port:&str,model:&str)->Result<(Ipv4Addr,u16),String>{
    if kind(model).is_none(){return Err("Listeden bir Keysight modeli seçin.".into())}
    let ip=super::ipv4(ip)?;let port=port.parse::<u16>().ok().filter(|p|*p!=0).ok_or("Port 1–65535 arasında olmalıdır.")?;
    if ip.is_unspecified() || ip.is_multicast() || ip.is_broadcast(){return Err("Belirli bir yerel IPv4 adresi girin; tüm arayüzlere yayın yapılmaz.".into())}
    Ok((ip,port))
}

struct Instrument {
    model:String,kind:Kind,output:bool,freq:f64,start:f64,stop:f64,points:usize,power:f64,
    errors:VecDeque<&'static str>
}
impl Instrument {
    fn new(model:&str)->Self{
        Self{model:model.into(),kind:kind(model).unwrap(),output:false,freq:1.0e9,start:0.9e9,stop:1.1e9,points:201,power:-20.0,errors:VecDeque::new()}
    }
    fn error(&mut self,message:&'static str,query:bool)->Option<String>{
        if self.errors.len()<16{self.errors.push_back(message)}
        if query{Some(String::new())}else{None}
    }
    fn trace(&self,sdata:bool)->String{
        let count=self.points;
        let mut data=Vec::with_capacity(count*if sdata{2}else{1});
        for i in 0..count{
            let x=(i as f64)/(count-1) as f64;
            let f=self.start+x*(self.stop-self.start);
            let peak=(-(f-self.freq).powi(2)/(0.06*(self.stop-self.start)).powi(2)).exp();
            if sdata{
                let mag=0.10+0.8*peak;let phi=x*std::f64::consts::TAU;
                data.push(format!("{:.6}",mag*phi.cos()));data.push(format!("{:.6}",mag*phi.sin()));
            }else if self.kind==Kind::Network {
                data.push(format!("{:.4}",20.0*(0.10+0.8*peak).log10()));
            }else{
                let noise=((i*29%37) as f64)/30.0;
                data.push(format!("{:.3}",-95.0+noise+65.0*peak));
            }
        }
        data.join(",")
    }
    fn cmd(&mut self,input:&str)->Option<String>{
        let t=input.trim().trim_start_matches(':').to_ascii_uppercase();
        let mut parts=t.splitn(2,char::is_whitespace);
        let path=parts.next().unwrap_or("");let arg=parts.next().unwrap_or("").trim();let query=path.ends_with('?');
        let head=path.trim_end_matches('?');
        let value=||arg.parse::<f64>().ok().filter(|v|v.is_finite());
        const RANGE:&str="-222,\"Data out of range\"";
        const BAD:&str="-104,\"Data type error\"";
        const UNKNOWN:&str="-113,\"Undefined header\"";
        match (head,query){
            ("",_)=>None,
            ("*IDN",true)=>Some(format!("Keysight Technologies,{},SIM0000001,PCMANAGER-1.0",self.model)),
            ("*RST",false)=>{*self=Self::new(&self.model);None},
            ("*CLS",false)=>{self.errors.clear();None},
            ("*OPC",true)=>Some("1".into()),
            ("*WAI"|"INIT"|"INIT:IMM"|"INITIATE:IMMEDIATE"|"ABOR"|"ABORT",false)=>None,
            ("SYST:ERR"|"SYSTEM:ERROR"|"SYST:ERR:NEXT",true)=>Some(self.errors.pop_front().unwrap_or("0,\"No error\"").into()),
            ("SYST:VERS"|"SYSTEM:VERSION",true)=>Some("1999.0".into()),
            ("CALC:DATA"|"CALCULATE:DATA"|"CALC1:DATA"|"CALCULATE1:DATA",true) if self.kind==Kind::Network=>{
                match arg {""|"FDATA"=>Some(self.trace(false)),"SDATA"=>Some(self.trace(true)),_=>self.error(BAD,true)}
            },
            ("TRAC:DATA"|"TRACE:DATA"|"TRAC"|"TRACE",true) if self.kind==Kind::Spectrum=>{
                if matches!(arg,""|"TRACE1"|"TRAC1"){Some(self.trace(false))}else{self.error(BAD,true)}
            },
            ("OUTP"|"OUTPUT"|"OUTP:STAT"|"OUTPUT:STATE",true) if self.kind==Kind::Generator=>Some(u8::from(self.output).to_string()),
            ("OUTP"|"OUTPUT"|"OUTP:STAT"|"OUTPUT:STATE",false) if self.kind==Kind::Generator=>{
                match arg{"ON"|"1"=>self.output=true,"OFF"|"0"=>self.output=false,_=>return self.error(BAD,false)};None
            },
            ("POW"|"POWER"|"POW:LEV"|"POWER:LEVEL"|"SOUR:POW"|"SOURCE:POWER"|"SOUR:POW:LEV"|"SOURCE:POWER:LEVEL",_) if self.kind==Kind::Generator=>{
                if query{Some(self.power.to_string())}
                else{match value(){Some(v) if (-160.0..=30.0).contains(&v)=>{self.power=v;None},_=>self.error(RANGE,false)}}
            },
            ("FREQ"|"FREQUENCY"|"FREQ:CENT"|"FREQUENCY:CENTER"|"SOUR:FREQ"|"SOURCE:FREQUENCY"|"SENS:FREQ:CENT"|"SENSE:FREQUENCY:CENTER",_)=>{
                if query{Some(self.freq.to_string())}
                else{match value(){Some(v) if (1.0..=110e9).contains(&v)=>{
                    if self.kind!=Kind::Generator {let h=(self.stop-self.start)/2.0; self.start=(v-h).max(1.0);self.stop=v+h;}
                    self.freq=v;None
                },_=>self.error(RANGE,false)}}
            },
            ("FREQ:STAR"|"FREQUENCY:START"|"SENS:FREQ:STAR"|"SENSE:FREQUENCY:START",_) if self.kind!=Kind::Generator=>{
                if query{Some(self.start.to_string())}
                else{match value(){Some(v) if v>=1.0 && v<self.stop=>{self.start=v;self.freq=(self.start+self.stop)/2.0;None},_=>self.error(RANGE,false)}}
            },
            ("FREQ:STOP"|"FREQUENCY:STOP"|"SENS:FREQ:STOP"|"SENSE:FREQUENCY:STOP",_) if self.kind!=Kind::Generator=>{
                if query{Some(self.stop.to_string())}
                else{match value(){Some(v) if v>self.start && v<=110e9=>{self.stop=v;self.freq=(self.start+self.stop)/2.0;None},_=>self.error(RANGE,false)}}
            },
            ("FREQ:SPAN"|"FREQUENCY:SPAN"|"SENS:FREQ:SPAN"|"SENSE:FREQUENCY:SPAN",_) if self.kind!=Kind::Generator=>{
                if query{Some((self.stop-self.start).to_string())}
                else{match value(){Some(v) if v>=1.0 && self.freq-v/2.0>=1.0 && self.freq+v/2.0<=110e9=>{
                    self.start=self.freq-v/2.0;self.stop=self.freq+v/2.0;None
                },_=>self.error(RANGE,false)}}
            },
            ("SWE:POIN"|"SWEEP:POINTS"|"SENS:SWE:POIN"|"SENSE:SWEEP:POINTS",_) if self.kind!=Kind::Generator=>{
                if query{Some(self.points.to_string())}
                else{match arg.parse::<usize>(){Ok(v) if (2..=4001).contains(&v)=>{self.points=v;None},_=>self.error(RANGE,false)}}
            },
            _=>self.error(UNKNOWN,query)
        }
    }
    fn line(&mut self,input:&str)->Option<String>{
        let out=input.split(';').filter_map(|cmd|self.cmd(cmd)).collect::<Vec<_>>();
        if out.is_empty(){None}else{Some(out.join(";")+"\n")}
    }
}

fn peer(stream:TcpStream,state:&Mutex<Instrument>)->std::io::Result<()>{
    stream.set_read_timeout(Some(Duration::from_secs(90)))?;
    stream.set_write_timeout(Some(Duration::from_secs(5)))?;
    let mut stream=BufReader::new(stream);
    loop{
        let mut data=Vec::new();
        let n=(&mut stream).take(4097).read_until(b'\n',&mut data)?;
        if n==0 || n>4096 || data.last()!=Some(&b'\n'){break}
        if let Ok(line)=std::str::from_utf8(&data){
            let result=state.lock().map_err(|_|std::io::ErrorKind::Other)?.line(line);
            if let Some(reply)=result{stream.get_mut().write_all(reply.as_bytes())?;}
        }
    }
    Ok(())
}
fn serve<F:Fn()->bool>(listener:TcpListener,model:&str,stopping:F)->Result<(),String>{
    listener.set_nonblocking(true).map_err(|e|e.to_string())?;
    let state=Arc::new(Mutex::new(Instrument::new(model)));let active=Arc::new(AtomicUsize::new(0));
    while !stopping(){
        match listener.accept(){
            Ok((stream,_))=>{
                if active.fetch_add(1,Ordering::AcqRel)>=16 {active.fetch_sub(1,Ordering::AcqRel);continue}
                let state=state.clone();let slots=active.clone();
                if thread::Builder::new().spawn(move||{let _=peer(stream,&state);slots.fetch_sub(1,Ordering::AcqRel);}).is_err(){
                    active.fetch_sub(1,Ordering::AcqRel);
                }
            }
            Err(e) if e.kind()==std::io::ErrorKind::WouldBlock=>thread::sleep(Duration::from_millis(40)),
            Err(e) if e.kind()==std::io::ErrorKind::Interrupted=>continue,
            Err(e)=>return Err(e.to_string())
        }
    }
    Ok(())
}

#[cfg(windows)]
mod daemon {
    use super::*;
    use std::{ffi::c_void,path::PathBuf,process::{Command,Stdio},os::windows::process::CommandExt,ptr,time::Instant};
    type Handle=*mut c_void;
    #[link(name="kernel32")] extern "system" {
        fn CreateEventW(sa:Handle,manual:i32,initial:i32,name:*const u16)->Handle;
        fn OpenEventW(access:u32,inherit:i32,name:*const u16)->Handle;
        fn SetEvent(h:Handle)->i32;
        fn WaitForSingleObject(h:Handle,ms:u32)->u32;
        fn CloseHandle(h:Handle)->i32;
        fn GetLastError()->u32;
    }
    struct Event(Handle);
    impl Drop for Event{fn drop(&mut self){unsafe{CloseHandle(self.0);}}}
    fn w(s:&str)->Vec<u16>{s.encode_utf16().chain(Some(0)).collect()}
    #[link(name="shell32")] extern "system" {
        fn SHGetFolderPathW(hwnd:Handle, folder:i32, token:Handle, flags:u32, path:*mut u16)->i32;
    }
    fn status_root(folder:&std::path::Path)->Result<PathBuf,String>{
        if !folder.join(".pcmanager-installed").is_file(){return Ok(folder.to_path_buf())}
        let mut path=[0u16;260];
        // CSIDL_LOCAL_APPDATA | CSIDL_FLAG_CREATE. Avoid inheriting a mutable environment override.
        let code=unsafe{SHGetFolderPathW(ptr::null_mut(),0x801c,ptr::null_mut(),0,path.as_mut_ptr())};
        if code<0{return Err(format!("Kullanıcı ayar klasörü bulunamadı (0x{:08X}).",code as u32))}
        let end=path.iter().position(|p|*p==0).unwrap_or(path.len());
        if end==0{return Err("Kullanıcı ayar klasörü boş.".into())}
        use std::os::windows::ffi::OsStringExt;
        let dest=PathBuf::from(std::ffi::OsString::from_wide(&path[..end])).join("PC Manager");
        std::fs::create_dir_all(&dest).map_err(|e|e.to_string())?;
        Ok(dest)
    }
    struct Scope { id:String, path:PathBuf }
    impl Scope {
        fn new()->Result<Self,String>{
            let exe=std::env::current_exe().map_err(|e|e.to_string())?;
            let folder=exe.parent().ok_or("Program yolu bulunamadı.")?;
            let mut hash=0xcbf29ce484222325u64;
            for b in folder.to_string_lossy().to_lowercase().bytes(){hash=(hash^b as u64).wrapping_mul(0x100000001b3);}
            Ok(Self{id:format!("Local\\PCManagerSCPI_{:016x}",hash),path:status_root(folder)?.join("scpi-durum.txt")})
        }
        fn name(&self,s:&str)->Vec<u16>{w(&format!("{}_{}",self.id,s))}
        fn get(&self,s:&str,access:u32)->Option<Event>{
            let h=unsafe{OpenEventW(access,0,self.name(s).as_ptr())};if h.is_null(){None}else{Some(Event(h))}
        }
        fn new_event(&self,s:&str)->Result<Event,String>{
            let n=self.name(s);let h=unsafe{CreateEventW(ptr::null_mut(),1,0,n.as_ptr())};
            let last=unsafe{GetLastError()};
            if h.is_null(){return Err(format!("SCPI işlem durumu oluşturulamadı: {}",last))}
            let e=Event(h);
            if last==183{Err("Bu klasörde SCPI sunucusu çalışıyor veya başlıyor.".into())}else{Ok(e)}
        }
    }
    pub fn run(a:&[String])->Result<String,String>{
        let scope=Scope::new()?;
        match a[0].as_str(){
            "scpi-status" if a.len()==1=>{
                if scope.get("ready",0x100000).is_some(){
                    std::fs::read_to_string(scope.path).map_err(|e|format!("Sunucu çalışıyor, durum bilgisi okunamadı: {}",e))
                } else {Ok(String::new())}
            }
            "scpi-stop" if a.len()==1=>{
                let e=match scope.get("stop",2){Some(e)=>e,None=>return Ok(String::new())};
                if unsafe{SetEvent(e.0)}==0 {return Err("Durdurma sinyali gönderilemedi.".into())}
                drop(e);
                for _ in 0..70{
                    if scope.get("stop",0x100000).is_none(){return Ok(String::new())}
                    thread::sleep(Duration::from_millis(45));
                }
                Err("Sunucunun kapanışı doğrulanamadı.".into())
            }
            "scpi-start" | "scpi-daemon" if a.len()==4=>{
                let (ip,port)=verify(&a[1],&a[2],&a[3])?;
                if a[0]=="scpi-daemon"{
                    let stop=scope.new_event("stop")?;
                    let listener=TcpListener::bind((ip,port)).map_err(|e|e.to_string())?;
                    std::fs::write(&scope.path,format!("{}\t{}\t{}",ip,port,a[3])).map_err(|e|e.to_string())?;
                    let _ready=scope.new_event("ready")?;
                    return serve(listener,&a[3],||unsafe{WaitForSingleObject(stop.0,0)==0}).map(|_|String::new());
                }
                if scope.get("stop",0x100000).is_some(){return Err("Yeni model seçmek için mevcut sunucuyu durdurun.".into())}
                let spawn=|flags|Command::new(std::env::current_exe()?).args(["scpi-daemon",&a[1],&a[2],&a[3]])
                    .stdin(Stdio::null()).stdout(Stdio::null()).stderr(Stdio::null()).creation_flags(flags).spawn();
                let mut child=spawn(0x01000208).or_else(|e|if e.raw_os_error()==Some(5){spawn(0x208)}else{Err(e)}).map_err(|e|e.to_string())?;
                let timeout=Instant::now()+Duration::from_secs(5);
                while Instant::now()<timeout {
                    if let Some(status)=child.try_wait().map_err(|e|e.to_string())?{
                        return Err(format!("Sunucu başlatılamadı ({}). IP bu bilgisayara ait mi ve port boş mu?",status));
                    }
                    if scope.get("ready",0x100000).is_some(){
                        let state=std::fs::read_to_string(&scope.path).map_err(|e|e.to_string())?;
                        if state==format!("{}\t{}\t{}",ip,port,a[3]){return Ok(state)}
                        return Err("Bu klasörde başka bir SCPI sunucusu çalışıyor.".into());
                    }
                    thread::sleep(Duration::from_millis(40));
                }
                let _=child.kill();
                Err("SCPI sunucusunun başladığı doğrulanamadı.".into())
            }
            _=>Err("Geçersiz SCPI işlemi.".into())
        }
    }
}
#[cfg(windows)] pub use daemon::run;

#[cfg(test)]
mod tests{
    use super::*;
    #[test] fn generator_state(){
        let mut d=Instrument::new("N5182B");assert!(d.cmd("*IDN?").unwrap().contains("N5182B"));
        assert_eq!(d.line("FREQ 123000;POW -13;OUTP ON;*OPC?").unwrap(),"1\n");
        assert_eq!(d.line("FREQ?;POW?;OUTP?").unwrap(),"123000;-13;1\n");
        assert_eq!(d.line("*RST;OUTP?").unwrap(),"0\n");
    }
    #[test] fn traces_and_errors(){
        let mut v=Instrument::new("E5071C");v.cmd("SENS:SWE:POIN 11");
        assert_eq!(v.cmd("CALC:DATA? SDATA").unwrap().split(',').count(),22);
        let mut s=Instrument::new("N9020B");s.cmd("SWE:POIN 17");
        assert_eq!(s.cmd("TRAC:DATA? TRACE1").unwrap().split(',').count(),17);
        assert_eq!(s.cmd("OUTP?").unwrap(),"");assert!(s.cmd("SYST:ERR?").unwrap().starts_with("-113,"));
        assert!(s.cmd("SYST:ERR?").unwrap().starts_with("0,"));
        assert!(verify("0.0.0.0","5025","N9020B").is_err());
        assert_eq!(models().lines().count(),21);
    }
    #[test] fn tcp_lifecycle(){
        let listener=TcpListener::bind(("127.0.0.1",0)).unwrap();let addr=listener.local_addr().unwrap();
        let stop=Arc::new(std::sync::atomic::AtomicBool::new(false));let shared=stop.clone();
        let t=thread::spawn(move||serve(listener,"N5172B",||shared.load(Ordering::Acquire)).unwrap());
        let mut client=TcpStream::connect(addr).unwrap();client.set_read_timeout(Some(Duration::from_secs(3))).unwrap();
        client.write_all(b"*IDN?\n").unwrap();let mut line=String::new();BufReader::new(client).read_line(&mut line).unwrap();
        assert!(line.contains("N5172B"));stop.store(true,Ordering::Release);t.join().unwrap();
        assert!(TcpStream::connect(addr).is_err());
    }
}
