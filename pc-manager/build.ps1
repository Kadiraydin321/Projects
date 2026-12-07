$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$dist=Join-Path $here 'portable'
Push-Location $here
try {
    dotnet build ui/PCManager.csproj -c Release
    if($LASTEXITCODE){throw 'PC Manager derlenemedi.'}
    [void][IO.Directory]::CreateDirectory($dist)
    Copy-Item ui/bin/Release/net472/PCManager.exe $dist -Force
    Remove-Item -LiteralPath (Join-Path $dist 'pc-manager-backend.exe') -Force -ErrorAction SilentlyContinue
} finally { Pop-Location }
