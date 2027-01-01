param(
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$ArchivePath
)
$ErrorActionPreference = 'Stop'

# Fail on sidecars instead of silently dropping a dependency required by the editor.
$contents = @(Get-ChildItem -LiteralPath $PublishDirectory -Force)
if ($contents.Count -ne 1 -or $contents[0].PSIsContainer -or $contents[0].Name -cne 'MorphFaceEditor.exe') {
    throw 'Publish output must contain only MorphFaceEditor.exe.'
}
$exe = $contents[0]
[IO.Compression.ZipFile]::CreateFromDirectory($PublishDirectory, $ArchivePath)
$archive = [IO.Compression.ZipFile]::OpenRead($ArchivePath)
try {
    $entry = $archive.GetEntry($exe.Name)
    if ($archive.Entries.Count -ne 1 -or $null -eq $entry -or $entry.Length -ne $exe.Length) {
        throw 'Release ZIP must contain only MorphFaceEditor.exe at the root.'
    }
    $stream = $entry.Open()
    try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
    finally { $stream.Dispose() }
    if ($hash -ne (Get-FileHash -LiteralPath $exe.FullName).Hash) { throw 'Archived EXE checksum mismatch.' }
} finally { $archive.Dispose() }
