use super::{ipv4, mask};
use std::process::Command;
#[cfg(windows)] use std::os::windows::process::CommandExt;

fn ps(s: &str) -> String { format!("'{}'", s.replace('\'', "''")) }
fn base64(bytes: &[u8]) -> String {
    const CHARS: &[u8] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::new();
    for x in bytes.chunks(3) {
        let a=x[0] as usize; let b=*x.get(1).unwrap_or(&0) as usize; let c=*x.get(2).unwrap_or(&0) as usize;
        out.push(CHARS[a>>2] as char); out.push(CHARS[((a&3)<<4)|(b>>4)] as char);
        out.push(if x.len()>1 {CHARS[((b&15)<<2)|(c>>6)] as char} else {'='});
        out.push(if x.len()>2 {CHARS[c&63] as char} else {'='});
    }
    out
}
pub fn run(a: &[String]) -> Result<String,String> {
    let action=a[0].as_str();
    let mut pre=format!("$action={}\n",ps(action));
    if action=="eth-list" {
        if a.len()!=1 {return Err("Geçersiz parametre.".into());}
    } else {
        let key=a.get(1).ok_or("Adaptör seçin.")?;
        if key.len()!=38 || !key.starts_with('{') || !key.ends_with('}') || !key[1..37].bytes().all(|b|b.is_ascii_hexdigit()||b==b'-') {
            return Err("Geçersiz adaptör kimliği.".into());
        }
        let dir=std::env::current_exe().map_err(|e|e.to_string())?.parent().ok_or("Program yolu yok.")?.to_path_buf();
        pre+=&format!("$adapterId={}\n$root={}\n", ps(key), ps(&dir.to_string_lossy()));
        if action=="eth-apply" {
            if a.len()!=7 || !matches!(a[2].as_str(),"0"|"1") { return Err("Geçersiz ağ yapılandırması.".into()); }
            if a[2]=="0" { ipv4(&a[3])?; mask(&a[4])?; if !a[5].is_empty() { ipv4(&a[5])?; } }
            let mut dns=Vec::new();
            for token in a[6].split(|c| c==','||c==';').map(str::trim).filter(|x|!x.is_empty()) {
                dns.push(ipv4(token)?.to_string());
            }
            if dns.len()>8 {return Err("En çok sekiz DNS adresi girin.".into());}
            pre+=&format!("$dhcp=({} -eq '1')\n$ip={}\n$mask={}\n$gateway={}\n$dns={}\n",
                ps(&a[2]),ps(&a[3]),ps(&a[4]),ps(&a[5]),ps(&dns.join(",")));
        } else if a.len()!=2 { return Err("Geçersiz geri yükleme isteği.".into()); }
    }
    let source=pre+include_str!("ethernet.ps1");
    let bytes: Vec<u8> = source.encode_utf16().flat_map(u16::to_le_bytes).collect();
    let exe=super::win::system_dir()?.join("WindowsPowerShell").join("v1.0").join("powershell.exe");
    let mut cmd=Command::new(exe);
    #[cfg(windows)] cmd.creation_flags(0x08000000);
    let res=cmd.args(["-NoProfile","-NonInteractive","-EncodedCommand",&base64(&bytes)]).output().map_err(|e|e.to_string())?;
    if res.status.success() { Ok(String::from_utf8_lossy(&res.stdout).into_owned()) }
    else {
        let msg=String::from_utf8_lossy(&res.stdout).trim().to_owned();
        Err(if msg.is_empty() { format!("Ağ işlemi başarısız: {}",String::from_utf8_lossy(&res.stderr)) } else {msg})
    }
}
