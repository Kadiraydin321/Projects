use std::{
    cmp::Ordering,
    collections::{BTreeMap, BTreeSet},
    fs::{self, Metadata},
    path::{Path, PathBuf},
    time::UNIX_EPOCH,
};

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Kind { File, Directory, Link, Other, Unknown }
impl Kind {
    fn code(self) -> &'static str {
        match self { Self::File => "file", Self::Directory => "dir", Self::Link => "link",
            Self::Other => "other", Self::Unknown => "?" }
    }
}
#[derive(Debug)]
struct Entry { path: PathBuf, kind: Kind, stamp: Option<i64> }
#[derive(Default)]
struct Scan {
    items: BTreeMap<PathBuf, Vec<Entry>>,
    uncertain: BTreeSet<PathBuf>,
    links: usize,
    errors: usize,
}
fn key(path: &Path) -> PathBuf {
    // Windows user-facing paths are normally case-insensitive.
    // Preserve colliding distinct spellings in the entry vector.
    path.components().map(|p| p.as_os_str().to_string_lossy().to_lowercase()).collect()
}
pub(super) fn linked(meta: &Metadata) -> bool {
    #[cfg(windows)] {
        use std::os::windows::fs::MetadataExt;
        if meta.file_attributes() & 0x400 != 0 { return true; }
    }
    meta.file_type().is_symlink()
}
pub(super) fn ticks(meta: &Metadata) -> Option<i64> {
    let time=meta.modified().ok()?;
    let diff=match time.duration_since(UNIX_EPOCH) {
        Ok(d)=>i128::try_from(d.as_nanos()/100).ok()?,
        Err(e)=>-i128::try_from(e.duration().as_nanos()/100).ok()?,
    };
    i64::try_from(diff).ok()
}
impl Scan {
    fn mark(&mut self,path:&Path) {self.uncertain.insert(key(path));}
    fn unknown(&self,path:&Path)->bool {path.ancestors().any(|p|self.uncertain.contains(p))}
    fn add(&mut self,path:PathBuf,kind:Kind,stamp:Option<i64>) {
        self.items.entry(key(&path)).or_default().push(Entry{path,kind,stamp});
    }
}
fn scan(root:&Path,label:&str)->Result<Scan,String>{
    let meta=fs::symlink_metadata(root).map_err(|e|format!("{} klasör açılamadı: {}",label,e))?;
    if !meta.is_dir() || linked(&meta){return Err(format!("{} yol doğrudan erişilebilen bir klasör olmalı.",label))}
    let initial=fs::read_dir(root).map_err(|e|format!("{} klasör okunamadı: {}",label,e))?;
    let mut scan=Scan::default();
    let mut pending=vec![PathBuf::new()];
    let mut initial=Some(initial);
    while let Some(relative)=pending.pop(){
        let entries=if relative.as_os_str().is_empty(){initial.take().unwrap()}
        else {match fs::read_dir(root.join(&relative)){
            Ok(v)=>v,Err(_)=>{scan.mark(&relative);scan.errors+=1;continue}
        }};
        for node in entries {
            let node=match node {Ok(v)=>v,Err(_)=>{scan.mark(&relative);scan.errors+=1;continue}};
            let path=relative.join(node.file_name());
            let abs=node.path();
            let meta=match fs::symlink_metadata(&abs){
                Ok(v)=>v,
                Err(_)=>{scan.mark(&path);scan.errors+=1;scan.add(path,Kind::Unknown,None);continue}
            };
            let kind=if linked(&meta){Kind::Link}else if meta.is_dir(){Kind::Directory}else if meta.is_file(){Kind::File}else{Kind::Other};
            let stamp=if kind==Kind::Link {None} else {ticks(&meta)};
            if stamp.is_none() && kind!=Kind::Link {scan.errors+=1;}
            match kind{
                Kind::Link=>{scan.mark(&path);scan.links+=1;},
                Kind::Directory=>pending.push(path.clone()),
                _=>{},
            }
            scan.add(path,kind,stamp);
        }
    }
    Ok(scan)
}

