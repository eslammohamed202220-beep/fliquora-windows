# Intended for the disposable Windows CI runner. This installs into the current user account.
param([switch]$ForceLocal)
$ErrorActionPreference = 'Stop'
if (!$env:CI -and !$ForceLocal) { throw 'This smoke test installs the application. Use a disposable Windows runner, or explicitly pass -ForceLocal.' }
$smokeRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$setupPackage = Get-ChildItem -LiteralPath (Join-Path $smokeRoot 'dist/releases') -Filter '*-win-x64-Setup.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$setupPackage) { throw 'Build the release first.' }
$installedExe = Join-Path $env:LOCALAPPDATA 'Programs/Fliquora/Fliquora.exe'
$setupArguments = '--install-silent --accept-license'
if (!$ForceLocal) { $setupArguments += ' --no-desktop' }
function Invoke-SetupSmoke {
    $setupProcess = Start-Process -FilePath $setupPackage.FullName -ArgumentList $setupArguments -WindowStyle Hidden -PassThru
    if (!$setupProcess.WaitForExit(60000)) { throw 'Setup did not finish within 60 seconds.' }
    if ($setupProcess.ExitCode -ne 0) { throw 'Setup failed; inspect %LOCALAPPDATA%/Fliquora/setup-error.txt on the runner.' }
    $publishedHash = (Get-FileHash -LiteralPath (Join-Path $smokeRoot 'dist/Fliquora/Fliquora.dll')).Hash
    $installedHash = (Get-FileHash -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs/Fliquora/Fliquora.dll')).Hash
    if ($publishedHash -ne $installedHash) { throw 'The installed assembly does not match the release.' }
}
Invoke-SetupSmoke
$trayProcess = Start-Process -FilePath $installedExe -ArgumentList '--background' -WindowStyle Hidden -PassThru
if (!$trayProcess.WaitForInputIdle(10000)) { throw 'The tray application did not initialize.' }
Invoke-SetupSmoke
if (!$trayProcess.WaitForExit(5000)) { throw 'Upgrade did not shut down the idle tray process.' }
$guideProcess = Start-Process -FilePath $installedExe -ArgumentList '--background --guide' -WindowStyle Hidden -PassThru
if (!$guideProcess.WaitForInputIdle(10000)) { throw 'The application did not initialize for the guide-upgrade test.' }
$guideDeadline = [DateTime]::UtcNow.AddSeconds(10)
do {
    $guideProcess.Refresh()
    if ($guideProcess.MainWindowTitle -eq 'Welcome to Fliquora') { break }
    Start-Sleep -Milliseconds 100
} while ([DateTime]::UtcNow -lt $guideDeadline -and !$guideProcess.HasExited)
if ($guideProcess.MainWindowTitle -ne 'Welcome to Fliquora') { throw 'The guide was not open; the update regression was not exercised.' }
Invoke-SetupSmoke
if (!$guideProcess.WaitForExit(5000)) { throw 'Upgrade did not close the idle application with its read-only guide open.' }
$registration = Get-ItemProperty -LiteralPath 'HKCU:/Software/Microsoft/Windows/CurrentVersion/Uninstall/Fliquora'
if (!$registration.UninstallString) { throw 'Windows uninstall registration is missing.' }
Write-Host 'Installed package, idle upgrade, upgrade with guide open and uninstall registration verified.'
