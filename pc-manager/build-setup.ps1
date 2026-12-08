param(
    [string]$Payload = (Join-Path $PSScriptRoot 'portable'),
    [string]$Output = (Join-Path $PSScriptRoot 'dist\PC-Manager-Setup-x86-x64.exe'),
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version = '0.7.56',
    [string]$MakeNsis
)
$ErrorActionPreference = 'Stop'
if (!$MakeNsis) {
    $cmd = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($cmd) { $MakeNsis = $cmd.Source }
    else {
        $programs = if (${env:ProgramFiles(x86)}) { ${env:ProgramFiles(x86)} } else { $env:ProgramFiles }
        if ($programs) { $MakeNsis = Join-Path $programs 'NSIS\makensis.exe' }
    }
}
if (!$MakeNsis -or !(Test-Path -LiteralPath $MakeNsis -PathType Leaf)) {
    throw 'NSIS 3.x gerekli; makensis.exe konumunu -MakeNsis ile verebilirsin.'
}
$Payload = (Resolve-Path -LiteralPath $Payload).Path
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
foreach ($relative in @('PCManager.exe')) {
    if (!(Test-Path -LiteralPath (Join-Path $Payload $relative))) { throw "Kurulum girdisi bulunamadı: $relative" }
}
$null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Output)
& $MakeNsis '/V3' "/DVERSION=$Version" "/DPAYLOAD=$Payload" "/DSETUP_OUT=$Output" (Join-Path $PSScriptRoot 'installer\PC-Manager.nsi')
if ($LASTEXITCODE) { throw "NSIS kurulumu derleyemedi (çıkış kodu $LASTEXITCODE)." }
if (!(Test-Path -LiteralPath $Output -PathType Leaf)) { throw 'Kurulum dosyası oluşmadı.' }
Get-Item -LiteralPath $Output
