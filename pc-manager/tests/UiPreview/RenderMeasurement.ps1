[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Isolated Windows CI only.' }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem, PresentationFramework, PresentationCore, WindowsBase
$outDir = (New-Item -ItemType Directory -Force preview).FullName
$workbook = Join-Path $outDir 'Ornek-olcum.xlsx'
$zip = [IO.Compression.ZipFile]::Open($workbook,[IO.Compression.ZipArchiveMode]::Create)
function Add-Part([string]$Name,[string]$Xml) {
    $entry = $zip.CreateEntry($Name)
    $writer = New-Object IO.StreamWriter($entry.Open(),[Text.UTF8Encoding]::new($false))
    try { $writer.Write($Xml) } finally { $writer.Dispose() }
}
function N([double]$Value) { $Value.ToString('0.#####',[Globalization.CultureInfo]::InvariantCulture) }
try {
    Add-Part 'xl/workbook.xml' '<workbook xmlns:r="urn:preview"><sheets><sheet name="Sentetik olcum" r:id="r1"/></sheets></workbook>'
    Add-Part 'xl/_rels/workbook.xml.rels' '<Relationships><Relationship Id="r1" Type="urn:preview/worksheet" Target="worksheets/sheet1.xml"/></Relationships>'
    $xml = New-Object Text.StringBuilder
    [void]$xml.Append('<worksheet><sheetData><row r="1">')
    $head = [ordered]@{B='Frekans (MHz)';C='Genlik (dBm)';D='Pulse Width (us)';E='PRI (us)';F='Frekans';G='Pulse Width (us)';I='PRI (us)';J='PA 1';K='PA 2';V='Dinamik alan'}
    foreach($h in $head.GetEnumerator()){
        [void]$xml.Append(('<c r="{0}1" t="inlineStr"><is><t>{1}</t></is></c>' -f $h.Key,$h.Value))
    }
    [void]$xml.Append('</row>')
    $i=1
    foreach($freq in 1000,1025){
        foreach($g in 1,2,3){
            for($n=1;$n -le 120;$n++){
                $i++
                $f = N ($freq - 0.02)
                $width = N (2.2 + $g*0.1 + 0.045*[Math]::Sin($n/9.0+$g))
                $pri = N (200 + $g*1.3 + 0.36*[Math]::Cos($n/11.0+$g))
                $pa = N (-7 - $g*2.0 + 0.82*[Math]::Sin($n/13.0+$g) + 0.28*[Math]::Cos($n/3.5))
                $pb = N (-8 - $g*2.0 + 0.7*[Math]::Sin($n/12.0+$g+0.5))
                [void]$xml.Append(('<row r="{0}"><c r="B{0}"><v>{1}</v></c><c r="C{0}"><v>-12</v></c><c r="D{0}"><v>2.5</v></c><c r="E{0}"><v>200</v></c><c r="F{0}"><v>{2}</v></c><c r="G{0}"><v>{3}</v></c><c r="I{0}"><v>{4}</v></c><c r="J{0}"><v>{5}</v></c><c r="K{0}"><v>{6}</v></c><c r="V{0}" t="inlineStr"><is><t>Alan {7}</t></is></c></row>' -f $i,$freq,$f,$width,$pri,$pa,$pb,$g))
            }
        }
    }
    [void]$xml.Append('</sheetData></worksheet>')
    Add-Part 'xl/worksheets/sheet1.xml' $xml.ToString()
} finally { $zip.Dispose() }

# Substitute only the file dialog selection in this throwaway preview build.
# The real importer, controls and rendering are unchanged.
$source = (Resolve-Path ui/MeasurementView.cs).Path
$original = [IO.File]::ReadAllText($source)
$replace = 'if(dialog.ShowDialog(this)!=true)return;'
if (!$original.Contains($replace)) { throw 'Preview injection point not found.' }
$mock = $original.Replace('MeasurementWorkbook.Read(dialog.FileName)','MeasurementWorkbook.Read(previewPath)').Replace('Path.GetFileName(dialog.FileName)','Path.GetFileName(previewPath)').Replace($replace,'var previewPath=Environment.GetEnvironmentVariable("PCM_PREVIEW_XLSX"); if(string.IsNullOrWhiteSpace(previewPath)){if(dialog.ShowDialog(this)!=true)return; previewPath=dialog.FileName;}')
[IO.File]::WriteAllText($source,$mock,[Text.UTF8Encoding]::new($false))
try { & ./build.ps1 } finally { [IO.File]::WriteAllText($source,$original,[Text.UTF8Encoding]::new($false)) }
$env:PCM_PREVIEW_XLSX = $workbook

$app = New-Object System.Windows.Application
$app.ShutdownMode = 'OnExplicitShutdown'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path 'portable/PCManager.exe').Path)
$screenType = $assembly.GetType('PCManager.Screen',$true)
$flags = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$screen = $screenType.GetConstructors($flags)[0].Invoke([object[]]@($false))
$screen.Width=1150; $screen.Height=710
$screen.ShowActivated=$false; $screen.ShowInTaskbar=$false
function Tick {
    $app.Dispatcher.InvokeAsync([Action]{},[System.Windows.Threading.DispatcherPriority]::ApplicationIdle).Wait() | Out-Null
}
function Capture {
    $screen.Content.UpdateLayout()
    Tick
    $w=[int][Math]::Ceiling($screen.Content.ActualWidth); $h=[int][Math]::Ceiling($screen.Content.ActualHeight)
    if($w -lt 700 -or $h -lt 480){throw "Invalid preview size: ${w}x${h}"}
    $r=New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w,$h,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
    $r.Render($screen.Content); return $r
}
try {
    $screen.Show()
    $screenType.GetField('timer',$flags).GetValue($screen).Stop()
    $screenType.GetMethod('OpenWorkspace',$flags).Invoke($screen,[object[]]@('measurement')) | Out-Null
    $tabs=$screenType.GetField('tabs',$flags).GetValue($screen)
    Tick
    $panel=$tabs.SelectedContent.Children[0]
    $bar=$panel.Children[0]
    $open=$bar.Children[0]
    $open.RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    $deadline=[DateTime]::UtcNow.AddSeconds(20)
    do { Tick; if($open.IsEnabled){break}; Start-Sleep -Milliseconds 100 } while([DateTime]::UtcNow -lt $deadline)
    if(!$bar.Children[2].IsEnabled){throw 'Example workbook did not import.'}
    $checks=$panel.Children[4].Content.Children
    if($checks.Count -ne 3){throw 'Expected three dynamic areas.'}
    foreach($check in $checks){$check.IsChecked=$true}
    $card=$panel.Children | Where-Object { $_.GetType().Name -eq 'AppliedSettingsCard' }
    if(!$card -or $card.Child.Children[0].Text -notlike '*1000 MHz'){throw 'The settings card did not show the selected frequency.'}
    if($card.Child.Children[2].Children[1].Children[1].Text -ne '-12 dBm'){throw 'The settings card did not show applied amplitude.'}
    $screen.Content.Background=$screen.Background
    $a=Capture
    $bar.Children[2].RaiseEvent([System.Windows.RoutedEventArgs]::new([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    Tick
    $b=Capture
    $w=$a.PixelWidth; $h=$a.PixelHeight+$b.PixelHeight+10
    $visual=New-Object System.Windows.Media.DrawingVisual
    $draw=$visual.RenderOpen()
    try {
        $draw.DrawRectangle([System.Windows.Media.Brushes]::White,$null,[System.Windows.Rect]::new(0,0,$w,$h))
        $draw.DrawImage($a,[System.Windows.Rect]::new(0,0,$w,$a.PixelHeight))
        $draw.DrawImage($b,[System.Windows.Rect]::new(0,($a.PixelHeight+10),$w,$b.PixelHeight))
    } finally { $draw.Close() }
    $final=New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w,$h,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
    $final.Render($visual)
    $encoder=New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($final))
    $dest=[IO.File]::Create((Join-Path $outDir 'PC-Manager-Olcum-Grafigi.png'))
    try { $encoder.Save($dest) } finally { $dest.Dispose() }
} finally {
    $screen.Close(); $app.Shutdown()
}
