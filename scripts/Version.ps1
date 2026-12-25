#requires -Version 7.0
[CmdletBinding()]
param([switch]$Write)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$text = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'))
$sections = [regex]::Split($text, '(?m)^## ')
$pending = $sections.Count -gt 1 -and $sections[1] -match '^Unreleased\r?\n'
$start = if($pending){2}else{1}
if($start -ge $sections.Count){throw 'Missing numbered changelog section'}
$previous = $null
for($i=$start; $i -lt $sections.Count; $i++){
    $parts = $sections[$i] -split '\r?\n',2
    if($parts.Count -ne 2 -or $parts[0] -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' -or
       $parts[1] -notmatch '(?m)^- \S'){throw "Invalid changelog section $i. Use ## X.Y.Z and bullets."}
    $v = [version]$parts[0]
    if($null -ne $previous -and $v -ge $previous){throw 'Versions must be unique, newest first'}
    if($i -eq $start){$version=$parts[0]; $notes=$parts[1].Trim()}
    $previous=$v
}
$specs = @(
    @('src/Main.cs','(?<=\[assembly:AssemblyVersion\(")\d+\.\d+\.\d+\.0(?="\)\])',"$version.0"),
    @('README.md','(?<=<sub>Pulse )\d+\.\d+\.\d+(?= ·)', $version),
    @('README.ru.md','(?<=<sub>Pulse )\d+\.\d+\.\d+(?= ·)', $version),
    @('docs/Guide.ru.txt','(?m)(?<=^PULSE )\d+\.\d+\.\d+(?= +/)', $version)
)
foreach($spec in $specs){
    $path=Join-Path $root $spec[0]
    $content=[IO.File]::ReadAllText($path)
    $pattern=[regex]$spec[1]
    if($pattern.Matches($content).Count -ne 1){throw "Missing or ambiguous version in $path"}
    $fixed=$pattern.Replace($content,$spec[2])
    if($fixed -cne $content){
        if(!$Write){throw "Version mismatch in $path. Run ./scripts/Version.ps1 -Write"}
        $bom=[IO.File]::ReadAllBytes($path)[0] -eq 239
        [IO.File]::WriteAllText($path,$fixed,[Text.UTF8Encoding]::new($bom))
    }
}
[pscustomobject]@{Version=$version; Tag="v$version"; Notes=$notes; Pending=$pending}
