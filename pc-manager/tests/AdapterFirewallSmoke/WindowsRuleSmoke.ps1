# Fixture only: run on an isolated GitHub-hosted Windows runner.
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This smoke test is reserved for an isolated hosted runner.'
}
$ErrorActionPreference = 'Stop'
$app = (Resolve-Path portable/PCManager.exe).Path
$group = 'PC Manager - Ethernet Device Access'
function Read-Rules { @(Get-NetFirewallRule -Group $group -ErrorAction SilentlyContinue) }
function Read-Profile-States { @(Get-NetFirewallProfile | Sort-Object Name | ForEach-Object { "$($_.Name):$($_.Enabled)" }) -join ';' }
function Invoke-AdapterWorker([string]$Arguments) {
    $stderr = [IO.Path]::GetTempFileName()
    try {
        $p = Start-Process -FilePath $app -ArgumentList "--ethernet-device-access $Arguments" -Wait -PassThru -RedirectStandardError $stderr
        if ((Get-Item -LiteralPath $stderr).Length -gt 0) { Write-Host (Get-Content -LiteralPath $stderr -Raw) }
        return $p.ExitCode
    } finally { Remove-Item -LiteralPath $stderr -Force }
}
if (@(Read-Rules).Count -ne 0) { throw 'An existing Ethernet access rule group would be touched.' }
$adapter = [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
    Where-Object { $_.OperationalStatus -eq 'Up' -and $_.NetworkInterfaceType -in 'Ethernet','GigabitEthernet','FastEthernetFx','FastEthernetT','Ethernet3Megabit' } |
    Select-Object -First 1
if (!$adapter) { throw 'The hosted runner has no available Ethernet adapter for a live test.' }
$id = ([guid]$adapter.Id).ToString('D')
$hosts = [Convert]::ToBase64String([byte[]](192,0,2,55))
$before = Read-Profile-States
try {
    $code = Invoke-AdapterWorker "apply $id $hosts"
    if ($code -in 3,4) {
        Write-Warning "Runner policy prevented live firewall verification (exit $code)."
    } elseif ($code -ne 0) {
        throw "Failed to create the adapter-scoped rules: exit $code."
    } else {
        $rules = @(Read-Rules)
        $directions = @($rules.Direction | Sort-Object -Unique)
        if ($rules.Count -ne 2 -or $directions.Count -ne 2 -or 'Inbound' -notin $directions -or 'Outbound' -notin $directions) {
            throw 'Windows did not save one inbound and one outbound rule.'
        }
        foreach ($rule in $rules) {
            $binding = Get-NetFirewallInterfaceFilter -AssociatedNetFirewallRule $rule
            $scope = Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $rule
            if (@($binding.InterfaceAlias).Count -ne 1 -or @($binding.InterfaceAlias)[0] -ne $adapter.Name -or
                ($scope.RemoteAddress -join ',') -notmatch '^192\.0\.2\.55(/(32|255\.255\.255\.255))?$') {
                throw "Windows did not save the requested one-adapter and one-host scope. Alias: $($binding.InterfaceAlias)"
            }
        }
        if ((Read-Profile-States) -ne $before) { throw 'A global Firewall profile changed.' }
        Write-Host 'Windows verified both rules on the exact Ethernet adapter and host, with firewall profiles unchanged.'
    }
} finally {
    if (@(Read-Rules).Count -gt 0) {
        $clear = Invoke-AdapterWorker 'clear'
        if ($clear -ne 0 -or @(Read-Rules).Count -ne 0) { throw "Ethernet test rules could not be removed (exit $clear)." }
        Write-Host 'Windows verified removal of the adapter-scoped rules.'
    }
}
