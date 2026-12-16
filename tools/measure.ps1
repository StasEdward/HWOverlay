# Measures CPU and memory of a running HWOverlay. Uses performance counters, so no administrator rights are needed.
param(
    [double]$Minutes = 30,
    [string]$Process = 'HWOverlay',
    [string]$Csv = "$PSScriptRoot\..\artifacts\measure.csv"
)
$ErrorActionPreference = 'Stop'

function Read-Sample {
    $p = Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "Name='$Process'"
    if (-not $p) { return $null }
    [pscustomobject]@{
        Time = Get-Date
        Cpu = [double]$p.PercentProcessorTime
        Stamp = [double]$p.Timestamp_Sys100NS
        WorkingSetMB = [math]::Round($p.WorkingSet / 1MB, 1)
        PrivateMB = [math]::Round($p.PrivateBytes / 1MB, 1)
    }
}

New-Item -ItemType Directory -Force (Split-Path $Csv) | Out-Null
$first = $last = Read-Sample
if (-not $first) { throw "$Process is not running." }
$samples = @()
while (($last.Time - $first.Time).TotalMinutes -lt $Minutes) {
    Start-Sleep 10
    $now = Read-Sample
    if (-not $now) { Write-Host "$Process was closed, reporting what was measured."; break }
    $samples += [pscustomobject]@{
        Time = $now.Time.ToString('s')
        CpuPercent = [math]::Round(($now.Cpu - $last.Cpu) / ($now.Stamp - $last.Stamp) / [Environment]::ProcessorCount * 100, 3)
        WorkingSetMB = $now.WorkingSetMB
        PrivateMB = $now.PrivateMB
    }
    $last = $now
}
if (-not $samples) { throw 'Too short to measure.' }
$samples | Export-Csv $Csv -NoTypeInformation -Encoding UTF8
$average = ($last.Cpu - $first.Cpu) / ($last.Stamp - $first.Stamp) / [Environment]::ProcessorCount * 100
'{4:F0} min: CPU {0:F3}% of all cores, working set max {1} MB, last {2} MB, private last {3} MB' -f $average,
    ($samples.WorkingSetMB | Measure-Object -Maximum).Maximum, $last.WorkingSetMB, $last.PrivateMB, ($last.Time - $first.Time).TotalMinutes
