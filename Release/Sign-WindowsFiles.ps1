# Opt-in signing hook. Requires the publisher's own valid CurrentUser certificate.
param(
    [Parameter(Mandatory)][string]$CertificateThumbprint,
    [Parameter(Mandatory)][string]$Path,
    [switch]$Recurse,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [string]$SignToolPath
)
$ErrorActionPreference = 'Stop'
$thumbprint = $CertificateThumbprint.Replace(' ', '')
if ($thumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Expected the SHA-1 thumbprint of your code-signing certificate, not its private key.' }
$certificate = Get-Item -LiteralPath "Cert:/CurrentUser/My/$thumbprint" -ErrorAction Stop
if (!$certificate.HasPrivateKey -or $certificate.NotAfter -le [DateTime]::Now -or $certificate.NotBefore -gt [DateTime]::Now) { throw 'The code-signing certificate is not currently usable.' }
if (@($certificate.EnhancedKeyUsageList | Where-Object { $_.ObjectId.Value -eq '1.3.6.1.5.5.7.3.3' }).Count -eq 0) { throw 'Certificate does not explicitly permit code signing.' }
$timestamp = [Uri]$TimestampUrl
if ($timestamp.Scheme -notin @('http','https')) { throw 'Use an HTTP(S) RFC 3161 timestamp server.' }
if (!$SignToolPath) {
    $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits/10/bin'
    $SignToolPath = Get-ChildItem -LiteralPath $sdk -Directory | Where-Object { $_.Name -match '^10\.0\.\d+\.0$' } |
        Sort-Object { [version]$_.Name } -Descending | ForEach-Object { Join-Path $_.FullName 'x64/signtool.exe' } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (!$SignToolPath -or !(Test-Path -LiteralPath $SignToolPath -PathType Leaf)) { throw 'Install the Windows SDK signing tools or pass -SignToolPath.' }
$item = Get-Item -LiteralPath $Path
if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing to sign through a link.' }
$files = if ($item.PSIsContainer) { Get-ChildItem -LiteralPath $item.FullName -File -Recurse:$Recurse | Where-Object { $_.Extension -in '.exe','.dll' } } else { @($item) }
if (@($files).Count -eq 0) { throw 'No signing targets found.' }
foreach ($file in $files) {
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Refusing to sign a linked file.' }
    # Retain valid upstream runtime/library signatures instead of replacing their publisher identity.
    if ((Get-AuthenticodeSignature -LiteralPath $file.FullName).Status -eq 'Valid') { continue }
    & $SignToolPath sign /sha1 $thumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $file.FullName
    if ($LASTEXITCODE -ne 0) { throw "Signing failed: $($file.Name)" }
    & $SignToolPath verify /pa $file.FullName
    if ($LASTEXITCODE -ne 0) { throw "Publisher trust verification failed: $($file.Name)" }
}
Write-Host 'Signing completed; valid upstream signatures retained.'
