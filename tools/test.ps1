<#
.SYNOPSIS
  Runs the MDSHO tests in several processes at once: the whole suite, or only some areas while you work.

.DESCRIPTION
  Builds once (unless -NoBuild), then splits the test classes into batches and runs -Jobs test processes at a time.
  Each process has its own WPF application and its own static state (the Paths overrides, the dialogs), so tests stay
  one at a time inside a process, as AssemblyInfo.cs asks. Each process also puts its windows on a hidden desktop of its
  own (tests/MDSHO.Tests/TestDesktop.cs), so the processes don't take the keyboard focus, the active window or the mouse
  from each other or from you. Tests marked [Trait("Category", "Desktop")] need the real desktop: they run in one more
  process at the same time as the batches.
  The batches are balanced by how long each class took last time (kept in %TEMP%\MDSHO.TestRuns\class-seconds.csv).
  Results (a .trx and a .txt per batch) go to %TEMP%\MDSHO.TestRuns\<time>; the last 10 runs are kept.
  See docs/building.md, "Run the tests".

.EXAMPLE
  .\tools\test.ps1                          # build, then run every test
.EXAMPLE
  .\tools\test.ps1 -Area Sync,Note          # only the classes whose names start with Sync or Note
.EXAMPLE
  .\tools\test.ps1 -NoBuild -Filter "FullyQualifiedName~Backup"   # any dotnet test filter, on top of -Area
.EXAMPLE
  .\tools\test.ps1 -Jobs 2                  # two batch processes at a time (default: half the processors, at most 4)
