[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Executable, [string]$Screenshot)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem) {
    throw 'Windows Workspace Smoke requires 64-bit Windows with an interactive desktop.'
}
$source = (Resolve-Path -LiteralPath $Executable).Path
if ($Screenshot) {
    $Screenshot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Screenshot)
    if ((Test-Path -LiteralPath $Screenshot) -or [IO.Path]::GetExtension($Screenshot) -ne '.png') {
        throw 'Screenshot must be a new .png path.'
    }
    if (-not (Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($Screenshot)) -PathType Container)) {
        throw 'Screenshot destination folder does not exist.'
    }
}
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
    $references = @('WindowsBase','PresentationCore','PresentationFramework','System.Xaml','System.IO.Compression') | ForEach-Object {
        $candidate = Join-Path $wpf ($_ + '.dll')
        if (-not (Test-Path -LiteralPath $candidate)) { $candidate = Join-Path $framework ($_ + '.dll') }
        '/reference:' + $candidate
    }
    & $csc /nologo /warnaserror /platform:x64 ('/out:' + $harness) @references (Join-Path $PSScriptRoot 'Program.cs')
    if ($LASTEXITCODE -ne 0) { throw "Workspace smoke harness did not compile (exit $LASTEXITCODE)." }

    $arguments = @('"' + $app + '"')
    if ($Screenshot) { $arguments += '"' + $Screenshot + '"' }
    $runner = Start-Process -FilePath $harness -ArgumentList $arguments -NoNewWindow -PassThru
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
