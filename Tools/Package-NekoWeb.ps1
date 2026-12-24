#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$InputDirectory = (Join-Path $PSScriptRoot '..\Builds\ShotgunNekoWeb\dist'),
    [string]$OutputFile = (Join-Path $PSScriptRoot '..\Builds\ShotgunNekoWeb\Shotgun-Neko-WebGL.zip')
)
$ErrorActionPreference = 'Stop'
$inputPath = (Resolve-Path -LiteralPath $InputDirectory).Path
$outputPath = [IO.Path]::GetFullPath($OutputFile)
$bundle = [IO.Path]::GetDirectoryName($outputPath)
if ($outputPath.StartsWith(($inputPath + [IO.Path]::DirectorySeparatorChar), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Place the zip outside the WebGL directory.'
}
if ([IO.Path]::GetExtension($outputPath) -ne '.zip') {throw 'Output must be a zip archive.'}
$manifestPath = $outputPath + '.json'
if ((Test-Path -LiteralPath $outputPath) -or (Test-Path -LiteralPath $manifestPath)) {
    throw "Choose a fresh archive name. A local package already exists at $outputPath"
}

$report = & node (Join-Path $PSScriptRoot 'Check-NekoWeb.cjs') $inputPath
if ($LASTEXITCODE -ne 0) {throw 'Preflight failed. No archive created.'}
$expected = ($report -join [Environment]::NewLine) | ConvertFrom-Json
[IO.Directory]::CreateDirectory($bundle) | Out-Null
$tempPath = Join-Path $bundle ([guid]::NewGuid().ToString('N') + '.partial')
try {
    [IO.Compression.ZipFile]::CreateFromDirectory($inputPath,$tempPath,[IO.Compression.CompressionLevel]::Optimal,$false)
    $test = [IO.Compression.ZipFile]::OpenRead($tempPath)
    try {
        if ($test.Entries.Count -ne $expected.files.Count) {throw 'Unexpected file or directory inside package.'}
        foreach ($file in $expected.files) {
            $entry = $test.GetEntry($file.file)
            if (-not $entry -or $entry.Length -ne $file.bytes) {throw "Invalid path or size for $($file.file)"}
            $stream = $entry.Open()
            try {
                $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant()
                if ($hash -ne $file.sha256) {throw "Archive contents differ for $($file.file)"}
            } finally {$stream.Dispose()}
        }
    } finally {$test.Dispose()}
    [IO.File]::Move($tempPath,$outputPath)
} finally {
    if ([IO.File]::Exists($tempPath)) {Remove-Item -LiteralPath $tempPath}
}
$summary = [ordered]@{
    archive=[IO.Path]::GetFileName($outputPath)
    archiveBytes=(Get-Item -LiteralPath $outputPath).Length
    sha256=(Get-FileHash -Algorithm SHA256 -LiteralPath $outputPath).Hash.ToLowerInvariant()
    requiredBytes=$expected.requiredBytes
    scoreBytes=$expected.scoreBytes
    artBytes=$expected.artBytes
    lessonBytes=$expected.lessonBytes
    totalBytes=$expected.totalBytes
    files=$expected.files
}
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding utf8
[pscustomobject]$summary | Select-Object archive,archiveBytes,requiredBytes,scoreBytes,artBytes,lessonBytes,totalBytes,sha256
