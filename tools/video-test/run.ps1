# The video test of docs/plans/21-PLAN-video-streaming.md 3.1: each way of serving (A: WebResourceRequested, B: a
# folder mapped to a host, C: a loopback server) plays the file from a local copy and from the share; per run a log
# with the first frame, the skips and jumps, the frames shown and dropped, the memory. A run that crashes leaves its
# log without a summary line.
param(
  [string[]]$Modes = @('C', 'B', 'A'),
  [Parameter(Mandatory)][string]$Local,     # a large video on a local disk
  [Parameter(Mandatory)][string]$Network,   # the same video on a share
  [Parameter(Mandatory)][string]$Out        # a folder for the build and the logs
)
$bin = Join-Path $Out 'bin'
dotnet build $PSScriptRoot -c Release -o $bin | Select-Object -Last 1
$exe = Join-Path $bin 'vtest.exe'
New-Item -ItemType Directory -Force (Join-Path $Out 'logs') | Out-Null
foreach ($where in 'local', 'network') {
  $file = if ($where -eq 'local') { $Local } else { $Network }
  foreach ($m in $Modes) {
    $log = Join-Path $Out "logs\$m-$where.log"
    $p = Start-Process $exe -ArgumentList $m, "`"$file`"", "`"$log`"" -PassThru
    if (-not $p.WaitForExit(120000)) { $p.Kill(); Add-Content $log 'KILLED after 120 s' }
    "$m $where exit $($p.ExitCode)"
    Get-Content $log | Select-String 'summary|page (plain|css|canvas|seek |playing|error)|KILLED|timeout' | ForEach-Object { "   $_" }
  }
}
