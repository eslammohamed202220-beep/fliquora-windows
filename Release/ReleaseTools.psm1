Set-StrictMode -Version Latest

function Get-FliquoraVersion {
    param([Parameter(Mandatory)][string]$Root)
    [xml]$project = Get-Content -LiteralPath (Join-Path $Root 'Fliquora.Desktop.csproj') -Raw
    $version = @($project.Project.PropertyGroup | Where-Object { $_.PSObject.Properties.Name -contains 'Version' })[0].Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part application version.' }
    return [string]$version
}

function Assert-FliquoraRepository {
    param([Parameter(Mandatory)][string]$Repository)
    if ($Repository -notmatch '^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_.-]+$' -or $Repository.EndsWith('/.') -or $Repository.EndsWith('/..')) {
        throw 'Repository must be the real GitHub owner/repository, without a URL or spaces.'
    }
}

function Read-FliquoraChecksums {
    param([Parameter(Mandatory)][string]$Path)
    $hashes = @{}
    # Close the input before validation can throw; callers may replace invalid manifests immediately.
    foreach ($line in [IO.File]::ReadAllLines($Path)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^([a-fA-F0-9]{64})  ([A-Za-z0-9][A-Za-z0-9._-]*)$') { throw 'Malformed SHA256SUMS.txt entry.' }
        $file = $Matches[2]
        if ($hashes.ContainsKey($file)) { throw "Duplicate checksum: $file" }
        $hashes[$file] = $Matches[1].ToLowerInvariant()
    }
    return $hashes
}

function Get-FliquoraPackages {
    param([Parameter(Mandatory)][string]$Root)
    $version = Get-FliquoraVersion -Root $Root
    $directory = Join-Path $Root 'dist/releases'
    $hashes = Read-FliquoraChecksums -Path (Join-Path $directory 'SHA256SUMS.txt')
    foreach ($name in @("Fliquora-$version-win-x64-Setup.exe", "Fliquora-$version-win-x64.zip")) {
        $path = Join-Path $directory $name
        if (!$hashes.ContainsKey($name) -or !(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing current release asset/checksum: $name" }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hashes[$name]) { throw "Checksum mismatch: $name" }
        [pscustomobject]@{ Name = $name; Path = $path; Sha256 = $hashes[$name]; Version = $version }
    }
}

function New-FliquoraInstallCommand {
    param([Parameter(Mandatory)][string]$Repository, [Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$Sha256, [switch]$PrivateRepository)
    Assert-FliquoraRepository $Repository
    if ($Version -notmatch '^\d+\.\d+\.\d+$' -or $Sha256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid installer version or checksum.' }
    # Pasting this command explicitly accepts the accompanying official license.
    # The checksum is embedded; no downloaded script text is executed.
    $template = @'
$d=Join-Path $env:TEMP ('Fliquora-'+[guid]::NewGuid().ToString('N')); New-Item -ItemType Directory -Path $d -ErrorAction Stop | Out-Null; $f=Join-Path $d 'Fliquora-__VERSION__-win-x64-Setup.exe'; Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/__REPOSITORY__/releases/download/v__VERSION__/Fliquora-__VERSION__-win-x64-Setup.exe' -OutFile $f -ErrorAction Stop; $s=[IO.File]::OpenRead($f); $h=[Security.Cryptography.SHA256]::Create(); try{$actual=([BitConverter]::ToString($h.ComputeHash($s))).Replace('-','')}finally{$s.Dispose();$h.Dispose()}; if($actual -ne '__SHA256__'){throw 'Installer checksum mismatch. Installation stopped.'}; $p=Start-Process -FilePath $f -ArgumentList '--install-silent --accept-license' -WindowStyle Hidden -Wait -PassThru; if($p.ExitCode -ne 0){throw 'Fliquora setup failed. See %LOCALAPPDATA%\Fliquora\setup-error.txt'}; Write-Host 'Fliquora installed. Open it from the Start menu.'
'@
    if ($PrivateRepository) {
        $privateDownload = "if (!(Get-Command gh -ErrorAction SilentlyContinue)) { throw 'Install GitHub CLI and sign in to an account with access to the private downloads repository first.' }; gh release download v__VERSION__ --repo __REPOSITORY__ --pattern Fliquora-__VERSION__-win-x64-Setup.exe --dir `$d; if (`$LASTEXITCODE -ne 0) { throw 'Private release download failed. Check GitHub authentication and repository access.' }"
        $template = $template.Replace("Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/__REPOSITORY__/releases/download/v__VERSION__/Fliquora-__VERSION__-win-x64-Setup.exe' -OutFile `$f -ErrorAction Stop", $privateDownload)
    }
    return $template.Replace('__REPOSITORY__', $Repository).Replace('__VERSION__', $Version).Replace('__SHA256__', $Sha256.ToLowerInvariant()).Trim()
}

function Get-FliquoraPublicReleaseFiles {
    param([Parameter(Mandatory)][string]$Root)
    $packages = @(Get-FliquoraPackages -Root $Root)
    $directory = Join-Path $Root 'dist/releases'
    $checksumsPath = Join-Path $directory 'SHA256SUMS.txt'
    $hashes = Read-FliquoraChecksums -Path $checksumsPath
    $allowed = @($packages | ForEach-Object Name)
    if (@($hashes.Keys | Where-Object { $_ -notin $allowed }).Count) { throw 'Public checksum list contains an unexpected/private asset. Rebuild the public release checksums.' }
    $license = Join-Path $directory 'LICENSE.txt'
    if (!(Test-Path -LiteralPath $license -PathType Leaf)) { throw 'Public release license is missing.' }
    # Explicit allowlist: never upload a directory glob or an original-source archive.
    foreach ($package in $packages) { $package.Path }
    $checksumsPath
    $license
}

Export-ModuleMember -Function Get-FliquoraVersion, Assert-FliquoraRepository, Read-FliquoraChecksums, Get-FliquoraPackages, New-FliquoraInstallCommand, Get-FliquoraPublicReleaseFiles
