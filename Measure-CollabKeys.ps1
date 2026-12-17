# On-demand idle measurement only. Run with CollabKeys running and no dialogs or key presses.
[CmdletBinding()]
param([ValidateRange(5,600)][int]$Seconds = 30)
$ErrorActionPreference = 'Stop'
$p = @(Get-Process -Name 'CollabKeys' -ErrorAction SilentlyContinue)
if ($p.Count -ne 1) { throw 'Start exactly one CollabKeys instance before measuring.' }
$p = $p[0]
$p.Refresh()
$cpuStart = $p.TotalProcessorTime.TotalSeconds
$clock = [System.Diagnostics.Stopwatch]::StartNew()
Write-Host "Measuring CollabKeys idle for $Seconds seconds. Leave its keys and dialogs untouched."
Start-Sleep -Seconds $Seconds
$p.Refresh()
if ($p.HasExited) { throw 'CollabKeys exited during measurement.' }
$clock.Stop()
$delta = $p.TotalProcessorTime.TotalSeconds - $cpuStart
[pscustomobject]@{
    ProcessId = $p.Id
    SampleSeconds = [math]::Round($clock.Elapsed.TotalSeconds,2)
    CpuTimeAddedSeconds = [math]::Round($delta,4)
    AverageCpuPercentAllLogicalProcessors = [math]::Round(100 * $delta / $clock.Elapsed.TotalSeconds / [Environment]::ProcessorCount,4)
    WorkingSetMiB = [math]::Round($p.WorkingSet64 / 1MB,2)
    PrivateBytesMiB = [math]::Round($p.PrivateMemorySize64 / 1MB,2)
    Threads = $p.Threads.Count
    Handles = $p.HandleCount
} | Format-List
