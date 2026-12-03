use super::folders::{linked,ticks};
use std::{fs::{self,File},io::{self,Read,Seek,SeekFrom},path::Path};
use std::fmt::Write;
const CHUNK:usize=64*1024;
const WIDTH:usize=16;
const WINDOWS:usize=16;
const TEXT_LIMIT:u64=128*1024;
const TEXT_CELLS:usize=1_000_000;

fn open(path:&Path)->Result<File,String>{
    let meta=fs::symlink_metadata(path).map_err(|e|e.to_string())?;
    if !meta.is_file() || linked(&meta){return Err("Bağlantı veya klasör değil, normal bir dosya seçin.".into())}
    File::open(path).map_err(|e|e.to_string())
}
fn block(f:&mut File,b:&mut[u8])->io::Result<usize>{
    let mut n=0;
    while n<b.len(){
        match f.read(&mut b[n..]){Ok(0)=>break,Ok(i)=>n+=i,Err(e) if e.kind()==io::ErrorKind::Interrupted=>{},Err(e)=>return Err(e)}
    }
    Ok(n)
}
fn hex(b:&[u8])->String{ (0..WIDTH).map(|i|match b.get(i){Some(v)=>format!("{:02X}",v),None=>"--".into()}).collect::<Vec<_>>().join(" ") }
fn hex_row(out:&mut String,offset:u64,a:&[u8],b:&[u8]){
    if a.is_empty()&&b.is_empty(){return}
    let mask=(0..WIDTH).map(|i|if a.get(i)!=b.get(i){'^'}else{'.'}).collect::<String>();
    writeln!(out,"H\t{:016X}\t{}\t{}\t{}",offset,hex(a),hex(b),mask).unwrap();
}
fn decode(bytes:&[u8])->Option<String>{
    let text=if bytes.starts_with(&[0xff,0xfe])||bytes.starts_with(&[0xfe,0xff]){
        if bytes.len()%2!=0{return None}
        let little=bytes[0]==0xff;
        let v=bytes[2..].chunks_exact(2).map(|b|if little{u16::from_le_bytes([b[0],b[1]])}else{u16::from_be_bytes([b[0],b[1]])})
            .collect::<Vec<_>>();
        String::from_utf16(&v).ok()?
    }else{std::str::from_utf8(bytes).ok()?.trim_start_matches('\u{feff}').to_string()};
    if text.chars().any(|c|c.is_control() && !matches!(c,'\t'|'\r'|'\n')){None}else{Some(text)}
}
fn text_lines(text:&str)->Vec<&str>{text.split_inclusive('\n').collect()}
fn label(s:&str)->String{s.trim_end_matches('\n').trim_end_matches('\r').chars().map(|c|if c=='\t'{'⇥'}else if c=='\r'{'␍'}else{c}).collect()}
fn text_diff(a:&str,b:&str)->Option<(String,usize,usize)>{
    let x=text_lines(a);let y=text_lines(b);
    let w=y.len()+1;
    let len=(x.len()+1).checked_mul(w)?;
    if len>TEXT_CELLS{return None}
    let mut lcs=vec![0u32;len];
    for i in (0..x.len()).rev(){
        for j in (0..y.len()).rev(){
            lcs[i*w+j]=if x[i]==y[j]{1+lcs[(i+1)*w+j+1]}else{lcs[(i+1)*w+j].max(lcs[i*w+j+1])};
        }
    }
    let(mut i,mut j,mut removed,mut added)=(0,0,0,0);
    let mut details=String::new();
    while i<x.len()||j<y.len(){
        if i<x.len()&&j<y.len()&&x[i]==y[j]{i+=1;j+=1;continue}
        if i<x.len()&&(j==y.len()||lcs[(i+1)*w+j]>=lcs[i*w+j+1]){
            let ending=if x[i].ends_with("\r\n"){" [CRLF]"}else if x[i].ends_with('\n'){" [LF]"}else{" [satır sonu yok]"};
            writeln!(&mut details,"T\t-\t{}\t\t{}{}",i+1,label(x[i]),ending).unwrap();
            i+=1;removed+=1;
        }else{
            let ending=if y[j].ends_with("\r\n"){" [CRLF]"}else if y[j].ends_with('\n'){" [LF]"}else{" [satır sonu yok]"};
            writeln!(&mut details,"T\t+\t\t{}\t{}{}",j+1,label(y[j]),ending).unwrap();
            j+=1;added+=1;
        }
    }
    Some((details,removed,added))
}
fn inspect(a:&mut File,b:&mut File,a_len:u64,b_len:u64,want_text:bool)->io::Result<(u64,Option<u64>,String)>{
    let mut x=vec![0u8;CHUNK];let mut y=vec![0u8;CHUNK];
    let mut offset=0u64;let mut differences=0u64;let mut first=None;
    let mut rows=String::new();let mut count=0;
    loop{
        let n=block(a,&mut x)?;let m=block(b,&mut y)?;let last=n.max(m);
        if last==0{break}
        for local in (0..last).step_by(WIDTH) {
            let aa=if local<n{&x[local..(local+WIDTH).min(n)]}else{&[]};
            let bb=if local<m{&y[local..(local+WIDTH).min(m)]}else{&[]};
            if aa==bb{continue}
            if count<WINDOWS{
                hex_row(&mut rows,offset+local as u64,aa,bb);
                count+=1;
            }
            for index in 0..aa.len().max(bb.len()){
                if aa.get(index)!=bb.get(index){
                    differences+=1;
                    first.get_or_insert(offset+(local+index) as u64);
                }
            }
        }
        offset=offset.checked_add(last as u64).ok_or(io::ErrorKind::InvalidData)?;
    }
    if offset!=a_len.max(b_len){return Err(io::Error::new(io::ErrorKind::Other,"Karşılaştırma sırasında dosya boyutu değişti."))}
    if differences==0{rows.push_str("!\tMetin ve bayt farkı yok.\n");}
    else if !want_text{rows.push_str("!\tİkili dosya: farklar hex adreslerine göre gösteriliyor.\n");}
    else if a_len>TEXT_LIMIT||b_len>TEXT_LIMIT{rows.push_str("!\tDosyalar metin farkı sınırını aştı; hex karşılaştırması tamamlandı.\n");}
    else{
        let mut u=Vec::new();let mut v=Vec::new();
        a.seek(SeekFrom::Start(0))?;b.seek(SeekFrom::Start(0))?;
        (&mut *a).take(TEXT_LIMIT+1).read_to_end(&mut u)?;(&mut *b).take(TEXT_LIMIT+1).read_to_end(&mut v)?;
        if u.len() as u64!=a_len||v.len() as u64!=b_len{return Err(io::Error::new(io::ErrorKind::Other,"Karşılaştırma sırasında dosya boyutu değişti."))}
        if let (Some(u),Some(v))=(decode(&u),decode(&v)){
            if let Some((lines,removed,added))=text_diff(&u,&v){
                if removed==0&&added==0{rows.push_str("!\tGörünen metin aynı; kodlama veya BOM baytları farklı.\n");}
                else{
                    writeln!(&mut rows,"!\tMetin farkı: {} eklenen, {} silinen satır.",added,removed).unwrap();
                    rows.push_str(&lines);
                }
            }else{rows.push_str("!\tSatır farkı sınırı aşıldı; hex karşılaştırması tamamlandı.\n");}
        }else{rows.push_str("!\tMetin kodlaması tanınmadı veya dosyalar ikili; hex karşılaştırması tamamlandı.\n");}
    }
    Ok((differences,first,rows))
}
fn binary_extension(p:&Path)->bool{p.extension().and_then(|v|v.to_str()).map_or(false,|v|v.eq_ignore_ascii_case("bin"))}
pub fn run(a:&str,b:&str)->Result<String,String>{
    let pa=Path::new(a);let pb=Path::new(b);
    let mut a=open(pa)?;let mut b=open(pb)?;
    let aa=a.metadata().map_err(|e|e.to_string())?;let bb=b.metadata().map_err(|e|e.to_string())?;
    let at=ticks(&aa);let bt=ticks(&bb);let al=aa.len();let bl=bb.len();
    let (count,first,rows)=inspect(&mut a,&mut b,al,bl,!binary_extension(pa)&&!binary_extension(pb)).map_err(|e|e.to_string())?;
    let aa2=a.metadata().map_err(|e|e.to_string())?;let bb2=b.metadata().map_err(|e|e.to_string())?;
    if aa2.len()!=al||bb2.len()!=bl||ticks(&aa2)!=at||ticks(&bb2)!=bt{return Err("Dosya karşılaştırma sırasında değişti. Yeniden dene.".into())}
    let a=at.map(|n|n.to_string()).unwrap_or_default();let b=bt.map(|n|n.to_string()).unwrap_or_default();
    let first=first.map(|n|format!("{:016X}",n)).unwrap_or_default();
    Ok(format!("#\t{}\t{}\t{}\t{}\t{}\t{}\n{}",al,bl,count,first,a,b,rows))
}
pub fn view(a:&str,b:&str,offset:&str)->Result<String,String>{
    let offset=offset.trim().trim_start_matches("0x").trim_start_matches("0X");
    let start=u64::from_str_radix(offset,16).map_err(|_|"Geçerli bir hex adresi girin (ör. 0x1F0).")?;
    let start=start/WIDTH as u64*WIDTH as u64;
    let mut a=open(Path::new(a))?;let mut b=open(Path::new(b))?;
    let len_a=a.metadata().map_err(|e|e.to_string())?.len();let len_b=b.metadata().map_err(|e|e.to_string())?.len();
    if start>=len_a.max(len_b){return Err("Adres her iki dosyanın da sonunu aşıyor.".into())}
    let mut x=[0u8;WIDTH*WINDOWS];let mut y=[0u8;WIDTH*WINDOWS];
    let get=|file:&mut File,len,buf:&mut[u8]|->io::Result<usize>{
        if start>=len{return Ok(0)}
        file.seek(SeekFrom::Start(start))?;block(file,buf)
    };
    let n=get(&mut a,len_a,&mut x).map_err(|e|e.to_string())?;let m=get(&mut b,len_b,&mut y).map_err(|e|e.to_string())?;
    let mut out=String::new();
    for i in (0..n.max(m)).step_by(WIDTH){
        let aa=if i<n{&x[i..(i+WIDTH).min(n)]}else{&[]};let bb=if i<m{&y[i..(i+WIDTH).min(m)]}else{&[]};
        let address=start.checked_add(i as u64).ok_or("Hex adresi taşması.")?;
        hex_row(&mut out,address,aa,bb);
    }
    Ok(out)
}
#[cfg(test)]
mod tests{
    use super::*;
    #[test] fn text_add_remove_and_line_endings(){
        let (s,r,a)=text_diff("a\r\nold\nstay","a\nnew\nstay").unwrap();
        assert_eq!((r,a),(2,2));assert!(s.contains("old [LF]"));assert!(s.contains("a [CRLF]"));
        assert_eq!(decode(&[0xff,0xfe,0x41,0x00]).unwrap(),"A");
        assert!(decode(&[0,0xff,1]).is_none());
    }
    #[test] fn bytes_and_extension_independent_of_date(){
        let dir=std::env::temp_dir().join(format!("pcm-filediff-{}",std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        let a=dir.join("a.bin");let b=dir.join("b.bin");
        let x=vec![0u8;CHUNK+1];let mut y=x.clone();y[33]=0xAB;y[CHUNK]=0xCD;y.push(0xEF);
        fs::write(&a,&x).unwrap();fs::write(&b,&y).unwrap();
        let t=std::time::UNIX_EPOCH+std::time::Duration::from_secs(1_700_000_000);
        let exact=std::fs::FileTimes::new().set_modified(t);
        fs::OpenOptions::new().write(true).open(&a).unwrap().set_times(exact).unwrap();
        fs::OpenOptions::new().write(true).open(&b).unwrap().set_times(exact).unwrap();
        assert_eq!(fs::metadata(&a).unwrap().modified().unwrap(),fs::metadata(&b).unwrap().modified().unwrap());
        let result=run(a.to_str().unwrap(),b.to_str().unwrap()).unwrap();
        assert!(result.lines().next().unwrap().contains("\t3\t0000000000000021\t"));
        assert!(result.contains("\nH\t0000000000010000\t"));
        assert!(view(a.to_str().unwrap(),b.to_str().unwrap(),"0x10000").unwrap().contains("CD EF"));
        assert!(view(a.to_str().unwrap(),b.to_str().unwrap(),"FFFFFFFFFFFFFFFF").is_err());
        assert_eq!(fs::read(&a).unwrap(),x);
        assert_eq!(fs::read(&b).unwrap(),y);
        fs::remove_dir_all(dir).unwrap();
    }
}
