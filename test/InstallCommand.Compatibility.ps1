# Run from PowerShell 7; tests a pasted command in Windows PowerShell without changing execution policy.
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../Release/ReleaseTools.psm1') -Force
$command = New-FliquoraInstallCommand -Repository 'ExampleOwner/Fliquora' -Version '1.2.3' -Sha256 ('a' * 64)
$testCode = @'
$ErrorActionPreference = 'Stop'
$qaTemp = Join-Path ([IO.Path]::GetTempPath()) ('Fliquora-command-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $qaTemp | Out-Null
$previousTemp = $env:TEMP
$script:launched = $false
function Invoke-WebRequest { [CmdletBinding()]param([string]$Uri,[string]$OutFile,[switch]$UseBasicParsing); [IO.File]::WriteAllText($OutFile,'changed test content') }
function Start-Process { [CmdletBinding()]param([string]$FilePath,[string]$ArgumentList,[string]$WindowStyle,[switch]$Wait,[switch]$PassThru); $script:launched = $true; throw 'Unexpected launch.' }
try {
 $env:TEMP = $qaTemp
 $blocked = $false
 try { & ([scriptblock]::Create('__COMMAND__')) } catch { if ($_.Exception.Message -like 'Installer checksum mismatch*') { $blocked = $true } else { throw } }
 if (!$blocked -or $script:launched) { throw 'Expected checksum rejection did not occur.' }
 Write-Output 'Windows PowerShell compatibility: PASS'
} finally {
 $env:TEMP = $previousTemp
 Get-ChildItem -LiteralPath $qaTemp -File -Recurse | Remove-Item -Force
 Get-ChildItem -LiteralPath $qaTemp -Directory | Remove-Item -Force
 Remove-Item -LiteralPath $qaTemp -Force
}
'@
$testCode = $testCode.Replace('__COMMAND__', $command.Replace("'", "''"))
$info = [Diagnostics.ProcessStartInfo]::new('powershell.exe')
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$info.RedirectStandardOutput = $true
$info.RedirectStandardError = $true
foreach ($argument in @('-NoLogo','-NoProfile','-NonInteractive','-Command',$testCode)) { $info.ArgumentList.Add($argument) }
$process = [Diagnostics.Process]::Start($info)
try {
    if (!$process.WaitForExit(20000)) { $process.Kill(); throw 'Compatibility test timed out.' }
    $result = $process.StandardOutput.ReadToEnd()
    $errors = $process.StandardError.ReadToEnd()
    if ($process.ExitCode -ne 0 -or $result -notlike '*compatibility: PASS*') { throw "Pasted command compatibility failed: $errors" }
    Write-Host $result.Trim()
} finally { $process.Dispose() }
