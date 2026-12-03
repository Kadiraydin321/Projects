use std::net::Ipv4Addr;

fn ipv4(s: &str) -> Result<Ipv4Addr, String> {
    s.parse::<Ipv4Addr>().map_err(|_| "Geçerli bir IPv4 adresi girin.".into())
}
fn mask(s: &str) -> Result<(), String> {
    let bits = u32::from(ipv4(s)?);
    if bits == 0 || bits != u32::MAX.checked_shl(bits.trailing_zeros()).unwrap_or(0) {
        return Err("Alt ağ maskesi ardışık bitlerden oluşmalıdır.".into());
    }
    Ok(())
}
fn expected_mac(s: &str) -> Option<String> {
    let digits: String = s.chars().filter(|c| !matches!(c, ':' | '-')).collect();
    if digits.len() == 12 && digits.bytes().all(|c| c.is_ascii_hexdigit()) {
        Some(digits.to_ascii_uppercase())
    } else { None }
}

#[cfg(any(windows, test, pc_manager_check))]
fn port_safely_resettable(class: u8, interface_classes: &[u8], hub: bool) -> bool {
    !hub && matches!(class, 0 | 0x0e | 0xef) && !interface_classes.is_empty() && interface_classes.iter().all(|c| *c == 0x0e)
}

#[cfg(any(windows, pc_manager_check))]
mod ethernet;
#[cfg(any(windows, pc_manager_check))]
mod win;
#[cfg(any(windows, test))]
mod scpi;
#[cfg(any(windows, test, pc_manager_check))]
mod folders;
#[cfg(any(windows, test, pc_manager_check))]
mod filediff;

#[cfg(any(windows, pc_manager_check))]
fn run(a: &[String]) -> Result<String, String> {
    match a.first().map(|s| s.as_str()) {
        Some("eth-list" | "eth-apply" | "eth-restore") => ethernet::run(a),
        Some("ping") if a.len() == 4 => {
            let ip = ipv4(&a[1])?;
            let count = match a[2].as_str() { "1" => 1, "4" => 4, _ => return Err("1 veya 4 ping bekleniyor.".into()) };
            if !a[3].is_empty() && expected_mac(&a[3]).is_none() { return Err("Geçerli bir MAC adresi girin.".into()); }
            win::ping(ip, count, &a[3])
        }
        Some("file-compare") if a.len() == 3 => filediff::run(&a[1], &a[2]),
        Some("file-hex") if a.len() == 4 => filediff::view(&a[1], &a[2], &a[3]),
        Some("folders-compare") if a.len() == 3 => folders::run(&a[1], &a[2]),
        Some("usb-list") if a.len() == 1 => win::usb_list(),
        Some("usb-reset") if a.len() == 4 => win::usb_reset(&a[1], &a[2], &a[3]),
        #[cfg(windows)]
        Some("scpi-models") if a.len() == 1 => Ok(scpi::models()),
        #[cfg(windows)]
        Some("scpi-start" | "scpi-stop" | "scpi-status" | "scpi-daemon") => scpi::run(a),
        _ => Err("Bilinmeyen işlem.".into())
    }
}
#[cfg(any(windows, pc_manager_check))]
fn main() {
    let a: Vec<_> = std::env::args().skip(1).collect();
    match run(&a) {
        Ok(s) => { print!("{}", s); }
        Err(e) => {
            if matches!(a.first().map(|s| s.as_str()), Some("eth-apply" | "eth-restore" | "usb-reset")) {
                win::show_error(&e);
            }
            eprintln!("{}", e);
            std::process::exit(1);
        }
    }
}
#[cfg(not(any(windows, pc_manager_check)))]
fn main() { eprintln!("PC Manager Windows gerektirir."); }

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn masks() {
        assert!(mask("255.255.254.0").is_ok());
        assert!(mask("255.255.255.255").is_ok());
        assert!(mask("255.0.255.0").is_err());
        assert!(mask("0.0.0.0").is_err());
    }
    #[test] fn mac() {
        assert_eq!(expected_mac("aa:bb:01:02:03:04").as_deref(), Some("AABB01020304"));
        assert_eq!(expected_mac("not-a-mac"), None);
    }
    #[test] fn usb_defaults_closed() {
        assert!(port_safely_resettable(0, &[14], false));
        for classes in [&[3][..], &[8][..], &[14, 3][..], &[][..]] {
            assert!(!port_safely_resettable(0, classes, false));
        }
        assert!(!port_safely_resettable(0, &[14], true));
    }
}
