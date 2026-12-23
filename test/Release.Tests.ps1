# Self-contained publishing regression tests; no Pester, network, installs or credentials required.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Import-Module (Join-Path $root 'Release/ReleaseTools.psm1') -Force
$script:passed = 0
function Assert([bool]$condition, [string]$message) { if (!$condition) { throw $message }; $script:passed++ }
function Reject([scriptblock]$action, [string]$message) {
    $rejected = $false
    try { & $action | Out-Null } catch { $rejected = $true }
    Assert $rejected $message
}
$fixture = Join-Path $root ('artifacts/qa/release-tools-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $fixture 'dist/releases') -Force | Out-Null
try {
    foreach ($scriptFile in @(Get-ChildItem -LiteralPath (Join-Path $root 'Release') -File | Where-Object { $_.Extension -in '.ps1','.psm1' })) {
        $tokens = $null; $errors = $null
        [Management.Automation.Language.Parser]::ParseFile($scriptFile.FullName,[ref]$tokens,[ref]$errors) | Out-Null
        Assert ($errors.Count -eq 0) "PowerShell syntax errors in $($scriptFile.Name): $errors"
    }
    '<Project><PropertyGroup><Version>1.2.3</Version></PropertyGroup></Project>' | Set-Content -LiteralPath (Join-Path $fixture 'Fliquora.Desktop.csproj')
    Assert ((Get-FliquoraVersion $fixture) -eq '1.2.3') 'Version extraction failed.'
    Assert-FliquoraRepository 'ExampleOwner/Fliquora'
    foreach ($invalid in @('https://github.com/a/b', 'a/b;whoami', "a/b'", 'a/b c', 'a/..', '../b')) {
        Reject { Assert-FliquoraRepository $invalid } 'Unsafe repository accepted.'
    }
    $checksums = Join-Path $fixture 'dist/releases/SHA256SUMS.txt'
    function Write-ChecksumFixture([string[]]$content) {
        for ($attempt = 0; ; $attempt++) {
            try { Set-Content -LiteralPath $checksums -Value $content -ErrorAction Stop; return }
            catch [IO.IOException] {
                # Windows scanners can briefly retain newly read fixtures. Do not retry other IO failures.
                if (($_.Exception.HResult -band 0xffff) -notin @(32,33) -or $attempt -ge 20) { throw }
                Start-Sleep -Milliseconds 100
            }
        }
    }
    $lines = foreach ($name in @('Fliquora-1.2.3-win-x64-Setup.exe','Fliquora-1.2.3-win-x64.zip','Fliquora-1.2.3-source.zip')) {
        $path = Join-Path $fixture "dist/releases/$name"
        'Synthetic test payload; never executable.' | Set-Content -LiteralPath $path
        "$((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant())  $name"
    }
    Write-ChecksumFixture $lines
    $publicPackages = @(Get-FliquoraPackages $fixture)
    Assert ($publicPackages.Count -eq 2) 'Valid public release files rejected.'
    Assert (@($publicPackages | Where-Object { $_.Name -match 'source' }).Count -eq 0) 'Application source leaked into the public asset list.'
    Reject { Get-FliquoraPublicReleaseFiles $fixture } 'Public uploader accepted a checksum list referencing private source.'
    Write-ChecksumFixture $lines[0..1]
    'QA license' | Set-Content -LiteralPath (Join-Path $fixture 'dist/releases/LICENSE.txt')
    $publicFiles = @(Get-FliquoraPublicReleaseFiles $fixture)
    Assert ($publicFiles.Count -eq 4) 'Public asset allowlist should contain two binaries, license and checksums only.'
    Assert (@($publicFiles | Where-Object { $_ -match 'source' }).Count -eq 0) 'Private source reached the public uploader.'
    Add-Content -LiteralPath (Join-Path $fixture 'dist/releases/Fliquora-1.2.3-win-x64-Setup.exe') -Value 'tampered'
    Reject { Get-FliquoraPackages $fixture } 'Changed installer accepted.'
    Write-ChecksumFixture @($lines[0],$lines[0])
    Reject { Read-FliquoraChecksums $checksums } 'Duplicate checksum accepted.'
    Write-ChecksumFixture @('a' * 64 + '  ../outside.exe')
    Reject { Read-FliquoraChecksums $checksums } 'Traversal filename accepted.'
    $command = New-FliquoraInstallCommand -Repository 'ExampleOwner/Fliquora' -Version '1.2.3' -Sha256 ('a' * 64)
    $tokens = $null; $errors = $null
    [Management.Automation.Language.Parser]::ParseInput($command,[ref]$tokens,[ref]$errors) | Out-Null
    Assert ($errors.Count -eq 0) 'Generated terminal command does not parse.'
    Assert ($command.IndexOf('ComputeHash') -lt $command.IndexOf('Start-Process')) 'Installer executes before checksum validation.'
    Assert ($command.Contains('/releases/download/v1.2.3/')) 'Terminal command is not version pinned.'
    Assert (!$command.Contains('Invoke-Expression')) 'Terminal command executes remote script text.'
    $privateCommand = New-FliquoraInstallCommand -Repository 'ExampleOwner/Fliquora' -Version '1.2.3' -Sha256 ('a' * 64) -PrivateRepository
    $privateTokens = $null; $privateErrors = $null
    [Management.Automation.Language.Parser]::ParseInput($privateCommand,[ref]$privateTokens,[ref]$privateErrors) | Out-Null
    Assert ($privateErrors.Count -eq 0) 'Private installation command does not parse.'
    Assert ($privateCommand.Contains('gh release download v1.2.3 --repo ExampleOwner/Fliquora')) 'Private installation does not use authenticated GitHub CLI.'
    Assert (!$privateCommand.Contains('Invoke-WebRequest')) 'Private installation still advertises an anonymous download.'
    Assert ($privateCommand.IndexOf('ComputeHash') -lt $privateCommand.IndexOf('Start-Process')) 'Private installer executes before checksum validation.'
    Assert ($command.Contains('--accept-license')) 'Silent install command omits explicit license acceptance.'
    Reject { New-FliquoraInstallCommand -Repository 'a/b' -Version "1.2.3';whoami" -Sha256 ('a' * 64) } 'Unsafe version accepted.'
    Reject { New-FliquoraInstallCommand -Repository 'a/b' -Version '1.2.3' -Sha256 'bad' } 'Invalid hash accepted.'
    # Exercise the generated command with only network/process boundaries replaced.
    # Nothing is downloaded or executed; real file hashing must reject a changed payload.
    $previousTemp = $env:TEMP
    $script:launches = 0
    function Invoke-WebRequest {
        [CmdletBinding()] param([string]$Uri,[string]$OutFile,[switch]$UseBasicParsing)
        'QA payload, not an executable' | Set-Content -LiteralPath $OutFile -Encoding utf8
    }
    function Start-Process {
        [CmdletBinding()] param([string]$FilePath,[string]$ArgumentList,[string]$WindowStyle,[switch]$Wait,[switch]$PassThru)
        $script:launches++
        return [pscustomobject]@{ ExitCode = 0 }
    }
    try {
        $env:TEMP = $fixture
        Reject { & ([scriptblock]::Create($command)) } 'Downloaded mismatched installer was not rejected.'
        Assert ($script:launches -eq 0) 'Changed payload reached process launch.'
        $sample = Join-Path $fixture 'expected-payload.txt'
        'QA payload, not an executable' | Set-Content -LiteralPath $sample -Encoding utf8
        $validCommand = New-FliquoraInstallCommand -Repository 'ExampleOwner/Fliquora' -Version '1.2.3' -Sha256 (Get-FileHash -LiteralPath $sample).Hash
        & ([scriptblock]::Create($validCommand)) 6>$null
        Assert ($script:launches -eq 1) 'Verified payload did not reach the mocked installer boundary exactly once.'
    } finally { $env:TEMP = $previousTemp }
} finally {
    $boundary = [IO.Path]::GetFullPath((Join-Path $root 'artifacts/qa')) + [IO.Path]::DirectorySeparatorChar
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if (!$resolved.StartsWith($boundary,[StringComparison]::OrdinalIgnoreCase) -or ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected fixture cleanup path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
Write-Host "Publishing regression checks passed: $script:passed"
