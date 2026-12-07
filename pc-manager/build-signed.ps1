[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)]
    [ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$SigningThumbprint,
    [Parameter(Mandatory=$true)][uri]$TimestampUrl,
    [switch]$MachineStore,
    [string]$SignTool,
    [string]$MakeNsis,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist\signed')
)
$ErrorActionPreference = 'Stop'
if (!$SignTool) {
    $command = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($command) { $SignTool = $command.Source }
    else {
        $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        $SignTool = Get-ChildItem -LiteralPath $kits -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^[0-9]+(\.[0-9]+){3}$' } |
            Sort-Object -Property @{Expression={[version]$_.Name};Descending=$true} |
            ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
            Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
}
if (!$SignTool -or !(Test-Path -LiteralPath $SignTool -PathType Leaf)) { throw 'Windows SDK SignTool bulunamadı.' }
$store = if ($MachineStore) { 'LocalMachine' } else { 'CurrentUser' }
$certificate = Get-Item -LiteralPath "Cert:\$store\My\$SigningThumbprint" -ErrorAction Stop
if (!$certificate.HasPrivateKey -or
    !($certificate.EnhancedKeyUsageList | Where-Object { $_.ObjectId.Value -eq '1.3.6.1.5.5.7.3.3' -or $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' })) {
    throw 'Bu sertifika, özel anahtarı kullanılabilir bir kod imzalama sertifikası değil.'
}
if ($certificate.Subject -eq $certificate.Issuer) { throw 'Dağıtım için Windows tarafından güvenilen bir sağlayıcıdan alınmış yayıncı sertifikası gerekir.' }
if (!$TimestampUrl.IsAbsoluteUri -or $TimestampUrl.Scheme -ne 'https' -or $TimestampUrl.UserInfo -or $TimestampUrl.Fragment) {
    throw 'RFC 3161 zaman damgası adresi HTTPS olmalıdır.'
}
$ts = $TimestampUrl.AbsoluteUri
$machineArgs = @()
if ($MachineStore) { $machineArgs += '/sm' }
function Sign-AndVerify([string]$Path) {
    & $SignTool sign @machineArgs /s My /sha1 $SigningThumbprint /fd SHA256 /tr $ts /td SHA256 /d 'PC Manager' $Path
    if ($LASTEXITCODE -ne 0) { throw "Kod imzası atılamadı: $Path" }
    & $SignTool verify /pa /tw $Path
    if ($LASTEXITCODE -ne 0) { throw "Windows imzayı veya zaman damgasını doğrulamadı: $Path" }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or
        $signature.SignerCertificate.Thumbprint -ne $SigningThumbprint) {
        throw "Beklenen yayıncı veya zaman damgası doğrulanmadı: $Path"
    }
}
[xml]$project = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ui\PCManager.csproj')
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Proje sürümü geçersiz.' }
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$final = Join-Path $root "PC-Manager-v$version"
if (Test-Path -LiteralPath $final) { throw "Bu imzalı sürüm zaten var: $final" }
$stage = Join-Path $root ('.build-' + [Guid]::NewGuid().ToString('N'))
$tree = Join-Path $stage 'PC-Manager'
$payload = Join-Path $tree 'portable'
try {
    & (Join-Path $PSScriptRoot 'build.ps1')
    New-Item -ItemType Directory -Force $payload | Out-Null
    $app = Join-Path $payload 'PCManager.exe'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'portable\PCManager.exe') -Destination $app
    Sign-AndVerify $app
    $setup = Join-Path $stage "PC-Manager-v$version-Setup-x86-x64.exe"
    & (Join-Path $PSScriptRoot 'build-setup.ps1') -Payload $payload -Output $setup -Version $version -MakeNsis $MakeNsis
    Sign-AndVerify $setup
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $tree 'OKU.md')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'examples\ornek-cihaz-paketi.json') -Destination $tree
    $zip = Join-Path $stage "PC-Manager-v$version-Portable-x86-x64.zip"
    Compress-Archive -LiteralPath $tree -DestinationPath $zip
    Remove-Item -LiteralPath $tree -Recurse -Force
    if (Test-Path -LiteralPath $final) { throw "Bu imzalı sürüm zaten var: $final" }
    Move-Item -LiteralPath $stage -Destination $final
    Get-ChildItem -LiteralPath $final -File | Get-FileHash -Algorithm SHA256
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
