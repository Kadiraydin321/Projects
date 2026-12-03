param(
    [string]$Payload = (Join-Path $PSScriptRoot 'portable'),
    [string]$Output = (Join-Path $PSScriptRoot 'dist\PC-Manager-Setup-x64.exe'),
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version = '0.4.0',
    [string]$MakeNsis
)
$ErrorActionPreference = 'Stop'
if (!$MakeNsis) {
    $cmd = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($cmd) { $MakeNsis = $cmd.Source }
    elseif (${env:ProgramFiles(x86)}) { $MakeNsis = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe' }
}
if (!$MakeNsis -or !(Test-Path -LiteralPath $MakeNsis -PathType Leaf)) {
    throw 'NSIS 3.x gerekli; makensis.exe konumunu -MakeNsis ile verebilirsin.'
}
$Payload = (Resolve-Path -LiteralPath $Payload).Path
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
foreach ($relative in @('PCManager.exe','pc-manager-backend.exe','lisanslar')) {
    if (!(Test-Path -LiteralPath (Join-Path $Payload $relative))) { throw "Kurulum girdisi bulunamadı: $relative" }
}
$null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Output)
& $MakeNsis '/V3' "/DVERSION=$Version" "/DPAYLOAD=$Payload" "/DSETUP_OUT=$Output" (Join-Path $PSScriptRoot 'installer\PC-Manager.nsi')
if ($LASTEXITCODE) { throw "NSIS kurulumu derleyemedi (çıkış kodu $LASTEXITCODE)." }
if (!(Test-Path -LiteralPath $Output -PathType Leaf)) { throw 'Kurulum dosyası oluşmadı.' }
Get-Item -LiteralPath $Output
