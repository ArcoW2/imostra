# Fetches the SoundFont GeneralUser GS (docs/plans/executed/29-PLAN-midi.md 3.4) into src\lib\soundfonts, which git ignores:
# version 2.0.3 from its repository (S. Christian Collins, https://github.com/mrbumpy409/GeneralUser-GS) at a pinned
# commit, checked by its SHA-256, with its license. The build copies it to soundfonts\ next to Imostra.exe, where
# MIDI files are played with it. Run once after a clone, and again when the pin below changes.
#
#   pwsh tools\fetch-soundfont.ps1
#
# Its author asks that his download files on his web site are not linked to directly; this takes the file from the
# repository, as a copy of our own.

$ErrorActionPreference = 'Stop'
$commit = '97049183643d5fc5a9322a69c5b09efb667c6c3a'
$files = @(
    @{ From = 'GeneralUser-GS.sf2'; To = 'GeneralUser-GS.sf2'; Sha256 = '9575028C7A1F589F5770FCCC8CFF2734566AF40CD26ED836944E9A5152688CFE' },
    @{ From = 'documentation/LICENSE.txt'; To = 'LICENSE.txt'; Sha256 = '7B32EFEFDF95CE38A043799F0659853DDC00FBAA14D8C50F0ACA16B9B8B405BE' }
)

$target = Join-Path $PSScriptRoot '..\src\lib\soundfonts'
New-Item -ItemType Directory -Force $target | Out-Null
foreach ($f in $files) {
    $path = Join-Path $target $f.To
    if ((Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash -eq $f.Sha256) { Write-Host "$($f.To) is already in $target"; continue }
    $url = "https://raw.githubusercontent.com/mrbumpy409/GeneralUser-GS/$commit/$($f.From)"
    Write-Host "Downloading $url"
    Invoke-WebRequest $url -OutFile "$path.part"
    $got = (Get-FileHash "$path.part" -Algorithm SHA256).Hash
    if ($got -ne $f.Sha256) { Remove-Item "$path.part"; throw "SHA-256 of $($f.From) is $got, expected $($f.Sha256)" }
    Move-Item "$path.part" $path -Force
}

@"
GeneralUser GS v2.0.3, a General MIDI SoundFont by S. Christian Collins (see LICENSE.txt):
https://github.com/mrbumpy409/GeneralUser-GS at commit $commit
Its page: https://schristiancollins.com/generaluser.php
"@ | Set-Content (Join-Path $target 'SOURCE.txt') -Encoding ascii
Write-Host "GeneralUser GS is in $target"
