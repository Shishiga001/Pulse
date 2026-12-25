$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\build.ps1"
& "$fw\csc.exe" /nologo /codepage:65001 /target:exe /define:TEST /main:Pulse.Check /platform:x64 /out:tests\Check.exe /resource:src\Main.xaml,Main.xaml @refs src\*.cs tests\Check.cs
if($LASTEXITCODE){throw 'test build failed'}
foreach($name in 'Game','Background','Parent','AppClose','AppKeep','AppHold','AppSilent','AppBurn'){Copy-Item tests\Check.exe "tests\PulseFixture$name.exe" -Force}
& .\tests\Check.exe
if($LASTEXITCODE){throw 'Checks failed'}


