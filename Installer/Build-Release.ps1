param([switch]$SkipTests, [string]$RuntimeVersion = '10.0.13', [string]$SigningCertificateThumbprint, [switch]$LowDiskMode)
$ErrorActionPreference = 'Stop'
$releaseRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location $releaseRoot
try {
    & (Join-Path $PSScriptRoot 'Prepare-Media.ps1')
    & (Join-Path $PSScriptRoot 'Prepare-Ocr.ps1')
    $env:FLIQUORA_MEDIA_TOOLS = Join-Path $releaseRoot 'tools'
    if (!$SkipTests) {
        dotnet build Fliquora.Desktop.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Desktop build failed.' }
        $env:FLIQUORA_DESKTOP_EXE = Join-Path $releaseRoot 'bin/Release/net10.0-windows/Fliquora.exe'
        dotnet test Fliquora.slnx -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed. No release was generated.' }
    }
    # Clean only these verified build-output directories so stale binaries cannot enter a release.
    foreach ($outputFolder in @('dist/Fliquora','dist/setup','dist/uninstall')) {
        $cleanTarget = [IO.Path]::GetFullPath((Join-Path $releaseRoot $outputFolder))
        $distBoundary = [IO.Path]::GetFullPath((Join-Path $releaseRoot 'dist')) + [IO.Path]::DirectorySeparatorChar
        if (!$cleanTarget.StartsWith($distBoundary,[StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected publish directory.' }
        if (Test-Path -LiteralPath $cleanTarget) {
            $resolvedTarget = (Resolve-Path -LiteralPath $cleanTarget).Path
            if ($resolvedTarget -ne $cleanTarget -or ((Get-Item -LiteralPath $cleanTarget).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Refusing to clean a redirected publish directory.' }
            Remove-Item -LiteralPath $resolvedTarget -Recurse -Force
        }
    }
    dotnet publish Fliquora.Desktop.csproj -c Release -r win-x64 --self-contained true "-p:RuntimeFrameworkVersion=$RuntimeVersion" -p:DebugType=None -p:DebugSymbols=false -o dist/Fliquora
    if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }
    if ($LowDiskMode) {
        dotnet clean Fliquora.Desktop.csproj -c Release -r win-x64 --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Application build-output cleanup failed.' }
    }
    dotnet publish Installer/Fliquora.Setup/Fliquora.Setup.csproj -c Release -r win-x64 --self-contained true "-p:RuntimeFrameworkVersion=$RuntimeVersion" -p:IncludePayload=false -p:UninstallHost=true -p:DebugType=None -p:DebugSymbols=false -p:PublishSingleFile=true -o dist/uninstall
    if ($LASTEXITCODE -ne 0) { throw 'Uninstaller publish failed.' }
    if ((Get-Item -LiteralPath dist/uninstall/Fliquora.Uninstall.exe).Length -gt 80MB) { throw 'Unexpected uninstaller size; verify it contains no application payload.' }
    Copy-Item -LiteralPath dist/uninstall/Fliquora.Uninstall.exe -Destination dist/Fliquora/Fliquora.Uninstall.exe
    if ($LowDiskMode) {
        dotnet clean Installer/Fliquora.Setup/Fliquora.Setup.csproj -c Release -r win-x64 -p:IncludePayload=false -p:UninstallHost=true --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Uninstaller build-output cleanup failed.' }
    }
    if ($SigningCertificateThumbprint) {
        & (Join-Path $releaseRoot 'Release/Sign-WindowsFiles.ps1') -CertificateThumbprint $SigningCertificateThumbprint -Path (Join-Path $releaseRoot 'dist/Fliquora') -Recurse
    }
    New-Item -ItemType Directory -Path artifacts/package,dist/releases -Force | Out-Null
    $payloadPath = Join-Path $releaseRoot 'artifacts/package/payload.zip'
    if (Test-Path -LiteralPath $payloadPath) { Remove-Item -LiteralPath $payloadPath -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $releaseRoot 'dist/Fliquora'), $payloadPath, [IO.Compression.CompressionLevel]::SmallestSize, $false)
    dotnet publish Installer/Fliquora.Setup/Fliquora.Setup.csproj -c Release -r win-x64 --self-contained true "-p:RuntimeFrameworkVersion=$RuntimeVersion" -p:DebugType=None -p:DebugSymbols=false -p:PublishSingleFile=true -o dist/setup
    if ($LASTEXITCODE -ne 0) { throw 'Installer publish failed.' }
    if ($SigningCertificateThumbprint) {
        & (Join-Path $releaseRoot 'Release/Sign-WindowsFiles.ps1') -CertificateThumbprint $SigningCertificateThumbprint -Path (Join-Path $releaseRoot 'dist/setup/Fliquora.Setup.exe')
    }
    [xml]$appProject = Get-Content Fliquora.Desktop.csproj
    $releaseVersion = $appProject.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
    $setupFile = Join-Path $releaseRoot "dist/releases/Fliquora-$releaseVersion-win-x64-Setup.exe"
    Copy-Item -LiteralPath dist/setup/Fliquora.Setup.exe -Destination $setupFile -Force
    $portableFile = Join-Path $releaseRoot "dist/releases/Fliquora-$releaseVersion-win-x64.zip"
    Copy-Item -LiteralPath $payloadPath -Destination $portableFile -Force
    $hashLines = @($setupFile,$portableFile) | ForEach-Object { $releaseHash = Get-FileHash -LiteralPath $_ -Algorithm SHA256; "$($releaseHash.Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($_))" }
    $hashLines | Set-Content -LiteralPath dist/releases/SHA256SUMS.txt -Encoding utf8
    Copy-Item -LiteralPath (Join-Path $releaseRoot 'LICENSE') -Destination (Join-Path $releaseRoot 'dist/releases/LICENSE.txt') -Force
    Write-Host "Release ready: $setupFile"
} finally { Pop-Location }
