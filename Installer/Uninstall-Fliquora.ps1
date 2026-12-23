# Compatibility entry point: original files and preferences are preserved.
$uninstaller = Join-Path $env:LOCALAPPDATA 'Programs\Fliquora\Fliquora.Uninstall.exe'
if (!(Test-Path -LiteralPath $uninstaller)) { throw 'Fliquora is not installed. Use Windows Installed apps for an older Fliquora installation.' }
Start-Process -FilePath $uninstaller -ArgumentList '--uninstall' -Wait
