# Offline orchestration checks. No GitHub/Nexus requests or real pushes are made.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$temporary = Join-Path $root ('artifacts/release-automation/tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary -Force | Out-Null
$previousTestState = Get-Variable MfeReleaseTestState -Scope Global -ValueOnly -ErrorAction SilentlyContinue
$global:MfeReleaseTestState = @{ Release=$null; Latest=@{tag_name='v1.1.0.0'}; Calls=[Collections.Generic.List[string]]::new(); Branch="dev"; PushCount=0; ReleaseReadError=$null }
$commit = 'a' * 40
$archive = Join-Path $temporary 'MFE.zip'
$publish = Join-Path $temporary 'publish'
[void][IO.Directory]::CreateDirectory($publish)
[IO.File]::WriteAllText((Join-Path $publish 'MorphFaceEditor.exe'),'test executable')
& "$PSScriptRoot/New-ReleaseArchive.ps1" -PublishDirectory $publish -ArchivePath $archive
$manifest = @{ version='1.1.0.1'; tag='1.1.0.1'; channel='Stable'; commit=$commit; dirty=$false; archive='MFE.zip'; archiveSha256=(Get-FileHash $archive).Hash }
$manifestPath = Join-Path $temporary 'release-manifest.json'
function Save-Manifest { $manifest | ConvertTo-Json | Set-Content -LiteralPath $manifestPath }
Save-Manifest
[IO.File]::WriteAllText((Join-Path $temporary 'release-notes.md'), "Fix texture imports`n`nKeep the exact commit body.`n")
[IO.File]::WriteAllText((Join-Path $temporary 'SHA256SUMS.txt'),'test checksum')

function gh {
    $arguments = @($args)
    $global:MfeReleaseTestState.Calls.Add($arguments -join '|')
    $global:LASTEXITCODE = 0
    if ($arguments[0] -eq 'api') {
        if ($arguments[1] -like '*/commits/*') { return $commit }
        if ($arguments[1].EndsWith('/latest')) { $found = $global:MfeReleaseTestState.Latest }
        elseif ($arguments[1] -like '*/releases/tags/*') {
            # Pending draft tags are not visible through the published-release endpoint.
            $found = $global:MfeReleaseTestState.Release
            if ($found -and $found.draft) { $found = $null }
        }
        else { throw 'Unexpected mocked API endpoint.' }
        if ($null -eq $found) { $global:LASTEXITCODE = 1; return 'gh: Not Found (HTTP 404)' }
        return ($found | ConvertTo-Json)
    }
    if ($arguments[0] -ne 'release') { throw 'Unexpected mocked command.' }
    switch ($arguments[1]) {
        view {
            if ($global:MfeReleaseTestState.ReleaseReadError) {
                $global:LASTEXITCODE = 1
                return $global:MfeReleaseTestState.ReleaseReadError
            }
            $found = $global:MfeReleaseTestState.Release
            if ($null -eq $found) { $global:LASTEXITCODE = 1; return 'release not found' }
            return (@{ body=$found.body; isDraft=$found.draft; isPrerelease=$found.prerelease } | ConvertTo-Json)
        }
        create {
            $notesIndex = [Array]::IndexOf($arguments,'--notes-file')
            $global:MfeReleaseTestState.Release = @{ body=[IO.File]::ReadAllText($arguments[$notesIndex+1]); draft=$true; prerelease=($arguments -contains '--prerelease') }
        }
        edit {
            $notesIndex = [Array]::IndexOf($arguments,'--notes-file')
            if ($notesIndex -ge 0) { $global:MfeReleaseTestState.Release.body = [IO.File]::ReadAllText($arguments[$notesIndex+1]) }
            if ($arguments -contains '--draft=false') { $global:MfeReleaseTestState.Release.draft = $false }
        }
        delete { $global:MfeReleaseTestState.Release = $null }
        default { throw 'Unexpected mocked release command.' }
    }
}
function Run-Stage([string]$Stage,[string]$NexusVersionId) {
    & "$PSScriptRoot/Publish-Release.ps1" -Stage $Stage -ReleaseDirectory $temporary -NexusVersionId $NexusVersionId
}
function Assert([bool]$Condition,[string]$Message) { if (!$Condition) { throw $Message } }
function Expect-Failure([scriptblock]$Action,[string]$Message) {
    try { & $Action } catch { if ($_.Exception.Message -like $Message) { return }; throw }
    throw "Expected rejection: $Message"
}

