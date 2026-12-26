#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Preview')]
param(
    [ValidateSet('Update','Release')][string]$Mode='Update',
    [string]$Message,
    [Parameter(ParameterSetName='Publish',Mandatory)][switch]$Apply,
    [Parameter(ParameterSetName='Local',Mandatory)][switch]$CommitOnly
)
$ErrorActionPreference='Stop'
$repo='Shishiga001/Pulse'
$remote="https://github.com/$repo.git"
$gh=(Get-Command gh.exe -ErrorAction SilentlyContinue).Source
if(!$gh){$gh=Join-Path $env:ProgramFiles 'GitHub CLI/gh.exe'}
if(!(Test-Path -LiteralPath $gh)){throw 'GitHub CLI is not installed'}
if($env:GIT_INDEX_FILE -or $env:GIT_DIR -or $env:GIT_WORK_TREE){throw 'Use the normal checkout without Git path overrides'}
if($env:GH_HOST -and $env:GH_HOST -ne 'github.com'){throw 'Expected github.com'}
function Invoke-PulseGit {
    & git -c core.safecrlf=false -c core.whitespace=cr-at-eol -c push.followTags=false @args
    if($LASTEXITCODE){throw "Git failed: $($args[0]) ($LASTEXITCODE)"}
}
function Invoke-PulseGh {
    & $gh @args
    if($LASTEXITCODE){throw "GitHub CLI failed: $($args[0]) ($LASTEXITCODE)"}
}
function Get-PulseHash([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Confirm-PulseTarget {
    if((Invoke-PulseGit branch --show-current) -cne 'main'){throw 'Expected branch main'}
    foreach($urls in @((Invoke-PulseGit remote get-url --all origin),(Invoke-PulseGit remote get-url --push --all origin))){
        if(@($urls).Count -ne 1 -or $urls -cne $remote){throw 'Unexpected origin URL'}
    }
    if((Invoke-PulseGh api user --jq .login) -cne 'Shishiga001'){throw 'Unexpected GitHub account'}
    $info=Invoke-PulseGh repo view $repo --json 'nameWithOwner,viewerPermission,defaultBranchRef,isArchived,isPrivate' | ConvertFrom-Json
    if($info.nameWithOwner -cne $repo -or $info.defaultBranchRef.name -cne 'main' -or
       $info.isArchived -or $info.isPrivate -or $info.viewerPermission -notin 'ADMIN','MAINTAIN','WRITE'){
        throw 'Check repository identity, visibility, default branch and permissions'
    }
}
function Confirm-NewVersion {
    if($release.Pending){throw 'Move Unreleased changes into a numbered release first'}
    $tags=@(Invoke-PulseGit ls-remote --tags --refs origin | ForEach-Object {($_ -split 'refs/tags/')[-1]})
    $tags+=@(Invoke-PulseGit tag --list $tag)
    $tags+=@(Invoke-PulseGh api "repos/$repo/releases?per_page=100" --paginate --jq '.[].tag_name')
    foreach($existing in $tags){
        if($existing -eq $tag -or ($existing -match '^v(\d+\.\d+\.\d+)$' -and [version]$Matches[1] -ge [version]$release.Version)){
            throw "Release or tag already exists at or above $tag. Inspect existing drafts. No overwrites."
        }
    }
}
function Wait-PulseCI([string]$Commit){
    $end=[DateTime]::UtcNow.AddMinutes(12)
    do{
        $runs=Invoke-PulseGh api "repos/$repo/actions/runs?event=push&head_sha=$Commit&per_page=100" | ConvertFrom-Json
        $run=$runs.workflow_runs | Where-Object {
            $_.head_sha -ceq $Commit -and $_.head_branch -eq 'main' -and $_.path -eq '.github/workflows/verify.yml'
        } | Sort-Object id -Descending | Select-Object -First 1
        if($run -and $run.status -eq 'completed'){
            if($run.conclusion -ne 'success'){throw "GitHub verification failed: $($run.html_url)"}
            Write-Host "CI passed: $($run.html_url)"
            return
        }
        Start-Sleep -Seconds 8
    }while([DateTime]::UtcNow -lt $end)
    throw 'Timed out waiting for verification on the exact commit. No release published.'
}
function Confirm-PulseAssets($Record,[bool]$Draft){
    if($Record.tag_name -cne $tag -or $Record.draft -ne $Draft -or $Record.prerelease -ne $false -or
       $Record.target_commitish -ne $sha -or $Record.assets.Count -ne 3){throw 'Unexpected release state'}
    foreach($name in 'Pulse.exe','SHA256SUMS.txt','LICENSE'){
        $asset=@($Record.assets | Where-Object name -CEQ $name)
        $local=Join-Path $package $name
        if($asset.Count -ne 1 -or $asset[0].state -ne 'uploaded' -or
           $asset[0].size -ne (Get-Item $local).Length -or $asset[0].digest -ne "sha256:$(Get-PulseHash $local)"){
            throw "Asset verification failed for $name"
        }
    }
}
function Confirm-PulseHead {
    $branch=Invoke-PulseGit ls-remote --exit-code origin refs/heads/main
    if(($branch -split '\s+')[0] -cne $sha){throw 'Remote main changed. Review before publishing.'}
}
Push-Location $PSScriptRoot
try {
    if(!(Test-Path .git -PathType Container)){throw 'Run from the connected Pulse checkout'}
    Confirm-PulseTarget
    foreach($state in 'MERGE_HEAD','CHERRY_PICK_HEAD','REVERT_HEAD','rebase-apply','rebase-merge','index.lock'){
        if(Test-Path ".git/$state"){throw "Finish pending Git operation first: $state"}
    }
    if(Invoke-PulseGit diff --cached --name-only){throw 'Review pre-existing staged changes first'}
    Invoke-PulseGit fetch --no-tags origin main
    $base=Invoke-PulseGit rev-parse origin/main
    $head=Invoke-PulseGit rev-parse HEAD
    Invoke-PulseGit merge-base --is-ancestor $base $head
    $release=& ./scripts/Version.ps1
    $tag=$release.Tag
    if($Mode -eq 'Release'){Confirm-NewVersion}
    $runDir=(New-Item -ItemType Directory -Path ".pulse-local/runs/$([guid]::NewGuid().ToString('N'))" -Force).FullName
    $source=(New-Item -ItemType Directory -Path "$runDir/tree").FullName
    $package=(New-Item -ItemType Directory -Path "$runDir/package").FullName
    # Stage into a temporary index. Preview never stages files in the user's index.
    $env:GIT_INDEX_FILE="$runDir/index"
    try {
        Invoke-PulseGit read-tree $head
        Invoke-PulseGit add --all -- .
        $tree=Invoke-PulseGit write-tree
        if(Invoke-PulseGit ls-files --stage | Where-Object {$_ -notmatch '^100(644|755) '}){
            throw 'Unexpected symlink, submodule or conflict'
        }
        Invoke-PulseGit diff --cached --check $base
        Invoke-PulseGit diff --cached --stat $base
        Invoke-PulseGit checkout-index --all "--prefix=$($source.Replace('\','/'))/"
    } finally {Remove-Item Env:GIT_INDEX_FILE -ErrorAction SilentlyContinue}
    $changed=$tree -cne (Invoke-PulseGit rev-parse 'HEAD^{tree}')
    if($head -ne $base){
        Invoke-PulseGit log --oneline "$base..HEAD"
        foreach($pending in (Invoke-PulseGit rev-list "$base..HEAD")){
            if($pending -eq $head -and !$changed){continue}
            if(!(Test-Path -LiteralPath ".pulse-local/verified/$pending")){
                throw "Review unpublished commit $pending before adding more changes."
            }
        }
    }
    & "$source/scripts/Verify.ps1"
    $snapshotRelease=& "$source/scripts/Version.ps1"
    if($snapshotRelease.Tag -cne $tag){throw 'Version changed during verification'}
    $exe="$package/Pulse.exe"
    Copy-Item -LiteralPath "$source/staging/Pulse.exe" -Destination $exe
    Copy-Item -LiteralPath "$source/LICENSE" -Destination "$package/LICENSE"
    $licenseHash=Get-PulseHash "$package/LICENSE"
    $hash=Get-PulseHash $exe
    "$hash  Pulse.exe" | Set-Content "$package/SHA256SUMS.txt" -Encoding ascii
    $notes=$snapshotRelease.Notes + [Environment]::NewLine + [Environment]::NewLine + "License: GNU GPL v3 (see LICENSE asset). Corresponding source: https://github.com/$repo/archive/refs/tags/$tag.zip" + [Environment]::NewLine + [Environment]::NewLine + "SHA-256 (Pulse.exe)  "+$hash
    $notes | Set-Content "$package/Release.md" -Encoding utf8
    $notesHash=Get-PulseHash "$package/Release.md"
    Write-Host "Verified $tag tree $tree"
    Write-Host "Package: $package"
    Write-Host "SHA-256: $hash"
    Invoke-PulseGit push --dry-run --porcelain origin HEAD:refs/heads/main
    if(!$Apply -and !$CommitOnly){
        Write-Host "PREVIEW $Mode. No commits, tags, uploads or remote changes."
        return
    }
    if((Invoke-PulseGit rev-parse HEAD) -cne $head -or (Invoke-PulseGit diff --cached --name-only)){
        throw 'HEAD or the index changed during verification'
    }
    if($changed){
        if(!$Message){$Message=if($Mode -eq 'Release'){"Prepare Pulse $tag"}else{"Update Pulse $tag source and documentation"}}
        Invoke-PulseGit add --all -- .
        if((Invoke-PulseGit write-tree) -cne $tree){throw 'Files changed during verification. Review staged files.'}
        Invoke-PulseGit commit -m $Message
    }
    $sha=Invoke-PulseGit rev-parse HEAD
    if((Invoke-PulseGit rev-parse 'HEAD^{tree}') -cne $tree -or (Invoke-PulseGit status --porcelain)){
        throw 'Checkout no longer matches the verified tree'
    }
    $null=New-Item .pulse-local/verified -ItemType Directory -Force
    $tree | Set-Content -LiteralPath ".pulse-local/verified/$sha" -Encoding ascii
    if($CommitOnly){Write-Host "Local commit $sha. Nothing pushed.";return}
    Confirm-PulseTarget
    if($sha -ne $base){Invoke-PulseGit push origin ($sha+':refs/heads/main')}
    Confirm-PulseHead
    Write-Host "Remote main verified at $sha"
    if($Mode -eq 'Update' -and $sha -eq $base){return}
    Wait-PulseCI $sha
    if($Mode -ne 'Release'){return}
    Confirm-PulseHead
    Confirm-NewVersion
    if((Get-PulseHash $exe) -ne $hash -or (Get-PulseHash "$package/LICENSE") -ne $licenseHash -or (Get-PulseHash "$package/Release.md") -ne $notesHash -or
       (Get-Content "$package/SHA256SUMS.txt" -Raw).Trim() -cne "$hash  Pulse.exe"){
        throw 'Local package changed after validation'
    }
    # Publishing the draft creates the tag at target_commitish. Never replace an existing release or tag.
    Invoke-PulseGh release create $tag -R $repo --draft --target $sha --title "Pulse $($release.Version)" --notes-file "$package/Release.md" $exe "$package/SHA256SUMS.txt" "$package/LICENSE"
    $drafts=@(Invoke-PulseGh api "repos/$repo/releases?per_page=100" --paginate --jq ('.[] | select(.tag_name == "'+$tag+'" and .draft) | .id'))
    if($drafts.Count -ne 1 -or $drafts[0] -notmatch '^\d+$'){throw 'Check the release draft on GitHub'}
    $endpoint="repos/$repo/releases/$($drafts[0])"
    Confirm-PulseAssets (Invoke-PulseGh api $endpoint | ConvertFrom-Json) $true
    Confirm-PulseHead
    if(Invoke-PulseGit ls-remote --tags --refs origin "refs/tags/$tag"){throw 'Tag appeared during upload. Inspect draft.'}
    $published=Invoke-PulseGh api --method PATCH $endpoint -F draft=false -F prerelease=false -f make_latest=true | ConvertFrom-Json
    Confirm-PulseAssets $published $false
    $ref=Invoke-PulseGit ls-remote --exit-code origin "refs/tags/$tag"
    if(($ref -split '\s+')[0] -cne $sha){throw 'Published tag differs from verified SHA. Inspect GitHub.'}
    Invoke-PulseGit fetch --no-tags origin ("refs/tags/"+$tag+":refs/tags/"+$tag)
    $latest=Invoke-PulseGh api "repos/$repo/releases/latest" | ConvertFrom-Json
    if($latest.id -ne $published.id){throw "Check the latest release on GitHub."}
    Write-Host "Published and verified: $($published.html_url)"
} finally {Pop-Location}
