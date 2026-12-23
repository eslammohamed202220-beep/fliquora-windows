param()
$ErrorActionPreference = 'Stop'
$ocrRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$ocrModels = @(
    @{ Name='ara.traineddata'; Sha256='e3206d3dc87fd50c24a0fb9f01838615911d25168f4e64415244b67d2bb3e729'; Url='https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/ara.traineddata' },
    @{ Name='eng.traineddata'; Sha256='7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2'; Url='https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/eng.traineddata' },
    @{ Name='pdf.ttf'; Sha256='c7845420925a23d88ed830a63957b8af85a66a8daf8d9fc90e843673b2ef1a59'; Url='https://raw.githubusercontent.com/tesseract-ocr/tessconfigs/3decf1c8252ba6dbeef0bf908f4b0aab7f18d113/pdf.ttf' }
)
$ocrDirectory = Join-Path $ocrRoot 'Assets/Ocr'
New-Item -ItemType Directory -Path $ocrDirectory -Force | Out-Null
foreach ($model in $ocrModels) {
    $file = Join-Path $ocrDirectory $model.Name
    if (!(Test-Path -LiteralPath $file)) { Invoke-WebRequest -Uri $model.Url -OutFile $file }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $model.Sha256) { throw "OCR model checksum mismatch: $($model.Name)" }
}
$runtimeDirectory = Join-Path $ocrRoot 'Assets/Native/win-x64'
$runtimeManifest = Get-Content -LiteralPath (Join-Path $runtimeDirectory 'SHA256SUMS.json') -Raw | ConvertFrom-Json
foreach ($file in $runtimeManifest.PSObject.Properties) {
    $path = Join-Path $runtimeDirectory $file.Name
    if (!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $file.Value) { throw "OCR native runtime checksum mismatch: $($file.Name)" }
}
Write-Host 'Verified local Arabic/English OCR models and x64 release runtime files.'
