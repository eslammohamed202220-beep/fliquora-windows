$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$assetDirectory=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Assets'))
function Make-BrandPng([int]$size) {
    $visual=[Windows.Media.DrawingVisual]::new()
    $draw=$visual.RenderOpen()
    $draw.PushTransform([Windows.Media.ScaleTransform]::new(($size/256.0),($size/256.0)))
    $background=[Windows.Media.BrushConverter]::new().ConvertFromString('#142B2C')
    $white=[Windows.Media.BrushConverter]::new().ConvertFromString('#E6FFF8')
    $accent=[Windows.Media.BrushConverter]::new().ConvertFromString('#66DED0')
    $draw.DrawRoundedRectangle($background,$null,[Windows.Rect]::new(0,0,256,256),58,58)
    $paths=@(
        @('M79 60H143L177 94V173C177 185 169 193 157 193H79C67 193 59 185 59 173V80C59 68 67 60 79 60Z',$white,12),
        @('M139 61V98H175',$white,12),
        @('M41 150C41 198 87 227 133 212C174 199 199 164 202 127',$accent,15),
        @('M181 139L203 116L218 144',$accent,14),
        @('M88 132H139M88 157H121',$accent,11)
    )
    foreach($entry in $paths){$pen=[Windows.Media.Pen]::new($entry[1],$entry[2]);$pen.StartLineCap='Round';$pen.EndLineCap='Round';$pen.LineJoin='Round';$draw.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($entry[0]))}
    $draw.Pop();$draw.Close()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($visual)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $memory=[IO.MemoryStream]::new();$encoder.Save($memory);$bytes=$memory.ToArray();$memory.Dispose();return ,$bytes
}
[IO.File]::WriteAllBytes((Join-Path $assetDirectory 'fliquora.png'),(Make-BrandPng 256))
$sizes=@(16,24,32,48,64,128,256);$images=@($sizes|ForEach-Object{,(Make-BrandPng $_)})
$file=[IO.File]::Create((Join-Path $assetDirectory 'app.ico'));$writer=[IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count);$offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++){$s=$sizes[$i];$encodedSize=if($s -eq 256){0}else{$s};$writer.Write([byte]$encodedSize);$writer.Write([byte]$encodedSize);$writer.Write([byte]0);$writer.Write([byte]0);$writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$images[$i].Length);$writer.Write([uint32]$offset);$offset+=$images[$i].Length}
    foreach($png in $images){$writer.Write([byte[]]$png)}
}finally{$writer.Dispose();$file.Dispose()}
