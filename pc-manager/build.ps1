$ErrorActionPreference='Stop'
$here=$PSScriptRoot
$dist=Join-Path $here 'portable'
Push-Location $here
try {
    cargo +1.77.2-x86_64-pc-windows-msvc test --manifest-path backend/Cargo.toml
    if($LASTEXITCODE){throw 'Rust testleri başarısız.'}
    cargo +1.77.2-x86_64-pc-windows-msvc build --release --manifest-path backend/Cargo.toml
    if($LASTEXITCODE){throw 'Rust derlenemedi.'}
    dotnet build ui/PCManager.csproj -c Release
    if($LASTEXITCODE){throw 'WPF derlenemedi.'}
    [void][IO.Directory]::CreateDirectory($dist)
    Copy-Item backend/target/release/pc-manager-backend.exe,ui/bin/Release/net48/PCManager.exe $dist
} finally { Pop-Location }
