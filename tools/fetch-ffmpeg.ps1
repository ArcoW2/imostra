# Fetches ffmpeg's shared libraries (docs/plans/executed/28-PLAN-ffmpeg.md 3.1) into src\lib\ffmpeg, which git ignores: BtbN's
# LGPL build of the 8.1 branch from a monthly release (kept two years), checked by its SHA-256. The build copies the
# DLLs next to Imostra.exe. Run once after a clone, and again when the pin below changes.
#
#   pwsh tools\fetch-ffmpeg.ps1
#
# When the pinned release is gone, move the pin to a newer monthly build of the same branch (its zip's SHA-256 from
# the release's checksums.sha256) and keep FFmpeg.AutoGen at the version made for that branch.

$ErrorActionPreference = 'Stop'
$tag = 'autobuild-2026-11-30-12-45'
$name = 'ffmpeg-n8.1.3-1018-g945159fc5b-win64-lgpl-shared-8.1'
$sha256 = 'EE25BBE9F737686B2184FF119CADA3F3DB3371E73D9A5839C63FEAEE84537D4E'
$url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/$tag/$name.zip"
$dlls = 'avcodec-62.dll', 'avfilter-11.dll', 'avformat-62.dll', 'avutil-60.dll', 'swresample-6.dll', 'swscale-9.dll'

$target = Join-Path $PSScriptRoot '..\src\lib\ffmpeg'
New-Item -ItemType Directory -Force $target | Out-Null
$have = Join-Path $target 'SOURCE.txt'
if ((Test-Path $have) -and ((Get-Content $have -Raw) -match [regex]::Escape($name)) -and
    -not ($dlls | Where-Object { -not (Test-Path (Join-Path $target $_)) })) {
    Write-Host "ffmpeg $name is already in $target"
    return
}

$zip = Join-Path ([IO.Path]::GetTempPath()) "$name.zip"
Write-Host "Downloading $url"
Invoke-WebRequest $url -OutFile $zip
$got = (Get-FileHash $zip -Algorithm SHA256).Hash
if ($got -ne $sha256) { Remove-Item $zip; throw "SHA-256 of $name.zip is $got, expected $sha256" }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($entry in $archive.Entries) {
        $file = Split-Path $entry.FullName -Leaf
        if (($entry.FullName -like "$name/bin/*" -and $dlls -contains $file) -or $entry.FullName -eq "$name/LICENSE.txt") {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $target $file), $true)
        }
    }
}
finally { $archive.Dispose() }
Remove-Item $zip

@"
ffmpeg $name (LGPL version 3, see LICENSE.txt), the shared libraries of BtbN's build:
$url
Its source: https://github.com/FFmpeg/FFmpeg (the commit in the name after 'g'), built by
https://github.com/BtbN/FFmpeg-Builds (the scripts of the release $tag).
"@ | Set-Content $have -Encoding ascii
Write-Host "ffmpeg $name unpacked to $target"
