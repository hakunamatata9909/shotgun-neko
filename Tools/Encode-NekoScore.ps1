#requires -Version 7.0
[CmdletBinding()]
param([string]$Ffmpeg = 'ffmpeg')
$ErrorActionPreference='Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$target = Join-Path $root 'Assets\StreamingAssets\Score'
[IO.Directory]::CreateDirectory($target) | Out-Null
$files = [ordered]@{
    'Lantern Sprint'='lantern'
    'Canal Cats'='canal'
    'Shutter Chase'='press'
    'Dinner Bell'='dinner'
    'One More Paw'='retry'
}
foreach ($item in $files.GetEnumerator()) {
    $inputFile=Join-Path $root ("Assets\NightRun\Score\" + $item.Key + '.wav')
    $outputFile=Join-Path $target ($item.Value + '.mp3')
    if (-not (Test-Path -LiteralPath $inputFile -PathType Leaf)) {throw "Missing $inputFile"}
    & $Ffmpeg -hide_banner -loglevel error -nostdin -y -i $inputFile -vn -map_metadata -1 -ar 32000 -ac 2 -c:a libmp3lame -b:a 112k -write_xing 1 $outputFile
    if ($LASTEXITCODE -ne 0) {throw "Failed to encode $($item.Key)"}
    Get-Item -LiteralPath $outputFile | Select-Object Name,Length
}
