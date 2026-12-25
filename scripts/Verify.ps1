#requires -Version 7.0
# This script must not launch Pulse, the integration suite, or any desktop automation.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$oldStage=$env:PULSE_STAGE
Push-Location $root
try {
    if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use 64-bit PowerShell 7 on Windows'}
    $release=& ./scripts/Version.ps1
    if(Test-Path -LiteralPath .git){
        $files=@(git -c core.quotepath=false ls-files --cached --others --exclude-standard)
        if($LASTEXITCODE){throw 'Could not list project files'}
    } else {
        $files=@(Get-ChildItem . -File -Recurse -Force | ForEach-Object {
            [IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/')
        } | Where-Object {$_ -notmatch '^(staging|dist)/'})
    }
    $public='^(\.gitignore|\.github/workflows/verify\.yml|AGENTS\.md|LICENSE|README(\.ru)?\.md|CHANGELOG\.md|(publish|build)\.ps1|scripts/(Verify|Version)\.ps1|src/([A-Za-z0-9_]+\.cs|Main\.xaml|pulse\.ico)|tests/((Check|SafeCheck)\.cs|run\.ps1)|docs/(Guide\.ru\.txt|brand/pulse-banner\.png|screenshots/[a-z0-9_-]+\.png))$'
    $private='(?i)(?:[A-Z]:[\\/](?:Users|Documents and Settings)[\\/]|/(?:Users|home)/[^/\s]+/|-----BEGIN [A-Z ]*PRIVATE KEY-----|github_pat_[A-Za-z0-9_]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|sk-[A-Za-z0-9_-]{24,}|AKIA[A-Z0-9]{16}|https?://[^/\s:]+:[^/\s]+@|(?:password|api[_-]?key|access[_-]?token|client[_-]?secret)\s*[:=]\s*["''][^"'']{6,})'
    foreach($name in $files){
        if($name -cnotmatch $public){throw "Unexpected public path: $name"}
        $file=Get-Item -LiteralPath $name -Force
        if($file.LinkType -or $file.Length -gt 5MB){throw "Review link or large file: $name"}
        if($name -match '\.(png|ico)$'){continue}
        $body=[IO.File]::ReadAllText($file.FullName)
        if($body.Contains([char]0) -or $body -match $private){throw "Review possible private data in $name"}
        if($name -like 'README*.md'){
            foreach($link in [regex]::Matches($body,'(?:src="|href="|\]\()([^"()#\s]+)')){
                $target=$link.Groups[1].Value
                if($target -notmatch '^https://' -and $files -cnotcontains $target){throw "Broken link in $name to $target"}
            }
        }
        if($name -like '*.ps1'){
            $errors=$null
            $null=[Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$null,[ref]$errors)
            if($errors.Count){throw "$name has syntax errors: $($errors[0].Message)"}
        }
    }
    foreach($required in 'LICENSE','README.md','README.ru.md','docs/Guide.ru.txt','src/pulse.ico','src/Main.xaml','tests/SafeCheck.cs'){
        if($files -cnotcontains $required){throw "Missing $required"}
    }
    $null=[xml](Get-Content -Raw -Encoding utf8 src/Main.xaml)
    $env:PULSE_STAGE='yes'
    . ./build.ps1
    $exe=(Resolve-Path staging/Pulse.exe).Path
    $assembly=[Reflection.AssemblyName]::GetAssemblyName($exe)
    if($assembly.Name -cne 'Pulse' -or $assembly.Version.ToString() -ne "$($release.Version).0"){throw 'Wrong executable version'}
    $pe=[IO.File]::ReadAllBytes($exe)
    $offset=[BitConverter]::ToInt32($pe,60)
    if([BitConverter]::ToUInt32($pe,$offset) -ne 0x4550 -or
       [BitConverter]::ToUInt16($pe,$offset+4) -ne 0x8664 -or
       [BitConverter]::ToUInt16($pe,$offset+92) -ne 2){throw 'Expected a Windows x64 GUI executable'}
    & "$fw\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 /main:Pulse.SafeCheck /out:staging\SafeCheck.exe @refs src\*.cs tests\SafeCheck.cs
    if($LASTEXITCODE){throw 'Safe checks failed to compile'}
    & ./staging/SafeCheck.exe
    if($LASTEXITCODE){throw "Isolated checks failed ($LASTEXITCODE)"}
    Write-Host "Verified Pulse $($release.Version), x64 GUI, $($files.Count) public files."
} finally {
    $env:PULSE_STAGE=$oldStage
    Pop-Location
}
