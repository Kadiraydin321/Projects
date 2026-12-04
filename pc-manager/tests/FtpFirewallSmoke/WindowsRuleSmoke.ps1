# Fixture only: run on an isolated GitHub-hosted Windows runner.
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This smoke test is reserved for an isolated hosted runner.'
}
$ErrorActionPreference = 'Stop'
$app = (Resolve-Path portable/PCManager.exe).Path
$group = 'PC Manager - Device Monitor FTP'
function Read-Rules { @(Get-NetFirewallRule -Group $group -ErrorAction SilentlyContinue) }
function Invoke-FtpWorker([string]$Arguments) {
    $stderr = [IO.Path]::GetTempFileName()
    try {
        $process = Start-Process -FilePath $app -ArgumentList "--device-firewall-ftp $Arguments" -Wait -PassThru -RedirectStandardError $stderr
        if ((Get-Item -LiteralPath $stderr).Length -gt 0) { Write-Host (Get-Content -LiteralPath $stderr -Raw) }
        return $process.ExitCode
    } finally { Remove-Item -LiteralPath $stderr -Force }
}
if (@(Read-Rules).Count -ne 0) { throw 'An existing FTP rule group would be touched.' }
# RFC 5737 documentation address, not a device on the runner's network.
$hosts = [Convert]::ToBase64String([byte[]](192,0,2,54))
try {
    $code = Invoke-FtpWorker "apply 2 2 21 50000-50020 $hosts"
    if ($code -in 3,4) {
        Write-Warning "Runner policy prevented live firewall verification (exit $code)."
    } elseif ($code -notin 0,9) {
        throw "Failed to create the scoped FTP rule: exit $code."
    } else {
        $rules = @(Read-Rules)
        if ($rules.Count -ne 1 -or $rules[0].Direction -ne 'Outbound' -or $rules[0].Profile -ne 'Private') {
            throw 'Windows did not save exactly one Private outbound rule.'
        }
        $ports = Get-NetFirewallPortFilter -AssociatedNetFirewallRule $rules[0]
        $scope = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $rules[0]
        if ($ports.Protocol -ne 'TCP' -or ($ports.RemotePort -join ',') -notmatch '(^|,)21(,|$)' -or
            ($scope.RemoteAddress -join ',') -notmatch '^192\.0\.2\.54(/(32|255\.255\.255\.255))?$') {
            throw 'Windows did not save the expected TCP scope.'
        }
        Write-Host 'Windows verified the scoped FTP rule.'
    }
} finally {
    $ruleCount = @(Read-Rules).Count
    if ($ruleCount -gt 0) {
        $clear = Invoke-FtpWorker 'clear'
        if ($clear -ne 0 -or @(Read-Rules).Count -ne 0) { throw "FTP test rule could not be removed (exit $clear)." }
        Write-Host 'Windows verified removal of the scoped FTP rule.'
    }
}
