# Compatibility entry point; the native installer owns upgrades and uninstall manifests.
param()
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$package = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'dist/releases') -Filter 'Fliquora-*-win-x64-Setup.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$package) {
    & (Join-Path $PSScriptRoot 'Build-Release.ps1')
    $package = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'dist/releases') -Filter 'Fliquora-*-win-x64-Setup.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
}
Start-Process -FilePath $package.FullName -Wait