#>
[CmdletBinding()]
param(
  [string[]] $Area,
  [string] $Filter,
  [ValidateRange(1, 32)] [int] $Jobs = [Math]::Max(1, [Math]::Min(4, [int]([Environment]::ProcessorCount / 2))),
  [ValidateSet('Release', 'Debug')] [string] $Configuration = 'Release',
  [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $repo "tests\MDSHO.Tests\bin\$Configuration\net10.0-windows10.0.19041.0\MDSHO.Tests.dll"
$runs = Join-Path ([IO.Path]::GetTempPath()) 'MDSHO.TestRuns'
$timesFile = Join-Path $runs 'class-seconds.csv'
$watch = [Diagnostics.Stopwatch]::StartNew()

if (-not $NoBuild) {
  & dotnet build (Join-Path $repo 'MDSHO.Cli.slnf') -c $Configuration --nologo -v q
  if ($LASTEXITCODE -ne 0) { throw "The build failed." }
}
if (-not (Test-Path $dll)) { throw "No test build at $dll; run without -NoBuild." }

# The test classes, from the tests' names (MDSHO.Tests.Class.Method(arguments)).
$names = & dotnet test $dll --list-tests --nologo | Where-Object { $_ -match '^\s{4}MDSHO\.Tests\.' }
if ($LASTEXITCODE -ne 0) { throw "Listing the tests failed." }
$classes = @($names | ForEach-Object { ($_.Trim() -replace '\(.*$', '') -replace '\.[^.]+$', '' } | Sort-Object -Unique)
if ($Area) {
  $classes = @($classes | Where-Object { $name = $_.Substring('MDSHO.Tests.'.Length); $Area | Where-Object { $name.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) } })
}
if ($classes.Count -eq 0) { throw "No test class matches -Area $($Area -join ', ')." }

function Join-Filter([string[]] $parts) { ($parts | Where-Object { $_ } | ForEach-Object { "($_)" }) -join '&' }
function Class-Filter([string[]] $list) { ($list | ForEach-Object { "FullyQualifiedName~$_." }) -join '|' }

# How long each class took last time (seconds; a class not seen yet counts as 2).
$seconds = @{}
if (Test-Path $timesFile) {
  Import-Csv $timesFile | ForEach-Object { $seconds[$_.Class] = [double] $_.Seconds }
}
function Weight([string] $class) { if ($seconds.ContainsKey($class)) { $seconds[$class] } else { 2.0 } }

# Two batches per process, filled slowest class first into the lightest batch; the heaviest batches start first, and a
# process that finishes early takes the next batch.
$count = [Math]::Min($classes.Count, $Jobs * 2)
$batches = @(for ($i = 0; $i -lt $count; $i++) { @{ Name = 'batch{0:00}' -f ($i + 1); Classes = New-Object System.Collections.ArrayList; Weight = 0.0 } })
foreach ($class in ($classes | Sort-Object { -(Weight $_) }, { $_ })) {
  $lightest = $batches | Sort-Object { $_.Weight } | Select-Object -First 1
  [void] $lightest.Classes.Add($class)
  $lightest.Weight += Weight $class
}
# A batch without classes would run every test.
$batches = @($batches | Where-Object { $_.Classes.Count -gt 0 } | Sort-Object { -$_.Weight })
foreach ($batch in $batches) { $batch.Filter = Join-Filter @((Class-Filter $batch.Classes), 'Category!=Desktop', $Filter) }
$desktop = @{ Name = 'desktop'; Filter = Join-Filter @($(if ($Area) { Class-Filter $classes }), 'Category=Desktop', $Filter) }

$out = Join-Path $runs (Get-Date -Format 'yyyyMMdd-HHmmss')
New-Item -ItemType Directory -Force $out | Out-Null
Get-ChildItem $runs -Directory | Sort-Object Name -Descending | Select-Object -Skip 10 | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

function Start-Batch($batch) {
  $txt = Join-Path $out "$($batch.Name).txt"
  # The batches put their windows on a desktop of their own (see TestDesktop.cs); the desktop tests use the real one.
  $env:MDSHO_TESTS_OWN_DESKTOP = $(if ($batch.Name -eq 'desktop') { '0' } else { '1' })
  # Software rendering shows windows faster (see TestServicesSetup in FakeAppServices.cs).
  $env:MDSHO_TESTS_SOFTWARE_RENDERING = '1'
  $arguments = "test `"$dll`" --nologo --filter `"$($batch.Filter)`" --logger `"trx;LogFileName=$($batch.Name).trx`" --results-directory `"$out`""
  $batch.Process = Start-Process dotnet -ArgumentList $arguments -NoNewWindow -PassThru -RedirectStandardOutput $txt -RedirectStandardError "$txt.err"
  $null = $batch.Process.Handle # without this, ExitCode stays empty
  $batch.Output = $txt
  $batch.Trx = Join-Path $out "$($batch.Name).trx"
  $batch.Started = $watch.Elapsed
}

function Wait-Batches($list, [int] $width) {
  $running = New-Object System.Collections.ArrayList
  $queue = New-Object System.Collections.Queue (, $list)
  while ($queue.Count -gt 0 -or $running.Count -gt 0) {
    while ($queue.Count -gt 0 -and $running.Count -lt $width) {
      $batch = $queue.Dequeue()
      Start-Batch $batch
      [void] $running.Add($batch)
    }
    Start-Sleep -Milliseconds 200
    foreach ($batch in @($running)) {
      if ($batch.Process.HasExited) {
        $running.Remove($batch)
        $batch.Seconds = [int] ($watch.Elapsed - $batch.Started).TotalSeconds
        $summary = Select-String -Path $batch.Output -Pattern '^(Passed|Failed)!.*$' | Select-Object -Last 1
        $batch.Summary = if ($summary) { $summary.Line } elseif ((Select-String -Path $batch.Output -Pattern 'No test matches' -Quiet)) { 'No tests.' } else { 'Did not finish.' }
        # A crashed test process still prints "Passed!" for the tests before the crash; only its exit code tells.
        if ($batch.Process.ExitCode -ne 0 -and $batch.Summary -notmatch '^Failed!') { $batch.Summary = "Crashed. $($batch.Summary)" }
        Write-Host ("{0,-8} {1,4} s  {2}" -f $batch.Name, $batch.Seconds, $batch.Summary)
      }
    }
  }
}

Write-Host "$($classes.Count) test classes in $($batches.Count) batches, $Jobs at a time, and the desktop tests. Results: $out"
$all = @($desktop) + $batches
Wait-Batches $all ($Jobs + 1)

# Each class's time for the next run's batches (the desktop classes take no time in a batch).
foreach ($batch in $all) {
  if (-not (Test-Path $batch.Trx)) { continue }
  [xml] $trx = Get-Content -LiteralPath $batch.Trx -Raw
  $classOf = @{}
  foreach ($test in $trx.TestRun.TestDefinitions.UnitTest) { $classOf[$test.id] = $test.TestMethod.className }
  $sums = @{}
  foreach ($result in $trx.TestRun.Results.UnitTestResult) {
    $class = $classOf[$result.testId]
    $sums[$class] = $sums[$class] + $(if ($batch.Name -eq 'desktop') { 0 } else { [TimeSpan]::Parse($result.duration).TotalSeconds })
  }
  foreach ($class in $sums.Keys) { $seconds[$class] = [Math]::Round($sums[$class], 2) }
}
$seconds.GetEnumerator() | Sort-Object Name | ForEach-Object { [pscustomobject] @{ Class = $_.Name; Seconds = $_.Value } } |
  Export-Csv -NoTypeInformation -Path $timesFile

$failed = $all | ForEach-Object { Select-String -Path $_.Output -Pattern '^\s+Failed (MDSHO\.Tests\.\S+)' } | ForEach-Object { $_.Matches[0].Groups[1].Value }
$bad = $all | Where-Object { $_.Summary -notmatch '^Passed!' -and $_.Summary -ne 'No tests.' }
$total = 0
$all | ForEach-Object { if ($_.Summary -match 'Total:\s+(\d+)') { $total += [int] $Matches[1] } }
Write-Host ""
if ($bad) {
  Write-Host "FAILED: $(@($failed).Count) failed of $total tests, in $([int] $watch.Elapsed.TotalSeconds) s." -ForegroundColor Red
  $failed | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
  $bad | Where-Object { $_.Summary -notmatch '^Failed!' } | ForEach-Object { Write-Host "  $($_.Name): $($_.Summary) See $($_.Output)" -ForegroundColor Red }
  # On GitHub the result files are gone after the run, so the log gets them.
  if ($env:GITHUB_ACTIONS) { $bad | ForEach-Object { Write-Host "--- $($_.Name)"; Get-Content $_.Output, "$($_.Output).err" | Write-Host } }
  exit 1
}
Write-Host "Passed: $total tests in $([int] $watch.Elapsed.TotalSeconds) s." -ForegroundColor Green
