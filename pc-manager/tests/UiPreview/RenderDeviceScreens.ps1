[CmdletBinding()]
param([string]$OutputDirectory = 'dist')
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'UI preview requires the isolated Windows runner.'
}
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$app = New-Object System.Windows.Application
$app.ShutdownMode = [System.Windows.ShutdownMode]::OnExplicitShutdown
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path 'portable/PCManager.exe').Path)
$screenType = $assembly.GetType('PCManager.Screen', $true)
$access = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$screen = $screenType.GetConstructors($access)[0].Invoke([object[]]@($false))
function Field([string]$Name) { $screenType.GetField($Name, $access).GetValue($screen) }
function Call([string]$Name, [object[]]$Arguments = @()) {
    $screenType.GetMethod($Name, $access).Invoke($screen, $Arguments)
}
function Tick {
    $operation = $app.Dispatcher.InvokeAsync([Action]{}, [System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
    $operation.Wait() | Out-Null
}
function Save-Visual([System.Windows.FrameworkElement]$Content, [string]$Name) {
    $Content.UpdateLayout()
    Tick
    $width = [int][Math]::Ceiling($Content.ActualWidth)
    $height = [int][Math]::Ceiling($Content.ActualHeight)
    if ($width -lt 300 -or $height -lt 150) { throw "Preview surface too small: $Name (${width}x${height})." }
    $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($width, $height, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($Content)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $target = [IO.File]::Open((Join-Path $absolute $Name), [IO.FileMode]::Create)
    try { $encoder.Save($target) } finally { $target.Dispose() }
    if ((Get-Item (Join-Path $absolute $Name)).Length -lt 5000) { throw "Preview was empty: $Name" }
}
$absolute = (Resolve-Path $OutputDirectory).Path
$screen.Width = 1120
$screen.Height = 716
$screen.ShowActivated = $false
$screen.ShowInTaskbar = $false
$example = $assembly.GetType('PCManager.Device', $true)
$cfg = Field 'cfg'
$cfg.Devices.Clear()
$cfg.DeviceTemplates.Clear()
$cfg.PingPaused = $true
$run = Field 'pingRun'
$run.GetType().GetMethod('SetRunning', $access).Invoke($run, [object[]]@($false)) | Out-Null
$items = @(
    @{Name='FTP sunucusu'; Address='192.0.2.10'; Mac='021122334410'; State='Yanıt var'; Latency='1 ms'; Verification='Eşleşti'; LastCheck='10:24:06'},
    @{Name='Seri ağ geçidi'; Address='192.0.2.14'; Mac='021122334414'; State='Yanıt var'; Latency='2 ms'; Verification='Eşleşti'; LastCheck='10:24:06'},
    @{Name='Test bilgisayarı'; Address='192.0.2.21'; State='Yanıt yok'; Latency='—'; Verification='—'; LastCheck='10:24:06'},
    @{Name='Ölçüm istasyonu'; Address='192.0.2.30'; State='Ölçülmedi'; Latency='—'; Verification='—'; LastCheck='—'}
)
foreach ($item in $items) {
    $row = [Activator]::CreateInstance($example)
    foreach ($pair in $item.GetEnumerator()) { $example.GetProperty($pair.Key).SetValue($row, $pair.Value) }
    $cfg.Devices.Add($row)
}
$dialog = $null
try {
    $screen.Show()
    (Field 'timer').Stop()
    Call OpenWorkspace @('ping') | Out-Null
    Call RefreshDevices | Out-Null
    Call UpdatePingRunControls | Out-Null
    Tick
    $readingType = $assembly.GetType('PCManager.FirewallBannerReading', $false)
    if ($readingType) {
        $warning = $readingType.GetConstructors($access)[0].Invoke([object[]]@(4,7,$true))
        Call RenderDashboardFirewall @($warning) | Out-Null
    }
    $screen.Content.Background = $screen.Background
    Save-Visual $screen.Content 'PC-Manager-Cihaz-Izleme.png'

    $templateType = $assembly.GetType('PCManager.Ipv4DeviceTemplate', $true)
    $template = [Activator]::CreateInstance($templateType)
    $template.Name = 'Yerel test ağı'
    $template.Pattern = '192.0.2.x'
    $cfg.DeviceTemplates.Add($template)
    Call UpdateTemplateChoices @('Yerel test ağı') | Out-Null
    $dialog = Call MakeDeviceComposerWindow
    $screenType.GetField('deviceComposerWindow', $access).SetValue($screen,$dialog)
    $dialog.ShowActivated = $false
    $dialog.Show()
    (Field 'name').Text = 'Yeni ölçüm cihazı'
    $cells = Field 'templateCells'
    foreach ($cell in $cells.Values) { $cell.Text = '25' }
    $dialog.Content.Background = $dialog.Background
    Save-Visual $dialog.Content 'PC-Manager-Cihaz-Ekle.png'
} finally {
    if($dialog) { $dialog.Close() }
    $screen.Close()
    $app.Shutdown()
}