#[derive(Debug,PartialEq,Eq)]
enum Status { NewerA, NewerB, Same, OnlyA, OnlyB, DifferentKind, Link, Unreadable, Collision }
impl Status {
    fn code(&self)->&'static str {
        match self {Self::NewerA=>"newer-a",Self::NewerB=>"newer-b",Self::Same=>"same",
            Self::OnlyA=>"only-a",Self::OnlyB=>"only-b",Self::DifferentKind=>"type",Self::Link=>"link",
            Self::Unreadable=>"unreadable",Self::Collision=>"collision"}
    }
}
struct Row<'a>{a:Option<&'a Entry>,b:Option<&'a Entry>,status:Status}
impl Row<'_>{
    fn newest(&self)->Option<i64>{[self.a.and_then(|e|e.stamp),self.b.and_then(|e|e.stamp)].into_iter().flatten().max()}
    fn path(&self)->&Path { &self.a.or(self.b).expect("comparison row has at least one side").path }
}
fn compare<'a>(a:&'a Scan,b:&'a Scan)->Vec<Row<'a>>{
    let keys:BTreeSet<_>=a.items.keys().chain(b.items.keys()).collect();
    let mut rows=Vec::new();
    for k in keys {
        let l=a.items.get(k).map(Vec::as_slice).unwrap_or(&[]);
        let r=b.items.get(k).map(Vec::as_slice).unwrap_or(&[]);
        if l.len()>1 || r.len()>1 {
            rows.extend(l.iter().map(|el|Row{a:Some(el),b:None,status:Status::Collision}));
            rows.extend(r.iter().map(|el|Row{a:None,b:Some(el),status:Status::Collision}));
            continue
        }
        let left=l.first(); let right=r.first();
        let status=match(left,right){
            (Some(x),Some(y)) if x.kind==Kind::Link || y.kind==Kind::Link=>Status::Link,
            (Some(x),Some(y)) if x.kind==Kind::Unknown || y.kind==Kind::Unknown=>Status::Unreadable,
            (Some(x),Some(y)) if x.kind!=y.kind=>Status::DifferentKind,
            (Some(x),Some(y))=>match(x.stamp,y.stamp) {
                (Some(i),Some(j))=>match i.cmp(&j){Ordering::Less=>Status::NewerB,Ordering::Equal=>Status::Same,Ordering::Greater=>Status::NewerA},
                _=>Status::Unreadable
            },
            (Some(x),None)=>if x.kind==Kind::Link{Status::Link}else if b.unknown(k)||x.kind==Kind::Unknown{Status::Unreadable}else{Status::OnlyA},
            (None,Some(y))=>if y.kind==Kind::Link{Status::Link}else if a.unknown(k)||y.kind==Kind::Unknown{Status::Unreadable}else{Status::OnlyB},
            _=>unreachable!()
        };
        rows.push(Row{a:left,b:right,status});
    }
    rows.sort_by(|l,r|r.newest().cmp(&l.newest()).then_with(||l.path().cmp(r.path())));
    rows
}
fn path_label(path:&Path)->String{
    path.to_string_lossy().chars().map(|c|if matches!(c,'\t'|'\r'|'\n'){'�'}else{c}).collect()
}
fn date(el:Option<&Entry>)->String {el.and_then(|e|e.stamp).map(|v|v.to_string()).unwrap_or_default()}
pub fn run(a:&str,b:&str)->Result<String,String>{
    let a=scan(Path::new(a),"A")?;let b=scan(Path::new(b),"B")?;
    let rows=compare(&a,&b);
    let mut out=String::new();
    use std::fmt::Write;
    writeln!(&mut out,"#\t{}\t{}\t{}\t{}",a.errors,b.errors,a.links,b.links).unwrap();
    for row in rows{
        let x=row.a.map(|e|e.kind.code()).unwrap_or("");
        let y=row.b.map(|e|e.kind.code()).unwrap_or("");
        writeln!(&mut out,"{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}",path_label(row.path()),x,y,date(row.a),date(row.b),row.status.code(),row.a.map(|e|path_label(&e.path)).unwrap_or_default(),row.b.map(|e|path_label(&e.path)).unwrap_or_default()).unwrap();
    }
    Ok(out)
}

#[cfg(test)]
mod tests {
    use super::*;
    fn add(scan:&mut Scan,p:&str,kind:Kind,date:i64){scan.add(PathBuf::from(p),kind,Some(date));}
    #[test]
    fn sorting_and_matching(){
        let mut a=Scan::default(); let mut b=Scan::default();
        add(&mut a,"Notlar/rapor.TXT",Kind::File,30); add(&mut b,"notlar/rapor.txt",Kind::File,20);
        add(&mut a,"Update.txt",Kind::File,10);add(&mut b,"update.txt",Kind::File,40);
        add(&mut a,"cfg",Kind::Directory,15); add(&mut b,"cfg",Kind::Directory,15);
        add(&mut a,"only",Kind::File,4);add(&mut b,"missing",Kind::File,3);
        let rows=compare(&a,&b);
        assert_eq!(rows.into_iter().map(|r|r.status).collect::<Vec<_>>(),
            [Status::NewerB,Status::NewerA,Status::Same,Status::OnlyA,Status::OnlyB]);
    }
    #[test]
    fn collision_type_and_incomplete_are_distinct(){
        let mut a=Scan::default(); let mut b=Scan::default();
        add(&mut a,"mix",Kind::File,10);add(&mut b,"mix",Kind::Directory,20);
        add(&mut a,"unknown/path",Kind::File,21);b.mark(Path::new("unknown"));
        add(&mut a,"abc",Kind::File,6);add(&mut a,"ABC",Kind::File,6);
        let rows=compare(&a,&b);
        assert_eq!(rows.iter().map(|r|r.status.code()).collect::<Vec<_>>(),
            ["unreadable","type","collision","collision"]);
    }
    #[test]
    fn recursive_read_only_scan(){
        let p=std::env::temp_dir().join(format!("pcm-folder-test-{}",std::process::id()));
        let a=p.join("a");let b=p.join("b");
        fs::create_dir_all(a.join("dir")).unwrap();fs::create_dir_all(b.join("dir")).unwrap();
        fs::write(a.join("dir").join("test.txt"),b"a").unwrap();
        #[cfg(unix)] std::os::unix::fs::symlink(&a,a.join("dir").join("loop")).unwrap();
        let got=run(a.to_str().unwrap(),b.to_str().unwrap()).unwrap();
        assert!(got.lines().any(|l|l.contains("test.txt") && l.contains("\tonly-a\t")));
        #[cfg(unix)] assert!(got.lines().any(|l|l.starts_with("dir/loop\tlink\t") && l.contains("\tlink\tdir/loop\t")));
        assert_eq!(fs::read(a.join("dir").join("test.txt")).unwrap(),b"a");
        fs::remove_dir_all(p).unwrap();
    }
}
