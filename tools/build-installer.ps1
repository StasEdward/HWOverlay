# Publishes HWOverlay with its own .NET runtime and builds the Inno Setup installer.
#   powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Version 1.2.3
# The installer is written to artifacts\installer.
param(
    [string]$Version = '0.0.0',
    [string]$Output = (Join-Path $PSScriptRoot '..\artifacts\installer')
)
$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must look like 1.2.3, got '$Version'." }

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$files = Join-Path $Output 'files'
if (Test-Path $files) { Remove-Item $files -Recurse -Force -Confirm:$false }
New-Item -ItemType Directory -Force $files | Out-Null

# Self-contained: the user needs no .NET. Both programs share one folder and one runtime.
$common = @('-c', 'Release', '-r', 'win-x64', '--self-contained', "-p:Version=$Version", '-o', $files)
dotnet publish (Join-Path $root 'src\HWOverlay.App') @common -p:CopySettingsWindow=false
if ($LASTEXITCODE -ne 0) { throw 'Publishing the overlay failed.' }
dotnet publish (Join-Path $root 'src\HWOverlay.Settings') @common
if ($LASTEXITCODE -ne 0) { throw 'Publishing the settings window failed.' }
Get-ChildItem $files -Filter *.pdb | Remove-Item -Confirm:$false

$iscc = @(
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source,
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is not installed: winget install --id JRSoftware.InnoSetup -e' }

& $iscc "/DAppVersion=$Version" "/DFiles=$files" "/O$Output" (Join-Path $root 'installer\HWOverlay.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }

$setup = Join-Path $Output "HWOverlay-Setup-$Version.exe"
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
# One line with a Unix line ending, so that "sha256sum -c" on any system can check it.
[IO.File]::WriteAllText("$setup.sha256", "$hash  HWOverlay-Setup-$Version.exe`n", [Text.Encoding]::ASCII)
'{0}  {1:N1} MB  SHA-256 {2}' -f $setup, ((Get-Item $setup).Length / 1MB), $hash
