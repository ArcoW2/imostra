# Lists the frame's files (src/Frame/FROM-FOLDEX.txt) whose Foldex source changed since the commit they were copied at,
# so a fix in Foldex can be carried over by hand (plan 01 3.4).
#   tools/frame-diff.ps1               the changed files
#   tools/frame-diff.ps1 -Diff         with their diffs
param([string]$Foldex = (Join-Path $PSScriptRoot '..\..\foldex'), [switch]$Diff)

$manifest = Join-Path $PSScriptRoot '..\src\Frame\FROM-FOLDEX.txt'
$lines = Get-Content $manifest
if ($lines[0] -notmatch 'at commit (\w+)') { throw "No commit on the first line of $manifest" }
$commit = $Matches[1]
$changed = 0
foreach ($line in $lines | Where-Object { $_ -match ' <- ' }) {
    $mine, $theirs = $line -split ' <- '
    git -C $Foldex diff --quiet $commit HEAD -- $theirs
    if ($LASTEXITCODE -ne 0) {
        $changed++
        "$theirs  ->  $mine"
        if ($Diff) { git -C $Foldex diff $commit HEAD -- $theirs }
    }
}
"$changed changed in Foldex since $commit"
