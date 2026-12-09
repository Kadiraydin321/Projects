[CmdletBinding()]
param([string]$Executable = './portable/PCManager.exe',[string]$Output = './cable-preview')
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Isolated Windows CI only.' }
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$outDir = (New-Item -ItemType Directory -Force $Output).FullName
$app = New-Object System.Windows.Application
$app.ShutdownMode = 'OnExplicitShutdown'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path $Executable).Path)
$screenType = $assembly.GetType('PCManager.Screen',$true)
$flags = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$screen = $screenType.GetConstructors($flags)[0].Invoke([object[]]@($false))
$script:failure = $null
function At-Idle([Action]$Action) {
    $null = $app.Dispatcher.InvokeAsync($Action,[System.Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Window-ByTitle([string]$Title) {
    $win = $app.Windows | Where-Object { $_.IsVisible -and $_.Title -eq $Title } | Select-Object -First 1
    if(!$win){throw "Window missing: $Title"}
    return $win
}
function Descendants([System.Windows.DependencyObject]$Root) {
    $Root
    for($i=0; $i -lt [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($Root); $i++){
        Descendants ([System.Windows.Media.VisualTreeHelper]::GetChild($Root,$i))
    }
}
function Button-ByLabel($Window,[string]$Label) {
    $control=Descendants $Window.Content | Where-Object { $_ -is [System.Windows.Controls.Button] -and $_.Content -eq $Label } | Select-Object -First 1
    if(!$control){throw "Button missing: $Label"}
    return $control
}
function Click-Button($Button) {
    $Button.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Capture($Window,[string]$Name) {
    $Window.UpdateLayout()
    $root=$Window.Content
    $root.Background=$Window.Background
    $w=[int][Math]::Ceiling($root.ActualWidth); $h=[int][Math]::Ceiling($root.ActualHeight)
    if($w -lt 350 -or $h -lt 120 -or $h -gt 1000){throw "Invalid capture size: ${w}x${h}"}
    $r=New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w,$h,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
    $r.Render($root)
    $encoder=New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($r))
    $dest=[IO.File]::Create((Join-Path $outDir $Name))
    try { $encoder.Save($dest) } finally { $dest.Dispose() }
}
try {
    # Keep device discovery paused. This exercises real WPF only, not a live RF connection.
    $screenType.GetField('cfg',$flags).GetValue($screen).LiveCableAutoPaused=$true
    $screen.Show()
    At-Idle {
        $measure=$null
        try {
            $measure=Window-ByTitle 'Kablo kaybı ölçümü'
            if((Button-ByLabel $measure 'Referansı ölç').IsEnabled){throw 'Reference action enabled without devices.'}
            Capture $measure '01-Kablo-Kaybi-Olcum.png'
            At-Idle {
                $child=$null
                try {
                    $child=Window-ByTitle 'Cihaz bağlantısı'
                    Capture $child '02-Kablo-Kaybi-Baglanti.png'
                    $null=Button-ByLabel $child 'Bağlan'
                } catch { $script:failure=$_ } finally { if($child){$child.Close()} }
            }
            Click-Button (Button-ByLabel $measure 'Cihaz bağlantısı…')
            if($script:failure){throw $script:failure}
            At-Idle {
                $child=$null
                try {
                    $child=Window-ByTitle 'Ölçüm ayarları'
                    Capture $child '03-Kablo-Kaybi-Ayarlar.png'
                    $rbw=Descendants $child.Content | Where-Object { $_ -is [System.Windows.Controls.TextBox] -and $_.Text -eq '10000' } | Select-Object -First 1
                    if(!$rbw){throw 'RBW field missing.'}
                    $rbw.Text='yanlış'
                    Click-Button (Button-ByLabel $child 'Tamam')
                    if(!$child.IsVisible){throw 'Invalid input dismissed settings.'}
                    $errorText=Descendants $child.Content | Where-Object { $_ -is [System.Windows.Controls.TextBlock] -and $_.Text -like '*RBW alanına sayı gir.*' }
                    if(!$errorText){throw 'Missing inline validation error.'}
                    $rbw.Text='10000'
                    Click-Button (Button-ByLabel $child 'Tamam')
                    if($child.IsVisible){throw 'Valid settings did not close.'}
                } catch { $script:failure=$_ } finally { if($child -and $child.IsVisible){$child.Close()} }
            }
            Click-Button (Button-ByLabel $measure 'Ölçüm ayarları…')
        } catch { $script:failure=$_ } finally { if($measure){$measure.Close()} }
    }
    $null=$screenType.GetMethod('OpenLiveCable',$flags).Invoke($screen,@())
    if($script:failure){throw $script:failure}
    if(@(Get-ChildItem -LiteralPath $outDir -Filter '*.png').Count -ne 3){throw 'Missing screenshots.'}
} finally {
    $screen.Close(); $app.Shutdown()
}
