$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$null=& "$PSScriptRoot\scripts\Version.ps1"
$fw=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.dll','System.Core.dll','System.Management.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll','System.Drawing.dll','System.Xml.dll','System.Xaml.dll','System.Windows.Forms.dll','WPF\PresentationFramework.dll','WPF\PresentationCore.dll','WPF\WindowsBase.dll') | ForEach-Object { "/r:$fw\$_" }
$outDir=if($env:PULSE_STAGE){"staging"}else{"dist"}
New-Item -ItemType Directory -Force $outDir | Out-Null
if(!(Test-Path src\pulse.ico)){
 Add-Type -AssemblyName System.Drawing
 $bitmap=[Drawing.Bitmap]::new(64,64)
 $g=[Drawing.Graphics]::FromImage($bitmap)
 $g.SmoothingMode='AntiAlias'
 $g.Clear([Drawing.Color]::FromArgb(24,30,27))
 $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(189,250,96),5.5)
 $pen.LineJoin='Round';$pen.StartCap='Round';$pen.EndCap='Round'
 $g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(6,34),[Drawing.Point]::new(17,34),[Drawing.Point]::new(25,14),[Drawing.Point]::new(36,51),[Drawing.Point]::new(45,28),[Drawing.Point]::new(57,28)))
 $stream=[IO.File]::Create("$PSScriptRoot\src\pulse.ico")
 try{[Drawing.Icon]::FromHandle($bitmap.GetHicon()).Save($stream)}finally{$stream.Dispose();$g.Dispose();$pen.Dispose();$bitmap.Dispose()}
}
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /win32icon:src\pulse.ico "/out:$outDir\Pulse.exe" /resource:src\Main.xaml,Main.xaml @refs src\*.cs
if($LASTEXITCODE){throw "Compilation failed"}
Copy-Item -LiteralPath docs\Guide.ru.txt -Destination "$outDir\Инструкция.txt" -Force
Copy-Item -LiteralPath LICENSE -Destination "$outDir/LICENSE" -Force
