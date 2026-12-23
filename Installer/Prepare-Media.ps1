param()
$ErrorActionPreference='Stop'
$mediaRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$mediaTools=Join-Path $mediaRoot 'tools'
New-Item -ItemType Directory -Path $mediaTools -Force | Out-Null
$mediaArchive=Join-Path $mediaRoot 'artifacts/backends/ffmpeg-9.0.2-essentials_build.zip'
$mediaExpected='60f467265b1e312373dbcd92200c2618a74850f98d3d078e94296bb3fa2047ba'
$mediaUrl='https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.0.2-essentials_build.zip'
if(!(Test-Path -LiteralPath $mediaArchive)) {
    New-Item -ItemType Directory -Path (Split-Path $mediaArchive) -Force | Out-Null
    Invoke-WebRequest -Uri $mediaUrl -OutFile $mediaArchive
}
if((Get-FileHash -LiteralPath $mediaArchive -Algorithm SHA256).Hash -ne $mediaExpected){throw 'FFmpeg package checksum mismatch.'}
$mediaExtract=Join-Path $mediaRoot 'artifacts/backends'
Expand-Archive -LiteralPath $mediaArchive -DestinationPath $mediaExtract -Force
foreach($mediaTool in @('ffmpeg.exe','ffprobe.exe')){Copy-Item -LiteralPath (Join-Path $mediaExtract ('ffmpeg-9.0.2-essentials_build/bin/'+$mediaTool)) -Destination (Join-Path $mediaTools $mediaTool) -Force}
Copy-Item -LiteralPath (Join-Path $mediaExtract 'ffmpeg-9.0.2-essentials_build/LICENSE') -Destination (Join-Path $mediaRoot 'Notices/FFmpeg-GPLv3.txt') -Force
Copy-Item -LiteralPath (Join-Path $mediaExtract 'ffmpeg-9.0.2-essentials_build/README.txt') -Destination (Join-Path $mediaRoot 'Notices/FFmpeg-Build.txt') -Force
