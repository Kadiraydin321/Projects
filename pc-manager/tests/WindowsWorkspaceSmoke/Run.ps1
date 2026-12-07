[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Executable)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem) {
    throw 'Windows Workspace Smoke requires 64-bit Windows with an interactive desktop.'
}
$source = (Resolve-Path -LiteralPath $Executable).Path
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Windows .NET Framework compiler was not found.' }

$stage = Join-Path ([IO.Path]::GetTempPath()) ('pcmanager-workspace-smoke-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
$runner = $null
try {
    $app = Join-Path $stage 'PCManager.exe'
    $harness = Join-Path $stage 'WorkspaceSmoke.exe'
    Copy-Item -LiteralPath $source -Destination $app
    $references = @('WindowsBase','PresentationCore','PresentationFramework','System.Xaml') | ForEach-Object {
        $candidate = Join-Path $wpf ($_ + '.dll')
        if (-not (Test-Path -LiteralPath $candidate)) { $candidate = Join-Path $framework ($_ + '.dll') }
        '/reference:' + $candidate
    }
    & $csc /nologo /warnaserror /platform:x64 ('/out:' + $harness) @references (Join-Path $PSScriptRoot 'Program.cs')
    if ($LASTEXITCODE -ne 0) { throw "Workspace smoke harness did not compile (exit $LASTEXITCODE)." }

    $runner = Start-Process -FilePath $harness -ArgumentList ('"' + $app + '"') -NoNewWindow -PassThru
    if (-not $runner.WaitForExit(65000)) { throw 'Workspace smoke exceeded the 65-second safety timeout.' }
    if ($runner.ExitCode -ne 0) { throw "Workspace smoke failed (exit $($runner.ExitCode))." }
} finally {
    if ($runner -and -not $runner.HasExited) { $runner.Kill(); $null = $runner.WaitForExit(3000) }
    if ($runner) { $runner.Dispose() }
    # Only terminate a remaining process if its full path is the unique staged copy.
    Get-Process -Name PCManager -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq (Join-Path $stage 'PCManager.exe') } |
        Stop-Process -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
