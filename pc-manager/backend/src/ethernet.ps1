$ErrorActionPreference='Stop'
[Console]::OutputEncoding=New-Object System.Text.UTF8Encoding
function Split-IPv4($items) {
  foreach($str in @($items)) {
    $parsed=$null
    if([Net.IPAddress]::TryParse([string]$str,[ref]$parsed) -and $parsed.AddressFamily -eq 'InterNetwork') { $parsed.ToString() }
  }
}
function Take-Snapshot($config) {
  $r=Get-ItemProperty -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\'+$config.SettingID)
  $ips=@(); $masks=@()
  for($i=0;$i -lt $config.IPAddress.Length;$i++) {
    $v=@(Split-IPv4 $config.IPAddress[$i])
    if($v.Count -eq 1) { $ips+=$v[0]; $masks+=[string]$config.IPSubnet[$i] }
  }
  $rawDns=@($r.NameServer -split '[,; ]+' | Where-Object { $_ })
  $ipv4Dns=@(Split-IPv4 $rawDns)
  @{ id=[string]$config.SettingID; dhcp=[bool]$config.DHCPEnabled; ip=$ips; mask=$masks
     gateway=@(Split-IPv4 $config.DefaultIPGateway); dns=$ipv4Dns; supportedDns=($rawDns.Count -eq $ipv4Dns.Count)
     metric=@($r.DefaultGatewayMetric | Where-Object { $_ -ne $null } | ForEach-Object { [int]$_ }) }
}
function Call-Network($obj,$method,$values) {
  $arg=$obj.psbase.GetMethodParameters($method)
  foreach($k in $values.Keys) { $arg[$k]=$values[$k] }
  $ans=$obj.psbase.InvokeMethod($method,$arg,$null)
  if($ans.ReturnValue -ne 0 -and $ans.ReturnValue -ne 1) { throw ('{0}: Windows hata kodu {1}' -f $method,$ans.ReturnValue) }
  if($ans.ReturnValue -eq 1) { $script:reboot=$true }
}
function Apply-Config($obj,$a) {
  if($a.dhcp) { Call-Network $obj EnableDHCP @{} }
  else {
    Call-Network $obj EnableStatic @{IPAddress=[string[]]$a.ip;SubnetMask=[string[]]$a.mask}
    if($a.gateway.Count -gt 0) {
      $m=@()
      for($i=0;$i -lt $a.gateway.Count;$i++) { if($i -lt $a.metric.Count) {$m+= $a.metric[$i]} else {$m+=1} }
      Call-Network $obj SetGateways @{DefaultIPGateway=[string[]]$a.gateway;GatewayCostMetric=[uint16[]]$m}
    } else { Call-Network $obj SetGateways @{DefaultIPGateway=$null;GatewayCostMetric=$null} }
  }
  if($a.dns.Count -eq 0) { Call-Network $obj SetDNSServerSearchOrder @{DNSServerSearchOrder=$null} }
  else { Call-Network $obj SetDNSServerSearchOrder @{DNSServerSearchOrder=[string[]]$a.dns} }
}
try {
  $cards=@(Get-WmiObject Win32_NetworkAdapter -Filter 'PhysicalAdapter = TRUE AND AdapterTypeID = 0')
  $objects=@(Get-WmiObject Win32_NetworkAdapterConfiguration)
  foreach($card in $cards) {
    $matching=@($objects | Where-Object { $_.Index -eq $card.Index -and $_.SettingID })
    if($matching.Count -ne 1) {continue}
    $obj=$matching[0]
    if($action -eq 'eth-list') {
      $snap=Take-Snapshot $obj
      $name=[string]$card.NetConnectionID
      if(!$name) { $name=[string]$card.Name }
      $activeDns=@(Split-IPv4 $obj.DNSServerSearchOrder)
      $canEdit=$snap.supportedDns -and ($snap.dhcp -or $snap.ip.Count -eq 1) -and $snap.ip.Count -le 1 -and $snap.gateway.Count -le 1
      $line=@($snap.id,($name -replace '[\t\r\n]',' '),[int]$snap.dhcp,($snap.ip -join ','),($snap.mask -join ','),($snap.gateway -join ','),($snap.dns -join ','),($activeDns -join ','),[int]$canEdit) -join "`t"
      [Console]::WriteLine($line)
    } elseif($obj.SettingID -eq $adapterId) { $selected=$obj }
  }
  if($action -eq 'eth-list') {exit 0}
  if(!$selected) {throw 'Seçili fiziksel Ethernet adaptörü bulunamadı.'}
  $wi=[Security.Principal.WindowsIdentity]::GetCurrent()
  $principal=New-Object Security.Principal.WindowsPrincipal($wi)
  if(!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {throw 'Bu işlem yönetici izni gerektirir.'}
  $machine=(Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Cryptography').MachineGuid
  if($machine -notmatch '^[0-9a-fA-F-]{36}$') {throw 'Bilgisayar kimliği doğrulanamadı.'}
  $regex='^[{][0-9a-fA-F-]{36}[}]$'
  if($adapterId -notmatch $regex) {throw 'Adaptör kimliği doğrulanamadı.'}
  Add-Type -AssemblyName System.Web.Extensions
  $ser=New-Object System.Web.Script.Serialization.JavaScriptSerializer
  $dir=Join-Path (Join-Path $root 'yedekler') $machine
  [void][IO.Directory]::CreateDirectory($dir)
  $file=Join-Path $dir ($adapterId+'.json')
  $before=Take-Snapshot $selected
  if(!$before.supportedDns -or (!$before.dhcp -and $before.ip.Count -eq 0)){throw 'Bu adaptörün mevcut ayarları güvenli biçimde yedeklenemiyor; hiçbir değişiklik yapılmadı.'}
  if($action -eq 'eth-restore') {
    if(!(Test-Path -LiteralPath $file -PathType Leaf)) {throw 'Bu adaptör için geri yükleme yedeği bulunamadı.'}
    $target=$ser.DeserializeObject([IO.File]::ReadAllText($file))
    if($target.id -ne $adapterId -or $target.machine -ne $machine) {throw 'Yedek başka bir bilgisayara veya adaptöre ait.'}
  } else {
    if($before.ip.Count -gt 1 -or $before.gateway.Count -gt 1) {throw 'Birden fazla IPv4 adresi veya ağ geçidi olan adaptör düzenlenemez.'}
    $target=@{dhcp=$dhcp;ip=@($ip);mask=@($mask);gateway=@();dns=@();metric=@($before.metric)}
    if($gateway -and !$dhcp) {$target.gateway=@($gateway)}
    if($dns) {$target.dns=@($dns -split ',')}
  }
  $before.machine=$machine
  $temp=Join-Path $dir ([Guid]::NewGuid().ToString()+'.tmp')
  [IO.File]::WriteAllText($temp,$ser.Serialize($before))
  if([IO.File]::Exists($file)) { [IO.File]::Replace($temp,$file,$null) } else { [IO.File]::Move($temp,$file) }
  try { Apply-Config $selected $target } catch {
    $cause=$_.Exception.Message
    try { Apply-Config $selected $before } catch {throw ('Değişiklik ve otomatik geri alma başarısız. JSON yedeği korundu. '+$cause+' / '+$_.Exception.Message)}
    throw ('Değişiklik başarısız; önceki ayarlar geri uygulandı. '+$cause)
  }
  if($script:reboot) {
    Add-Type -AssemblyName PresentationFramework
    [void][Windows.MessageBox]::Show('Windows, değişikliklerin tamamlanması için yeniden başlatma istiyor.','PC Manager')
  }
} catch {
  [Console]::WriteLine($_.Exception.Message)
  exit 1
}
