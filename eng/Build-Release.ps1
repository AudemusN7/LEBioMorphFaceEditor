param(
    [string]$OutputDirectory = 'artifacts/releases',
    [ValidateSet('Stable','Beta')][string]$Channel = 'Stable',
    [switch]$AllowDirty
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location $repo
try {
    $dirty = !!(git status --porcelain --untracked-files=normal)
    if ($dirty -and !$AllowDirty) { throw 'Release builds require a clean checkout. Use -AllowDirty only for local packaging validation.' }
    $commit = (git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Unable to read the source commit.' }
    [xml]$props = Get-Content -Raw Version.props
    $version = [string]$props.Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw 'Version.props must contain a four-part version.' }
    $tag = if ($Channel -eq 'Beta') { "$version-beta.$($commit.Substring(0,12))" } else { $version }
    $outputRoot = [IO.Path]::GetFullPath($OutputDirectory, $repo)
    $release = Join-Path $outputRoot $tag
    if (Test-Path -LiteralPath $release) { throw "Output already exists: $release. Choose a fresh output directory." }
    $publish = Join-Path $release 'MorphFaceEditor'
    New-Item -ItemType Directory -Path $release -Force | Out-Null

    & "$PSScriptRoot/Verify-LegendaryExplorerCore.ps1"
    if ($LASTEXITCODE -ne 0) { throw 'Pinned dependency verification failed.' }
    & "$PSScriptRoot/Assert-NativeRelease.ps1" lib/LegendaryExplorerCore/TexConverter.dll
    & "$PSScriptRoot/Assert-NativeRelease.ps1" lib/LegendaryExplorerCore/CompressionWrappers.dll
    # Inspect the SDK's actual bundle inputs. The publish directory only contains the finished EXE.
    $inputsPath = Join-Path $release 'verification/bundle-inputs.json'
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($inputsPath))
    dotnet publish src/MorphFaceEditor/MorphFaceEditor.csproj -c Release --self-contained false -p:RestoreLockedMode=true `
        --disable-build-servers -m:1 -o $publish "-p:SourceRevisionId=$commit" `
        -getItem:FilesToBundle "-getResultOutputFile:$inputsPath"
    if ($LASTEXITCODE -ne 0) { throw 'Release publish failed.' }

    $editorAssemblies = @('MorphFaceEditor.dll','MorphFaceEditor.Core.dll','MorphFaceEditor.LegendaryExplorer.dll',
                          'MorphFaceEditor.Localisation.dll','MorphFaceEditor.Rendering.dll')
    $hostFiles = @('MorphFaceEditor.exe','MorphFaceEditor.deps.json','MorphFaceEditor.runtimeconfig.json')
    $pinnedLibraries = @('LegendaryExplorerCore.dll','CompressionWrappers.dll','TexConverter.dll')
    $inputsByName = @{}
    foreach ($item in (Get-Content -Raw -LiteralPath $inputsPath | ConvertFrom-Json).Items.FilesToBundle) {
        $name = $item.RelativePath
        if ($name -notin $hostFiles -and $name -notin $editorAssemblies -and
            ($name -notmatch '^[^\\/]+\.dll$' -or $name -like 'MorphFaceEditor.*' -or
             $name -in @('ISACTTools.dll','System.IO.Hashing.dll','oo2core_8_win64.dll'))) {
            throw "Unexpected release bundle input: $name"
        }
        $inputsByName.Add($name, $item.FullPath)
    }
    foreach ($name in $hostFiles + $editorAssemblies + $pinnedLibraries) {
        if (!$inputsByName.ContainsKey($name)) { throw "Missing release bundle input: $name" }
    }
    $executable = Join-Path $publish 'MorphFaceEditor.exe'
    foreach ($path in @($executable) + $inputsByName[$editorAssemblies]) {
        $metadata = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
        if ($metadata.FileVersion -ne $version -or $metadata.ProductVersion -ne "$version+$commit") {
            throw "Incorrect version/source metadata in $path."
        }
    }
    # This assembly ships reference metadata. Check inside it before archiving:
    # an embedded private fixture has no loose file for the extension check to see.
    $allowedResources = @('MorphFaceEditor.CrossGameAssetReconciliation.json',
        'MorphFaceEditor.MaterialDependencyOracle.json', 'MorphFaceEditor.StockMaterialMetadata.json')
    $library = $inputsByName['MorphFaceEditor.LegendaryExplorer.dll']
    $resources = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($library)).GetManifestResourceNames()
    $unexpectedResources = @($resources | Where-Object { $_ -cnotin $allowedResources })
    if ($unexpectedResources.Count) { throw "Unexpected LegendaryExplorer resource: $($unexpectedResources -join ', ')" }
    foreach ($name in $pinnedLibraries) {
        if ((Get-FileHash -LiteralPath $inputsByName[$name]).Hash -ne
            (Get-FileHash -LiteralPath (Join-Path $repo "lib/LegendaryExplorerCore/$name")).Hash) {
            throw "Published $name does not match the pinned dependency."
        }
    }
    & "$PSScriptRoot/Assert-NativeRelease.ps1" $executable
    $runtime = Get-Content -Raw -LiteralPath $inputsByName['MorphFaceEditor.runtimeconfig.json'] | ConvertFrom-Json
    $desktop = $runtime.runtimeOptions.frameworks | Where-Object name -eq 'Microsoft.WindowsDesktop.App'
    if ($desktop.version -notlike '10.*') { throw 'Missing .NET 10 Desktop Runtime requirement.' }
    $archiveName = "MorphFaceEditor-v$tag-win-x64.zip"
    $archivePath = Join-Path $release $archiveName
    & "$PSScriptRoot/New-ReleaseArchive.ps1" -PublishDirectory $publish -ArchivePath $archivePath
    $hash = (Get-FileHash -LiteralPath $archivePath).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $release 'SHA256SUMS.txt'), "$hash  $archiveName`n")
    $notes = (git log -1 --format=%B) -join "`n"
    [IO.File]::WriteAllText((Join-Path $release 'release-notes.md'), $notes.TrimEnd() + "`n")
    [ordered]@{
        version=$version; tag=$tag; channel=$Channel; commit=$commit; dirty=$dirty
        archive=$archiveName; archiveSha256=$hash; fileCount=1
        requiredRuntime='.NET 10 Desktop Runtime (x64)'; selfContained=$false
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $release 'release-manifest.json') -Encoding utf8NoBOM
    Write-Host "Verified release package: $archivePath"
    if ($env:GITHUB_OUTPUT) {
        "directory=$release`narchive=$archivePath`nversion=$version`ntag=$tag" | Add-Content -LiteralPath $env:GITHUB_OUTPUT
        $delimiter = [guid]::NewGuid().ToString('N')
        "notes<<$delimiter`n$($notes.TrimEnd())`n$delimiter" | Add-Content -LiteralPath $env:GITHUB_OUTPUT
    }
} finally { Pop-Location }