$savedOutput = $env:GITHUB_OUTPUT
$env:GITHUB_OUTPUT = Join-Path $temporary 'outputs.txt'
try {
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        Assert ($zip.Entries.Count -eq 1 -and $zip.Entries[0].FullName -ceq 'MorphFaceEditor.exe') 'Expected one EXE at the ZIP root.'
    } finally { $zip.Dispose() }
    foreach ($extra in @('TexConverter.dll','MorphFaceEditor.runtimeconfig.json','README.md','documentation/guide.md')) {
        $badPublish = Join-Path $temporary ([guid]::NewGuid().ToString('N'))
        $path = Join-Path $badPublish $extra
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::WriteAllText((Join-Path $badPublish 'MorphFaceEditor.exe'),'test executable')
        [IO.File]::WriteAllText($path,'unexpected file')
        Expect-Failure {
            & "$PSScriptRoot/New-ReleaseArchive.ps1" -PublishDirectory $badPublish -ArchivePath "$badPublish.zip"
        } '*must contain only MorphFaceEditor.exe*'
    }
    Write-Host 'PASS single-EXE ZIP and rejection of loose libraries, runtime configuration and guides.'

    $manifest.tag = "v$($manifest.version)"
    Save-Manifest
    Expect-Failure { Run-Stage Prepare } '*Release tag does not match*'
    $manifest.tag = $manifest.version
    Save-Manifest
    Run-Stage Prepare
    Assert (@($global:MfeReleaseTestState.Calls | Where-Object { $_ -like 'release|create|1.1.0.1|*' }).Count -eq 1) 'Stable release did not use the bare numeric version as its tag.'
    Assert $global:MfeReleaseTestState.Release.draft 'A new release must remain a draft.'
    Assert ($global:MfeReleaseTestState.Release.body.StartsWith("Fix texture imports`n`nKeep the exact commit body.")) 'Commit message changed.'
    foreach ($readError in @('gh: Bad credentials (HTTP 401)', 'error connecting to api.github.com')) {
        $global:MfeReleaseTestState.ReleaseReadError = $readError
        $callCount = $global:MfeReleaseTestState.Calls.Count
        Expect-Failure { Run-Stage Prepare } '*Unable to read GitHub release*'
        Assert (@($global:MfeReleaseTestState.Calls | Select-Object -Skip $callCount | Where-Object { $_ -match '^release\|(create|edit|delete)\|' }).Count -eq 0) 'A failed lookup changed an existing release.'
    }
    $global:MfeReleaseTestState.ReleaseReadError = $null
    Expect-Failure { Run-Stage Publish } '*Nexus upload must complete*'
    Run-Stage BeginNexus
    Assert ($global:MfeReleaseTestState.Release.body.Contains('<!-- mfe-nexus:started -->')) 'A pending draft was not found before the Nexus upload.'
    Expect-Failure { Run-Stage Prepare } '*uncertain result*'
    Run-Stage CompleteNexus '12345'
    $callCount = $global:MfeReleaseTestState.Calls.Count
    Run-Stage Prepare
    Assert (($global:MfeReleaseTestState.Calls | Select-Object -Skip $callCount | Where-Object { $_ -match '^release\|(create|edit|delete)\|' }).Count -eq 0) 'Retry replaced already uploaded assets.'
    Assert ((Get-Content -Raw $env:GITHUB_OUTPUT).Contains('skip_nexus=true')) 'Retry did not skip Nexus.'
    Run-Stage Publish
    Assert (!$global:MfeReleaseTestState.Release.draft) 'Completed release was not published.'
    Run-Stage Prepare
    Assert ((Get-Content -Raw $env:GITHUB_OUTPUT).Contains('published=true')) 'Published retry was not recognised.'
    foreach ($latestTag in @('v1.1.0.2','1.1.0.2')) {
        $global:MfeReleaseTestState.Latest = @{tag_name=$latestTag}
        Expect-Failure { Run-Stage Prepare } '*refusing to downgrade Nexus*'
    }
    $global:MfeReleaseTestState.Latest = $null
    $global:MfeReleaseTestState.Release.body = 'Manually authored release for another commit'
    Expect-Failure { Run-Stage Prepare } '*another source*'
    $manifest.dirty = $true
    Save-Manifest
    Expect-Failure { Run-Stage Prepare } '*validation packages cannot be published*'
    Write-Host 'PASS release stages, exact commit notes, retry recovery, source collision, downgrade and dirty-package checks.'

    $manifest.dirty = $false
    Save-Manifest
    Expect-Failure { Run-Stage PublishBeta } '*does not match the release channel*'
    $manifest.channel = 'Beta'
    $manifest.tag = "$($manifest.version)-beta.$($commit.Substring(0,12))"
    Save-Manifest
    $global:MfeReleaseTestState.Release = $null
    Expect-Failure { Run-Stage Prepare } '*does not match the release channel*'
    $callCount = $global:MfeReleaseTestState.Calls.Count
    Run-Stage PublishBeta
    Assert $global:MfeReleaseTestState.Release.prerelease 'Beta was not marked as a prerelease.'
    Assert (!$global:MfeReleaseTestState.Release.draft) 'Beta was left as a private draft.'
    $betaCalls = @($global:MfeReleaseTestState.Calls | Select-Object -Skip $callCount)
    Assert (@($betaCalls | Where-Object { $_ -like 'release|create|1.1.0.1-beta.aaaaaaaaaaaa|*' -and $_ -like '*|--latest=false*' }).Count -eq 1) 'Beta creation must use the expected unprefixed tag and never mark it latest.'
    Assert (@($betaCalls | Where-Object { $_ -like 'release|edit|*' -and $_ -like '*|--latest=false*' }).Count -eq 1) 'Beta publication could become the latest stable release.'
    Assert (@($betaCalls | Where-Object { $_ -like '*mfe-nexus*' -or $_ -like 'api|*/releases/latest' }).Count -eq 0) 'Beta touched stable publication state.'
    $callCount = $global:MfeReleaseTestState.Calls.Count
    Run-Stage PublishBeta
    Assert (@($global:MfeReleaseTestState.Calls | Select-Object -Skip $callCount | Where-Object { $_ -match '^release\|(create|edit|delete)\|' }).Count -eq 0) 'Published beta was uploaded again.'
    $global:MfeReleaseTestState.Release.draft = $true
    $callCount = $global:MfeReleaseTestState.Calls.Count
    Run-Stage PublishBeta
    Assert (!$global:MfeReleaseTestState.Release.draft) 'An interrupted beta draft was not published on retry.'
    Assert (@($global:MfeReleaseTestState.Calls | Select-Object -Skip $callCount | Where-Object { $_ -like 'release|delete|*' }).Count -eq 1) 'An interrupted beta draft was not found before replacement.'
    Write-Host 'PASS shareable beta publication, channel separation, stable latest protection and idempotent retries.'

    function git {
        $global:LASTEXITCODE = 0
        switch ($args[0]) {
            'symbolic-ref' { return $global:MfeReleaseTestState.Branch }
            'remote' { return 'https://github.com/AudemusN7/LEBioMorphFaceEditor.git' }
            'push' {
                Assert (($args -join '|') -eq "push|origin|HEAD:refs/heads/$($global:MfeReleaseTestState.Branch)") 'Hook pushed an unexpected ref or used extra options.'
                $global:MfeReleaseTestState.PushCount++
            }
            default { throw 'Unexpected mocked Git command.' }
        }
    }
    $global:MfeReleaseTestState.PushCount = 0
    $global:MfeReleaseTestState.Branch = 'codex/test'
    & "$PSScriptRoot/Push-ReleaseBranch.ps1"
    Assert ($global:MfeReleaseTestState.PushCount -eq 0) 'An unrelated branch was pushed automatically.'
    $global:MfeReleaseTestState.Branch = 'dev'
    & "$PSScriptRoot/Push-ReleaseBranch.ps1"
    Assert ($global:MfeReleaseTestState.PushCount -eq 1) 'dev was not pushed exactly once.'
    $global:MfeReleaseTestState.Branch = 'main'
    & "$PSScriptRoot/Push-ReleaseBranch.ps1"
    Assert ($global:MfeReleaseTestState.PushCount -eq 2) 'main was not pushed exactly once.'
    Write-Host 'PASS local hooks push dev and main only, with exact branch refs and no force-push.'
} finally {
    $env:GITHUB_OUTPUT = $savedOutput
    if ($null -eq $previousTestState) { Remove-Variable MfeReleaseTestState -Scope Global }
    else { $global:MfeReleaseTestState = $previousTestState }
}
