#Requires -RunAsAdministrator
# Builds HWOverlay and installs it to Program Files. Run again to update.
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\HWOverlay.App'
$target = Join-Path $env:ProgramFiles 'HWOverlay'

Get-Process HWOverlay, HWOverlay.Settings -ErrorAction SilentlyContinue | Stop-Process -Force -Confirm:$false
dotnet publish $project -c Release -o $target
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$env:ProgramData\Microsoft\Windows\Start Menu\Programs\HWOverlay.lnk")
$shortcut.TargetPath = Join-Path $target 'HWOverlay.exe'
$shortcut.Save()

Start-Process (Join-Path $target 'HWOverlay.exe')
Write-Host "Installed to $target and started."
