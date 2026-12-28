# Builds Race Flag RGB and copies it into SimHub.
# SimHub must be closed first (it locks its plugin files). Asks for admin rights to write to Program Files.
param(
    [string]$SimHubPath = 'C:\Program Files (x86)\SimHub',
    [switch]$NoBuild,
    [switch]$StartSimHub
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dll = Join-Path $root 'src\RaceFlagRGB\bin\Release\RaceFlagRGB.dll'

if (-not $NoBuild) {
    # Passed as an environment variable: paths like "Program Files (x86)" break as a -p: argument.
    $env:SIMHUB_INSTALL_PATH = $SimHubPath
    dotnet build (Join-Path $root 'src\RaceFlagRGB\RaceFlagRGB.csproj') -c Release -nologo
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
}
if (-not (Test-Path $dll)) { throw "Build output not found: $dll" }
if (-not (Test-Path (Join-Path $SimHubPath 'SimHubWPF.exe'))) { throw "SimHub not found in $SimHubPath" }
if (Get-Process SimHubWPF -ErrorAction SilentlyContinue) { throw 'Close SimHub first (right-click its tray icon, Exit), then run this again.' }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$copy = "Copy-Item -LiteralPath '$dll' -Destination '$SimHubPath' -Force"
if ($isAdmin) { Invoke-Expression $copy }
else {
    $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -Command $copy"
    if ($p.ExitCode -ne 0) { throw 'Copy into SimHub failed.' }
}
Write-Output "Installed: $(Join-Path $SimHubPath 'RaceFlagRGB.dll')"

if ($StartSimHub) { Start-Process (Join-Path $SimHubPath 'SimHubWPF.exe') }
